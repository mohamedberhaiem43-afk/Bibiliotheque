using Microsoft.AspNetCore.Components.Authorization;

namespace MediaLib.Web.Client.Authentification;

/// <summary>
/// AuthenticationStateProvider personnalisé : lit le jeton (via SessionService), en extrait les claims
/// et notifie Blazor à chaque changement (connexion, déconnexion, rafraîchissement, expiration).
/// </summary>
public sealed class JwtAuthenticationStateProvider : AuthenticationStateProvider, IDisposable
{
    private readonly SessionService _session;

    public JwtAuthenticationStateProvider(SessionService session)
    {
        _session = session;
        _session.EtatChange += SurEtatChange;
    }

    public override async Task<AuthenticationState> GetAuthenticationStateAsync() =>
        new(await _session.ObtenirUtilisateurAsync());

    private void SurEtatChange() => NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());

    public void Dispose() => _session.EtatChange -= SurEtatChange;
}
