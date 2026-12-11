using System.ComponentModel.DataAnnotations;

namespace MediaLib.Shared.Validation;

/// <summary>
/// Valide un ISBN : 10 ou 13 caractères (tirets et espaces ignorés).
/// ISBN-10 : 9 chiffres + un chiffre ou 'X' ; ISBN-13 : 13 chiffres.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class IsbnAttribute : ValidationAttribute
{
    public IsbnAttribute()
        : base("L'ISBN doit contenir 10 ou 13 caractères (chiffres, 'X' autorisé en dernière position d'un ISBN-10).")
    {
    }

    public override bool IsValid(object? value)
    {
        if (value is null) return true; // [Required] gère l'absence de valeur
        return value is string s && EstValide(s);
    }

    public static string Normaliser(string isbn) =>
        new(isbn.Where(c => c != '-' && c != ' ').Select(char.ToUpperInvariant).ToArray());

    public static bool EstValide(string isbn)
    {
        var n = Normaliser(isbn);
        return n.Length switch
        {
            10 => n[..9].All(char.IsAsciiDigit) && (char.IsAsciiDigit(n[9]) || n[9] == 'X'),
            13 => n.All(char.IsAsciiDigit),
            _ => false
        };
    }
}
