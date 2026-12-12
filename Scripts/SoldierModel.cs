using System;
using UnityEngine;

namespace CommanderImmersion
{
    /// <summary>
    /// Modèle visible d'un soldat. Le jeu le détache de l'objet donné par OnPlayerSpawned (PlayerActorInitializer.OnPlayerSpawned)
    /// et le garde dans un champ public, « smoothedTransform ». Le mod ne peut pas référencer la classe du jeu, et Reflection est
    /// refusé : JsonUtility recopie ce champ dans le nôtre, qui porte le même nom.
    /// </summary>
    public static class SoldierModel
    {
        [Serializable]
        private class Link
        {
            public Transform smoothedTransform;
        }

        /// <summary>null si le jeu a changé : l'appelant ne fait alors rien.</summary>
        public static Transform Find(GameObject body)
        {
            var initializer = body == null ? null : body.GetComponent("PlayerActorInitializer");
            if (initializer == null) return null;
            var model = JsonUtility.FromJson<Link>(JsonUtility.ToJson(initializer)).smoothedTransform;
            if (model == null) Log.Warn("modèle des soldats introuvable : uniformes et objets au sol inactifs");
            return model;
        }

        /// <summary>Rendu de la tête ou de l'uniforme (pas une arme, ni un sac).</summary>
        public static bool IsClothing(Renderer renderer) => renderer.GetComponent("ClientModelRenderer") != null;
    }
}
