using System.Net;
using System.Security.Claims;
using curitibano.blazor.junino.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace curitibano.blazor.junino.Tests;

public sealed class FrontendSecurityTests
{
    [Fact]
    public async Task HandlerSendsOnlyTheCurrentUsersTokenToConfiguredApi()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var store = new UserTokenStore(cache);
        var first = store.Add("first-test-token", DateTimeOffset.UtcNow.AddMinutes(5));
        var second = store.Add("second-test-token", DateTimeOffset.UtcNow.AddMinutes(5));
        var state = new TestAuthenticationStateProvider(Principal(second));
        var downstream = new CaptureHandler();
        using var client = new HttpClient(new CircuitBearerHandler(state, store, new Uri("https://api.test/"))
        {
            InnerHandler = downstream
        }) { BaseAddress = new Uri("https://api.test/") };

        using var response = await client.GetAsync("api/item");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("second-test-token", downstream.Token);
        Assert.NotEqual(first, second);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync("https://other.test/api/item"));
    }

    [Fact]
    public async Task RemovedOrExpiredSessionNeverSendsToken()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var store = new UserTokenStore(cache);
        var id = store.Add("test-token", DateTimeOffset.UtcNow.AddMinutes(5));
        var principal = Principal(id);
        store.Remove(principal);
        var state = new TestAuthenticationStateProvider(principal);
        var downstream = new CaptureHandler();
        using var client = new HttpClient(new CircuitBearerHandler(state, store, new Uri("https://api.test/"))
        {
            InnerHandler = downstream
        }) { BaseAddress = new Uri("https://api.test/") };
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => client.GetAsync("api/item"));
        Assert.Null(downstream.Token);

        var expired = store.Add("expired", DateTimeOffset.UtcNow.AddSeconds(-1));
        Assert.Null(store.Get(Principal(expired)));
    }

    private static ClaimsPrincipal Principal(string id) =>
        new(new ClaimsIdentity(new[] { new Claim(UserTokenStore.SessionClaim, id) }, "test"));

    private sealed class TestAuthenticationStateProvider(ClaimsPrincipal principal) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(principal));
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public string? Token { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Token = request.Headers.Authorization?.Parameter;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
