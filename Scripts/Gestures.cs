using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace HoldfastCommander
{
    /// <summary>
    /// Gestes des bots (CMD:gestes) : au repos, sous le feu, quand une ligne ennemie cède. Ce sont les émotes du jeu : tous les
    /// joueurs les voient, sans mod client. Un geste ne part que sur un homme en place et sans action ; tout ordre le coupe.
    /// Choix et limites : docs/CONFIG.md, « Gestes des bots ».
    /// </summary>
    public static class Gestures
    {
        public const int SaluteMusket = 49, Pray = 51, Cower = 52, Point = 53, Wave = 54, Lookout = 86;

        private const float CheckInterval = 0.5f;
        private const int MaxPerLine = 3;
        private const float PerBotInterval = 60f;
        private const float EnemyDistance = 100f;
        private const float CalmTime = 20f;
        private const float DuckRadius = 4f;
        private const float DuckCooldown = 3f;
        private const int MaxDucks = 4;
        private const float CheerDistance = 100f;

        // Répétés pour peser plus. Le mousquet disparaît des mains pendant tous ces gestes, sauf le salut (choix du jeu).
        private static readonly int[] Idle = { SaluteMusket, SaluteMusket, Lookout, Lookout, Lookout, Point, Point, Wave };
        private static readonly List<Bot> Ready = new List<Bot>();
        private static float _next;
        private static Type _actionType;
        private static bool _unavailable;

        public static void Reset() => _next = 0f;

        // ---- Appel du jeu --------------------------------------------------------------------

        /// <summary>
        /// Commence un geste. La commande « playerAction » ne convient pas [CODE, uLinkStrictPlatformerCreator.HandleOwnerPacketActions] :
        /// sans StartGestureAnimation le geste n'atteint pas l'état diffusé aux clients, et avec, le paquet suivant du bot l'arrête.
        /// On appelle donc PlayerBase.ExecutePlayerAction par SendMessage, qui exige le vrai type de l'enum (un entier est refusé).
        /// </summary>
        public static void Play(Bot bot, int action)
        {
            Stop(bot);
            if (!bot.Alive) return;
            // Comme le jeu (CrouchingHitbox) : à genoux, la zone de touche s'abaisse aussi.
            if (Kneels(action)) Send(bot, GameIds.PlayerActions.StartCrouching);
            if (Send(bot, action)) bot.Gesture = action;
        }

        public static void Stop(Bot bot)
        {
            if (bot.Gesture == 0) return;
            var kneeling = Kneels(bot.Gesture);
            bot.Gesture = 0;
            if (!bot.Alive) return; // la mort efface déjà l'état
            Send(bot, GameIds.PlayerActions.StopGestureAnimation);
            if (kneeling) Send(bot, GameIds.PlayerActions.StopCrouching);
        }

        private static bool Kneels(int action) => action == Pray || action == Cower;

        /// <summary>Effet immédiat, contrairement à Bot.Act : un ordre donné juste après n'est pas annulé par la fin du geste.</summary>
        public static bool Send(Bot bot, int action)
        {
            if (_unavailable) return false;
            var body = bot.Info?.Body;
            if (body == null) return false;
            if (_actionType == null) _actionType = Type.GetType("HoldfastGame.PlayerActions, HoldfastEnums.Runtime");
            var player = body.GetComponent("ServerPlayerBase");
            if (_actionType == null || player == null)
            {
                _unavailable = true;
                CmdLog.Warn("Gestes des bots indisponibles : le jeu a changé (PlayerActions ou ServerPlayerBase introuvable).");
                return false;
            }
            player.SendMessage("ExecutePlayerAction", Enum.ToObject(_actionType, action), SendMessageOptions.RequireReceiver);
            return true;
        }

        // ---- Déclencheurs --------------------------------------------------------------------

        /// <summary>Ligne au repos : un geste de temps en temps, loin de l'ennemi et du feu.</summary>
        public static void Tick(float now)
        {
            if (!CommanderConfig.GesturesEnabled || now < _next) return;
            _next = now + CheckInterval;
            foreach (var line in LineManager.ActiveLines())
            {
                if (!Eligible(line) || now - line.LastHitAt < CalmTime) continue;
                var busy = 0;
                foreach (var b in line.Bots) if (b.Gesture != 0) busy++;
                if (busy >= MaxPerLine) continue;
                FindReady(line);
                // En moyenne un geste par homme toutes les PerBotInterval secondes.
                if (Random.value > Ready.Count * CheckInterval / PerBotInterval) continue;
                if (!line.TryGetCentroid(out var center) || LineManager.NearestEnemy(line.Faction, center, EnemyDistance) >= 0) continue;
                Ready[Random.Range(0, Ready.Count)].Enqueue(new GestureTask(Idle[Random.Range(0, Idle.Length)], 0f, 3f));
            }
        }

        /// <summary>Un homme de la ligne est touché ou tué en at : ses voisins se baissent, ou se recroquevillent si le moral est bas.</summary>
        public static void OnUnderFire(Line line, Vector3 at, bool killed, float now)
        {
            if (!CommanderConfig.GesturesEnabled || !Eligible(line) || now < line.NextDuckAt) return;
            line.NextDuckAt = now + DuckCooldown;
            FindReady(line);
            var ducks = 0;
            foreach (var b in Ready)
            {
                if (ducks >= MaxDucks) break;
                if (Random.value < 0.5f || !b.TryGetPosition(out var p) || Line.Flat(p - at).magnitude > DuckRadius) continue;
                ducks++;
                var delay = Random.Range(0f, 0.3f);
                if (killed && Morale.IsShaken(line) && Random.value < 0.3f)
                    b.Enqueue(new GestureTask(Random.value < 0.5f ? Pray : Cower, delay, 3.5f));
                else b.Enqueue(new DuckTask(delay, Random.Range(1f, 2f)));
            }
        }

        /// <summary>Une ligne cède : les lignes ennemies proches et au repos acclament.</summary>
        public static void OnLineBroken(Line broken)
        {
            if (!CommanderConfig.GesturesEnabled || !broken.TryGetCentroid(out var at)) return;
            foreach (var line in LineManager.ActiveLines())
            {
                if (line.Faction == broken.Faction || !Eligible(line)) continue;
                if (!line.TryGetCentroid(out var center) || Line.Flat(center - at).magnitude > CheerDistance) continue;
                FindReady(line);
                var shouts = 0;
                foreach (var b in Ready)
                {
                    if (Random.value < 0.5f) continue;
                    b.Enqueue(new GestureTask(GameIds.PlayerActions.PlayerGestureCheer, Random.Range(0.2f, 1.2f), 3f));
                    if (shouts++ < 3) b.Shout(GameIds.CharacterVoicePhrase.HurrahCheer);
                }
            }
        }

        /// <summary>Infanterie en formation, arrêtée, qui ne tire pas.</summary>
        public static bool Eligible(Line line) =>
            !line.Ended && !line.Celebrating && !line.IsNaval && !line.IsCrew && !line.IsCavalry && !line.IsMoving && !line.FireAtWill
            && (line.Mode == LineMode.Formed || line.Following) && !LineManager.RoundOver;

        private static void FindReady(Line line)
        {
            Ready.Clear();
            foreach (var b in line.Bots)
                if (b.Alive && b.PlayerId >= 0 && b.IsLineSoldier && b.Settled && b.Loaded && !b.Aiming && !b.Crouched && !b.WaitForStanding
                    && !b.Reloading && !b.BayonetBusy && !b.Parked && !b.GaveUp && b.Actions.Count == 0) Ready.Add(b);
        }
    }

    /// <summary>Geste bref. Il cède la place dès qu'une autre action attend ou que la ligne bouge ou tire (un ordre vide la file : Stop).</summary>
    public class GestureTask : BotTask
    {
        public override string Name => "geste";

        private readonly int _action;
        private readonly float _delay;
        private readonly float _duration;
        private float _startAt;

        public GestureTask(int action, float delay, float duration)
        {
            _action = action;
            _delay = delay;
            _duration = duration;
        }

        protected override void OnStart(Bot bot, float now) => _startAt = now + _delay;

        public override bool Tick(Bot bot, float now)
        {
            if (now >= _startAt + _duration || bot.Actions.Count > 1 || !bot.Settled || !Gestures.Eligible(bot.Line))
            {
                Stop(bot);
                return true;
            }
            if (now >= _startAt && bot.Gesture == 0) Gestures.Play(bot, _action);
            return false;
        }

        public override void Stop(Bot bot) => Gestures.Stop(bot);
    }

    /// <summary>Se baisser un instant sous le feu, puis se relever. Même règle d'arrêt que GestureTask.</summary>
    public class DuckTask : BotTask
    {
        public override string Name => "se baisse";

        private readonly float _delay;
        private readonly float _duration;
        private float _startAt;
        private bool _down;

        public DuckTask(float delay, float duration)
        {
            _delay = delay;
            _duration = duration;
        }

        protected override void OnStart(Bot bot, float now) => _startAt = now + _delay;

        public override bool Tick(Bot bot, float now)
        {
            if (now >= _startAt + _duration || bot.Actions.Count > 1 || !bot.Settled || !Gestures.Eligible(bot.Line))
            {
                Stop(bot);
                return true;
            }
            if (now < _startAt || _down) return false;
            _down = bot.Crouched = Gestures.Send(bot, GameIds.PlayerActions.StartCrouching);
            return !_down;
        }

        public override void Stop(Bot bot)
        {
            if (!_down) return;
            _down = false;
            bot.Crouched = false;
            if (bot.Alive) Gestures.Send(bot, GameIds.PlayerActions.StopCrouching);
        }
    }
}
