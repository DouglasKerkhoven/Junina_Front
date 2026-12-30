using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace curitibano.blazor.junino.Security.Tenancy;

public sealed record TenantChoice(Guid TenantId, string Name);
public sealed record TenantContextResponse(Guid TenantId, Guid MembershipId, int AuthorizationVersion, Guid CorrelationId);
public enum TenantClientStatus { Success, Denied, Unavailable, Unauthenticated }
public sealed record TenantReply<T>(TenantClientStatus Status, T? Value) where T : class;
public interface ITenantClient
{
    Task<TenantReply<TenantChoice[]>> ListAsync(CancellationToken cancellationToken);
    Task<TenantReply<TenantContextResponse>> ResolveAsync(Guid tenantId, CancellationToken cancellationToken);
}

public sealed class TenantClient(HttpClient http) : ITenantClient
{
    public Task<TenantReply<TenantChoice[]>> ListAsync(CancellationToken cancellationToken) =>
        Get<TenantChoice[]>("api/tenants/me", null, cancellationToken);
    public Task<TenantReply<TenantContextResponse>> ResolveAsync(Guid tenantId, CancellationToken cancellationToken) =>
        Get<TenantContextResponse>("api/tenants/context", tenantId, cancellationToken);

    private async Task<TenantReply<T>> Get<T>(string path, Guid? tenant, CancellationToken ct) where T : class
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            if (tenant is { } id) request.Headers.Add("X-Tenant-Id", id.ToString("D"));
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.Unauthorized) return new(TenantClientStatus.Unauthenticated, null);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
                return new(TenantClientStatus.Denied, null);
            if (!response.IsSuccessStatusCode) return new(TenantClientStatus.Unavailable, null);
            var body = await response.Content.ReadFromJsonAsync<T>(ct);
            return body is null ? new(TenantClientStatus.Unavailable, null) : new(TenantClientStatus.Success, body);
        }
        catch (HttpRequestException) { return new(TenantClientStatus.Unavailable, null); }
        catch (JsonException) { return new(TenantClientStatus.Unavailable, null); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new(TenantClientStatus.Unavailable, null); }
    }
}

