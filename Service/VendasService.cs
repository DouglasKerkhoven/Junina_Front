using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace curitibano.blazor.junino.Service;

public class VendasService
{
    private readonly HttpClient _http;

    public VendasService(HttpClient http)
    {
        _http = http;
    }

    public async Task RegistrarVendaAsync(PendingVendaAttempt attempt, CancellationToken cancellationToken = default)
    {
        HttpResponseMessage response;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/vendas");
        request.Headers.Add("Idempotency-Key", attempt.IdempotencyKey.ToString("D"));
        request.Content = JsonContent.Create(attempt.Request);

        try
        {
            response = await _http.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new VendaApiException(
                "Não foi possível conectar e confirmar o resultado da venda. A operação pode ter sido processada; reenvie a tentativa pendente com a mesma chave.",
                null,
                resultadoIncerto: true,
                innerException: exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new VendaApiException(
                "O tempo de resposta expirou. A venda pode ter sido processada; reenvie a tentativa pendente com a mesma chave.",
                null,
                resultadoIncerto: true,
                exception);
        }

        using (response)
        {
            if (response.IsSuccessStatusCode)
            {
                return;
            }

            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            var backendMessage = TryReadBackendError(responseBody);
            var message = response.StatusCode == HttpStatusCode.Forbidden
                ? "Você não possui permissão para registrar a venda. A tentativa foi mantida para reconciliação."
                : response.StatusCode == HttpStatusCode.Unauthorized
                    ? "Sua sessão expirou. Renove a sessão para verificar a tentativa pendente."
                    : !string.IsNullOrWhiteSpace(backendMessage)
                ? backendMessage
                : response.StatusCode switch
                {
                    HttpStatusCode.BadRequest => "Os dados da venda são inválidos. Confira a forma de pagamento e os itens.",
                    HttpStatusCode.NotFound => "Um ou mais itens da venda não foram encontrados.",
                    HttpStatusCode.Conflict => "O estoque mudou ou a chave já foi usada com outra venda. Confira a situação antes de iniciar outra operação.",
                    _ => $"Não foi possível confirmar a venda (HTTP {(int)response.StatusCode}). Reenvie a tentativa pendente com a mesma chave."
                };

            var resultadoIncerto = response.StatusCode is not (
                HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict);
            throw new VendaApiException(message, response.StatusCode, resultadoIncerto);
        }
    }

    public async Task<List<Venda>> ObterTodos(CancellationToken cancellationToken = default)
    {
        return await _http.GetFromJsonAsync<List<Venda>>("api/vendas", cancellationToken) ?? [];
    }

    public async Task<List<Venda>> ObterTodosPorData(DateTime inicio, DateTime fim, CancellationToken cancellationToken = default)
    {
        var inicioFormatado = inicio.ToString("yyyy-MM-dd");
        var fimFormatado = fim.ToString("yyyy-MM-dd");
        return await _http.GetFromJsonAsync<List<Venda>>(
            $"api/vendas/inicio/{inicioFormatado}/fim/{fimFormatado}", cancellationToken) ?? [];
    }

    private static string? TryReadBackendError(string responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
        {
            return null;
        }

        try
        {
            using var json = JsonDocument.Parse(responseBody);
            if (json.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in json.RootElement.EnumerateObject())
                {
                    if (string.Equals(property.Name, "error", StringComparison.OrdinalIgnoreCase)
                        && property.Value.ValueKind == JsonValueKind.String)
                    {
                        return property.Value.GetString();
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Alguns proxies podem responder texto ou HTML; não expor o corpo bruto ao usuário.
        }

        return null;
    }
}

public class Venda
{
    public int Id { get; set; }
    public int ItemId { get; set; }
    public virtual Item Item { get; set; } = null!;
    public DateTime DataVenda { get; set; }
    public int Quantidade { get; set; }
    public decimal ValorTotal { get; set; }
    public int FormaId { get; set; }
}

public enum FormasPagamento
{
    Dinheiro = 1,
    Pix = 2,
    Debito = 3,
    Credito = 4
}
