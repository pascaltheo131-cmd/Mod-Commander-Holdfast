using UnityEngine;

namespace HoldfastCommander
{
    /// <summary>
    /// Équipage de bots d'un navire (spec équipage naval) : créé quand un capitaine humain apparaît sur un navire sans équipage,
    /// chaque bot téléporté une fois à bord, morts remplacés après CommanderConfig.NavalRespawn s, retiré quand le navire coule.
    /// Inerte si !CommanderConfig.Naval.
    /// </summary>
    public static class NavalCrew
    {
        // Repérage des canons : premier envoi après l'arrivée à bord du premier bot, puis un id toutes les BindSpacing s.
        private const float BindDelay = 1.5f;
        private const float BindSpacing = 0.5f;
        private const float BindTimeout = 10f;

        /// <summary>Clé du propriétaire de l'équipage dans LineManager : négative, jamais l'id d'un joueur.</summary>
        public static int OwnerKey(int shipId) => -1000 - shipId;

        // Équipage en service : sa ligne est toujours enregistrée (un nettoyage du mod, fin de manche ou !cmd off, l'a oubliée sinon).
        private static bool HasCrew(Ship s) =>
            s.Crew != null && !s.Crew.Ended && LineManager.GetCommander(OwnerKey(s.Id)) == s.Crew.Owner;

        /// <summary>Rôle qui manque à l'équipage, bots en attente d'apparition compris ; faux s'il est complet.</summary>
        public static bool Missing(Line line, int gunners, int repairers, out NavalRole role)
        {
            int g = 0, r = 0, m = 0;
            Count(line, ref g, ref r, ref m);
            return NavalRules.TryMissing(g, r, m, gunners, repairers, out role);
        }

        private static void Count(Line line, ref int g, ref int r, ref int m)
        {
            foreach (var b in line.Bots)
            {
                if (b.NavalRole == NavalRole.Gunner) g++;
                else if (b.NavalRole == NavalRole.Repairer) r++;
                else m++;
            }
        }

        public static void OnPlayerSpawned(PlayerInfo p, float now)
        {
            if (!CommanderConfig.Naval || !CommanderConfig.IsEnabled || LineManager.RoundOver || p.IsBot || p.Class != GameIds.PlayerClass.NavalCaptain) return;
            var s = Naval.ShipOfPlayer(p);
            if (s == null || s.Cannons.Count == 0) return;
            // Le capitaine suivant hérite de l'équipage : jamais un deuxième.
            s.CaptainId = p.Id;
            if (HasCrew(s)) return;
            s.Crew = LineManager.RaiseNavalCrew(s, p, s.Cannons.Count, CommanderConfig.NavalRepairers);
            if (s.Crew == null)
            {
                CmdLog.Info("[NAV] Navire " + s.Id + " : plafond de bots atteint, pas d'équipage.");
                return;
            }
            s.ShortSince = -1f;
            s.BindStart = -1f;
            s.BindIndex = 0;
            s.BindDone = false;
            int g = 0, r = 0, m = 0;
            Count(s.Crew, ref g, ref r, ref m);
            CmdLog.Info("[NAV] Équipage du navire " + s.Id + " : " + g + " canonniers, " + r + " réparateurs, " + m + " musicien.");
        }

        /// <summary>Bot d'équipage apparu (LineManager.OnPlayerSpawned) : téléporté une fois sur le capitaine, sinon sur le navire.</summary>
        public static void OnBotSpawned(Bot b, float now)
        {
            var s = b.Line.Ship;
            if (s == null || !Naval.Ships.ContainsKey(s.Id)) return;
            var captain = Players.Get(s.CaptainId);
            if (captain != null && captain.Alive && Naval.ShipOfPlayer(captain) == s) ServerConsole.TeleportToPlayer(b.PlayerId, captain.Id);
            else if (s.Body != null) ServerConsole.TeleportToPosition(b.PlayerId, s.Body.transform.position + Vector3.up * 2f);
            if (s.BindStart < 0f && !s.BindDone)
            {
                s.BindStart = now + BindDelay;
                s.NextBindAt = s.BindStart;
            }
        }

        public static void Tick(float now)
        {
            if (!CommanderConfig.Naval || !CommanderConfig.IsEnabled || LineManager.RoundOver || Naval.Ships.Count == 0) return;
            foreach (var s in Naval.Ships.Values)
            {
                if (!HasCrew(s)) continue;
                TickRespawn(s, now);
                TickBind(s, now);
            }
        }

        // Manquants (morts, places abandonnées) remplacés NavalRespawn s après le premier manque, tous ensemble, sous le plafond de bots.
        private static void TickRespawn(Ship s, float now)
        {
            if (!Missing(s.Crew, s.Cannons.Count, CommanderConfig.NavalRepairers, out var role)) { s.ShortSince = -1f; return; }
            if (s.ShortSince < 0f) { s.ShortSince = now; return; }
            if (!NavalRules.RespawnDue(s.ShortSince, now, CommanderConfig.NavalRespawn)) return;
            // Bordée : tous les morts du même moment repartent ensemble (Missing compte les demandes déjà en file).
            do
            {
                if (!LineManager.AddNavalBot(s.Crew, role)) return; // plafond : nouvel essai à l'image suivante
                CmdLog.Info("[NAV] Navire " + s.Id + " : remplaçant demandé (" + role + ").");
            } while (Missing(s.Crew, s.Cannons.Count, CommanderConfig.NavalRepairers, out role));
            s.ShortSince = -1f;
        }

        // « Quitter » envoyé par un bot sur chaque canon non lié : le jeu rappelle OnInteractableObjectInteraction avec son GameObject
        // (Naval.OnInteraction le lie). Jamais vers un autre id (41 = la barre).
        private static void TickBind(Ship s, float now)
        {
            if (s.BindDone || s.BindStart < 0f || now < s.NextBindAt) return;
            if (Naval.AllCannonsBound(s) || now - s.BindStart >= BindTimeout)
            {
                s.BindDone = true;
                var k = 0;
                foreach (var c in s.Cannons) if (c.Body != null) k++;
                CmdLog.Info("[NAV] Navire " + s.Id + " : " + k + "/" + s.Cannons.Count + " canons reconnus.");
                return;
            }
            while (s.BindIndex < s.Cannons.Count && s.Cannons[s.BindIndex].Body != null) s.BindIndex++;
            if (s.BindIndex >= s.Cannons.Count) return;
            Bot sender = null;
            foreach (var b in s.Crew.Bots) if (b.Alive && b.PlayerId >= 0) { sender = b; break; }
            if (sender == null) return;
            BotCommands.InteractShip(sender.PlayerId, s.Cannons[s.BindIndex].ObjectId, s.Id, 4, 0);
            s.BindIndex++;
            s.NextBindAt = now + BindSpacing;
        }

        public static void Remove(Ship s) => Remove(s, "coulé");

        /// <summary>Retire l'équipage (kick de ses bots par EndAiLine, propriétaire désenregistré). Rien s'il est déjà oublié.</summary>
        public static void Remove(Ship s, string reason)
        {
            if (!HasCrew(s)) return;
            LineManager.EndAiLine(s.Crew, reason, Clock.Now);
            CmdLog.Info("[NAV] Équipage du navire " + s.Id + " retiré (" + reason + ").");
        }
    }
}
