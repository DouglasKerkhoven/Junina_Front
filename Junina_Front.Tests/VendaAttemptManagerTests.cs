using System.Net;
using curitibano.blazor.junino.Service;
using Xunit;

namespace curitibano.blazor.junino.Tests;

public sealed class VendaAttemptManagerTests
{
    [Fact]
    public void BotaoReenvioIndividualPermaneceAtivoComTentativaRecuperavel()
    {
        var componentPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "../../../../Components/ItemBaixa.razor"));
        var source = File.ReadAllText(componentPath);

        Assert.Contains("disabled=\"@(!StorageLoaded || Enviando)\">Reenviar com a mesma chave", source);
        Assert.Contains("Pending is not null || item is null", source);
    }

    [Fact]
    public async Task ResultadoIncertoMantemSnapshotEReenviaComMesmaChave()
    {
        var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") };
        var store = new MemoryStore();
        var manager = new VendaAttemptManager(new VendasService(client), store, new TestSaleIdentity());
        var attempt = await manager.CriarAsync(Request());

        var first = await manager.ReenviarAsync(attempt.IdempotencyKey);
        var stillPending = await store.LoadAsync();
        var second = await manager.ReenviarAsync(attempt.IdempotencyKey);

        Assert.True(first.ResultUncertain);
        Assert.True(first.PendingRetained);
        Assert.NotNull(stillPending);
        Assert.Equal(attempt.IdempotencyKey, stillPending.IdempotencyKey);
        Assert.Equal(attempt.Request.FormaId, stillPending.Request.FormaId);
        Assert.Equal(attempt.Request.Itens[0].Quantidade, stillPending.Request.Itens[0].Quantidade);
        Assert.True(second.Confirmed);
        Assert.Null(await store.LoadAsync());
        Assert.Equal(2, handler.Keys.Count);
        Assert.All(handler.Keys, key => Assert.Equal(attempt.IdempotencyKey, key));
        Assert.Equal(handler.Bodies[0], handler.Bodies[1]);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Conflict)]
    public async Task RejeicaoDefinitivaLimpaTentativa(HttpStatusCode status)
    {
        var handler = new SequenceHandler(status);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") };
        var store = new MemoryStore();
        var manager = new VendaAttemptManager(new VendasService(client), store, new TestSaleIdentity());
        var attempt = await manager.CriarAsync(Request());

        var result = await manager.ReenviarAsync(attempt.IdempotencyKey);

        Assert.False(result.Confirmed);
        Assert.False(result.ResultUncertain);
        Assert.False(result.PendingRetained);
        Assert.Null(await store.LoadAsync());
    }

    [Fact]
    public async Task FalhaDeConexaoMantemTentativaEPermiteReenvioComMesmaChave()
    {
        var handler = new ConnectionThenSuccessHandler();
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") };
        var store = new MemoryStore();
        var manager = new VendaAttemptManager(new VendasService(client), store, new TestSaleIdentity());
        var attempt = await manager.CriarAsync(Request());

        var first = await manager.ReenviarAsync(attempt.IdempotencyKey);
        var recovered = await manager.RecuperarAsync();
        var second = await manager.ReenviarAsync(attempt.IdempotencyKey);

        Assert.True(first.ResultUncertain);
        Assert.True(first.PendingRetained);
        Assert.NotNull(recovered);
        Assert.Equal(attempt.IdempotencyKey, recovered.IdempotencyKey);
        Assert.True(second.Confirmed);
        Assert.Null(await manager.RecuperarAsync());
        Assert.Equal(new[] { attempt.IdempotencyKey, attempt.IdempotencyKey }, handler.Keys);
        Assert.Equal(handler.Bodies[0], handler.Bodies[1]);
    }

    [Fact]
    public async Task AnotherUserCannotReplayOrReplacePendingSale()
    {
        var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") };
        var store = new MemoryStore();
        var identity = new TestSaleIdentity();
        var manager = new VendaAttemptManager(new VendasService(client), store, identity);
        var attempt = await manager.CriarAsync(Request());
        Assert.True((await manager.ReenviarAsync(attempt.IdempotencyKey)).ResultUncertain);
        identity.Owner = "issuer:user-b";
        await Assert.ThrowsAsync<InvalidOperationException>(() => manager.RecuperarAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => manager.ReenviarAsync(attempt.IdempotencyKey));
        Assert.Single(handler.Keys);
        identity.Owner = "issuer:user-a";
        Assert.True((await manager.ReenviarAsync(attempt.IdempotencyKey)).Confirmed);
        Assert.Equal(new[] { attempt.IdempotencyKey, attempt.IdempotencyKey }, handler.Keys);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task LostPermissionOrSessionKeepsOriginalAttempt(HttpStatusCode status)
    {
        var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, status, HttpStatusCode.OK);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") };
        var store = new MemoryStore();
        var manager = new VendaAttemptManager(new VendasService(client), store, new TestSaleIdentity());
        var attempt = await manager.CriarAsync(Request());
        Assert.True((await manager.ReenviarAsync(attempt.IdempotencyKey)).PendingRetained);
        var denied = await manager.ReenviarAsync(attempt.IdempotencyKey);
        Assert.False(denied.Confirmed);
        Assert.True(denied.PendingRetained);
        Assert.Equal(attempt.IdempotencyKey, (await manager.RecuperarAsync())!.IdempotencyKey);
        Assert.True((await manager.ReenviarAsync(attempt.IdempotencyKey)).Confirmed);
        Assert.All(handler.Keys, key => Assert.Equal(attempt.IdempotencyKey, key));
        Assert.All(handler.Bodies, body => Assert.Equal(handler.Bodies[0], body));
    }

    private static RegistrarVendaRequest Request() => new()
    {
        FormaId = 2,
        Itens = new[] { new RegistrarVendaItemRequest { ItemId = 41, Quantidade = 3 } }
    };

    private sealed class TestSaleIdentity : IPendingSaleIdentity
    {
        public string Owner { get; set; } = "issuer:user-a";
        public Task<string> GetAsync() => Task.FromResult(Owner);
    }

    private sealed class MemoryStore : IPendingVendaStore
    {
        private PendingVendaAttempt? _attempt;
        public Task<PendingVendaAttempt?> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(_attempt);
        public Task SaveAsync(PendingVendaAttempt attempt, CancellationToken cancellationToken = default)
        {
            _attempt = attempt;
            return Task.CompletedTask;
        }
        public Task ClearAsync(CancellationToken cancellationToken = default)
        {
            _attempt = null;
            return Task.CompletedTask;
        }
    }

    private sealed class ConnectionThenSuccessHandler : HttpMessageHandler
    {
        private int _calls;
        public List<Guid> Keys { get; } = [];
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Keys.Add(Guid.Parse(request.Headers.GetValues("Idempotency-Key").Single()));
            Bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            if (_calls++ == 0) throw new HttpRequestException("connection interrupted");
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class SequenceHandler(params HttpStatusCode[] statuses) : HttpMessageHandler
    {
        private int _index;
        public List<Guid> Keys { get; } = [];
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Keys.Add(Guid.Parse(request.Headers.GetValues("Idempotency-Key").Single()));
            Bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            var status = statuses[_index++];
            return new HttpResponseMessage(status);
        }
    }
}