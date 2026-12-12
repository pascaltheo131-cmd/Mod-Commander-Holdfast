using System;
using System.Linq;
using System.Reflection;

// Mêmes options que UMod.Scripting (GetScriptMemberBindings) : Static en fait partie, d'où le piège du constructeur statique.
const BindingFlags uModFlags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

var mods = typeof(HoldfastCommander.CommanderMod).Assembly.GetTypes()
    .Where(t => t.IsClass && t.GetInterfaces().Any(i => i.Name.StartsWith("IHoldfast"))).ToArray();
if (mods.Length != 2) throw new Exception("ÉCHEC : 2 classes de mod attendues, " + mods.Length + " trouvées");
foreach (var t in mods)
{
    if (t.GetConstructors(uModFlags).Length != 1) throw new Exception("ÉCHEC : " + t + " a un constructeur statique (champ statique initialisé)");
    Activator.CreateInstance(t, uModFlags, null, new object[0], null);
}
Console.WriteLine("Chargement par uMod : OK");

// Gifle du mod (FOL, FIC, tir empêché) : pas une blessure, le médecin ne doit pas suivre le joueur. Le jeu applique la gifle
// pendant la commande, avec le motif HitByMeleeWeapon, comme un vrai coup.
typeof(HoldfastCommander.CommanderMod).GetField("_isServer", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, true);
var console = DispatchProxy.Create<HoldfastBridge.IHoldfastGameMethods, SlapConsole>();
HoldfastCommander.ServerConsole.Methods = console;
var player = HoldfastCommander.Players.GetOrAdd(7);
HoldfastCommander.Discipline.Slap(7, 1, "essai");
if (!SlapConsole.Called) throw new Exception("ÉCHEC : gifle non envoyée");
if (player.Hp != 100) throw new Exception("ÉCHEC : la gifle compte comme une blessure (" + player.Hp + " PV)");
SlapConsole.Hurt(60);
if (player.Hp != 60) throw new Exception("ÉCHEC : vraie blessure ignorée après une gifle");
Console.WriteLine("Gifle et médecin : OK");

// Canons de navire : portée recalculée comme le jeu (HomelessMethods.SimulateStaticProjectilePath), valeurs lues dans ses données.
void Near(float got, float want, float tol, string what)
{
    if (Math.Abs(got - want) > tol) throw new Exception("ÉCHEC : " + what + " : " + got + " au lieu de " + want);
}
var four = HoldfastCommander.NavalRules.Gun("Cannon_4Pdr (Wheel Carriage) - Naval (3)");
var nine = HoldfastCommander.NavalRules.Gun("Cannon_9Pdr (Wheel Carriage) - Naval");
Near(four.Reach(four.MaxUp, 3f), 297f, 2f, "portée maximale du 4 livres (goélette)");
Near(nine.Reach(nine.MaxUp, 3f), 412f, 2f, "portée maximale du 9 livres");
Near(nine.Reach(6.4f, 3f), 327f, 8f, "9 livres à 6,4° (réglé en jeu : 320 m)");
foreach (var gun in new[] { four, nine, HoldfastCommander.NavalRules.Gun("Cannon_18Pdr - Naval (3)"), HoldfastCommander.NavalRules.Gun("Cannon_24Pdr - Naval") })
    for (var d = 60f; d < gun.Reach(gun.MaxUp, 3f); d += 20f) Near(gun.Reach(gun.UpFor(d, 3f), 3f), d, 2f, "visée à " + d + " m");
Near(four.UpFor(900f, 3f), four.MaxUp, 0.1f, "cible hors de portée : hausse maximale");
if (HoldfastCommander.NavalRules.Gun("Cannon_Inconnu") != null) throw new Exception("ÉCHEC : canon inconnu reconnu");
foreach (var (d, deg) in new[] { (99f, 2f), (100f, 2.5f), (250f, 3f), (500f, 4.5f) }) Near(HoldfastCommander.NavalRules.Spread(d, 2f), deg, 0.01f, "dispersion à " + d + " m");
Console.WriteLine("Portée et dispersion des canons de navire : OK");

public class SlapConsole : DispatchProxy
{
    public static bool Called;

    public static void Hurt(byte hp)
    {
        // Hors de Unity, la suite de OnPlayerHurt (Clock) échoue ; les PV sont déjà notés.
        try { new HoldfastCommander.CommanderMod().OnPlayerHurt(7, 100, hp, HoldfastSharedMethods.EntityHealthChangedReason.HitByMeleeWeapon); }
        catch (System.Security.SecurityException) { }
    }

    protected override object Invoke(MethodInfo method, object[] args)
    {
        Called = true;
        Hurt(99);
        return true;
    }
}
