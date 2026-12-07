# Commander naval — plan de construction

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal :** un capitaine humain commande depuis la barre un équipage de bots (canonniers, réparateurs, musicien) qui tire sur ordre et répare seul.

**Architecture :** module séparé (`Naval*.cs`) branché sur les rappels de `CommanderMod`, qui réutilise la chaîne de bots existante
(`Line`/`Bot`/`BotTask`, file d'apparition de `LineManager`) avec un drapeau `Line.IsNaval`. La logique pure (arc de tir, navire sous
un joueur, composition, délai de remplacement) vit dans `NavalRules.cs`, testée hors jeu. Tout le reste se valide sur l'instance
`naval-commander-8c57`.

**Tech Stack :** C# uMod Holdfast (Unity 2022.3.62f2), commandes `carbonPlayers` via `BotCommands`/`ServerConsole`.

**Spec :** `mods/commander/docs/superpowers/specs/2026-12-05-commander-naval-design.md`

## Global Constraints
- Dépôt de travail : VPS `~/holdfast` (`mods/commander/`). Commits là, message « Commander zNN : … » + `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Compilation de contrôle : copier `mods/commander/Scripts/*.cs` dans `~/commander-positioning-v311-check/Commander/` puis
  `dotnet build check.csproj` (binaire dotnet : `find / -name dotnet -type f` ; aucun dans le PATH). 0 erreur exigé.
  La seule validation réelle est la compilation Unity sur le PC de l'utilisateur (restrictions uMod).
- Tests unitaires : projet console net8 au modèle de `~/commander-positioning-v36-check` (`tests.csproj`, `Program.cs` avec `Check(bool,label)`, `Stubs.cs` UnityEngine).
- **Ne pas changer le comportement terrestre** : chaque garde ajoutée dans `LineManager`/`Line`/`Orders` ne s'applique qu'à `IsNaval`.
- Uniquement goélette `Schooner8Gun` ; mode actif seulement si `CMD:naval:true` (défaut `false`) ; seulement sur l'instance navale.
- Commandes à un bot espacées d'au moins 5 s entre étapes de canon (charger, refouler, servir, feu, quitter).
- Composition : 1 canonnier par canon + `naval_reparateurs` (2) + 1 musicien. Bot tué remplacé après `naval_remplacement` (5 s).
- Tir seulement si un navire **ennemi** est dans l'arc du canon (`naval_arc` 30°, `naval_portee`).
- L'équipage appartient au navire ; il disparaît quand le navire coule (PV ≤ 0), en fin de manche et au changement de carte.
- Prérequis instance : `festive_season_override None`, `order_cooldown_override Captain* 2` (rotation « extra » du panneau).

## Review Focus
1. Capitaine qui meurt puis réapparaît sur le même navire : pas de second équipage (test tâche 4).
2. Canon déjà servi par un humain : le bot n'y touche pas, ne charge pas par-dessus (test tâche 5).
3. Ordre « Feu » sans ennemi dans l'arc : aucun tir, boulets gardés (test tâche 5, `NavalRules.InArc`).
4. Navire allié dans l'arc : jamais de tir (test tâche 1 `InArc` + `IsEnemy`).
5. Navire coulé avec bots en pleine séquence (pose de visée, frappe en boucle) : bots retirés sans rester figés (test tâche 4/6).

---

### Task 0 : Sondage en jeu (jetable, ne part pas en production)

Débloque ce que la spec laisse inconnu. Résultats à reporter dans la section « faits établis » de la spec, commit compris.

**Files :** Create `Scripts/NavalProbe.cs` ; Modify `Scripts/CommanderMod.cs` (`OnShipSpawned`, `OnDamageableObjectDamaged`, `OnInteractableObjectInteraction`).

- [ ] **Step 1 :** `NavalProbe.DumpShip(int shipId, GameObject ship)` : journal `[NAV]` de chaque descendant dont le nom contient
  `Cannon`, `Repair`, `Hull`, `Wheel`, `Ammo` : chemin, position locale, `forward`/`right` du transform, noms des composants.
- [ ] **Step 2 :** `NavalProbe.Damaged(GameObject part, int id, int shipId, int oldHp, int newHp)` : journal `[NAV]` (chemin, id, PV).
- [ ] **Step 3 :** dans `OnInteractableObjectInteraction`, journal `[NAV]` de l'id, du chemin et de la transition quand l'objet est sous un navire.
- [ ] **Step 4 :** compilation de contrôle (0 erreur), commit « Commander z79 : sondage naval », build Unity par l'utilisateur, redémarrage instance, `rc spawnships Schooner8Gun 1 British` + `French`.
- [ ] **Step 5 : en jeu**, l'utilisateur sert chacun des 8 canons, prend la barre, abîme la goélette ennemie, puis la répare (et un bot `MeleeStrikeHigh`, recette prouvée).
- [ ] **Step 6 :** répondre, dans la spec : (a) correspondance canon du modèle ↔ id utilisé par `interactableObject <bot> <canon> <ship>` ;
  (b) axe de la bouche (forward ou right, signe par bord) ; (c) points de réparation coque/flancs (noms, ou seulement la partie
  endommagée de `OnDamageableObjectDamaged`) ; (d) **critère d'arrêt de réparation** : `OnDamageableObjectDamaged` signale-t-il la
  remontée (newHp > oldHp) ? sinon durée mesurée pour réparer 50 PV ; (e) le musicien (`Musician`) peut-il apparaître côté naval ?
  Commit de la spec.

### Task 1 : Règles pures `NavalRules`

**Files :** Create `Scripts/NavalRules.cs` ; Test : `~/naval-check/` (`tests.csproj`, `Program.cs`, `Stubs.cs` copiés du modèle v36).

**Interfaces — Produces :**
- `static bool InArc(Vector3 muzzle, Vector3 axis, Vector3 target, float arcDeg, float range)` — angle horizontal (y ignoré) entre `axis` et `target-muzzle` ≤ `arcDeg`, distance horizontale ≤ `range`.
- `static bool IsEnemy(int ownFaction, int otherFaction)` — vrai si factions différentes et aucune `None` (0).
- `static int ShipUnder(Vector3 pos, IList<Vector3> shipPositions, float radius)` — index du navire le plus proche à ≤ `radius` m (horizontal), -1 sinon.
- `static int CrewSize(int cannons, int repairers)` — `cannons + repairers + 1`.
- `static bool RespawnDue(float diedAt, float now, float delay)` — `now - diedAt >= delay`.

- [ ] **Step 1 : tests** dans `Program.cs` :
  `Check(InArc(o, right, (60,0,0), 30, 300), "droit devant")` ; `Check(InArc(o, right, (60,0,30), 30, 300), "26,6° dans l'arc")` ;
  `Check(!InArc(o, right, (60,0,40), 30, 300), "33,7° hors arc")` ; `Check(!InArc(o, right, (-60,0,0), 30, 300), "autre bord")` ;
  `Check(!InArc(o, right, (301,0,0), 30, 300), "hors portée")` ; `Check(InArc(o, right, (60,40,0), 30, 300), "hauteur ignorée")` ;
  `Check(!IsEnemy(1,1) && IsEnemy(1,2) && !IsEnemy(0,2), "factions")` ;
  `Check(ShipUnder((1,5,1), [(0,0,0),(50,0,0)], 15) == 0 && ShipUnder((30,0,0), …, 15) == -1, "navire sous le joueur")` ;
  `Check(CrewSize(8,2) == 11, "goélette")` ; `Check(!RespawnDue(10,14.9f,5) && RespawnDue(10,15,5), "5 s")`.
- [ ] **Step 2 :** `dotnet run --project tests.csproj` → échec de compilation (NavalRules absent).
- [ ] **Step 3 :** écrire `NavalRules` (classe statique, `namespace HoldfastCommander`, aucune dépendance au jeu).
- [ ] **Step 4 :** `dotnet run` → aucune exception ; compilation de contrôle → 0 erreur.
- [ ] **Step 5 :** commit « Commander : règles navales (arc de tir, navire sous un joueur) ».

### Task 2 : Réglages `CMD:naval*`

**Files :** Modify `Scripts/CommanderConfig.cs` (au modèle des réglages existants, lecture `mod_variable CMD:<clé>:<valeur>`, bornes) ;
`docs/CONFIG.md` (nouvelle section « Mode naval ») ; `~/holdfast-panel/public/commander-vars.js` (mêmes clés, mêmes défauts).

**Interfaces — Produces :** `CommanderConfig.Naval` (bool, défaut false), `NavalRange` (float m, `naval_portee`, défaut 300, 50–800),
`NavalArc` (float °, `naval_arc`, défaut 30, 5–60), `NavalRepairers` (int, `naval_reparateurs`, défaut 2, 0–4),
`NavalRespawn` (float s, `naval_remplacement`, défaut 5, 0–120). Ligne `Configuration :` du démarrage complétée (`naval=…`).
Portée 300 m : choix de Claude (portée utile d'un 4 livres), à corriger après essai.

- [ ] **Step 1 :** ajouter les 5 réglages et leur affichage au démarrage.
- [ ] **Step 2 :** CONFIG.md + panneau (dans le dépôt du panneau, commit séparé là-bas).
- [ ] **Step 3 :** compilation de contrôle ; vérifier sur l'instance (après build) `naval=False` dans la ligne `Configuration`, puis `CMD:naval:true` → `naval=True`.
- [ ] **Step 4 :** commit « Commander : réglages du mode naval ».

### Task 3 : Registre des navires `Naval`

**Files :** Create `Scripts/Naval.cs` ; Modify `Scripts/CommanderMod.cs` (`OnShipSpawned`, `OnShipDamaged`, `OnDamageableObjectDamaged`, `OnRoundDetails` → `Naval.Clear()`), en remplaçant les traces d'essai du 05/12.

**Interfaces — Produces :**
- `class Ship { int Id; GameObject Body; int Faction; int Type; int Hp; Line Crew; List<NavalCannon> Cannons; }`
- `class NavalCannon { int ObjectId; Transform Body; Vector3 Axis /* monde, selon Task 0 (b) */; int HumanId = -1; Bot Gunner; }`
- `static Dictionary<int, Ship> Ships` ; `static void OnShipSpawned(int id, GameObject body, int faction, int type)` (remplit `Cannons` selon Task 0 (a)) ;
  `static void OnShipDamaged(int id, int oldHp, int newHp)` (≤ 0 → `Sink(ship)`) ; `static Ship ShipOfPlayer(PlayerInfo p)` (via `NavalRules.ShipUnder`, rayon 15 m) ;
  `static void Sink(Ship s)` (retire l'équipage, tâche 4) ; `static void Clear()`.
- Tout est inerte si `!CommanderConfig.Naval`.

- [ ] **Step 1 :** écrire `Naval` + branchements ; journal `[NAV] Navire <id> <type> <camp> : <n> canons repérés.`
- [ ] **Step 2 :** compilation de contrôle.
- [ ] **Step 3 : en jeu** (après build) : `spawnships` goélette → journal « 8 canons repérés » ; couler une canonnière → `[NAV] Navire <id> coulé.`
- [ ] **Step 4 :** commit « Commander zNN : registre des navires ».

### Task 4 : Équipage (création, arrivée à bord, remplacement, fin)

**Files :** Create `Scripts/NavalCrew.cs` ; Modify `Scripts/Line.cs` (`public bool IsNaval; public Ship Ship;`, et `ApplyMovement` : une ligne `IsNaval` hors dispersion garde la tâche posée par `NavalCrew`, au modèle de la branche `IsCrew`) ;
`Scripts/LineManager.cs` : `public static Line RaiseNavalCrew(Ship ship, PlayerInfo captain, int gunners, int repairers)` au modèle de `RaiseCrew`
(propriétaire `new Commander(NavalCrew.OwnerKey(ship.Id))`, clé négative `-1000 - shipId`, enregistrée dans `Commanders` pour être tickée) ;
gardes `IsNaval` partout où `IsCrew` exclut une ligne des règles de formation : lignes 478, 506, 628, 826, 1229–1255 (pas d'attente du propriétaire), 1510, 2268,
`AutoSquare.cs:132`, `Automod.cs:198`, `Orders.cs:61,101` (vérifier chaque appel : `Private(c.PlayerId…)` ne doit jamais partir vers la clé négative).

**Interfaces :**
- Consumes : `Naval.Ships`, `Naval.ShipOfPlayer`, `NavalRules.CrewSize/RespawnDue`, `CommanderConfig.Naval*`.
- Produces : `NavalCrew.OnPlayerSpawned(PlayerInfo p, float now)` (appelé depuis `CommanderMod.OnPlayerSpawned`) ; `NavalCrew.OnBotSpawned(Bot b, float now)` ;
  `NavalCrew.Tick(float now)` (depuis `CommanderLoop`, après `LineManager.Tick`) ; `NavalCrew.Remove(Ship s)` ; rôles `NavalRole { Gunner, Repairer, Musician }` portés par `Bot.NavalRole`.

Règles : humain `NavalCaptain` (classe 3) apparu sur une goélette sans équipage → `RaiseNavalCrew` (classe `NavalSailor` 4 ; musicien selon Task 0 (e)) ;
chaque bot apparu est téléporté **une fois** sur le capitaine (`ServerConsole.TeleportToPlayer`), sinon sur le navire si le capitaine est mort ;
bot tué → remplacé après `NavalRespawn` s, sans dépasser `CrewSize` ; plafond de bots du serveur respecté (`Cap - PlayerBots()`).

- [ ] **Step 1 :** écrire, compilation de contrôle.
- [ ] **Step 2 : en jeu** : capitaine sur la goélette → 11 bots à bord (journal `[NAV] Équipage du navire <id> : 8 canonniers, 2 réparateurs, 1 musicien.`) ;
  capitaine tué puis réapparu → **aucun** nouvel équipage ; `rc serverAdmin slay <bot>` → remplaçant 5 s après ; navire coulé → bots retirés, `[NAV] Équipage du navire <id> retiré (coulé).` ;
  une ligne terrestre levée sur une autre instance de test se comporte comme avant (pas de régression).
- [ ] **Step 3 :** commit « Commander zNN : équipage naval ».

### Task 5 : Canonniers et ordres du capitaine

**Files :** Create `Scripts/NavalTasks.cs` (`NavalGunnerTask : BotTask`) ; Modify `Scripts/Orders.cs` (`OnOfficerOrder`, avant la recherche de commandant :
si `CommanderConfig.Naval` et ordre ∈ {20, 29, 30} → `NavalCrew.OnCaptainOrder(officerId, order, now)` puis `return`) ;
`CommanderMod.OnInteractableObjectInteraction` → `Naval.OnInteraction` (tenue d'un canon par un humain : `NavalCannon.HumanId`).

**Interfaces :** Produces `NavalCrew.OnCaptainOrder(int captainId, int order, float now)` ; état par navire `FireMode { Hold, Volley, AtWill }`.
Ordre accepté seulement d'un humain `NavalCaptain` du même camp, sur ce navire (`ShipOfPlayer`). Volley = un seul tir par canon prêt, puis retour à Hold.

`NavalGunnerTask` (une tâche par canon), états et commandes (`BotCommands.Interact` exige ici l'id de navire : ajouter
`BotCommands.InteractShip(int playerId, int objectId, int shipId, int activation, int transition)`, ne pas modifier `Interact`) :
1. Marche jusqu'au poste (≤ 1 m, à côté de la pièce, côté pont) ; sous voiles, recalage `TeleportToPosition` si > 1 m après 10 s de marche.
2. `CarryItem(bot, "CannonBall", -1)` → 5 s → tr 4 (charger) → 5 s → tr 3 (refouler) → Prêt.
3. Prêt et (Volley ou AtWill) et `InArc(canon, axe, n'importe quel navire ennemi, NavalArc, NavalRange)` → tr 1 (servir) → 5 s → tr 2 (feu) → 5 s → activation 4 tr 0 (quitter) → retour à 2.
4. `HumanId >= 0` → la tâche attend sans commande ; Hold → reste Prêt.

- [ ] **Step 1 :** écrire, compilation de contrôle.
- [ ] **Step 2 : en jeu** (goélette ennemie à 60–100 m par `teleportShips`) : canonniers à leur pièce, tous chargés ; « Feu » flanc vers l'ennemi → seuls les canons de ce bord tirent, une fois ;
  « Feu » sans ennemi dans l'arc → aucun tir ; « Feu à volonté » → tirs répétés tant que l'ennemi est dans l'arc ; « Cessez-le-feu » → arrêt, canons rechargés ;
  canon pris par l'utilisateur → son bot n'y touche pas ; navire allié dans l'arc → aucun tir ; aucun bot figé en pose de visée.
- [ ] **Step 3 :** commit « Commander zNN : canonniers navals sur ordre du capitaine ».

### Task 6 : Réparateurs

**Files :** Modify `Scripts/NavalTasks.cs` (`NavalRepairTask : BotTask`) ; `Scripts/Naval.cs` (file des parties endommagées par navire, alimentée par `OnDamageableObjectDamaged` quand `newHp < oldHp`) ;
`Scripts/BotCommands.cs` : `public static bool MeleeStrikeHigh(int playerId, bool strike)` (`playerAction MeleeStrikeHigh` / `None`, recette prouvée), à côté de `MeleeLoop` sans la modifier.

Règles : un réparateur libre prend la partie endommagée la plus proche ; marche à ≤ 1 m ; `SwitchWeapon(bot, "ConstructingHammer")` ; `MeleeStrikeHigh(true)` ;
arrêt (`MeleeStrikeHigh(false)`) selon le critère de Task 0 (d) ; retour près du mât en attente. Deux réparateurs ne prennent jamais la même partie.

- [ ] **Step 1 :** écrire, compilation de contrôle.
- [ ] **Step 2 : en jeu** : abîmer la goélette du capitaine (bot ennemi ou second joueur) → un réparateur y va, frappe, la vie remonte, il s'arrête et revient ;
  deux zones abîmées → deux réparateurs, une chacun ; navire coulé pendant une réparation → bot retiré, pas de frappe infinie.
- [ ] **Step 3 :** commit « Commander zNN : réparateurs navals ».

### Task 7 : Musicien

**Files :** Modify `Scripts/NavalTasks.cs` (`NavalMusicianTask`) au modèle du tambour des lignes (`BotCommands.Instrument`, `SongCatalog`).
Poste : 2 m derrière la barre ; joue en continu, chanson suivante à la fin de la précédente ; s'arrête quand l'équipage est retiré.

- [ ] **Step 1 :** écrire, compilation de contrôle.
- [ ] **Step 2 : en jeu** : musique audible près de la barre pendant tout le combat ; pas de blocage d'instrument au remplacement.
- [ ] **Step 3 :** commit « Commander zNN : musicien de bord ».

### Task 8 : Fin

- [ ] **Step 1 :** retirer `NavalProbe.cs` et ses branchements.
- [ ] **Step 2 :** `docs/TESTS-NAVAL.md` (table des essais des tâches 3 à 7, au format de `docs/TESTS.md`) ; `docs/GUIDE.md` (section capitaine) ; prérequis instance dans `docs/CONFIG.md`.
- [ ] **Step 3 :** compilation de contrôle, version `zNN` dans `CommanderMod.cs`, commit, puis subtree vers `~/Mod-Commander-Holdfast` et push GitHub **si l'utilisateur le demande**.
