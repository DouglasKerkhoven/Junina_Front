using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Caching.Memory;

namespace curitibano.blazor.junino.Security;

public sealed class FrontendIdentitySettings
{
    public string? Authority { get; init; }
    public string? ClientId { get; init; }
    public string? ClientSecret { get; init; }
    public string? ApiScope { get; init; }
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Authority)
        && !string.IsNullOrWhiteSpace(ClientId)
        && !string.IsNullOrWhiteSpace(ClientSecret)
        && !string.IsNullOrWhiteSpace(ApiScope);
}

public sealed class UserTokenStore(IMemoryCache cache)
{
    public const string SessionClaim = "urn:junina:session";

    public string Add(string accessToken, DateTimeOffset expiresAt)
    {
        var id = Guid.NewGuid().ToString("N");
        cache.Set(id, new TokenEntry(accessToken), expiresAt);
        return id;
    }

    public string? Get(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true) return null;
        var id = principal.FindFirstValue(SessionClaim);
        return id is not null && cache.TryGetValue<TokenEntry>(id, out var entry)
            ? entry?.AccessToken : null;
    }

    public void Remove(ClaimsPrincipal principal)
    {
        var id = principal.FindFirstValue(SessionClaim);
        if (id is not null) cache.Remove(id);
    }

    private sealed class TokenEntry(string accessToken)
    {
        public string AccessToken { get; } = accessToken;
    }
}

public static class FrontendSecurity
{
    public static IServiceCollection AddFrontendSecurity(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var settings = new FrontendIdentitySettings
        {
            Authority = configuration["Authentication:Authority"],
            ClientId = configuration["Authentication:ClientId"],
            ClientSecret = configuration["Authentication:ClientSecret"],
            ApiScope = configuration["Authentication:ApiScope"]
        };
        var allowHttp = environment.IsDevelopment() && configuration.GetValue<bool>("Authentication:AllowHttpMetadata");
        if (!string.IsNullOrWhiteSpace(settings.Authority)
            && (!Uri.TryCreate(settings.Authority, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttps
                    && !(allowHttp && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))))
            throw new InvalidOperationException("A autoridade OIDC deve usar HTTPS. HTTP local exige Development e AllowHttpMetadata.");

        services.AddSingleton(settings);
        services.AddMemoryCache();
        services.AddSingleton<UserTokenStore>();
        services.AddAntiforgery();
        services.AddAuthentication(options =>
        {
            options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        })
        .AddCookie(options =>
        {
            options.LoginPath = "/account/login";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.SlidingExpiration = false;
            options.Events.OnValidatePrincipal = context =>
            {
                var store = context.HttpContext.RequestServices.GetRequiredService<UserTokenStore>();
                if (context.Principal is null || store.Get(context.Principal) is null)
                    context.RejectPrincipal();
                return Task.CompletedTask;
            };
        })
        .AddOpenIdConnect(options =>
        {
            if (!string.IsNullOrWhiteSpace(settings.Authority)) options.Authority = settings.Authority;
            options.ClientId = settings.ClientId ?? "unconfigured";
            options.ClientSecret = settings.ClientSecret;
            options.RequireHttpsMetadata = !allowHttp;
            options.ResponseType = "code";
            options.UsePkce = true;
            options.SaveTokens = true;
            options.Scope.Clear();
            options.Scope.Add("openid");
            options.Scope.Add("profile");
            if (!string.IsNullOrWhiteSpace(settings.ApiScope)) options.Scope.Add(settings.ApiScope);
            options.Events.OnTicketReceived = context =>
            {
                var properties = context.Properties;
                var token = properties?.GetTokenValue("access_token");
                var expiry = properties?.GetTokenValue("expires_at");
                if (context.Principal?.Identity is not ClaimsIdentity identity
                    || string.IsNullOrWhiteSpace(token)
                    || !DateTimeOffset.TryParse(expiry, CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiresAt)
                    || expiresAt <= DateTimeOffset.UtcNow.AddSeconds(30))
                {
                    context.Fail("O provedor não retornou um access token com validade suficiente.");
                    return Task.CompletedTask;
                }
                var store = context.HttpContext.RequestServices.GetRequiredService<UserTokenStore>();
                foreach (var claim in identity.FindAll(UserTokenStore.SessionClaim).ToArray()) identity.RemoveClaim(claim);
                identity.AddClaim(new Claim(UserTokenStore.SessionClaim, store.Add(token, expiresAt.AddSeconds(-30))));
                // Keep access and refresh tokens out of the browser's authentication cookie.
                properties!.StoreTokens(Array.Empty<AuthenticationToken>());
                return Task.CompletedTask;
            };
        });
        services.AddAuthorization();
        return services;
    }

    public static void MapAccountEndpoints(this WebApplication app)
    {
        app.MapGet("/account/login", (FrontendIdentitySettings settings) =>
        {
            if (!settings.IsConfigured)
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            return Results.Challenge(new AuthenticationProperties { RedirectUri = "/" },
                new[] { OpenIdConnectDefaults.AuthenticationScheme });
        }).AllowAnonymous();

        app.MapPost("/account/logout", async (HttpContext context, IAntiforgery antiforgery, UserTokenStore store) =>
        {
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                return Results.BadRequest();
            }
            store.Remove(context.User);
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Redirect("/account/signed-out");
        }).RequireAuthorization();

        app.MapGet("/account/signed-out", () => Results.Content(
            "<p>Sessão encerrada.</p><a href=\"/account/login\">Entrar novamente</a>", "text/html"))
            .AllowAnonymous();
    }
}

public sealed class CircuitBearerHandler(
    AuthenticationStateProvider authenticationState, UserTokenStore tokens, Uri apiBase) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var target = request.RequestUri;
        if (target is null || !target.IsAbsoluteUri
            || !string.Equals(target.GetLeftPart(UriPartial.Authority), apiBase.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("O token só pode ser enviado à API configurada.");

        var user = (await authenticationState.GetAuthenticationStateAsync()).User;
        var token = tokens.Get(user);
        if (token is null)
            throw new HttpRequestException("Sua sessão expirou. Renove a sessão para continuar.");

        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return await base.SendAsync(request, cancellationToken);
    }
}
