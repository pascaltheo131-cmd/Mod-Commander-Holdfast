using System;
using System.Collections.Generic;
using UnityEngine;

namespace HoldfastCommander
{
    public class NavalCannon
    {
        public int ObjectId;
        public Transform Body;          // lié à l'exécution (OnInteraction) ; null tant que non repéré
        public int HumanId = -1;
        public Bot Gunner;
        // Axe de tir monde = forward du canon ; nul tant que non lié.
        public Vector3 Axis { get { return Body != null ? Body.forward : Vector3.zero; } }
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
    }

    /// <summary>Registre des navires, canons et PV (spec équipage navale). Inerte si !CommanderConfig.Naval.</summary>
    public static class Naval
    {
        public static readonly Dictionary<int, Ship> Ships = new Dictionary<int, Ship>();
        // Appelé quand un navire coule (Task 4 : retire l'équipage).
        public static Action<Ship> OnSunk;

        // Ids d'objets des canons, fixés par type de navire (sondage z79). Schooner8Gun = ShipType 2.
        private static int[] CannonIds(int type)
        {
            return type == 2 ? new[] { 3, 4, 6, 8, 20, 21, 22, 23 } : new int[0];
        }

        public static void Clear() { Ships.Clear(); }

        public static void OnShipSpawned(int id, GameObject body, int faction, int type)
        {
            if (!CommanderConfig.Naval) return;
            var s = new Ship { Id = id, Body = body, Faction = faction, Type = type };
            foreach (var oid in CannonIds(type)) s.Cannons.Add(new NavalCannon { ObjectId = oid });
            Ships[id] = s;
            CmdLog.Info("[NAV] Navire " + id + " " + type + " " + faction + " : " + s.Cannons.Count + " canons attendus.");
        }

        public static void OnShipDamaged(int id, int oldHp, int newHp)
        {
            if (!CommanderConfig.Naval) return;
            Ship s;
            if (!Ships.TryGetValue(id, out s)) return;
            s.Hp = newHp;
            if (newHp <= 0) Sink(s);
        }

        public static void Sink(Ship s)
        {
            CmdLog.Info("[NAV] Navire " + s.Id + " coulé.");
            s.Crew = null;
            if (OnSunk != null) OnSunk(s);
            Ships.Remove(s.Id);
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
            var i = NavalRules.ShipUnder(p.Body.transform.position, pos, 15f);
            return i < 0 ? null : list[i];
        }

        private static bool IsUnder(Transform t, Transform root)
        {
            for (var i = 0; t != null && i < 40; i++, t = t.parent) if (t == root) return true;
            return false;
        }
    }
}
