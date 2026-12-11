using System.Security.Claims;
using MediaLib.Api.Commun;
using MediaLib.Api.Services;
using MediaLib.Shared;
using MediaLib.Shared.Dtos;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MediaLib.Api.Endpoints;

public static class EmpruntEndpoints
{
    public static void MapEmpruntEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/emprunts").WithTags("Emprunts").AddEndpointFilter<ValidationFilter>()
            .ProducesStatus(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden);

        g.MapPost("/", async Task<Results<CreatedAtRoute<EmpruntDto>, ProblemHttpResult>> (
                NouvelEmpruntDto dto, ClaimsPrincipal user, IEmpruntService s, CancellationToken ct) =>
            {
                var r = await s.EmprunterAsync(user.IdUtilisateur(), dto.LivreId, ct);
                return r.Succes ? TypedResults.CreatedAtRoute(r.Valeur, "ObtenirEmprunt", new { id = r.Valeur!.Id }) : r.Erreur!.VersProbleme();
            })
            .WithName("Emprunter")
            .WithSummary("Emprunter un livre")
            .WithDescription($"Durée : {ReglesEmprunt.DureeEmpruntJours} jours. 409 si aucun exemplaire disponible ou si {ReglesEmprunt.MaxEmpruntsEnCours} emprunts sont déjà en cours.")
            .RequireAuthorization(Politiques.PeutEmprunter)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        g.MapGet("/moi", async (ClaimsPrincipal user, IEmpruntService s, CancellationToken ct) =>
                TypedResults.Ok(await s.MesEmpruntsAsync(user.IdUtilisateur(), ct)))
            .WithName("MesEmprunts")
            .WithSummary("Mes emprunts (en cours et historique)")
            .RequireAuthorization(Politiques.PeutEmprunter);

        g.MapGet("/{id:int}", async Task<Results<Ok<EmpruntDto>, NotFound, ForbidHttpResult>> (
                int id, ClaimsPrincipal user, IEmpruntService s, CancellationToken ct) =>
            {
                var emprunt = await s.ObtenirAsync(id, ct);
                if (emprunt is null) return TypedResults.NotFound();
                // Propriété de la ressource : un membre ne lit que ses propres emprunts.
                if (emprunt.UtilisateurId != user.IdUtilisateur() && !user.PeutGererCatalogue())
                    return TypedResults.Forbid();
                return TypedResults.Ok(emprunt);
            })
            .WithName("ObtenirEmprunt")
            .WithSummary("Détail d'un emprunt")
            .WithDescription("Un membre ne peut consulter que ses propres emprunts (403 sinon).")
            .RequireAuthorization(Politiques.PeutEmprunter);

        g.MapGet("/", async (bool? enRetard, bool? enCours, string? recherche, IEmpruntService s, CancellationToken ct) =>
                TypedResults.Ok(await s.ListerAsync(enRetard, enCours, recherche, ct)))
            .WithName("ListerEmprunts")
            .WithSummary("Tous les emprunts (filtrables)")
            .WithDescription("Filtres : enRetard=true|false, enCours=true|false, recherche (titre, nom, e-mail).")
            .RequireAuthorization(Politiques.PeutGererCatalogue);

        g.MapPost("/{id:int}/retour", async Task<Results<Ok<EmpruntDto>, ProblemHttpResult>> (int id, IEmpruntService s, CancellationToken ct) =>
            {
                var r = await s.RetournerAsync(id, ct);
                return r.Succes ? TypedResults.Ok(r.Valeur) : r.Erreur!.VersProbleme();
            })
            .WithName("EnregistrerRetour")
            .WithSummary("Enregistrer le retour d'un livre")
            .RequireAuthorization(Politiques.PeutGererCatalogue)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
