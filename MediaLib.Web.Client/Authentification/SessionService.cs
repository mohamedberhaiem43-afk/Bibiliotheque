using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using MediaLib.Shared.Dtos;
using MediaLib.Web.Client.Services;

namespace MediaLib.Web.Client.Authentification;

/// <summary>
/// Cœur de la gestion de session côté client :
/// connexion / déconnexion, fourniture d'un access token valide, rafraîchissement automatique
/// (planifié 1 minute avant l'expiration, ou à la demande) et déconnexion propre si le refresh échoue.
/// </summary>
public sealed class SessionService(IHttpClientFactory httpFactory, TokenStore store) : IDisposable
{
    public const string ClientSansJeton = "ApiAnonyme";
    private static readonly TimeSpan MargeRafraichissement = TimeSpan.FromSeconds(60);

    private readonly SemaphoreSlim _verrou = new(1, 1);
    private Timer? _minuterie;

    /// <summary>Déclenché quand l'état de connexion change (connexion, déconnexion, rafraîchissement).</summary>
    public event Action? EtatChange;

    /// <summary>Raison de la dernière déconnexion forcée (ex. session expirée), affichée sur la page de connexion.</summary>
    public string? MotifDeconnexion { get; private set; }

    private HttpClient Http => httpFactory.CreateClient(ClientSansJeton);

    public async Task<ApiResultat<bool>> ConnecterAsync(ConnexionDto dto)
    {
        var reponse = await Http.PostAsJsonAsync("api/auth/connexion", dto);
        if (!reponse.IsSuccessStatusCode)
            return ApiResultat<bool>.Echec(await ApiErreurs.LireAsync(reponse));

        var jetons = (await reponse.Content.ReadFromJsonAsync<JetonsDto>())!;
        await OuvrirSessionAsync(jetons);
        return ApiResultat<bool>.Ok(true);
    }

    public async Task DeconnecterAsync()
    {
        var jetons = await store.LireAsync();
        if (jetons is not null)
        {
            try
            {
                // Révocation du refresh token côté serveur.
                using var requete = new HttpRequestMessage(HttpMethod.Post, "api/auth/deconnexion")
                {
                    Content = JsonContent.Create(new RefreshDto { RefreshToken = jetons.RefreshToken })
                };
                requete.Headers.Authorization = new("Bearer", jetons.AccessToken);
                await Http.SendAsync(requete);
            }
            catch (HttpRequestException) { /* API injoignable : on nettoie quand même localement */ }
        }
        await FermerSessionAsync(motif: null);
    }

    /// <summary>Renvoie un access token valide (rafraîchi si nécessaire) ou null si non connecté.</summary>
    public async Task<string?> ObtenirAccessTokenAsync()
    {
        var jetons = await store.LireAsync();
        if (jetons is null) return null;

        if (jetons.AccessTokenExpiration - DateTime.UtcNow > MargeRafraichissement)
        {
            PlanifierRafraichissement(jetons);
            return jetons.AccessToken;
        }

        return await RafraichirAsync() ? (await store.LireAsync())?.AccessToken : null;
    }

    /// <summary>Échange le refresh token contre un nouveau couple de jetons. Déconnexion propre en cas d'échec.</summary>
    public async Task<bool> RafraichirAsync(string? jetonRejete = null)
    {
        await _verrou.WaitAsync();
        try
        {
            var jetons = await store.LireAsync();
            if (jetons is null) return false;

            // Un autre appel a déjà rafraîchi pendant qu'on attendait le verrou.
            if (jetonRejete is not null && jetons.AccessToken != jetonRejete) return true;
            if (jetonRejete is null && jetons.AccessTokenExpiration - DateTime.UtcNow > MargeRafraichissement) return true;

            if (jetons.RefreshTokenExpiration <= DateTime.UtcNow)
            {
                await FermerSessionAsync("Votre session a expiré, veuillez vous reconnecter.");
                return false;
            }

            HttpResponseMessage reponse;
            try
            {
                reponse = await Http.PostAsJsonAsync("api/auth/refresh", new RefreshDto { RefreshToken = jetons.RefreshToken });
            }
            catch (HttpRequestException)
            {
                return false; // API momentanément injoignable : on garde la session
            }

            if (!reponse.IsSuccessStatusCode)
            {
                var erreur = await ApiErreurs.LireAsync(reponse);
                await FermerSessionAsync(erreur.Contains("désactivé") ? erreur : "Votre session a expiré, veuillez vous reconnecter.");
                return false;
            }

            var nouveaux = (await reponse.Content.ReadFromJsonAsync<JetonsDto>())!;
            await store.EnregistrerAsync(nouveaux);
            PlanifierRafraichissement(nouveaux);
            EtatChange?.Invoke();
            return true;
        }
        finally
        {
            _verrou.Release();
        }
    }

    /// <summary>Construit le ClaimsPrincipal à partir de l'access token courant.</summary>
    public async Task<ClaimsPrincipal> ObtenirUtilisateurAsync()
    {
        var token = await ObtenirAccessTokenAsync();
        return token is null ? new ClaimsPrincipal(new ClaimsIdentity()) : new ClaimsPrincipal(LireClaims(token));
    }

    public void EffacerMotif() => MotifDeconnexion = null;

    /// <summary>Force l'émission d'un nouvel access token (ex. après modification du profil).</summary>
    public async Task ForcerRafraichissementAsync()
    {
        var jetons = await store.LireAsync();
        if (jetons is not null) await RafraichirAsync(jetonRejete: jetons.AccessToken);
    }

    private async Task OuvrirSessionAsync(JetonsDto jetons)
    {
        MotifDeconnexion = null;
        await store.EnregistrerAsync(jetons);
        PlanifierRafraichissement(jetons);
        EtatChange?.Invoke();
    }

    private async Task FermerSessionAsync(string? motif)
    {
        MotifDeconnexion = motif;
        _minuterie?.Dispose();
        _minuterie = null;
        await store.EffacerAsync();
        EtatChange?.Invoke();
    }

    /// <summary>Rafraîchissement automatique planifié juste avant l'expiration de l'access token.</summary>
    private void PlanifierRafraichissement(JetonsDto jetons)
    {
        var delai = jetons.AccessTokenExpiration - DateTime.UtcNow - MargeRafraichissement;
        if (delai < TimeSpan.FromSeconds(5)) delai = TimeSpan.FromSeconds(5);
        _minuterie?.Dispose();
        _minuterie = new Timer(async _ => await RafraichirAsync(), null, delai, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Décode la partie « payload » du JWT (sans vérifier la signature : c'est le rôle de l'API).</summary>
    public static ClaimsIdentity LireClaims(string jwt)
    {
        var morceaux = jwt.Split('.');
        if (morceaux.Length < 2) return new ClaimsIdentity();

        var payload = morceaux[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));

        var claims = new List<Claim>();
        foreach (var propriete in doc.RootElement.EnumerateObject())
        {
            if (propriete.Value.ValueKind == JsonValueKind.Array)
                claims.AddRange(propriete.Value.EnumerateArray().Select(v => new Claim(propriete.Name, v.ToString())));
            else
                claims.Add(new Claim(propriete.Name, propriete.Value.ToString()));
        }
        return new ClaimsIdentity(claims, authenticationType: "jwt", nameType: "name", roleType: "role");
    }

    public void Dispose() => _minuterie?.Dispose();
}
