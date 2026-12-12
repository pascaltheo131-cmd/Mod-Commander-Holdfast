using System;
using System.Collections.Generic;
using UnityEngine;

namespace HoldfastCommander
{
    public class NavalCannon
    {
        public int ObjectId;
        public Transform Body;          // lié à l'exécution (OnInteraction) ; null tant que non repéré
        public NavalGun Gun;            // trajectoire de la pièce ; null si son nom est inconnu
        public int HumanId = -1;
        public Bot Gunner;
        public bool Ready;              // chargé et refoulé (tâche du canonnier)
        public bool Fire;               // désigné pour un seul tir : bordée du capitaine, ou groupe du feu à volonté
        public float Height;            // m au-dessus de la batterie la plus basse du navire (pont supérieur de la frégate), z99
        // Dernière transition confirmée par le jeu pour un bot (OnInteractableObjectInteraction, hors « quitter »), z85.
        public int BotTr = -1;
        public int BotTrBy = -1;
        public float BotTrAt = -1f;
        // Hauteur de la pièce au-dessus du point visé : la coque, 1 m au-dessus de l'eau (y = 0 dans le jeu).
        public float AboveTarget => Mathf.Max(0.5f, Body.position.y - 1f);
        private float _range = -1f;
        /// <summary>Portée de tir : celle de la pièce, au plus naval_portee.</summary>
        public float Range
        {
            get
            {
                if (Gun == null) return CommanderConfig.NavalRange;
                if (_range < 0f) _range = Gun.Reach(Gun.MaxUp, AboveTarget);
                return Mathf.Min(_range, CommanderConfig.NavalRange);
            }
        }
        // Axe de tir monde = forward du canon ; nul tant que non lié.
        public Vector3 Axis { get { return Body != null ? Body.forward : Vector3.zero; } }
    }

    // Partie abîmée à réparer : PV perdus cumulés ; Hull = coque (réparée aux points de réparation), sinon Part (sa position).
    public class RepairJob
    {
        public int Key;                 // damageableObjectId, -1 = coque
        public bool Hull;
        public int HpLost;
        public Transform Part;
        public Bot Taker;
    }

    public class Ship
    {
        public int Id;
        public GameObject Body;
        public int Faction;
        public int Type;
        public int Hp = -1;             // -1 = inconnu
        public Line Crew;
        public List<NavalCannon> Cannons = new List<NavalCannon>();
        // Équipage (NavalCrew) : dernier capitaine humain vu à bord, manque constaté depuis, repérage des canons.
        public int CaptainId = -1;
        public FireMode FireMode;
        public float NextAtWillAt;      // prochain groupe de canons du feu à volonté (z114)
        public float ShortSince = -1f;
        public float BindStart = -1f;
        public float NextBindAt;
        public int BindIndex;
        public bool BindDone;
        // Postes sur le pont, repérés par nom à l'apparition : affûts des canons, points de réparation, barre.
        public List<Transform> GunSpots = new List<Transform>();
        public List<Transform> RepairSpots = new List<Transform>();
        public Transform Wheel;
        public int SideLogged;
        public int Side; // bord choisi par le capitaine (Naval.ActiveSide)
        public float BoardingUntil = -1f; // ordre d abordage du capitaine (22) valable jusqu à cet instant (z113)
        public readonly List<RepairJob> Repairs = new List<RepairJob>();
    }

    /// <summary>Registre des navires, canons et PV (spec équipage navale). Inerte si !CommanderConfig.Naval.</summary>
    public static class Naval
    {
        public static readonly Dictionary<int, Ship> Ships = new Dictionary<int, Ship>();
        // Appelé quand un navire coule (Task 4 : retire l'équipage).
        public static Action<Ship> OnSunk = NavalCrew.Remove;

        // Id d'objet des composants interactifs du navire (id des commandes « interactableObject ») : position dans
        // ShipObjectReferenceManager.allInteractableObjectsArray (InteractableObjectCollection.InitializeObjects). Lu par
        // JsonUtility (références = instanceID) : System.Reflection est refusé par la vérification du SDK (z97).
        private const float GunBack = 2f; // recul du poste sans exitPosition (1 m laissait le bot sur l'affût)
        private static readonly Dictionary<int, Transform> Exits = new Dictionary<int, Transform>();
        private static bool _exitLogged;

