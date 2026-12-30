using System.Net.Http.Json;

namespace curitibano.blazor.junino.Service;

public class ItemService
{
    private readonly HttpClient _http;

    public ItemService(HttpClient http)
    {
        _http = http;
    }

    public async Task<List<Item>> ObterTodos(CancellationToken cancellationToken = default)
    {
        return await _http.GetFromJsonAsync<List<Item>>("api/item", cancellationToken) ?? [];
    }

    public async Task<Item?> ObterPorId(int id, CancellationToken cancellationToken = default)
    {
        return await _http.GetFromJsonAsync<Item>($"api/item/id/{id}", cancellationToken);
    }

    public async Task Adicionar(Item item, CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsJsonAsync("api/item", item, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task Desativar(int id, CancellationToken cancellationToken = default)
    {
        using var response = await _http.DeleteAsync($"api/item/id/{id}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task Atualizar(Item item, CancellationToken cancellationToken = default)
    {
        using var response = await _http.PatchAsJsonAsync($"api/item/id/{item.Id}", item, cancellationToken);
        response.EnsureSuccessStatusCode();
    }
}

public class Item
{
    public int Id { get; set; }
    public string Descricao { get; set; } = string.Empty;
    public decimal Valor { get; set; }
    public int Quantidade { get; set; }
}
