using System.Linq.Expressions;
using MediaLib.Api.Persistance;
using MediaLib.Shared.Dtos;

namespace MediaLib.Api.Services;

/// <summary>Projections entité → DTO, traduites en SQL par EF Core.</summary>
public static class Projections
{
    public static readonly Expression<Func<Livre, LivreDto>> Livre = l => new LivreDto
    {
        Id = l.Id,
        Titre = l.Titre,
        Isbn = l.Isbn,
        Resume = l.Resume,
        AnneePublication = l.AnneePublication,
        NombreExemplaires = l.NombreExemplaires,
        NombreDisponibles = l.NombreDisponibles,
        CouvertureUrl = l.CouvertureUrl,
        DateAjout = l.DateAjout,
        AuteurId = l.AuteurId,
        AuteurNomComplet = l.Auteur.Prenom + " " + l.Auteur.Nom,
        CategorieId = l.CategorieId,
        CategorieLibelle = l.Categorie.Libelle
    };

    public static readonly Expression<Func<Emprunt, EmpruntDto>> Emprunt = e => new EmpruntDto
    {
        Id = e.Id,
        LivreId = e.LivreId,
        LivreTitre = e.Livre.Titre,
        LivreAuteur = e.Livre.Auteur.Prenom + " " + e.Livre.Auteur.Nom,
        UtilisateurId = e.UtilisateurId,
        UtilisateurNomComplet = e.Utilisateur.Prenom + " " + e.Utilisateur.Nom,
        UtilisateurEmail = e.Utilisateur.Email ?? "",
        DateEmprunt = e.DateEmprunt,
        DateRetourPrevue = e.DateRetourPrevue,
        DateRetourEffective = e.DateRetourEffective
    };
}
