using MediaLib.Web.Composants;
using Microsoft.AspNetCore.Authorization;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveWebAssemblyComponents();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(MediaLib.Web.Client._Imports).Assembly)
    // Ce serveur ne fait qu'héberger l'application WebAssembly (sans pré-rendu) : il ne connaît pas
    // l'utilisateur, dont le jeton est stocké dans le navigateur. Les attributs [Authorize] des pages
    // sont appliqués côté client par <AuthorizeRouteView>, et les données sont protégées par l'API.
    .Finally(endpoint =>
    {
        foreach (var meta in endpoint.Metadata.OfType<IAuthorizeData>().Cast<object>().ToList())
            endpoint.Metadata.Remove(meta);
    });

app.Run();
