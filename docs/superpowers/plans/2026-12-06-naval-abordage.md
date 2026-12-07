# Abordage naval et tous les navires — plan d'implémentation

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** équipages bots sur tous les navires, abordage au signal du capitaine, défense du pont, équipage qui suit son capitaine.

**Architecture:** règles pures et testées dans `NavalRules.cs` (choix de cible, répartition, décision de combat) ; état sur `Ship` (Naval.cs) ; pilotage par `NavalCrew.Tick` ; une tâche de bot `NavalFightTask` (NavalTasks.cs) qui remplace temporairement la tâche de poste.

**Tech Stack:** C# Unity (mod Holdfast), console `carbonPlayers`, tests purs `~/naval-check` (dotnet), contrôle de compilation `/tmp/cmd-check-z82`.

**Spec:** `mods/commander/docs/superpowers/specs/2026-12-06-naval-abordage-design.md`

## Global Constraints
- Jamais de détour pour un équipage (z91) ; déplacements sur le pont par marche, sauts de navire par téléportation.
- Aucun remplaçant pendant l'abordage du navire.
- Jamais de frappe ni de tir sur son propre camp (`NavalRules.IsEnemy`).
- Clés : `naval_abordage_distance` 25 m, `naval_defense_rayon` 30 m, `naval_canonniers_max` 25 (CommanderConfig + docs/CONFIG.md + ligne Describe).
- Chaque tâche : BuildDate +1 (zNN), tests `naval-check` OK, compilation 0 erreur, commit, copie des Scripts vers le clone local.

## Review Focus
- Ordre d'abordage sans navire ennemi à 25 m : les bots attendent armés, ne se téléportent pas, reprennent leurs postes à la fin de l'ordre.
- Navire cible coulé pendant l'abordage : fin immédiate, les bots à bord de l'épave reviennent sur le navire du capitaine.
- Capitaine mort pendant l'abordage : l'ordre s'arrête côté jeu (OnOfficerOrderStop) ; même fin que ci-dessus.
- Ennemi seul à bord pendant que les canonniers tirent : seuls des défenseurs le combattent, puis tout le monde reprend son poste (pas de canon abandonné pour toujours).
- Frégate (50 canons) : 25 canonniers qui servent le bord choisi par le capitaine et changent de bord quand il en change, sans dépasser le plafond de bots.

---

### Task 0: Choix du bord par le capitaine (fait, z94)

Le jeu pose `ShipCommon.ActiveShipGunsOrderSide` (0 aucun, 1 gauche, 2 droite) selon où le capitaine regarde quand il
donne « Chargez » (19), « Feu » (20) ou « Feu à volonté » (29). Lu par réflexion (`Naval.ActiveSide`) ;
`NavalCrew.EnemyInArc` refuse les canons de l'autre bord (`NavalRules.SideAllows(side, axe·droite)`), contrôlé au
moment du tir. Tests : 3 contrôles SideAllows.

### Task 1: Découverte générique des canons et taille d'équipage