        /// <summary>
        /// Poste du canonnier : exitPosition du canon (où le jeu place le joueur qui vise, AttachPlayerToAimArty), lu par
        /// JsonUtility sur les composants du canon ; sinon GunBack m derrière la pièce (z107).
        /// </summary>
        public static Vector3 GunPost(Transform cannon)
        {
            var key = cannon.GetInstanceID();
            if (!Exits.TryGetValue(key, out var exit))
            {
                exit = FindExit(cannon);
                Exits[key] = exit;
                if (!_exitLogged)
                {
                    _exitLogged = true;
                    CmdLog.Info("[NAV] Poste de canonnier : " + (exit != null
                        ? "exitPosition du jeu, " + ServerConsole.Num(Vector3.Distance(exit.position, cannon.position)) + " m de la pièce."
                        : "exitPosition introuvable, " + ServerConsole.Num(GunBack) + " m derrière la pièce."));
                }
            }
            return exit != null ? exit.position : cannon.position - cannon.forward * GunBack;
        }

        private static Transform FindExit(Transform cannon)
        {
            var byId = new Dictionary<int, Transform>();
            foreach (var t in cannon.GetComponentsInChildren<Transform>(true)) byId[t.GetInstanceID()] = t;
            foreach (var m in cannon.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (m == null) continue;
                var id = NavalRules.InstanceId(JsonUtility.ToJson(m), "exitPosition");
                if (id != 0 && byId.TryGetValue(id, out var t)) return t;
            }
            foreach (var t in byId.Values)
                if (t != cannon && t.name.IndexOf("exit", StringComparison.OrdinalIgnoreCase) >= 0) return t;
            return null;
        }

        private static Dictionary<int, int> ItemIndexes(Transform root)
        {
            var map = new Dictionary<int, int>();
            foreach (var m in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (m == null || !m.ToString().Contains("ShipObjectReferenceManager")) continue;
                var ids = NavalRules.InstanceIds(JsonUtility.ToJson(m), "allInteractableObjectsArray");
                if (ids == null) continue;
                for (var n = 0; n < ids.Count; n++)
                    if (ids[n] != 0 && !map.ContainsKey(ids[n])) map[ids[n]] = n;
                break;
            }
            return map;
        }

        private static int ItemIndex(Transform t, Dictionary<int, int> map)
        {
            int idx;
            foreach (var m in t.GetComponents<MonoBehaviour>())
                if (m != null && map.TryGetValue(m.GetInstanceID(), out idx)) return idx;
            foreach (var m in t.GetComponentsInChildren<MonoBehaviour>(true))
                if (m != null && map.TryGetValue(m.GetInstanceID(), out idx)) return idx;
            return -1;
        }

        /// <summary>Canonniers voulus : un par canon, au plus naval_canonniers_max (60 : frégate 50 canons = 50).</summary>
        public static int WantGunners(Ship s) => Mathf.Min(s.Cannons.Count, CommanderConfig.NavalGunnersMax);

        /// <summary>Réparateurs voulus : naval_reparateurs_fregate sur un navire de 30 canons et plus (frégate), naval_reparateurs sinon.</summary>
        public static int WantRepairers(Ship s) => s.Cannons.Count >= 30 ? CommanderConfig.NavalRepairersFrigate : CommanderConfig.NavalRepairers;

        public static void Clear()
        {
            foreach (var s in Ships.Values) NavalCrew.Remove(s, "fin de manche");
            Ships.Clear();
        }

