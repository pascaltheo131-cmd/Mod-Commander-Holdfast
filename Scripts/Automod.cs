using System.Collections.Generic;
using UnityEngine;

namespace HoldfastCommander
{
    /// <summary>
    /// Automod du mod (lot A), à la place de celui du jeu : il compte les bots du mod comme voisins de ligne.
    /// 1. tir près de sa ligne (FOL) ; 2. charge générale ; 3. artillerie (début des tirs, contre-batterie) ; 4. annonces programmées.
    /// Tout est désactivé tant que la configuration ne l'active pas. Les infractions passent par Discipline.
    /// </summary>
    public static class Automod
    {
        // ---- Réglages ----
        /// <summary>Tir près d'une ligne (CMD:fol) : un joueur (sauf canonnier et cavalier) ne tire qu'à moins de FolRadius m
        /// (CMD:fol_rayon) d'un bot d'une ligne de son camp (la sienne ou une autre). Camp sans ligne de bots : règle sans objet.</summary>
        public static bool FolEnabled;
        public static float FolRadius = 5f;
        /// <summary>Gifle admin à chaque tir hors ligne (CMD:fol_gifle, dégâts ; 0 = aucune), en plus de l'échelle des sanctions :
        /// interrompt le joueur dès le premier tir (vu en jeu : avertir puis public laissaient tirer), z102.</summary>
        public static int FolSlap = 10;
        /// <summary>FIC, tir en mêlée (CMD:fic) : pas de tir pour l'officier ni les joueurs à moins de FolRadius m d'une ligne de leur
        /// camp dont un bot se bat ; ordres de tir de cette ligne refusés. Sanction : gifle FolSlap + échelle (z105).</summary>
        public static bool FicEnabled;
        /// <summary>Tir empêché (CMD:tir_empeche) : un joueur qui épaule alors que FOL, FIC ou la charge générale le lui interdit voit
        /// sa visée interrompue par une gifle de 1 dégât avant le coup (z108 ; z106 rangeait l'arme et bloquait le personnage). La sanction au tir reste pour les coups partis quand même.</summary>
        public static bool PreventShots = true;
        /// <summary>Instant (s de manche) de la charge générale, 0 = jamais au temps.</summary>
        public static float ChargeTime;
        /// <summary>Part (%) d'humains vivants sous laquelle la charge part, 0 = jamais.</summary>
        public static float ChargePercent;
        /// <summary>Humains en jeu nécessaires au déclenchement par pourcentage.</summary>
        public static int ChargeMinPlayers = 10;
        /// <summary>Pas de déclenchement au pourcentage avant ce temps de manche (CMD:charge_generale_pourcent_debut, s) : en début de
        /// manche les joueurs à l'écran d'apparition comptent comme morts (vu en jeu : « 3/13 vivants » à 2 min), z104.</summary>
        public static float ChargePercentStart = 300f;
        /// <summary>Compte à rebours annoncé avant la charge (s).</summary>
        public static float ChargeDelay = 30f;
        /// <summary>Début des tirs d'artillerie (s de manche), 0 = le mod n'y touche pas.</summary>
        public static float ArtyStart;
        /// <summary>Contre-batterie interdite avant cet instant (s de manche), 0 = permise.</summary>
        public static float ArtyOnArty;
        private static readonly SortedDictionary<int, KeyValuePair<float, string>> Announces = new SortedDictionary<int, KeyValuePair<float, string>>();

        // ---- État de la manche ----
        public static bool GeneralChargeActive { get; private set; }
        private static float _chargeAt = -1f;
        private static float _nextCountdown;
        private static float _nextCheck;
        private static bool _artyBlocked, _artyReleased, _artyTouched, _cavalryCapped;
        private static readonly HashSet<int> AnnouncesDone = new HashSet<int>();
        private static bool _registered;

        private const float ArtyBlockDelay = 3f;

        public static void Register()
        {
            if (_registered) return;
            _registered = true;
            CommanderConfig.ExtraApply.Add(Apply);
        }

