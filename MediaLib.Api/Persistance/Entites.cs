using Microsoft.AspNetCore.Identity;

namespace MediaLib.Api.Persistance;

// Entités EF Core : elles ne sortent JAMAIS de l'API (le client Blazor n'utilise que les DTO de MediaLib.Shared).

public class Livre
{
    public int Id { get; set; }
    public string Titre { get; set; } = "";
    public string Isbn { get; set; } = "";
    public string? Resume { get; set; }
    public int AnneePublication { get; set; }
    public int NombreExemplaires { get; set; }
    public int NombreDisponibles { get; set; }
    public string? CouvertureUrl { get; set; }
    public DateTime DateAjout { get; set; } = DateTime.UtcNow;

    public int AuteurId { get; set; }
    public Auteur Auteur { get; set; } = null!;

    public int CategorieId { get; set; }
    public Categorie Categorie { get; set; } = null!;

    public List<Emprunt> Emprunts { get; set; } = [];
}

public class Auteur
{
    public int Id { get; set; }
    public string Nom { get; set; } = "";
    public string Prenom { get; set; } = "";
    public string? Biographie { get; set; }
    public List<Livre> Livres { get; set; } = [];
}

public class Categorie
{
    public int Id { get; set; }
    public string Libelle { get; set; } = "";
    public List<Livre> Livres { get; set; } = [];
}

public class Emprunt
{
    public int Id { get; set; }

    public int LivreId { get; set; }
    public Livre Livre { get; set; } = null!;

    public string UtilisateurId { get; set; } = "";
    public Utilisateur Utilisateur { get; set; } = null!;

    public DateTime DateEmprunt { get; set; }
    public DateTime DateRetourPrevue { get; set; }
    public DateTime? DateRetourEffective { get; set; }
}

public class Utilisateur : IdentityUser
{
    public string Nom { get; set; } = "";
    public string Prenom { get; set; } = "";
    public DateTime DateInscription { get; set; } = DateTime.UtcNow;

    /// <summary>Compte désactivé par un administrateur : connexion et rafraîchissement refusés.</summary>
    public bool EstActif { get; set; } = true;

    public List<Emprunt> Emprunts { get; set; } = [];
    public List<RefreshToken> RefreshTokens { get; set; } = [];
}

/// <summary>Refresh token persisté (seul son hash SHA-256 est stocké).</summary>
public class RefreshToken
{
    public int Id { get; set; }
    public string TokenHash { get; set; } = "";
    public string UtilisateurId { get; set; } = "";
    public Utilisateur Utilisateur { get; set; } = null!;
    public DateTime CreeLe { get; set; }
    public DateTime ExpireLe { get; set; }
    public DateTime? RevoqueLe { get; set; }

    public bool EstActif => RevoqueLe is null && DateTime.UtcNow < ExpireLe;
}
