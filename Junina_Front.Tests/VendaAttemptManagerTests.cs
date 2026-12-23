using System.Net;
using curitibano.blazor.junino.Service;
using Xunit;

namespace curitibano.blazor.junino.Tests;

public sealed class VendaAttemptManagerTests
{
    [Fact]
    public async Task ResultadoIncertoMantemSnapshotEReenviaComMesmaChave()
    {
        var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") };
        var store = new MemoryStore();
        var manager = new VendaAttemptManager(new VendasService(client), store);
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

    [Fact]
    public async Task RejeicaoDefinitivaLimpaTentativa()
    {
        var handler = new SequenceHandler(HttpStatusCode.Conflict);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") };
        var store = new MemoryStore();
        var manager = new VendaAttemptManager(new VendasService(client), store);
        var attempt = await manager.CriarAsync(Request());

        var result = await manager.ReenviarAsync(attempt.IdempotencyKey);

        Assert.False(result.Confirmed);
        Assert.False(result.ResultUncertain);
        Assert.False(result.PendingRetained);
        Assert.Null(await store.LoadAsync());
    }

    private static RegistrarVendaRequest Request() => new()
    {
        FormaId = 2,
        Itens = new[] { new RegistrarVendaItemRequest { ItemId = 41, Quantidade = 3 } }
    };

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