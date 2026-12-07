using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace HoldfastCommander
{
    /// <summary>
    /// Sondage naval JETABLE (z79) : journalise « [NAV] … » la structure des navires, les dégâts par partie et les
    /// interactions sous un navire, pour répondre aux inconnues de la spec équipage. À retirer ensuite.
    /// </summary>
    public static class NavalProbe
    {
        private static readonly string[] Keys = { "Cannon", "Repair", "Hull", "Wheel", "Ammo" };
        private static readonly Dictionary<int, GameObject> Ships = new Dictionary<int, GameObject>();

        public static void Clear() { Ships.Clear(); }

        public static void DumpShip(int shipId, GameObject ship)
        {
            if (ship == null) return;
            Ships[shipId] = ship;
            CmdLog.Info("[NAV] Navire " + shipId + " « " + ship.name + " » : " + ship.transform.childCount + " enfants directs.");
            var n = 0;
            Walk(shipId, ship.transform, ship.transform, ref n);
            CmdLog.Info("[NAV] Navire " + shipId + " : " + n + " parties retenues.");
        }

        private static void Walk(int shipId, Transform root, Transform t, ref int n)
        {
            for (var i = 0; i < t.childCount; i++)
            {
                var c = t.GetChild(i);
                if (Match(c.name))
                {
                    n++;
                    var comps = new List<string>();
                    foreach (var k in c.GetComponents<Component>()) if (k != null) comps.Add(k.ToString());
                    CmdLog.Info("[NAV] Navire " + shipId + " partie " + PathOf(c, root) + " ; local " + V(c.localPosition)
                        + " ; forward " + V(c.forward) + " ; right " + V(c.right) + " ; composants " + string.Join(", ", comps.ToArray()));
                }
                Walk(shipId, root, c, ref n);
            }
        }

        public static void Damaged(GameObject part, int id, int shipId, int oldHp, int newHp)
        {
            string path = "(sans objet)";
            if (part != null)
            {
                GameObject ship;
                Ships.TryGetValue(shipId, out ship);
                path = PathOf(part.transform, ship != null ? ship.transform : null);
            }
            CmdLog.Info("[NAV] Dégât partie " + id + " navire " + shipId + " « " + path + " » : " + oldHp + " -> " + newHp + " PV.");
        }

        public static void Interaction(int playerId, int objectId, GameObject obj, int activation, int transition)
        {
            if (obj == null) return;
            foreach (var kv in Ships)
            {
                if (kv.Value == null || !IsUnder(obj.transform, kv.Value.transform)) continue;
                CmdLog.Info("[NAV] Interaction objet " + objectId + " navire " + kv.Key + " « " + PathOf(obj.transform, kv.Value.transform)
                    + " » par " + playerId + " : activation " + activation + " transition " + transition + ".");
                return;
            }
        }

        private static bool Match(string name)
        {
            foreach (var k in Keys) if (name.Contains(k)) return true;
            return false;
        }

        private static bool IsUnder(Transform t, Transform root)
        {
            for (var i = 0; t != null && i < 40; i++, t = t.parent) if (t == root) return true;
            return false;
        }

        private static string PathOf(Transform t, Transform root)
        {
            var path = new List<string>();
            for (var i = 0; t != null && i < 40; i++, t = t.parent)
            {
                path.Add(t.name);
                if (t == root) break;
            }
            path.Reverse();
            return string.Join("/", path.ToArray());
        }

        private static string V(Vector3 v) => v.x.ToString("0.00") + "," + v.y.ToString("0.00") + "," + v.z.ToString("0.00");
    }
}
