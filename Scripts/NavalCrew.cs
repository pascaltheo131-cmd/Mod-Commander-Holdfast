using System.Collections.Generic;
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
            s.Crew = LineManager.RaiseNavalCrew(s, p, Naval.WantGunners(s), Naval.WantRepairers(s));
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

        /// <summary>Bot d'équipage apparu (LineManager.OnPlayerSpawned) : téléporté une fois à un poste libre de son rôle sur le navire.</summary>
        public static void OnBotSpawned(Bot b, float now)
        {
            var s = b.Line.Ship;
            if (s == null || !Naval.Ships.ContainsKey(s.Id)) return;
            if (TryPost(s, b, out var post)) ServerConsole.TeleportToPosition(b.PlayerId, post);
            else if (s.Body != null) ServerConsole.TeleportToPosition(b.PlayerId, s.Body.transform.position + Vector3.up * 2f);
            if (s.BindStart < 0f && !s.BindDone)
            {
                s.BindStart = now + BindDelay;
                s.NextBindAt = s.BindStart;
            }
        }

        // Poste du rôle sans autre bot vivant à moins de 1 m : canonnier 1 m en retrait de l'affût, réparateur sur son point,
        // musicien à 1,5 m sur le côté de la barre (pas sur le capitaine). Faux si le navire n'a pas de poste pour ce rôle.
        public static bool TryPost(Ship s, Bot b, out Vector3 post)
        {
            post = Vector3.zero;
            var spots = new System.Collections.Generic.List<Vector3>();
            if (b.NavalRole == NavalRole.Gunner)
                foreach (var t in s.GunSpots) if (t != null) spots.Add(Naval.GunPost(t) + Vector3.up * 0.5f);
            if (b.NavalRole == NavalRole.Repairer)
                foreach (var t in s.RepairSpots) if (t != null) spots.Add(t.position + Vector3.up * 0.5f);
            if (b.NavalRole == NavalRole.Musician && s.Wheel != null && s.Body != null)
                spots.Add(s.Wheel.position + s.Body.transform.right * 1.5f + Vector3.up * 0.5f);
            if (spots.Count == 0) return false;
            // Départ au rang du bot dans son rôle (apparitions simultanées : positions pas encore à jour), puis premier libre.
            var start = 0;
            foreach (var o in b.Line.Bots) { if (o == b) break; if (o.NavalRole == b.NavalRole) start++; }
            for (var k = 0; k < spots.Count; k++)
            {
                var p = spots[(start + k) % spots.Count];
                var taken = false;
                foreach (var o in b.Line.Bots)
                    if (o != b && o.Alive && o.TryGetPosition(out var op) && (op - p).sqrMagnitude < 1f) { taken = true; break; }
                if (!taken) { post = p; return true; }
            }
            post = spots[start % spots.Count]; // plus de bots que de postes
            return true;
        }

        public static void Tick(float now)
        {
            if (!CommanderConfig.Naval || !CommanderConfig.IsEnabled || LineManager.RoundOver || Naval.Ships.Count == 0) return;
            foreach (var s in Naval.Ships.Values)
            {
                if (!HasCrew(s)) continue;
                TickRespawn(s, now);
                TickGunners(s, now);
                TickRepairers(s, now);
                TickMelee(s, now);
                TickBind(s, now);
                TickOverboard(s, now);
            }
        }

        // Bot d'équipage à plus de OverboardDistance m du centre du navire (tombé à l'eau, ou apparu ailleurs alors que le navire
        // filait) : replacé à son poste, au plus une fois par OverboardRetry s (z88).
        // 30 m comme ShipOfPlayer : à 22 m, Augustin Simon #29 était « replacé » toutes les 3 s à 22,0 m (poste ou pont jusque-là), z91.
        private const float OverboardDistance = 30f;
        private const float OverboardRetry = 3f;
        private static readonly Dictionary<Bot, float> _overboardAt = new Dictionary<Bot, float>();
        private static readonly Dictionary<Bot, int> _overboardTries = new Dictionary<Bot, int>();
        private const int OverboardMaxTries = 5; // la téléportation restait sans effet sur certains (Stephen Martin #19 à 71 m), z92

        private static void TickOverboard(Ship s, float now)
        {
            if (s.Body == null) return;
            var centre = s.Body.transform.position;
            foreach (var b in s.Crew.Bots)
            {
                if (!b.Alive || b.PlayerId < 0 || !b.TryGetPosition(out var pos)) continue;
                if (b.Movement is NavalMeleeTask m && m.Deck != s) continue; // à l abordage : TickMelee le ramène
                var d = Line.Flat(pos - centre).magnitude;
                if (d <= OverboardDistance) { _overboardTries.Remove(b); continue; }
                _overboardTries.TryGetValue(b, out var tries);
                if (tries >= OverboardMaxTries) continue;
                if (_overboardAt.TryGetValue(b, out var last) && now - last < OverboardRetry) continue;
                _overboardAt[b] = now;
                _overboardTries[b] = tries + 1;
                var to = TryPost(s, b, out var post) && Line.Flat(post - centre).magnitude < OverboardDistance ? post : centre + Vector3.up * 2f;
                ServerConsole.TeleportToPosition(b.PlayerId, to + Vector3.up * 0.5f);
                CmdLog.Info("[NAV] " + b.Name + " #" + b.PlayerId + " à " + ServerConsole.Num(d) + " m du navire " + s.Id
                    + " (hauteur " + ServerConsole.Num(pos.y - centre.y) + " m) : replacé à bord"
                    + (tries + 1 >= OverboardMaxTries ? " (dernier essai)." : "."));
            }
        }

        // Manquants (morts, places abandonnées) remplacés NavalRespawn s après le premier manque, tous ensemble, sous le plafond de bots.
        private static void TickRespawn(Ship s, float now)
        {
            if (!Missing(s.Crew, Naval.WantGunners(s), Naval.WantRepairers(s), out var role)) { s.ShortSince = -1f; return; }
            if (s.ShortSince < 0f) { s.ShortSince = now; return; }
            if (!NavalRules.RespawnDue(s.ShortSince, now, CommanderConfig.NavalRespawn)) return;
            // Bordée : tous les morts du même moment repartent ensemble (Missing compte les demandes déjà en file).
            do
            {
                if (!LineManager.AddNavalBot(s.Crew, role)) return; // plafond : nouvel essai à l'image suivante
                CmdLog.Info("[NAV] Navire " + s.Id + " : remplaçant demandé (" + role + ").");
            } while (Missing(s.Crew, Naval.WantGunners(s), Naval.WantRepairers(s), out role));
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

        // ---- Canonniers et ordres du capitaine ----

        /// <summary>Tir dégagé : un navire ennemi dans l'arc et à portée, sans navire allié plus près dans l'arc.</summary>
        public static bool EnemyInArc(Ship s, NavalCannon c, bool checkSide = true)
        {
            if (c.Body == null) return false;
            // Seul le bord choisi par le capitaine tire (z94).
            if (checkSide && s.Body != null && !NavalRules.SideAllows(Naval.ActiveSide(s), Vector3.Dot(c.Axis, s.Body.transform.right))) return false;
            var enemies = new System.Collections.Generic.List<Vector3>();
            var allies = new System.Collections.Generic.List<Vector3>();
            foreach (var o in Naval.Ships.Values)
            {
                if (o == s || o.Body == null) continue;
                if (NavalRules.IsEnemy(s.Faction, o.Faction)) enemies.Add(o.Body.transform.position);
                else if (o.Faction == s.Faction) allies.Add(o.Body.transform.position);
            }
            return NavalRules.ClearShot(c.Body.position, c.Axis, CommanderConfig.NavalArc, CommanderConfig.NavalRange, enemies, allies);
        }

        /// <summary>Navire ennemi le plus proche dans l'arc du canon (position de sa coque), comme EnemyInArc mais sans le contrôle des alliés.</summary>
        public static bool TryTarget(Ship s, NavalCannon c, out Vector3 target)
        {
            target = Vector3.zero;
            if (c.Body == null) return false;
            var enemies = new System.Collections.Generic.List<Vector3>();
            foreach (var o in Naval.Ships.Values)
                if (o != s && o.Body != null && NavalRules.IsEnemy(s.Faction, o.Faction)) enemies.Add(o.Body.transform.position);
            var i = NavalRules.NearestInArc(c.Body.position, c.Axis, CommanderConfig.NavalArc, CommanderConfig.NavalRange, enemies);
            if (i < 0) return false;
            target = enemies[i];
            return true;
        }

        /// <summary>Ordre du menu capitaine (OnOfficerOrderStart). 20 = bordée, 29 = à volonté, 30 = cessez-le-feu ; les autres sans effet.</summary>
        public static void OnCaptainOrder(int captainId, int order, float now)
        {
            var p = Players.Get(captainId);
            if (p == null || p.IsBot || !p.Alive || p.Class != GameIds.PlayerClass.NavalCaptain) return;
            var s = Naval.ShipOfPlayer(p);
            if (s == null || s.Faction != p.Faction) return;
            if ((order == 19 || order == 20 || order == 29) && s.Body != null)
                s.Side = p.CameraForward.sqrMagnitude > 0.1f ? NavalRules.LookSide(Vector3.Dot(p.CameraForward, s.Body.transform.right)) : 0;
            if (order == 19) { CmdLog.Info("[NAV] Navire " + s.Id + " : ordre 19, " + Naval.SideName(s.Side) + "."); return; }
            if (order == 22)
            {
                s.BoardingUntil = now + BoardingWindow;
                CmdLog.Info("[NAV] Navire " + s.Id + " : ordre d abordage (" + BoardingWindow + " s).");
                return;
            }
            if (order == 29 || order == 30)
            {
                s.FireMode = order == 29 ? FireMode.AtWill : FireMode.Hold;
                foreach (var c in s.Cannons) c.Fire = false;
            }
            else if (order == 20)
            {
                var n = 0;
                foreach (var c in s.Cannons)
                {
                    // Bord vérifié au moment du tir : à l'ordre, le jeu n'a peut-être pas encore posé le nouveau bord.
                    c.Fire = c.Ready && c.HumanId < 0 && EnemyInArc(s, c, false);
                    if (c.Fire) n++;
                }
                s.FireMode = n > 0 ? FireMode.Volley : FireMode.Hold;
            }
            else return;
            CmdLog.Info("[NAV] Navire " + s.Id + " : ordre " + order + ", mode " + s.FireMode + ", " + Naval.SideName(Naval.ActiveSide(s)) + ".");
        }

        // Un canon lié par canonnier vivant ; un remplaçant reprend le canon du mort. Fin de bordée : retour à Hold.
        private static void TickGunners(Ship s, float now)
        {
            var volley = false;
            // Canons du bord choisi d'abord : sur la frégate (50 canons, 25 canonniers) l'équipage change de bord avec le capitaine.
            var side = Naval.ActiveSide(s);
            var order = new System.Collections.Generic.List<NavalCannon>(s.Cannons);
            if (side != 0 && s.Body != null) order.Sort((x, y) => Allowed(s, y, side).CompareTo(Allowed(s, x, side)));
            foreach (var c in order)
            {
                if (c.Fire) volley = true;
                if (c.Body == null || (c.Gunner != null && c.Gunner.Alive && s.Crew.Bots.Contains(c.Gunner))) continue;
                c.Gunner = null;
                c.Ready = false;
                c.Fire = false;
                foreach (var b in s.Crew.Bots)
                {
                    if (b.NavalRole != NavalRole.Gunner || !b.Alive || b.PlayerId < 0 || IsAssigned(s, b)) continue;
                    c.Gunner = b;
                    b.SetMovement(new NavalGunnerTask(s, c), now);
                    break;
                }
            }
            if (s.FireMode == FireMode.Volley && !volley) s.FireMode = FireMode.Hold;
            if (s.FireMode == FireMode.AtWill && now >= s.NextAtWillAt) PickAtWill(s, now);
            if (side != 0) MoveToSide(s, side, now);
        }

        // Feu à volonté : toutes les 0,5 s, quelques canons prêts tirés au hasard (1 à 1 + un quart des prêts), jamais tout le bord d'un coup (z114).
        private static void PickAtWill(Ship s, float now)
        {
            s.NextAtWillAt = now + 0.5f;
            var ready = s.Cannons.FindAll(c => c.Ready && !c.Fire && c.HumanId < 0 && EnemyInArc(s, c));
            if (ready.Count == 0) return;
            for (var n = Random.Range(1, 2 + ready.Count / 4); n > 0; n--)
            {
                var i = Random.Range(0, ready.Count);
                ready[i].Fire = true;
                ready.RemoveAt(i);
            }
        }

        private static bool Allowed(Ship s, NavalCannon c, int side) =>
            c.Body != null && s.Body != null && NavalRules.SideAllows(side, Vector3.Dot(c.Axis, s.Body.transform.right));

        // Un canonnier par image passe d'un canon de l'autre bord à un canon libre du bord choisi (il quitte sa pièce en gardant son boulet).
        private static void MoveToSide(Ship s, int side, float now)
        {
            var allowed = new System.Collections.Generic.List<bool>();
            var manned = new System.Collections.Generic.List<bool>();
            foreach (var c in s.Cannons)
            {
                allowed.Add(Allowed(s, c, side));
                manned.Add(c.Gunner != null && c.Gunner.Alive && c.HumanId < 0 && !c.Fire && !(c.Gunner.Movement is NavalMeleeTask));
            }
            NavalRules.Reassign(allowed, manned, out var from, out var to);
            if (from < 0) return;
            var b = s.Cannons[from].Gunner;
            s.Cannons[from].Gunner = null;
            s.Cannons[from].Ready = false;
            s.Cannons[to].Gunner = b;
            s.Cannons[to].Ready = false;
            b.SetMovement(new NavalGunnerTask(s, s.Cannons[to]), now);
            if (s.SideLogged != side) { s.SideLogged = side; CmdLog.Info("[NAV] Navire " + s.Id + " : canonniers vers " + Naval.SideName(side) + "."); }
        }

        // ---- Abordage et défense (z113) ----

        private const float BoardingWindow = 90f;  // durée de l ordre 22
        // shortcut: bord à bord = centres à moins de 25 m (frégates côte à côte ~15 m), régler si l abordage part de trop loin.
        private const float AlongsideDistance = 25f;
        private const float DefendRadius = 10f;
        private const float CalmDelay = 4f;

        private static bool Alongside(Ship a, Ship b) =>
            a.Body != null && b != null && b.Body != null && Naval.Ships.ContainsKey(b.Id)
            && Line.Flat(a.Body.transform.position - b.Body.transform.position).magnitude <= AlongsideDistance;

        private static Ship EnemyAlongside(Ship s)
        {
            foreach (var o in Naval.Ships.Values)
                if (o != s && NavalRules.IsEnemy(s.Faction, o.Faction) && Alongside(s, o)) return o;
            return null;
        }

        // Ordre 22 + navire ennemi bord à bord : les canonniers sautent à bord et se battent. Ennemi sur notre pont : canonniers et
        // réparateurs à moins de DefendRadius le chargent. Plus d ennemi depuis CalmDelay s (ou navires séparés) : retour au poste.
        private static void TickMelee(Ship s, float now)
        {
            var target = s.BoardingUntil > now ? EnemyAlongside(s) : null;
            var foes = new List<Vector3>();
            foreach (var p in Players.All)
                if (p.Alive && NavalRules.IsEnemy(s.Faction, p.Faction) && p.TryGetPosition(out var fp) && Naval.ShipOfPlayer(p) == s) foes.Add(fp);
            foreach (var b in s.Crew.Bots)
            {
                if (!b.Alive || b.PlayerId < 0 || b.NavalRole == NavalRole.Musician || !b.TryGetPosition(out var pos)) continue;
                if (b.Movement is NavalMeleeTask m)
                {
                    var away = m.Deck != s;
                    var lost = away && (!Alongside(s, m.Deck) || Line.Flat(pos - m.Deck.Body.transform.position).magnitude > 30f);
                    if (!lost && (m.CalmSince < 0f || now - m.CalmSince < CalmDelay)) continue;
                    if (away && !lost) s.BoardingUntil = -1f; // pont ennemi nettoyé : abordage terminé
                    Resume(s, b, away, now);
                    continue;
                }
                if (target != null && b.NavalRole == NavalRole.Gunner)
                {
                    var t = target.Body.transform.position;
                    var toUs = Line.Flat(s.Body.transform.position - t);
                    var land = t + (toUs.sqrMagnitude > 0.01f ? toUs.normalized * 3f : Vector3.zero) + Vector3.up * 2f;
                    b.SetMovement(new NavalMeleeTask(target, 40f), now);
                    ServerConsole.TeleportToPosition(b.PlayerId, land);
                    continue;
                }
                foreach (var f in foes)
                    if (Line.Flat(f - pos).magnitude <= DefendRadius) { b.SetMovement(new NavalMeleeTask(s, DefendRadius + 5f), now); break; }
            }
        }

        // Retour au rôle : canonnier sur son canon (TickGunners en donne un s il n en a plus), réparateur repris par TickRepairers.
        private static void Resume(Ship s, Bot b, bool teleportHome, float now)
        {
            if (teleportHome && TryPost(s, b, out var post)) ServerConsole.TeleportToPosition(b.PlayerId, post);
            foreach (var c in s.Cannons)
                if (c.Gunner == b) { b.SetMovement(new NavalGunnerTask(s, c), now); return; }
            b.SetMovement(new StandStillTask(), now);
        }

        // Un réparateur vivant porte toujours une tâche de réparation ; les parties dont le preneur est mort redeviennent libres.
        private static void TickRepairers(Ship s, float now)
        {
            foreach (var j in s.Repairs) if (j.Taker != null && !j.Taker.Alive) j.Taker = null;
            foreach (var b in s.Crew.Bots)
                if (b.NavalRole == NavalRole.Repairer && b.Alive && b.PlayerId >= 0 && !(b.Movement is NavalRepairTask) && !(b.Movement is NavalMeleeTask))
                    b.SetMovement(new NavalRepairTask(s), now);
        }

        private static bool IsAssigned(Ship s, Bot b)
        {
            foreach (var c in s.Cannons) if (c.Gunner == b) return true;
            return false;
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
