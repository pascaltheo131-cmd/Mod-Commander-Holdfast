# Abordage naval des bots — design (2026-12-06)

## Intention
Les équipages bots du mode naval (goélettes) doivent pouvoir monter à l'abordage au signal du capitaine humain,
défendre leur pont au corps à corps et au tir, et suivre leur capitaine s'il prend la barre d'un navire capturé.
Le but : un abordage jouable à deux joueurs humains (capitaines) avec des équipages bots crédibles.

## Objectifs
- Ordre « Abordage » (22) du capitaine : **tout l'équipage bot** quitte canons, réparations et musique, passe sur le
  navire ennemi le plus proche et combat.
- **Aucun remplaçant** n'apparaît sur le navire du capitaine pendant l'abordage (les morts ne reviennent pas : c'est
  ce qui rend la prise possible côté jeu).
- **Défense** : un ennemi sur notre pont (joueur ou bot) est combattu par les bots proches, au corps à corps ;
  au tir s'ils ont une arme à feu chargée et pas d'ennemi au contact. Abordage en cours ou non.
- **L'équipage suit le capitaine** : s'il prend la barre d'un autre navire (le navire capturé), l'équipage y est
  rattaché et téléporté ; s'il revient à la barre de son navire, l'équipage revient.

## Non-objectifs
- Pas d'abordage décidé par les bots eux-mêmes (toujours l'ordre du capitaine).
- Pas de frégates (non prises en charge par le mode naval aujourd'hui).
- Pas de nouvelle commande de chat ni de réglage autre que ceux listés plus bas.

## Anti-objectifs (échec même si « ça marche »)
- Des bots qui tombent à l'eau en traversant ou en combattant.
- Des remplaçants qui apparaissent pendant l'abordage.
- Des bots qui frappent ou tirent sur leur propre camp.

## Ce que fait le jeu (code décompilé)
- L'ordre CaptainBoardingAction donne un buff temporaire (durée = données du jeu) à tous les joueurs à bord du navire
  du capitaine : dégâts de mêlée augmentés sur un navire ennemi, réduits en défense sur le leur.
- L'ordre s'arrête : durée écoulée, capitaine mort / parti, ou navire changé de camp (nettoyage des ordres du navire).
  Le mod reçoit cette fin par `OnOfficerOrderStop` (vide aujourd'hui).
- Prise du navire : si les assaillants à bord sont plus nombreux que les défenseurs pendant `stealTime`, le navire
  change de camp (ou est coulé si `SinkShipsOnCapture`) ; le joueur à la barre en est éjecté. Impossible si
  `AllowShipStealing` est faux ou si le navire est sous protection d'apparition.

## Approches considérées
- A. Tâches terrestres telles quelles (charge, défense) : peu de code, mais le détour jette les bots à l'eau et rien
  ne fait passer d'un navire à l'autre.
- **B. Tâches navales dédiées réutilisant les briques terrestres (choisie par l'utilisateur)** : traversée par
  téléportation quand les navires sont bord à bord, combat limité au pont, retour au poste.
- C. Laisser marcher les bots d'une coque à l'autre : fidèle mais fragile, chute à l'eau dès que les coques s'écartent.

## Comportement (B)
1. **Début** : ordre 22 reçu de la barre (`OnOfficerOrderStart`, même chemin que 19/20/29/30) → `Ship.Boarding = true`,
   cible = navire ennemi le plus proche. Les canonniers quittent leur pièce (« quitter », gardent leur boulet), les
   réparateurs cessent de frapper, le musicien suit.
2. **Traversée** : tant que la cible est à moins de `naval_abordage_distance` m (centre à centre ; défaut proposé 25),
   chaque bot est téléporté sur un point du pont ennemi (postes du navire cible : canons, barre, réparation),
   réparti pour ne pas tous tomber au même endroit. Trop loin : les bots attendent sur leur pont, armes en main.
3. **Combat** : chaque bot vise l'ennemi vivant le plus proche **à bord du même navire** (rayon du pont 30 m, comme
   `ShipOfPlayer`) ; au contact (≤ 2 m) boucle de frappes du jeu (`MeleeStrikeRandom`, comme `ChargeTask`) ; sinon,
   arme à feu chargée et ennemi visible → tir (briques `AimTask`/`FireTask`) ; sinon marche vers lui. Jamais de détour.
4. **Fin** : `OnOfficerOrderStop` pour l'ordre 22 du capitaine, ou cible coulée / passée dans notre camp. Les bots
   restent où est leur capitaine : rattachés au navire dont il tient (ou reprend) la barre, retour aux postes de ce
   navire. Remplaçants à nouveau permis.
5. **Défense** (hors et pendant abordage, sans aucun ordre) : dès qu'un ennemi — même un joueur seul — est à bord de
   notre navire, les bots à moins de `naval_defense_rayon` m de lui (défaut : tout le pont) quittent leur poste pour le
   combattre (règle 3), répartis sur les ennemis présents, puis reprennent leur tâche quand il n'y a plus d'ennemi à
   bord. Vu en jeu : un joueur ennemi seul abordait sans aucune réaction des bots.
6. **Suivre le capitaine** : quand le capitaine humain prend la barre d'un navire (interaction objet barre), si ce
   n'est pas le navire de son équipage, l'équipage est rattaché à ce navire (canons/réparation re-liés) et téléporté
   à ses postes. Même chose dans l'autre sens.
7. **Sauvetage** : la règle « à plus de 30 m du navire → replacé » vise le navire actuel de l'équipage ; suspendue
   pour les bots en traversée/combat sur le navire ennemi.

## Tous les navires du jeu (demande ajoutée)
Aujourd'hui seule la goélette (ShipType 2) a un équipage : ses 8 ids de canons sont écrits en dur (sondage z79), les
autres types annoncent « 0 canons attendus » (frégate 50 canons type 7 : 50 postes, 3 réparation, barre ; canonnière
type 5 : 1 canon, 1 réparation, pas de barre).
- **Découverte générique des canons** : à l'apparition du navire, chaque enfant de « Cannons » porte un composant
  d'objet interactif du jeu dont `ItemIndex` est l'id utilisé par les commandes (`interactableObject …`,
  ServerGlobalInteractableObjectManager). Lu par réflexion (le mod ne référence pas HoldfastGame, comme Battery le fait
  par nom de composant). Plus de liste par type ; la goélette doit retrouver ses 8 ids actuels (contrôle).
- **Bord choisi par le capitaine** (avant la frégate) : le jeu retient le bord que le capitaine regarde quand il donne
  « Chargez », « Feu » ou « Feu à volonté » (`ShipCommon.ActiveShipGunsOrderSide`) ; seuls les canons de ce bord tirent.
- **Taille d'équipage** : canonniers = min(canons, `naval_canonniers_max`, défaut 25) ; ils servent les canons du bord
  choisi et changent de bord quand le capitaine en change (sans bord choisi : répartis sur les deux) ; réparateurs = min(points de réparation, `naval_reparateurs`) ; 1 musicien.
  Le plafond de bots du serveur et les limites d'apparition par navire (ships_spawn_detail) restent la borne réelle.
- **Navire sans barre** (canonnière) : équipage créé à l'apparition du capitaine comme ailleurs ; les ordres de
  capitaine viennent du capitaine à bord (même règle des 30 m), pas de la barre.
- Les postes (canons, réparation, barre) et l'abordage utilisent déjà les points trouvés dans le modèle du navire :
  rien de propre à la goélette.

## Réglages (CMD:)
- `naval_canonniers_max` (défaut 25) : canonniers maximum par navire.
- `naval_abordage_distance` (défaut 25 m) : distance maxi entre navires pour la traversée.
- `naval_defense_rayon` (défaut 30 m, tout le pont) : rayon d'appel des défenseurs autour de l'ennemi.

## Laissé au constructeur
- Choix des points de téléportation sur le pont ennemi (postes connus du navire cible, décalés).
- Armes réelles du NavalSailor (vérifier en jeu : sabre / pistolet / fusil) et commande de changement d'arme.
- Journal [NAV] : début/fin d'abordage, traversées, prise, changement de navire.
- Tests purs (NavalRules) : choix de la cible, répartition des points, décision mêlée / tir / marche.
