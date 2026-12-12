using System;
using CommanderImmersion;
using HoldfastCommander;

const string prefix = "CMDIMM|"; // retiré par ImmersionMod avant l'appel des chantiers

void Check(bool ok, string what)
{
    if (!ok) throw new Exception("ÉCHEC : " + what);
}

CarnetData Read(string sent)
{
    Check(sent.StartsWith(prefix) && sent.IndexOfAny(new[] { ' ', '"' }) < 0, "texte sûr pour la console : " + sent);
    Check(CarnetData.TryParse(sent.Substring(prefix.Length), out var d), "lu : " + sent);
    return d;
}

var line = Read(CarnetFormat.Line(13, 5, 9, 3, 7, true, 85));
Check(line.HasLine && line.Alive == 13 && line.Losses == 5 && line.Loaded == 9 && line.Reloading == 3 && line.Mode == 7
      && line.FireAtWill && line.Morale == 85, "ligne complète");
var cavalry = Read(CarnetFormat.Line(8, 0, -1, -1, 5, false, -1));
Check(cavalry.Loaded == -1 && cavalry.Morale == -1 && !cavalry.FireAtWill, "cavalerie sans moral");
Check(!Read(CarnetFormat.End).HasLine, "fin");
Check(CarnetData.TryParse("carnet;1;1;2;3;4;5;0;-1;99", out _), "champ ajouté plus tard ignoré");

foreach (var bad in new[] { null, "", "carnet", "carnet;1", "carnet;2;1;2;3;4;5;0;-1", "carnet;1;1;2;3", "carnet;1;a;2;3;4;5;0;-1",
                            "carnet;1;-4;2;3;4;5;0;-1", "autre;1;1;2;3;4;5;0;-1", "carnet;1;99999999999;2;3;4;5;0;-1" })
    Check(!CarnetData.TryParse(bad, out _), "refusé : " + bad);

Console.WriteLine("Format du carnet : OK");