**Files:** Modify `Scripts/Naval.cs` (CannonIds, OnShipSpawned, FindSpots), `Scripts/NavalRules.cs`, `Scripts/NavalCrew.cs` (création d'équipage), `Scripts/CommanderConfig.cs`, `docs/CONFIG.md`. Test: `~/naval-check/Program.cs`.

**Interfaces:**
- Produces: `CommanderConfig.NavalGunnersMax` (int, défaut 25, clé `naval_canonniers_max`, 1..60) ; tous les canons du navire sont enregistrés (frégate : 50) ; canonniers = min(canons, 25).
- Produces: `NavalRules.AssignSide(int gunners, IList<int> sideOfCannon, int side) -> int[]` : pour chaque canonnier, l'index du canon qu'il sert — d'abord les canons du bord choisi (side 0 = répartis sur les deux bords), un canonnier par canon.

- [ ] Step 1: tests AssignSide — 25 canonniers, 25 canons gauche + 25 droite, side 1 → les 25 indices sont des canons gauche ; side 2 → droite ; side 0 → 13/12 ou 12/13 ; 8 canonniers et 4+4 canons side 1 → 4 à gauche puis 4 à droite (personne sans canon) ; aucun index en double.
- [ ] Step 2: lancer `naval-check` → échec (AssignSide absent).
- [ ] Step 3: dans `OnShipSpawned`, remplacer `CannonIds(type)` par les ids lus sur chaque enfant de « Cannons » (composant à propriété `ItemIndex`, réflexion) et lier `NavalCannon.Body` à ce Transform ; supprimer `CannonIds`. Bord de chaque canon : signe de `axe · droite du navire`. Canonniers créés = min(canons, NavalGunnersMax). `TickGunners` : quand `Naval.ActiveSide` change, recalculer `AssignSide` et rendre à chaque canonnier un `NavalGunnerTask` sur son nouveau canon (il quitte l'ancien en gardant son boulet, marche, téléporté après 10 s comme aujourd'hui).
- [ ] Step 4: tests OK, compilation 0 erreur ; journal attendu en jeu : goélette « 8 canons attendus » avec les ids 3,4,6,8,20,21,22,23 ; frégate « 50 canons attendus, 25 canonniers », changement de bord journalisé `[NAV] Navire N : canonniers au bord bâbord.`
- [ ] Step 5: commit « tous les navires : canons découverts dans le modèle ».

### Task 2: État d'abordage, cible et arrêt des remplaçants

**Files:** Modify `Scripts/Naval.cs` (Ship), `Scripts/NavalRules.cs`, `Scripts/NavalCrew.cs` (OnCaptainOrder, TickRespawn, nouvel OnOrderStop), `Scripts/CommanderMod.cs` (OnOfficerOrderStop).

**Interfaces:**
- Produces: `Ship.Boarding` (bool), `Ship.BoardTarget` (Ship, null si aucun) ; `NavalRules.NearestEnemyShip(Vector3 from, int faction, IList<Vector3> pos, IList<int> factions, float maxDist) -> int` (-1 si aucun) ; `NavalCrew.OnOrderStop(int captainId, int order, float now)`.

- [ ] Step 1: tests NearestEnemyShip — ennemi à 20 m pris, ennemi à 26 m avec max 25 → -1, allié plus proche ignoré, deux ennemis → le plus proche.
- [ ] Step 2: échec attendu.
- [ ] Step 3: ordre 22 dans OnCaptainOrder → `Boarding = true`, cible recalculée à chaque Tick (25 m, `CommanderConfig.NavalBoardDistance`) ; `OnOfficerOrderStop` du capitaine (ordre 22, HighCommandOrderType casté en int comme dans OnOfficerOrderStart) → `Boarding = false` ; cible coulée → fin aussi. `TickRespawn` ne fait rien si `Boarding`. Journal `[NAV] Navire N : abordage commencé / terminé (raison).`
- [ ] Step 4: tests OK, compilation 0.
- [ ] Step 5: commit.

### Task 3: Combat de bord (NavalFightTask) et traversée

**Files:** Modify `Scripts/NavalRules.cs`, `Scripts/NavalTasks.cs` (nouvelle classe), `Scripts/NavalCrew.cs` (TickBoarding).

**Interfaces:**
- Consumes: Task 2 (`Boarding`, `BoardTarget`).
- Produces: `enum FightAction { Strike, Shoot, Walk, Idle }` ; `NavalRules.Fight(float dist, bool loaded, bool clearShot) -> FightAction` (≤ 2 m Strike ; chargé et tir dégagé → Shoot ; ennemi connu → Walk ; sinon Idle) ; `NavalRules.SpreadIndex(int botIndex, int spots) -> int` (botIndex modulo spots) ; `class NavalFightTask : BotTask` (ctor `(Ship deck)`, cible = ennemi vivant le plus proche dont `Naval.ShipOfPlayer` == deck ; frappe `BotCommands.MeleeStrikeRandom`, tir via les briques AimTask/FireTask existantes, jamais de détour).

- [ ] Step 1: tests Fight — (1.5, false, false) Strike ; (5, true, true) Shoot ; (5, true, false) Walk ; (5, false, true) Walk ; (∞, …) Idle ; SpreadIndex(9, 8) = 1.
- [ ] Step 2: échec attendu.
- [ ] Step 3: `TickBoarding` : si `Boarding` et cible à ≤ 25 m, chaque bot non déjà à bord de la cible quitte son canon (« quitter », garde le boulet), est téléporté sur `cible.GunSpots[SpreadIndex(i, n)]` (repli : centre + 2 m) et reçoit `NavalFightTask(cible)` ; sans cible : `NavalFightTask(propre navire)`. Fin d'abordage : tâche de poste rendue ; bot sur un autre navire que celui de l'équipage → téléporté à son poste. Le sauvetage « à l'eau » (TickOverboard) mesure depuis le navire où le bot combat.
- [ ] Step 4: tests OK, compilation 0 ; en jeu : ordre d'abordage bord à bord → bots sur le pont ennemi, frappes journalisées.
- [ ] Step 5: commit.

### Task 4: Défense du pont

**Files:** Modify `Scripts/NavalCrew.cs` (TickDefense), `Scripts/CommanderConfig.cs` (`NavalDefenseRadius`, clé `naval_defense_rayon`, 30 m), `docs/CONFIG.md`.

**Interfaces:** Consumes `NavalFightTask` (Task 3).

- [ ] Step 1: test pur `NavalRules.Defenders(int enemies, int crew) -> int` = min(crew, max(2, 2 × enemies)) ; (1,11) = 2 ; (3,11) = 6 ; (10,11) = 11 ; (1,1) = 1.
- [ ] Step 2: échec attendu.
- [ ] Step 3: ennemi vivant à bord (ShipOfPlayer == navire, faction ennemie) → les `Defenders` bots les plus proches (dans `NavalDefenseRadius`) passent en `NavalFightTask(navire)` ; plus d'ennemi à bord → tâche de poste rendue. Un canonnier appelé quitte sa pièce (garde le boulet). Journal `[NAV] Navire N : ennemi à bord, k défenseurs.`
- [ ] Step 4: tests OK, compilation 0 ; en jeu : joueur ennemi seul à bord → combattu.
- [ ] Step 5: commit.

### Task 5: L'équipage suit son capitaine

**Files:** Modify `Scripts/Naval.cs` (OnHumanInteraction : barre), `Scripts/NavalCrew.cs` (Transfer), `Scripts/LineManager.cs` (Line.Ship modifiable si besoin).

**Interfaces:** Produces `NavalCrew.Transfer(Ship from, Ship to, float now)` : `to.Crew = from.Crew`, `from.Crew = null`, `Line.Ship = to`, canons re-liés, tâches de poste recréées pour `to`, téléportation aux postes.

- [ ] Step 1: pas de règle pure nouvelle ; contrôle en jeu (journal `[NAV] Équipage du navire A passé au navire B.`).
- [ ] Step 2: capitaine humain de l'équipage qui prend la barre (objet barre de `to`, `to.Faction == capitaine.Faction`, `to.Crew == null`) → `Transfer`. Retour à la barre de son ancien navire → `Transfer` inverse.
- [ ] Step 3: compilation 0, tests OK.
- [ ] Step 4: commit, BuildDate, copie des Scripts.
