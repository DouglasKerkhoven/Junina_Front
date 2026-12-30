using System.Net;
using System.Net.Http.Json;

namespace curitibano.blazor.junino.Security.Tenancy;

public sealed record AuthorizedScope(string Kind, Guid Id, string[] Permissions);
public sealed record GranularReply(HttpStatusCode Status, AuthorizedScope[] Scopes);
public interface IGranularAuthorizationClient
{
    Task<GranularReply> ScopesAsync(Guid tenant, CancellationToken ct);
    Task<HttpStatusCode> CreateAsync(Guid tenant, Guid company, string sku, CancellationToken ct);
}
public sealed class GranularAuthorizationClient(HttpClient http) : IGranularAuthorizationClient
{
    private static HttpRequestMessage Request(HttpMethod method, string path, Guid tenant)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-Tenant-Id", tenant.ToString("D"));
        return request;
    }
    public async Task<GranularReply> ScopesAsync(Guid tenant, CancellationToken ct)
    {
        try {
            using var request = Request(HttpMethod.Get, "api/lab/authorization/scopes", tenant);
            using var response = await http.SendAsync(request, ct);
            var scopes = response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<AuthorizedScope[]>(ct) : null;
            return new(response.StatusCode, scopes ?? []);
        } catch (curitibano.blazor.junino.Security.SessionExpiredException) { return new(HttpStatusCode.Unauthorized, []); }
        catch (HttpRequestException) { return new(HttpStatusCode.ServiceUnavailable, []); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new(HttpStatusCode.ServiceUnavailable, []); }
        catch (System.Text.Json.JsonException) { return new(HttpStatusCode.ServiceUnavailable, []); }
    }
    public async Task<HttpStatusCode> CreateAsync(Guid tenant, Guid company, string sku, CancellationToken ct)
    {
        try {
            using var request = Request(HttpMethod.Post, $"api/lab/authorization/companies/{company:D}/products", tenant);
            request.Content = JsonContent.Create(new { sku });
            using var response = await http.SendAsync(request, ct);
            return response.StatusCode;
        } catch (curitibano.blazor.junino.Security.SessionExpiredException) { return HttpStatusCode.Unauthorized; }
        catch (HttpRequestException) { return HttpStatusCode.ServiceUnavailable; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return HttpStatusCode.ServiceUnavailable; }
    }
}

// One instance per component/circuit. Old responses cannot populate a new selection.
public sealed class GranularAuthorizationState(IGranularAuthorizationClient client) : IDisposable
{
    private CancellationTokenSource? operation;
    private long generation;
    private Guid? tenant;
    public AuthorizedScope[] Scopes { get; private set; } = [];
    public HttpStatusCode Status { get; private set; }
    public bool Busy { get; private set; }
    public event Action? Changed;
    private (long Version, CancellationToken Token) Begin(Guid id)
    {
        operation?.Cancel(); operation?.Dispose();
        operation = new();
        tenant = id; Scopes = []; Status = 0; Busy = true;
        var version = ++generation;
        Changed?.Invoke();
        return (version, operation.Token);
    }
    public async Task SwitchAsync(Guid id, bool refresh = false)
    {
        if (tenant == id && !refresh) return;
        var (version, ct) = Begin(id);
        try {
            var reply = await client.ScopesAsync(id, ct);
            if (version != generation) return;
            Status = reply.Status;
            Scopes = (int)reply.Status == 200 ? reply.Scopes : [];
        } catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally { if (version == generation) { Busy = false; Changed?.Invoke(); } }
    }
    public async Task CreateAsync(Guid company, string sku)
    {
        if (Busy || tenant is not { } id || !Scopes.Any(s => s.Kind == "Company" && s.Id == company &&
            s.Permissions.Contains("product.create", StringComparer.Ordinal))) return;
        var (version, ct) = Begin(id);
        try {
            var status = await client.CreateAsync(id, company, sku, ct);
            if (version != generation) return;
            // Revalidate visible permissions after every write outcome.
            var reply = await client.ScopesAsync(id, ct);
            if (version != generation) return;
            Status = (int)reply.Status == 200 ? status : reply.Status;
            Scopes = (int)reply.Status == 200 ? reply.Scopes : [];
        } catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally { if (version == generation) { Busy = false; Changed?.Invoke(); } }
    }
    public void Dispose() { ++generation; operation?.Cancel(); operation?.Dispose(); operation = null; Scopes = []; tenant = null; }
}
