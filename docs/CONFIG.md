# Réglages du mod Commander (admins)

Référence de toutes les variables lues par `Scripts/CommanderConfig.cs` (état du code au 31/10/2026 : cœur, lots A, B et C,
avec les corrections de la relecture). Elle sert aussi de base à la section Commander du panneau web.

## Syntaxe

Réglages du visuel chez les joueurs PC (`CMDIMM:…`) : [IMMERSION.md](IMMERSION.md).

Une ligne par réglage dans le serverconfig, après `load_mod_server_only <ID>` :

```
mod_variable CMD:<clé>:<valeur>
```

- **Préfixe** `CMD` (insensible à la casse ; « à confirmer » dans `docs/PLAN.md`).
- **Clé** insensible à la casse. Plusieurs clés ont un **alias** (nom anglais et nom français) : les deux font la même chose.
  Préférer les clés sans accent (`carre` plutôt que `carré`).
- **Booléen** : `1`, `true`, `yes`, `on`, `oui` / `0`, `false`, `no`, `off`, `non`.
- **Entier** : nombre sans décimale. **Réel** : point ou virgule décimale (`1.5` ou `1,5`).
- Une valeur **hors bornes ou invalide est ignorée** (le défaut ou la valeur précédente reste) et notée dans le journal `[CMD]`.
- L'**ordre des lignes est libre** : la cohérence est vérifiée une fois tout lu (`fillmin` ≤ `fillmax`, `drummin` ≥ `auxmin`,
  classes de ligne, uniformes `skin`) ; chaque correction est notée en `[CMD-WARN]`.
- Une clé inconnue est ignorée et notée dans le journal.
- Ne jamais mettre `#` dans une valeur : dans le serverconfig, `#` commence un commentaire.
- Les réglages sont lus au chargement du mod (`PassConfigVariables`). Seuls `actif`, `maxbots`, `maxperofficer` et `lignesia`
  peuvent être changés en jeu, par les commandes admin, jusqu'au redémarrage.
- Le réglage complet en vigueur s'affiche avec `!cmd config` et dans le journal au démarrage (`Configuration : …`).

Colonnes des tableaux : **clé** (alias), **type**, **défaut**, **bornes** (incluses), **effet**.

---

## 1. Général

| Clé | Alias | Type | Défaut | Bornes | Effet |
|---|---|---|---|---|---|
| `enabled` | `actif` | booléen | `true` | | Active le mod (levées, ordres). Peut être changé en jeu par `!cmd on` / `!cmd off`. |
| `maxbots` | `plafond` | entier | `60` | 0 à 500 | Plafond de bots du mod sur tout le serveur, toutes lignes confondues. Plafond de tous les autres plafonds. Changé en jeu par `!cmd max`. |
| `maxperofficer` | `plafondofficier` | entier | `15` | 1 à 100 | Plafond de bots par officier. Changé en jeu par `!cmd maxofficier`. |
| `quotaofficier` | `quota` | entier | `15` | 0 à 1000 | Quota de bots par officier et par **manche**, cumulé : chaque bot effectivement apparu dans sa ligne compte (levée, renforts, auxiliaires) ; `!renvoyer`, la perte ou la dispersion de la ligne, une reprise et une déconnexion ne le remettent pas à zéro (clé = compte Steam). Les relances (mauvaise classe, non apparu), les places abandonnées et les lignes IA ne comptent pas. Remis à zéro à chaque manche. Distinct de `maxperofficer` (taille de la ligne à un instant). 0 : pas de quota. |
| `echauffement` | `échauffement` | liste de cartes | vide | noms de carte | Cartes d'échauffement, séparées par `,` (insensible à la casse) : noms **tels que le jeu les annonce** en début de manche (journal « Manche n sur … »), pas les anciens noms de rotation. Ex. `GrassyPlains` est annoncée `DedborgExpanse`, `AncientPlains` → `Antiquity`, `egypt` → `TahirDesert`. Sur ces cartes : quota par manche désactivé, plafond par officier `echauffementofficier`, plafond global `echauffementmax` (toujours réduit par la charge), remplissage et `maxbots` ignorés ; lignes IA possibles. Annonce à l'ouverture de la manche ; `!cmd etat` l'indique. |
| `echauffementofficier` | | entier | `100` | 1 à 500 | Plafond par officier pendant un échauffement. |
| `echauffementmax` | | entier | `500` | 1 à 1000 | Plafond global pendant un échauffement. |
| `kickdead` | | booléen | `false` | | Retire (kick) du serveur les bots morts, 5 s après leur mort. Faux par défaut : chaque kick est noté dans le journal admin et part au webhook Discord ; un bot mort reste connecté jusqu'au changement de manche, où le jeu supprime tous les bots. Les bots des **lignes IA** morts sont toujours retirés. Tous les kicks du mod sont limités à **10 par seconde**. |
| `tuerdisperses` | | booléen | `false` | | Fin de la dispersion (officier mort, renvoi, déroute ; ne concerne pas les lignes IA, toujours retirées par kick). Faux : les bots restent immobiles sur place, ne sont plus pilotés ni comptés dans le moral, jusqu'à la fin de manche ; ils comptent toujours dans le total de bots et sont **retirés en premier** (kick, un à la fois) si le total dépasse le plafond. Vrai : ils sont tués (`serverAdmin slay` : journal admin, webhook Discord). |
| `pauselevee` | | réel (s) | `30` | 0 à 600 | Quand le jeu refuse l'apparition d'un bot (15 s sans apparaître : places de section ou de classe), ce bot est retiré, le reste de la demande est abandonné, l'officier est prévenu une fois et ses levées et renforts sont en pause pendant ce délai. |
| `spawninterval` | | réel (s) | `1` | 0.05 à 5 | Intervalle entre deux lots de créations de bots. |
| `spawnlot` | | entier | `15` | 1 à 20 | **Sans effet depuis 0.3.0 (l)** : les bots apparaissent ligne par ligne (toute la levée d'une ligne d'un coup, une ligne par `spawninterval`). |
| `spawnsection` | | entier | `0` | 0 à 26 | Section d'apparition imposée aux bots d'infanterie et de cavalerie (0 = n'importe laquelle, par défaut ; 1 = A, le QG ; servants de pièce non concernés). Le jeu tire la section au hasard : un bot apparu ailleurs est retiré (kick) et relancé, 25 essais au plus. |
| `dedupwindow` | | réel (s) | `1` | 0 à 5 | Une phrase vocale équivalente à l'ordre du menu donné juste avant, dans ce délai, est ignorée (pas d'ordre exécuté deux fois). |
| `disperseseconds` | | réel (s) | `8` | 0 à 60 | Durée de la dispersion d'une ligne (officier mort, renvoi, déroute) ; ensuite, voir `tuerdisperses`. |

## 2. Levée

> **Grandes lignes et `spawn_override`.** Le jeu fait apparaître chaque bot dans une **section d'apparition tirée au hasard** dans sa faction (aucun moyen de l'imposer). Si la classe n'y est pas permise, le jeu en donne une autre (Cannoneer en section d'artillerie…) ; si la section est pleine pour la classe, le bot n'apparaît pas. Le mod retire alors le bot et relance la place (jusqu'à 6 essais ; au-delà, il garde une classe de ligne voisine à mousquet, sinon abandonne la place), puis annonce le bilan à l'officier. Pour lever de grandes lignes, relevez `spawn_override` pour **toutes** les sections d'apparition de la carte, pas seulement A et B.

