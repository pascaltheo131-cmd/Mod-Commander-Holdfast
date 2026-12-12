# Immersion (z119 ; la z118 bloque le serveur au chargement)

Visuel chez les joueurs **PC** qui ont le mod, dans le même mod que Commander (avant z118 : mod séparé « Commander Immersion »). Les
consoles et les joueurs sans le mod jouent normalement, sans ces effets.

## Charger
```
mods_installed <ID>            # à la place de mods_installed_server_only, pas en plus
load_mod_server_only <ID>      # dans chaque rotation, comme avant
load_mod_client_only <ID>      # dans chaque rotation
```
- Sans `mods_installed`, le jeu des joueurs ignore `load_mod_client_only`.
- Un joueur PC qui n'a pas le mod, ou une version plus ancienne, voit la fenêtre « mods manquants » du jeu en entrant.
- Sans les deux nouvelles lignes, rien ne change : le mod reste côté serveur seulement.

## En jeu
**F11** coupe ou rallume tout le visuel, **F9** replie le carnet (choix gardés).

## Carnet de l'officier (`CarnetFeature`)
En haut à droite de l'écran : effectif vivant / levé, pertes, armes chargées, formation, feu à volonté, moral. Réglage `CMD:carnet`, format des
messages : [CONFIG.md](CONFIG.md), « Carnet de l'officier ». Il disparaît sans ligne, ou après 8 s sans nouvelles du serveur.

# Terrain et uniformes

Tout est local au client : aucun réseau, aucun asset, textures et shako générés en code.

| Réglage serveur | Effet |
|---|---|
| `mod_variable CMDIMM:terrain:false` | ni cratères, ni fusils, ni shakos au sol |
| `mod_variable CMDIMM:uniformes:false` | uniformes toujours propres |

## Cratères (`TerrainFeature`, `ImpactWatcher`, `Craters`)

- **Position de l'impact.** Aucun événement ne la donne aux mods. Le jeu pose ses gerbes de terre et ses explosions au point exact,
  avec des objets pris dans deux réserves nommées : `Impacts Pool` et `Explosion Particle Effects Pool`
  (`ClientPhysicsProjectileObject._FixedUpdate`, `ExplosionEffectsRepository.cs:104`). On regarde ces objets s'allumer, 10 fois par seconde.
- **Tri par nom** (`ImpactRules.KindOf`) : terre et sable 1,5 m, explosion 3,2 m, baril, mortier et obusier 5 m. Pierre, bois, métal,
  eau, fumigènes et balles de fusil ne marquent pas le sol. Explosion à plus de 2,5 m du sol : rien.
- **Rendu** : decals URP (`Shader Graphs/Decal`), 150 au plus, visibles à 150 m, le plus ancien est resservi. Les soldats ne sont pas
  touchés : le jeu les exclut des decals (`ClientModelRenderer`, `renderingLayerMask = 2`).
- **Repli** si le jeu renomme ses réserves : cratère aux pieds des hommes blessés par boulet ou explosion. Un tir sans victime ne marque
  alors rien.
- Le sol n'est pas creusé : c'est une image avec relief d'éclairage.

## Objets au sol (`FallenGear`)

- À la mort, on retient le maillage de l'arme tenue (pack de skins compris). Le fusil et un shako ne sont posés que **quand le jeu retire
  le corps** : tant qu'il est là, il porte encore sa coiffure. Le délai dépend donc de l'option graphique du joueur sur les corps.
- 160 objets au plus, sans ombre portée, masqués au loin. Terrain et décor fixe seulement : ni pont de navire, ni eau.
- Shako : ligne, carabinier, léger, grenadier, musicien, sergent ; pas les corsaires ni la guerre d'indépendance. Il est générique, sans
  rapport avec la coiffure réelle du mort.
- Rien pour les noyés, les morts par commande d'administration (slay), les délais dépassés et les changements de manche.

## Uniformes (`UniformsFeature`, `Grime`)

- Terre : temps passé (plafonnée à 60 %, atteints en 9 minutes) et impacts proches. Poudre : 25 tirs pour le maximum. Remise à neuf à
  chaque apparition.
- Teinte posée par `MaterialPropertyBlock` sur `_Tint` (`HoldfastBetterLit`) ou `_BaseColor` (`HoldfastURPLit`, URP Lit des packs). Aucun
  matériau n'est modifié. Shader inconnu ou matériaux de couleurs différentes sur un même rendu : on n'y touche pas.
- **Coût** : un rendu avec un bloc sort du SRP Batcher. La teinte n'est posée qu'à moins de 70 m de la caméra, 8 hommes par image, et
  seulement quand un palier est franchi. Un homme sali garde son bloc en s'éloignant, jusqu'à sa mort.
- Teinte de tout l'uniforme : pas de boue limitée aux bottes, il faudrait un shader, donc un asset. La tête est moins salie, car visage et
  coiffure partagent le même matériau.

## Retrouver le modèle d'un soldat (`SoldierModel`)

L'objet de `OnPlayerSpawned` ne contient pas le modèle : `PlayerActorInitializer.cs:130-132` l'en détache. Il reste dans le champ public
`smoothedTransform`. `JsonUtility.ToJson` puis `FromJson` vers une classe à nous, au champ du même nom, rend la référence exacte dès
l'apparition, sans Reflection.

## Écarté : herbe foulée

L'herbe du jeu est dessinée par des outils tiers (Vegetation Engine, GPU Instancer) : il faudrait leurs shaders et leurs composants.

## Vérifier

- `dotnet run --project tests/terrain` et `tests/carnet` : règles pures et format du carnet.
- `dotnet run --project tests/chargement` : **à lancer avant chaque export** ; crée les classes du mod comme uMod. Un champ statique initialisé dans `CommanderMod` ou `ImmersionMod` bloque le serveur au chargement (z118).

À voir en jeu :

1. Boulet dans la terre, obus, baril : un cratère au bon endroit, posé à plat, aucun sur la pierre ou un navire.
2. Aucun avertissement `[CMDIMM]` dans le journal du joueur (modèle ou shader introuvable).
3. Après la disparition d'un corps : fusil à plat et non debout, à la bonne taille, shako à côté.
4. Après 20 tirs : uniforme assombri ; propre à la réapparition, et sur les bots suivants. Teinte correcte avec un pack d'uniformes.
5. Images par seconde avec plusieurs centaines de bots, mod allumé puis coupé (F11).
6. F11 : tout disparaît. Changement de carte : rien ne reste.
