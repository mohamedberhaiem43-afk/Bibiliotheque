using MediaLib.Api.Persistance;
using MediaLib.Api.Services;
using MediaLib.Shared;
using MediaLib.Shared.Dtos;
using MediaLib.Shared.Validation;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MediaLib.Tests;

/// <summary>Horloge contrôlable pour tester les durées et les retards.</summary>
public sealed class HorlogeFixe(DateTimeOffset maintenant) : TimeProvider
{
    public DateTimeOffset Maintenant { get; set; } = maintenant;
    public override DateTimeOffset GetUtcNow() => Maintenant;
}

/// <summary>Base SQLite en mémoire (vraies contraintes relationnelles, transactions, ExecuteUpdate).</summary>
public sealed class BaseDeTest : IDisposable
{
    private readonly SqliteConnection _connexion = new("Data Source=:memory:");
    public MediaLibDbContext Db { get; }
    public HorlogeFixe Horloge { get; } = new(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));

    public BaseDeTest()
    {
        _connexion.Open();
        Db = new MediaLibDbContext(new DbContextOptionsBuilder<MediaLibDbContext>().UseSqlite(_connexion).Options);
        Db.Database.EnsureCreated();
    }

    public Utilisateur AjouterUtilisateur(string email = "lecteur@test.tn")
    {
        var u = new Utilisateur { Id = Guid.NewGuid().ToString(), UserName = email, Email = email, Nom = "Test", Prenom = "Lecteur" };
        Db.Users.Add(u);
        Db.SaveChanges();
        return u;
    }

    public Livre AjouterLivre(string titre = "Livre", int exemplaires = 1, string? isbn = null)
    {
        var auteur = Db.Auteurs.FirstOrDefault() ?? new Auteur { Nom = "Auteur", Prenom = "Un" };
        var categorie = Db.Categories.FirstOrDefault() ?? new Categorie { Libelle = "Roman" };
        var livre = new Livre
        {
            Titre = titre,
            Isbn = isbn ?? Random.Shared.NextInt64(1_000_000_000_000, 9_999_999_999_999).ToString(),
            AnneePublication = 2000,
            NombreExemplaires = exemplaires,
            NombreDisponibles = exemplaires,
            Auteur = auteur,
            Categorie = categorie
        };
        Db.Livres.Add(livre);
        Db.SaveChanges();
        return livre;
    }

    public void Dispose()
    {
        Db.Dispose();
        _connexion.Dispose();
    }
}

public class EmpruntServiceTests : IDisposable
{
    private readonly BaseDeTest _base = new();
    private readonly EmpruntService _service;

    public EmpruntServiceTests() => _service = new EmpruntService(_base.Db, _base.Horloge);

    [Fact]
    public async Task Emprunter_FixeUneDureeDe21Jours_EtDecrementeLesDisponibles()
    {
        var u = _base.AjouterUtilisateur();
        var livre = _base.AjouterLivre(exemplaires: 2);

        var r = await _service.EmprunterAsync(u.Id, livre.Id);

        Assert.True(r.Succes);
        Assert.Equal(_base.Horloge.Maintenant.UtcDateTime.AddDays(21), r.Valeur!.DateRetourPrevue);
        _base.Db.ChangeTracker.Clear();
        Assert.Equal(1, (await _base.Db.Livres.FindAsync(livre.Id))!.NombreDisponibles);
    }

    [Fact]
    public async Task Emprunter_SansExemplaireDisponible_RenvoieConflit()
    {
        var a = _base.AjouterUtilisateur("a@test.tn");
        var b = _base.AjouterUtilisateur("b@test.tn");
        var livre = _base.AjouterLivre(exemplaires: 1);
        await _service.EmprunterAsync(a.Id, livre.Id);

        var r = await _service.EmprunterAsync(b.Id, livre.Id);

        Assert.False(r.Succes);
        Assert.Equal(TypeErreur.Conflit, r.Erreur!.Type);
        Assert.Contains("disponible", r.Erreur.Message);
    }

    [Fact]
    public async Task Emprunter_AuDelaDe5EmpruntsEnCours_RenvoieConflit()
    {
        var u = _base.AjouterUtilisateur();
        for (var i = 0; i < ReglesEmprunt.MaxEmpruntsEnCours; i++)
            Assert.True((await _service.EmprunterAsync(u.Id, _base.AjouterLivre($"Livre {i}").Id)).Succes);

        var sixieme = await _service.EmprunterAsync(u.Id, _base.AjouterLivre("Livre 6").Id);

        Assert.False(sixieme.Succes);
        Assert.Equal(TypeErreur.Conflit, sixieme.Erreur!.Type);
    }

    [Fact]
    public async Task Emprunter_LivreInexistant_RenvoieNonTrouve()
    {
        var u = _base.AjouterUtilisateur();
        var r = await _service.EmprunterAsync(u.Id, 999);
        Assert.Equal(TypeErreur.NonTrouve, r.Erreur!.Type);
    }

