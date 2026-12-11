using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MediaLib.Api.Persistance;

public class MediaLibDbContext(DbContextOptions<MediaLibDbContext> options)
    : IdentityDbContext<Utilisateur>(options)
{
    public DbSet<Livre> Livres => Set<Livre>();
    public DbSet<Auteur> Auteurs => Set<Auteur>();
    public DbSet<Categorie> Categories => Set<Categorie>();
    public DbSet<Emprunt> Emprunts => Set<Emprunt>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Livre>(e =>
        {
            e.Property(l => l.Titre).HasMaxLength(200).IsRequired();
            e.Property(l => l.Isbn).HasMaxLength(13).IsRequired();
            e.HasIndex(l => l.Isbn).IsUnique();
            e.Property(l => l.Resume).HasMaxLength(2000);
            e.Property(l => l.CouvertureUrl).HasMaxLength(500);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Livre_Exemplaires", "NombreExemplaires >= 0");
                t.HasCheckConstraint("CK_Livre_Disponibles", "NombreDisponibles >= 0 AND NombreDisponibles <= NombreExemplaires");
            });

            // Un auteur / une catégorie liés à un livre ne peuvent pas être supprimés.
            e.HasOne(l => l.Auteur).WithMany(a => a.Livres).HasForeignKey(l => l.AuteurId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(l => l.Categorie).WithMany(c => c.Livres).HasForeignKey(l => l.CategorieId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Auteur>(e =>
        {
            e.Property(a => a.Nom).HasMaxLength(100).IsRequired();
            e.Property(a => a.Prenom).HasMaxLength(100).IsRequired();
            e.Property(a => a.Biographie).HasMaxLength(2000);
        });

        builder.Entity<Categorie>(e =>
        {
            e.Property(c => c.Libelle).HasMaxLength(100).IsRequired();
            e.HasIndex(c => c.Libelle).IsUnique();
        });

        builder.Entity<Emprunt>(e =>
        {
            e.HasOne(x => x.Livre).WithMany(l => l.Emprunts).HasForeignKey(x => x.LivreId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Utilisateur).WithMany(u => u.Emprunts).HasForeignKey(x => x.UtilisateurId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.UtilisateurId, x.DateRetourEffective });
        });

        builder.Entity<Utilisateur>(e =>
        {
            e.Property(u => u.Nom).HasMaxLength(100);
            e.Property(u => u.Prenom).HasMaxLength(100);
        });

        builder.Entity<RefreshToken>(e =>
        {
            e.Property(r => r.TokenHash).HasMaxLength(128).IsRequired();
            e.HasIndex(r => r.TokenHash).IsUnique();
            e.HasOne(r => r.Utilisateur).WithMany(u => u.RefreshTokens).HasForeignKey(r => r.UtilisateurId).OnDelete(DeleteBehavior.Cascade);
        });

        // Toutes les dates sont stockées en UTC : on restaure DateTimeKind.Utc à la lecture
        // (SQLite ne conserve pas le Kind), pour que le JSON contienne le suffixe « Z ».
        var utc = new ValueConverter<DateTime, DateTime>(d => d, d => DateTime.SpecifyKind(d, DateTimeKind.Utc));
        var utcNullable = new ValueConverter<DateTime?, DateTime?>(d => d, d => d.HasValue ? DateTime.SpecifyKind(d.Value, DateTimeKind.Utc) : d);
        foreach (var entity in builder.Model.GetEntityTypes())
        {
            foreach (var prop in entity.GetProperties())
            {
                if (prop.ClrType == typeof(DateTime)) prop.SetValueConverter(utc);
                else if (prop.ClrType == typeof(DateTime?)) prop.SetValueConverter(utcNullable);
            }
        }
    }
}