        public static void OnShipSpawned(int id, GameObject body, int faction, int type)
        {
            if (!CommanderConfig.Naval) return;
            var s = new Ship { Id = id, Body = body, Faction = faction, Type = type };
            if (body != null) FindSpots(s, body.transform);
            var ids = new System.Text.StringBuilder();
            var map = body != null ? ItemIndexes(body.transform) : new Dictionary<int, int>();
            if (map.Count == 0) CmdLog.Info("[NAV] Navire " + id + " : liste des objets interactifs introuvable, aucun canon.");
            foreach (var t in s.GunSpots)
            {
                var oid = t != null ? ItemIndex(t, map) : -1;
                if (oid < 0) continue;
                s.Cannons.Add(new NavalCannon { ObjectId = oid, Body = t, Gun = NavalRules.Gun(t.name) });
                if (ids.Length < 120) ids.Append(ids.Length > 0 ? "," : "").Append(oid);
            }
            // Étages de canons : hauteur dans le repère du navire au-dessus du plus bas (la hausse est réglée sur une batterie basse).
            if (body != null && s.Cannons.Count > 0)
            {
                var low = float.MaxValue; var high = float.MinValue;
                foreach (var c in s.Cannons) { c.Height = body.transform.InverseTransformPoint(c.Body.position).y; low = Mathf.Min(low, c.Height); high = Mathf.Max(high, c.Height); }
                foreach (var c in s.Cannons) c.Height -= low;
                if (high - low > 0.5f) CmdLog.Info("[NAV] Navire " + id + " : canons étagés sur " + ServerConsole.Num(high - low) + " m, hausse abaissée en haut.");
            }
            Ship old;
            if (Ships.TryGetValue(id, out old)) NavalCrew.Remove(old, "navire remplacé");
            Ships[id] = s;
            NavalFleet.OnShipSpawned(faction);
            CmdLog.Info("[NAV] Navire " + id + " " + type + " " + faction + " : " +  s.Cannons.Count + " canons (" + ids + "), " + WantGunners(s) + " canonniers, postes : " + s.GunSpots.Count + " canons, " + s.RepairSpots.Count + " réparation, barre " + (s.Wheel != null ? "oui" : "non") + ".");
        }

        private static void FindSpots(Ship s, Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                var parent = t.parent != null ? t.parent.name : "";
                if (parent == "Cannons" && t.name.StartsWith("Cannon_")) s.GunSpots.Add(t);
                else if (parent == "Ship Hull Repair Spots") s.RepairSpots.Add(t);
                else if (s.Wheel == null && t.name.StartsWith("CaptainsWheel")) s.Wheel = t;
            }
        }

        // Bord des ordres de canons du capitaine : 0 aucun, 1 gauche, 2 droite. Posé à l'ordre par NavalCrew.OnCaptainOrder
        // depuis la caméra du capitaine, comme le jeu (ClientHighCommandOrderManager) : sans réflexion, refusée par le SDK (z97).
        public static int ActiveSide(Ship s) => s.Side;

        public static string SideName(int side) => side == 1 ? "bâbord" : side == 2 ? "tribord" : "les deux bords";

        public static void OnShipDamaged(int id, int oldHp, int newHp)
        {
            if (!CommanderConfig.Naval) return;
            Ship s;
            if (!Ships.TryGetValue(id, out s)) return;
            s.Hp = newHp;
            if (newHp < oldHp && newHp > 0) AddLoss(s, -1, null, oldHp - newHp);
            if (newHp <= 0) Sink(s);
        }

        // Pièce abîmée. La coque (Hull_Schooner*, aussi signalée ici) est ignorée : OnShipDamaged alimente déjà l entrée coque.
        public static void OnPartDamaged(GameObject part, int partId, int shipId, int oldHp, int newHp)
        {
            if (!CommanderConfig.Naval || part == null || newHp == oldHp) return;
            if (newHp > oldHp)
            {
                CmdLog.Info("[NAV] Navire " + shipId + " : partie " + partId + " (" + part.name + ") réparée " + oldHp + " -> " + newHp + " PV.");
                return;
            }
            Ship s;
            // Coque de frégate « Hull » : mêmes pertes qu OnShipDamaged, réparée deux fois sinon (z113).
            if (!Ships.TryGetValue(shipId, out s) || part == s.Body || part.name.StartsWith("Hull_Schooner") || part.name == "Hull") return;
            AddLoss(s, partId, part.transform, oldHp - newHp);
        }

        private static void AddLoss(Ship s, int key, Transform part, int lost)
        {
            if (s.Crew == null) return; // pas d'équipage : rien à réparer
            foreach (var j in s.Repairs)
                if (j.Key == key) { j.HpLost += lost; return; }
            s.Repairs.Add(new RepairJob { Key = key, Hull = key < 0, Part = part, HpLost = lost });
        }

        // Plus proche partie en file sans réparateur vivant ; la marque prise par bot. Null si aucune.
        public static RepairJob TakeRepair(Ship s, Bot bot, Vector3 from)
        {
            RepairJob best = null;
            var bestD = float.MaxValue;
            foreach (var j in s.Repairs)
            {
                if (j.Taker != null && j.Taker != bot && j.Taker.Alive && j.Taker.Movement is NavalRepairTask) continue;
                if (!j.Hull && j.Part == null) continue;
                if (!j.Hull && !Reachable(s, j, from)) continue;
                var d = (RepairWorkPosition(s, j, from, out _) - from).sqrMagnitude;
                if (d < bestD) { bestD = d; best = j; }
            }
            if (best != null) best.Taker = bot;
            return best;
        }

