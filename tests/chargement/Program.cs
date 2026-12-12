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
