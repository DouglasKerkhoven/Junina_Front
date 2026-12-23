using System.Net;
using System.Text;
using System.Text.Json;
using curitibano.blazor.junino.Service;
using Xunit;

namespace curitibano.blazor.junino.Tests;

public sealed class VendasServiceTests
{
    [Fact]
    public async Task RegistrarVendaAsync_IndividualPostaContratoNoEndpointRelativo()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        using var http = CreateClient(handler);
        var service = new VendasService(http);

        await service.RegistrarVendaAsync(new RegistrarVendaRequest
        {
            FormaId = 2,
            Itens = [new RegistrarVendaItemRequest { ItemId = 17, Quantidade = 3 }]
        });

        Assert.Equal(1, handler.RequestCount);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Post, handler.LastRequest.Method);
        Assert.Equal("/api/vendas", handler.LastRequest.RequestUri!.AbsolutePath);
        Assert.True(Guid.TryParse(handler.LastRequest.Headers.GetValues("Idempotency-Key").Single(), out _));

        using var json = JsonDocument.Parse(handler.LastBody!);
        Assert.Equal(2, json.RootElement.GetProperty("formaId").GetInt32());
        var item = Assert.Single(json.RootElement.GetProperty("itens").EnumerateArray());
        Assert.Equal(17, item.GetProperty("itemId").GetInt32());
        Assert.Equal(3, item.GetProperty("quantidade").GetInt32());
        Assert.Equal(0, json.RootElement.EnumerateObject().Count(p =>
            string.Equals(p.Name, "valorTotal", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(p.Name, "valor", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task RegistrarVendaAsync_CestaFazUmaUnicaRequisicaoComTodasAsLinhas()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        using var http = CreateClient(handler);
        var service = new VendasService(http);

        await service.RegistrarVendaAsync(new RegistrarVendaRequest
        {
            FormaId = 4,
            Itens =
            [
                new RegistrarVendaItemRequest { ItemId = 1, Quantidade = 2 },
                new RegistrarVendaItemRequest { ItemId = 3, Quantidade = 1 }
            ]
        });

        Assert.Equal(1, handler.RequestCount);
        using var json = JsonDocument.Parse(handler.LastBody!);
        Assert.Equal(2, json.RootElement.GetProperty("itens").GetArrayLength());
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "Pagamento inválido")]
    [InlineData(HttpStatusCode.NotFound, "Item ausente")]
    [InlineData(HttpStatusCode.Conflict, "Estoque insuficiente")]
    public async Task RegistrarVendaAsync_PreservaMensagemDeErroDoBackend(HttpStatusCode status, string error)
    {
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent($$"""{"error":"{{error}}"}""", Encoding.UTF8, "application/json")
        }));
        using var http = CreateClient(handler);
        var service = new VendasService(http);

        var exception = await Assert.ThrowsAsync<VendaApiException>(() =>
            service.RegistrarVendaAsync(new RegistrarVendaRequest { FormaId = 1, Itens = [] }));

        Assert.Equal(status, exception.StatusCode);
        Assert.Equal(error, exception.Message);
    }

    [Fact]
    public async Task RegistrarVendaAsync_TraduzFalhaDeConexaoSemExporDetalhesInternos()
    {
        var handler = new StubHandler((_, _) =>
            Task.FromException<HttpResponseMessage>(new HttpRequestException("socket detail")));
        using var http = CreateClient(handler);
        var service = new VendasService(http);

        var exception = await Assert.ThrowsAsync<VendaApiException>(() =>
            service.RegistrarVendaAsync(new RegistrarVendaRequest { FormaId = 1, Itens = [] }));

        Assert.Null(exception.StatusCode);
        Assert.Contains("conectar", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("socket detail", exception.Message);
    }

    private static HttpClient CreateClient(StubHandler handler)
        => new(handler) { BaseAddress = new Uri("https://api.example.test/") };

    private sealed class StubHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            LastRequest = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return await send(request, cancellationToken);
        }
    }

internal static class VendasServiceTestAdapter
{
    public static Task RegistrarVendaAsync(this VendasService service, RegistrarVendaRequest request)
    {
        return service.RegistrarVendaAsync(new PendingVendaAttempt(
            Guid.NewGuid(), request, PendingVendaState.Submitted, DateTime.UtcNow));
    }
}
}
