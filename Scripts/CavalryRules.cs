using System.Collections.Generic;
using UnityEngine;

namespace HoldfastCommander
{
    /// <summary>
    /// Équilibre de la cavalerie : au plus un cavalier joueur pour CMD:cavalerie_ratio joueurs de son camp (le surnombre est
    /// renvoyé au choix de classe), et pas de charge de cavalerie avant CMD:cavalerie_charge_debut secondes de manche.
    /// </summary>
    public static class CavalryRules
    {
        public static int PlayersPerRider = 5;
        public static float ChargeStart = 60f;
        /// <summary>Cavaliers bots par escadron (CMD:cavalerie_taille).</summary>
        public static int SquadronSize = 8;
        /// <summary>Quota de bots par cavalier et par manche (CMD:cavalerie_quota) ; -1 = le quota des officiers, 0 = aucun.</summary>
        public static int SquadronQuota = -1;
        /// <summary>Charge automatique (CMD:cavalerie_engage, m ; 0 = non) : l'officier d'un escadron arrivé à cette distance d'une
        /// ligne ennemie (bot ou officier) lance la charge sur elle, comme son ordre (z104).</summary>
        public static float EngageDistance = 15f;
        private static float _nextEngage;
        private static bool _registered;

        public static void Register()
        {
            if (_registered) return;
            _registered = true;
            CommanderConfig.ExtraApply.Add(Apply);
        }

        private static bool Apply(string key, string value)
        {
            switch (key)
            {
                case "cavalerie_ratio": PlayersPerRider = CommanderConfig.ParseInt(key, value, 0, 100, PlayersPerRider); return true;
                case "cavalerie_taille": SquadronSize = CommanderConfig.ParseInt(key, value, 1, 30, SquadronSize); return true;
                case "cavalerie_quota": SquadronQuota = CommanderConfig.ParseInt(key, value, -1, 1000, SquadronQuota); return true;
                case "cavalerie_charge_debut": ChargeStart = CommanderConfig.ParseFloat(key, value, 0f, 3600f, ChargeStart); return true;
                case "cavalerie_engage": EngageDistance = CommanderConfig.ParseFloat(key, value, 0f, 100f, EngageDistance); return true;
            }
            return false;
        }

        /// <summary>Escadrons de joueurs au contact d'une ligne ennemie : charge sur elle (une fois par seconde au plus).</summary>
        public static void Tick(float now)
        {
            if (EngageDistance <= 0f || now < _nextEngage) return;
            _nextEngage = now + 1f;
            if (RoundTime.Elapsed < ChargeStart) return;
            List<Line> lines = null;
            foreach (var line in LineManager.ActiveLines())
            {
                if (!line.IsCavalry || !line.Mounted || line.Orphaned || line.Ended || line.Owner == null || line.Owner.IsAi) continue;
                if (line.Mode == LineMode.Charge || line.Mode == LineMode.Dispersing || RaiseRules.ChargeWait(line, now) > 0) continue;
                var officer = Players.Get(line.Owner.PlayerId);
                if (officer == null || !officer.Alive || !officer.TryGetPosition(out var op)) continue;
                lines = lines ?? LineManager.ActiveLines();
                if (!EnemyLineNear(lines, line.Faction, op, out var foe)) continue;
                CmdLog.Info("Escadron de " + line.Owner.Name + " : contact à moins de " + ServerConsole.Num(EngageDistance) + " m, charge automatique.");
                ServerConsole.Private(line.Owner.PlayerId, "Contact : votre escadron charge. | Contact: your squadron charges.");
                line.Charge(foe, now);
            }
        }

        // Bot vivant ou officier d'une ligne ennemie à moins de EngageDistance m (au sol) de pos.
        private static bool EnemyLineNear(List<Line> lines, int faction, Vector3 pos, out Vector3 foe)
        {
            var r2 = EngageDistance * EngageDistance;
            foreach (var l in lines)
            {
                if (l.Ended || l.Faction == faction || l.Faction == GameIds.FactionCountry.None) continue;
                foreach (var b in l.Bots)
                    if (b.Alive && b.PlayerId >= 0 && b.TryGetPosition(out foe) && Line.Flat(foe - pos).sqrMagnitude <= r2) return true;
                var o = l.Owner != null ? Players.Get(l.Owner.PlayerId) : null;
                if (o != null && o.Alive && o.TryGetPosition(out foe) && Line.Flat(foe - pos).sqrMagnitude <= r2) return true;
            }
            foe = Vector3.zero;
            return false;
        }

        /// <summary>Vrai joueur apparu à cheval : s'il dépasse la part de cavalerie de son camp, il est tué et prévenu.</summary>
        public static void OnPlayerSpawned(PlayerInfo p)
        {
            if (PlayersPerRider <= 0 || p.IsBot || !GameIds.IsCavalry(p.Class) || p.IsAdmin) return;
            var players = 0;
            var riders = 0;
            foreach (var o in Players.All)
            {
                if (o.IsBot || o.Faction != p.Faction) continue;
                players++;
                if (o.Id != p.Id && o.Alive && GameIds.IsCavalry(o.Class)) riders++;
            }
            var allowed = Mathf.Max(1, Mathf.CeilToInt(players / (float)PlayersPerRider));
            if (riders < allowed) return;
            ServerConsole.Private(p.Id, "Cavalerie complète pour votre camp (" + allowed + " cavalier(s) pour " + players
                                        + " joueurs, 1 pour " + PlayersPerRider + ") : reprenez en Officier, une ligne de bots vous attend.");
            ServerConsole.Slay(p.Id);
            CmdLog.Info(p.Name + " : cavalerie complète (" + riders + "/" + allowed + "), renvoyé au choix de classe.");
        }
    }
}
