using System.Net;
using curitibano.blazor.junino.Security.Tenancy;
using Xunit;

namespace Junina_Front.Tests;

public sealed class GranularAuthorizationTests
{
    private sealed class TenantClient : ITenantClient
    {
        public int Calls;
        public TaskCompletionSource<TenantReply<TenantChoice[]>> Reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<TenantReply<TenantChoice[]>> ListAsync(CancellationToken ct) { Calls++; return Reply.Task; }
        public Task<TenantReply<TenantContextResponse>> ResolveAsync(Guid id, CancellationToken ct) =>
            Task.FromResult(new TenantReply<TenantContextResponse>(TenantClientStatus.Success, new(id, Id(3), 1, Id(4))));
    }
    private static Guid Id(int n) => Guid.Parse($"00000000-0000-4000-8000-{n:000000000000}");
    private sealed class Client : IGranularAuthorizationClient
    {
        public readonly Dictionary<Guid, TaskCompletionSource<GranularReply>> Pending = new();
        public int Writes;
        public Task<GranularReply> ScopesAsync(Guid tenant, CancellationToken ct)
        {
            var task = new TaskCompletionSource<GranularReply>(TaskCreationOptions.RunContinuationsAsynchronously);
            Pending[tenant] = task;
            return task.Task; // Deliberately ignores cancellation to model a late response.
        }
        public Task<HttpStatusCode> CreateAsync(Guid tenant, Guid company, string sku, CancellationToken ct)
        { Writes++; return Task.FromResult(HttpStatusCode.Forbidden); }
        public void Complete(Guid tenant, HttpStatusCode status = HttpStatusCode.OK) =>
            Pending[tenant].SetResult(new(status, [new("Company", tenant, ["product.create"])]));
    }
    [Fact] public async Task LateResponseCannotRestorePreviousTenantPermissions()
    {
        var client = new Client(); using var state = new GranularAuthorizationState(client);
        var a = state.SwitchAsync(Id(1)); var b = state.SwitchAsync(Id(2));
        Assert.Empty(state.Scopes);
        client.Complete(Id(2)); await b;
        client.Complete(Id(1)); await a;
        Assert.Single(state.Scopes); Assert.Equal(Id(2), state.Scopes[0].Id);
    }
    [Fact] public async Task RevocationAndFailureClearPermissionsAndPreventWrites()
    {
        var client = new Client(); using var state = new GranularAuthorizationState(client);
        var load = state.SwitchAsync(Id(1)); client.Complete(Id(1)); await load;
        var refresh = state.SwitchAsync(Id(1), true); client.Complete(Id(1), HttpStatusCode.Forbidden); await refresh;
        Assert.Empty(state.Scopes); await state.CreateAsync(Id(1), "synthetic"); Assert.Equal(0, client.Writes);
    }
    [Fact] public async Task CircuitsDoNotShareState()
    {
        var a = new Client(); var b = new Client();
        using var first = new GranularAuthorizationState(a); using var second = new GranularAuthorizationState(b);
        var load = first.SwitchAsync(Id(1)); a.Complete(Id(1)); await load;
        Assert.Single(first.Scopes); Assert.Empty(second.Scopes);
    }
    [Fact] public async Task NavigationDuringInitialLoadDoesNotCancelMembershipLookup()
    {
        var client = new TenantClient(); using var state = new TenantSelectionState(client);
        var initial = state.SetIdentityAsync("human");
        await state.RefreshAsync();
        Assert.Equal(1, client.Calls);
        client.Reply.SetResult(new(TenantClientStatus.Success, [new(Id(1), "A")]));
        await initial;
        Assert.Equal(Id(1), state.Snapshot.Current?.TenantId);
    }
}
