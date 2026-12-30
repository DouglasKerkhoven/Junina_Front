namespace curitibano.blazor.junino.Service;

public sealed class VendaAttemptManager
{
    private readonly VendasService _vendasService;
    private readonly IPendingVendaStore _store;
    private readonly IPendingSaleIdentity _identity;

    public VendaAttemptManager(VendasService vendasService, IPendingVendaStore store, IPendingSaleIdentity identity)
    {
        _vendasService = vendasService;
        _store = store;
        _identity = identity;
    }

    public async Task<PendingVendaAttempt?> RecuperarAsync(CancellationToken cancellationToken = default)
    {
        var attempt = await _store.LoadAsync(cancellationToken);
        if (attempt is not null && attempt.OwnerIdentity != await _identity.GetAsync())
            throw new InvalidOperationException("A tentativa pendente pertence a outra identidade ou não possui identificação.");
        return attempt;
    }

    public async Task<PendingVendaAttempt> CriarAsync(
        RegistrarVendaRequest request,
        CancellationToken cancellationToken = default)
    {
        if (await _store.LoadAsync(cancellationToken) is not null)
        {
            throw new InvalidOperationException("Já existe uma tentativa de venda pendente nesta sessão.");
        }

        var frozenRequest = new RegistrarVendaRequest
        {
            FormaId = request.FormaId,
            Itens = request.Itens
                .Select(item => new RegistrarVendaItemRequest { ItemId = item.ItemId, Quantidade = item.Quantidade })
                .ToArray()
        };
        var attempt = new PendingVendaAttempt(
            Guid.NewGuid(),
            frozenRequest,
            PendingVendaState.Submitted,
            DateTime.UtcNow,
            OwnerIdentity: await _identity.GetAsync());
        await _store.SaveAsync(attempt, cancellationToken);
        return attempt;
    }

    public async Task<VendaAttemptResult> ReenviarAsync(
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        var attempt = await RecuperarAsync(cancellationToken);
        if (attempt is null || attempt.IdempotencyKey != idempotencyKey)
        {
            throw new InvalidOperationException("A tentativa pendente mudou ou não está mais disponível.");
        }

        if (attempt.State == PendingVendaState.FalhaDefinitiva)
        {
            return new VendaAttemptResult(false, false, true, attempt.LastKnownError, null);
        }

        try
        {
            await _vendasService.RegistrarVendaAsync(attempt, cancellationToken);
        }
        catch (VendaApiException exception)
        {
            if (exception.ResultadoIncerto)
            {
                try
                {
                    await _store.SaveAsync(attempt with
                    {
                        State = PendingVendaState.ResultadoIncerto,
                        LastKnownError = exception.Message
                    }, cancellationToken);
                }
                catch
                {
                    // A tentativa já foi salva antes do POST. Se esta atualização falhar,
                    // a chave e o corpo originais continuam disponíveis para reenvio.
                }

                return new VendaAttemptResult(false, true, true, exception.Message, null);
            }

            try
            {
                await _store.ClearAsync(cancellationToken);
                return new VendaAttemptResult(false, false, false, exception.Message, null);
            }
            catch
            {
                var rejectedAttempt = attempt with
                {
                    State = PendingVendaState.FalhaDefinitiva,
                    LastKnownError = exception.Message
                };
                try
                {
                    await _store.SaveAsync(rejectedAttempt, cancellationToken);
                }
                catch
                {
                    // Manter a tentativa anterior é seguro: o retry conserva a mesma chave.
                }

                return new VendaAttemptResult(
                    false,
                    false,
                    true,
                    exception.Message,
                    "Não foi possível limpar a tentativa rejeitada do armazenamento desta sessão. Descarte-a antes de iniciar outra venda.");
            }
        }

        try
        {
            await _store.ClearAsync(cancellationToken);
            return new VendaAttemptResult(true, false, false, null, null);
        }
        catch
        {
            return new VendaAttemptResult(
                true,
                false,
                true,
                null,
                "A venda foi confirmada, mas a tentativa não pôde ser removida do armazenamento desta sessão. A mesma chave continuará protegendo um eventual reenvio.");
        }
    }

    public Task LimparAsync(CancellationToken cancellationToken = default)
        => _store.ClearAsync(cancellationToken);
}
