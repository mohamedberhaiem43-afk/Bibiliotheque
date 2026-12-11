using MediaLib.Api.Persistance;
using MediaLib.Shared.Dtos;
using Microsoft.EntityFrameworkCore;

namespace MediaLib.Api.Services;

public interface IAuteurService
{
    Task<List<AuteurDto>> ListerAsync(CancellationToken ct = default);
    Task<AuteurDto?> ObtenirAsync(int id, CancellationToken ct = default);
    Task<AuteurDto> CreerAsync(AuteurSaisieDto saisie, CancellationToken ct = default);
    Task<Resultat<AuteurDto>> ModifierAsync(int id, AuteurSaisieDto saisie, CancellationToken ct = default);
    Task<Resultat> SupprimerAsync(int id, CancellationToken ct = default);
}

public class AuteurService(MediaLibDbContext db) : IAuteurService
{
    private IQueryable<AuteurDto> Requete() => db.Auteurs.AsNoTracking()
        .Select(a => new AuteurDto { Id = a.Id, Nom = a.Nom, Prenom = a.Prenom, Biographie = a.Biographie, NombreLivres = a.Livres.Count });

    public Task<List<AuteurDto>> ListerAsync(CancellationToken ct = default) =>
        Requete().OrderBy(a => a.Nom).ThenBy(a => a.Prenom).ToListAsync(ct);

    public Task<AuteurDto?> ObtenirAsync(int id, CancellationToken ct = default) =>
        Requete().FirstOrDefaultAsync(a => a.Id == id, ct);

    public async Task<AuteurDto> CreerAsync(AuteurSaisieDto saisie, CancellationToken ct = default)
    {
        var auteur = new Auteur { Nom = saisie.Nom.Trim(), Prenom = saisie.Prenom.Trim(), Biographie = saisie.Biographie?.Trim() };
        db.Auteurs.Add(auteur);
        await db.SaveChangesAsync(ct);
        return (await ObtenirAsync(auteur.Id, ct))!;
    }

    public async Task<Resultat<AuteurDto>> ModifierAsync(int id, AuteurSaisieDto saisie, CancellationToken ct = default)
    {
        var auteur = await db.Auteurs.FindAsync([id], ct);
        if (auteur is null) return Erreur.NonTrouve($"L'auteur {id} n'existe pas.");
        auteur.Nom = saisie.Nom.Trim();
        auteur.Prenom = saisie.Prenom.Trim();
        auteur.Biographie = saisie.Biographie?.Trim();
        await db.SaveChangesAsync(ct);
        return (await ObtenirAsync(id, ct))!;
    }

    public async Task<Resultat> SupprimerAsync(int id, CancellationToken ct = default)
    {
        var auteur = await db.Auteurs.FindAsync([id], ct);
        if (auteur is null) return Erreur.NonTrouve($"L'auteur {id} n'existe pas.");

        var nbLivres = await db.Livres.CountAsync(l => l.AuteurId == id, ct);
        if (nbLivres > 0)
            return Erreur.Conflit($"Impossible de supprimer {auteur.Prenom} {auteur.Nom} : cet auteur est lié à {nbLivres} livre(s).");

        db.Auteurs.Remove(auteur);
        await db.SaveChangesAsync(ct);
        return Resultat.Ok();
    }
}

public interface ICategorieService
{
    Task<List<CategorieDto>> ListerAsync(CancellationToken ct = default);
    Task<CategorieDto?> ObtenirAsync(int id, CancellationToken ct = default);
    Task<Resultat<CategorieDto>> CreerAsync(CategorieSaisieDto saisie, CancellationToken ct = default);
    Task<Resultat<CategorieDto>> ModifierAsync(int id, CategorieSaisieDto saisie, CancellationToken ct = default);
    Task<Resultat> SupprimerAsync(int id, CancellationToken ct = default);
}

public class CategorieService(MediaLibDbContext db) : ICategorieService
{
    private IQueryable<CategorieDto> Requete() => db.Categories.AsNoTracking()
        .Select(c => new CategorieDto { Id = c.Id, Libelle = c.Libelle, NombreLivres = c.Livres.Count });

    public Task<List<CategorieDto>> ListerAsync(CancellationToken ct = default) =>
        Requete().OrderBy(c => c.Libelle).ToListAsync(ct);

    public Task<CategorieDto?> ObtenirAsync(int id, CancellationToken ct = default) =>
        Requete().FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<Resultat<CategorieDto>> CreerAsync(CategorieSaisieDto saisie, CancellationToken ct = default)
    {
        var libelle = saisie.Libelle.Trim();
        if (await db.Categories.AnyAsync(c => c.Libelle == libelle, ct))
            return Erreur.Conflit($"La catégorie « {libelle} » existe déjà.");

        var categorie = new Categorie { Libelle = libelle };
        db.Categories.Add(categorie);
        await db.SaveChangesAsync(ct);
        return (await ObtenirAsync(categorie.Id, ct))!;
    }

    public async Task<Resultat<CategorieDto>> ModifierAsync(int id, CategorieSaisieDto saisie, CancellationToken ct = default)
    {
        var categorie = await db.Categories.FindAsync([id], ct);
        if (categorie is null) return Erreur.NonTrouve($"La catégorie {id} n'existe pas.");

        var libelle = saisie.Libelle.Trim();
        if (await db.Categories.AnyAsync(c => c.Libelle == libelle && c.Id != id, ct))
            return Erreur.Conflit($"La catégorie « {libelle} » existe déjà.");

        categorie.Libelle = libelle;
        await db.SaveChangesAsync(ct);
        return (await ObtenirAsync(id, ct))!;
    }

    public async Task<Resultat> SupprimerAsync(int id, CancellationToken ct = default)
    {
        var categorie = await db.Categories.FindAsync([id], ct);
        if (categorie is null) return Erreur.NonTrouve($"La catégorie {id} n'existe pas.");

        var nbLivres = await db.Livres.CountAsync(l => l.CategorieId == id, ct);
        if (nbLivres > 0)
            return Erreur.Conflit($"Impossible de supprimer « {categorie.Libelle} » : cette catégorie est liée à {nbLivres} livre(s).");

        db.Categories.Remove(categorie);
        await db.SaveChangesAsync(ct);
        return Resultat.Ok();
    }
}
