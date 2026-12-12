using UnityEngine;

namespace HoldfastCommander
{
    /// <summary>
    /// Canonnier d'un canon de navire (une tâche par canon, posée par NavalCrew). Marche jusqu'au poste (exitPosition du canon, sinon 2 m derrière la pièce, côté
    /// pont ; recalé par téléportation si > 1 m après 10 s), charge puis refoule (état Prêt), puis tire sur ordre du capitaine
    /// quand un navire ennemi est dans l'arc, en visant lui-même sa coque (direction et hausse, z84), et quitte toujours la pièce
    /// après le tir. Rien tant qu'un humain tient le canon.
    /// Chaque étape part dès que le jeu a confirmé la précédente (Naval.OnBotInteraction, z85) ; sans confirmation, elle est
    /// renvoyée toutes les Retry s (le jeu refuse tant que la pièce n'est pas remise en batterie, CannonInteractableObjectBehaviour).
    /// </summary>
    public class NavalGunnerTask : BotTask
    {
        public override string Name => "canonnier";

        private const float Retry = 1.5f;    // renvoi d'une étape non confirmée
        private const int MaxTries = 15;     // puis abandon de la séquence (on quitte la pièce et on recharge)
        private const float RamGap = 0.6f;   // refouler : 0,5 s après le chargement (postLoadingAmmoTimer du jeu)
        private const float AimGap = 0.3f;   // la pièce pivote avant le feu
        private const float InRange = 1f;    // distance au poste pour agir (jamais plus de ~1,5 m)
        private const float TeleportAfter = 10f;
        private const int TrServe = 1, TrFire = 2, TrRam = 3, TrLoad = 4;
        private const float MaxElevation = 15f, MinElevation = -5f;

        private readonly Ship _ship;
        private readonly NavalCannon _cannon;
        private int _seq;          // 0 = charger, 1 = tirer, -1 = prêt
        private int _i;
        private float _next;
        private float _walkSince = -1f;
        private int _await = -1;   // transition attendue du jeu, -1 si aucune
        private float _sentAt;
        private int _tries;
        private Vector2 _miss; // écart d'impact du tir en cours, dans le disque unité (tiré une fois par tir)
        private bool _manned;      // « servir » envoyé, « quitter » pas encore
        private bool _stuckLogged; // diagnostic : premier recalage par téléportation journalisé

        public NavalGunnerTask(Ship ship, NavalCannon cannon)
        {
            _ship = ship;
            _cannon = cannon;
        }

        protected override void OnStart(Bot bot, float now)
        {
            _seq = 0;
            _i = 0;
            _next = now;
            _await = -1;
            _tries = 0;
            _cannon.Ready = false;
        }

        private void Send(Bot bot, int transition, float now)
        {
            BotCommands.InteractShip(bot.PlayerId, _cannon.ObjectId, _ship.Id, 1, transition);
            _await = transition;
            _sentAt = now;
        }

        private void Restart(Bot bot, float now)
        {
            Leave(bot);
            _seq = 0;
            _i = 0;
            _await = -1;
            _tries = 0;
            _cannon.Ready = false;
            _next = now + 1f;
        }

        public override void Stop(Bot bot)
        {
            _cannon.Ready = false;
            Leave(bot);
        }

        private void Leave(Bot bot)
        {
            if (!_manned) return;
            _manned = false;
            if (bot.Alive && bot.PlayerId >= 0) BotCommands.InteractShip(bot.PlayerId, _cannon.ObjectId, _ship.Id, 4, 0);
        }