| Clé | Alias | Type | Défaut | Bornes | Effet |
|---|---|---|---|---|---|
| `allowedclasses` | `classes` | liste de classes | `ArmyLineInfantry,Guard,Grenadier,LightInfantry,Rifleman` | classes de ligne | Classes qu'un officier peut demander avec `!ligne`. Séparateurs `,` `;` ou `\|`. Noms du jeu, alias (voir plus bas) ou numéros. Seules les **classes de ligne** sont gardées : `ArmyLineInfantry`, `Guard`, `Grenadier`, `LightInfantry`, `Rifleman`, `Sergeant` (infanterie à pied armée d'un fusil ou d'un mousquet) ; les autres sont retirées avec un `[CMD-WARN]` (porte-drapeau et musicien sont des auxiliaires, voir `aux` ; marine, cavalerie, artillerie et soutien n'ont rien à faire en rang). Liste vide ou toute invalide : la liste précédente est gardée. |
| `defaultclass` | `classe` | classe | `ArmyLineInfantry` | une classe connue | Classe d'une levée sans classe, ou dont la classe n'est pas permise. Si elle n'est pas dans `allowedclasses`, elle est remplacée au démarrage par `ArmyLineInfantry` (si permise), sinon par la classe permise de plus petit numéro. |
| `aux` | | booléen | `true` | | Ajoute un porte-drapeau et un tambour aux lignes assez grandes (pris sur le nombre demandé, comptés dans les plafonds, un de chaque par ligne). |
| `auxmin` | | entier | `8` | 1 à 100 | Taille de ligne à partir de laquelle un porte-drapeau est ajouté. |
| `drummin` | | entier | `12` | 1 à 100 | Taille de ligne à partir de laquelle un tambour est ajouté. Ramené à `auxmin` s'il est plus petit. |
| `medecinmin` | `médecinmin` | entier | `10` | 0 à 100 | Taille de ligne à partir de laquelle un médecin (classe Surgeon) est levé ; 0 : jamais. Il se tient derrière le centre de la ligne (centre du carré, queue de colonne), ne tire pas, marche jusqu'aux blessés de sa ligne (puis aux vrais joueurs alliés blessés à moins de 15 m), les soigne à l'arrêt (`startHealing`, 4 m au plus selon le jeu) et revient ; jamais pendant une charge, jamais à plus de 20 m de sa place. `!medecin` l'active ou le met au repos. Compté dans le quota. |
| `medecins` | `médecins` | entier | `1` | 0 ou 1 | Médecin de la ligne (1 au plus). |
| `celebration` | `célébration` | booléen | `true` | | Fête de victoire : quand un camp n'a plus personne en vie (après y avoir vu au moins une apparition), ou en fin de manche, les bots du camp vainqueur cessent le feu et s'arrêtent, font des gestes de fête (Cheer, Jig, Wave) et des cris au hasard, renouvelés toutes les 4 à 7 s, étalés sur plusieurs images ; le tambour joue. Si l'ennemi réapparaît, la fête s'arrête et les lignes reprennent leurs ordres. Avec `false`, les lignes sont vidées dès la fin de manche (comportement d'avant). |
| `lignedefaut` | | entier | `12` | 0 à 100 | **Levée sans chat** (joueurs console) : un officier d'infanterie **sans ligne** qui donne l'ordre Renfort du menu ou crie Reinforce lève une ligne de ce nombre d'hommes, classe `defaultclass`, uniformes selon `skin`, dans les plafonds. `0` désactive. Avec une ligne, Renfort reste l'ordre de renforts. |

Le nombre demandé par `!ligne` est aussi borné à 100 dans le code (en plus des plafonds).

**Placement à l'apparition** (seule téléportation de déplacement) : le jeu fait apparaître un bot sur une section d'apparition au
hasard de sa faction, parfois très loin ; le mod le pose donc juste derrière l'officier (renforts : `renfortsdistance` m derrière).
Le sol est cherché par rayons en écartant la végétation et en ne gardant qu'une hauteur proche de celle de l'officier (± 3 m) ;
faute de sol plausible, le bot est posé sur l'officier lui-même. Un bot tombé sous la carte (25 m sous son chef) est replacé sur
son chef ; un bot pris dans un arbre n'est pas déplacé.

Syntaxe de `!ligne` : `!ligne <nombre> [préfixe] [classe] [uniforme]`, dans n'importe quel ordre (`!ligne 20 GDE`, `!ligne GDE 20`,
`!ligne 20 GDE 2 garde`) : le premier nombre est l'effectif, le second l'uniforme, un nom de classe connu est la classe, un autre
mot est le préfixe (1 à 10 lettres, chiffres, `-` ou `_`), ajouté devant le nom de chaque bot et gardé pour les renforts.

Noms de classe acceptés (`allowedclasses`, `defaultclass`, `skin`, et dans le chat) :
- noms du jeu, sans tenir compte de la casse : `ArmyLineInfantry` (1), `NavalMarine` (2), `NavalCaptain` (3), `NavalSailor` (4),
  `NavalSailor2` (5), `ArmyInfantryOfficer` (6), `CoastGuard` (7), `Carpenter` (8), `Surgeon` (9), `Rifleman` (10),
  `LightInfantry` (11), `FlagBearer` (12), `Customs` (13), `Guard` (16), `Grenadier` (18), `Musician` (19), `Sergeant` (20),
  `Cannoneer` (21), `Deprecated_Rocketeer` (22), `Sapper` (23), `Hussar` (24), `Dragoon` (25) ;
- numéros ci-dessus ;
- alias : `ligne`, `line` (1) ; `garde`, `guard` (16) ; `grenadier` (18) ; `legere`, `légère`, `light` (11) ;
  `carabinier`, `rifleman` (10) ; `marine` (2) ; `douanier` (13) ; `garde-cote` (7) ; `drapeau` (12) ;
  `tambour`, `musicien` (19) ; `sergent` (20).

## 3. Formation

| Clé | Alias | Type | Défaut | Bornes | Effet |
|---|---|---|---|---|---|
| `spacing` | `espacement` | réel (m) | `0` | 0 à 5 | Distance entre deux hommes d'un même rang (sert aussi au carré et à la charge). 0 = écart serré calculé sur la taille des personnages (≈ 0,73 m) ; une valeur plus petite est ignorée. |
| `rankdistance` | `distancerangs` | réel (m) | `1.2` | 0.5 à 5 | Distance entre deux rangs (au moins 2 × rayon + 0,35 m). |
| `colonnes` | | entier | `2` | 2 ou 3 | Largeur de la colonne quand la ligne suit l'officier (rompre et suivre, Follow, Form Column, `!suivre`). |
| `nomsaleatoires` | | booléen | `true` | | Noms de personnes tirés au hasard selon la faction (sans doublon dans une ligne). Faux : « Soldat N », « Porte-drapeau », « Tambour ». |
| `baionnettedepart` | | booléen | `true` | | Les bots apparaissent baïonnette au canon, comme le prévoit le réglage du jeu `start_bayonet_attached` (vrai par défaut). À mettre à faux si la rotation du serveur le met à faux : sinon le mod croit la baïonnette posée et ne la pose pas avant une charge. |
| `gestesuivre` | | `tous` / `aucun` / liste de gestes | `aucun` | noms ou numéros de PlayerActions de geste | Gestes (émotes) de l'officier qui font suivre sa ligne en colonne, ou halte si elle le suit déjà (bascule, une action par seconde au plus). `tous` : n'importe quel geste ; liste : par exemple `PlayerGestureSalute,PlayerGesturePointing` ; `aucun` : désactivé. `!cmd debug` journalise chaque geste reçu de l'officier (nom et numéro) pour choisir celui de la touche voulue. |
| `musique` | | `jamais` / `marche` / `toujours` | `toujours` | | Musiciens (tambour, fifre…) : `toujours` = en marche, en suivant, ligne formée, halte et carré (pas en charge, en dispersion ni au feu à volonté) ; `marche` = seulement quand la ligne marche ; `jamais`. L'officier coupe ou relance avec `!musique`, et choisit le morceau avec `!musique <n°>`. Le musicien reste à sa place (aile ou tête de colonne). |
| `musiquerelance` | | réel (s) | `0` | 0 à 600 | Relance du morceau toutes les N s. `0` : un morceau fixe n'est jamais relancé, et en mode hasard un nouveau morceau est tiré toutes les 90 s (le serveur ne signale pas la fin d'un morceau) [TEST]. |
| `musiquemorceaux` | | entier | `40` | 1 à 200 | Obsolète (accepté, sans effet). Les morceaux viennent du répertoire du jeu embarqué dans le mod (`SongCatalog.cs`) : un musicien ne tire que les morceaux de l'instrument qu'il tient (tambour : 20, 22, 26, 31 à 34, 36 ; fifre : 63, 65) et les joue par `instrumentPlay <id> <instrument tenu> <n°>`, jamais `playSong`. `!musique <n°>` fixe un morceau, `!musique hasard` revient au hasard. Journal « Musique : morceau, instrument, réponse du jeu ». |
| `viseehauteur` | | booléen | `true` | | Lignes IA et carré : la visée tient compte de la différence de hauteur avec la cible. |
| `viseearc` | | réel (°) | `15` | 0 à 15 | Lignes IA : demi-angle dans lequel une cible est prise (le carré garde 50°). |
| `viseeportee` | | réel (m) | `100` | 10 à 200 | Lignes IA : portée de prise de cible. |
| `precision` | | réel (°) | `2` | 0 à 15 | Écart angulaire maximal ajouté à la dispersion du jeu à chaque tir (plus petit = plus précis). |