    [Fact]
    public async Task Retour_RendLExemplaireDisponible_EtUnDoubleRetourEstRefuse()
    {
        var u = _base.AjouterUtilisateur();
        var livre = _base.AjouterLivre(exemplaires: 1);
        var emprunt = (await _service.EmprunterAsync(u.Id, livre.Id)).Valeur!;

        var retour = await _service.RetournerAsync(emprunt.Id);
        var doubleRetour = await _service.RetournerAsync(emprunt.Id);

        Assert.True(retour.Succes);
        Assert.NotNull(retour.Valeur!.DateRetourEffective);
        _base.Db.ChangeTracker.Clear();
        Assert.Equal(1, (await _base.Db.Livres.FindAsync(livre.Id))!.NombreDisponibles);
        Assert.Equal(TypeErreur.Conflit, doubleRetour.Erreur!.Type);
    }

    [Fact]
    public async Task Lister_EnRetard_NeRenvoieQueLesEmpruntsDepassantLaDatePrevue()
    {
        var u = _base.AjouterUtilisateur();
        var ancien = (await _service.EmprunterAsync(u.Id, _base.AjouterLivre("Ancien").Id)).Valeur!;
        _base.Horloge.Maintenant = _base.Horloge.Maintenant.AddDays(15);
        await _service.EmprunterAsync(u.Id, _base.AjouterLivre("Récent").Id);
        _base.Horloge.Maintenant = _base.Horloge.Maintenant.AddDays(10); // ancien : J+25 > 21

        var enRetard = await _service.ListerAsync(enRetard: true, enCours: null, recherche: null);

        Assert.Single(enRetard);
        Assert.Equal(ancien.Id, enRetard[0].Id);
    }

    [Fact]
    public async Task MesEmprunts_SepareEnCoursEtHistorique()
    {
        var u = _base.AjouterUtilisateur();
        var e1 = (await _service.EmprunterAsync(u.Id, _base.AjouterLivre("A").Id)).Valeur!;
        await _service.EmprunterAsync(u.Id, _base.AjouterLivre("B").Id);
        await _service.RetournerAsync(e1.Id);

        var mes = await _service.MesEmpruntsAsync(u.Id);

        Assert.Single(mes.EnCours);
        Assert.Single(mes.Historique);
    }

    public void Dispose() => _base.Dispose();
}

public class CatalogueServiceTests : IDisposable
{
    private readonly BaseDeTest _base = new();

    [Fact]
    public async Task CreerLivre_AvecIsbnExistant_RenvoieConflit()
    {
        var existant = _base.AjouterLivre(isbn: "9782070000001");
        var service = new LivreService(_base.Db, _base.Horloge);

        var r = await service.CreerAsync(new LivreSaisieDto
        {
            Titre = "Doublon", Isbn = "978-2-07-000000-1", AnneePublication = 2001, NombreExemplaires = 1,
            AuteurId = existant.AuteurId, CategorieId = existant.CategorieId
        });

        Assert.Equal(TypeErreur.Conflit, r.Erreur!.Type);
    }

    [Fact]
    public async Task ModifierLivre_SousLeNombreDExemplairesEmpruntes_RenvoieConflit()
    {
        var u = _base.AjouterUtilisateur();
        var livre = _base.AjouterLivre(exemplaires: 2);
        var emprunts = new EmpruntService(_base.Db, _base.Horloge);
        await emprunts.EmprunterAsync(u.Id, livre.Id);
        await emprunts.EmprunterAsync(_base.AjouterUtilisateur("b@test.tn").Id, livre.Id);
        _base.Db.ChangeTracker.Clear();

        var r = await new LivreService(_base.Db, _base.Horloge).ModifierAsync(livre.Id, new LivreSaisieDto
        {
            Titre = livre.Titre, Isbn = livre.Isbn, AnneePublication = 2000, NombreExemplaires = 1,
            AuteurId = livre.AuteurId, CategorieId = livre.CategorieId
        });

        Assert.Equal(TypeErreur.Conflit, r.Erreur!.Type);
    }

    [Fact]
    public async Task SupprimerAuteur_LieAUnLivre_RenvoieConflit()
    {
        var livre = _base.AjouterLivre();
        var r = await new AuteurService(_base.Db).SupprimerAsync(livre.AuteurId);
        Assert.Equal(TypeErreur.Conflit, r.Erreur!.Type);
    }

    [Fact]
    public async Task SupprimerCategorie_LieeAUnLivre_RenvoieConflit_SinonSucces()
    {
        var livre = _base.AjouterLivre();
        var service = new CategorieService(_base.Db);
        var vide = (await service.CreerAsync(new CategorieSaisieDto { Libelle = "Vide" })).Valeur!;

        Assert.Equal(TypeErreur.Conflit, (await service.SupprimerAsync(livre.CategorieId)).Erreur!.Type);
        Assert.True((await service.SupprimerAsync(vide.Id)).Succes);
    }

    [Theory]
    [InlineData("9782070612758", true)]
    [InlineData("978-2-07-061275-8", true)]
    [InlineData("207061275X", true)]
    [InlineData("2070612759", true)]
    [InlineData("12345", false)]
    [InlineData("97820706127589", false)]
    [InlineData("97820706A2758", false)]
    [InlineData("X070612759", false)]
    public void Isbn_DoitContenir10Ou13Caracteres(string isbn, bool attendu) =>
        Assert.Equal(attendu, IsbnAttribute.EstValide(isbn));

    public void Dispose() => _base.Dispose();
}
