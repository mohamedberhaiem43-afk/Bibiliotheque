using MediaLib.Api.Persistance;
using MediaLib.Shared.Dtos;
using MediaLib.Shared.Validation;
using Microsoft.EntityFrameworkCore;

namespace MediaLib.Api.Services;

/// <summary>Paramètres de recherche du catalogue (liés depuis la query string).</summary>
public class LivreRecherche
{
    /// <summary>Texte recherché dans le titre, le nom de l'auteur ou l'ISBN.</summary>
    public string? Recherche { get; set; }
    public int? CategorieId { get; set; }
    public int? AuteurId { get; set; }
    /// <summary>Uniquement les livres ayant au moins un exemplaire disponible.</summary>
    public bool? Disponible { get; set; }
    /// <summary>titre | auteur | annee | recent | disponibilite</summary>
    public string? Tri { get; set; }
    /// <summary>asc | desc</summary>
    public string? Ordre { get; set; }
    public int? Page { get; set; }
    public int? TaillePage { get; set; }
}

public interface ILivreService
{
    Task<PagedResult<LivreDto>> RechercherAsync(LivreRecherche recherche, CancellationToken ct = default);
    Task<LivreDto?> ObtenirAsync(int id, CancellationToken ct = default);
    Task<Resultat<LivreDto>> CreerAsync(LivreSaisieDto saisie, CancellationToken ct = default);
    Task<Resultat<LivreDto>> ModifierAsync(int id, LivreSaisieDto saisie, CancellationToken ct = default);
    Task<Resultat> SupprimerAsync(int id, CancellationToken ct = default);
}

public class LivreService(MediaLibDbContext db, TimeProvider horloge) : ILivreService
{
    public async Task<PagedResult<LivreDto>> RechercherAsync(LivreRecherche r, CancellationToken ct = default)
    {
        var page = Math.Max(1, r.Page ?? 1);
        var taille = Math.Clamp(r.TaillePage ?? 12, 1, 100);

        IQueryable<Livre> query = db.Livres.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(r.Recherche))
        {
            var terme = $"%{r.Recherche.Trim()}%";
            query = query.Where(l =>
                EF.Functions.Like(l.Titre, terme) ||
                EF.Functions.Like(l.Auteur.Nom, terme) ||
                EF.Functions.Like(l.Auteur.Prenom, terme) ||
                EF.Functions.Like(l.Auteur.Prenom + " " + l.Auteur.Nom, terme) ||
                EF.Functions.Like(l.Isbn, terme));
        }
        if (r.CategorieId is > 0) query = query.Where(l => l.CategorieId == r.CategorieId);
        if (r.AuteurId is > 0) query = query.Where(l => l.AuteurId == r.AuteurId);
        if (r.Disponible == true) query = query.Where(l => l.NombreDisponibles > 0);

        var desc = string.Equals(r.Ordre, "desc", StringComparison.OrdinalIgnoreCase);
        query = (r.Tri?.ToLowerInvariant()) switch
        {
            TriLivres.Auteur => desc ? query.OrderByDescending(l => l.Auteur.Nom).ThenBy(l => l.Titre) : query.OrderBy(l => l.Auteur.Nom).ThenBy(l => l.Titre),
            TriLivres.Annee => desc ? query.OrderByDescending(l => l.AnneePublication) : query.OrderBy(l => l.AnneePublication),
            TriLivres.Recent => desc || r.Ordre is null ? query.OrderByDescending(l => l.DateAjout).ThenByDescending(l => l.Id) : query.OrderBy(l => l.DateAjout),
            TriLivres.Disponibilite => desc || r.Ordre is null ? query.OrderByDescending(l => l.NombreDisponibles) : query.OrderBy(l => l.NombreDisponibles),
            _ => desc ? query.OrderByDescending(l => l.Titre) : query.OrderBy(l => l.Titre)
        };

        var total = await query.CountAsync(ct);
        var items = await query.Skip((page - 1) * taille).Take(taille).Select(Projections.Livre).ToListAsync(ct);