        private static bool Apply(string key, string value)
        {
            if (key.StartsWith("annonce") && int.TryParse(key.Substring(7), out var n) && n >= 1 && n <= 10)
            {
                var i = value.IndexOf(':');
                if (string.IsNullOrWhiteSpace(value) || value.Trim() == "off") Announces.Remove(n);
                else if (i > 0 && float.TryParse(value.Substring(0, i).Trim(), System.Globalization.NumberStyles.Float,
                             System.Globalization.CultureInfo.InvariantCulture, out var at) && at >= 0f)
                    Announces[n] = new KeyValuePair<float, string>(at, value.Substring(i + 1).Trim());
                else CmdLog.Info("Annonce " + n + " ignorée : format <secondes>:<texte>.");
                return true;
            }
            switch (key)
            {
                case "fol": FolEnabled = CommanderConfig.ParseBool(key, value, FolEnabled); return true;
                case "fol_rayon": FolRadius = CommanderConfig.ParseFloat(key, value, 0.5f, 50f, FolRadius); return true;
                case "fol_gifle": FolSlap = CommanderConfig.ParseInt(key, value, 0, 100, FolSlap); return true;
                case "fic": FicEnabled = CommanderConfig.ParseBool(key, value, FicEnabled); return true;
                case "tir_empeche": case "tir_empêché": PreventShots = CommanderConfig.ParseBool(key, value, PreventShots); return true;
                // Ancienne règle (voisins de n'importe quelle classe, z77 et avant) : clés encore présentes dans les configs, ignorées.
                case "fol_min": case "fol_exempt": return true;
                case "charge_generale_temps": ChargeTime = CommanderConfig.ParseFloat(key, value, 0f, 36000f, ChargeTime); return true;
                case "charge_generale_pourcent": ChargePercent = CommanderConfig.ParseFloat(key, value, 0f, 100f, ChargePercent); return true;
                case "charge_generale_min": ChargeMinPlayers = CommanderConfig.ParseInt(key, value, 1, 500, ChargeMinPlayers); return true;
                case "charge_generale_pourcent_debut": ChargePercentStart = CommanderConfig.ParseFloat(key, value, 0f, 7200f, ChargePercentStart); return true;
                case "charge_generale_delai": ChargeDelay = CommanderConfig.ParseFloat(key, value, 0f, 300f, ChargeDelay); return true;
                case "arty_debut": ArtyStart = CommanderConfig.ParseFloat(key, value, 0f, 36000f, ArtyStart); return true;
                case "arty_contre_arty": ArtyOnArty = CommanderConfig.ParseFloat(key, value, 0f, 36000f, ArtyOnArty); return true;
            }
            return false;
        }

        /// <summary>Nouvelle manche : rien ne reste de la précédente (les commandes de rétablissement partent au Tick).</summary>
        public static void ResetRound()
        {
            GeneralChargeActive = false;
            _chargeAt = -1f;
            _nextCountdown = 0f;
            _nextCheck = 0f;
            _artyBlocked = false;
            _artyReleased = false;
            AnnouncesDone.Clear();
        }

        public static void Tick(float now)
        {
            var t = RoundTime.Elapsed;
            TickArty(t);
            if (!CommanderConfig.Naval) TickCharge(now, t);
            foreach (var kv in Announces)
            {
                if (AnnouncesDone.Contains(kv.Key) || t < kv.Value.Key) continue;
                AnnouncesDone.Add(kv.Key);
                if (kv.Value.Value.Length > 0) ServerConsole.Broadcast(kv.Value.Value);
            }
        }

        private static void SetArty(bool allowed)
        {
            ServerConsole.Execute("set allowArtyFiring " + (allowed ? "true" : "false"), "Artillerie");
        }

        private static void TickArty(float t)
        {
            if (_artyBlocked || t < ArtyBlockDelay) return;
            _artyBlocked = true;
            if (_cavalryCapped)
            {
                // Chevaux ralentis par la charge générale de la manche précédente : vitesse rendue.
                ServerConsole.Execute("vehiclesManager forceCappedSpeed false", "Charge générale");
                _cavalryCapped = false;
            }
            // Manche navale : horaire d’artillerie sans objet (TickArtyRelease, sous TickCharge, n’y tourne pas), z109.
            var start = CommanderConfig.Naval ? 0f : ArtyStart;
            if (start > 0f)
            {
                SetArty(false);
                _artyTouched = true;
                CmdLog.Info("Artillerie interdite jusqu'à " + ArtyStart + " s.");
            }
            else if (_artyTouched)
            {
                // Interdite à la manche précédente (charge générale) : rendue.
                SetArty(true);
                _artyTouched = false;
            }
            if (start <= 0f) _artyReleased = true;
        }