Places : l'espacement est `spacing` partout ; seuls les soldats présents (apparus, vivants) ont une place, la ligne se resserre
vers le centre quand il en manque ; porte-drapeau et tambour aux deux extrémités du premier rang, à une place d'écart (au centre
du carré, en tête de colonne). L'ordre des hommes de gauche à droite est gardé d'un ordre à l'autre tant qu'il reste cohérent (pas
de croisements). Les bots marchent toujours jusqu'à leur place (course au-delà de 4 m, jamais en rechargeant, ralentissement dans le dernier
mètre et demi) : **aucune téléportation** pour former la ligne, suivre, rattraper ou débloquer. Mise en formation : chacun
rejoint d'abord son couloir derrière la ligne puis avance droit vers sa place (le second rang arrive par l'arrière ; un bot
devant la ligne la contourne par l'aile), départ échelonné du centre vers les ailes ; entre bots, priorité au plus proche de
sa place (l'autre attend un instant), et un bot déjà en place fait un pas de côté pour laisser passer puis revient. Un bot à
moins de 0,6 m de sa place qui ne progresse plus est considéré arrivé. Le détour (pivot de 45 à 90°) ne sert que contre un
obstacle du décor, jamais en foule. La durée de mise en formation est journalisée (« Ligne de X formée en N s »). Un bot bloqué fait de courts détours
(pivot de 45 à 90°, un pas en arrière, 1 à 2 s de marche, côté alterné) ; après 4 échecs il renonce à sa place jusqu'au prochain
ordre et la ligne se resserre sans lui. Seuls placements : juste après l'apparition (voir §2) et un bot tombé sous la carte.
| `doublerank` | `rangdouble` | booléen | `true` | | Rang double à la levée (sinon rang simple). L'officier change ensuite avec `!rangs` ou les phrases DoubleRank / SingleRank. |

## 4. Ordres

Pas de variable propre aux ordres : leur répartition (menu officier, phrases vocales, chat) est fixe, voir [GUIDE.md](GUIDE.md).
Réglages qui s'y rapportent : `dedupwindow` (§1), `carre` (§7), `renforts` (§6).
| Clé | Alias | Type | Défaut | Bornes | Effet |
|---|---|---|---|---|---|
| `retraitem` | | réel (m) | `20` | 0 à 100 | Recul de la ligne sur la phrase Retreat. |

Valeurs fixes dans le code (non réglables) : charge 40 m droit devant ; marche en avant à 1,4 m/s, au pas de course à 3,2 m/s
(un peu sous les vitesses du jeu, 1,5 et 3,36 m/s) ; en suivant, l'allure est celle de l'officier (course au-dessus de 2,5 m/s,
retour à la marche sous 1,9 m/s). Une charge ou une retraite donnée à une ligne qui suit l'officier la forme d'abord devant lui.

## 5. Lot A : succession et moral

**Mort de l'officier joueur (infanterie).** Plus de succession par un sergent. Porte-drapeau debout : la ligne fait halte et attend ; l'officier est ranimé (ou réapparaît) auprès de son porte-drapeau et la reprend. Porte-drapeau mort et officier mort, dans n'importe quel ordre (ou ligne sans porte-drapeau, comme les tirailleurs `!skirm`, ou officier mort à plus de `flaglimit` m du drapeau) : la ligne se disperse pendant `disperseseconds` puis ses bots sont tués (slay), quel que soit `tuerdisperses`. Officier parti du serveur : dispersion puis retrait. Escadrons et servants d'artillerie gardent leurs propres règles.

### Succession (n° 3)

| Clé | Alias | Type | Défaut | Bornes | Effet |
|---|---|---|---|---|---|
| `succession` | | booléen | `true` | | **Lignes IA seulement.** À la mort de l'officier IA, un sergent bot tient la ligne en attendant qu'un officier la reprenne ; sinon, dispersion directe. Les lignes des joueurs n'ont plus de succession (voir ci-dessus). |
| `successionmin` | | entier | `1` | 1 à 100 | Lignes IA seulement. Nombre minimal de soldats de ligne vivants pour qu'il y ait succession ; en dessous, dispersion directe. |
| `successionseconds` | `successiondelai` | réel (s) | `60` | 3 à 120 | Lignes IA seulement. Durée pendant laquelle la ligne attend un nouvel officier avant de se disperser (de quoi réapparaître en sergent et taper `!reprendre`). |
| `successionrecul` | | réel (m) | `15` | 0 à 50 | Lignes IA seulement. Recul en ordre au début de la succession (sans repère de position, la ligne fait halte). |
| `reprendrerayon` | | réel (m) | `10` | 2 à 50 | Distance à laquelle un officier ou un sergent sans ligne peut reprendre une ligne sans officier de son camp (`!reprendre`, phrases Follow ou StandGround). L'ancien chef reprend sa propre ligne à toute distance. |

À la mort de l'officier d'une ligne de joueur, un bot de classe Sergeant remplace un soldat (l'effectif ne change pas) et tient la
ligne ; il est placé au centre de la ligne juste après son apparition.

Les officiers du camp à moins de 100 m de la ligne reçoivent un message privé pour la reprendre (pas les autres : chaque message
privé part aussi au webhook Discord admin).

### Moral (n° 4)

Moral de 0 à 100, à 100 à la levée.

| Clé | Alias | Type | Défaut | Bornes | Effet |
|---|---|---|---|---|---|
| `langue` (ou `language`) | | fr / en / both | `fr` | | Langue des messages. Chaque joueur reçoit la langue de ses commandes (`!line` → anglais, `!ligne` → français) ; sinon cette langue. `both` : annonces publiques dans les deux langues. Les réglages ont aussi des noms anglais (`raise_wait`, `cavalry_size`, `arty_crew`, `bullet_speed`… liste dans `EnglishKeys` de CommanderConfig.cs). |
| `balle_vitesse` | | m/s | `250` | 50–1000 | Feu à volonté : vitesse de balle supposée pour la hausse du mousquet (visée plus haute avec la distance). |
| `arty_servants` | `arty_crew` | entier 0–6 | `3` | | Artillerie : canonniers bots donnés à un joueur artilleur (Cannoneer) qui prend un canon. Un rôle chacun : le 1er charge (boulet pris à la caisse, visible en main, chargement puis refoulement quand le joueur a lâché le canon), le 2e est pourvoyeur (il porte la caisse de munitions et la pose à 2 m du canon dès que le canon est posé à plus de 6 m d'elle), le 3e aide à pousser la pièce quand le joueur la déplace. À deux canonniers, le second aide pendant le déplacement puis s'occupe de la caisse. Sans caisse sur la carte, les boulets sont donnés directement et l'artilleur en est prévenu. 0 désactive. |
| `arty_sapeur` | `arty_sapper` | booléen | `true` | | Un sapeur bot en plus par pièce. Si le jeu refuse la classe à l'apparition (section du camp sans sapeur), un seul essai : plus de sapeur pour ce camp jusqu'à la manche suivante, artilleur prévenu. Canon posé depuis 3 s, depuis un seul point de travail (son poste, 3 m en arrière et 6,5 m à gauche de la pièce, hors des places des servants : le jeu ne contrôle pas la distance de pose), il reproduit la disposition faite à la main par l'utilisateur, dans le repère de la pièce (cap de tir = direction affût → bouche) : caisse de munitions (`Ammobox`, `HowitzerAmmobox` pour l'obusier) à 2,1 m à droite de l'affût s'il n'y en a pas à moins de 30 m (personne ne va plus chercher une caisse plus loin) ; une digue `EarthworksArtillery` centrée 2,8 m devant ; trois chevaux de frise `ChevauxDeFriseLarge` (5,2 m derrière, arrière gauche, flanc droit). Ordre : caisse, chevaux de frise (marteau), puis digue (bêche) : un seul changement d'outil ; en construction instantanée il enchaîne sans attente ; durée totale au journal. Si la pose est refusée, l'autre outil est essayé. Journal : cap de la pièce, position et cap visés pour chaque ouvrage. Rien n'est refait à moins de 15 m d'une position déjà fortifiée (6 positions au plus par pièce et par manche) ; chaque ébauche est ensuite construite (voir `arty_sapeur_frappe`), puis il reprend son arme. |
| `arty_sapeur_frappe` | `arty_sapper_build` | auto / interaction / pelle / non | `auto` | | Construction de l'ébauche posée par le sapeur bot. `interaction` : un coup de construction par seconde (interaction 1 sur l'emplacement, comme le coup de pelle côté jeu), 30 au plus. `pelle` : mode SpadeConstructMode et frappes de mêlée en boucle, 60 s au plus. `auto` : interaction, puis pelle si l'ébauche n'est pas terminée. `non` : ébauche laissée. Journal `[ARTY] Sapeur … construction / coups / terminée / abandon`. |
| `construction_instantanee` | `instant_build` | booléen | `true` | | Envoie `set instantBuildMode true` au début de chaque manche (le jeu la remet à faux à chaque carte) : toute protection posée naît construite, pour tous les sapeurs. Journal `[ARTY] Construction instantanée : <réponse>`. `false` : n'envoie plus rien (la valeur du jeu reste jusqu'à la carte suivante). |
| `arty_charge_duree` | `arty_load_time` | secondes | `4` | 0.5–15 | Durée tenue par le chargeur entre le début et la fin du chargement (celle du jeu). |
| `arty_refoule_duree` | `arty_ram_time` | secondes | `4` | 0.5–15 | Durée tenue par le chargeur entre le début et la fin du refoulement (celle du jeu). |
| `arty_caisse_sonde` | `arty_box_probe` | booléen | `true` | | Les caisses de munitions sont repérées en début de manche en parcourant les objets de la carte. Pour porter une caisse, il faut aussi son id, que le jeu ne donne que dans un événement : si personne n'a encore touché cette caisse sur cette carte, le pourvoyeur, debout contre elle, envoie « prendre un boulet » aux ids voisins de celui du canon, du plus proche au plus loin (jusqu'à 400, sauf ceux déjà vus sur un autre objet), jusqu'à la réponse de la caisse. Fait une fois par caisse et par carte. `false` : pas de recherche, la caisse n'est portée que si son id est déjà connu. |
| `arty_tir_bots` | `arty_bot_fire` | booléen | `false` | | Pointeur : quand la pièce est chargée et refoulée, que l'artilleur est à plus de 6 m (ou mort) et qu'aucun joueur ne la tient, le 3e canonnier la prend en main, vise le joueur ou bot ennemi le plus proche à portée, tire et la lâche. Il la lâche aussitôt si un joueur la prend ou si l'artilleur revient. Respecte l'horaire `arty_debut`. Éteint par défaut : à valider en jeu. |
| `arty_tir_portee` | `arty_fire_range` | m | `350` | 50–1500 | Portée du pointeur bot (pas de tir à moins de 40 m). |
| `arty_boulet_vitesse` | `arty_shot_speed` | m/s | `150` | 30–1000 | Vitesse du boulet supposée pour calculer la hausse du pointeur bot (la vraie valeur est une donnée du jeu que le mod ne peut pas lire) : à régler si les coups tombent court (baisser) ou long (monter). |
| `arty_journal` | | booléen | `true` | | Artillerie (observation) : journalise `[ARTY]` chaque action d'un joueur sur un objet de la carte (canon…) et chaque protection posée ou terminée. N'agit sur rien. |
| `moral` | | booléen | `true` | | Active le moral (pertes, effets, ralliement). |
| `moralbas` | | réel | `40` | 0 à 100 | Sous ce seuil, tir moins précis (délai aléatoire jusqu'à 2 s et visée bruitée, de plus en plus fort vers 0). |
| `moralrecul` | | réel | `20` | 0 à 100 | Sous ce seuil, la ligne flanche et recule de `moralreculm` m, de nouveau toutes les 20 s (un carré se reforme en arrière, sans se défaire ; une ligne IA qui charge va au moins 5 s au bout de sa charge). Elle se reprend à `moralrecul` + 10. L'officier n'est prévenu qu'une fois, jusqu'au ralliement. |
| `moralreculm` | | réel (m) | `15` | 0 à 100 | Recul d'une ligne qui flanche. |
| `moralperte` | | réel | `80` | 0 à 200 | Points perdus pour la perte de toute la ligne : chaque mort coûte `moralperte` / taille de la ligne avant la perte. |
| `moralofficier` | | réel | `30` | 0 à 100 | Points perdus à la mort de l'officier (pas à son départ). |
| `moralfeu` | | réel | `1` | 0 à 20 | Points perdus quand un bot de la ligne est touché sans mourir. |
| `moralregen` | | réel | `1` | 0 à 20 | Points regagnés par seconde quand la ligne n'est plus touchée depuis `moralcalme` s. |
| `moralcalme` | | réel (s) | `10` | 0 à 120 | Délai sans être touché avant que le moral remonte. |
| `moralrallie` | | réel | `25` | 0 à 100 | Points regagnés à un ralliement (StandGround de l'officier, ordre de ralliement ou buff SergeantLineRally d'un sergent joueur). |
| `moralrallierecharge` | | réel (s) | `60` | 0 à 600 | Délai minimal entre deux ralliements d'une même ligne. |
| `rallyradius` | `rallierayon` | réel (m) | `25` | 2 à 100 | Rayon du ralliement d'un sergent joueur (ordre SergeantRally) autour de lui. |

À 0, la ligne est en déroute et se disperse.

## 6. Lot A : renforts et remplissage

### Renforts (n° 5)

| Clé | Alias | Type | Défaut | Bornes | Effet |
|---|---|---|---|---|---|
| `renforts` | | booléen | `true` | | Active les renforts (ordre Renfort du menu, phrase Reinforce, `!renforts`). |
| `renfortsnombre` | | entier | `5` | 1 à 50 | Soldats par renfort (dans la limite des plafonds), de la classe de la dernière levée. |
| `renfortsdelai` | | réel (s) | `90` | 0 à 1800 | Délai entre deux renforts d'un même officier. |
| `renfortsdistance` | | réel (m) | `30` | 2 à 100 | Distance derrière l'officier où apparaissent les renforts, qui rejoignent ensuite la ligne à pied. |

### Plafond selon le remplissage (n° 11)

Plafond global = droite de `fillmax` (0 vrai joueur) à `fillmin` (`fillfull` vrais joueurs ou plus), jamais au-dessus de `maxbots`
(ou du plafond `!cmd max`). Le plafond effectif est le plus petit de ce plafond et du plafond de charge (§8).
Si `fillmin` est plus grand que `fillmax`, les deux valeurs sont échangées.

Retraits quand le total dépasse le plafond, un pas toutes les `fillintervalle` s : d'abord les **dispersés laissés sur place**,
puis les demandes en attente et les bots des **lignes IA** (dès que le total dépasse le plafond, sans marge), enfin, si l'écart
dépasse `fillmarge`, les demandes en attente et les bots des lignes des joueurs (le plus loin de son chef). Retrait par kick (10
par seconde au plus pour tout le mod). Un bot par pas, ou écart / 5 quand c'est la charge du serveur qui limite. L'officier n'est
prévenu qu'au premier retrait d'une série. Les dispersés et les bots IA ne comptent pas pour les levées et renforts des joueurs :
à une levée ou à des renforts, la place est faite tout de suite (demandes IA annulées, puis bots IA retirés). Les demandes
d'apparition des joueurs passent toujours avant celles des lignes IA.

| Clé | Alias | Type | Défaut | Bornes | Effet |
|---|---|---|---|---|---|
| `fillmax` | | entier | `60` | 0 à 500 | Plafond quand le serveur est vide. |
| `fillmin` | | entier | `10` | 0 à 500 | Plafond à partir de `fillfull` vrais joueurs. |
| `fillfull` | | entier | `40` | 0 à 500 | Nombre de vrais joueurs pour lequel le plafond vaut `fillmin`. `0` désactive la fonction (plafond = `maxbots`). |
| `fillmarge` | `fillmargin` | entier | `5` | 0 à 100 | Écart toléré au-dessus du plafond avant de retirer des bots déjà là (les nouvelles levées et renforts sont refusés dès le plafond). |
| `fillintervalle` | `fillinterval` | réel (s) | `10` | 1 à 600 | Intervalle entre deux pas de retrait (voir ci-dessus). |

## 7. Lot B : uniformes et carré

### Uniformes (n° 15)

| Clé | Alias | Type | Défaut | Bornes | Effet |
|---|---|---|---|---|---|
| `skin` | | `Faction:Classe:uniforme` | aucun | uniforme connu pour ce couple (≥ 1) | Uniforme par défaut des bots d'une faction et d'une classe. **Répétable** (une ligne par couple). Faction et classe par nom ou numéro. Exemple : `CMD:skin:British:Guard:2`. Un uniforme inconnu est ignoré. |
| `skinlibre` | | booléen | `false` | | Accepte les ids d'uniforme absents de la table du mod (uniformes ajoutés par des mods), pour `skin` comme pour `!skin` et `!ligne`. |

Choix de l'uniforme d'un bot : choix de l'officier (`!skin`, ou `!ligne … <uniforme>` ; `0` revient au défaut), sinon `CMD:skin`,
sinon un **uniforme fixe** : le premier de la faction et de la classe qui n'est pas de la marine (sinon le premier). Tous les bots
d'une même classe ont donc le même uniforme (sans uniforme passé, le jeu en tirerait un au hasard pour chacun).
Factions : `British` (1), `French` (2), `Prussian` (3), `Russian` (4), `Italian` (5), `Allied` (6), `Central` (7), `Austrian` (8),
`Privateer` (9), `Spanish` (10), `ARBritish` (11), `ARAmerican` (12). Pas de ligne pour `Privateer` et `Spanish`.
Liste des uniformes connus : `!skins` et `!skins <classe>` en jeu, ou la table de `Scripts/Uniforms.cs`.

Les lignes `CMD:skin` sont vérifiées une fois tous les réglages lus : leur place par rapport à `CMD:skinlibre` n'a pas d'importance.

### Carré (n° 7)

| Clé | Alias | Type | Défaut | Bornes | Effet |
|---|---|---|---|---|---|
| `carre` | `carré` | booléen | `true` | | Autorise le carré (`!carre`, phrase PresentArms). |
| `carredeuxrangs` | | entier | `32` | 4 à 200 | Nombre de soldats à partir duquel le carré a 2 rangs par face (rang extérieur accroupi). |
| `carreportee` | | réel (m) | `40` | 5 à 150 | Portée du tir automatique du carré sur l'infanterie (arc de ±50° devant chaque face). |
| `carreporteecavalerie` | | réel (m) | `60` | 5 à 150 | Portée sur la cavalerie (Hussar, Dragoon). |

## 8. Lot B : plafond selon la charge (n° 16)

Mesure la durée moyenne d'une image du serveur (moyenne lissée sur environ 100 images). Au-dessus du seuil, le plafond de charge baisse de `chargepas` (à partir du nombre
réel de bots, sans descendre sous `chargemin`) ; nettement sous le seuil (80 %), il remonte de 1 par décision, puis disparaît
en atteignant `maxbots`. Pas de décision pendant les 30 s qui suivent le démarrage ou un chargement de carte.

