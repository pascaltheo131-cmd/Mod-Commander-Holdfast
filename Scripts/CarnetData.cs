using System;
using System.Globalization;

namespace CommanderImmersion
{
    /// <summary>État de la ligne reçu de Commander (format : docs/CONFIG.md, « Carnet de l’officier »). Sans Unity : vérifié par tests/carnet.</summary>
    public struct CarnetData
    {
        private const string Head = "carnet;1;";

        /// <summary>Faux : message de fin, l'officier n'a plus de ligne.</summary>
        public bool HasLine;
        public int Alive;
        public int Losses;
        /// <summary>-1 : sans objet (cavalerie).</summary>
        public int Loaded;
        public int Reloading;
        public int Mode;
        public bool FireAtWill;
        /// <summary>-1 : moral désactivé sur le serveur.</summary>
        public int Morale;

        /// <summary>Faux si le texte n'est pas un message du carnet lisible par cette version.</summary>
        public static bool TryParse(string text, out CarnetData data)
        {
            data = default;
            if (text == null || !text.StartsWith(Head, StringComparison.Ordinal)) return false;
            var f = text.Substring(Head.Length).Split(';');
            if (f[0] == "fin") return true;
            if (f.Length < 7 || !Int(f[0], 0, out data.Alive) || !Int(f[1], 0, out data.Losses) || !Int(f[2], -1, out data.Loaded)
                || !Int(f[3], -1, out data.Reloading) || !Int(f[4], 0, out data.Mode) || !Int(f[5], 0, out var fire)
                || !Int(f[6], -1, out data.Morale)) return false;
            data.FireAtWill = fire == 1;
            data.HasLine = true;
            return true;
        }

        private static bool Int(string s, int min, out int value) =>
            int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value) && value >= min && value <= 10000;
    }
}
