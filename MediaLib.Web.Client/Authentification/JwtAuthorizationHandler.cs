using System.Net;
using System.Net.Http.Headers;

namespace MediaLib.Web.Client.Authentification;

/// <summary>
/// DelegatingHandler du HttpClient « Api » : ajoute l'en-tête Authorization: Bearer,
/// et en cas de 401 tente UN rafraîchissement du jeton puis rejoue la requête.
/// </summary>
public sealed class JwtAuthorizationHandler(SessionService session) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var token = await session.ObtenirAccessTokenAsync();
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var reponse = await base.SendAsync(request, ct);

        if (reponse.StatusCode == HttpStatusCode.Unauthorized && token is not null
            && await session.RafraichirAsync(jetonRejete: token))
        {
            var nouveau = await session.ObtenirAccessTokenAsync();
            if (nouveau is not null)
            {
                reponse.Dispose();
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", nouveau);
                reponse = await base.SendAsync(request, ct);
            }
        }
        return reponse;
    }
}
