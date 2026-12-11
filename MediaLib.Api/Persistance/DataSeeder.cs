using MediaLib.Shared;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MediaLib.Api.Persistance;

/// <summary>
/// Jeu de données initial : 10 auteurs, 5 catégories, 30 livres,
/// 3 comptes de test (un par rôle) + quelques lecteurs et emprunts de démonstration.
/// </summary>
public static class DataSeeder
{
    public record CompteTest(string Email, string MotDePasse, string Prenom, string Nom, string Role);

    public static readonly CompteTest[] ComptesTest =
    [
        new("membre@medialib.tn", "Membre123", "Sarra", "Mansouri", Roles.Membre),
        new("biblio@medialib.tn", "Biblio123", "Karim", "Haddad", Roles.Bibliothecaire),
        new("admin@medialib.tn", "Admin123", "Nadia", "Ben Ali", Roles.Admin),
    ];

    private static readonly CompteTest[] Lecteurs =
    [
        new("youssef.gharbi@exemple.tn", "Lecteur123", "Youssef", "Gharbi", Roles.Membre),
        new("ines.jaziri@exemple.tn", "Lecteur123", "Inès", "Jaziri", Roles.Membre),
        new("mehdi.ayari@exemple.tn", "Lecteur123", "Mehdi", "Ayari", Roles.Membre),
    ];

