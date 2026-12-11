# MediaLib — Gestion de bibliothèque (Web API + Blazor, .NET 10)

Mini-projet .NET : application de gestion d'une médiathèque municipale composée d'une **API REST ASP.NET Core 10**,
d'une **application Blazor Web App (WebAssembly)** et d'une **authentification JWT basée sur les rôles** (ASP.NET Core Identity).

## 1. Architecture

```
GestionBibliotheque/
├── MediaLib.sln
├── Application de gestion de bibliothèque Web API + Blazor (1).pdf   Sujet du mini-projet
├── MediaLib.Api          ASP.NET Core Web API (Minimal API) : endpoints, Identity + JWT, EF Core (SQLite), règles métier
├── MediaLib.Shared       Bibliothèque de classes : DTO, validation (DataAnnotations, ISBN), rôles, politiques, constantes
├── MediaLib.Web          Blazor Web App (hôte) : sert l'application WebAssembly
├── MediaLib.Web.Client   Composants, pages et services Blazor exécutés dans le navigateur (WebAssembly)
├── MediaLib.Tests        Tests xUnit : règles métier (services) + tests d'intégration HTTP (WebApplicationFactory)
└── demo/                 Script Playwright qui enregistre la vidéo de démonstration
```

Références : `Api → Shared`, `Web.Client → Shared`, `Web → Web.Client`, `Tests → Api + Shared`.

> **Contrainte respectée** : le client Blazor ne référence pas `MediaLib.Api` ; il ne manipule que les DTO de
> `MediaLib.Shared`. Les entités EF Core (`MediaLib.Api/Persistance/Entites.cs`) ne sortent jamais de l'API : les services
> projettent directement les requêtes en DTO (`Services/Projections.cs`).

### Organisation de l'API

| Dossier | Contenu |
|---|---|
| `Persistance/` | `MediaLibDbContext` (hérite de `IdentityDbContext<Utilisateur>`), entités, migrations, `DataSeeder` |
| `Services/` | Logique métier injectée : `ILivreService`, `IEmpruntService`, `IAuteurService`, `ICategorieService`, `IAuthService`, `IUtilisateurService`, `IJetonService` |
| `Endpoints/` | Groupes de Minimal API (`MapGroup`) : `TypedResults`, noms, résumés, réponses documentées |
| `Commun/` | Filtre de validation DataAnnotations, conversion erreur métier → ProblemDetails, transformer OpenAPI (Bearer), messages Identity en français |

### Organisation du client Blazor (`MediaLib.Web.Client`)

| Dossier | Contenu |
|---|---|
| `Authentification/` | `JwtAuthenticationStateProvider`, `SessionService` (connexion, rafraîchissement, déconnexion), `TokenStore`, `JwtAuthorizationHandler` |
| `MiseEnPage/` | `MainLayout` et `NavMenu` (liens selon le rôle) |
| `Pages/` | Accueil, Catalogue, Détail · `Compte/` (connexion, inscription, profil) · `Gestion/` (catalogue, suivi des emprunts) · `Administration/` (utilisateurs) |
| `Composants/` | Composants réutilisables : pagination, modale, confirmation, couverture, badges, notifications |
| `Services/` | Appels à l'API (`ApiClient`) et notifications (`ToastService`) |

## 2. Lancer l'application

Prérequis : SDK .NET 10. La base SQLite (`MediaLib.Api/medialib.db`) est **créée, migrée et remplie automatiquement** au démarrage de l'API.

```bash
# Terminal 1 : l'API   -> https://localhost:7215  (documentation Scalar : https://localhost:7215/scalar/v1)
dotnet run --project MediaLib.Api --launch-profile https

# Terminal 2 : Blazor  -> https://localhost:7171
dotnet run --project MediaLib.Web --launch-profile https
```

Dans Visual Studio : clic droit sur la solution → *Configurer les projets de démarrage* → *Plusieurs projets* : `MediaLib.Api` et `MediaLib.Web`.

Configuration :
- chaîne de connexion : `MediaLib.Api/appsettings.Development.json` (`ConnectionStrings:MediaLib`) ;
- origine CORS autorisée (application Blazor) : `Cors:Origines` du même fichier ;
- URL de l'API côté Blazor : `MediaLib.Web.Client/wwwroot/appsettings.json` (`ApiBaseUrl`).

Pour repartir d'un jeu de données neuf : arrêter l'API et supprimer `MediaLib.Api/medialib.db`.

### Comptes de test (seed)

| Rôle | E-mail | Mot de passe |
|---|---|---|
| Membre | `membre@medialib.tn` | `Membre123` |
| Bibliothécaire | `biblio@medialib.tn` | `Biblio123` |
| Admin | `admin@medialib.tn` | `Admin123` |

Le seed contient aussi **10 auteurs, 5 catégories, 30 livres**, 3 lecteurs supplémentaires et des emprunts
(en cours, en retard, rendus) pour que les écrans de suivi soient immédiatement parlants.

## 3. Modèle métier et règles de gestion

Entités : `Livre`, `Auteur`, `Categorie`, `Emprunt`, `Utilisateur : IdentityUser` (+ Nom, Prénom, DateInscription, EstActif) et `RefreshToken`.

