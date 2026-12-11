namespace MediaLib.Shared;

/// <summary>Noms des rôles ASP.NET Core Identity (partagés API / Blazor).</summary>
public static class Roles
{
    public const string Membre = "Membre";
    public const string Bibliothecaire = "Bibliothecaire";
    public const string Admin = "Admin";

    /// <summary>Rôles autorisés à gérer le catalogue.</summary>
    public const string GestionCatalogue = Bibliothecaire + "," + Admin;

    /// <summary>Tous les rôles connectés (membre et plus).</summary>
    public const string MembreEtPlus = Membre + "," + Bibliothecaire + "," + Admin;

    public static readonly string[] Tous = [Membre, Bibliothecaire, Admin];
}

/// <summary>Noms des politiques d'autorisation.</summary>
public static class Politiques
{
    public const string PeutGererCatalogue = nameof(PeutGererCatalogue);
    public const string PeutEmprunter = nameof(PeutEmprunter);
    public const string EstAdmin = nameof(EstAdmin);
}

/// <summary>Règles de gestion des emprunts.</summary>
public static class ReglesEmprunt
{
    public const int MaxEmpruntsEnCours = 5;
    public const int DureeEmpruntJours = 21;
}
