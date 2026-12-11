using System.ComponentModel.DataAnnotations;

namespace MediaLib.Shared.Dtos;

public class EmpruntDto
{
    public int Id { get; set; }
    public int LivreId { get; set; }
    public string LivreTitre { get; set; } = "";
    public string LivreAuteur { get; set; } = "";
    public string UtilisateurId { get; set; } = "";
    public string UtilisateurNomComplet { get; set; } = "";
    public string UtilisateurEmail { get; set; } = "";
    public DateTime DateEmprunt { get; set; }
    public DateTime DateRetourPrevue { get; set; }
    public DateTime? DateRetourEffective { get; set; }

    public bool EnCours => DateRetourEffective is null;
    public bool EnRetard => EnCours && DateTime.UtcNow > DateRetourPrevue;
    public int JoursRetard => EnRetard ? (int)Math.Ceiling((DateTime.UtcNow - DateRetourPrevue).TotalDays) : 0;
    public int JoursRestants => EnCours && !EnRetard ? (int)Math.Ceiling((DateRetourPrevue - DateTime.UtcNow).TotalDays) : 0;
}

public class NouvelEmpruntDto
{
    [Range(1, int.MaxValue, ErrorMessage = "Livre invalide.")]
    public int LivreId { get; set; }
}

/// <summary>Emprunts de l'utilisateur connecté : en cours + historique.</summary>
public class MesEmpruntsDto
{
    public List<EmpruntDto> EnCours { get; set; } = [];
    public List<EmpruntDto> Historique { get; set; } = [];
}