    public static async Task SeedAsync(IServiceProvider services, TimeProvider horloge)
    {
        var db = services.GetRequiredService<MediaLibDbContext>();
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<Utilisateur>>();
        var maintenant = horloge.GetUtcNow().UtcDateTime;

        // --- Rôles
        foreach (var role in Roles.Tous)
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));

        // --- Comptes
        var utilisateurs = new Dictionary<string, Utilisateur>();
        foreach (var (c, i) in ComptesTest.Concat(Lecteurs).Select((c, i) => (c, i)))
        {
            var u = await userManager.FindByEmailAsync(c.Email);
            if (u is null)
            {
                u = new Utilisateur
                {
                    UserName = c.Email, Email = c.Email, EmailConfirmed = true,
                    Prenom = c.Prenom, Nom = c.Nom,
                    DateInscription = maintenant.AddDays(-200 + i * 15)
                };
                var r = await userManager.CreateAsync(u, c.MotDePasse);
                if (!r.Succeeded) throw new InvalidOperationException(string.Join(" ", r.Errors.Select(e => e.Description)));
                await userManager.AddToRoleAsync(u, c.Role);
            }
            utilisateurs[c.Email] = u;
        }

        if (await db.Livres.AnyAsync()) return;

        // --- Catégories
        var cat = new[] { "Roman", "Science-fiction", "Policier", "Philosophie", "Poésie" }
            .ToDictionary(l => l, l => new Categorie { Libelle = l });
        db.Categories.AddRange(cat.Values);

        // --- Auteurs
        Auteur A(string prenom, string nom, string bio) => new() { Prenom = prenom, Nom = nom, Biographie = bio };
        var hugo = A("Victor", "Hugo", "Poète, dramaturge et romancier (1802-1885), figure majeure du romantisme français.");
        var camus = A("Albert", "Camus", "Écrivain et philosophe (1913-1960), prix Nobel de littérature 1957.");
        var asimov = A("Isaac", "Asimov", "Auteur américain (1920-1992), maître de la science-fiction et de la vulgarisation scientifique.");
        var christie = A("Agatha", "Christie", "Romancière britannique (1890-1976), « reine du crime », créatrice d'Hercule Poirot.");
        var verne = A("Jules", "Verne", "Écrivain français (1828-1905), pionnier du roman d'aventures scientifiques.");
        var baudelaire = A("Charles", "Baudelaire", "Poète français (1821-1867), précurseur de la modernité poétique.");
        var doyle = A("Arthur", "Conan Doyle", "Écrivain écossais (1859-1930), créateur de Sherlock Holmes.");
        var sartre = A("Jean-Paul", "Sartre", "Philosophe et écrivain (1905-1980), chef de file de l'existentialisme.");
        var herbert = A("Frank", "Herbert", "Auteur américain (1920-1986), créateur du cycle de Dune.");
        var mahfouz = A("Naguib", "Mahfouz", "Romancier égyptien (1911-2006), prix Nobel de littérature 1988.");
        db.Auteurs.AddRange(hugo, camus, asimov, christie, verne, baudelaire, doyle, sartre, herbert, mahfouz);

        // --- Livres (titre, auteur, catégorie, année, exemplaires, résumé)
        var donnees = new (string Titre, Auteur Auteur, string Cat, int Annee, int Ex, string Resume)[]
        {
            ("Les Misérables", hugo, "Roman", 1862, 4, "Le destin de Jean Valjean, ancien forçat en quête de rédemption, dans la France du XIXe siècle."),
            ("Notre-Dame de Paris", hugo, "Roman", 1831, 3, "Autour de la cathédrale, Quasimodo, Esmeralda et Frollo se croisent dans le Paris de 1482."),
            ("Les Contemplations", hugo, "Poésie", 1856, 2, "Recueil de poèmes marqué par le souvenir et le deuil de sa fille Léopoldine."),
            ("L'Étranger", camus, "Roman", 1942, 4, "Meursault, homme indifférent au monde, commet un meurtre sur une plage d'Alger."),
            ("La Peste", camus, "Roman", 1947, 3, "Une épidémie frappe Oran : chronique de la solidarité et de la résistance face à l'absurde."),
            ("Le Mythe de Sisyphe", camus, "Philosophie", 1942, 2, "Essai sur l'absurde : « il faut imaginer Sisyphe heureux »."),
            ("Fondation", asimov, "Science-fiction", 1951, 3, "Hari Seldon prédit la chute de l'Empire galactique et crée la Fondation pour abréger l'âge des ténèbres."),
            ("Les Robots", asimov, "Science-fiction", 1950, 2, "Nouvelles autour des trois lois de la robotique et de la robopsychologue Susan Calvin."),
            ("La Fin de l'éternité", asimov, "Science-fiction", 1955, 2, "Andrew Harlan, Technicien de l'Éternité, modifie la réalité au fil des siècles."),
            ("Le Crime de l'Orient-Express", christie, "Policier", 1934, 3, "Bloqué par la neige, l'Orient-Express devient le théâtre d'un meurtre qu'Hercule Poirot doit résoudre."),
            ("Ils étaient dix", christie, "Policier", 1939, 3, "Dix inconnus invités sur une île disparaissent un à un."),
            ("Mort sur le Nil", christie, "Policier", 1937, 2, "Une croisière sur le Nil tourne au drame ; Poirot mène l'enquête."),
            ("Vingt mille lieues sous les mers", verne, "Science-fiction", 1870, 3, "À bord du Nautilus, le capitaine Nemo entraîne ses passagers dans les profondeurs océaniques."),
            ("De la Terre à la Lune", verne, "Science-fiction", 1865, 2, "Les membres du Gun-Club entreprennent d'envoyer un projectile vers la Lune."),
            ("Le Tour du monde en quatre-vingts jours", verne, "Roman", 1872, 3, "Phileas Fogg parie qu'il fera le tour du monde en 80 jours."),
            ("Les Fleurs du mal", baudelaire, "Poésie", 1857, 3, "Recueil fondateur de la poésie moderne, entre spleen et idéal."),
            ("Le Spleen de Paris", baudelaire, "Poésie", 1869, 2, "Petits poèmes en prose inspirés de la vie parisienne."),
            ("Les Paradis artificiels", baudelaire, "Poésie", 1860, 1, "Réflexions sur l'imagination et les illusions créées par les substances."),
            ("Une étude en rouge", doyle, "Policier", 1887, 2, "Première rencontre entre Sherlock Holmes et le docteur Watson."),
            ("Le Chien des Baskerville", doyle, "Policier", 1902, 3, "Une malédiction plane sur la famille Baskerville, dans la lande du Devon."),
            ("Le Signe des quatre", doyle, "Policier", 1890, 2, "Un trésor, un pacte secret et une course-poursuite sur la Tamise."),
            ("La Nausée", sartre, "Roman", 1938, 2, "Antoine Roquentin découvre l'existence brute des choses."),
            ("L'existentialisme est un humanisme", sartre, "Philosophie", 1946, 3, "Conférence-manifeste : « l'existence précède l'essence »."),
            ("L'Être et le Néant", sartre, "Philosophie", 1943, 1, "Essai d'ontologie phénoménologique sur la liberté et la conscience."),
            ("Dune", herbert, "Science-fiction", 1965, 2, "Sur la planète désertique Arrakis, Paul Atréides devient le messie des Fremen."),
            ("Le Messie de Dune", herbert, "Science-fiction", 1969, 2, "Douze ans après, Paul, devenu empereur, affronte les conséquences de son jihad."),
            ("Les Enfants de Dune", herbert, "Science-fiction", 1976, 1, "Les jumeaux Leto et Ghanima héritent d'un empire menacé."),
            ("Impasse des deux palais", mahfouz, "Roman", 1956, 2, "Premier tome de la Trilogie du Caire : la famille d'Ahmed Abd el-Gawad dans l'Égypte de 1917."),
            ("Le Palais du désir", mahfouz, "Roman", 1957, 2, "Deuxième tome de la Trilogie du Caire : Kamal face à ses désillusions."),
            ("Les Fils de la médina", mahfouz, "Roman", 1959, 2, "Allégorie de l'histoire de l'humanité à travers les générations d'un quartier du Caire."),
        };

        var livres = donnees.Select((d, i) => new Livre
        {
            Titre = d.Titre,
            Isbn = GenererIsbn13(i),
            Resume = d.Resume,
            AnneePublication = d.Annee,
            NombreExemplaires = d.Ex,
            NombreDisponibles = d.Ex,
            Auteur = d.Auteur,
            Categorie = cat[d.Cat],
            DateAjout = maintenant.AddDays(-90 + i * 3).AddHours(-i)
        }).ToList();
        db.Livres.AddRange(livres);

        // --- Emprunts de démonstration (en cours, en retard, historique)
        Livre L(string titre) => livres.First(l => l.Titre == titre);
        void Emprunt(string email, string titre, int ilYaJours, int? rendusIlYaJours = null)
        {
            var livre = L(titre);
            var debut = maintenant.AddDays(-ilYaJours);
            db.Emprunts.Add(new Emprunt
            {
                Livre = livre,
                Utilisateur = utilisateurs[email],
                DateEmprunt = debut,
                DateRetourPrevue = debut.AddDays(ReglesEmprunt.DureeEmpruntJours),
                DateRetourEffective = rendusIlYaJours is null ? null : maintenant.AddDays(-rendusIlYaJours.Value)
            });
            if (rendusIlYaJours is null) livre.NombreDisponibles--;
        }

        const string membre = "membre@medialib.tn", youssef = "youssef.gharbi@exemple.tn", ines = "ines.jaziri@exemple.tn", mehdi = "mehdi.ayari@exemple.tn";
        Emprunt(membre, "Dune", 5);                            // en cours
        Emprunt(membre, "L'Étranger", 25);                     // en retard (4 jours)
        Emprunt(membre, "Fondation", 70, 52);                  // historique
        Emprunt(membre, "Le Crime de l'Orient-Express", 45, 30);
        Emprunt(youssef, "Les Misérables", 32);                // en retard
        Emprunt(youssef, "La Peste", 3);
        Emprunt(youssef, "Une étude en rouge", 60, 41);
        Emprunt(ines, "Dune", 10);                             // Dune : plus aucun exemplaire disponible
        Emprunt(ines, "Le Chien des Baskerville", 40);         // en retard
        Emprunt(ines, "Mort sur le Nil", 8);
        Emprunt(mehdi, "L'Être et le Néant", 12);              // dernier exemplaire
        Emprunt(mehdi, "Les Fleurs du mal", 90, 75);
        Emprunt(mehdi, "Vingt mille lieues sous les mers", 28); // en retard

        await db.SaveChangesAsync();
    }

    /// <summary>ISBN-13 fictif mais au format valide (préfixe 978-2, clé de contrôle calculée).</summary>
    private static string GenererIsbn13(int index)
    {
        var base12 = $"97820700{1000 + index * 37:D4}";
        var somme = base12.Select((c, i) => (c - '0') * (i % 2 == 0 ? 1 : 3)).Sum();
        return base12 + (10 - somme % 10) % 10;
    }
}
