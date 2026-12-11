using System.ComponentModel.DataAnnotations;
using MediaLib.Shared.Validation;

namespace MediaLib.Shared.Dtos;

/// <summary>Résultat paginé générique.</summary>
public class PagedResult<T>
{
    public List<T> Items { get; set; } = [];
    public int Page { get; set; }
    public int TaillePage { get; set; }
    public int Total { get; set; }
    public int TotalPages => TaillePage <= 0 ? 0 : (int)Math.Ceiling(Total / (double)TaillePage);
}

/// <summary>Options de tri du catalogue.</summary>
public static class TriLivres
{
    public const string Titre = "titre";
    public const string Auteur = "auteur";
    public const string Annee = "annee";
    public const string Recent = "recent";
    public const string Disponibilite = "disponibilite";
}

public class LivreDto
{
    public int Id { get; set; }
    public string Titre { get; set; } = "";
    public string Isbn { get; set; } = "";
    public string? Resume { get; set; }
    public int AnneePublication { get; set; }
    public int NombreExemplaires { get; set; }
    public int NombreDisponibles { get; set; }
    public string? CouvertureUrl { get; set; }
    public DateTime DateAjout { get; set; }
    public int AuteurId { get; set; }
    public string AuteurNomComplet { get; set; } = "";
    public int CategorieId { get; set; }
    public string CategorieLibelle { get; set; } = "";
    public bool EstDisponible => NombreDisponibles > 0;
}

/// <summary>Données saisies pour créer ou modifier un livre.</summary>
public class LivreSaisieDto
{
    [Required(ErrorMessage = "Le titre est obligatoire.")]
    [StringLength(200, ErrorMessage = "Le titre ne doit pas dépasser 200 caractères.")]
    public string Titre { get; set; } = "";

    [Required(ErrorMessage = "L'ISBN est obligatoire.")]
    [Isbn]
    public string Isbn { get; set; } = "";

    [StringLength(2000, ErrorMessage = "Le résumé ne doit pas dépasser 2000 caractères.")]
    public string? Resume { get; set; }

    [Range(1450, 2100, ErrorMessage = "L'année de publication doit être comprise entre 1450 et 2100.")]
    public int AnneePublication { get; set; } = DateTime.Today.Year;

    [Range(1, 1000, ErrorMessage = "Le nombre d'exemplaires doit être compris entre 1 et 1000.")]
    public int NombreExemplaires { get; set; } = 1;

    [Url(ErrorMessage = "L'URL de couverture n'est pas valide.")]
    [StringLength(500)]
    public string? CouvertureUrl { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Veuillez choisir un auteur.")]
    public int AuteurId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Veuillez choisir une catégorie.")]
    public int CategorieId { get; set; }
}

public class AuteurDto
{
    public int Id { get; set; }
    public string Nom { get; set; } = "";
    public string Prenom { get; set; } = "";
    public string? Biographie { get; set; }
    public int NombreLivres { get; set; }
    public string NomComplet => $"{Prenom} {Nom}".Trim();
}

public class AuteurSaisieDto
{
    [Required(ErrorMessage = "Le nom est obligatoire.")]
    [StringLength(100, ErrorMessage = "Le nom ne doit pas dépasser 100 caractères.")]
    public string Nom { get; set; } = "";

    [Required(ErrorMessage = "Le prénom est obligatoire.")]
    [StringLength(100, ErrorMessage = "Le prénom ne doit pas dépasser 100 caractères.")]
    public string Prenom { get; set; } = "";

    [StringLength(2000, ErrorMessage = "La biographie ne doit pas dépasser 2000 caractères.")]
    public string? Biographie { get; set; }
}

public class CategorieDto
{
    public int Id { get; set; }
    public string Libelle { get; set; } = "";
    public int NombreLivres { get; set; }
}

public class CategorieSaisieDto
{
    [Required(ErrorMessage = "Le libellé est obligatoire.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Le libellé doit contenir entre 2 et 100 caractères.")]
    public string Libelle { get; set; } = "";
}
