using System.Globalization;
using curitibano.blazor.junino.Service;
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
            options.MapInboundClaims = false;
            options.ResponseType = "code";
            options.UsePkce = true;
            options.SaveTokens = true;
            options.Scope.Clear();
            options.Scope.Add("openid");
            options.Scope.Add("profile");
            if (!string.IsNullOrWhiteSpace(settings.ApiScope)) options.Scope.Add(settings.ApiScope);
            options.Events.OnRedirectToIdentityProvider = context =>
            {
                if (context.Properties.Items.ContainsKey("junina:reauthenticate"))
                    context.ProtocolMessage.Prompt = "login";
                return Task.CompletedTask;
            };
            options.Events.OnTokenValidated = context =>
            {
                if (context.Principal?.Identity is not ClaimsIdentity identity
                    || string.IsNullOrWhiteSpace(context.SecurityToken.Issuer)
                    || string.IsNullOrWhiteSpace(identity.FindFirst("sub")?.Value))
                {
                    context.Fail("O token de identidade não contém emissor e sujeito.");
                    return Task.CompletedTask;
                }
                foreach (var claim in identity.FindAll(CircuitSaleIdentity.OwnerClaim).ToArray()) identity.RemoveClaim(claim);
                identity.AddClaim(new Claim(CircuitSaleIdentity.OwnerClaim,
                    CircuitSaleIdentity.Fingerprint(context.SecurityToken.Issuer, identity.FindFirst("sub")!.Value)));
                return Task.CompletedTask;
            };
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

    public static void UseAccountLogin(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            if (HttpMethods.IsGet(context.Request.Method) && context.Request.Path == "/account/login")
            {
                var settings = context.RequestServices.GetRequiredService<FrontendIdentitySettings>();
                if (!settings.IsConfigured)
                {
                    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    return;
                }
                var properties = new AuthenticationProperties { RedirectUri = "/" };
                if (string.Equals(context.Request.Query["reauthenticate"].ToString(), "true", StringComparison.OrdinalIgnoreCase))
                    properties.Items["junina:reauthenticate"] = "true";
                await context.ChallengeAsync(OpenIdConnectDefaults.AuthenticationScheme, properties);
                return;
            }
            await next(context);
        });
    }

    public static void MapAccountEndpoints(this WebApplication app)
    {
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
    private readonly Uri _base = ValidateBase(apiBase);

    private static Uri ValidateBase(Uri uri)
    {
        if (!uri.IsAbsoluteUri || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0
            || uri.AbsolutePath.Contains('%') || uri.OriginalString.Contains('\\'))
            throw new ArgumentException("A base da API deve ser uma URI HTTP válida sem credenciais, query ou fragmento.", nameof(uri));
        return uri;
    }

    public static bool IsAuthorizedTarget(Uri apiBase, Uri? target)
    {
        if (target is null || !target.IsAbsoluteUri || target.UserInfo.Length != 0 || target.Fragment.Length != 0)
            return false;
        if (!string.Equals(target.Scheme, apiBase.Scheme, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(target.IdnHost, apiBase.IdnHost, StringComparison.OrdinalIgnoreCase)
            || target.Port != apiBase.Port)
            return false;

        // Reject ambiguous encodings and navigation before comparing path segments.
        var original = target.OriginalString.Split('?', '#')[0];
        var authorityEnd = original.IndexOf('/', original.IndexOf("://", StringComparison.Ordinal) + 3);
        var authority = authorityEnd < 0 ? original : original[..authorityEnd];
        if (authority.Contains('@')) return false;
        var originalPath = authorityEnd < 0 ? "/" : original[authorityEnd..];
        if (originalPath.Contains('%') || originalPath.Contains('\\') || originalPath.Contains("//") || target.AbsolutePath.Contains('%')
            || originalPath.Split('/').Any(segment => segment is "." or ".."))
            return false;

        var basePath = apiBase.AbsolutePath.TrimEnd('/');
        var path = target.AbsolutePath;
        return basePath.Length == 0 || string.Equals(path, basePath, StringComparison.Ordinal)
            || path.StartsWith(basePath + "/", StringComparison.Ordinal);
    }

    public static HttpClientHandler CreateTransport() => new() { AllowAutoRedirect = false };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!IsAuthorizedTarget(_base, request.RequestUri))
            throw new InvalidOperationException("O token só pode ser enviado ao caminho autorizado da API.");

        var user = (await authenticationState.GetAuthenticationStateAsync()).User;
        var token = tokens.Get(user);
        if (token is null)
            throw new HttpRequestException("Sua sessão expirou. Renove a sessão para continuar.");

        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return await base.SendAsync(request, cancellationToken);
    }
}