Attention : la clé `charge` désigne ici la **charge du serveur**, pas l'ordre de charge.

| Clé | Alias | Type | Défaut | Bornes | Effet |
|---|---|---|---|---|---|
| `charge` | | booléen | `true` | | Active le plafond selon la charge. |
| `chargeseuil` | | réel (ms) | `0` | 0 à 1000 | Seuil de durée moyenne d'une image. `0` = automatique : 1,5 × la **médiane** de la durée d'image mesurée pendant 60 s cumulées **sans aucun bot** (après la mise en route), notée dans le journal ; avant ce calibrage, 1,5 × l'intervalle estimé (1000 / targetFrameRate, sinon fixedDeltaTime). Une valeur > 0 est prioritaire. |
| `chargemin` | | entier | `10` | 1 à 500 | Plancher du plafond de charge. |
| `chargepas` | | entier | `5` | 1 à 50 | Baisse du plafond à chaque mesure au-dessus du seuil. |
| `chargeintervalle` | | réel (s) | `5` | 1 à 120 | Intervalle entre deux décisions. |

## 9. Lot C : lignes ennemies IA (n° 12)

Un camp de la manche reçoit des lignes IA **seulement s'il n'a aucun vrai joueur** alors que l'autre camp en a, si le mod est
actif (`actif`) et si le mode de jeu de la manche est dans `iamodes`. Elles se retirent dès qu'un vrai joueur rejoint ce camp, ou
s'il ne reste personne en face : retrait direct par **kick** (10 par seconde), sans dispersion. Leurs morts sont aussi retirés par
kick (sinon ils resteraient connectés et occuperaient les places de section et de classe du camp, vague après vague). Pas de
nouvelle vague après la fin de manche ; après `!cmd vider` ou `!cmd off`, il faut de nouveau attendre `iadelai`.
Les lignes IA n'ont ni porte-drapeau ni tambour (places de classe limitées du camp). Une seule annonce publique par camp et par
manche, à la première vague, et une au retrait quand un joueur rejoint le camp.

