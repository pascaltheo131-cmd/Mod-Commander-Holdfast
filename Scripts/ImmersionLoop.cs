using UnityEngine;

namespace CommanderImmersion
{
    /// <summary>Boucle par image, créée dans le code (aucune scène dans le mod).</summary>
    public class ImmersionLoop : MonoBehaviour
    {
        private const string HostName = "CommanderImmersionLoop";
        private const KeyCode ToggleKey = KeyCode.F11; // F10 est pris par CSG Realism

        public static void Ensure()
        {
            // Le mod est rechargé à chaque carte : la boucle de l'ancien chargement survit, on la détruit (OnDestroy nettoie).
            var old = GameObject.Find(HostName);
            if (old != null) DestroyImmediate(old);
            var host = new GameObject(HostName);
            DontDestroyOnLoad(host);
            host.AddComponent<ImmersionLoop>();
        }

        private void Update()
        {
            if (Input.GetKeyDown(ToggleKey)) ImmersionMod.Toggle();
            if (ImmersionMod.Active) ImmersionMod.Each("Tick", f => f.Tick());
        }

        private void OnGUI()
        {
            if (ImmersionMod.Active) ImmersionMod.Each("Gui", f => f.Gui());
        }

        private void OnDestroy() => ImmersionMod.Each("Clear", f => f.Clear());
    }
}
