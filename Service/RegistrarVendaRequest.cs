namespace curitibano.blazor.junino.Service;

public sealed class RegistrarVendaRequest
{
    public int FormaId { get; init; }
    public IReadOnlyList<RegistrarVendaItemRequest> Itens { get; init; } = Array.Empty<RegistrarVendaItemRequest>();
}

public sealed class RegistrarVendaItemRequest
{
    public int ItemId { get; init; }
    public int Quantidade { get; init; }
}