**Attention** : les morts des bots IA comptent comme des morts du camp IA ; dans un mode à renforts limités, elles **consomment
les renforts de ce camp** (et peuvent lui faire perdre la manche). Le camp d'un joueur est la faction de sa dernière apparition dans la manche. Les lignes IA restent sous le
plafond effectif et passent après les lignes des joueurs (§6).

| Clé | Alias | Type | Défaut | Bornes | Effet |
|---|---|---|---|---|---|
| `lignesia` | | booléen | `false` | | Active les lignes IA (faux tant que ce n'est pas essayé en jeu). Changé en jeu par `!cmd ia on\|off`. |
| `ianombre` | | entier | `1` | 0 à 10 | Nombre de lignes IA par camp vide (si `iaparjoueurs` vaut 0). |
| `iaparjoueurs` | | entier | `0` | 0 à 100 | Une ligne IA pour ce nombre de vrais joueurs en face (arrondi au-dessus). `0` = nombre fixe `ianombre`. |
| `iataille` | | entier | `15` | 4 à 100 | Soldats par ligne IA (moins si le plafond manque de place, en tenant compte des places déjà réservées par les autres lignes IA ; sous 4, pas de ligne), plus un officier bot. |
| `iaclasse` | | classe | `ArmyLineInfantry` | classe de ligne | Classe des soldats IA (mêmes classes de ligne que `allowedclasses`). |
| `iadelai` | | réel (s) | `30` | 0 à 600 | Attente avant la première ligne : après le début de manche ou le départ du dernier joueur du camp. |
| `iaattente` | | réel (s) | `60` | 0 à 1800 | Attente entre deux vagues, quand une ligne IA a été détruite. |
| `iaportee` | | réel (m) | `60` | 10 à 200 | Distance à laquelle la ligne IA s'arrête pour tirer. |
| `iacharge` | | réel (m) | `20` | 0 à 100 | Distance de l'ennemi le plus proche sous laquelle la ligne IA charge. Elle charge aussi avec un net avantage numérique (au moins le double, 6 soldats ou plus), mais seulement à moins de 2 × `iacharge` et après au moins une salve. |
| `iabloque` | | réel (s) | `10` | 3 à 120 | Ligne bloquée si son centre bouge de moins de 2 m pendant ce délai : elle repart avec un cap un peu différent. Après 3 blocages de suite, elle ouvre le feu de là où elle est si la cible est à moins de 1,5 × `iaportee`, sinon elle attend 30 s. Aucune téléportation : un homme bloqué fait des détours, puis renonce à sa place (voir §3). |
| `iamodes` | | liste d'entiers | vide | numéros de GameplayMode | Modes de jeu où les lignes IA sont permises, séparés par `,` (`ArmyAssault` 1, `ArmyBattlefield` 2, `ArmyConquest` 3, `ArmyDeathmatch` 4, `ArmySiege` 5, … `Linebattle` 22). Vide = tous les modes, avec un `[CMD-WARN]` au démarrage si `lignesia` est vrai (« modes non vérifiés »). |

---

## 10. Commandes admin

Il faut d'abord être connecté en admin : `rc login <mot de passe>` dans la console admin du jeu. Puis, au choix :
- dans le chat : `!cmd <sous-commande>` ;
- dans la console admin : `rc cmd <sous-commande>`.

Réponse en message privé. Un joueur non connecté en admin reçoit « Commande réservée aux admins du serveur. »
Les changements durent **jusqu'au redémarrage** du serveur (le serverconfig n'est pas modifié).

