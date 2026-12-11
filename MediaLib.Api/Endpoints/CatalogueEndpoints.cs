using MediaLib.Api.Commun;
using MediaLib.Api.Services;
using MediaLib.Shared;
using MediaLib.Shared.Dtos;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MediaLib.Api.Endpoints;

public static class CatalogueEndpoints
{
    public static void MapCatalogueEndpoints(this IEndpointRouteBuilder app)
    {
        MapLivres(app);
        MapAuteurs(app);
        MapCategories(app);
    }

    // ---------------------------------------------------------------- Livres
    private static void MapLivres(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/livres").WithTags("Livres").AddEndpointFilter<ValidationFilter>();

        g.MapGet("/", async ([AsParameters] LivreRecherche recherche, ILivreService s, CancellationToken ct) =>
                TypedResults.Ok(await s.RechercherAsync(recherche, ct)))
            .WithName("ListerLivres")
            .WithSummary("Liste paginée des livres")
            .WithDescription("Recherche (titre, auteur, ISBN), filtre par catégorie / auteur / disponibilité, tri (titre, auteur, annee, recent, disponibilite) et pagination.")
            .AllowAnonymous();

        g.MapGet("/{id:int}", async Task<Results<Ok<LivreDto>, NotFound>> (int id, ILivreService s, CancellationToken ct) =>
                await s.ObtenirAsync(id, ct) is { } livre ? TypedResults.Ok(livre) : TypedResults.NotFound())
            .WithName("ObtenirLivre")
            .WithSummary("Détail d'un livre")
            .AllowAnonymous();

        g.MapPost("/", async Task<Results<CreatedAtRoute<LivreDto>, ProblemHttpResult>> (LivreSaisieDto dto, ILivreService s, CancellationToken ct) =>
            {
                var r = await s.CreerAsync(dto, ct);
                return r.Succes ? TypedResults.CreatedAtRoute(r.Valeur, "ObtenirLivre", new { id = r.Valeur!.Id }) : r.Erreur!.VersProbleme();
            })
            .WithName("CreerLivre")
            .WithSummary("Créer un livre")
            .RequireAuthorization(Politiques.PeutGererCatalogue)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesStatus(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden);

        g.MapPut("/{id:int}", async Task<Results<Ok<LivreDto>, ProblemHttpResult>> (int id, LivreSaisieDto dto, ILivreService s, CancellationToken ct) =>
            {
                var r = await s.ModifierAsync(id, dto, ct);
                return r.Succes ? TypedResults.Ok(r.Valeur) : r.Erreur!.VersProbleme();
            })
            .WithName("ModifierLivre")
            .WithSummary("Modifier un livre")
            .RequireAuthorization(Politiques.PeutGererCatalogue)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesStatus(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden);

        g.MapDelete("/{id:int}", async Task<Results<NoContent, ProblemHttpResult>> (int id, ILivreService s, CancellationToken ct) =>
            {
                var r = await s.SupprimerAsync(id, ct);
                return r.Succes ? TypedResults.NoContent() : r.Erreur!.VersProbleme();
            })
            .WithName("SupprimerLivre")
            .WithSummary("Supprimer un livre")
            .WithDescription("Refusé (409) si le livre a des emprunts en cours.")
            .RequireAuthorization(Politiques.PeutGererCatalogue)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesStatus(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden);
    }