        return new PagedResult<LivreDto> { Items = items, Page = page, TaillePage = taille, Total = total };
    }

    public Task<LivreDto?> ObtenirAsync(int id, CancellationToken ct = default) =>
        db.Livres.AsNoTracking().Where(l => l.Id == id).Select(Projections.Livre).FirstOrDefaultAsync(ct);

    public async Task<Resultat<LivreDto>> CreerAsync(LivreSaisieDto saisie, CancellationToken ct = default)
    {
        var isbn = IsbnAttribute.Normaliser(saisie.Isbn);
        var erreur = await VerifierAsync(isbn, saisie, idExclu: null, ct);
        if (erreur is not null) return erreur;

        var livre = new Livre
        {
            Isbn = isbn,
            NombreExemplaires = saisie.NombreExemplaires,
            NombreDisponibles = saisie.NombreExemplaires,
            DateAjout = horloge.GetUtcNow().UtcDateTime
        };
        Appliquer(livre, saisie);
        db.Livres.Add(livre);
        await db.SaveChangesAsync(ct);

        return (await ObtenirAsync(livre.Id, ct))!;
    }

    public async Task<Resultat<LivreDto>> ModifierAsync(int id, LivreSaisieDto saisie, CancellationToken ct = default)
    {
        var livre = await db.Livres.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (livre is null) return Erreur.NonTrouve($"Le livre {id} n'existe pas.");

        var isbn = IsbnAttribute.Normaliser(saisie.Isbn);
        var erreur = await VerifierAsync(isbn, saisie, idExclu: id, ct);
        if (erreur is not null) return erreur;

        // Les exemplaires actuellement empruntés doivent rester couverts.
        var empruntes = livre.NombreExemplaires - livre.NombreDisponibles;
        if (saisie.NombreExemplaires < empruntes)
            return Erreur.Conflit($"Impossible de descendre à {saisie.NombreExemplaires} exemplaire(s) : {empruntes} sont actuellement empruntés.");

        livre.Isbn = isbn;
        livre.NombreDisponibles = saisie.NombreExemplaires - empruntes;
        livre.NombreExemplaires = saisie.NombreExemplaires;
        Appliquer(livre, saisie);
        await db.SaveChangesAsync(ct);

        return (await ObtenirAsync(id, ct))!;
    }

    public async Task<Resultat> SupprimerAsync(int id, CancellationToken ct = default)
    {
        var livre = await db.Livres.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (livre is null) return Erreur.NonTrouve($"Le livre {id} n'existe pas.");

        if (await db.Emprunts.AnyAsync(e => e.LivreId == id && e.DateRetourEffective == null, ct))
            return Erreur.Conflit("Ce livre a des emprunts en cours : enregistrez les retours avant de le supprimer.");

        db.Livres.Remove(livre); // l'historique des emprunts est supprimé en cascade
        await db.SaveChangesAsync(ct);
        return Resultat.Ok();
    }

    private async Task<Erreur?> VerifierAsync(string isbn, LivreSaisieDto saisie, int? idExclu, CancellationToken ct)
    {
        if (await db.Livres.AnyAsync(l => l.Isbn == isbn && l.Id != idExclu, ct))
            return Erreur.Conflit($"Un livre avec l'ISBN {isbn} existe déjà.");
        if (!await db.Auteurs.AnyAsync(a => a.Id == saisie.AuteurId, ct))
            return Erreur.Validation($"L'auteur {saisie.AuteurId} n'existe pas.");
        if (!await db.Categories.AnyAsync(c => c.Id == saisie.CategorieId, ct))
            return Erreur.Validation($"La catégorie {saisie.CategorieId} n'existe pas.");
        return null;
    }

    private static void Appliquer(Livre livre, LivreSaisieDto s)
    {
        livre.Titre = s.Titre.Trim();
        livre.Resume = string.IsNullOrWhiteSpace(s.Resume) ? null : s.Resume.Trim();
        livre.AnneePublication = s.AnneePublication;
        livre.CouvertureUrl = string.IsNullOrWhiteSpace(s.CouvertureUrl) ? null : s.CouvertureUrl.Trim();
        livre.AuteurId = s.AuteurId;
        livre.CategorieId = s.CategorieId;
    }
}
