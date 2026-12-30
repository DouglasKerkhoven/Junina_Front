using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Components.Authorization;

namespace curitibano.blazor.junino.Service;

public interface IPendingSaleIdentity
{
    Task<string> GetAsync();
}

public sealed class CircuitSaleIdentity(AuthenticationStateProvider state) : IPendingSaleIdentity
{
    public const string OwnerClaim = "urn:junina:sale-owner";

    public static string Fingerprint(string issuer, string subject) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(issuer + "\0" + subject)));

    public async Task<string> GetAsync()
    {
        var principal = (await state.GetAuthenticationStateAsync()).User;
        var owner = principal.FindFirst(OwnerClaim)?.Value;
        if (principal.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(owner))
            throw new InvalidOperationException("A sessão não possui identidade válida para a venda.");
        return owner;
    }
}
