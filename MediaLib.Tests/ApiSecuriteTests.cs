using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MediaLib.Shared.Dtos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MediaLib.Tests;

/// <summary>Démarre l'API en mémoire sur une base SQLite temporaire (seedée au démarrage).</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _fichierDb = Path.Combine(Path.GetTempPath(), $"medialib-tests-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:MediaLib", $"Data Source={_fichierDb};Pooling=False");
        builder.UseSetting("RateLimit:AuthParMinute", "1000");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { File.Delete(_fichierDb); } catch (IOException) { }
    }
}

public class ApiSecuriteTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<HttpClient> ClientConnecteAsync(string email, string motDePasse)
    {
        var client = factory.CreateClient();
        var reponse = await client.PostAsJsonAsync("/api/auth/connexion", new ConnexionDto { Email = email, MotDePasse = motDePasse });
        reponse.EnsureSuccessStatusCode();
        var jetons = await reponse.Content.ReadFromJsonAsync<JetonsDto>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jetons!.AccessToken);
        return client;
    }

    [Fact]
    public async Task Catalogue_EstAccessibleAnonymement_EtPagine()
    {
        var page = await factory.CreateClient().GetFromJsonAsync<PagedResult<LivreDto>>("/api/livres?taillePage=5&tri=titre");
        // 30 livres seedés (d'autres tests de la même fixture peuvent en ajouter).
        Assert.True(page!.Total >= 30);
        Assert.Equal(5, page.Items.Count);
        Assert.Equal((int)Math.Ceiling(page.Total / 5.0), page.TotalPages);
    }

    [Fact]
    public async Task CreerLivre_Anonyme401_Membre403()
    {
        var dto = new LivreSaisieDto { Titre = "X", Isbn = "9780000000002", AuteurId = 1, CategorieId = 1 };

        var anonyme = await factory.CreateClient().PostAsJsonAsync("/api/livres", dto);
        var membre = await (await ClientConnecteAsync("membre@medialib.tn", "Membre123")).PostAsJsonAsync("/api/livres", dto);

        Assert.Equal(HttpStatusCode.Unauthorized, anonyme.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, membre.StatusCode);
    }

    [Fact]
    public async Task CreerLivre_Bibliothecaire201AvecLocation_PuisIsbnDuplique409_PuisInvalide400()
    {
        var client = await ClientConnecteAsync("biblio@medialib.tn", "Biblio123");
        var dto = new LivreSaisieDto { Titre = "Nouveau", Isbn = "9781234567897", AnneePublication = 2020, NombreExemplaires = 2, AuteurId = 1, CategorieId = 1 };

        var cree = await client.PostAsJsonAsync("/api/livres", dto);
        var doublon = await client.PostAsJsonAsync("/api/livres", dto);
        var invalide = await client.PostAsJsonAsync("/api/livres", new LivreSaisieDto { Titre = "", Isbn = "123", AuteurId = 0, CategorieId = 0 });

        Assert.Equal(HttpStatusCode.Created, cree.StatusCode);
        Assert.NotNull(cree.Headers.Location);
        Assert.Equal(HttpStatusCode.Conflict, doublon.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalide.StatusCode);
    }

    [Fact]
    public async Task UnMembre_NePeutPasLireLEmpruntDUnAutre()
    {
        var biblio = await ClientConnecteAsync("biblio@medialib.tn", "Biblio123");
        var tous = await biblio.GetFromJsonAsync<List<EmpruntDto>>("/api/emprunts");
        var empruntAutre = tous!.First(e => e.UtilisateurEmail != "membre@medialib.tn");
        var empruntMembre = tous!.First(e => e.UtilisateurEmail == "membre@medialib.tn");

        var membre = await ClientConnecteAsync("membre@medialib.tn", "Membre123");

        Assert.Equal(HttpStatusCode.Forbidden, (await membre.GetAsync($"/api/emprunts/{empruntAutre.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await membre.GetAsync($"/api/emprunts/{empruntMembre.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await membre.GetAsync("/api/emprunts?enRetard=true")).StatusCode);
    }

    [Fact]
    public async Task Refresh_RenouvelleLeJeton_EtRefuseLaReutilisation()
    {
        var client = factory.CreateClient();
        var jetons = await (await client.PostAsJsonAsync("/api/auth/connexion", new ConnexionDto { Email = "admin@medialib.tn", MotDePasse = "Admin123" }))
            .Content.ReadFromJsonAsync<JetonsDto>();

        var premier = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshDto { RefreshToken = jetons!.RefreshToken });
        var reutilisation = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshDto { RefreshToken = jetons.RefreshToken });

        Assert.Equal(HttpStatusCode.OK, premier.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, reutilisation.StatusCode);
    }

    [Fact]
    public async Task Inscription_CreeUnMembre_EtValideLeMotDePasse()
    {
        var client = factory.CreateClient();
        var faible = await client.PostAsJsonAsync("/api/auth/inscription", new InscriptionDto
        { Nom = "N", Prenom = "P", Email = "faible@test.tn", MotDePasse = "motdepasse", ConfirmationMotDePasse = "motdepasse" });
        var ok = await client.PostAsJsonAsync("/api/auth/inscription", new InscriptionDto
        { Nom = "Nouveau", Prenom = "Lecteur", Email = "nouveau@test.tn", MotDePasse = "Secret123", ConfirmationMotDePasse = "Secret123" });

        Assert.Equal(HttpStatusCode.BadRequest, faible.StatusCode);
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        Assert.Equal(["Membre"], (await ok.Content.ReadFromJsonAsync<ProfilDto>())!.Roles);
    }

    [Fact]
    public async Task Connexion_VerrouilleLeCompteApres5Echecs()
    {
        var client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/inscription", new InscriptionDto
        { Nom = "V", Prenom = "V", Email = "verrou@test.tn", MotDePasse = "Secret123", ConfirmationMotDePasse = "Secret123" });

        for (var i = 0; i < 5; i++)
            await client.PostAsJsonAsync("/api/auth/connexion", new ConnexionDto { Email = "verrou@test.tn", MotDePasse = "Mauvais123" });
        var bonMotDePasse = await client.PostAsJsonAsync("/api/auth/connexion", new ConnexionDto { Email = "verrou@test.tn", MotDePasse = "Secret123" });

        Assert.Equal(HttpStatusCode.Forbidden, bonMotDePasse.StatusCode);
        Assert.Contains("verrouillé", await bonMotDePasse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Administration_EstReserveeALAdmin()
    {
        var biblio = await ClientConnecteAsync("biblio@medialib.tn", "Biblio123");
        var admin = await ClientConnecteAsync("admin@medialib.tn", "Admin123");

        Assert.Equal(HttpStatusCode.Forbidden, (await biblio.GetAsync("/api/utilisateurs")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/utilisateurs")).StatusCode);
    }

    [Fact]
    public async Task OpenApi_DocumenteLesEndpoints()
    {
        var json = await factory.CreateClient().GetStringAsync("/openapi/v1.json");
        Assert.Contains("\"operationId\": \"ListerLivres\"", json);
        Assert.Contains("\"Bearer\"", json);
    }
}