    // ---------------------------------------------------------------- Auteurs
    private static void MapAuteurs(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/auteurs").WithTags("Auteurs").AddEndpointFilter<ValidationFilter>();

        g.MapGet("/", async (IAuteurService s, CancellationToken ct) => TypedResults.Ok(await s.ListerAsync(ct)))
            .WithName("ListerAuteurs").WithSummary("Liste des auteurs").AllowAnonymous();

        g.MapGet("/{id:int}", async Task<Results<Ok<AuteurDto>, NotFound>> (int id, IAuteurService s, CancellationToken ct) =>
                await s.ObtenirAsync(id, ct) is { } a ? TypedResults.Ok(a) : TypedResults.NotFound())
            .WithName("ObtenirAuteur").WithSummary("Détail d'un auteur").AllowAnonymous();

        g.MapPost("/", async (AuteurSaisieDto dto, IAuteurService s, CancellationToken ct) =>
            {
                var a = await s.CreerAsync(dto, ct);
                return TypedResults.CreatedAtRoute(a, "ObtenirAuteur", new { id = a.Id });
            })
            .WithName("CreerAuteur").WithSummary("Créer un auteur")
            .RequireAuthorization(Politiques.PeutGererCatalogue)
            .ProducesValidationProblem()
            .ProducesStatus(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden);

        g.MapPut("/{id:int}", async Task<Results<Ok<AuteurDto>, ProblemHttpResult>> (int id, AuteurSaisieDto dto, IAuteurService s, CancellationToken ct) =>
            {
                var r = await s.ModifierAsync(id, dto, ct);
                return r.Succes ? TypedResults.Ok(r.Valeur) : r.Erreur!.VersProbleme();
            })
            .WithName("ModifierAuteur").WithSummary("Modifier un auteur")
            .RequireAuthorization(Politiques.PeutGererCatalogue)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesStatus(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden);

        g.MapDelete("/{id:int}", async Task<Results<NoContent, ProblemHttpResult>> (int id, IAuteurService s, CancellationToken ct) =>
            {
                var r = await s.SupprimerAsync(id, ct);
                return r.Succes ? TypedResults.NoContent() : r.Erreur!.VersProbleme();
            })
            .WithName("SupprimerAuteur").WithSummary("Supprimer un auteur")
            .WithDescription("Refusé (409) si l'auteur est lié à au moins un livre.")
            .RequireAuthorization(Politiques.PeutGererCatalogue)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesStatus(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden);
    }

    // ---------------------------------------------------------------- Catégories
    private static void MapCategories(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/categories").WithTags("Catégories").AddEndpointFilter<ValidationFilter>();

        g.MapGet("/", async (ICategorieService s, CancellationToken ct) => TypedResults.Ok(await s.ListerAsync(ct)))
            .WithName("ListerCategories").WithSummary("Liste des catégories").AllowAnonymous();

        g.MapGet("/{id:int}", async Task<Results<Ok<CategorieDto>, NotFound>> (int id, ICategorieService s, CancellationToken ct) =>
                await s.ObtenirAsync(id, ct) is { } c ? TypedResults.Ok(c) : TypedResults.NotFound())
            .WithName("ObtenirCategorie").WithSummary("Détail d'une catégorie").AllowAnonymous();

        g.MapPost("/", async Task<Results<CreatedAtRoute<CategorieDto>, ProblemHttpResult>> (CategorieSaisieDto dto, ICategorieService s, CancellationToken ct) =>
            {
                var r = await s.CreerAsync(dto, ct);
                return r.Succes ? TypedResults.CreatedAtRoute(r.Valeur, "ObtenirCategorie", new { id = r.Valeur!.Id }) : r.Erreur!.VersProbleme();
            })
            .WithName("CreerCategorie").WithSummary("Créer une catégorie")
            .RequireAuthorization(Politiques.PeutGererCatalogue)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesStatus(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden);

        g.MapPut("/{id:int}", async Task<Results<Ok<CategorieDto>, ProblemHttpResult>> (int id, CategorieSaisieDto dto, ICategorieService s, CancellationToken ct) =>
            {
                var r = await s.ModifierAsync(id, dto, ct);
                return r.Succes ? TypedResults.Ok(r.Valeur) : r.Erreur!.VersProbleme();
            })
            .WithName("ModifierCategorie").WithSummary("Modifier une catégorie")
            .RequireAuthorization(Politiques.PeutGererCatalogue)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesStatus(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden);

        g.MapDelete("/{id:int}", async Task<Results<NoContent, ProblemHttpResult>> (int id, ICategorieService s, CancellationToken ct) =>
            {
                var r = await s.SupprimerAsync(id, ct);
                return r.Succes ? TypedResults.NoContent() : r.Erreur!.VersProbleme();
            })
            .WithName("SupprimerCategorie").WithSummary("Supprimer une catégorie")
            .WithDescription("Refusé (409) si la catégorie est liée à au moins un livre.")
            .RequireAuthorization(Politiques.PeutGererCatalogue)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesStatus(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden);
    }
}