| Règle | Implémentation |
|---|---|
| 5 emprunts en cours maximum | `EmpruntService.EmprunterAsync` → **409** |
| Pas d'emprunt sans exemplaire disponible | décrément **atomique et conditionnel** (`ExecuteUpdate … WHERE NombreDisponibles > 0`) dans une transaction → **409**, sans survente en cas d'accès concurrents |
| Durée d'emprunt de 21 jours | `DateRetourPrevue = DateEmprunt + 21 j` (`ReglesEmprunt.DureeEmpruntJours`) |
| ISBN unique et valide (10 ou 13 caractères) | attribut `[Isbn]` (Shared, validé côté Blazor **et** API) + index unique + contrôle → **409** |
| Auteur / catégorie liés à un livre non supprimables | contrôle dans le service → **409** + `DeleteBehavior.Restrict` en base |

Règles complémentaires : un même livre ne peut pas être emprunté deux fois en parallèle par le même membre ; le nombre
d'exemplaires d'un livre ne peut pas descendre sous le nombre d'exemplaires empruntés ; un livre avec des emprunts en
cours ne peut pas être supprimé.

## 4. Endpoints

| Méthode | Route | Accès (politique) |
|---|---|---|
| GET | `/api/livres?recherche=&categorieId=&auteurId=&disponible=&tri=titre\|auteur\|annee\|recent\|disponibilite&ordre=asc\|desc&page=&taillePage=` | Anonyme |
| GET | `/api/livres/{id}` | Anonyme |
| POST / PUT / DELETE | `/api/livres`, `/api/livres/{id}` | `PeutGererCatalogue` |
| GET | `/api/auteurs`, `/api/auteurs/{id}`, `/api/categories`, `/api/categories/{id}` | Anonyme |
| POST / PUT / DELETE | `/api/auteurs…`, `/api/categories…` | `PeutGererCatalogue` |
| POST | `/api/emprunts` | `PeutEmprunter` |
| GET | `/api/emprunts/moi` | `PeutEmprunter` |
| GET | `/api/emprunts/{id}` | `PeutEmprunter` + **propriétaire** (sinon 403) ou bibliothécaire/admin |
| GET | `/api/emprunts?enRetard=&enCours=&recherche=` | `PeutGererCatalogue` |
| POST | `/api/emprunts/{id}/retour` | `PeutGererCatalogue` |
| POST | `/api/auth/inscription`, `/connexion`, `/refresh` | Anonyme (rate limiting) |
| POST | `/api/auth/deconnexion` | Connecté |
| GET / PUT | `/api/auth/moi` | Connecté |
| GET | `/api/utilisateurs` | `EstAdmin` |
| PUT | `/api/utilisateurs/{id}/role`, `/api/utilisateurs/{id}/statut` | `EstAdmin` |

Codes HTTP : 200, 201 (+ en-tête `Location` via `CreatedAtRoute`), 204, 400 (`ValidationProblemDetails`), 401, 403, 404, 409, 429.
Toutes les erreurs sont renvoyées au format **ProblemDetails**.

Documentation : OpenAPI natif .NET 10 (`AddOpenApi()` / `MapOpenApi()` → `/openapi/v1.json`) exploré avec **Scalar**
(`/scalar/v1`). Chaque endpoint a un nom (`WithName`), un résumé (`WithSummary`) et ses réponses possibles ; le schéma de
sécurité *Bearer* est déclaré et appliqué aux opérations protégées. Le fichier `MediaLib.Api/MediaLib.Api.http` contient
des requêtes prêtes à l'emploi (équivalent Postman / Bruno).

## 5. Authentification et autorisation

- **Identity** : `AddIdentityCore<Utilisateur>().AddRoles<IdentityRole>()`, rôles `Membre`, `Bibliothecaire`, `Admin`.
- **Mot de passe** : 8 caractères minimum, une majuscule, un chiffre. **Verrouillage** 15 min après **5 échecs**
  (`CheckPasswordSignInAsync(lockoutOnFailure: true)`).
- **JWT** : access token signé HMAC-SHA256, **15 minutes**, émetteur / audience / signature / expiration validés
  (`AddJwtBearer`, `ClockSkew` de 30 s). Claims : `sub`, `email`, `name`, `given_name`, `family_name`, `role`.
- **Refresh token** : 64 octets aléatoires, 7 jours, **seul son hash SHA-256 est stocké**. **Rotation** à chaque
  rafraîchissement ; la **réutilisation** d'un jeton déjà consommé révoque toute la session (détection de vol).
  `deconnexion` révoque le jeton.
- **Politiques nommées** : `PeutGererCatalogue`, `PeutEmprunter`, `EstAdmin`, appliquées avec `RequireAuthorization(...)`.
- **Compte désactivé** par un admin : connexion et rafraîchissement refusés, refresh tokens révoqués, et l'événement
  `OnTokenValidated` rejette immédiatement un access token encore valide.
- **Rate limiting** (`AddRateLimiter`) : fenêtre fixe de 20 requêtes / minute / IP sur `/api/auth/*` → 429.