        // Position de travail : coque = point de réparation le plus proche de from (face vers l'extérieur) ; sinon la partie, 1 m vers le centre du navire.
        // Point que le marteau doit toucher : point de réparation de coque le plus proche, ou forme de la pièce (pas son pivot).
        public static Vector3 RepairTarget(Ship s, RepairJob j, Vector3 from)
        {
            var centre = s.Body != null ? s.Body.transform.position : from;
            if (j.Hull)
            {
                Transform best = null;
                foreach (var t in s.RepairSpots)
                    if (t != null && (best == null || (t.position - from).sqrMagnitude < (best.position - from).sqrMagnitude)) best = t;
                if (best == null) return centre;
                // Collisionneur du point s'il en a un (le pivot peut être au plancher).
                return RepairContact(best, new Vector3(centre.x, best.position.y + 1.2f, centre.z), from);
            }
            // Le pivot d'une pièce (Part.position) peut être loin de sa forme : on vise le point de ses collisionneurs le plus proche
            // du centre du pont, là où le coup de marteau du jeu (raycast court depuis l'arme, ServerMeleeStrikeManager) la touche (z87).
            return RepairContact(j.Part, new Vector3(centre.x, from.y + 1.2f, centre.z), from);
        }

        // Poste de frappe : à RepairGap m du point visé, côté centre du navire, sur le sol au niveau du point. Avant z93 le réparateur
        // de coque se tenait debout SUR le point de réparation et frappait à côté (vu en jeu).
        public static Vector3 RepairWorkPosition(Ship s, RepairJob j, Vector3 from, out float yaw)
        {
            var centre = s.Body != null ? s.Body.transform.position : from;
            var contact = RepairTarget(s, j, from);
            var stand = NavalRules.RepairStand(contact, centre, from.y, RepairGap, out yaw);
            // Sol sous le poste au niveau de la pièce : le réparateur logé en cale montait frapper le pont par en dessous (z90).
            // Plancher sous le point visé, pas le plus haut : en batterie basse le pont supérieur passait, bot 1,6 m au-dessus du canon (z113).
            if (Ground.TryFind(stand, contact.y - 1f, out var floor, contact.y + 0.1f)) stand.y = floor.y;
            return stand;
        }

        public const float RepairGap = 0.6f;
        // Plus haut que ça au-dessus des pieds, le marteau ne touche pas (gréement à 13 m, haut de bord à 3 m, essai z87).
        // shortcut: portée estimée (la portée du marteau est dans les données du jeu) ; ajuster si des pièces basses sont écartées.
        public const float RepairReach = 2.2f;

        private static readonly HashSet<RepairJob> _unreachableLogged = new HashSet<RepairJob>();

        // Pièce que le marteau atteint depuis le pont (point de contact au plus RepairReach au-dessus des pieds).
        public static bool Reachable(Ship s, RepairJob j, Vector3 from)
        {
            var centre = s.Body != null ? s.Body.transform.position : from;
            var contact = RepairContact(j.Part, new Vector3(centre.x, from.y + 1.2f, centre.z), from);
            var feet = RepairWorkPosition(s, j, from, out _).y; // sol du poste, au niveau de la pièce (z90)
            var ok = contact.y - feet <= RepairReach;
            if (!ok && _unreachableLogged.Add(j))
                CmdLog.Info("[NAV] Navire " + s.Id + " : " + j.Part.name + " hors d'atteinte du marteau (" + ServerConsole.Num(contact.y - feet) + " m au-dessus du sol), laissée.");
            return ok;
        }