        // Vise la coque du navire ennemi le plus proche dans l'arc. Direction calculée dans le repère de la pièce : la gîte et le
        // tangage sont compensés. Faux si aucune cible.
        private bool Aim(Bot bot, bool log)
        {
            if (!NavalCrew.TryTarget(_ship, _cannon, out var target)) return false;
            var muzzle = _cannon.Body.position;
            // Dispersion : point d'impact tiré dans un disque autour de la cible (rayon = distance × tan(NavalRules.Spread)). Avant z112 l'erreur
            // de hausse étirait les impacts en ligne (1° de hausse ≈ 50 m de portée, 1° de direction ≈ 5 m de côté).
            var gun = _cannon.Gun;
            var aim = new Vector3(target.x - muzzle.x, 0f, target.z - muzzle.z);
            var r = aim.magnitude * Mathf.Tan(NavalRules.Spread(aim.magnitude, CommanderConfig.NavalSpread) * Mathf.Deg2Rad);
            // Cible hors de portée : tir quand même, dispersé autour du point le plus loin que la pièce atteint (z124).
            if (gun != null) target = muzzle + Vector3.ClampMagnitude(aim, gun.Reach(gun.MaxUp, _cannon.AboveTarget));
            target += new Vector3(_miss.x, 0f, _miss.y) * r;
            var flat = new Vector3(target.x - muzzle.x, 0f, target.z - muzzle.z);
            var dist = flat.magnitude;
            if (dist < 1f) return false;
            var e = (gun != null ? gun.UpFor(dist, _cannon.AboveTarget)
                : NavalRules.Elevation(dist, CommanderConfig.NavalElevation, MaxElevation) + NavalRules.HeightCorrection(_cannon.Height, dist)) * Mathf.Deg2Rad;
            var world = flat / dist * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e);
            NavalRules.AimAngles(_cannon.Body.InverseTransformDirection(world), out var yaw, out var up);
            yaw = Mathf.Clamp(yaw, -CommanderConfig.NavalArc, CommanderConfig.NavalArc);
            up = Mathf.Clamp(up, MinElevation, gun != null ? gun.MaxUp : MaxElevation);
            // Angle du fût : négatif = vers le haut (CannonAimer._AimArty tourne le fût de -x pour monter).
            BotCommands.AimCannon(bot.PlayerId, _cannon.ObjectId, _ship.Id, yaw, -up);
            if (log)
                CmdLog.Info("[NAV] Canon " + _cannon.ObjectId + " navire " + _ship.Id + " : feu à " + Mathf.Round(dist) + " m, direction "
                    + ServerConsole.Num(yaw) + "°, hausse " + ServerConsole.Num(up) + "°.");
            return true;
        }

