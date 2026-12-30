using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace curitibano.blazor.junino.Security;

public static class UiPermissions
{
    public const string ItemsRead = "items.read";
    public const string ItemsCreate = "items.create";
    public const string ItemsUpdate = "items.update";
    public const string ItemsDeactivate = "items.deactivate";
    public const string SalesCreate = "sales.create";
    public const string PaymentMethodsRead = "payment-methods.read";
    public const string ReportsRead = "reports.read";
}

[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class RequiresPermissionsAttribute(params string[] permissions) : Attribute
{
    public IReadOnlyList<string> Permissions { get; } = Array.AsReadOnly(permissions);
}

public enum PermissionStatus { Available, Unauthenticated, Forbidden, Unavailable }

public sealed record PermissionSnapshot(PermissionStatus Status, IReadOnlySet<string> Permissions)
{
    public bool Allows(params string[] required) =>
        Status == PermissionStatus.Available && required.All(Permissions.Contains);

    public static PermissionSnapshot Empty(PermissionStatus status) => new(status, new HashSet<string>());
}

public sealed class SessionExpiredException() : HttpRequestException("Sua sessão expirou. Renove a sessão para continuar.") { }

public sealed class PermissionClient(HttpClient http)
{
    private sealed record PermissionResponse(string[]? Permissions);

    // No browser storage or cross-request cache. The API resolves the current principal each time.
    public async Task<PermissionSnapshot> GetAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http.GetAsync("api/me/permissions", cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                return PermissionSnapshot.Empty(PermissionStatus.Unauthenticated);
            if (response.StatusCode == HttpStatusCode.Forbidden)
                return PermissionSnapshot.Empty(PermissionStatus.Forbidden);
            if (!response.IsSuccessStatusCode)
                return PermissionSnapshot.Empty(PermissionStatus.Unavailable);
            var body = await response.Content.ReadFromJsonAsync<PermissionResponse>(cancellationToken);
            return body?.Permissions is { } permissions
                ? new(PermissionStatus.Available, permissions.ToHashSet(StringComparer.Ordinal))
                : PermissionSnapshot.Empty(PermissionStatus.Unavailable);
        }
        catch (SessionExpiredException) { return PermissionSnapshot.Empty(PermissionStatus.Unauthenticated); }
        catch (HttpRequestException) { return PermissionSnapshot.Empty(PermissionStatus.Unavailable); }
        catch (JsonException) { return PermissionSnapshot.Empty(PermissionStatus.Unavailable); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { return PermissionSnapshot.Empty(PermissionStatus.Unavailable); }
    }
}