        // Point le plus proche de near sur les collisionneurs actifs (non déclencheurs) de la pièce ; son pivot sinon.
        // side : où se tient le bot ; sert aux maillages creux (coque de frégate) dont la boîte contient near.
        public static Vector3 RepairContact(Transform part, Vector3 near, Vector3 side)
        {
            var best = part.position;
            var bestD = float.MaxValue;
            foreach (var c in part.GetComponentsInChildren<Collider>(false))
            {
                if (!c.enabled || c.isTrigger) continue;
                Vector3 p;
                if (!(c is MeshCollider m) || m.convex) p = c.ClosestPoint(near);
                else if (!c.bounds.Contains(near)) p = c.bounds.ClosestPoint(near);
                else
                {
                    // near dans la boîte : ClosestPoint le rendait tel quel, le réparateur frappait l'air au milieu du pont (frégate, z112).
                    // On prend la paroi du côté du bot : rayon horizontal de l'extérieur vers near.
                    var dir = new Vector3(side.x - near.x, 0f, side.z - near.z);
                    if (dir.sqrMagnitude < 0.01f) dir = part.right;
                    dir.Normalize();
                    var far = c.bounds.extents.magnitude * 2f;
                    if (!c.Raycast(new Ray(near + dir * far, -dir), out var hit, far)) continue;
                    p = hit.point;
                }
                var dd = (p - near).sqrMagnitude;
                if (dd < bestD) { bestD = dd; best = p; }
            }
            return best;
        }

        public static void Sink(Ship s)
        {
            CmdLog.Info("[NAV] Navire " + s.Id + " coulé.");
            // Retiré d'abord : un abonné qui lève une exception ne laisse pas un navire coulé enregistré.
            Ships.Remove(s.Id);
            s.Repairs.Clear();
            NavalFleet.OnSunk(s);
            if (OnSunk != null) OnSunk(s);
            s.Crew = null;
        }

        // Lie le canon touché par une interaction : le navire dont le corps est ancêtre de obj.
        public static void OnInteraction(int objectId, GameObject obj)
        {
            if (!CommanderConfig.Naval || obj == null) return;
            foreach (var kv in Ships)
            {
                var s = kv.Value;
                if (s.Body == null || !IsUnder(obj.transform, s.Body.transform)) continue;
                foreach (var c in s.Cannons) if (c.ObjectId == objectId) c.Body = obj.transform;
                return;
            }
        }

        // Canon tenu par un humain (activation 4 = quitter) ; effacé aussi par la tâche si l'humain meurt ou part.
        public static void OnHumanInteraction(int playerId, int objectId, GameObject obj, int activation)
        {
            if (!CommanderConfig.Naval || obj == null) return;
            var p = Players.Get(playerId);
            if (p == null || p.IsBot) return;
            foreach (var s in Ships.Values)
                foreach (var c in s.Cannons)
                {
                    if (c.ObjectId != objectId || c.Body != obj.transform) continue;
                    if (activation != 4) c.HumanId = playerId;
                    else if (c.HumanId == playerId) c.HumanId = -1;
                    return;
                }
        }

        // Transition d'un bot sur un canon confirmée par le jeu : le canonnier enchaîne l'étape suivante dès réception (z85).
        public static void OnBotInteraction(int playerId, int objectId, GameObject obj, int activation, int transition, float now)
        {
            if (!CommanderConfig.Naval || obj == null || activation == 4) return;
            var p = Players.Get(playerId);
            if (p == null || !p.IsBot) return;
            foreach (var s in Ships.Values)
                foreach (var c in s.Cannons)
                {
                    if (c.ObjectId != objectId || c.Body != obj.transform) continue;
                    c.BotTr = transition;
                    c.BotTrBy = playerId;
                    c.BotTrAt = now;
                    return;
                }
        }

        public static bool AllCannonsBound(Ship s)
        {
            foreach (var c in s.Cannons) if (c.Body == null) return false;
            return true;
        }

        public static Ship ShipOfPlayer(PlayerInfo p)
        {
            if (!CommanderConfig.Naval || p == null || p.Body == null) return null;
            var list = new List<Ship>();
            var pos = new List<Vector3>();
            foreach (var kv in Ships)
                if (kv.Value.Body != null) { list.Add(kv.Value); pos.Add(kv.Value.Body.transform.position); }
            // 30 m : la barre de la goélette est à 15,6 m du centre du navire (z83) ; tout le pont doit compter.
            var i = NavalRules.ShipUnder(p.Body.transform.position, pos, 30f);
            return i < 0 ? null : list[i];
        }

        private static bool IsUnder(Transform t, Transform root)
        {
            for (var i = 0; t != null && i < 40; i++, t = t.parent) if (t == root) return true;
            return false;
        }
    }
}
