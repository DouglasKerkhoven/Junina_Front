using System.Net;
using curitibano.blazor.junino.Service;
using Xunit;

namespace curitibano.blazor.junino.Tests;

public sealed class ItemServiceTests
{
    [Fact]
    public async Task DesativarEnviaDeleteNaRotaCorreta()
    {
        var handler = new Handler(HttpStatusCode.OK);
        var service = CreateService(handler);
        await service.Desativar(17);
        Assert.Equal(HttpMethod.Delete, handler.Method);
        Assert.Equal("/api/item/id/17", handler.Uri!.AbsolutePath);
    }

    [Fact]
    public async Task DesativarAceitaHttp200()
    {
        await CreateService(new Handler(HttpStatusCode.OK)).Desativar(1);
    }

    [Fact]
    public async Task DesativarPropaga404ParaIdentificarItemAusente()
    {
        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            CreateService(new Handler(HttpStatusCode.NotFound)).Desativar(8));
        Assert.Equal(HttpStatusCode.NotFound, error.StatusCode);
    }

    [Fact]
    public async Task DesativarPropagaErroHttpInesperado()
    {
        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            CreateService(new Handler(HttpStatusCode.InternalServerError)).Desativar(8));
        Assert.Equal(HttpStatusCode.InternalServerError, error.StatusCode);
    }

    [Fact]
    public void TelaAguardaConfirmacaoAntesDeAtualizarListagem()
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Components/Itens.razor"));
        var source = File.ReadAllText(path);
        var method = source[source.IndexOf("private async Task ConfirmarDesativacao", StringComparison.Ordinal)..];
        Assert.Contains("await ItemService.Desativar(itemParaDesativar.Id);", method);
        Assert.Contains("itens = await ItemService.ObterTodos();", method);
        Assert.True(method.IndexOf("await ItemService.Desativar", StringComparison.Ordinal) <
                    method.IndexOf("itens = await ItemService.ObterTodos()", StringComparison.Ordinal));
        Assert.Contains("O item não foi encontrado", method);
    }

    private static ItemService CreateService(Handler handler)
        => new(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") });

    private sealed class Handler(HttpStatusCode status) : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public Uri? Uri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }
}