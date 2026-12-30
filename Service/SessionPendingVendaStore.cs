using System.Text.Json;
using Microsoft.JSInterop;

namespace curitibano.blazor.junino.Service;

public interface IPendingVendaStore
{
    Task<PendingVendaAttempt?> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(PendingVendaAttempt attempt, CancellationToken cancellationToken = default);
    Task ClearAsync(CancellationToken cancellationToken = default);
}

public sealed class SessionPendingVendaStore : IPendingVendaStore
{
    private const string LegacyKey = "junina.pending-sale.v1";
    private const string StoragePrefix = "junina.pending-sale.v2.";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IJSRuntime _jsRuntime;
    private readonly IPendingSaleIdentity _identity;

    public SessionPendingVendaStore(IJSRuntime jsRuntime, IPendingSaleIdentity identity)
    {
        _jsRuntime = jsRuntime;
        _identity = identity;
    }

    public async Task<PendingVendaAttempt?> LoadAsync(CancellationToken cancellationToken = default)
    {
        var key = StoragePrefix + await _identity.GetAsync();
        var legacy = await _jsRuntime.InvokeAsync<string?>("sessionStorage.getItem", cancellationToken, LegacyKey);
        if (!string.IsNullOrWhiteSpace(legacy))
            throw new InvalidOperationException("Existe uma tentativa antiga sem identidade. Reconcilie a venda antes de remover o registro legado.");
        var json = await _jsRuntime.InvokeAsync<string?>(
            "sessionStorage.getItem", cancellationToken, key);
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<PendingVendaAttempt>(json, JsonOptions)
                ?? throw new InvalidDataException("A tentativa pendente não contém dados válidos.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Não foi possível ler a tentativa de venda salva nesta sessão.", exception);
        }
    }

    public async Task SaveAsync(PendingVendaAttempt attempt, CancellationToken cancellationToken = default)
    {
        var owner = await _identity.GetAsync();
        if (attempt.OwnerIdentity != owner) throw new InvalidOperationException("Identidade da tentativa inválida.");
        var json = JsonSerializer.Serialize(attempt, JsonOptions);
        await _jsRuntime.InvokeVoidAsync(
            "sessionStorage.setItem", cancellationToken, StoragePrefix + owner, json);
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        var key = StoragePrefix + await _identity.GetAsync();
        await _jsRuntime.InvokeVoidAsync("sessionStorage.removeItem", cancellationToken, key);
    }
}
