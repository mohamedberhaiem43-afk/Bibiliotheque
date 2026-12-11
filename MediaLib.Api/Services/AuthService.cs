using MediaLib.Api.Persistance;
using MediaLib.Shared;
using MediaLib.Shared.Dtos;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MediaLib.Api.Services;

public interface IAuthService
{
    Task<Resultat<ProfilDto>> InscrireAsync(InscriptionDto dto, CancellationToken ct = default);
    Task<Resultat<JetonsDto>> ConnecterAsync(ConnexionDto dto, CancellationToken ct = default);
    Task<Resultat<JetonsDto>> RafraichirAsync(string refreshToken, CancellationToken ct = default);
    Task DeconnecterAsync(string refreshToken, string utilisateurId, CancellationToken ct = default);
    Task<ProfilDto?> ProfilAsync(string utilisateurId, CancellationToken ct = default);
    Task<Resultat<ProfilDto>> ModifierProfilAsync(string utilisateurId, ModifierProfilDto dto, CancellationToken ct = default);
}

public class AuthService(
    MediaLibDbContext db,
    UserManager<Utilisateur> userManager,
    SignInManager<Utilisateur> signInManager,
    IJetonService jetons,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider horloge,
    ILogger<AuthService> logger) : IAuthService
{
    private DateTime Maintenant => horloge.GetUtcNow().UtcDateTime;

    public async Task<Resultat<ProfilDto>> InscrireAsync(InscriptionDto dto, CancellationToken ct = default)
    {
        if (await userManager.FindByEmailAsync(dto.Email) is not null)
            return Erreur.Conflit("Un compte existe déjà avec cette adresse e-mail.");

        var utilisateur = new Utilisateur
        {
            UserName = dto.Email,
            Email = dto.Email,
            Nom = dto.Nom.Trim(),
            Prenom = dto.Prenom.Trim(),
            DateInscription = Maintenant
        };

        var creation = await userManager.CreateAsync(utilisateur, dto.MotDePasse);
        if (!creation.Succeeded)
            return Erreur.Validation(string.Join(" ", creation.Errors.Select(e => e.Description)));

        await userManager.AddToRoleAsync(utilisateur, Roles.Membre);
        logger.LogInformation("Nouvel utilisateur inscrit : {Email}", dto.Email);
        return (await ProfilAsync(utilisateur.Id, ct))!;
    }

    public async Task<Resultat<JetonsDto>> ConnecterAsync(ConnexionDto dto, CancellationToken ct = default)
    {
        var utilisateur = await userManager.FindByEmailAsync(dto.Email);
        if (utilisateur is null)
            return Erreur.NonAuthentifie("E-mail ou mot de passe incorrect.");

        if (!utilisateur.EstActif)
            return Erreur.Interdit("Ce compte a été désactivé par un administrateur.");

        // lockoutOnFailure : verrouillage du compte après 5 échecs (cf. options Identity).
        var verification = await signInManager.CheckPasswordSignInAsync(utilisateur, dto.MotDePasse, lockoutOnFailure: true);
        if (verification.IsLockedOut)
        {
            var fin = utilisateur.LockoutEnd?.UtcDateTime;
            var minutes = fin is null ? 0 : (int)Math.Ceiling((fin.Value - Maintenant).TotalMinutes);
            return Erreur.Interdit($"Compte verrouillé après trop de tentatives. Réessayez dans {Math.Max(minutes, 1)} minute(s).");
        }
        if (!verification.Succeeded)
        {
            var restants = userManager.Options.Lockout.MaxFailedAccessAttempts - await userManager.GetAccessFailedCountAsync(utilisateur);
            return Erreur.NonAuthentifie($"E-mail ou mot de passe incorrect ({restants} tentative(s) restante(s) avant verrouillage).");
        }

        return await EmettreJetonsAsync(utilisateur, ct);
    }

    public async Task<Resultat<JetonsDto>> RafraichirAsync(string refreshToken, CancellationToken ct = default)
    {
        var hash = jetons.Hacher(refreshToken);
        var stocke = await db.RefreshTokens.Include(r => r.Utilisateur).FirstOrDefaultAsync(r => r.TokenHash == hash, ct);
        if (stocke is null)
            return Erreur.NonAuthentifie("Refresh token invalide.");

        if (stocke.RevoqueLe is not null)
        {
            // Réutilisation d'un jeton déjà consommé : vol probable -> on révoque toute la famille.
            logger.LogWarning("Réutilisation d'un refresh token révoqué pour {UserId}", stocke.UtilisateurId);
            await RevoquerTousAsync(stocke.UtilisateurId, ct);
            return Erreur.NonAuthentifie("Refresh token révoqué.");
        }
        if (stocke.ExpireLe <= Maintenant)
            return Erreur.NonAuthentifie("Refresh token expiré.");
        if (!stocke.Utilisateur.EstActif)
            return Erreur.Interdit("Ce compte a été désactivé par un administrateur.");

        // Rotation : l'ancien jeton est révoqué, un nouveau couple est émis.
        stocke.RevoqueLe = Maintenant;
        return await EmettreJetonsAsync(stocke.Utilisateur, ct);
    }

    public async Task DeconnecterAsync(string refreshToken, string utilisateurId, CancellationToken ct = default)
    {
        var hash = jetons.Hacher(refreshToken);
        var stocke = await db.RefreshTokens.FirstOrDefaultAsync(r => r.TokenHash == hash && r.UtilisateurId == utilisateurId, ct);
        if (stocke is { RevoqueLe: null })
        {
            stocke.RevoqueLe = Maintenant;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<ProfilDto?> ProfilAsync(string utilisateurId, CancellationToken ct = default)
    {
        var u = await userManager.FindByIdAsync(utilisateurId);
        if (u is null) return null;

        return new ProfilDto
        {
            Id = u.Id,
            Email = u.Email ?? "",
            Nom = u.Nom,
            Prenom = u.Prenom,
            DateInscription = u.DateInscription,
            Roles = (await userManager.GetRolesAsync(u)).ToList(),
            EmpruntsEnCours = await db.Emprunts.CountAsync(e => e.UtilisateurId == u.Id && e.DateRetourEffective == null, ct)
        };
    }

    public async Task<Resultat<ProfilDto>> ModifierProfilAsync(string utilisateurId, ModifierProfilDto dto, CancellationToken ct = default)
    {
        var u = await userManager.FindByIdAsync(utilisateurId);
        if (u is null) return Erreur.NonTrouve("Utilisateur introuvable.");

        u.Nom = dto.Nom.Trim();
        u.Prenom = dto.Prenom.Trim();
        var maj = await userManager.UpdateAsync(u);
        if (!maj.Succeeded)
            return Erreur.Validation(string.Join(" ", maj.Errors.Select(e => e.Description)));

        return (await ProfilAsync(utilisateurId, ct))!;
    }

    private async Task<Resultat<JetonsDto>> EmettreJetonsAsync(Utilisateur utilisateur, CancellationToken ct)
    {
        var roles = await userManager.GetRolesAsync(utilisateur);
        var (access, accessExpiration) = jetons.CreerAccessToken(utilisateur, roles);
        var (refresh, refreshHash) = jetons.CreerRefreshToken();
        var refreshExpiration = Maintenant.AddDays(jwtOptions.Value.RefreshTokenDays);

        db.RefreshTokens.Add(new RefreshToken
        {
            TokenHash = refreshHash,
            UtilisateurId = utilisateur.Id,
            CreeLe = Maintenant,
            ExpireLe = refreshExpiration
        });

        // Ménage : on supprime les jetons expirés de l'utilisateur.
        await db.RefreshTokens.Where(r => r.UtilisateurId == utilisateur.Id && r.ExpireLe < Maintenant).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);

        return new JetonsDto
        {
            AccessToken = access,
            AccessTokenExpiration = accessExpiration,
            RefreshToken = refresh,
            RefreshTokenExpiration = refreshExpiration
        };
    }

    private async Task RevoquerTousAsync(string utilisateurId, CancellationToken ct)
    {
        var maintenant = Maintenant;
        await db.RefreshTokens
            .Where(r => r.UtilisateurId == utilisateurId && r.RevoqueLe == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.RevoqueLe, maintenant), ct);
    }
}
