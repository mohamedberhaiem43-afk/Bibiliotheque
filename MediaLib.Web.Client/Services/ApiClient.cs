using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MediaLib.Shared.Dtos;

namespace MediaLib.Web.Client.Services;

/// <summary>Résultat d'un appel à l'API : données ou message d'erreur lisible.</summary>
public sealed class ApiResultat<T>
{
    public bool Succes { get; private init; }
    public T? Donnees { get; private init; }
    public string Erreur { get; private init; } = "";
    public HttpStatusCode? Statut { get; private init; }

    public static ApiResultat<T> Ok(T? donnees) => new() { Succes = true, Donnees = donnees };
    public static ApiResultat<T> Echec(string erreur, HttpStatusCode? statut = null) => new() { Erreur = erreur, Statut = statut };
}

public static class ApiErreurs
{
    /// <summary>Extrait un message lisible d'une réponse ProblemDetails / ValidationProblemDetails.</summary>
    public static async Task<string> LireAsync(HttpResponseMessage reponse)
    {
        var defaut = reponse.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Vous devez être connecté pour effectuer cette action.",
            HttpStatusCode.Forbidden => "Vous n'avez pas les droits nécessaires pour cette action.",
            HttpStatusCode.NotFound => "Ressource introuvable.",
            HttpStatusCode.TooManyRequests => "Trop de tentatives. Réessayez dans une minute.",
            _ => $"Erreur {(int)reponse.StatusCode}."
        };
        try
        {
            var json = await reponse.Content.ReadAsStringAsync();
            if (string.IsNullOrWhiteSpace(json)) return defaut;
            using var doc = JsonDocument.Parse(json);
            var racine = doc.RootElement;

            if (racine.TryGetProperty("errors", out var erreurs) && erreurs.ValueKind == JsonValueKind.Object)
            {
                var messages = erreurs.EnumerateObject().SelectMany(p => p.Value.EnumerateArray().Select(v => v.GetString())).Where(m => m is not null);
                return string.Join(" ", messages);
            }
            if (racine.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
                return detail.GetString()!;
            if (reponse.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return defaut;
            if (racine.TryGetProperty("title", out var titre) && titre.ValueKind == JsonValueKind.String)
                return titre.GetString()!;
        }
        catch (JsonException) { }
        return defaut;
    }
}

/// <summary>
/// Client typé de l'API MediaLib. N'utilise que les DTO de MediaLib.Shared
/// (jamais les entités EF Core). Le HttpClient « Api » ajoute automatiquement le jeton JWT.
/// </summary>
public sealed class ApiClient(IHttpClientFactory httpFactory)
{
    public const string NomClient = "Api";
    private HttpClient Http => httpFactory.CreateClient(NomClient);

    // ---------------------------------------------------------------- Livres
    public Task<ApiResultat<PagedResult<LivreDto>>> RechercherLivresAsync(string? recherche, int? categorieId, string? tri, string? ordre, int page, int taillePage, bool disponible = false)
    {
        var qs = new List<string> { $"page={page}", $"taillePage={taillePage}" };
        if (!string.IsNullOrWhiteSpace(recherche)) qs.Add($"recherche={Uri.EscapeDataString(recherche)}");
        if (categorieId is > 0) qs.Add($"categorieId={categorieId}");
        if (!string.IsNullOrWhiteSpace(tri)) qs.Add($"tri={tri}");
        if (!string.IsNullOrWhiteSpace(ordre)) qs.Add($"ordre={ordre}");
        if (disponible) qs.Add("disponible=true");
        return GetAsync<PagedResult<LivreDto>>("api/livres?" + string.Join("&", qs));
    }

    public Task<ApiResultat<LivreDto>> LivreAsync(int id) => GetAsync<LivreDto>($"api/livres/{id}");
    public Task<ApiResultat<LivreDto>> CreerLivreAsync(LivreSaisieDto dto) => EnvoyerAsync<LivreDto>(HttpMethod.Post, "api/livres", dto);
    public Task<ApiResultat<LivreDto>> ModifierLivreAsync(int id, LivreSaisieDto dto) => EnvoyerAsync<LivreDto>(HttpMethod.Put, $"api/livres/{id}", dto);
    public Task<ApiResultat<bool>> SupprimerLivreAsync(int id) => SupprimerAsync($"api/livres/{id}");

    // ---------------------------------------------------------------- Auteurs / catégories
    public Task<ApiResultat<List<AuteurDto>>> AuteursAsync() => GetAsync<List<AuteurDto>>("api/auteurs");
    public Task<ApiResultat<AuteurDto>> CreerAuteurAsync(AuteurSaisieDto dto) => EnvoyerAsync<AuteurDto>(HttpMethod.Post, "api/auteurs", dto);
    public Task<ApiResultat<AuteurDto>> ModifierAuteurAsync(int id, AuteurSaisieDto dto) => EnvoyerAsync<AuteurDto>(HttpMethod.Put, $"api/auteurs/{id}", dto);
    public Task<ApiResultat<bool>> SupprimerAuteurAsync(int id) => SupprimerAsync($"api/auteurs/{id}");

