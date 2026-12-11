using MediaLib.Api.Persistance;
using MediaLib.Shared;
using MediaLib.Shared.Dtos;
using Microsoft.EntityFrameworkCore;

namespace MediaLib.Api.Services;

public interface IEmpruntService
{
    Task<Resultat<EmpruntDto>> EmprunterAsync(string utilisateurId, int livreId, CancellationToken ct = default);
    Task<MesEmpruntsDto> MesEmpruntsAsync(string utilisateurId, CancellationToken ct = default);
    Task<EmpruntDto?> ObtenirAsync(int id, CancellationToken ct = default);
    Task<List<EmpruntDto>> ListerAsync(bool? enRetard, bool? enCours, string? recherche, CancellationToken ct = default);
    Task<Resultat<EmpruntDto>> RetournerAsync(int id, CancellationToken ct = default);
}

public class EmpruntService(MediaLibDbContext db, TimeProvider horloge) : IEmpruntService
{
    private DateTime Maintenant => horloge.GetUtcNow().UtcDateTime;

    public async Task<Resultat<EmpruntDto>> EmprunterAsync(string utilisateurId, int livreId, CancellationToken ct = default)
    {
        var livre = await db.Livres.AsNoTracking().FirstOrDefaultAsync(l => l.Id == livreId, ct);
        if (livre is null) return Erreur.NonTrouve($"Le livre {livreId} n'existe pas.");

        // Règle : 5 emprunts en cours maximum.
        var enCours = await db.Emprunts.CountAsync(e => e.UtilisateurId == utilisateurId && e.DateRetourEffective == null, ct);
        if (enCours >= ReglesEmprunt.MaxEmpruntsEnCours)
            return Erreur.Conflit($"Vous avez déjà {enCours} emprunts en cours (maximum {ReglesEmprunt.MaxEmpruntsEnCours}). Rendez un livre avant d'en emprunter un autre.");

        if (await db.Emprunts.AnyAsync(e => e.UtilisateurId == utilisateurId && e.LivreId == livreId && e.DateRetourEffective == null, ct))
            return Erreur.Conflit("Vous avez déjà un exemplaire de ce livre en cours d'emprunt.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Règle : un livre sans exemplaire disponible ne peut pas être emprunté.
        // Décrément atomique et conditionnel (pas de survente en cas d'accès concurrents).
        var maj = await db.Livres
            .Where(l => l.Id == livreId && l.NombreDisponibles > 0)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.NombreDisponibles, l => l.NombreDisponibles - 1), ct);
        if (maj == 0)
            return Erreur.Conflit($"« {livre.Titre} » n'a plus d'exemplaire disponible.");

        // Règle : un emprunt dure 21 jours.
        var emprunt = new Emprunt
        {
            LivreId = livreId,
            UtilisateurId = utilisateurId,
            DateEmprunt = Maintenant,
            DateRetourPrevue = Maintenant.AddDays(ReglesEmprunt.DureeEmpruntJours)
        };
        db.Emprunts.Add(emprunt);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return (await ObtenirAsync(emprunt.Id, ct))!;
    }

    public async Task<MesEmpruntsDto> MesEmpruntsAsync(string utilisateurId, CancellationToken ct = default)
    {
        var emprunts = await db.Emprunts.AsNoTracking()
            .Where(e => e.UtilisateurId == utilisateurId)
            .OrderByDescending(e => e.DateEmprunt)
            .Select(Projections.Emprunt)
            .ToListAsync(ct);

        return new MesEmpruntsDto
        {
            EnCours = emprunts.Where(e => e.DateRetourEffective is null).OrderBy(e => e.DateRetourPrevue).ToList(),
            Historique = emprunts.Where(e => e.DateRetourEffective is not null).ToList()
        };
    }

    public Task<EmpruntDto?> ObtenirAsync(int id, CancellationToken ct = default) =>
        db.Emprunts.AsNoTracking().Where(e => e.Id == id).Select(Projections.Emprunt).FirstOrDefaultAsync(ct);

    public async Task<List<EmpruntDto>> ListerAsync(bool? enRetard, bool? enCours, string? recherche, CancellationToken ct = default)
    {
        var maintenant = Maintenant;
        IQueryable<Emprunt> query = db.Emprunts.AsNoTracking();

        if (enRetard == true)
            query = query.Where(e => e.DateRetourEffective == null && e.DateRetourPrevue < maintenant);
        else if (enRetard == false)
            query = query.Where(e => !(e.DateRetourEffective == null && e.DateRetourPrevue < maintenant));

        if (enCours == true) query = query.Where(e => e.DateRetourEffective == null);
        else if (enCours == false) query = query.Where(e => e.DateRetourEffective != null);

        if (!string.IsNullOrWhiteSpace(recherche))
        {
            var terme = $"%{recherche.Trim()}%";
            query = query.Where(e =>
                EF.Functions.Like(e.Livre.Titre, terme) ||
                EF.Functions.Like(e.Utilisateur.Nom, terme) ||
                EF.Functions.Like(e.Utilisateur.Prenom, terme) ||
                EF.Functions.Like(e.Utilisateur.Email!, terme));
        }

        return await query
            .OrderBy(e => e.DateRetourEffective != null)  // en cours d'abord
            .ThenBy(e => e.DateRetourPrevue)
            .Select(Projections.Emprunt)
            .ToListAsync(ct);
    }

    public async Task<Resultat<EmpruntDto>> RetournerAsync(int id, CancellationToken ct = default)
    {
        var emprunt = await db.Emprunts.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        if (emprunt is null) return Erreur.NonTrouve($"L'emprunt {id} n'existe pas.");
        if (emprunt.DateRetourEffective is not null)
            return Erreur.Conflit($"Ce livre a déjà été rendu le {emprunt.DateRetourEffective.Value.ToLocalTime():dd/MM/yyyy}.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Clôture conditionnelle : si deux retours sont enregistrés en même temps, un seul passe.
        var maintenant = Maintenant;
        var clos = await db.Emprunts
            .Where(e => e.Id == id && e.DateRetourEffective == null)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.DateRetourEffective, maintenant), ct);
        if (clos == 0) return Erreur.Conflit("Ce livre a déjà été rendu.");

        // Incrément atomique, symétrique du décrément réalisé à l'emprunt.
        await db.Livres
            .Where(l => l.Id == emprunt.LivreId && l.NombreDisponibles < l.NombreExemplaires)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.NombreDisponibles, l => l.NombreDisponibles + 1), ct);

        await transaction.CommitAsync(ct);
        return (await ObtenirAsync(id, ct))!;
    }
}
