using System.Threading.RateLimiting;
using MediaLib.Api.Persistance;
using MediaLib.Api.Endpoints;
using MediaLib.Api.Commun;
using MediaLib.Api.Services;
using MediaLib.Shared;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------- Données
builder.Services.AddDbContext<MediaLibDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("MediaLib")));

// ---------------------------------------------------------------- Identity
builder.Services
    .AddIdentityCore<Utilisateur>(o =>
    {
        // Politique de mot de passe : 8 caractères minimum, une majuscule, un chiffre.
        o.Password.RequiredLength = 8;
        o.Password.RequireUppercase = true;
        o.Password.RequireDigit = true;
        o.Password.RequireLowercase = false;
        o.Password.RequireNonAlphanumeric = false;
        // Verrouillage du compte après 5 échecs.
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.Lockout.AllowedForNewUsers = true;
        o.User.RequireUniqueEmail = true;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<MediaLibDbContext>()
    .AddSignInManager()
    .AddErrorDescriber<FrenchIdentityErrorDescriber>();

// ---------------------------------------------------------------- JWT
var jwtSection = builder.Configuration.GetSection(JwtOptions.Section);
builder.Services.Configure<JwtOptions>(jwtSection);
var jwt = jwtSection.Get<JwtOptions>() ?? throw new InvalidOperationException("Section Jwt manquante.");
if (jwt.Key.Length < 32) throw new InvalidOperationException("Jwt:Key doit contenir au moins 32 caractères (cf. appsettings.Development.json ou user-secrets).");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false; // on garde les noms courts : sub, name, role...
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = jwt.CleSignature(),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = ClaimsMediaLib.Nom,
            RoleClaimType = ClaimsMediaLib.Role
        };
        o.Events = new JwtBearerEvents
        {
            // Un compte désactivé perd l'accès immédiatement, même avec un access token encore valide.
            OnTokenValidated = async ctx =>
            {
                var id = ctx.Principal?.FindFirst(ClaimsMediaLib.Id)?.Value;
                var db = ctx.HttpContext.RequestServices.GetRequiredService<MediaLibDbContext>();
                if (id is null || !await db.Users.AnyAsync(u => u.Id == id && u.EstActif))
                    ctx.Fail("Compte désactivé.");
            }
        };
    });

// Politiques d'autorisation nommées.
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Politiques.PeutGererCatalogue, p => p.RequireRole(Roles.Bibliothecaire, Roles.Admin))
    .AddPolicy(Politiques.PeutEmprunter, p => p.RequireRole(Roles.Membre, Roles.Bibliothecaire, Roles.Admin))
    .AddPolicy(Politiques.EstAdmin, p => p.RequireRole(Roles.Admin));

// ---------------------------------------------------------------- Rate limiting (routes d'authentification)
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(AuthEndpoints.PolitiqueRateLimit, ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.Connection.RemoteIpAddress?.ToString() ?? "inconnu",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Configuration.GetValue("RateLimit:AuthParMinute", 20),
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
    o.OnRejected = async (ctx, ct) =>
    {
        ctx.HttpContext.Response.ContentType = "application/problem+json";
        await ctx.HttpContext.Response.WriteAsJsonAsync(new
        {
            title = "Trop de requêtes",
            status = 429,
            detail = "Trop de tentatives sur les routes d'authentification. Réessayez dans une minute."
        }, ct);
    };
});

// ---------------------------------------------------------------- CORS (origine de l'application Blazor)
var originesBlazor = builder.Configuration.GetSection("Cors:Origines").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(originesBlazor)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .WithExposedHeaders("Location")));

// ---------------------------------------------------------------- OpenAPI
builder.Services.AddOpenApi(o =>
{
    o.AddDocumentTransformer<BearerSecurityTransformer>();
    o.AddOperationTransformer<BearerSecurityTransformer>();
});

// ---------------------------------------------------------------- Services métier
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ILivreService, LivreService>();
builder.Services.AddScoped<IAuteurService, AuteurService>();
builder.Services.AddScoped<ICategorieService, CategorieService>();
builder.Services.AddScoped<IEmpruntService, EmpruntService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IUtilisateurService, UtilisateurService>();
builder.Services.AddSingleton<IJetonService, JetonService>();

builder.Services.AddProblemDetails();

var app = builder.Build();

// ---------------------------------------------------------------- Base de données : migrations + seed
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<MediaLibDbContext>();
    await db.Database.MigrateAsync();
    await DataSeeder.SeedAsync(scope.ServiceProvider, TimeProvider.System);
}

// ---------------------------------------------------------------- Pipeline HTTP
app.UseExceptionHandler();
app.UseStatusCodePages(); // 401 / 403 / 404 vides -> ProblemDetails

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();                      // /openapi/v1.json
    app.MapScalarApiReference(o => o      // /scalar/v1
        .WithTitle("MediaLib API")
        .WithTheme(ScalarTheme.BluePlanet));
}

app.UseHttpsRedirection();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapGet("/", () => Results.Redirect("/scalar/v1")).ExcludeFromDescription();
app.MapCatalogueEndpoints();
app.MapEmpruntEndpoints();
app.MapAuthEndpoints();
app.MapUtilisateurEndpoints();

app.Run();

/// <summary>Exposé pour les tests d'intégration.</summary>
public partial class Program;
