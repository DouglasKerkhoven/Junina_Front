namespace curitibano.blazor.junino.Security.Tenancy;

// Scoped to one Blazor circuit. No browser storage or commercial operation is owned here.
public sealed class TenantSelectionState(ITenantClient client) : IDisposable
{
    private readonly object gate = new();
    private CancellationTokenSource? operation;
    private long generation;
    private string? owner;
    private bool disposed;
    private bool mayAutoSelect;
    private bool refreshing;
    private TenantChoice[] choices = [];
    private TenantContextResponse? current;
    private TenantClientStatus status = TenantClientStatus.Unavailable;
    public event Action? Changed;
    public (TenantChoice[] Choices, TenantContextResponse? Current, TenantClientStatus Status) Snapshot
    {
        get { lock (gate) return (choices.ToArray(), current, status); }
    }

    private (long Generation, CancellationToken Token) Begin()
    {
        operation?.Cancel();
        operation?.Dispose();
        operation = new();
        current = null;
        status = TenantClientStatus.Unavailable;
        return (++generation, operation.Token);
    }

    private bool IsCurrent(long value) => !disposed && value == generation && owner is not null;

    public async Task SetIdentityAsync(string? identity)
    {
        lock (gate)
        {
            if (disposed) return;
            if (owner == identity && owner is not null && (refreshing || choices.Length > 0 || status != TenantClientStatus.Unavailable)) return;
            owner = string.IsNullOrWhiteSpace(identity) ? null : identity;
            refreshing = false;
            mayAutoSelect = owner is not null;
            choices = [];
            Begin();
        }
        Changed?.Invoke();
        if (string.IsNullOrWhiteSpace(identity)) return;
        await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        long version;
        CancellationToken ct;
        Guid? previous;
        lock (gate)
        {
            if (disposed || owner is null || refreshing) return;
            refreshing = true;
            previous = current?.TenantId;
            (version, ct) = Begin();
            choices = [];
        }
        Changed?.Invoke();
        try
        {
            var reply = await client.ListAsync(ct);
            Guid? selected = null;
            lock (gate)
            {
                if (!IsCurrent(version)) return;
                refreshing = false;
                status = reply.Status;
                if (reply.Status == TenantClientStatus.Success && reply.Value is { } list &&
                    list.All(x => x.TenantId != Guid.Empty && !string.IsNullOrWhiteSpace(x.Name)) &&
                    list.Select(x => x.TenantId).Distinct().Count() == list.Length)
                {
                    choices = list.ToArray();
                    selected = previous is { } p && choices.Any(x => x.TenantId == p) ? p :
                        mayAutoSelect && choices.Length == 1 ? choices[0].TenantId : null;
                    if (previous is not null && selected is null) status = TenantClientStatus.Denied;
                    mayAutoSelect = false;
                }
                else status = reply.Status == TenantClientStatus.Success ? TenantClientStatus.Unavailable : reply.Status;
            }
            Changed?.Invoke();
            if (selected is { } id) await SelectAsync(id, version);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally { lock (gate) { if (generation == version) refreshing = false; } }
    }

    public Task SelectAsync(Guid id) => SelectAsync(id, null);

    private async Task SelectAsync(Guid id, long? expected)
    {
        long version;
        CancellationToken ct;
        lock (gate)
        {
            if (disposed || owner is null || (expected is { } e && e != generation)) return;
            refreshing = false;
            (version, ct) = Begin();
            if (!choices.Any(x => x.TenantId == id))
            {
                status = TenantClientStatus.Denied;
                id = Guid.Empty;
            }
        }
        Changed?.Invoke();
        if (id == Guid.Empty) return;
        try
        {
            var reply = await client.ResolveAsync(id, ct);
            lock (gate)
            {
                if (!IsCurrent(version)) return;
                status = reply.Status;
                if (reply.Status == TenantClientStatus.Success && reply.Value is { } value &&
                    value.TenantId == id && value.MembershipId != Guid.Empty && value.AuthorizationVersion > 0 &&
                    value.CorrelationId != Guid.Empty) current = value;
                else
                {
                    current = null;
                    if (status == TenantClientStatus.Success) status = TenantClientStatus.Unavailable;
                    choices = [];
                }
            }
            Changed?.Invoke();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    public void Dispose()
    {
        lock (gate)
        {
            disposed = true;
            refreshing = false;
            generation++;
            operation?.Cancel();
            operation?.Dispose();
            operation = null;
            owner = null;
            choices = [];
            current = null;
        }
    }
}