        /// <summary>Tir d'artillerie ouvert (horaire CMD:arty_debut passé, pas de charge générale) : lu par le pointeur bot.</summary>
        public static bool ArtyOpen => _artyReleased && !GeneralChargeActive;

        private static void TickArtyRelease(float t)
        {
            if (_artyReleased || !_artyBlocked || t < ArtyStart) return;
            _artyReleased = true;
            if (GeneralChargeActive) return;
            SetArty(true);
            ServerConsole.Broadcast("L'artillerie peut ouvrir le feu.");
            CmdLog.Info("Artillerie autorisée.");
        }

        private static void TickCharge(float now, float t)
        {
            TickArtyRelease(t);
            if (GeneralChargeActive) return;
            if (_chargeAt < 0f)
            {
                if (now < _nextCheck) return;
                _nextCheck = now + 1f;
                string why = null;
                if (ChargeTime > 0f && t >= ChargeTime - ChargeDelay) why = "temps";
                else if (ChargePercent > 0f && t >= ChargePercentStart)
                {
                    // Par camp (règle affichée : « quand un camp a moins de N % de joueurs en vie ») ; ChargeMinPlayers = humains en jeu.
                    int total = 0;
                    var camps = new System.Collections.Generic.Dictionary<int, int[]>();
                    foreach (var p in Players.All)
                    {
                        if (p.IsBot || LineManager.IsOurBot(p.Id) || p.Faction == GameIds.FactionCountry.None) continue;
                        total++;
                        if (!camps.TryGetValue(p.Faction, out var c)) camps[p.Faction] = c = new int[2];
                        c[0]++;
                        if (p.Alive) c[1]++;
                    }
                    if (total >= ChargeMinPlayers)
                        foreach (var kv in camps)
                            if (kv.Value[0] >= 2 && kv.Value[1] * 100f < ChargePercent * kv.Value[0])
                            {
                                why = "camp " + kv.Key + " : " + kv.Value[1] + "/" + kv.Value[0] + " vivants";
                                break;
                            }
                }
                if (why == null) return;
                _chargeAt = now + ChargeDelay;
                _nextCountdown = now;
                CmdLog.Info("Charge générale dans " + ChargeDelay + " s (" + why + ").");
            }
            if (now >= _chargeAt)
            {
                StartCharge(now);
                return;
            }
            if (now < _nextCountdown) return;
            var left = Mathf.CeilToInt(_chargeAt - now);
            ServerConsole.Broadcast("Charge générale dans " + left + " s !");
            _nextCountdown = now + (left > 10 ? 10f : 5f);
        }

        private static void StartCharge(float now)
        {
            GeneralChargeActive = true;
            ServerConsole.Broadcast("CHARGE GÉNÉRALE ! Mêlée seulement : pied à terre, pistolets et artillerie interdits.");
            CmdLog.Info("Charge générale.");
            // All Charge du jeu (commande admin « ac », délai 0) : le jeu interdit lui-même le tir aux mousquets.
            ServerConsole.Execute("ac 0", "Charge générale");
            SetArty(false);
            _artyTouched = true;
            ServerConsole.Execute("vehiclesManager forceCappedSpeed true", "Charge générale");
            ServerConsole.Execute("vehiclesManager cappedSpeed 2", "Charge générale");
            _cavalryCapped = true;
            // Lignes des joueurs : mêlée, toujours aux ordres de l'officier (cavaliers à pied). Lignes IA : elles chargent.
            foreach (var line in LineManager.ActiveLines())
            {
                if (line.Ended || line.IsCrew || line.IsNaval || line.Mode == LineMode.Dispersing) continue;
                if (line.Owner.IsAi) line.Charge(null, now);
                else line.EnterMeleeMode(now);
            }
            // Vrais cavaliers : pied à terre (ils peuvent remonter, l'allure reste plafonnée au trot).
            foreach (var p in Players.All)
                if (!p.IsBot && p.Alive && GameIds.IsCavalry(p.Class)) BotCommands.Dismount(p.Id);
        }

