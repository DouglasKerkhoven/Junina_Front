using System.Net;
using System.Net.Http.Json;
using curitibano.blazor.junino.Security.Tenancy;
using Xunit;

namespace Junina_Front.Tests;

public sealed class TenantSelectionTests
{
    private static readonly Guid A = Guid.Parse("01900000-0000-7000-8000-000000000001");
    private static readonly Guid B = Guid.Parse("01900000-0000-7000-8000-000000000002");
    private static TenantContextResponse Context(Guid id) => new(id, Guid.NewGuid(), 1, Guid.NewGuid());
    private sealed class Client : ITenantClient
    {
        public TenantChoice[] Choices = [];
        public Func<Guid, Task<TenantReply<TenantContextResponse>>> Resolve = id =>
            Task.FromResult(new TenantReply<TenantContextResponse>(TenantClientStatus.Success, Context(id)));
        public Task<TenantReply<TenantChoice[]>> ListAsync(CancellationToken ct) =>
            Task.FromResult(new TenantReply<TenantChoice[]>(TenantClientStatus.Success, Choices));
        public Task<TenantReply<TenantContextResponse>> ResolveAsync(Guid id, CancellationToken ct) => Resolve(id);
    }

    [Fact] public async Task NoMembershipLeavesContextEmpty()
    {
        using var state = new TenantSelectionState(new Client());
        await state.SetIdentityAsync("a");
        Assert.Empty(state.Snapshot.Choices);
        Assert.Null(state.Snapshot.Current);
    }
    [Fact] public async Task SingleMembershipIsValidatedBeforeAutomaticSelection()
    {
        var calls = 0;
        var client = new Client { Choices = [new(A, "A")], Resolve = id =>
        {
            calls++;
            return Task.FromResult(new TenantReply<TenantContextResponse>(TenantClientStatus.Success, Context(id)));
        }};
        using var state = new TenantSelectionState(client);
        await state.SetIdentityAsync("a");
        Assert.Equal(1, calls);
        Assert.Equal(A, state.Snapshot.Current?.TenantId);
    }
    [Fact] public async Task MultipleMembershipsRequireExplicitSelectionAndSwitch()
    {
        using var state = new TenantSelectionState(new Client { Choices = [new(A, "A"), new(B, "B")] });
        await state.SetIdentityAsync("a");
        Assert.Null(state.Snapshot.Current);
        await state.SelectAsync(A);
        Assert.Equal(A, state.Snapshot.Current?.TenantId);
        await state.SelectAsync(B);
        Assert.Equal(B, state.Snapshot.Current?.TenantId);
    }
    [Fact] public async Task DenialClearsPreviousContext()
    {
        var client = new Client { Choices = [new(A, "A"), new(B, "B")] };
        using var state = new TenantSelectionState(client);
        await state.SetIdentityAsync("a");
        await state.SelectAsync(A);
        client.Resolve = _ => Task.FromResult(new TenantReply<TenantContextResponse>(TenantClientStatus.Denied, null));
        await state.SelectAsync(B);
        Assert.Null(state.Snapshot.Current);
        Assert.Empty(state.Snapshot.Choices);
        Assert.Equal(TenantClientStatus.Denied, state.Snapshot.Status);
    }
    [Fact] public async Task LateResponseCannotReplaceNewSelection()
    {
        var delayed = new TaskCompletionSource<TenantReply<TenantContextResponse>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new Client { Choices = [new(A, "A"), new(B, "B")], Resolve = id => id == A ? delayed.Task :
            Task.FromResult(new TenantReply<TenantContextResponse>(TenantClientStatus.Success, Context(id))) };
        using var state = new TenantSelectionState(client);
        await state.SetIdentityAsync("a");
        var first = state.SelectAsync(A);
        await state.SelectAsync(B);
        delayed.SetResult(new(TenantClientStatus.Success, Context(A)));
        await first;
        Assert.Equal(B, state.Snapshot.Current?.TenantId);
    }
    [Fact] public async Task RevocationAndFailureRemoveContext()
    {
        var client = new Client { Choices = [new(A, "A")] };
        using var state = new TenantSelectionState(client);
        await state.SetIdentityAsync("a");
        client.Resolve = _ => Task.FromResult(new TenantReply<TenantContextResponse>(TenantClientStatus.Denied, null));
        await state.RefreshAsync();
        Assert.Null(state.Snapshot.Current);
        client.Resolve = _ => Task.FromResult(new TenantReply<TenantContextResponse>(TenantClientStatus.Unavailable, null));
        await state.RefreshAsync();
        await state.SelectAsync(A);
        Assert.Equal(TenantClientStatus.Unavailable, state.Snapshot.Status);
        Assert.Null(state.Snapshot.Current);
    }
    [Fact] public async Task RevokedSelectionNeverFallsBackToAnotherTenant()
    {
        var client = new Client { Choices = [new(A, "A"), new(B, "B")] };
        using var state = new TenantSelectionState(client);
        await state.SetIdentityAsync("a");
        await state.SelectAsync(A);
        client.Choices = [new(B, "B")];
        await state.RefreshAsync();
        Assert.Null(state.Snapshot.Current);
        Assert.Equal(TenantClientStatus.Denied, state.Snapshot.Status);
        await state.RefreshAsync();
        Assert.Null(state.Snapshot.Current);
    }
    [Fact] public async Task LogoutAndUserChangeInvalidateInFlightResults()
    {
        var delayed = new TaskCompletionSource<TenantReply<TenantContextResponse>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new Client { Choices = [new(A, "A"), new(B, "B")], Resolve = _ => delayed.Task };
        using var state = new TenantSelectionState(client);
        await state.SetIdentityAsync("a");
        var old = state.SelectAsync(A);
        await state.SetIdentityAsync(null);
        client.Choices = [new(B, "B")];
        client.Resolve = id => Task.FromResult(new TenantReply<TenantContextResponse>(TenantClientStatus.Success, Context(id)));
        await state.SetIdentityAsync("b");
        delayed.SetResult(new(TenantClientStatus.Success, Context(A)));
        await old;
        Assert.Equal(B, state.Snapshot.Current?.TenantId);
    }
    [Fact] public async Task CircuitsHaveIndependentState()
    {
        using var first = new TenantSelectionState(new Client { Choices = [new(A, "A")] });
        using var second = new TenantSelectionState(new Client { Choices = [new(B, "B")] });
        await Task.WhenAll(first.SetIdentityAsync("a"), second.SetIdentityAsync("b"));
        await first.SetIdentityAsync(null);
        Assert.Null(first.Snapshot.Current);
        Assert.Equal(B, second.Snapshot.Current?.TenantId);
    }
    [Fact] public async Task RejectsMismatchedServerResponse()
    {
        var client = new Client { Choices = [new(A, "A")], Resolve = _ =>
            Task.FromResult(new TenantReply<TenantContextResponse>(TenantClientStatus.Success, Context(B))) };
        using var state = new TenantSelectionState(client);
        await state.SetIdentityAsync("a");
        Assert.Null(state.Snapshot.Current);
        Assert.Equal(TenantClientStatus.Unavailable, state.Snapshot.Status);
    }
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(respond(request));
    }
    [Theory] [InlineData(403, TenantClientStatus.Denied)] [InlineData(503, TenantClientStatus.Unavailable)]
    [InlineData(401, TenantClientStatus.Unauthenticated)]
    public async Task HttpErrorsFailClosed(int code, TenantClientStatus expected)
    {
        using var http = new HttpClient(new Handler(request =>
        {
            Assert.Equal("/api/tenants/context", request.RequestUri!.AbsolutePath);
            Assert.Equal(A.ToString("D"), Assert.Single(request.Headers.GetValues("X-Tenant-Id")));
            Assert.Null(request.Headers.Authorization); // The server-side circuit handler supplies it in production.
            return new((HttpStatusCode)code);
        })) { BaseAddress = new("https://api.test/") };
        var result = await new TenantClient(http).ResolveAsync(A, default);
        Assert.Equal(expected, result.Status);
        Assert.Null(result.Value);
    }
    [Fact] public async Task ListDoesNotSendTenantOrCredentials()
    {
        using var http = new HttpClient(new Handler(request =>
        {
            Assert.Equal("/api/tenants/me", request.RequestUri!.AbsolutePath);
            Assert.False(request.Headers.Contains("X-Tenant-Id"));
            Assert.Null(request.Headers.Authorization);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new[] { new TenantChoice(A, "A") }) };
        })) { BaseAddress = new("https://api.test/") };
        var result = await new TenantClient(http).ListAsync(default);
        Assert.Equal(A, Assert.Single(result.Value!).TenantId);
    }
}

