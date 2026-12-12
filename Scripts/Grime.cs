using UnityEngine;

namespace CommanderImmersion
{
    /// <summary>Saleté d'un homme depuis son apparition : terre (temps, impacts) et poudre (tirs). Sans objet Unity (check/terrain).</summary>
    public struct Grime
    {
        private const float FullMudSeconds = 900f;
        private const float WearLimit = 0.6f; // le temps seul ne couvre pas un homme de boue
        private const float PowderPerShot = 0.04f;
        private const int Steps = 16;

        private static readonly Color MudTint = new Color(0.50f, 0.40f, 0.29f);
        private static readonly Color PowderTint = new Color(0.52f, 0.51f, 0.50f);

        public float Mud { get; private set; }
        public float Powder { get; private set; }

        public void Wear(float seconds)
        {
            if (Mud < WearLimit) Mud = Mathf.Min(WearLimit, Mud + seconds / FullMudSeconds);
        }

        public void Shot() => Powder = Mathf.Min(1f, Powder + PowderPerShot);

        public void Splash(float distance, float radius)
        {
            if (distance < radius) Mud = Mathf.Min(1f, Mud + 0.45f * (1f - distance / radius));
        }

        /// <summary>Le rendu n'est touché que quand ce palier change. 0 : propre.</summary>
        public int Level => Mathf.RoundToInt(Mud * Steps) * (Steps + 1) + Mathf.RoundToInt(Powder * Steps);

        public Color Apply(Color clean, float weight)
        {
            var tint = Color.Lerp(Color.white, MudTint, Mud * weight) * Color.Lerp(Color.white, PowderTint, Powder * weight);
            return clean * tint; // les teintes ont un alpha de 1 : celui du matériau est gardé
        }
    }
}