        /// <summary>Tir d'un humain : loin de toute ligne de bots de son camp, et pistolet pendant la charge générale.</summary>
        public static void OnShoot(int playerId, bool dryShot)
        {
            if (dryShot) return;
            var p = Players.Get(playerId);
            var why = ShotForbidden(p, out var slap);
            if (why == null) return;
            if (slap && FolSlap > 0) Discipline.Slap(playerId, FolSlap, why);
            Discipline.Offend(playerId, why);
        }

        /// <summary>
        /// Tir interdit à ce joueur maintenant (pistolet en charge générale, FIC, FOL) : la raison, sinon null. slap : règle
        /// sanctionnée par la gifle (FIC, FOL). Règles de ligne terrestres : rien en manche navale.
        /// </summary>
        private static string ShotForbidden(PlayerInfo p, out bool slap)
        {
            slap = false;
            if (CommanderConfig.Naval || p == null || p.IsBot || !p.Alive) return null;
            if (GeneralChargeActive && p.Weapon != null && p.Weapon.IndexOf("Pistol", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "tir au pistolet pendant la charge générale";
            if (!p.TryGetPosition(out var pos)) return null;
            slap = true;
            if (FicEnabled && p.Class != GameIds.PlayerClass.Cannoneer
                && LineManager.AlliedLineInMelee(p.Id, p.Faction, pos, FolRadius) is Line melee)
                return "tir pendant la mêlée de la ligne de " + melee.Owner.Name;
            // FOL : canonniers et cavaliers libres de tirer.
            if (!FolEnabled || p.Class == GameIds.PlayerClass.Cannoneer || GameIds.IsCavalry(p.Class)) return null;
            if (LineManager.NearAlliedLine(p.Faction, pos, FolRadius, out var anyLine) || !anyLine) return null;
            return "tir à plus de " + ServerConsole.Num(FolRadius) + " m d'une ligne de bots de votre camp";
        }

        private static readonly Dictionary<int, float> AimWarned = new Dictionary<int, float>();

        /// <summary>
        /// Joueur qui épaule (StartAimingFirearm dans son paquet) alors que le tir lui est interdit : gifle admin de 1 dégât qui
        /// interrompt la visée avant le coup, z108. Plus de « switchWeapon Unarmed » (z106) : imposé côté serveur à un humain, il
        /// désynchronisait son client (personnage bloqué, vu en jeu). Admins exemptés.
        /// </summary>
        public static void OnHumanAim(int playerId, float now)
        {
            if (!PreventShots) return;
            var p = Players.Get(playerId);
            if (p == null || p.IsAdmin) return;
            var why = ShotForbidden(p, out _);
            if (why == null) return;
            if (AimWarned.TryGetValue(playerId, out var last) && now - last < 1f) return;
            AimWarned[playerId] = now;
            Discipline.Slap(playerId, 1, "Tir interdit : " + why);
            CmdLog.Info(p.Name + " épaule : " + why + ", visée interrompue (gifle).");
            ServerConsole.Private(playerId, "Tir interdit : " + why + ". | Firing not allowed here.");
        }

        /// <summary>Contre-batterie trop tôt : Cannoneer tué par un Cannoneer adverse. Rien en manche navale (z109).</summary>
        public static void OnKill(int killerId, int victimId)
        {
            if (CommanderConfig.Naval || ArtyOnArty <= 0f || RoundTime.Elapsed >= ArtyOnArty) return;
            var k = Players.Get(killerId);
            var v = Players.Get(victimId);
            if (k == null || v == null || k.IsBot || k.Faction == v.Faction) return;
            if (k.Class != GameIds.PlayerClass.Cannoneer || v.Class != GameIds.PlayerClass.Cannoneer) return;
            Discipline.Offend(killerId, "contre-batterie avant " + Mathf.RoundToInt(ArtyOnArty) + " s");
        }
    }
}
