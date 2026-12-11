using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MediaLib.Api.Persistance;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MediaLib.Api.Services;

public class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "";
    public string Audience { get; set; } = "";
    public string Key { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;

    public SymmetricSecurityKey CleSignature() => new(Encoding.UTF8.GetBytes(Key));
}

/// <summary>Noms des claims placés dans l'access token (non remappés : MapInboundClaims = false).</summary>
public static class ClaimsMediaLib
{
    public const string Id = JwtRegisteredClaimNames.Sub;
    public const string Email = JwtRegisteredClaimNames.Email;
    public const string Nom = "name";
    public const string Prenom = JwtRegisteredClaimNames.GivenName;
    public const string NomFamille = JwtRegisteredClaimNames.FamilyName;
    public const string Role = "role";
}

public interface IJetonService
{
    (string jeton, DateTime expiration) CreerAccessToken(Utilisateur utilisateur, IEnumerable<string> roles);
    (string jeton, string hash) CreerRefreshToken();
    string Hacher(string refreshToken);
}

public class JetonService(IOptions<JwtOptions> options, TimeProvider horloge) : IJetonService
{
    private readonly JwtOptions _options = options.Value;

    public (string jeton, DateTime expiration) CreerAccessToken(Utilisateur u, IEnumerable<string> roles)
    {
        var maintenant = horloge.GetUtcNow().UtcDateTime;
        var expiration = maintenant.AddMinutes(_options.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(ClaimsMediaLib.Id, u.Id),
            new(ClaimsMediaLib.Email, u.Email ?? ""),
            new(ClaimsMediaLib.Nom, $"{u.Prenom} {u.Nom}".Trim()),
            new(ClaimsMediaLib.Prenom, u.Prenom),
            new(ClaimsMediaLib.NomFamille, u.Nom),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };
        claims.AddRange(roles.Select(r => new Claim(ClaimsMediaLib.Role, r)));

        var descripteur = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            IssuedAt = maintenant,
            NotBefore = maintenant,
            Expires = expiration,
            SigningCredentials = new SigningCredentials(_options.CleSignature(), SecurityAlgorithms.HmacSha256)
        };

        return (new JsonWebTokenHandler().CreateToken(descripteur), expiration);
    }

    public (string jeton, string hash) CreerRefreshToken()
    {
        var jeton = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        return (jeton, Hacher(jeton));
    }

    public string Hacher(string refreshToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));
}