| Commande | Effet |
|---|---|
| `!cmd` ou `!cmd etat` (`état`) | État : actif ou non, nombre de lignes et de lignes sans officier, bots / plafond, joueurs, plafond par officier, files d'attente, charge. |
| `!cmd config` | Tous les réglages en vigueur. |
| `!cmd on` | Active les lignes de bots (et renvoie les réglages de base des bots au jeu). |
| `!cmd off` | Désactive les lignes et supprime tous les bots du mod. |
| `!cmd max <0 à 500>` | Plafond global (remplace `maxbots`) ; au-delà, les bots sont retirés progressivement. |
| `!cmd maxofficier <1 à 100>` | Plafond par officier (remplace `maxperofficer`). |
| `!cmd quota <id\|nom> 0` / `!cmd quota reset` | Remet à zéro le quota par manche d'un joueur, ou de tous. |
| `!cmd vider` | Supprime tous les bots du mod (le mod reste actif). |
| `!cmd debug [on\|off]` | Diagnostic : toutes les 2 s, les compteurs de la manche (détours, renoncements, bots tombés replacés), puis une ligne `[CMD]` par bot (tâche, place visée et position réelle en x, z et hauteur y, distance, cap, état de l'arme, détours). À couper après l'essai. |
| `!cmd ia lever [attaquants\|defenseurs] [taille] [classe] [préfixe]` | Ligne IA **forcée**, tout de suite, dans le camp opposé à l'admin (ou le camp indiqué) : hors règle « camp sans joueur », `iadelai`, `iaattente`, `iamodes` et même si `lignesia` est faux, mais dans les plafonds (taille réduite aux places libres, refus sous 4). Taille par défaut `iataille`, classe `iaclasse` (classe de ligne). Les lignes forcées ne se retirent pas quand un joueur rejoint leur camp ni sur `!cmd ia off` ; elles finissent normalement (mort, déroute, fin de manche). |
| `!cmd ia retirer` | Retire toutes les lignes IA, forcées comprises (bots retirés par kick, 10 par seconde). |
| `!cmd ia on\|off\|etat` | Active ou désactive les lignes IA (off : elles se retirent), ou affiche leur état. |

Les réponses longues (`etat`, `config`) arrivent en plusieurs messages privés.

---

## 11. Exemple complet de serverconfig

Toutes les valeurs ci-dessous sont les **défauts** : seules les lignes qui changent quelque chose sont utiles.

```
load_mod_server_only <ID>
# Général
mod_variable CMD:actif:true
mod_variable CMD:maxbots:60
mod_variable CMD:maxperofficer:15
mod_variable CMD:kickdead:false
mod_variable CMD:spawninterval:1
mod_variable CMD:spawnlot:15
mod_variable CMD:dedupwindow:1
mod_variable CMD:disperseseconds:8
mod_variable CMD:tuerdisperses:false
mod_variable CMD:pauselevee:30
mod_variable CMD:carnet:true
mod_variable CMD:gestes:true
# Levée
mod_variable CMD:classes:ArmyLineInfantry,Guard,Grenadier,LightInfantry,Rifleman
mod_variable CMD:classe:ArmyLineInfantry
mod_variable CMD:aux:true
mod_variable CMD:auxmin:8
mod_variable CMD:drummin:20
mod_variable CMD:lignedefaut:12
# Formation
mod_variable CMD:espacement:0
mod_variable CMD:distancerangs:1.2
mod_variable CMD:rangdouble:true
mod_variable CMD:colonnes:2
mod_variable CMD:nomsaleatoires:true
mod_variable CMD:baionnettedepart:true
mod_variable CMD:gestesuivre:aucun
mod_variable CMD:musique:toujours
mod_variable CMD:musiquerelance:0
mod_variable CMD:musiquemorceaux:40
mod_variable CMD:viseehauteur:true
mod_variable CMD:viseearc:15
mod_variable CMD:viseeportee:100
mod_variable CMD:precision:2
# Ordres
mod_variable CMD:retraitem:20
# Lot A : succession
mod_variable CMD:succession:true
mod_variable CMD:successionmin:1
mod_variable CMD:successiondelai:60
mod_variable CMD:successionrecul:15
mod_variable CMD:reprendrerayon:10
# Lot A : moral
mod_variable CMD:moral:true
mod_variable CMD:moralbas:40
mod_variable CMD:moralrecul:20
mod_variable CMD:moralreculm:15
mod_variable CMD:moralperte:80
mod_variable CMD:moralofficier:30
mod_variable CMD:moralfeu:1
mod_variable CMD:moralregen:1
mod_variable CMD:moralcalme:10
mod_variable CMD:moralrallie:25
mod_variable CMD:moralrallierecharge:60
mod_variable CMD:rallierayon:25
# Lot A : renforts
mod_variable CMD:renforts:true
mod_variable CMD:renfortsnombre:5
mod_variable CMD:renfortsdelai:90
mod_variable CMD:renfortsdistance:30
# Lot A : remplissage
mod_variable CMD:fillmax:60
mod_variable CMD:fillmin:10
mod_variable CMD:fillfull:40
mod_variable CMD:fillmarge:5
mod_variable CMD:fillintervalle:10
# Lot B : uniformes (skin sans défaut, exemple)
mod_variable CMD:skinlibre:false
mod_variable CMD:skin:British:Guard:2
# Lot B : carré
mod_variable CMD:carre:true
mod_variable CMD:carredeuxrangs:32
mod_variable CMD:carreportee:40
mod_variable CMD:carreporteecavalerie:60
# Lot B : charge du serveur
mod_variable CMD:charge:true
mod_variable CMD:chargeseuil:0
mod_variable CMD:chargemin:10
mod_variable CMD:chargepas:5
mod_variable CMD:chargeintervalle:5
# Lot C : lignes IA
mod_variable CMD:lignesia:false
mod_variable CMD:ianombre:1
mod_variable CMD:iaparjoueurs:0
mod_variable CMD:iataille:15
mod_variable CMD:iaclasse:ArmyLineInfantry
mod_variable CMD:iadelai:30
mod_variable CMD:iaattente:60
mod_variable CMD:iaportee:60
mod_variable CMD:iacharge:20
mod_variable CMD:iabloque:10
# iamodes : vide par défaut (tous les modes) ; pour limiter, par exemple :
mod_variable CMD:iamodes:1,2,3
```

Les commentaires `#` sont sur leur propre ligne, jamais dans une valeur.

## Cavalerie (0.4.0)
Un joueur Hussar ou Dragoon en vie lève un escadron de 8 cavaliers de sa classe avec `!ligne` (cheval fourni par le jeu).
Ordres : `!suivre` (colonne à deux de front), `!former` (ligne d'un rang, 3 m entre chevaux, 8 m devant l'officier), `!rangs`, ordre « Charge » du jeu (galop et coups de sabre au passage), `!pas`, `!renforts`, `!renvoyer`.
Pas d'auxiliaires ; `!carre`, `!baionnette`, `!accroupi` sont refusés. Les sections d'apparition doivent permettre Hussar / Dragoon.

## Règlement et annonces de manche

| Clé | Valeur | Défaut | Effet |
|---|---|---|---|
| `CMD:regle1` … `CMD:regle8` | texte (`_` = espace) | 4 règles courtes en français, 5 à 8 vides | Règlement affiché en privé par `!regles` ; une règle vide n'est pas affichée. |
| `CMD:rappelregles` | `on` / `off` | `on` | Ajoute « Règlement : !regles » à l'annonce de début de manche. |

Annonces publiques : début de manche (« Manche : <carte>, <attaquant> contre <défenseur>. »), « Il reste 5 minutes. »,
puis à la victoire un récapitulatif par camp (lignes levées, bots perdus, lignes en déroute), oublié à la manche suivante.
Commandes joueurs : `!regles` et `!aide` (aide selon la classe : officier d'infanterie, cavalier, autres).

```
mod_variable CMD:regle1:Pas_de_tir_allié
mod_variable CMD:regle5:
mod_variable CMD:rappelregles:off

## Règles de levée et équilibre des camps
Les joueurs s'équilibrent en choisissant leur camp ; le mod attend avant d'ouvrir les levées, puis compense un écart de joueurs
en grossissant les lignes du camp le moins nombreux. Lignes des joueurs seulement (les lignes IA ne sont pas concernées).

| Clé | Défaut | Effet |
|---|---|---|
| `levee_attente` | 60 | Secondes de manche avant les levées (ex. 90 = 16:30 sur une manche de 18:00). Avant l'ouverture, `!ligne` et `!skirm` **inscrivent** l'officier (« Inscrit : … sera levée à l'ouverture ») ; à l'ouverture, seules les lignes inscrites sont levées, sans autre commande. Après l'ouverture, `!ligne` et `!skirm` lèvent tout de suite. L'inscription n'est servie que si le joueur est encore officier (ou cavalier) ; mort à l'ouverture, elle est servie à sa réapparition. La levée vocale et `!renforts` répondent « Levées dans N s ». 0 = levées dès le début. |
| `levee_distance` | 0 | Refus de levée et de renforts si un ennemi vivant est à moins de N m de l'officier. 0 = désactivé. |
| `levee_fin` | 0 | Refus quand le temps restant de la manche est connu et inférieur à N s. 0 = désactivé. |
| `charge_delai` | 0 | Délai minimal (s) entre deux charges d'une ligne de joueur. 0 = désactivé. |
| `bonus_max` | 2 | Facteur maximal de l'équilibre : joueurs du camp adverse le plus nombreux ÷ joueurs du camp de l'officier (humains, hors bots), borné entre 1 et cette valeur. Multiplie le plafond par officier, le quota et la taille par défaut de `!ligne`, toujours sous le plafond du serveur et 100 au plus. 1 = désactivé. Aucun bot n'est retiré si l'écart se réduit. |

```
mod_variable CMD:levee_attente:60
mod_variable CMD:levee_distance:40
mod_variable CMD:levee_fin:60
mod_variable CMD:charge_delai:20
mod_variable CMD:bonus_max:2
## Sanctions et Automod (lot 3, lot A)
Tout est désactivé par défaut, sauf l'échelle de sanctions (qui ne sert que si une infraction est activée).
Infractions comptées par joueur humain pour la manche seulement (remises à zéro à chaque manche) ; admins exemptés ; tout est journalisé (`[CMD]`).

| Clé | Défaut | Effet |
|---|---|---|
| `sanctions` | `avertir,public,slay` | Échelle : n-ième infraction → n-ième action, puis la dernière se répète. Actions : `avertir` (message privé), `public` (annonce), `renvoi` (ligne renvoyée, levées interdites pour la manche), `slay`, `kick`. |
| `tir_allie` | `false` | Tuer un allié humain ou un bot d'une autre ligne du même camp = infraction. |
| `tue_ses_bots` | `0` | Au-delà de N bots de sa propre ligne tués par l'officier = infraction (0 = désactivé). |
| `fol` | `false` | Tir près d'une ligne : un joueur ne peut tirer qu'à moins de `fol_rayon` m d'un bot vivant d'une ligne de bots de son camp (la sienne ou une autre) ; sinon infraction. Canonniers et cavaliers exemptés ; camp sans aucune ligne de bots : pas de contrôle (z78 ; remplace l'ancienne règle des voisins). |
| `fol_rayon` | `5` | Rayon en mètres (0,5 à 50), mesuré au sol. |
| `fic` | `false` | Tir en mêlée (FIC) : quand un bot d'une ligne porte des coups (charge ou défense), l'officier et les joueurs du camp à moins de `fol_rayon` m de ses bots ne peuvent plus tirer (gifle `fol_gifle` + échelle `sanctions`), et les ordres de tir de la ligne sont refusés ; libre dès que plus personne de la ligne ne se bat. Canonniers exemptés (z105). |
| `tir_empeche` | `true` | Tir empêché : un joueur qui épaule alors que le FOL, le FIC ou la charge générale le lui interdit reçoit une gifle de 1 dégât qui interrompt sa visée avant le coup, avec un message privé (z108 ; avant : arme rangée, qui bloquait le personnage). Les coups partis quand même restent sanctionnés (gifle, échelle). Admins exemptés (z106). |
| `fol_gifle` | `10` | Dégâts de la gifle admin donnée à chaque tir hors ligne (0 à 100 ; 0 = pas de gifle), en plus de l'échelle `sanctions` : le joueur est interrompu dès le premier tir (z102). Admins exemptés. |
| `charge_generale_temps` | `0` | Charge générale à cet instant de la manche (s) ; le compte à rebours commence `charge_generale_delai` s avant. 0 = jamais. |
| `charge_generale_pourcent` | `0` | Charge générale quand la part d'humains vivants d'un camp passe sous ce pourcentage (camp de 2 humains au moins). 0 = jamais. |
| `charge_generale_pourcent_debut` | `300` | Pas de déclenchement au pourcentage avant ce temps de manche (s) : en début de manche, les joueurs à l'écran d'apparition comptent comme morts (z104). |
| `charge_generale_min` | `10` | Humains en jeu nécessaires au déclenchement par pourcentage. |
| `charge_generale_delai` | `30` | Compte à rebours annoncé (s). |
| `cavalerie_ratio` | `5` | Un cavalier joueur (Hussar, Dragoon) pour N joueurs de son camp, au moins 1. Au-delà, le joueur est tué à l'apparition et invité à changer de classe (admins exemptés). 0 = pas de limite. |
| `cavalerie_taille` | `8` | Cavaliers bots d'un escadron (Hussard, Dragon). Borné par `maxperofficer`. |
| `cavalerie_quota` | `-1` | Bots cumulés par cavalier joueur et par manche. -1 = `quotaofficier` ; 0 = pas de quota. |
| `cavalerie_charge_debut` | `60` | Pas de charge de cavalerie bot avant ce temps de manche (s). |
| `cavalerie_engage` | `15` | Charge automatique : l'officier d'un escadron arrivé à cette distance (m) d'une ligne ennemie (bot ou officier) lance la charge sur elle. 0 = désactivé. Officier tué en pleine charge : l'escadron finit la charge (z104). |
| `levee_manuelle` | -1 | Secondes de manche à partir desquelles `!ligne` est permis, avant la levée automatique de `levee_attente` (ex. 90 = 16:30 sur une manche de 18:00). Annonce publique à l'ouverture. -1 = comme `levee_attente`. |
| `levee_auto` | `false` | Levée automatique (désactivée par défaut : les officiers tapent `!ligne` ou `!skirm`). Si `true` : 2 s après l'apparition d'un officier d'infanterie (ligne de `levee_auto_taille` hommes de la classe par défaut) ou d'un Hussar/Dragoon (escadron de 8), s'il n'a pas déjà une ligne ; à l'ouverture des levées (`levee_attente`), tout officier sans ligne reçoit ses hommes. Les plafonds, quotas et refus habituels s'appliquent. |
| `tirailleurs_nombre` | `9` | Tirailleurs levés par `!skirm` (infanterie légère, sinon carabiniers si la faction n'en a pas), sans porte-drapeau, tambour ni médecin. Ligne ordinaire : l'officier la place avec les ordres habituels (former, suivre, tir) ; elle se forme sur un rang en ordre dispersé : écart d'un à deux hommes entre voisins et décalage avant/arrière d'un demi-pas à un pas, tirés au hasard à chaque ordre de formation ; chaque tirailleur s'accroupit dès qu'il est à sa place et se relève pour marcher. Mêmes plafonds, quotas et délais que `!ligne`. |
| `carre_auto` | `false` | Carré automatique activé par défaut pour les officiers joueurs (chacun le change avec `!carreauto on|off`, EN `!autosquare`). Une charge de cavalerie ennemie (au moins 3 cavaliers à moins de 25 m les uns des autres, à plus de 5 m/s vers la ligne) arrivant à moins de `carre_auto_distance` m fait former le carré de `!carre`. Retour à la formation précédente (ligne, suivi, colonne) quand plus aucun cavalier ennemi n'est à moins de 80 m depuis 10 s, sauf si l'officier a donné un autre ordre entre-temps. Jamais en mêlée, en déroute (moral nul), en dispersion, pour les tirailleurs `!skirm`, la cavalerie ou les servants. Toujours actif pour les lignes IA. Détection toutes les 0,5 s. |
| `carre_auto_distance` | `60` | Distance (m, 10 à 200) de la charge de cavalerie qui déclenche le carré automatique. |
| `levee_auto_taille` | `15` | Taille d'une ligne d'infanterie : `!ligne` sans nombre et levée automatique. Bornée par le plafond par officier (`maxperofficer`), qui ne change pas. |

Pendant la charge générale, les lignes des joueurs passent en mêlée sans quitter les ordres de leur officier : baïonnette au canon,
ordres de tir refusés, cavaliers bots et joueurs à pied (`dismountVehicle`). Les lignes IA chargent. Une charge de cavalerie bot
refuse un fantassin bot baïonnette au canon tourné vers elle à moins de 12 m, sauf au grand galop.
| `arty_debut` | `0` | Artillerie interdite (`set allowArtyFiring false`) 3 s après le début de manche, puis permise à cet instant (s) avec annonce. 0 = le mod n’y touche pas. Sans effet en manche navale (z109). |
| `arty_contre_arty` | `0` | Cannoneer tué par un Cannoneer adverse avant cet instant (s) = infraction. Sans effet en manche navale (z109). |
| `annonce1` … `annonce10` | — | Annonce publique `<secondes>:<texte>` à cet instant de la manche (`off` pour retirer). |

Charge générale : toutes les lignes de bots chargent, artillerie interdite, chevaux plafonnés (`vehiclesManager forceCappedSpeed true` + `cappedSpeed 2`, rendus à la manche suivante), cavaliers bots au petit galop au plus, tir au pistolet = infraction.

Pour éviter les doublons avec l'Automod du jeu, désactiver dans la config serveur (bloc `#Automod`) : `fol_enabled false` (et `fol_radius`/`fol_class` inutiles), `all_charge_auto_trigger_mode none` (et `all_charge_block_pistol_fire`, `all_charge_slow_cavalry`, `all_charge_block_artillery_fire`, `all_charge_time_trigger`, `all_charge_percent_players_trigger`, `all_charge_percent_trigger_min_players_needed`, `all_charge_trigger_delay` à retirer), `arty_firing_start_time 0`, `arty_on_arty_start_time 0`.

Exemple :
```
mod_variable CMD:sanctions:avertir,public,renvoi,slay
mod_variable CMD:tir_allie:true
mod_variable CMD:tue_ses_bots:3
mod_variable CMD:fol:true
mod_variable CMD:charge_generale_temps:360
mod_variable CMD:charge_generale_pourcent:25
mod_variable CMD:arty_debut:240
mod_variable CMD:arty_contre_arty:600
mod_variable CMD:annonce1:60:Rappel : tir en ligne obligatoire.
```

## Porte-drapeau et fin de manche (z53)
| Clé | Défaut | Effet |
| --- | --- | --- |
| `drapeau_rayon` (`flag_radius`) | 30 | L'officier ranimé ou réapparu est placé au hasard à moins de N m du porte-drapeau de sa ligne. |
| `drapeau_alerte` (`flag_warn`) | 35 | Au-delà de N m de son porte-drapeau, l'officier est averti en privé. 0 = pas d'avertissement. |
| `drapeau_limite` (`flag_limit`) | 40 | Officier mort à plus de N m de son porte-drapeau : pas de revive ni d'apparition auprès du drapeau. |

Fin de manche : après `fin_joueurs` (par défaut l'heure de la charge générale), un camp qui avait des joueurs et n'en a plus
aucun de vivant perd ses bots ; si le jeu n'a pas conclu 4 s plus tard, le mod termine la manche
(`set roundEndFactionWin <camp adverse>`). `maxbots` accepte jusqu'à 1000.

```
mod_variable CMD:drapeau_rayon:30
mod_variable CMD:drapeau_alerte:35
mod_variable CMD:drapeau_limite:40
```

## Carnet de l'officier (z116)
| Clé | Défaut | Effet |
| --- | --- | --- |
| `carnet` (`officer_notebook`) | `true` (z118) | Envoie à chaque officier humain l'état de sa ligne (effectif, pertes, armes, mode, moral), affiché par la partie immersion du mod ([IMMERSION.md](IMMERSION.md)). Sans le mod chez le joueur, rien ne se voit. Pas pour les servants de pièce ni les équipages. |

Envoi par `serverAdmin quietPrivateMessage` : seulement quand l'état change, au plus une fois par seconde et par officier, avec un
rappel toutes les 5 s. Cette commande n'écrit rien dans `logs_adminactions`, ni au chat, ni au webhook Discord.

Format (version 1), champs entiers séparés par `;` :
`CMDIMM|carnet;1;<vivants>;<pertes>;<chargés>;<rechargent>;<mode>;<feu à volonté 0/1>;<moral>`, puis `CMDIMM|carnet;1;fin` quand
l'officier n'a plus de ligne.
- Effectif levé = vivants + pertes (hommes tombés depuis la création de la ligne).
- `chargés`, `rechargent` : soldats de ligne, tels que le mod les pilote (pas lu dans le jeu) ; -1 pour la cavalerie.
- `mode` : `LineMode` (0 en ligne, 1 en marche, 2 colonne, 3 suit l'officier, 4 halte, 5 charge, 6 dispersion, 7 carré).
- `moral` : 0 à 100 par pas de 5, -1 si `moral` est désactivé.
- Des champs peuvent être ajoutés à la fin sans changer la version ; le client les ignore.

Vérification du format : `dotnet run --project tests/carnet`.

```
mod_variable CMD:carnet:false
```

## Gestes des bots (z117)
| Clé | Défaut | Effet |
| --- | --- | --- |
| `gestes` (`bot_gestures`) | `true` | Gestes du jeu sur les soldats de ligne, visibles par tous les joueurs (console comprise), sans mod client. |

- **Au repos** (en ligne ou derrière l'officier, arrêtés, chargés, aucun ennemi à moins de 100 m, pas touchés depuis 20 s) : salut au
  mousquet, scruter l'horizon, montrer du doigt, saluer de la main. Environ un geste par homme et par minute, 3 à la fois par ligne.
- **Sous le feu** : un homme touché ou tué fait baisser ses voisins à moins de 4 m, 1 à 2 s (4 au plus, toutes les 3 s). Moral bas et mort :
  parfois à genoux en prière, ou recroquevillé.
- **Ligne ennemie en déroute** à moins de 100 m : la moitié des hommes acclame.
- Tout ordre, tir, recharge ou déplacement coupe le geste. Pas pour la cavalerie, les servants, les équipages, ni en carré ou en charge.
- Le jeu cache le mousquet pendant ces gestes, sauf le salut et l'acclamation. Boire le thé et siffler demandent un objet en main, et Panic
  et les danses ne s'affichent que si le serveur active `AllowPreviewAnimations` : ils ne sont pas utilisés.

```
mod_variable CMD:gestes:false
```

## Mode naval
Équipages de bots sur les navires. Réservé à l'instance navale : laisser `naval` à `false` partout ailleurs.

| Clé | Défaut | Effet |
| --- | --- | --- |
| `naval` | `auto` | Mode naval (équipages de bots sur les navires ; FOL et charge générale suspendus). `auto` : détecté à chaque manche d après le mode de jeu (NavalAssault, NavalBattlefield), ce qui permet de mêler manches terrestres et navales sur une instance ; `true` / `false` le forcent (z103). |
| `naval_portee` | 600 (50 à 1500) | Portée de tir des canons de navire (m). |
| `naval_arc` | 30 (5 à 60) | Demi-arc de tir horizontal des canons (°). |
| `naval_hausse` | 2 (0 à 10) | Hausse des canonniers bots, en degrés par 100 m de distance à la cible. À régler en jeu : boulets courts → augmenter, longs → baisser. |
| `naval_dispersion` | 2 (0 à 10) | Erreur de visée des canonniers bots : à chaque tir, le point d'impact est tiré au hasard dans un cercle autour de la cible, de rayon distance × tan(cette valeur en °) (2 ≈ 11 m à 300 m). 0 = tir parfait. |
| `naval_canonniers_max` | 60 (1 à 60) | Canonniers bots maximum par navire (un par canon en dessous ; frégate 50 canons = 50). Moins de canonniers que de canons : ils servent le bord choisi par le capitaine et changent de bord avec lui. |
| `naval_navires` | 5 (0 à 20) | Navires minimum sur l'eau en mode naval : le mod complète ceux de la carte (type au hasard, camp qui en a le moins). 0 = rien. |
| `naval_navires_delai` | 30 (s) | Après un naufrage, délai avant qu'un nouveau navire apparaisse dans ce camp. |
| `naval_navires_types` | tous (sauf 1914) | Types tirés au hasard, séparés par des virgules : Schooner8Gun, Schooner2Gun, Corvette8Gun, Brigsloop13Gun, Frigate50Gun, Gunboat, Rocketboat, Rowboat, SchoonerLanding. |
| `naval_reparateurs` | 2 (0 à 4) | Réparateurs par navire. |
| `naval_reparateurs_fregate` | 5 (0 à 8) | Réparateurs d'un navire de 30 canons et plus (frégate), à la place de naval_reparateurs. |
| `naval_remplacement` | 5 (0 à 120) | Délai avant remplacement d'un membre d'équipage mort (s). |

Prérequis de l'instance, dans les lignes « extra » de la rotation : `festive_season_override None` (pas de saison festive : sinon boulets de Noël)
et `order_cooldown_override <CaptainOrder> 2` (ordres de capitaine rapides).

```
mod_variable CMD:naval:true
mod_variable CMD:naval_portee:600
mod_variable CMD:naval_arc:30
mod_variable CMD:naval_hausse:2
mod_variable CMD:naval_dispersion:2
mod_variable CMD:naval_navires:5
mod_variable CMD:naval_navires_delai:30
mod_variable CMD:naval_reparateurs:2
mod_variable CMD:naval_reparateurs_fregate:5
mod_variable CMD:naval_remplacement:5
```