    public Task<ApiResultat<List<CategorieDto>>> CategoriesAsync() => GetAsync<List<CategorieDto>>("api/categories");
    public Task<ApiResultat<CategorieDto>> CreerCategorieAsync(CategorieSaisieDto dto) => EnvoyerAsync<CategorieDto>(HttpMethod.Post, "api/categories", dto);
    public Task<ApiResultat<CategorieDto>> ModifierCategorieAsync(int id, CategorieSaisieDto dto) => EnvoyerAsync<CategorieDto>(HttpMethod.Put, $"api/categories/{id}", dto);
    public Task<ApiResultat<bool>> SupprimerCategorieAsync(int id) => SupprimerAsync($"api/categories/{id}");

    // ---------------------------------------------------------------- Emprunts
    public Task<ApiResultat<EmpruntDto>> EmprunterAsync(int livreId) =>
        EnvoyerAsync<EmpruntDto>(HttpMethod.Post, "api/emprunts", new NouvelEmpruntDto { LivreId = livreId });
    public Task<ApiResultat<MesEmpruntsDto>> MesEmpruntsAsync() => GetAsync<MesEmpruntsDto>("api/emprunts/moi");
    public Task<ApiResultat<List<EmpruntDto>>> EmpruntsAsync(bool? enRetard, bool? enCours, string? recherche)
    {
        var qs = new List<string>();
        if (enRetard is not null) qs.Add($"enRetard={enRetard.Value.ToString().ToLowerInvariant()}");
        if (enCours is not null) qs.Add($"enCours={enCours.Value.ToString().ToLowerInvariant()}");
        if (!string.IsNullOrWhiteSpace(recherche)) qs.Add($"recherche={Uri.EscapeDataString(recherche)}");
        return GetAsync<List<EmpruntDto>>("api/emprunts" + (qs.Count > 0 ? "?" + string.Join("&", qs) : ""));
    }
    public Task<ApiResultat<EmpruntDto>> RetournerAsync(int empruntId) =>
        EnvoyerAsync<EmpruntDto>(HttpMethod.Post, $"api/emprunts/{empruntId}/retour", null);

    // ---------------------------------------------------------------- Compte
    public Task<ApiResultat<ProfilDto>> InscrireAsync(InscriptionDto dto) => EnvoyerAsync<ProfilDto>(HttpMethod.Post, "api/auth/inscription", dto);
    public Task<ApiResultat<ProfilDto>> ProfilAsync() => GetAsync<ProfilDto>("api/auth/moi");
    public Task<ApiResultat<ProfilDto>> ModifierProfilAsync(ModifierProfilDto dto) => EnvoyerAsync<ProfilDto>(HttpMethod.Put, "api/auth/moi", dto);

    // ---------------------------------------------------------------- Administration
    public Task<ApiResultat<List<UtilisateurAdminDto>>> UtilisateursAsync(string? recherche) =>
        GetAsync<List<UtilisateurAdminDto>>("api/utilisateurs" + (string.IsNullOrWhiteSpace(recherche) ? "" : $"?recherche={Uri.EscapeDataString(recherche)}"));
    public Task<ApiResultat<UtilisateurAdminDto>> ChangerRoleAsync(string id, string role) =>
        EnvoyerAsync<UtilisateurAdminDto>(HttpMethod.Put, $"api/utilisateurs/{id}/role", new ChangerRoleDto { Role = role });
    public Task<ApiResultat<UtilisateurAdminDto>> ChangerStatutAsync(string id, bool estActif) =>
        EnvoyerAsync<UtilisateurAdminDto>(HttpMethod.Put, $"api/utilisateurs/{id}/statut", new ChangerStatutDto { EstActif = estActif });

    // ---------------------------------------------------------------- Plomberie
    private async Task<ApiResultat<T>> GetAsync<T>(string url)
    {
        try
        {
            var reponse = await Http.GetAsync(url);
            return reponse.IsSuccessStatusCode
                ? ApiResultat<T>.Ok(await reponse.Content.ReadFromJsonAsync<T>())
                : ApiResultat<T>.Echec(await ApiErreurs.LireAsync(reponse), reponse.StatusCode);
        }
        catch (HttpRequestException)
        {
            return ApiResultat<T>.Echec("Impossible de joindre l'API MediaLib. Vérifiez qu'elle est démarrée.");
        }
    }

    private async Task<ApiResultat<T>> EnvoyerAsync<T>(HttpMethod methode, string url, object? corps)
    {
        try
        {
            using var requete = new HttpRequestMessage(methode, url);
            if (corps is not null) requete.Content = JsonContent.Create(corps, corps.GetType());
            var reponse = await Http.SendAsync(requete);
            return reponse.IsSuccessStatusCode
                ? ApiResultat<T>.Ok(reponse.StatusCode == HttpStatusCode.NoContent ? default : await reponse.Content.ReadFromJsonAsync<T>())
                : ApiResultat<T>.Echec(await ApiErreurs.LireAsync(reponse), reponse.StatusCode);
        }
        catch (HttpRequestException)
        {
            return ApiResultat<T>.Echec("Impossible de joindre l'API MediaLib. Vérifiez qu'elle est démarrée.");
        }
    }

    private async Task<ApiResultat<bool>> SupprimerAsync(string url)
    {
        try
        {
            var reponse = await Http.DeleteAsync(url);
            return reponse.IsSuccessStatusCode
                ? ApiResultat<bool>.Ok(true)
                : ApiResultat<bool>.Echec(await ApiErreurs.LireAsync(reponse), reponse.StatusCode);
        }
        catch (HttpRequestException)
        {
            return ApiResultat<bool>.Echec("Impossible de joindre l'API MediaLib. Vérifiez qu'elle est démarrée.");
        }
    }
}
