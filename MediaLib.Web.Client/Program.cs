using MediaLib.Shared;
using MediaLib.Web.Client.Authentification;
using MediaLib.Web.Client.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

var apiBaseUrl = builder.Configuration["ApiBaseUrl"] ?? "https://localhost:7215/";

// ---------------------------------------------------------------- Authentification / autorisation
builder.Services.AddAuthorizationCore(o =>
{
    // Mêmes politiques que l'API (utilisables dans <AuthorizeView Policy="...">).
    o.AddPolicy(Politiques.PeutGererCatalogue, p => p.RequireRole(Roles.Bibliothecaire, Roles.Admin));
    o.AddPolicy(Politiques.PeutEmprunter, p => p.RequireRole(Roles.Membre, Roles.Bibliothecaire, Roles.Admin));
    o.AddPolicy(Politiques.EstAdmin, p => p.RequireRole(Roles.Admin));
});
builder.Services.AddCascadingAuthenticationState();

// En WebAssembly, un singleton vit le temps de l'onglet : un seul état de session partagé,
// y compris par les DelegatingHandler créés par IHttpClientFactory dans leur propre scope.
builder.Services.AddSingleton<TokenStore>();
builder.Services.AddSingleton<SessionService>();
builder.Services.AddSingleton<JwtAuthenticationStateProvider>();
builder.Services.AddSingleton<AuthenticationStateProvider>(sp => sp.GetRequiredService<JwtAuthenticationStateProvider>());

// ---------------------------------------------------------------- HttpClient vers l'API
builder.Services.AddTransient<JwtAuthorizationHandler>();
builder.Services.AddHttpClient(ApiClient.NomClient, c => c.BaseAddress = new Uri(apiBaseUrl))
    .AddHttpMessageHandler<JwtAuthorizationHandler>();
builder.Services.AddHttpClient(SessionService.ClientSansJeton, c => c.BaseAddress = new Uri(apiBaseUrl));

builder.Services.AddSingleton<ApiClient>();
builder.Services.AddSingleton<ToastService>();

await builder.Build().RunAsync();
