using System.Security.Claims;
using MediaLib.Api.Commun;
using MediaLib.Api.Services;
using MediaLib.Shared;
using MediaLib.Shared.Dtos;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MediaLib.Api.Endpoints;

public static class AuthEndpoints
{
    public const string PolitiqueRateLimit = "auth";

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/auth").WithTags("Authentification")
            .AddEndpointFilter<ValidationFilter>()
            .RequireRateLimiting(PolitiqueRateLimit)
            .ProducesStatus(StatusCodes.Status429TooManyRequests);

        g.MapPost("/inscription", async Task<Results<CreatedAtRoute<ProfilDto>, ProblemHttpResult>> (InscriptionDto dto, IAuthService s, CancellationToken ct) =>
            {
                var r = await s.InscrireAsync(dto, ct);
                return r.Succes ? TypedResults.CreatedAtRoute(r.Valeur, "MonProfil") : r.Erreur!.VersProbleme();
            })
            .WithName("Inscription")
            .WithSummary("Créer un compte (rôle Membre)")
            .AllowAnonymous()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        g.MapPost("/connexion", async Task<Results<Ok<JetonsDto>, ProblemHttpResult>> (ConnexionDto dto, IAuthService s, CancellationToken ct) =>
            {
                var r = await s.ConnecterAsync(dto, ct);
                return r.Succes ? TypedResults.Ok(r.Valeur) : r.Erreur!.VersProbleme();
            })
            .WithName("Connexion")
            .WithSummary("Se connecter : renvoie un access token JWT (15 min) et un refresh token")
            .WithDescription("Le compte est verrouillé 15 minutes après 5 échecs consécutifs.")
            .AllowAnonymous()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        g.MapPost("/refresh", async Task<Results<Ok<JetonsDto>, ProblemHttpResult>> (RefreshDto dto, IAuthService s, CancellationToken ct) =>
            {
                var r = await s.RafraichirAsync(dto.RefreshToken, ct);
                return r.Succes ? TypedResults.Ok(r.Valeur) : r.Erreur!.VersProbleme();
            })
            .WithName("RafraichirJeton")
            .WithSummary("Renouveler l'access token (rotation du refresh token)")
            .AllowAnonymous()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        g.MapPost("/deconnexion", async (RefreshDto dto, ClaimsPrincipal user, IAuthService s, CancellationToken ct) =>
            {
                await s.DeconnecterAsync(dto.RefreshToken, user.IdUtilisateur(), ct);
                return TypedResults.NoContent();
            })
            .WithName("Deconnexion")
            .WithSummary("Se déconnecter : révoque le refresh token")
            .RequireAuthorization()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized);

        g.MapGet("/moi", async Task<Results<Ok<ProfilDto>, NotFound>> (ClaimsPrincipal user, IAuthService s, CancellationToken ct) =>
                await s.ProfilAsync(user.IdUtilisateur(), ct) is { } p ? TypedResults.Ok(p) : TypedResults.NotFound())
            .WithName("MonProfil")
            .WithSummary("Profil de l'utilisateur connecté")
            .RequireAuthorization()
            .Produces(StatusCodes.Status401Unauthorized);

        g.MapPut("/moi", async Task<Results<Ok<ProfilDto>, ProblemHttpResult>> (ModifierProfilDto dto, ClaimsPrincipal user, IAuthService s, CancellationToken ct) =>
            {
                var r = await s.ModifierProfilAsync(user.IdUtilisateur(), dto, ct);
                return r.Succes ? TypedResults.Ok(r.Valeur) : r.Erreur!.VersProbleme();
            })
            .WithName("ModifierMonProfil")
            .WithSummary("Modifier son profil (nom, prénom)")
            .RequireAuthorization(Politiques.PeutEmprunter)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized);
    }

    public static void MapUtilisateurEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/utilisateurs").WithTags("Administration")
            .AddEndpointFilter<ValidationFilter>()
            .RequireAuthorization(Politiques.EstAdmin)
            .ProducesStatus(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden);

        g.MapGet("/", async (string? recherche, IUtilisateurService s, CancellationToken ct) =>
                TypedResults.Ok(await s.ListerAsync(recherche, ct)))
            .WithName("ListerUtilisateurs")
            .WithSummary("Liste des utilisateurs avec leur rôle et leur statut");

        g.MapPut("/{id}/role", async Task<Results<Ok<UtilisateurAdminDto>, ProblemHttpResult>> (string id, ChangerRoleDto dto, ClaimsPrincipal user, IUtilisateurService s, CancellationToken ct) =>
            {
                var r = await s.ChangerRoleAsync(user.IdUtilisateur(), id, dto.Role, ct);
                return r.Succes ? TypedResults.Ok(r.Valeur) : r.Erreur!.VersProbleme();
            })
            .WithName("ChangerRole")
            .WithSummary("Attribuer un rôle à un utilisateur")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        g.MapPut("/{id}/statut", async Task<Results<Ok<UtilisateurAdminDto>, ProblemHttpResult>> (string id, ChangerStatutDto dto, ClaimsPrincipal user, IUtilisateurService s, CancellationToken ct) =>
            {
                var r = await s.ChangerStatutAsync(user.IdUtilisateur(), id, dto.EstActif, ct);
                return r.Succes ? TypedResults.Ok(r.Valeur) : r.Erreur!.VersProbleme();
            })
            .WithName("ChangerStatut")
            .WithSummary("Activer ou désactiver un compte")
            .WithDescription("La désactivation révoque tous les refresh tokens de l'utilisateur.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
