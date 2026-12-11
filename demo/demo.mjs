// Enregistre la vidéo de démonstration de MediaLib avec Playwright (Edge), puis la convertit en MP4 (ffmpeg).
// Prérequis : API (https://localhost:7215) et Blazor (https://localhost:7171) démarrés, base fraîchement seedée.
import { chromium } from 'playwright';
import { spawnSync } from 'node:child_process';
import { mkdirSync, readdirSync, rmSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const WEB = 'https://localhost:7171';
const API = 'https://localhost:7215';
const ICI = path.dirname(fileURLToPath(import.meta.url));
const DOSSIER_VIDEO = path.join(ICI, 'videos');
const SORTIE = path.join(ICI, 'MediaLib-demo.mp4');
const TAILLE = { width: 1440, height: 900 };

rmSync(DOSSIER_VIDEO, { recursive: true, force: true });
mkdirSync(DOSSIER_VIDEO, { recursive: true });

const browser = await chromium.launch({ channel: 'msedge' });
const context = await browser.newContext({
  viewport: TAILLE,
  ignoreHTTPSErrors: true,
  locale: 'fr-FR',
  recordVideo: { dir: DOSSIER_VIDEO, size: TAILLE },
});

// Curseur visible + bandeau de légende, injectés dans chaque page.
await context.addInitScript(() => {
  const installer = () => {
    if (document.getElementById('demo-cursor')) return;
    const style = document.createElement('style');
    style.textContent = `
      #demo-cursor { position: fixed; left: 0; top: 0; z-index: 2147483647; pointer-events: none;
        width: 26px; height: 26px; transform: translate(-100px,-100px); transition: transform .02s linear; }
      #demo-cursor svg { filter: drop-shadow(0 2px 3px rgba(0,0,0,.45)); }
      #demo-cursor::after { content: ''; position: absolute; left: -11px; top: -11px; width: 22px; height: 22px;
        border-radius: 50%; background: rgba(251,191,36,.55); transform: scale(0); transition: transform .15s; }
      #demo-cursor.down::after { transform: scale(1); }
      #demo-caption { position: fixed; left: 50%; bottom: 28px; transform: translateX(-50%); z-index: 2147483646;
        pointer-events: none; max-width: 1100px; padding: 14px 26px; border-radius: 16px;
        background: rgba(15, 23, 42, .88); color: #fff; font: 600 21px/1.35 "Segoe UI", system-ui, sans-serif;
        box-shadow: 0 12px 30px rgba(0,0,0,.35); display: none; align-items: center; gap: 14px; }
      #demo-caption .etape { background: #fbbf24; color: #13294b; border-radius: 999px; padding: 3px 12px;
        font-size: 14px; font-weight: 800; white-space: nowrap; text-transform: uppercase; letter-spacing: .04em; }
      #demo-caption small { display: block; font-weight: 400; font-size: 16px; color: #cbd5e1; }`;
    document.head.appendChild(style);
    const c = document.createElement('div');
    c.id = 'demo-cursor';
    c.innerHTML = '<svg viewBox="0 0 24 24" width="26" height="26"><path d="M3 2l7.5 19 2.6-7.9L21 10.5z" fill="#fff" stroke="#111" stroke-width="1.6" stroke-linejoin="round"/></svg>';
    document.body.appendChild(c);
    const cap = document.createElement('div');
    cap.id = 'demo-caption';
    document.body.appendChild(cap);
    document.addEventListener('mousemove', e => { c.style.transform = `translate(${e.clientX - 3}px, ${e.clientY - 2}px)`; }, true);
    document.addEventListener('mousedown', () => c.classList.add('down'), true);
    document.addEventListener('mouseup', () => c.classList.remove('down'), true);
  };
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', installer);
  else installer();
});

const page = await context.newPage();
const pause = ms => page.waitForTimeout(ms);
let souris = { x: 720, y: 450 };

let derniereLegende = ['', '', ''];

async function legende(texte, etape = '', sousTitre = '') {
  derniereLegende = [texte, etape, sousTitre];
  await page.evaluate(({ texte, etape, sousTitre }) => {
    const cap = document.getElementById('demo-caption');
    if (!cap) return;
    if (!texte) { cap.style.display = 'none'; return; }
    cap.innerHTML = (etape ? `<span class="etape">${etape}</span>` : '') +
      `<span>${texte}${sousTitre ? `<small>${sousTitre}</small>` : ''}</span>`;
    cap.style.display = 'flex';
  }, { texte, etape, sousTitre });
}

async function allerVers(locator) {
  await locator.scrollIntoViewIfNeeded();
  const box = await locator.boundingBox();
  const x = box.x + box.width / 2, y = box.y + box.height / 2;
  await page.mouse.move(x, y, { steps: 28 });
  souris = { x, y };
  await pause(220);
}

async function cliquer(selecteur) {
  const l = typeof selecteur === 'string' ? page.locator(selecteur).first() : selecteur;
  await l.waitFor({ state: 'visible', timeout: 20000 });
  await allerVers(l);
  await l.click();
}

async function saisir(selecteur, texte, { vider = false } = {}) {
  const l = page.locator(selecteur).first();
  await cliquer(l);
  if (vider) await l.fill('');
  await l.pressSequentially(texte, { delay: 60 });
  // Quitte le champ (comme un utilisateur) : l'événement « change » de Blazor est traité avant le clic suivant.
  await l.evaluate(e => e.blur());
  await pause(250);
}

async function choisir(selecteur, valeur) {
  const l = page.locator(selecteur).first();
  await allerVers(l);
  await l.selectOption(valeur);
}

async function defiler(px, duree = 1200) {
  const pas = 20;
  for (let i = 0; i < pas; i++) { await page.mouse.wheel(0, px / pas); await pause(duree / pas); }
}

async function ouvrir(url, attendre) {
  await page.goto(url);
  if (attendre) await page.waitForSelector(attendre, { timeout: 60000 });
  await page.mouse.move(souris.x, souris.y);
  if (derniereLegende[0]) await legende(...derniereLegende); // le rechargement efface le bandeau
}

async function carte(titre, lignes, duree) {
  await page.setContent(`<!doctype html><html><body style="margin:0;height:100vh;display:grid;place-items:center;
    background:radial-gradient(circle at 80% 15%,rgba(251,191,36,.35),transparent 40%),linear-gradient(120deg,#13294b,#1d4ed8);
    font-family:'Segoe UI',system-ui,sans-serif;color:#fff"><div style="text-align:center;max-width:1100px">
    <div style="font-size:30px;letter-spacing:.2em;color:#fbbf24;font-weight:700">📖 MEDIALIB</div>
    <h1 style="font-size:58px;margin:18px 0 26px;font-weight:800">${titre}</h1>
    ${lignes.map(l => `<p style="font-size:25px;color:#dbe4f3;margin:10px 0">${l}</p>`).join('')}
    </div></body></html>`);
  await pause(duree);
}

async function connecter(email, motDePasse) {
  await ouvrir(`${WEB}/connexion`, '#email');
  await saisir('#email', email);
  await saisir('#motdepasse', motDePasse);
  await cliquer('#btn-connexion');
  await page.waitForSelector('#nom-utilisateur', { timeout: 20000 });
}

async function deconnecter() {
  await cliquer('#btn-deconnexion');
  await page.waitForSelector('a[href="connexion"]', { timeout: 20000 });
  await pause(900);
}

// =====================================================================================================
// 0. Introduction
await carte('Gestion de bibliothèque', [
  'ASP.NET Core 10 Web API · Blazor Web App (WebAssembly)',
  'EF Core (SQLite) · ASP.NET Core Identity · JWT + refresh token · OpenAPI / Scalar',
  '<span style="font-size:20px;color:#94a3b8">Mini-projet .NET — démonstration</span>',
], 6000);

const arbo = (projet, role, dossiers) =>
  `<div style="text-align:left;background:rgba(255,255,255,.08);border-radius:14px;padding:14px 20px">
     <div style="font-size:22px;font-weight:700;color:#fbbf24">${projet}</div>
     <div style="font-size:16px;color:#94a3b8;margin:2px 0 8px">${role}</div>
     <div style="font-size:18px;color:#e2e8f0;font-family:Consolas,monospace">${dossiers}</div></div>`;
await carte('Organisation de la solution', [
  '<span style="font-family:Consolas,monospace;color:#fbbf24">GestionBibliotheque/MediaLib.sln</span>',
  `<div style="display:grid;grid-template-columns:1fr 1fr;gap:14px;margin-top:18px">
    ${arbo('MediaLib.Api', 'Web API : endpoints, sécurité, données', 'Persistance/ · Services/ · Endpoints/ · Commun/')}
    ${arbo('MediaLib.Shared', 'DTO et contrats partagés', 'Dtos/ · Validation/ · Constantes')}
    ${arbo('MediaLib.Web (+ .Client)', 'Blazor Web App, mode WebAssembly', 'Authentification/ · MiseEnPage/ · Pages/ · Composants/ · Services/')}
    ${arbo('MediaLib.Tests', 'Tests xUnit', 'Règles métier · Sécurité HTTP')}
  </div>`,
], 7000);

// 1. API documentée
await ouvrir(`${API}/scalar/v1`, 'body');
await pause(2500);
await legende('API REST documentée avec OpenAPI natif (.NET 10), explorée avec Scalar', 'API',
  'Chaque endpoint : nom, résumé, réponses possibles (200, 201, 400, 401, 403, 404, 409) et schéma Bearer JWT');
await pause(3500);
await defiler(700, 2500);
await pause(2500);

// 2. Visiteur anonyme
await ouvrir(WEB, '.livre-carte');
await legende('Visiteur anonyme : accueil, statistiques et derniers livres ajoutés', 'Anonyme');
await pause(3500);
await defiler(450);
await pause(1500);
await defiler(-450, 800);

await cliquer('a.menu-lien[href="catalogue"]');
await page.waitForSelector('.livre-carte');
await legende('Catalogue : liste paginée…', 'Anonyme', 'GET /api/livres?page=&taillePage=&tri=&ordre=&categorieId=&recherche=');
await pause(1500);
await defiler(900, 1500);
await cliquer(page.locator('.pagination .page-link', { hasText: '2' }));
await page.waitForURL(/page=2/);
await pause(1800);
await defiler(-900, 800);
await legende('… recherche au fil de la frappe (titre, auteur ou ISBN)', 'Anonyme');
await saisir('#recherche', 'camus');
await page.waitForURL(/recherche=camus/);
await pause(2500);
await cliquer('button[title="Effacer"]');
await page.waitForURL(u => !u.toString().includes('recherche='));
await legende('… filtre par catégorie et tri', 'Anonyme');
await choisir('#filtre-categorie', { label: 'Science-fiction (8)' });
await page.waitForURL(/categorieId=/);
await pause(1500);
await choisir('#tri', 'annee');
await page.waitForURL(/tri=annee/);
await pause(1800);
await cliquer('button[title="Inverser l\'ordre"]');
await page.waitForURL(/ordre=desc/);
await pause(2200);

await cliquer(page.locator('.livre-carte').filter({ has: page.locator('.livre-carte-titre', { hasText: /^Dune$/ }) }));
await page.waitForSelector('#disponibilite');
await legende('Détail d’un livre : « Dune » n’a plus d’exemplaire disponible', 'Anonyme',
  'Le bouton « Emprunter » est réservé aux utilisateurs connectés (AuthorizeView)');
await pause(4500);

await ouvrir(`${WEB}/catalogue?recherche=fondation`, '.livre-carte');
await cliquer(page.locator('.livre-carte', { hasText: 'Fondation' }).first());
await page.waitForSelector('#disponibilite');
await legende('« Fondation » est disponible : l’anonyme est invité à se connecter', 'Anonyme');
await pause(2500);
await cliquer(page.locator('a', { hasText: 'Connectez-vous pour emprunter' }));
await page.waitForSelector('#email');
await legende('Redirection vers la connexion avec mémorisation de la page demandée (returnUrl)', 'Anonyme');
await pause(3500);

// 3. Membre
await legende('Formulaire validé (EditForm + DataAnnotationsValidator) – mauvais mot de passe', 'Membre',
  'Verrouillage du compte après 5 échecs');
await saisir('#email', 'membre@medialib.tn');
await saisir('#motdepasse', 'Mauvais1');
await cliquer('#btn-connexion');
await page.waitForSelector('#erreur-connexion');
await pause(3500);
await saisir('#motdepasse', 'Membre123', { vider: true });
await legende('Connexion : l’API renvoie un access token JWT (15 min) et un refresh token', 'Membre',
  'Retour automatique à la page demandée');
await cliquer('#btn-connexion');
await page.waitForSelector('#btn-emprunter');
await pause(2500);
await legende('Emprunt d’un livre : durée de 21 jours, disponibilités mises à jour', 'Membre', 'POST /api/emprunts → 201 Created + Location');
await cliquer('#btn-emprunter');
await page.waitForSelector('#confirmation-emprunt');
await pause(4500);

await cliquer('a.menu-lien[href="mes-emprunts"]');
await page.waitForSelector('#table-en-cours');
await legende('Mes emprunts : en cours (date de retour prévue, alerte de retard) et historique', 'Membre',
  'Le menu s’adapte au rôle : la section « Mon espace » apparaît');
await pause(4500);
await defiler(400);
await pause(2000);
await defiler(-400, 600);

await legende('Un membre tente d’ouvrir une page de bibliothécaire…', 'Membre');
await pause(1500);
await ouvrir(`${WEB}/gestion/livres`, 'h1');
await legende('… accès refusé : [Authorize(Roles = "Bibliothecaire,Admin")] côté Blazor, politique PeutGererCatalogue côté API', 'Membre');
await pause(4500);
await legende('');
await deconnecter();

// 4. Inscription
await cliquer('.topbar a[href="inscription"]');
await page.waitForSelector('#prenom');
await legende('Inscription : validation côté client avec les mêmes DTO que l’API', 'Inscription',
  'Mot de passe : 8 caractères minimum, une majuscule, un chiffre');
await saisir('#prenom', 'Amine');
await saisir('#nom', 'Trabelsi');
await saisir('#email', 'amine.trabelsi@exemple');
await saisir('#motdepasse', 'secret');
await saisir('#confirmation', 'secret2');
await cliquer('#btn-inscription');
await pause(4000);
await saisir('#email', 'amine.trabelsi@exemple.tn', { vider: true });
await saisir('#motdepasse', 'Medialib2026', { vider: true });
await saisir('#confirmation', 'Medialib2026', { vider: true });
await legende('Compte créé avec le rôle Membre, puis connexion automatique', 'Inscription');
await cliquer('#btn-inscription');
await page.waitForSelector('#nom-utilisateur');
await pause(3500);
await legende('');
await deconnecter();

// 5. Bibliothécaire
await legende('Connexion en tant que bibliothécaire', 'Bibliothécaire');
await connecter('biblio@medialib.tn', 'Biblio123');
await legende('Nouvelle section « Bibliothèque » dans le menu : gestion du catalogue et suivi des emprunts', 'Bibliothécaire');
await pause(3500);

await cliquer('a.menu-lien[href="gestion/auteurs"]');
await page.waitForSelector('#table-auteurs');
await legende('CRUD des auteurs : création dans une fenêtre modale', 'Bibliothécaire');
await cliquer('#btn-nouvel-auteur');
await saisir('#prenom', 'Alexandre');
await saisir('#nom', 'Dumas');
await saisir('#bio', 'Romancier et dramaturge français (1802-1870).');
await cliquer('#btn-enregistrer-auteur');
await page.waitForSelector('tr[data-auteur="Alexandre Dumas"]');
await pause(2500);
await legende('Règle : un auteur lié à au moins un livre ne peut pas être supprimé', 'Bibliothécaire', 'DELETE /api/auteurs/{id} → 409 Conflict');
await cliquer(page.locator('tr[data-auteur="Victor Hugo"] .btn-supprimer'));
await pause(2500);
await cliquer('#btn-confirmer');
await pause(4000);

await cliquer('a.menu-lien[href="gestion/livres"]');
await page.waitForSelector('#table-livres');
await legende('Gestion des livres : liste, modification, suppression avec confirmation', 'Bibliothécaire');
await pause(2500);
await cliquer('#btn-nouveau-livre');
await page.waitForSelector('#titre');
await legende('Création d’un livre : formulaire validé (champs obligatoires, ISBN de 10 ou 13 caractères)', 'Bibliothécaire');
await cliquer('#btn-enregistrer');
await pause(3000);
await saisir('#titre', 'Les Trois Mousquetaires');
await choisir('#auteur', { label: 'Dumas, Alexandre' });
await choisir('#categorie', { label: 'Roman' });
await saisir('#isbn', '12345');
await pause(1200);
await saisir('#annee', '1844', { vider: true });
await saisir('#exemplaires', '3', { vider: true });
await saisir('#resume', 'D’Artagnan rejoint Athos, Porthos et Aramis, mousquetaires du roi Louis XIII.');
await cliquer('#btn-enregistrer');
await pause(3000);
await legende('ISBN déjà utilisé par un autre livre : l’API refuse (409) et le message est affiché', 'Bibliothécaire');
await saisir('#isbn', '9782070010004', { vider: true });
await cliquer('#btn-enregistrer');
await page.waitForSelector('#erreur-livre');
await pause(3500);
await saisir('#isbn', '9782253008095', { vider: true });
await legende('ISBN valide et unique : le livre est créé', 'Bibliothécaire', 'POST /api/livres → 201 Created');
await cliquer('#btn-enregistrer');
await page.waitForSelector('#disponibilite');
await pause(4000);

await cliquer('a.menu-lien[href="gestion/categories"]');
await page.waitForSelector('#table-categories');
await legende('Catégories : création puis suppression (autorisée car aucun livre n’y est rattaché)', 'Bibliothécaire');
await cliquer('#btn-nouvelle-categorie');
await saisir('#libelle', 'Bande dessinée');
await cliquer('#btn-enregistrer-categorie');
await page.waitForSelector('tr[data-categorie="Bande dessinée"]');
await pause(2000);
await cliquer(page.locator('tr[data-categorie="Bande dessinée"] .btn-supprimer'));
await pause(2000);
await cliquer('#btn-confirmer');
await page.waitForSelector('tr[data-categorie="Bande dessinée"]', { state: 'detached' });
await pause(2500);

await cliquer('a.menu-lien[href="gestion/emprunts"]');
await page.waitForSelector('#table-emprunts');
await legende('Suivi des emprunts : tous les emprunts en cours', 'Bibliothécaire', 'GET /api/emprunts?enCours=true');
await pause(3000);
await cliquer('#filtre-retard');
await page.waitForSelector('.ligne-retard');
await legende('Filtre « en retard »', 'Bibliothécaire', 'GET /api/emprunts?enRetard=true');
await pause(3000);
await legende('Enregistrement d’un retour : l’exemplaire redevient disponible', 'Bibliothécaire', 'POST /api/emprunts/{id}/retour');
await cliquer(page.locator('tr[data-livre="L\'Étranger"] .btn-retour'));
await pause(2200);
await cliquer('#btn-confirmer');
await pause(3000);
await cliquer('#filtre-rendus');
await pause(3000);
await legende('');
await deconnecter();

// 6. Administrateur
await legende('Connexion en tant qu’administrateur', 'Admin');
await connecter('admin@medialib.tn', 'Admin123');
await cliquer('a.menu-lien[href="admin/utilisateurs"]');
await page.waitForSelector('#table-utilisateurs');
await legende('Administration : liste des utilisateurs, rôles et statut des comptes', 'Admin', 'Politique EstAdmin');
await pause(3500);
await legende('Attribution d’un rôle : Mehdi Ayari devient bibliothécaire', 'Admin', 'PUT /api/utilisateurs/{id}/role');
await choisir('tr[data-email="mehdi.ayari@exemple.tn"] .select-role', 'Bibliothecaire');
await pause(3500);
await legende('Désactivation d’un compte : ses jetons sont révoqués', 'Admin', 'PUT /api/utilisateurs/{id}/statut');
await cliquer('tr[data-email="youssef.gharbi@exemple.tn"] .btn-statut');
await pause(2500);
await cliquer('#btn-confirmer');
await pause(3500);
await legende('');
await deconnecter();

await legende('Le compte désactivé ne peut plus se connecter', 'Sécurité');
await ouvrir(`${WEB}/connexion`, '#email');
await saisir('#email', 'youssef.gharbi@exemple.tn');
await saisir('#motdepasse', 'Lecteur123');
await cliquer('#btn-connexion');
await page.waitForSelector('#erreur-connexion');
await pause(4500);
await legende('');

// 7. Conclusion
await carte('Merci !', [
  '✔ API REST : TypedResults, validation, services métier, OpenAPI + Scalar',
  '✔ Identity + JWT 15 min + refresh token à rotation · politiques · rate limiting · verrouillage',
  '✔ Blazor WebAssembly : AuthenticationStateProvider personnalisé, rafraîchissement automatique',
  '✔ 28 tests xUnit (règles métier + intégration HTTP)',
], 7000);

await context.close();
await browser.close();

// Conversion WebM -> MP4 (H.264, lisible partout)
const webm = readdirSync(DOSSIER_VIDEO).find(f => f.endsWith('.webm'));
const ff = spawnSync('ffmpeg', ['-y', '-loglevel', 'error', '-i', path.join(DOSSIER_VIDEO, webm),
  '-c:v', 'libx264', '-preset', 'slow', '-crf', '20', '-pix_fmt', 'yuv420p', '-movflags', '+faststart', SORTIE], { stdio: 'inherit' });
console.log(ff.status === 0 ? `Vidéo générée : ${SORTIE}` : `Échec ffmpeg (code ${ff.status}) ; vidéo brute : ${webm}`);
