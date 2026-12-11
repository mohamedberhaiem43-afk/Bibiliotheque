using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using MediaLib.Api.Services;
using MediaLib.Shared;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MediaLib.Api.Commun;

/// <summary>
/// Filtre d'endpoint : valide par DataAnnotations chaque argument DTO (types de MediaLib.Shared)
/// et renvoie 400 + ValidationProblemDetails si nécessaire.
/// </summary>
public sealed class ValidationFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        foreach (var argument in context.Arguments)
        {
            if (argument is null || argument.GetType().Assembly != typeof(Roles).Assembly) continue;

            var erreurs = new List<ValidationResult>();
            if (!Validator.TryValidateObject(argument, new ValidationContext(argument), erreurs, validateAllProperties: true))
            {
                var dictionnaire = erreurs
                    .SelectMany(e => (e.MemberNames.Any() ? e.MemberNames : [""]).Select(m => (m, e.ErrorMessage ?? "Valeur invalide.")))
                    .GroupBy(x => x.Item1)
                    .ToDictionary(g => g.Key, g => g.Select(x => x.Item2).ToArray());
                return TypedResults.ValidationProblem(dictionnaire, title: "Données invalides");
            }
        }
        return await next(context);
    }
}

public static class HttpExtensions
{
    /// <summary>Documente des réponses possibles (sans corps) sur un groupe ou un endpoint.</summary>
    public static TBuilder ProducesStatus<TBuilder>(this TBuilder builder, params int[] codes) where TBuilder : IEndpointConventionBuilder
    {
        foreach (var code in codes)
            builder.WithMetadata(new Microsoft.AspNetCore.Http.ProducesResponseTypeMetadata(code));
        return builder;
    }

    /// <summary>Traduit une erreur métier en réponse ProblemDetails avec le bon code HTTP.</summary>
    public static ProblemHttpResult VersProbleme(this Erreur erreur)
    {
        var (code, titre) = erreur.Type switch
        {
            TypeErreur.Validation => (StatusCodes.Status400BadRequest, "Requête invalide"),
            TypeErreur.NonAuthentifie => (StatusCodes.Status401Unauthorized, "Authentification refusée"),
            TypeErreur.Interdit => (StatusCodes.Status403Forbidden, "Accès refusé"),
            TypeErreur.NonTrouve => (StatusCodes.Status404NotFound, "Ressource introuvable"),
            TypeErreur.Conflit => (StatusCodes.Status409Conflict, "Conflit avec une règle de gestion"),
            _ => (StatusCodes.Status500InternalServerError, "Erreur")
        };
        return TypedResults.Problem(detail: erreur.Message, statusCode: code, title: titre);
    }

    public static string IdUtilisateur(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimsMediaLib.Id) ?? throw new InvalidOperationException("Claim 'sub' absent.");

    public static bool PeutGererCatalogue(this ClaimsPrincipal user) =>
        user.IsInRole(Roles.Bibliothecaire) || user.IsInRole(Roles.Admin);
}
