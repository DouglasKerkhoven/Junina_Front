namespace curitibano.blazor.junino.Service;

public enum PendingVendaState
{
    Submitted = 0,
    ResultadoIncerto = 1,
    FalhaDefinitiva = 2
}

public sealed record PendingVendaAttempt(
    Guid IdempotencyKey,
    RegistrarVendaRequest Request,
    PendingVendaState State,
    DateTime CreatedAtUtc,
    string? LastKnownError = null,
    string? OwnerIdentity = null);

public sealed record VendaAttemptResult(
    bool Confirmed,
    bool ResultUncertain,
    bool PendingRetained,
    string? Message,
    string? Warning);
