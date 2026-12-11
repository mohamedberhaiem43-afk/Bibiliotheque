using System.Text.Json;
using MediaLib.Shared.Dtos;
using Microsoft.JSInterop;

namespace MediaLib.Web.Client.Authentification;

/// <summary>
/// Stockage des jetons dans le localStorage du navigateur.
///
/// Choix justifié (cf. README) : l'API est une ressource distincte appelée en CORS avec un en-tête
/// « Authorization: Bearer » ; aucun cookie n'est envoyé, l'application n'est donc PAS exposée au CSRF.
/// Contrepartie : un script injecté (XSS) pourrait lire le localStorage. Atténuations : access token
/// de 15 minutes, refresh token à rotation (réutilisation détectée => révocation), révocation à la
/// déconnexion, aucun HTML non maîtrisé rendu (Razor encode toutes les sorties).
/// </summary>
public sealed class TokenStore(IJSRuntime js)
{
    private const string Cle = "medialib.jetons";
    private JetonsDto? _cache;
    private bool _charge;

    public async ValueTask<JetonsDto?> LireAsync()
    {
        if (_charge) return _cache;
        try
        {
            var json = await js.InvokeAsync<string?>("localStorage.getItem", Cle);
            _cache = string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<JetonsDto>(json);
        }
        catch (JsonException)
        {
            _cache = null;
        }
        _charge = true;
        return _cache;
    }

    public async ValueTask EnregistrerAsync(JetonsDto jetons)
    {
        _cache = jetons;
        _charge = true;
        await js.InvokeVoidAsync("localStorage.setItem", Cle, JsonSerializer.Serialize(jetons));
    }

    public async ValueTask EffacerAsync()
    {
        _cache = null;
        _charge = true;
        await js.InvokeVoidAsync("localStorage.removeItem", Cle);
    }
}
