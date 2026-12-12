using System;
using CommanderImmersion;
using UnityEngine;

var failures = 0;
void Check(bool ok, string what)
{
    if (ok) return;
    failures++;
    Console.WriteLine("ÉCHEC : " + what);
}

// Noms réels des effets du jeu, avec le suffixe ajouté par sa réserve d'objets.
foreach (var (name, kind) in new[]
{
    ("impact_cannon_dirt(Clone)001", ImpactKind.Ball), ("impact_cannon_sand(Clone)002", ImpactKind.Ball),
    ("impact_cannon_stone(Clone)001", ImpactKind.None), ("impact_cannon_wood(Clone)001", ImpactKind.None),
    ("impact_cannon_explosion(Clone)001", ImpactKind.Explosion), ("impact_cannon_explosive_shrapnel(Clone)001", ImpactKind.Explosion),
    ("impact_rocket_explosion(Clone)001", ImpactKind.Explosion), ("Explosion3D_Grenade(Clone)001", ImpactKind.Explosion),
    ("Explosion3D_Howitzer(Clone)001", ImpactKind.BigExplosion), ("Explosion3D_ExplosiveBarrel(Clone)001", ImpactKind.BigExplosion),
    ("WFX_BImpact Dirt(Clone)001", ImpactKind.None), ("Howitzer_Smoke(Clone)001", ImpactKind.None),
    ("Explosion_Confetti(Clone)001", ImpactKind.None), ("firework_rocket_explosion(Clone)001", ImpactKind.None),
}) Check(ImpactRules.KindOf(name) == kind, name);

for (var noise = 0f; noise <= 1f; noise += 0.1f)
{
    Check(ImpactRules.CraterAlpha(1f, noise) == 0f, "bord de la texture visible");
    Check(ImpactRules.CraterAlpha(0f, noise) == 1f, "centre transparent");
}
Check(ImpactRules.CraterHeight(0f) < 0f && ImpactRules.CraterHeight(0.5f) > 0f && ImpactRules.CraterHeight(0.9f) == 0f, "profil du cratère");

var clean = new Color(0.8f, 0.6f, 0.4f, 0.5f);
var man = new Grime();
Check(man.Level == 0 && man.Apply(clean, 1f) == clean, "homme propre déjà teinté");
man.Splash(5f, 3f);
Check(man.Level == 0, "éclaboussé hors de portée");
man.Wear(100000f);
var worn = man.Mud;
Check(worn > 0f && worn < 1f, "usure sans plafond");
man.Splash(0f, 3f);
Check(man.Mud > worn, "impact sans effet");
man.Wear(100f);
Check(man.Mud > worn, "l'usure efface un impact");
for (var i = 0; i < 500; i++) { man.Shot(); man.Splash(0f, 3f); }
Check(man.Mud == 1f && man.Powder == 1f, "saleté hors bornes");
var dirty = man.Apply(clean, 1f);
var face = man.Apply(clean, 0.35f);
Check(dirty.r < face.r && face.r < clean.r && dirty.r > 0.1f && dirty.a == clean.a, "teinte");
var levels = new System.Collections.Generic.HashSet<int>();
for (var m = 0; m <= 16; m++) for (var p = 0; p <= 16; p++) levels.Add(m * 17 + p);
Check(levels.Count == 17 * 17, "paliers confondus");

Console.WriteLine(failures == 0 ? "OK" : failures + " échec(s)");
return failures == 0 ? 0 : 1;
