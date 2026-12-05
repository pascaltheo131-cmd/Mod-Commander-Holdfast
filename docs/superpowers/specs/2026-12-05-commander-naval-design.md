# Commander : mode naval (design, 2026-12-05)

## Intention
N'importe quel joueur peut être capitaine d'un navire. Il commande **tout depuis la barre** : il pilote, et ses ordres de
capitaine (roue d'ordres native du jeu) font agir un **équipage de bots**. Les canons tirent **sur ordre** ; le navire se
**répare tout seul** quand il est endommagé. Le capitaine n'a pas besoin d'équipage humain pour mener un combat.

## Objectifs
- Équipage de bots à bord : un canonnier par canon, des réparateurs et un musicien.
- Canonniers : rechargent seuls ; tirent à l'ordre « Feu » ; feu continu en « Feu à volonté » ; tiennent en « Cessez-le-feu ».
- Réparateurs : vont réparer au marteau les parties endommagées (coque et flancs), sans ordre.
- Aucune commande de chat : seulement les ordres en jeu du capitaine.

## Non-objectifs (première version)
- Pointage par les bots (les canons restent dans l'axe ; c'est le capitaine qui vise avec la coque).
- Manœuvre des voiles, barre tenue par un bot, abordage, rames, chaloupes.
- Autres navires que la goélette `Schooner8Gun` (le brick `Brigsloop13Gun` a un blocage inexpliqué : `cannons load` saute ses canons).
- Faire apparaître des navires (le jeu ou l'admin s'en charge).

## Anti-objectifs (échec même si « ça marche »)
- Casser ou modifier le comportement de l'artillerie terrestre (Battery / ArtyTasks), qui tourne sur le serveur principal.
- Bots qui chargent un canon à plusieurs mètres de distance (le jeu ne vérifie pas la distance : visuellement faux).
- Tirs dans le vide ou sur un navire allié.
- Bots qui frappent sans fin ou restent figés en pose de visée.

## Contraintes et faits établis (essais du 04 et 05/12/2026, instance `naval-commander-8c57`)
- **Ordres** : la roue du capitaine à la barre arrive dans `CommanderMod.OnOfficerOrderStart` (déjà branché pour les lignes).
  Valeurs `HighCommandOrderType` : CaptainLoadGuns 19, CaptainFireGuns 20, CaptainBrace 21, CaptainBoardingAction 22,
  CaptainWetSails 23, CaptainRepair 25, CaptainFireAtWill 29, CaptainCeaseFire 30. Aujourd'hui `Orders.OnOfficerOrder` les ignore
  (officier sans ligne).
- **Délai natif entre ordres** : réglable par instance, `order_cooldown_override <HighCommandOrderType> <s>` dans les lignes
  « extra » de la rotation (panneau). 2 s validé en jeu. À documenter pour les admins.
- **Boule de Noël** : `festive_season_override None` obligatoire pendant la saison festive (sinon boulet non chargeable).
- **Tir d'un canon par un bot** (prouvé) : `carbonPlayers equipCarryableItem CannonBall <bot> -1` (boulet en main obligatoire),
  puis `carbonPlayers interactableObject <bot> <cannonId> <shipId> 1 <tr>` avec tr 4 (charger), 3 (refouler), 1 (servir),
  2 (feu), puis activation 4 tr 0 (quitter). ~5 s entre étapes, sinon ignoré. tr 1 n'est accepté que canon chargé + refoulé.
  Sans « quitter », le bot reste figé. Les transitions navales diffèrent des terrestres (`Battery.cs` constantes `Tr*`).
- **Marche sur le pont** : `forceInputAxis/forceInputRotation true <bot>` puis `inputRotation`/`inputAxis` (prouvé navire à l'arrêt).
- **Réparation par un bot** (prouvé, coque) : bot `NavalSailor` sur le point de réparation, `switchWeapon ConstructingHammer <bot>`,
  `playerAction MeleeStrikeHigh <bot>` (boucle de frappes) jusqu'à `playerAction None <bot>`.
- **Vie du navire** : `OnShipDamaged(shipId, old, new)` ne signale que les pertes (pas de remontée vue en réparant).
  `OnDamageableObjectDamaged(GameObject, objectId, shipId, old, new)` donne la partie touchée et son navire.
- **Modèle du navire** : `OnShipSpawned` donne le `GameObject` ; le mod lit déjà chemins et composants des enfants
  (ex. `Objects/Cannons/Cannon_4Pdr (Wheel Carriage) - Naval`, composants `NavalCannonInteractableObject`, `RepairableObject`).
  Le jeu range des points de réparation de coque (`ShipHullRepairSpots`) ; les flancs ont aussi leurs points.
- **Identifiants** : les ids d'objets sont propres à chaque navire (goélette : canon 3, caisse 2…). Un changement de carte
  efface navires et bots.
- **Contrainte uMod** : pas d'accès direct aux types du jeu au-delà de l'API partagée et de la liste d'interdictions
  `ModToolsSecurityRestrictions` ; seule la compilation Unity valide.

## Résultats du sondage (z79, 05/12/2026)
- **(a) Canons ↔ ids** : goélette `Schooner8Gun`, ids d'objet des 8 canons = **3, 4, 6, 8, 20, 21, 22, 23** (mêmes ids d'une
  goélette à l'autre ; id de navire = `shipId` de `OnShipSpawned`). Le chemin ne distingue pas les canons
  (`Objects/Cannons/Cannon_4Pdr (Wheel Carriage) - Naval`, tous identiques). **Découverte à l'exécution prouvée** : un bot qui
  envoie `interactableObject <bot> <id> <ship> 4 0` (quitter) sur un canon qu'il n'occupe pas déclenche
  `OnInteractableObjectInteraction` avec le `GameObject` du canon : le mod relie ainsi chaque id à son transform (position, axe).
  Autres ids : caisses `AmmoBox (4..11)` 12, 16 à 19, 24, 25 ; barre `CaptainsWheel_1` 41 (ne jamais lui envoyer « quitter »).
- **(b) Axe de la bouche** : `transform.forward` du canon (vers l'extérieur du bord ; canons à x local ≈ ±3 m, tribord/bâbord).
- **(c) Réparation** : 2 points `Objects/Ship Hull Repair Spots/Ship Hull Repair Spot` (x local ≈ 0, z ≈ +2,5 et −6,5, pont
  inférieur) pour la coque `Objects/Hull_Group/Hull_Schooner` (1000 PV) ; flancs = `Objects/Hull_Group/Hull_Part1..12` (100 PV
  chacun), signalés par `OnDamageableObjectDamaged` avec leur `GameObject`. Les canons ont aussi leurs PV (`RepairableObject`).
- **(d) Arrêt de réparation** : **aucune remontée de PV n'est signalée** (ni `OnShipDamaged` ni `OnDamageableObjectDamaged`).
  Critère retenu : le mod cumule les PV perdus par partie (pertes signalées) et frappe pendant une durée proportionnelle, à
  calibrer en essai (départ : 1 s de frappe par 10 PV, plafonnée à 30 s) ; une nouvelle perte remet la partie en file.
- **(e) Musicien** : un bot `Musician` apparaît bien en partie navale (sur un autre navire : la téléportation unique le ramène).
- Navires d'office : la rotation de l'instance navale fait apparaître 1 frégate par camp (`ships_spawn Frigate50Gun …`) ;
  frégates hors V1 (décision de l'utilisateur, plus tard).

## Approches considérées
- **A. Étendre l'artillerie terrestre** (Battery/CrewTask) aux canons de navire. Réutilise marche, caisses, séquences rodées,
  mais tout y suppose la terre ferme (sol, caisses sur la carte, pièce déplacée) : des cas « si navire » partout, risque de
  régression sur le serveur principal.
- **B. Module naval séparé** — **choisie par l'utilisateur.** Nouveaux fichiers, réutilisation des seules briques communes
  (création/suppression de bots `BotCommands`, tâches `BotTask` et marche, file console `ServerConsole`, réception des ordres).
  Artillerie terrestre intacte ; la séquence charger/refouler/tirer est réécrite (courte).
- C. Bots téléportés à leur poste sans marcher : écartée (chargement à distance visuellement faux).

## Ce qui est décidé (avec l'utilisateur)
- Ordres par la roue native du capitaine, pas de chat.
- L'équipage recharge seul après chaque tir.
- Pas de pointage par les bots : canon fixe dans l'axe ; à l'ordre « Feu », un canon chargé tire seulement si un navire
  **ennemi** est devant sa bouche (≈ ±30° de l'axe, à portée) ; sinon il garde son boulet. Le bord tourné vers l'ennemi tire.
- « Feu à volonté » : chaque canon tire dès qu'un ennemi passe devant lui. « Cessez-le-feu » : plus de tir, canons chargés.
- Réparation automatique, sans ordre, par des bots marins au marteau, sur la coque et les flancs.
- Module naval séparé (B).

- **L'équipage appartient au navire** et meurt quand le navire coule (ou à la fin de manche / changement de carte, qui
  effacent les navires).
- **Composition** : un canonnier par canon (goélette : 8), 2 réparateurs, et 1 musicien qui joue de la musique à bord.
- **Bot tué : remplacé**, un à la fois, sans dépasser la composition ci-dessus.
- **Seulement sur l'instance navale** (`naval-commander-8c57` puis son successeur) : jamais activé sur le serveur principal.

## Propositions de Claude (à valider à la lecture)
- **Création** : quand un joueur humain apparaît en `NavalCaptain` sur un navire qui n'a pas encore d'équipage
  (`OnPlayerSpawned`, `shipId`), l'équipage est créé, même camp. La mort ou le départ du capitaine ne le retire pas ; le
  capitaine suivant sur ce navire en hérite. Un navire sans capitaine garde son équipage mais ne reçoit plus d'ordres.
- **Arrivée à bord** : chaque bot apparaît, est téléporté une seule fois sur le pont près du capitaine, puis marche à son poste.
- **Pont en mouvement** : si la marche ne tient pas sous voiles, recalage à moins d'1 m du poste (invisible), jamais de
  chargement à distance.
- **Remplacement** : un bot tué réapparaît au bout de 5 s (décidé par l'utilisateur, réglable).
- **Musicien** : classe `Musician` (ou instrument équivalent à bord), réutilise `SongCatalog` / `instrumentPlay` déjà utilisés
  par les auxiliaires des lignes ; il joue en continu près de la barre.
- **Cibles** : uniquement les navires du camp adverse (pas les chaloupes, nageurs, forts).
- **Canon tenu par un humain** : le bot ne s'en occupe pas tant qu'un humain le sert (vu par `OnInteractableObjectInteraction`).
- **Ordres sans effet en V1** : Brace, BoardingAction, WetSails, HoistFlag. CaptainLoadGuns : sans effet (rechargement déjà
  automatique). CaptainRepair : sans effet (réparation déjà automatique).
- **Réglages** (`CMD:` + table du panneau `commander-vars.js`) : `naval` (on/off, défaut off), `naval_portee` (m),
  `naval_arc` (°, défaut 30), `naval_reparateurs` (défaut 2), `naval_remplacement` (s, défaut 5).

## Laissé au constructeur
- Découpage des fichiers, états des tâches, ordonnancement des commandes console (5 s entre étapes).
- Repérage des canons et des points de réparation dans le modèle du navire (par noms/composants), et de l'axe de chaque canon.
- Critère d'arrêt de la réparation, puisque la remontée de vie n'est pas signalée (à mesurer en essai).
- Comportement de la marche quand le navire avance (prouvé seulement à l'arrêt).
- Essais sur `naval-commander-8c57` (goélette britannique + française via `rc spawnships Schooner8Gun 1 <camp>`).