## 6. Application Blazor

- **Blazor Web App** en mode **Interactive WebAssembly**, sans pré-rendu (le jeton est lu dans le navigateur).
- **`JwtAuthenticationStateProvider`** (`AuthenticationStateProvider` personnalisé) : lit le jeton, décode les claims,
  notifie Blazor à chaque connexion / déconnexion / rafraîchissement / expiration.
- **`SessionService`** : connexion, déconnexion, **rafraîchissement automatique** (planifié 1 min avant l'expiration de
  l'access token, ou à la demande), **déconnexion propre** si le refresh échoue (message « session expirée » sur la page
  de connexion).
- **`JwtAuthorizationHandler`** (`DelegatingHandler` du `HttpClient`) : ajoute `Authorization: Bearer`, et sur un 401
  tente un rafraîchissement puis rejoue la requête.
- `<CascadingAuthenticationState>` (via `AddCascadingAuthenticationState`), `<AuthorizeRouteView>`, `<AuthorizeView>`
  (menu selon le rôle, bouton « Emprunter »…) et `[Authorize(Roles = "...")]` sur les pages protégées.
- **Redirection** vers `/connexion?returnUrl=…` si l'utilisateur n'est pas connecté, puis retour à la page demandée
  (URL de retour limitée aux chemins locaux : pas de redirection ouverte). « Accès refusé » si le rôle est insuffisant.
- Formulaires `EditForm` + `DataAnnotationsValidator` réutilisant les **mêmes DTO validés** que l'API.

| Page | Route | Accès |
|---|---|---|
| Accueil (présentation, statistiques, derniers livres ajoutés) | `/` | Tous |
| Catalogue (recherche au fil de la frappe, filtres, tri, pagination, état dans l'URL) | `/catalogue` | Tous |
| Détail d'un livre (disponibilité, bouton « Emprunter ») | `/livres/{id}` | Tous (bouton pour les connectés) |
| Connexion / Inscription | `/connexion`, `/inscription` | Anonyme |
| Mes emprunts (en cours, alerte de retard, historique) · Mon profil | `/mes-emprunts`, `/profil` | Membre et plus |
| Gestion du catalogue : livres, auteurs, catégories (formulaires + confirmation de suppression) | `/gestion/livres`, `/gestion/auteurs`, `/gestion/categories` | Bibliothécaire, Admin |
| Suivi des emprunts (filtres en cours / en retard / rendus, bouton « Retour ») | `/gestion/emprunts` | Bibliothécaire, Admin |
| Administration (rôles, activation / désactivation) | `/admin/utilisateurs` | Admin |

### Stockage du jeton : choix et risques

**Choix retenu : `localStorage` du navigateur** (`Authentification/TokenStore.cs`), avec en-tête `Authorization: Bearer`.

- **CSRF : non exposé.** L'API n'utilise aucun cookie d'authentification. Le navigateur n'envoie donc jamais
  d'identifiants automatiquement : un site tiers ne peut pas forger une requête authentifiée. C'est la raison principale
  du choix, avec la simplicité (API et Blazor sur deux origines distinctes, appelées en CORS).
- **XSS : risque principal.** Un script malveillant exécuté dans la page pourrait lire le `localStorage` et exfiltrer
  les jetons. Atténuations mises en place :
  - access token **court (15 min)** ;
  - refresh token **à rotation**, avec **révocation de toute la session en cas de réutilisation**, et révocation à la
    déconnexion ou à la désactivation du compte ;
  - Razor **encode toutes les sorties** et aucune chaîne HTML brute (`MarkupString`) n'est rendue ;
  - aucun script tiers chargé depuis un CDN (Bootstrap et les icônes sont servis localement).
  En production, on ajouterait une **Content-Security-Policy** stricte.
- **Alternative** : un cookie `HttpOnly; Secure; SameSite=Strict` géré par le serveur Blazor (modèle BFF) rend le
  jeton illisible par JavaScript (protection XSS), mais réintroduit le risque **CSRF** (à couvrir par `SameSite` et des
  jetons anti-forgery) et impose de relayer tous les appels API par le serveur.

## 7. Tests

```bash
dotnet test
```

28 tests xUnit :
- **règles métier** sur une base SQLite en mémoire, avec une horloge contrôlable (`TimeProvider`) : 21 jours,
  5 emprunts maximum, indisponibilité, retour, retards, ISBN dupliqué / invalide, suppression d'auteur ou de catégorie liés ;
- **intégration HTTP** (`WebApplicationFactory`) : accès anonyme, 401 / 403 selon le rôle, 201 + `Location`, 400, 409,
  propriété des emprunts, rotation et réutilisation du refresh token, verrouillage après 5 échecs, document OpenAPI.

## 8. Vidéo de démonstration

`demo/MediaLib-demo.mp4` est enregistrée automatiquement par `demo/demo.mjs` (Playwright, navigateur Edge).
Pour la régénérer (API et Blazor démarrés, base fraîchement seedée) :

```bash
cd demo
npm install
node demo.mjs          # produit demo/videos/*.webm puis demo/MediaLib-demo.mp4 (ffmpeg)
```
"# Bibiliotheque" 
