using System.Globalization;

namespace HoldfastCommander
{
    /// <summary>
    /// Texte envoyé à la partie immersion (chez le joueur) pour le carnet de l'officier (format : docs/CONFIG.md, « Carnet »).
    /// Sans Unity, pour être vérifié par tests/carnet. Tout changement incompatible change le numéro de version.
    /// </summary>
    public static class CarnetFormat
    {
        private const string Head = "CMDIMM|carnet;1;";
        public const string End = Head + "fin";

        /// <summary>loaded et reloading : -1 sans mousquets (cavalerie) ; morale : -1 si le moral est désactivé.</summary>
        public static string Line(int alive, int losses, int loaded, int reloading, int mode, bool fireAtWill, int morale)
        {
            return string.Format(CultureInfo.InvariantCulture, Head + "{0};{1};{2};{3};{4};{5};{6}",
                alive, losses, loaded, reloading, mode, fireAtWill ? 1 : 0, morale);
        }
    }
}
