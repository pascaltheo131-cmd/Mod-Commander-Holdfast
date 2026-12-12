using System;
using UnityEngine;

namespace CommanderImmersion
{
    public enum ImpactKind { None, Ball, Explosion, BigExplosion }

    /// <summary>Règles sans objet Unity, vérifiées par check/terrain.</summary>
    public static class ImpactRules
    {
        /// <summary>Noms des effets du jeu (données du client, 12/2026). Fumigènes, confettis, pierre, bois et eau : pas de cratère.</summary>
        public static ImpactKind KindOf(string effectName)
        {
            if (Is(effectName, "impact_cannon_dirt") || Is(effectName, "impact_cannon_sand")) return ImpactKind.Ball;
            if (Is(effectName, "Explosion3D_Grenade") || Is(effectName, "impact_cannon_explosi")
                || Is(effectName, "impact_rocket_explosion") || Is(effectName, "FTEM_Explosion")) return ImpactKind.Explosion;
            return Is(effectName, "Explosion3D_") ? ImpactKind.BigExplosion : ImpactKind.None;
        }

        private static bool Is(string name, string prefix) => name.StartsWith(prefix, StringComparison.Ordinal);

        public static float Diameter(ImpactKind kind) =>
            kind == ImpactKind.BigExplosion ? 5f : kind == ImpactKind.Explosion ? 3.2f : kind == ImpactKind.Ball ? 1.5f : 0f;

        /// <summary>Distance jusqu'où la terre projetée salit un homme.</summary>
        public static float SplashRadius(ImpactKind kind) => Diameter(kind) * 2f;

        /// <summary>Creux au centre, bourrelet de terre, puis rien. r : 0 au centre, 1 au bord de la texture.</summary>
        public static float CraterHeight(float r)
        {
            if (r < 0.5f) return Mathf.Lerp(-1f, 0.6f, r * r * 4f);
            return Mathf.Lerp(0.6f, 0f, (r - 0.5f) / 0.3f);
        }

        /// <summary>noise (0 à 1) découpe le bord en éclaboussures ; toujours 0 au bord de la texture.</summary>
        public static float CraterAlpha(float r, float noise) => Mathf.Clamp01((0.6f + noise * 0.38f - r) * 5f);
    }
}
