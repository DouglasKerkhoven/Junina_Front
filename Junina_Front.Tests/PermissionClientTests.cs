using System.Net;
using System.Net.Http.Json;
using curitibano.blazor.junino.Security;
using Xunit;

namespace curitibano.blazor.junino.Tests;

public sealed class PermissionClientTests
{
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, PermissionStatus.Unauthenticated)]
    [InlineData(HttpStatusCode.Forbidden, PermissionStatus.Forbidden)]
    [InlineData(HttpStatusCode.ServiceUnavailable, PermissionStatus.Unavailable)]
    public async Task FailureNeverGrantsPermissions(HttpStatusCode status, PermissionStatus expected)
    {
        using var http = new HttpClient(new Handler(status)) { BaseAddress = new Uri("https://api.test/") };
        var result = await new PermissionClient(http).GetAsync();
        Assert.Equal(expected, result.Status);
        Assert.False(result.Allows(UiPermissions.ItemsRead));
    }

    [Fact]
    public async Task EachRequestUsesCurrentSessionAndNoCachedGrants()
    {
        var handler = new Handler(HttpStatusCode.OK);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test/") };
        var client = new PermissionClient(http);
        var first = await client.GetAsync();
        Assert.True(first.Allows(UiPermissions.ItemsRead));
        Assert.False(first.Allows(UiPermissions.ItemsDeactivate));
        handler.Status = HttpStatusCode.Forbidden;
        var second = await client.GetAsync();
        Assert.False(second.Allows(UiPermissions.ItemsRead));
        Assert.Equal(2, handler.Calls);
        Assert.All(handler.Paths, p => Assert.Equal("/api/me/permissions", p));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void MenuAndActionsRequireAllGrantedPermissions(bool read, bool create, bool deactivate)
    {
        var grants = new HashSet<string>(StringComparer.Ordinal);
        if (read) grants.Add(UiPermissions.ItemsRead);
        if (create) grants.Add(UiPermissions.ItemsCreate);
        if (deactivate) grants.Add(UiPermissions.ItemsDeactivate);
        var snapshot = new PermissionSnapshot(PermissionStatus.Available, grants);
        Assert.Equal(read, snapshot.Allows(UiPermissions.ItemsRead));
        Assert.Equal(create, snapshot.Allows(UiPermissions.ItemsCreate));
        Assert.Equal(deactivate, snapshot.Allows(UiPermissions.ItemsRead, UiPermissions.ItemsDeactivate));
        Assert.False(snapshot.Allows(UiPermissions.ReportsRead));
    }

    private sealed class Handler(HttpStatusCode status) : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = status;
        public int Calls { get; private set; }
        public List<string> Paths { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Paths.Add(request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(Status)
            {
                Content = JsonContent.Create(new { permissions = new[] { UiPermissions.ItemsRead } })
            });
        }
    }
}
