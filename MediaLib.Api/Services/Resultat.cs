namespace MediaLib.Api.Services;

/// <summary>Catégories d'erreurs métier, traduites en codes HTTP par les endpoints.</summary>
public enum TypeErreur
{
    Validation,   // 400
    NonAuthentifie, // 401
    NonTrouve,    // 404
    Interdit,     // 403
    Conflit       // 409
}

public sealed record Erreur(TypeErreur Type, string Message)
{
    public static Erreur NonTrouve(string message) => new(TypeErreur.NonTrouve, message);
    public static Erreur Conflit(string message) => new(TypeErreur.Conflit, message);
    public static Erreur Validation(string message) => new(TypeErreur.Validation, message);
    public static Erreur Interdit(string message) => new(TypeErreur.Interdit, message);
    public static Erreur NonAuthentifie(string message) => new(TypeErreur.NonAuthentifie, message);
}

/// <summary>Résultat d'une opération métier : succès (avec valeur) ou erreur.</summary>
public class Resultat
{
    protected Resultat(Erreur? erreur) => Erreur = erreur;

    public Erreur? Erreur { get; }
    public bool Succes => Erreur is null;

    public static Resultat Ok() => new(null);
    public static implicit operator Resultat(Erreur erreur) => new(erreur);
}

public sealed class Resultat<T> : Resultat
{
    private Resultat(T? valeur, Erreur? erreur) : base(erreur) => Valeur = valeur;

    public T? Valeur { get; }

    public static implicit operator Resultat<T>(T valeur) => new(valeur, null);
    public static implicit operator Resultat<T>(Erreur erreur) => new(default, erreur);
}
