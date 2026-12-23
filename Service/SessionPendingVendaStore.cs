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
    private const string StorageKey = "junina.pending-sale.v1";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IJSRuntime _jsRuntime;

    public SessionPendingVendaStore(IJSRuntime jsRuntime)
    {
        _jsRuntime = jsRuntime;
    }

    public async Task<PendingVendaAttempt?> LoadAsync(CancellationToken cancellationToken = default)
    {
        var json = await _jsRuntime.InvokeAsync<string?>(
            "sessionStorage.getItem", cancellationToken, StorageKey);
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

    public Task SaveAsync(PendingVendaAttempt attempt, CancellationToken cancellationToken = default)
    {
        var json = JsonSerializer.Serialize(attempt, JsonOptions);
        return _jsRuntime.InvokeVoidAsync(
            "sessionStorage.setItem", cancellationToken, StorageKey, json).AsTask();
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        return _jsRuntime.InvokeVoidAsync(
            "sessionStorage.removeItem", cancellationToken, StorageKey).AsTask();
    }
}