        public override bool Tick(Bot bot, float now)
        {
            if (_cannon.Body == null || !bot.TryGetPosition(out var pos)) return false;
            var axis = _cannon.Axis;
            var post = Naval.GunPost(_cannon.Body);
            var dist = Line.Flat(post - pos).magnitude;
            var yaw = Mathf.Atan2(axis.x, axis.z) * Mathf.Rad2Deg;
            // Manned mid-sequence : « tirer » et « quitter » partent sans condition de distance (le pont dérive).
            if (!_manned && dist > InRange)
            {
                if (_walkSince < 0f) _walkSince = now;
                else if (now - _walkSince >= TeleportAfter)
                {
                    if (!_stuckLogged)
                    {
                        _stuckLogged = true;
                        CmdLog.Info("[NAV] Canon " + _cannon.ObjectId + " navire " + _ship.Id + " : bot " + bot.PlayerId + " bloqué à "
                            + ServerConsole.Num(dist) + " m du poste (écart vertical " + ServerConsole.Num(pos.y - post.y) + " m), téléporté.");
                    }
                    ServerConsole.TeleportToPosition(bot.PlayerId, post + Vector3.up * 0.5f);
                    _walkSince = now;
                }
                bot.Steer(post, yaw, false, 0.5f);
                return false;
            }
            _walkSince = -1f;
            if (!_manned) bot.Steer(post, yaw, false, 0.5f);

            if (_cannon.HumanId >= 0)
            {
                var h = Players.Get(_cannon.HumanId);
                if (h == null || !h.Alive) _cannon.HumanId = -1;
            }
            // Un humain tient le canon : le bot n'y touche pas (sauf pour quitter une séquence de tir déjà commencée).
            if (_cannon.HumanId >= 0 && _seq != 1)
            {
                _cannon.Ready = false;
                _seq = 0;
                _i = 0;
                _await = -1;
                _tries = 0;
                _next = now + 1f;
                return false;
            }
            if (_seq == -1)
            {
                var enemy = NavalCrew.EnemyInArc(_ship, _cannon);
                if (!enemy) _cannon.Fire = false; // la bordée ne vaut que pour l'ennemi vu à l'ordre
                if (!NavalRules.WantsFire(_ship.FireMode, _cannon.Fire, true, _cannon.HumanId >= 0, enemy)) return false;
                _cannon.Fire = false;
                _cannon.Ready = false;
                _seq = 1;
                _i = 0;
                _await = -1;
                _tries = 0;
                _next = now;
                _miss = Random.insideUnitCircle;
            }
            if (now < _next) return false;
            if (_await >= 0)
            {
                if (_cannon.BotTr == _await && _cannon.BotTrBy == bot.PlayerId && _cannon.BotTrAt >= _sentAt)
                {
                    // Étape confirmée par le jeu : on passe à la suivante (refouler attend le minuteur du chargement).
                    var done = _await;
                    _await = -1;
                    _tries = 0;
                    _i++;
                    _next = now + (done == TrLoad ? RamGap : 0f);
                    return false;
                }
                if (now - _sentAt < Retry) return false;
                if (++_tries >= MaxTries) { Restart(bot, now); return false; }
                _await = -1; // renvoi de la même étape ci-dessous
            }
            if (_seq == 0)
            {
                if (_i == 0) { BotCommands.CarryItem(bot.PlayerId, "CannonBall", -1); _i = 1; _next = now + 0.5f; }
                else if (_i == 1) { if (_tries == 0) BotCommands.CarryItem(bot.PlayerId, "CannonBall", -1); Send(bot, TrLoad, now); }
                else if (_i == 2) Send(bot, TrRam, now);
                else { _seq = -1; _cannon.Ready = true; }
                return false;
            }
            if (_i == 0) { _manned = true; Send(bot, TrServe, now); return false; }
            if (_i == 1 || _i == 2)
            {
                // Recontrôle : cessez-le-feu ou cible sortie de l'arc pendant l'attente = on garde le boulet.
                if (_ship.FireMode == FireMode.Hold || !NavalCrew.EnemyInArc(_ship, _cannon) || !Aim(bot, _i == 2))
                {
                    Leave(bot);
                    _seq = -1;
                    _await = -1;
                    _cannon.Ready = true;
                    return false;
                }
                // _i 1 : la pièce pivote ; _i 2 : visée reprise (la cible a bougé) puis feu dans la même image.
                if (_i == 1) { _i = 2; _next = now + AimGap; }
                else Send(bot, TrFire, now);
                return false;
            }
            // Tir confirmé : on quitte la pièce et on recharge aussitôt.
            Leave(bot);
            _seq = 0;
            _i = 0;
            _next = now + 0.3f;
            return false;
        }
    }

    /// <summary>
    /// Réparateur : attend à son poste, prend la partie abîmée la plus proche non prise (file du navire), marche à ≤ 1 m
    /// (recalé par téléportation après 10 s), frappe au marteau 1 s par 10 PV perdus (plafond 30 s), puis revient au poste.
    /// Ne frappe jamais de plus loin ; envoie toujours « fin de frappe » à l'arrêt.
    /// </summary>
    public class NavalRepairTask : BotTask
    {
        public override string Name => "réparateur";

        private const float InRange = 0.3f; // avec RepairGap : la pièce à 0,6-0,9 m devant le bot (z93)
        private const float TeleportAfter = 10f;
        private const float EquipDelay = 1f;

        private readonly Ship _ship;
        private RepairJob _job;
        private bool _hammer, _striking;
        private float _walkSince = -1f, _strikeAt = -1f, _startedAt;
        private Vector3 _post;
        private bool _hasPost;
        private bool _noHammerLogged;

        public NavalRepairTask(Ship ship) { _ship = ship; }

        public override void Stop(Bot bot)
        {
            EndStrike(bot);
            if (_job != null) _job.Taker = null; // reste en file : un autre la prendra
            _job = null;
        }

        private void EndStrike(Bot bot)
        {
            if (!_striking) return;
            _striking = false;
            if (bot.PlayerId >= 0) { BotCommands.MeleeStrikeHigh(bot.PlayerId, false); BotCommands.Pitch(bot.PlayerId, 0f); }
        }

        public override bool Tick(Bot bot, float now)
        {
            if (!bot.TryGetPosition(out var pos)) return false;
            if (_job != null && ((!_job.Hull && _job.Part == null) || !_ship.Repairs.Contains(_job)))
            {
                EndStrike(bot);
                _ship.Repairs.Remove(_job); // partie détruite : ne reste pas en file
                _job = null;
            }
            if (_job == null)
            {
                _job = Naval.TakeRepair(_ship, bot, pos);
                _hammer = false;
                _strikeAt = -1f;
                _walkSince = -1f;
            }
            if (_job == null) { GoHome(bot, pos); return false; }

            var work = Naval.RepairWorkPosition(_ship, _job, pos, out var yaw);
            // Hauteur comprise : sur le mauvais pont le bot se croyait arrivé et frappait à travers le plancher (z113).
            if (Line.Flat(work - pos).magnitude > InRange || Mathf.Abs(work.y - pos.y) > 1f)
            {
                EndStrike(bot); // jamais de frappe de loin
                if (_walkSince < 0f) _walkSince = now;
                else if (now - _walkSince >= TeleportAfter)
                {
                    ServerConsole.TeleportToPosition(bot.PlayerId, work + Vector3.up * 0.5f);
                    _walkSince = now;
                }
                bot.Steer(work, yaw, false, 0.5f);
                return false;
            }
            _walkSince = -1f;
            bot.Steer(work, yaw, false, 0.5f);
            if (!_hammer)
            {
                if (!BotCommands.SwitchWeapon(bot.PlayerId, "ConstructingHammer") && !_noHammerLogged)
                {
                    _noHammerLogged = true;
                    // Refusé aussi quand le marteau est déjà en main (vu en jeu : marteau tenu malgré ce message).
                    CmdLog.Info("[NAV] Réparateur " + bot.PlayerId + " navire " + _ship.Id + " : switchWeapon marteau refusé (déjà en main ?).");
                }
                _hammer = true;
                _strikeAt = now + EquipDelay;
                return false;
            }
            if (!_striking)
            {
                if (now < _strikeAt) return false;
                var contact = Naval.RepairTarget(_ship, _job, pos);
                // Regard vers la pièce : le coup part de l'arme selon la caméra (pitch > 0 = vers le bas, 2 = -60°, -1,5 = +60°).
                var up = Mathf.Atan2(contact.y - (pos.y + 1.5f), Mathf.Max(0.1f, Line.Flat(contact - pos).magnitude)) * Mathf.Rad2Deg;
                BotCommands.Pitch(bot.PlayerId, up < 0f ? Mathf.Min(-up, 60f) / 30f : -Mathf.Min(up, 60f) / 40f);
                BotCommands.MeleeStrikeHigh(bot.PlayerId, true);
                _striking = true;
                _startedAt = now;
                CmdLog.Info("[NAV] Réparateur " + bot.PlayerId + " navire " + _ship.Id + " : frappe " + (_job.Hull ? "coque" : _job.Part.name)
                    + ", pièce à " + ServerConsole.Num((contact - pos).magnitude) + " m (hauteur " + ServerConsole.Num(contact.y - pos.y) + " m), "
                    + _job.HpLost + " PV à rendre.");
                return false;
            }
            // Les nouvelles pertes sur la partie rallongent la réparation en cours.
            if (now - _startedAt >= NavalRules.StrikeSeconds(_job.HpLost))
            {
                EndStrike(bot);
                _ship.Repairs.Remove(_job);
                _job = null;
            }
            return false;
        }

        private void GoHome(Bot bot, Vector3 pos)
        {
            if (!_hasPost) _hasPost = NavalCrew.TryPost(_ship, bot, out _post);
            if (_hasPost && Line.Flat(_post - pos).magnitude > 0.5f) bot.Steer(_post, 0f, false, 0.5f, true);
        }
    }
    /// <summary>
    /// Mêlée à bord (z113) : sabre au clair, charge l ennemi vivant le plus proche qui se trouve sur le navire Deck (le sien en
    /// défense, le navire ennemi à l abordage), à moins de Radius m. CalmSince : sans ennemi depuis cet instant (NavalCrew rend le poste).
    /// </summary>
    public class NavalMeleeTask : BotTask
    {
        public override string Name => "mêlée navale";

        public readonly Ship Deck;
        public float CalmSince = -1f;
        private readonly float _radius;
        private const float StrikeDistance = 2.2f;
        private int _targetId = -1;
        private float _nextRetarget;
        private bool _striking, _drawn;

        public NavalMeleeTask(Ship deck, float radius) { Deck = deck; _radius = radius; }

        public override bool Tick(Bot bot, float now)
        {
            if (!bot.TryGetPosition(out var pos)) return false;
            if (!_drawn) { _drawn = true; BotCommands.DrawSabre(bot.PlayerId, null); }
            if (now >= _nextRetarget)
            {
                _nextRetarget = now + 0.5f;
                _targetId = NearestFoe(bot.Line.Faction, pos);
            }
            var enemy = _targetId >= 0 ? Players.Get(_targetId) : null;
            if (enemy != null && enemy.Alive && enemy.TryGetPosition(out var enemyPos))
            {
                CalmSince = -1f;
                var delta = Line.Flat(enemyPos - pos);
                var yaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
                if (delta.magnitude > (_striking ? ChargeTask.StrikeKeep : StrikeDistance))
                {
                    SetStriking(bot, false);
                    bot.Steer(enemyPos, yaw, true, StrikeDistance);
                    return false;
                }
                MeleeAim.Close(bot, pos, enemyPos, yaw, _targetId);
                SetStriking(bot, true);
                return false;
            }
            SetStriking(bot, false);
            bot.Stop();
            if (CalmSince < 0f) CalmSince = now;
            return false;
        }

        // Ennemi vivant le plus proche, sur Deck seulement (pas celui du navire voisin).
        private int NearestFoe(int faction, Vector3 from)
        {
            var best = -1;
            var bestSq = _radius * _radius;
            foreach (var p in Players.All)
            {
                if (!p.Alive || p.Faction == GameIds.FactionCountry.None || p.Faction == faction || !p.TryGetPosition(out var pp)) continue;
                var sq = Line.Flat(pp - from).sqrMagnitude;
                if (sq >= bestSq || Naval.ShipOfPlayer(p) != Deck) continue;
                bestSq = sq;
                best = p.Id;
            }
            return best;
        }

        public override void Stop(Bot bot) { SetStriking(bot, false); }

        private void SetStriking(Bot bot, bool strike)
        {
            if (_striking == strike) return;
            _striking = strike;
            BotCommands.MeleeLoop(bot.PlayerId, strike);
            bot.MeleeExitAt = strike ? -1f : Clock.Now + 0.05f;
        }
    }
}
