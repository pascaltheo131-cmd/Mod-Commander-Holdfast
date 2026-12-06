using System.Collections.Generic;
using UnityEngine;

namespace HoldfastCommander
{
    /// <summary>
    /// Flotte de la manche (z95) : au moins CommanderConfig.NavalFleetMin navires sur l'eau. Les navires de la carte comptent ;
    /// le mod complète avec « spawnships &lt;type&gt; 1 &lt;camp&gt; » (type tiré au hasard dans NavalFleetTypes), toujours dans le camp
    /// qui a le moins de navires ; un camp qui vient de perdre un navire attend NavalFleetDelay s avant d'en recevoir un autre.
    /// Le jeu place le navire au point de départ du camp.
    /// </summary>
    public static class NavalFleet
    {
        private const float StartDelay = 15f;   // laisser la carte faire apparaître ses propres navires
        private const float Spacing = 2f;       // entre deux commandes
        private const float InFlightTimeout = 10f;

        private static float _roundStart = -1f, _nextAt, _inFlightUntil;
        private static int _inFlight;
        private static readonly Dictionary<int, float> _sunkAt = new Dictionary<int, float>();
        private static readonly List<int> _factions = new List<int>();

        public static void Reset()
        {
            _roundStart = -1f;
            _nextAt = 0f;
            _inFlight = 0;
            _sunkAt.Clear();
            _factions.Clear();
        }

        public static void OnShipSpawned(int faction)
        {
            if (faction > 0 && !_factions.Contains(faction)) _factions.Add(faction);
            if (_inFlight > 0) _inFlight--;
        }

        public static void OnSunk(Ship s) => _sunkAt[s.Faction] = Clock.Now;

        public static void Tick(float now)
        {
            if (!CommanderConfig.Naval || !CommanderConfig.IsEnabled || LineManager.RoundOver || CommanderConfig.NavalFleetMin <= 0) return;
            if (_roundStart < 0f) _roundStart = now;
            if (now < _roundStart + StartDelay || now < _nextAt || _factions.Count < 2) return;
            if (now > _inFlightUntil) _inFlight = 0;

            int a = _factions[0], b = _factions[1], na = 0, nb = 0;
            foreach (var s in Naval.Ships.Values) { if (s.Faction == a) na++; else if (s.Faction == b) nb++; }
            if (na + nb + _inFlight >= CommanderConfig.NavalFleetMin) return;

            var f = NavalRules.FleetFaction(a, na, b, nb);
            if (_sunkAt.TryGetValue(f, out var sunk) && now < sunk + CommanderConfig.NavalFleetDelay) { _nextAt = now + 1f; return; }
            var types = CommanderConfig.NavalFleetTypes;
            if (types.Length == 0) return;
            var type = types[Random.Range(0, types.Length)];
            _nextAt = now + Spacing;
            if (!ServerConsole.Execute("spawnships " + type + " 1 " + GameIds.FactionName(f), "Navires")) return;
            _inFlight++;
            _inFlightUntil = now + InFlightTimeout;
            CmdLog.Info("[NAV] Flotte : " + type + " pour " + GameIds.FactionName(f) + " (" + na + " contre " + nb + ", minimum " + CommanderConfig.NavalFleetMin + ").");
        }
    }
}
