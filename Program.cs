using curitibano.blazor.junino.Components;
using curitibano.blazor.junino.Service;
using curitibano.blazor.junino.Security;
using curitibano.blazor.junino.Security.Tenancy;
using Microsoft.AspNetCore.Components.Authorization;

namespace curitibano.blazor.junino;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // Add services to the container.
        builder.Services.AddRazorComponents()
            .AddInteractiveServerComponents();
        builder.Services.AddCascadingAuthenticationState();
        builder.Services.AddFrontendSecurity(builder.Configuration, builder.Environment);
        var apiUrl = builder.Configuration["URL_JUNINA_API"]
             ?? builder.Configuration["URL_JUNINA_API/"]
             ?? Environment.GetEnvironmentVariable("URL_JUNINA_API")
             ?? Environment.GetEnvironmentVariable("URL_JUNINA_API/")
             ?? "http://localhost:5000/";

        if (!Uri.TryCreate(apiUrl, UriKind.Absolute, out var apiBaseAddress))
        {
            throw new InvalidOperationException("A configuração URL_JUNINA_API deve ser uma URL absoluta.");
        }

        if (apiBaseAddress.UserInfo.Length != 0 || apiBaseAddress.Query.Length != 0 || apiBaseAddress.Fragment.Length != 0)
            throw new InvalidOperationException("A URL da API não pode conter credenciais, query ou fragmento.");

        if (!apiBaseAddress.AbsoluteUri.EndsWith("/", StringComparison.Ordinal))
        {
            apiBaseAddress = new Uri(apiBaseAddress.AbsoluteUri + "/");
        }

        if (apiBaseAddress.Scheme != Uri.UriSchemeHttps
            && !(builder.Environment.IsDevelopment() && apiBaseAddress.Scheme == Uri.UriSchemeHttp && apiBaseAddress.IsLoopback))
            throw new InvalidOperationException("A API deve usar HTTPS. HTTP é permitido apenas em loopback durante desenvolvimento.");

        builder.Services.AddScoped(services =>
        {
            var handler = new CircuitBearerHandler(
                services.GetRequiredService<AuthenticationStateProvider>(),
                services.GetRequiredService<UserTokenStore>(), apiBaseAddress)
            {
                InnerHandler = CircuitBearerHandler.CreateTransport()
            };
            return new HttpClient(handler) { BaseAddress = apiBaseAddress };
        });


        if (builder.Configuration.GetValue<bool>("TenantContext:Enabled") && !builder.Environment.IsEnvironment("Homologation"))
            throw new InvalidOperationException("Tenant context requires Homologation.");
        builder.Services.AddScoped<ITenantClient, TenantClient>();
        builder.Services.AddScoped<GranularAuthorizationClient>();
        builder.Services.AddScoped<IGranularAuthorizationClient>(s => s.GetRequiredService<GranularAuthorizationClient>());
        builder.Services.AddScoped<TenantSelectionState>();
        builder.Services.AddScoped<PermissionClient>();
        builder.Services.AddScoped<ItemService>(); 
        builder.Services.AddScoped<VendasService>();
        builder.Services.AddScoped<IPendingSaleIdentity, CircuitSaleIdentity>();
        builder.Services.AddScoped<IPendingVendaStore, SessionPendingVendaStore>();
        builder.Services.AddScoped<VendaAttemptManager>();


        builder.Services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy =>
            {
                policy.WithOrigins("https://localhost:7000") // URL da app Blazor
                      .AllowAnyMethod()
                      .AllowAnyHeader();
            });
        });




        var app = builder.Build();

        app.UseCors();

        // Configure the HTTP request pipeline.
        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler("/Error");
            // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
            app.UseHsts();
        }

        app.UseHttpsRedirection();
        app.UseWebSockets();
        app.Use(async (context, next) =>
        {
            if (context.WebSockets.IsWebSocketRequest &&
                !BrowserOrigin.IsSameOrigin(context.Request.Scheme, context.Request.Host, context.Request.Headers.Origin.ToString()))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            context.Response.OnStarting(() =>
            {
                context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                context.Response.Headers["X-Frame-Options"] = "DENY";
                context.Response.Headers["Referrer-Policy"] = "no-referrer";
                context.Response.Headers["Content-Security-Policy"] = "frame-ancestors 'none'; base-uri 'self'; object-src 'none'";
                if (context.User.Identity?.IsAuthenticated == true || context.Request.Path.StartsWithSegments("/account"))
                    context.Response.Headers.CacheControl = "no-store";
                return Task.CompletedTask;
            });
            await next();
        });

        app.UseAuthentication();
        app.UseAccountLogin();
        app.UseAuthorization();
        app.UseAntiforgery();

        app.MapAccountEndpoints();

        app.MapStaticAssets();
        app.MapRazorComponents<App>()
            .AddInteractiveServerRenderMode()
            .RequireAuthorization();

        app.Run();
    }
}

