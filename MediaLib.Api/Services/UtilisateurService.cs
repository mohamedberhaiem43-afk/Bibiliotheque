using MediaLib.Api.Persistance;
using MediaLib.Shared;
using MediaLib.Shared.Dtos;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MediaLib.Api.Services;

public interface IUtilisateurService
{
    Task<List<UtilisateurAdminDto>> ListerAsync(string? recherche, CancellationToken ct = default);
    Task<Resultat<UtilisateurAdminDto>> ChangerRoleAsync(string adminId, string id, string role, CancellationToken ct = default);
    Task<Resultat<UtilisateurAdminDto>> ChangerStatutAsync(string adminId, string id, bool estActif, CancellationToken ct = default);
}

public class UtilisateurService(MediaLibDbContext db, UserManager<Utilisateur> userManager, TimeProvider horloge) : IUtilisateurService
{
    public async Task<List<UtilisateurAdminDto>> ListerAsync(string? recherche, CancellationToken ct = default)
    {
        var maintenant = horloge.GetUtcNow();
        var query = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(recherche))
        {
            var terme = $"%{recherche.Trim()}%";
            query = query.Where(u => EF.Functions.Like(u.Nom, terme) || EF.Functions.Like(u.Prenom, terme) || EF.Functions.Like(u.Email!, terme));
        }

        // Rôle principal de chaque utilisateur (un seul rôle par compte dans MediaLib).
        var roles = await (from ur in db.UserRoles
                           join r in db.Roles on ur.RoleId equals r.Id
                           select new { ur.UserId, r.Name }).ToListAsync(ct);
        var roleParUtilisateur = roles.GroupBy(x => x.UserId).ToDictionary(g => g.Key, g => g.Select(x => x.Name!).ToList());

        var utilisateurs = await query
            .OrderBy(u => u.Nom).ThenBy(u => u.Prenom)
            .Select(u => new
            {
                u.Id, u.Email, u.Nom, u.Prenom, u.DateInscription, u.EstActif, u.LockoutEnd,
                EmpruntsEnCours = u.Emprunts.Count(e => e.DateRetourEffective == null)
            })
            .ToListAsync(ct);

        return utilisateurs.Select(u => new UtilisateurAdminDto
        {
            Id = u.Id,
            Email = u.Email ?? "",
            Nom = u.Nom,
            Prenom = u.Prenom,
            DateInscription = u.DateInscription,
            EstActif = u.EstActif,
            EstVerrouille = u.LockoutEnd > maintenant,
            EmpruntsEnCours = u.EmpruntsEnCours,
            Role = RolePrincipal(roleParUtilisateur.GetValueOrDefault(u.Id))
        }).ToList();
    }

    public async Task<Resultat<UtilisateurAdminDto>> ChangerRoleAsync(string adminId, string id, string role, CancellationToken ct = default)
    {
        if (!Roles.Tous.Contains(role)) return Erreur.Validation($"Rôle inconnu : {role}.");
        if (adminId == id) return Erreur.Conflit("Vous ne pouvez pas modifier votre propre rôle.");

        var u = await userManager.FindByIdAsync(id);
        if (u is null) return Erreur.NonTrouve("Utilisateur introuvable.");

        var actuels = await userManager.GetRolesAsync(u);
        await userManager.RemoveFromRolesAsync(u, actuels);
        await userManager.AddToRoleAsync(u, role);
        // Le nouveau rôle sera présent dans le prochain access token (au plus tard après 15 min, au rafraîchissement).

        return await ObtenirAsync(id, ct);
    }

    public async Task<Resultat<UtilisateurAdminDto>> ChangerStatutAsync(string adminId, string id, bool estActif, CancellationToken ct = default)
    {
        if (adminId == id) return Erreur.Conflit("Vous ne pouvez pas désactiver votre propre compte.");

        var u = await userManager.FindByIdAsync(id);
        if (u is null) return Erreur.NonTrouve("Utilisateur introuvable.");

        u.EstActif = estActif;
        if (estActif)
        {
            // Réactivation : on lève aussi un éventuel verrouillage.
            u.LockoutEnd = null;
            u.AccessFailedCount = 0;
        }
        await userManager.UpdateAsync(u);

        if (!estActif)
        {
            // Désactivation : révocation immédiate de tous les refresh tokens.
            var maintenant = horloge.GetUtcNow().UtcDateTime;
            await db.RefreshTokens.Where(r => r.UtilisateurId == id && r.RevoqueLe == null)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.RevoqueLe, maintenant), ct);
        }

        return await ObtenirAsync(id, ct);
    }

    private async Task<Resultat<UtilisateurAdminDto>> ObtenirAsync(string id, CancellationToken ct)
    {
        var liste = await ListerAsync(null, ct);
        var dto = liste.FirstOrDefault(u => u.Id == id);
        return dto is null ? Erreur.NonTrouve("Utilisateur introuvable.") : dto;
    }

    private static string RolePrincipal(List<string>? roles) =>
        roles is null ? "" :
        roles.Contains(Roles.Admin) ? Roles.Admin :
        roles.Contains(Roles.Bibliothecaire) ? Roles.Bibliothecaire :
        roles.FirstOrDefault() ?? "";
}
