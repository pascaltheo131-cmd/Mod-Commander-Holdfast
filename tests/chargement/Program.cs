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
