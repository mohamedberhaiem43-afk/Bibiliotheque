using System.ComponentModel.DataAnnotations;

namespace MediaLib.Shared.Dtos;

public class InscriptionDto
{
    [Required(ErrorMessage = "Le nom est obligatoire.")]
    [StringLength(100)]
    public string Nom { get; set; } = "";

    [Required(ErrorMessage = "Le prénom est obligatoire.")]
    [StringLength(100)]
    public string Prenom { get; set; } = "";

    [Required(ErrorMessage = "L'e-mail est obligatoire.")]
    [EmailAddress(ErrorMessage = "L'adresse e-mail n'est pas valide.")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Le mot de passe est obligatoire.")]
    [MinLength(8, ErrorMessage = "Le mot de passe doit contenir au moins 8 caractères.")]
    [RegularExpression(@"^(?=.*[A-Z])(?=.*\d).+$",
        ErrorMessage = "Le mot de passe doit contenir au moins une majuscule et un chiffre.")]
    public string MotDePasse { get; set; } = "";

    [Required(ErrorMessage = "Veuillez confirmer le mot de passe.")]
    [Compare(nameof(MotDePasse), ErrorMessage = "Les mots de passe ne correspondent pas.")]
    public string ConfirmationMotDePasse { get; set; } = "";
}

public class ConnexionDto
{
    [Required(ErrorMessage = "L'e-mail est obligatoire.")]
    [EmailAddress(ErrorMessage = "L'adresse e-mail n'est pas valide.")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Le mot de passe est obligatoire.")]
    public string MotDePasse { get; set; } = "";
}

public class RefreshDto
{
    [Required]
    public string RefreshToken { get; set; } = "";
}

/// <summary>Jetons renvoyés à la connexion et au rafraîchissement.</summary>
public class JetonsDto
{
    public string AccessToken { get; set; } = "";
    public DateTime AccessTokenExpiration { get; set; }
    public string RefreshToken { get; set; } = "";
    public DateTime RefreshTokenExpiration { get; set; }
}

public class ProfilDto
{
    public string Id { get; set; } = "";
    public string Email { get; set; } = "";
    public string Nom { get; set; } = "";
    public string Prenom { get; set; } = "";
    public DateTime DateInscription { get; set; }
    public List<string> Roles { get; set; } = [];
    public int EmpruntsEnCours { get; set; }
}

public class ModifierProfilDto
{
    [Required(ErrorMessage = "Le nom est obligatoire.")]
    [StringLength(100)]
    public string Nom { get; set; } = "";

    [Required(ErrorMessage = "Le prénom est obligatoire.")]
    [StringLength(100)]
    public string Prenom { get; set; } = "";
}

public class UtilisateurAdminDto
{
    public string Id { get; set; } = "";
    public string Email { get; set; } = "";
    public string Nom { get; set; } = "";
    public string Prenom { get; set; } = "";
    public DateTime DateInscription { get; set; }
    public string Role { get; set; } = "";
    public bool EstActif { get; set; }
    public bool EstVerrouille { get; set; }
    public int EmpruntsEnCours { get; set; }
    public string NomComplet => $"{Prenom} {Nom}".Trim();
}

public class ChangerRoleDto
{
    [Required]
    [RegularExpression("^(Membre|Bibliothecaire|Admin)$", ErrorMessage = "Rôle inconnu.")]
    public string Role { get; set; } = "";
}

public class ChangerStatutDto
{
    public bool EstActif { get; set; }
}
