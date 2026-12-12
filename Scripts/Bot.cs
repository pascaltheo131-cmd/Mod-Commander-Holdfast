using System.Collections.Generic;
using UnityEngine;

namespace HoldfastCommander
{
    /// <summary>Rôle d'un bot dans la ligne.</summary>
    public enum BotRole { Line, FlagBearer, Drummer, Officer, Surgeon }

    /// <summary>
    /// Un bot de la ligne. Il a une tâche de déplacement (tenir sa place, suivre, charger, fuir) et une file d'actions
    /// exécutées l'une après l'autre (viser, tirer, recharger, s'accroupir, baïonnette).
    /// Les commandes ne partent que si la valeur change, pour limiter le nombre de commandes console.
    /// </summary>
    public class Bot
    {
        // Seuils de renvoi des commandes de pilotage : assez larges pour ne pas renvoyer une commande à chaque petit écart.
        private const float AxisStep = 0.15f;
        private const float YawStep = 4f;
        // Hystérésis à l'arrivée : arrêt à arriveRadius, reprise seulement au-delà de arriveRadius + ResumeMargin
        // (0,15 m puis 0,27 m pour une place de formation).
        private const float ResumeMargin = 0.12f;

        // Change seulement quand une ligne est partagée (reprise par un officier au-delà de son plafond).
        public Line Line;
        public readonly BotRole Role;
        public readonly int Class;
        public readonly int Uniform;

        /// <summary>Identifiant de joueur du bot ; -1 tant que le jeu ne l'a pas fait apparaître.</summary>
        public int PlayerId = -1;
        public float RequestedAt;
        /// <summary>Renfort : placé loin derrière l'officier à l'apparition, puis rejoint sa place à pied.</summary>
        public bool Reinforcement;
        /// <summary>Relances déjà faites pour cette place (mauvaise classe ou apparition refusée).</summary>
        public int Attempts;
        public bool Alive;
        /// <summary>Dispersé et laissé sur place (CMD:tuerdisperses faux) : plus piloté, retiré en premier si le plafond baisse.</summary>
        public bool Parked;
        /// <summary>Arrivé et immobile (Steer) : piloté moins souvent (voir LineManager.TickBots).</summary>
        public bool Settled;

        /// <summary>À moins de radius m (à plat) de sa place.</summary>
        public bool InPlace(float radius)
        {
            if (!TryGetPosition(out var pos)) return false;
            var d = SlotPosition - pos;
            d.y = 0f;
            return d.magnitude <= radius;
        }

        // Place dans la formation (calculée par Line) : SlotLocal en files (x) et en rangs (y), SlotPosition dans le monde.
        public Vector2 SlotLocal;
        /// <summary>Face du carré (0 à 3), -1 hors carré.</summary>
        public int SlotFace = -1;
        public int Rank;
        public Vector3 SlotPosition;
        /// <summary>Cavalier en colonne : place sur la trace de l'officier (m derrière lui, décalage latéral). Voir Line.TrailAim.</summary>
        public bool OnTrail;
        public float TrailBehind;
        public float TrailLateral;
        /// <summary>Cavalier qui le précède dans sa colonne en marche (null pour le premier rang). Voir SteerHorse.</summary>
        public Bot ColumnAhead;
        /// <summary>Rang dans la double colonne de halte (0 = premier), -1 hors halte. Voir Line.HaltWait.</summary>
        public int HaltRank = -1;
        public float SlotYaw;
        private Vector3 _groundSlot;
        private float _nextGroundSlotAt;
        private bool _hasGroundSlot;
        /// <summary>Point au sol, mis en cache ; ne déplace jamais le personnage.</summary>
        public void ProjectSlot(float now)
        {
            // Budget de recherches de sol par image (RaycastAll) : au-delà, la hauteur précédente est gardée et la recherche
            // attend une image suivante (une ligne de 100 hommes en marche ne lance plus 100 rayons dans la même image).
            if ((_nextGroundSlotAt <= 0f || now >= _nextGroundSlotAt || Line.Flat(SlotPosition-_groundSlot).sqrMagnitude > 0.25f)
                && (FrameStats.GroundCasts < FrameStats.GroundBudget || _nextGroundSlotAt <= 0f))
            {
                FrameStats.GroundCasts++;
                _nextGroundSlotAt=now+1f;
                var reference=TryGetPosition(out var pos)?pos.y:SlotPosition.y;
                _hasGroundSlot=Ground.TryFind(SlotPosition,reference,out _groundSlot);
            }
            if (_hasGroundSlot) SlotPosition=new Vector3(SlotPosition.x,_groundSlot.y,SlotPosition.z);
        }

        public bool Successor;
        public float SpawnAfter;
        // Décalage propre au bot quand il suit l'officier sans formation (rompre et suivre).
        public Vector3 FollowOffset;

        // État de l'arme et de la posture, tel que le mod l'a commandé.
        public bool Loaded = true;
        public bool Aiming;
        public bool Crouched;
        public bool WaitForStanding;
        public float SlotLateSince=-1f;
        public bool Bayonet;
        /// <summary>Pose ou retrait de la baïonnette en cours : aucune action qui l'interromprait (garde, frappe, parade).</summary>
        public bool BayonetBusy;
        /// <summary>Musicien : tambour ou fifre, tiré au hasard à la création du bot.</summary>
        public bool PrefersFife = UnityEngine.Random.value < 0.5f;
        /// <summary>Instrument tenu (GameIds.InstrumentType), lu par OnPlayerStartCarry ; tambour par défaut.</summary>
        public int Instrument = GameIds.InstrumentType.MarchingDrum;
        /// <summary>Instrument en main confirmé par le jeu (OnPlayerStartCarry) ; avant, aucune demande de morceau.</summary>
        public bool InstrumentConfirmed;
        public bool MusicPlaying;
        public float NextMusicRequest;
        public float EquipRequestedAt = -1f;
        public int EquipAttempts;
        /// <summary>Geste en cours (PlayerActions), 0 sinon : voir Gestures.</summary>
        public int Gesture;
        /// <summary>Rechargement en cours (diagnostic).</summary>
        public bool Reloading;

        public BotTask Movement;
        public readonly List<BotTask> Actions = new List<BotTask>();
        public float NextTick;

        // Dernières valeurs envoyées (NaN = jamais).
        private float _sentX = float.NaN, _sentY = float.NaN, _sentYaw = float.NaN;
        private int _sentRunning = -1;
        private float _sentPitch;

        public Bot(Line line, BotRole role, int playerClass, int uniform)
        {
            Line = line;
            Role = role;
            Class = playerClass;
            Uniform = uniform;
        }

        public bool IsLineSoldier => Role == BotRole.Line;
        /// <summary>Rôle dans un équipage naval (seulement pour une ligne IsNaval).</summary>
        public NavalRole NavalRole;
        /// <summary>Fantassin : mousquet de départ (première arme vue), repris en main s'il le perd (bousculé par un cheval…).</summary>
        public string Musket;
        /// <summary>Feu à volonté : cap de la cible tenu pendant la mise en joue (NaN sinon) ; la tâche de place ne le remplace pas.</summary>
        public float HeldAimYaw = float.NaN;
        /// <summary>Servant qui porte la caisse de munitions : pas de reprise automatique du mousquet (elle la poserait).</summary>
        public bool CarryingBox;
        /// <summary>Première arme vue en main (carabine ou pistolet d'un cavalier, mousquet d'un fantassin).</summary>
        public string FirstWeapon;
        public float MusketNextTry = -1f;
        public int MusketAttempts;
        private const float CavalryArriveRadius = 1.5f;

        public PlayerInfo Info => PlayerId >= 0 ? Players.Get(PlayerId) : null;

        public bool TryGetPosition(out Vector3 position)
        {
            var p = Info;
            if (p != null) return p.TryGetPosition(out position);
            position = Vector3.zero;
            return false;
        }

        // ---- Tâches ---------------------------------------------------------------------------

        public void SetMovement(BotTask task, float now)
        {
            Settled = false;
            GaveUp = false;
            _blockCheckAt = -1f;
            _detours = 0;
            _detourUntil = 0f;
            _trafficSince = -1f;
            _catchingUp = false;
            Movement?.Stop(this);
            Movement = task;
            Movement?.Start(this, now);
        }

        public void Enqueue(BotTask task)
        {
            Actions.Add(task);
        }

        /// <summary>
        /// Vide la file d'actions (cessez-le-feu, nouvel ordre qui annule le précédent). keepReload : un rechargement ou une
        /// pose / un retrait de baïonnette déjà commencés sont gardés (interrompus, ils laisseraient l'arme dans un état faux).
        /// </summary>
        public void ClearActions(bool keepReload = false, bool interruptReload = false)
        {
            HeldAimYaw = float.NaN;
            WaitForStanding=false;
            BotTask kept = null;
            if (keepReload && Actions.Count > 0 && ((Actions[0] is ReloadTask && !interruptReload) || Actions[0] is BayonetTask) && Actions[0].Started) kept = Actions[0];
            var old = Actions.ToArray();
            Actions.Clear();
            foreach (var a in old)
            {
                if (a != kept) a.Stop(this);
            }
            if (kept != null) Actions.Add(kept);
        }

        public void Tick(float now)
        {
            if (!Alive || PlayerId < 0) return;
            HoldFacing(now);
            Movement?.Tick(this, now);
            if (!Alive) return;
            if (Aiming && Line.HasAimPoint && !Line.FireAtWill && !Line.Owner.IsAi && Line.Mode != LineMode.Charge)
            {
                // Sans nouveau bruit aléatoire entre les tirs.
                Shooting.PlayerDirection(this, out var aimYaw, out var aimPitch);
                SetYaw(aimYaw);
                SetPitch(aimPitch);
            }
            // Une seule action à la fois : la suivante commence quand la précédente est finie. Le jeu peut rappeler le mod
            // pendant une commande (mort, départ…) et vider la file : on vérifie que l'action est toujours en tête.
            while (Alive && Actions.Count > 0)
            {
                var action = Actions[0];
                if (!action.Started) action.Start(this, now);
                if (!action.Tick(this, now)) break;
                if (Actions.Count > 0 && Actions[0] == action) Actions.RemoveAt(0);
            }
            if (Alive && !Parked) Line.OnBotIdle(this, now);
            FlushActions();
        }

        // ---- Pilotage ------------------------------------------------------------------------

        /// <summary>
        /// Amène le bot vers target. En déplacement normal, il se tourne vers le but ; preserveFacing garde son cap
        /// pour les petits décalages latéraux de formation. Arrivé, il s'arrête face à faceYaw.
        /// </summary>
        public bool Steer(Vector3 target, float faceYaw, bool run, float arriveRadius, bool preserveFacing = false,
            bool ignoreLineTraffic = false)
        {
            if (!TryGetPosition(out var pos)) return false;
            // Cavalier : le cheval ne lit pas les commandes du bot (inputAxis), il est piloté à part (SteerHorse).
            if (Mounted) return SteerHorse(pos, target, faceYaw, Mathf.Max(arriveRadius, CavalryArriveRadius));
            if(!_hasSteerTarget || Line.Flat(target-_steerTarget).sqrMagnitude>0.25f){
                _hasSteerTarget=true;_steerTarget=target;Settled=false;
                _blockCheckAt=-1f;_trafficSince=-1f;_detourUntil=0f;_backUntil=0f;
            }
            var dx = target.x - pos.x;
            var dz = target.z - pos.z;
            var dist = Mathf.Sqrt(dx * dx + dz * dz);
            LastSteerDistance = dist;
            // Pas de côté pour laisser passer un autre bot (demandé par RequestStepAside), puis retour à sa place.
            if (Clock.Now < _stepUntil)
            {
                Settled = false;
                SetRunning(false);
                SetYaw(_stepYaw);
                SetAxis(0f, 0.6f);
                return false;
            }
            // Une place de formation ne peut être validée par un délai ou par
            // la présence d'un voisin : les bots doivent rejoindre leur propre place.
            if (dist <= arriveRadius || (Settled && dist <= arriveRadius + ResumeMargin))
            {
                // Arrivé : arrêt, puis seulement alors face à la direction voulue.
                _blockCheckAt = -1f;
                _detours = 0;
                _catchingUp = false;
                Yielding = false;
                Settled = true;
                GiveUps = 0;
                SetAxis(0f, 0f);
                SetYaw(float.IsNaN(HeldAimYaw) ? faceYaw : HeldAimYaw);
                SetRunning(false);
                return true;
            }
            Settled = false;
            var now = Clock.Now;
            var heading = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
            var moveDirection = new Vector3(dx, 0f, dz) / dist;
            var strafeRight = Vector3.Dot(moveDirection, Formation.Right(faceYaw));
            var strafeForward = Vector3.Dot(moveDirection, Formation.Forward(faceYaw));
            // Pour un repositionnement principalement latéral, garder la face de la ligne
            // et faire un pas de côté au lieu de pivoter puis courir le long du front.
            // Près de sa place (moins de 1,2 m, ligne arrêtée) : pas de côté ou en arrière face à la ligne, sans pivot inutile.
            var strafing = (preserveFacing && Mathf.Abs(strafeRight) > Mathf.Abs(strafeForward) * 1.4f)
                           || (dist < 1.2f && !Line.IsMoving && !Line.Following);
            if (Mounted) strafing = false;

            // Blocage (rocher, pente, autre bot) : jamais de téléportation, le bot se débrouille en marchant. Si la distance au but
            // ne baisse pas d'au moins BlockGain m en BlockWindow s, détour court : pivot de 45 à 90° d'un côté (en alternant à chaque
            // essai), un pas en arrière à partir du deuxième essai, puis 1 à 2 s de marche ; puis nouvel essai vers le but. Après
            // MaxDetours échecs, le bot abandonne sa place (Line.OnBotGaveUp : il reste où il est, la ligne se resserre sans lui).
            if (_blockCheckAt < 0f)
            {
                _blockCheckAt = now + BlockWindow;
                _blockCheckDist = dist;
            }
            else if (now >= _blockCheckAt && now >= _detourUntil)
            {
                // En foule (un autre bot à moins de CrowdDistance m), pas de détour : la règle de priorité suffit.
                // Équipage de navire : jamais de détour, il passait par-dessus bord (z91) ; ses tâches le téléportent après 10 s de blocage.
                if (dist > BlockMinDistance && _blockCheckDist - dist < BlockGain && Line?.Ship == null
                    && (ignoreLineTraffic || NearestBotDistance(pos) >= CrowdDistance))
                {
                    if (_detours >= MaxDetours && Movement is HoldSlotTask)
                    {
                        _detours = 0;
                        _blockCheckAt = -1f;
                        Line.OnBotGaveUp(this, now);
                        return false;
                    }
                    _detours++;
                    Detours++;
                    if (!FormationNavigation.Detour(this, pos, heading, _detours, out _detourYaw))
                    { SetAxis(0f,0f); _blockCheckAt=now+1f; return false; }
                    _backUntil = _detours >= 2 ? now + 0.6f : now;
                    _detourUntil = _backUntil + 1f;
                    LineManager.NoteDetour(this, dist);
                }
                else if (_blockCheckDist - dist >= BlockGain) _detours = 0;
                _blockCheckAt = now + BlockWindow;
                _blockCheckDist = dist;
            }
            if (now < _detourUntil)
            {
                SetRunning(false);
                var escapeHeading=now<_backUntil?heading+180f:_detourYaw;
                if(!FormationNavigation.TrafficClear(this,pos,escapeHeading,0.5f))
                {
                    _detourUntil=now;
                    _backUntil=now;
                    SetAxis(0f,0f);
                    return false;
                }
                SetYaw(escapeHeading);
                SetAxis(0f,0.45f);
                return false;
            }

            // L'axe est relatif au corps et le cap est absolu [CODE] : on marche toujours droit devant (axe 0,y), le corps
            // tourné vers le but. Grand changement de cap : pivot sur place d'abord (le corps rejoint le cap en quelques
            // FixedUpdate, characterRotationInterpolator 0,6), pour ne pas partir de travers.
            var turn = float.IsNaN(_sentYaw) ? 180f : Mathf.Abs(Mathf.DeltaAngle(_sentYaw, heading));
            SetYaw(strafing ? faceYaw : heading);
            if (!strafing && turn > PivotAngle) _pivotUntil = now + PivotTime;
            if (!strafing && now < _pivotUntil)
            {
                SetAxis(0f, 0f);
                return false;
            }
            // Priorité fixe et passage par la droite. Le voisin en place conserve
            // sa réservation ; le bot en route choisit un cap libre et ralentit.
            Yielding = false;
            var slowForObstacle = false;
            var fwdDir = new Vector3(dx, 0f, dz) / dist;
            if (!ignoreLineTraffic) foreach (var other in Line.Bots)
            {
                if (other == this || !other.Alive || !other.TryGetPosition(out var op)) continue;
                var d = Line.Flat(op - pos);
                var forward = Vector3.Dot(d, fwdDir);
                var clearance = 2f * Formation.BodyRadius + 0.05f;
                var lateral = d - fwdDir * forward;
                if (forward <= 0f || forward > Mathf.Min(dist, 1.6f) || lateral.magnitude >= clearance) continue;
                var otherFirst = Line.Following
                    ? (other.SlotLocal.y < SlotLocal.y || (other.SlotLocal.y == SlotLocal.y && other.PlayerId < PlayerId))
                    : (other.Settled || other.FormPriority < FormPriority || (other.FormPriority == FormPriority && other.PlayerId < PlayerId));
                if (!otherFirst && forward > clearance) continue;
                slowForObstacle = true;
                // Même file en marche : ne pas doubler le rang de devant.
                if (Line.Following && Line.IsMoving && other.SlotLocal.y < SlotLocal.y && Mathf.Abs(SlotLocal.x-other.SlotLocal.x)<0.1f)
                {
                    if (forward < clearance + 0.15f) { Yielding = true; SetAxis(0f,0f); return false; }
                    break;
                }
                if (strafing)
                {
                    Yielding = true;
                    YieldCount++;
                    SetAxis(0f, 0f);
                    return false;
                }
                var passYaw = heading;
                var free = false;
                // Tenter les deux côtés : une aile occupée ne doit pas bloquer
                // définitivement un bot alors que l'autre côté est libre.
                for (var sideIndex=0; sideIndex<2 && !free; sideIndex++)
                {
                    passYaw=heading+(sideIndex==0?55f:-55f);
                    var pass=Formation.Forward(passYaw);
                    free=FormationNavigation.Clear(pos,passYaw,Mathf.Min(dist,1f),this);
                    foreach(var neighbor in Line.Bots)
                    {
                        if(neighbor==this || !neighbor.Alive || !neighbor.TryGetPosition(out var np))continue;
                        var rel=Line.Flat(np-pos);
                        var along=Vector3.Dot(rel,pass);
                        if(along>0f && along<Mathf.Min(dist,clearance+0.5f) && (rel-pass*along).magnitude<clearance){free=false;break;}
                    }
                }
                if(!free){
                    Yielding=true;YieldCount++;SetAxis(0f,0f);
                    if(_trafficSince<0f)_trafficSince=now;
                    if(now-_trafficSince>=0.2f){
                        _trafficSince=now;
                        if(FormationNavigation.Escape(this,pos,heading,out _detourYaw)){
                            _backUntil=now;_detourUntil=now+0.6f;
                        }
                    }
                    return false;
                }
                _trafficSince=-1f;
                heading = passYaw;
                SetYaw(heading);
                break;
            }
            if (!FormationNavigation.Clear(pos, heading, Mathf.Min(1.2f,dist), this))
            {
                if (now >= _detourUntil && FormationNavigation.Detour(this, pos, heading, _detours, out _detourYaw))
                { _backUntil=now; _detourUntil=now+0.7f; }
                SetAxis(0f,0f);
                return false;
            }
            // Allure : course au-delà de RunDistance m de la place (jusqu'à WalkDistance), marche ensuite, ralentissement seulement
            // dans les SlowDistance derniers mètres. En suivant / en colonne, l'allure suit celle de l'officier.
            if (dist > RunDistance) _catchingUp = true;
            else if (dist < WalkDistance) _catchingUp = false;
            var speed = dist >= SlowDistance ? 1f : Mathf.Max(MinSpeed, dist / SlowDistance);
            if (Line.Following && Line.IsMoving && dist < RunDistance)
                speed = Mathf.Clamp(Line.OfficerSpeed / (run ? 3.36f : 1.5f) + (dist - 1f) * 0.15f, MinSpeed, 1f);
            if (slowForObstacle) speed = Mathf.Min(speed, 0.5f);
            if (strafing)
            {
                SetAxis(strafeRight * speed, strafeForward * speed);
                run = false;
            }
            else SetAxis(0f, speed);
            // Jamais de course en rechargeant (le pas de course reprend ensuite).
            SetRunning((run || _catchingUp) && !slowForObstacle && !Reloading);
            return false;
        }

        /// <summary>Distance au bot vivant le plus proche de la même ligne.</summary>
        private float NearestBotDistance(Vector3 pos)
        {
            var best = float.MaxValue;
            foreach (var other in Line.Bots)
            {
                if (other == this || !other.Alive || !other.TryGetPosition(out var op)) continue;
                best = Mathf.Min(best, Line.Flat(op - pos).magnitude);
            }
            return best;
        }

        /// <summary>
        /// Un bot arrivé qui gêne : court pas de côté (perpendiculaire au passage de l'autre), puis il revient seul à sa place.
        /// Au plus une fois toutes les 2 s.
        /// </summary>
        public void RequestStepAside(float side, Vector3 passDir, float now)
        {
            if (now < _stepCooldown || !Alive) return;
            _stepCooldown = now + 2f;
            var perp = new Vector3(passDir.z, 0f, -passDir.x) * side;
            _stepYaw = Mathf.Atan2(perp.x, perp.z) * Mathf.Rad2Deg;
            _stepUntil = now + 0.6f;
            Settled = false;
            NextTick = 0f;
            StepAsideCount++;
        }

        private float _stepUntil;
        private float _stepCooldown;
        private float _stepYaw;
        /// <summary>Pas de côté faits pour laisser passer (diagnostic).</summary>
        public int StepAsideCount;

        /// <summary>Priorité fixe dans la mise en formation (0 = la plus haute, centre de la ligne) : Line.Reassign.</summary>
        public int FormPriority;
        /// <summary>Numéro fixe dans la ligne (ordre d'apparition), qui donne sa place dans toutes les formations.</summary>
        public int Number;
        /// <summary>Cessions dans la mise en formation en cours (remis à zéro par HoldSlotTask).</summary>
        public int FormYields;

        private const float CrowdDistance = 1.5f;
        /// <summary>Nombre de fois où le bot a cédé le passage (diagnostic).</summary>
        public int YieldCount;

        // Pilotage : pivot avant de marcher si le cap change de plus de PivotAngle ; ralentissement près du but.
        private const float PivotAngle = 60f;
        private const float PivotTime = 0.15f;
        private const float SlowDistance = 0.8f;
        private const float MinSpeed = 0.15f;
        // Allure choisie : course jusqu'à 1,5 m de la place, puis marche, ralentie seulement dans les 0,8 derniers mètres. Le bot
        // est piloté toutes les 0,1 s et la commande s'applique au FixedUpdate suivant : à 3,36 m/s (course) il parcourt
        // ~0,35–0,4 m entre deux corrections, autant que le rayon d'arrivée (0,4 m) → dépassements et oscillations ; à
        // 1,5 m/s (marche) ~0,15 m, précis. La marche finale ne dure donc qu'environ 1 s.
        private const float RunDistance = 1.5f;
        private const float WalkDistance = 1.2f;
        private const float BlockWindow = 0.8f;
        private const float BlockGain = 0.5f;
        private const float BlockMinDistance = 1.5f;
        private const int MaxDetours = 4;
        private float _pivotUntil;
        private bool _catchingUp;
        private float _blockCheckAt = -1f;
        private float _blockCheckDist;
        private int _detours;
        private float _detourYaw;
        private float _detourUntil;
        private float _trafficSince = -1f;
        private float _backUntil;
        /// <summary>Détours faits depuis l'apparition (diagnostic).</summary>
        public int Detours;
        /// <summary>A renoncé à sa place après des blocages répétés : reste où il est jusqu'au prochain ordre.</summary>
        public bool GaveUp;
        /// <summary>Renoncements successifs sans avoir rejoint sa place (remis à zéro à l'arrivée).</summary>
        public int GiveUps;
        /// <summary>Porte-drapeau : drapeau (arme BearingFlag) confirmé en main par OnPlayerWeaponSwitch.</summary>
        public bool FlagConfirmed;
        /// <summary>Musicien : mains libres (WeaponType Unarmed) confirmées par OnPlayerWeaponSwitch.</summary>
        public bool UnarmedConfirmed;
        /// <summary>Musicien : morceau demandé (instrumentPlay) à cet instant ; buff Musician reçu depuis (témoin que le jeu joue).</summary>
        public float SongRequestedAt = -1f;
        public bool MusicBuffSeen;
        public bool MusicBuffActive;
        /// <summary>A reçu une place par un recalcul complet (Line.Reassign).</summary>
        public bool HasSlot;
        public bool UnarmedGaveUp;
        public int SongFailures;
        /// <summary>Médecin : blessé soigné ou rejoint (-1 : aucun), début de la marche, début du soin.</summary>
        public int HealTarget = -1;
        /// <summary>Fête : prochain geste ou cri.</summary>
        public float NextCelebrate;
        /// <summary>
        /// Sortie de mêlée en attente (instant d'envoi, -1 : aucune). « playerAction None » arrête la boucle de frappes
        /// (ServerCarbonPlayersManager : meleeStrikeAction = None), mais un bot arrêté en phase 0 garde sa direction de garde
        /// et la posture de combat ; à l'image suivante, dans un paquet à part (chaque playerAction remplace le précédent),
        /// StopMeleeWeaponHold + DisableCombatStance. Le bot ne repart qu'après (TickBots).
        /// </summary>
        public float MeleeExitAt = -1f;
        /// <summary>Placement après apparition : contrôle prévu (instant), y visé ; replacé une fois déjà (sous la carte).</summary>
        public float PlaceCheckAt = -1f;
        public float PlacedTargetY;
        public bool FallRescued;
        public float HealWalkSince = -1f;
        public float HealStartedAt = -1f;
        public bool HealConfirmed;
        public int HealTries;
        public float StillSince;
        public float UnarmedNextTry = -1f;
        public int UnarmedAttempts;
        public float FlagNextTry = -1f;
        public int FlagAttempts;
        /// <summary>Cède le passage à un autre bot (diagnostic).</summary>
        public bool Yielding;
        /// <summary>Retard de départ de la prochaine tâche de place (colonne qui se déroule).</summary>
        public float StartDelay;
        /// <summary>Dernière distance au but calculée par Steer (diagnostic).</summary>
        private Vector3 _steerTarget;
        private bool _hasSteerTarget;
        public float LastSteerDistance;
        /// <summary>Nom affiché (« Soldat 3 »), pour le journal.</summary>
        public string Name = "";

        // Échecs de pilotage d'affilée : le jeu ne connaît plus ce bot (« Updating setting » avec échec = id absent de
        // CarbonPlayers). Au-delà de MaxCommandFailures, le bot est oublié au lieu d'être relancé à chaque passage.
        private const int MaxCommandFailures = 5;
        private int _commandFailures;

        private bool Sent(bool ok)
        {
            if (ok) { _commandFailures = 0; return true; }
            if (++_commandFailures >= MaxCommandFailures && PlayerId >= 0)
            {
                CmdLog.Info(Name + " #" + PlayerId + " inconnu du jeu après " + MaxCommandFailures + " commandes refusées : oublié.");
                _commandFailures = 0;
                LineManager.ForgetMissing(PlayerId);
            }
            return false;
        }

        public void Stop()
        {
            if (Mounted) HorseDrive(0, 0f, Clock.Now);
            SetAxis(0f, 0f);
            SetRunning(false);
        }

        // ---- Cheval ----------------------------------------------------------------------------

        /// <summary>
        /// Cheval du cavalier (id de véhicule du jeu), -1 tant qu'il n'est pas trouvé. Le cheval avance selon ses propres
        /// commandes (ServerVehicle.ApplyOwnerPacket), qu'un bot n'envoie jamais : le mod les impose par « vehiclesManager
        /// forceInputAxis / inputAxis » [CODE]. x : tourner (-1 gauche, 1 droite), y : avancer (le cheval accélère tant que y = 1).
        /// </summary>
        public int VehicleId = -1;
        /// <summary>Cavalier qui a perdu son cheval (tué, ou introuvable après l'avoir eu) : il combat à pied.</summary>
        public bool OnFoot;
        public bool Mounted => Line.Mounted && !OnFoot;
        private bool _hadHorse;
        private int _horseMisses;

        /// <summary>Cheval perdu : le bot est rendu à la marche à pied (ses tâches le voient via Mounted).</summary>
        public void LoseHorse(string why)
        {
            if (OnFoot || !Line.IsCavalry) return;
            ReleaseHorse();
            OnFoot = true;
            CmdLog.Info(this + " : cheval perdu (" + why + "), combat à pied.");
        }
        /// <summary>Arme en main (dernier OnPlayerWeaponSwitch), null tant qu'inconnue.</summary>
        public string Weapon;
        /// <summary>Sabre trouvé dans l'inventaire du cavalier (type accepté par switchWeapon).</summary>
        public string SabreType;
        public bool HasSword => Weapon != null && Weapon.StartsWith("Sword", System.StringComparison.OrdinalIgnoreCase);
        private float _nextVehicleLookup;
        private bool _horseForced;
        private float _horseX = float.NaN, _horseY = float.NaN;
        // Écart de cap sous lequel le cheval va tout droit.
        private const float HorseTurnDeadZone = 3f;

        private bool SteerHorse(Vector3 pos, Vector3 target, float faceYaw, float arriveRadius)
        {
            var now = Clock.Now;
            var info = Info;
            var myYaw = 0f;
            var hasYaw = info != null && info.TryGetYaw(out myYaw);
            var charging = Line.Mode == LineMode.Charge;
            var officerMoving = (Line.Following || Line.IsMoving) && Line.OfficerSpeed >= 0.5f;
            var officerSpeed = officerMoving ? Line.OfficerSpeed : 0f;
            var officer = Players.Get(Line.Owner.PlayerId);
            var officerYaw = faceYaw;
            if (officer != null && officer.TryGetYaw(out var oy)) officerYaw = oy;

            var dist = Line.Flat(target - pos).magnitude;
            LastSteerDistance = dist;

            // Demi-tour en cours (recul puis saut en tournant, comme un joueur) : on le laisse finir.
            if (_volteStep > 0 && Volte(now)) return false;

            // Officier arrêté : halte près de sa place (un cheval ne se gare pas au mètre), puis pivot doux vers le front.
            if (!charging && !officerMoving
                && (dist <= arriveRadius * 2f || (Settled && dist <= Mathf.Max(arriveRadius * 4f, HorseSettledKeep))))
            {
                // Arrivée lancée au galop : cabrage (arrêt d'urgence) plutôt qu'un long freinage qui dépasse la place.
                if (!Settled && _horseGear >= 3 && now >= _rearReadyAt && VehicleId >= 0)
                {
                    _rearReadyAt = now + 4f;
                    BotCommands.HorseRear(VehicleId);
                }
                Settled = true;
                var pivot = 0f;
                if (hasYaw)
                {
                    var wantYaw = Line.Following ? officerYaw : faceYaw;
                    var face = Mathf.DeltaAngle(myYaw, wantYaw);
                    if (Mathf.Abs(face) > HorsePivotDeadZone) pivot = Mathf.Clamp(face / 60f, -1f, 1f);
                }
                HorseDrive(0, pivot, now);
                return true;
            }
            Settled = false;

            // Halte en double colonne : les rangs se rangent du premier au dernier. Près de sa place, le cavalier attend à
            // l'arrêt que le rang de devant soit posé (Line.HaltWait, borné dans le temps) ; plus loin, il s'approche d'abord.
            if (!charging && !officerMoving && dist <= HorseHaltQueue
                && Line.Flat(target - SlotPosition).sqrMagnitude < 1f && Line.HaltWait(this, now))
            {
                HorseDrive(0, 0f, now);
                return false;
            }

            // Point de suivi, en marche : en colonne, sur la trace de l'officier quelques mètres devant le cavalier (il tourne là
            // où l'officier a tourné, pas tous ensemble) ; sinon un peu en avant de la place, dans la direction de la place.
            // Le cheval vise ce point au lieu de la place elle-même : pas de zigzag derrière une place qui bouge.
            var aim = target;
            var lead = Mathf.Clamp(officerSpeed * HorseLeadTime, 3f, HorseLeadMax);
            // Très loin de sa place (après un demi-tour de l'officier, vu en jeu : cavaliers partis à l'opposé pour finir la
            // boucle, 30 à 50 m de retard) : raccourci droit vers la place au lieu de refaire toute la trace.
            var shortcut = dist > HorseShortcutDist;
            var myBehind = 0f;
            var onTrail = officerMoving && !charging && !shortcut && OnTrail && Line.Following && Line.TrailBehindOf(pos, out myBehind, out _);
            // Écart le long de la trace (m, positif = en retard) : jusqu'à sa place, et jusqu'à CavalryRowGap m derrière celui
            // qui le précède dans sa colonne. Le plus petit des deux règle l'allure : jamais devant sa place, jamais collé au
            // précédent. Précédent hors de la trace ou resté loin derrière (bloqué) : sa place seule compte, il le double.
            var trailErr = 0f;
            if (onTrail)
            {
                Line.TrailAimAt(myBehind, lead, this, out aim);
                _trailBehind = myBehind;
                _trailBehindAt = now;
                trailErr = myBehind - TrailBehind;
                _dbgLag = trailErr;
                _dbgLagAt = now;
                _dbgMateGap = float.NaN;
                var ahead = ColumnAhead;
                if (ahead != null && ahead.Alive && ahead.Mounted && ahead.TrailBehindNow(now, out var mateBehind))
                {
                    _dbgMateGap = myBehind - mateBehind;
                    var mateErr = myBehind - mateBehind - Line.CavalryRowGap;
                    if (trailErr - mateErr < HorseMateGiveUp) trailErr = Mathf.Min(trailErr, mateErr);
                }
            }
            if (!onTrail) aim = target;
            if (officerMoving && !charging && !onTrail)
                aim = target + Formation.Forward(SlotYaw) * lead;
            var toAim = Line.Flat(aim - pos);
            var heading = Mathf.Atan2(toAim.x, toAim.z) * Mathf.Rad2Deg;
            var delta = hasYaw ? Mathf.DeltaAngle(myYaw, heading) : 0f;

            // But derrière le cheval et pas tout près : demi-tour sur place (recul, puis saut en tournant) au lieu d'une
            // grande boucle. Pas en pleine charge (les passages gèrent la sortie).
            // Pas de demi-tour sur place quand l'officier galope : on tourne au galop.
            // Seulement en marche derrière l'officier (son demi-tour), et une fois par changement de direction : à la mise en
            // formation, le recul se relançait toutes les 4 s tant que la place restait derrière (vu en jeu : recul en boucle).
            if (Mathf.Abs(delta) < 60f) _volteArmed = true;
            // Officier arrêté et place derrière le cheval : arrêt, pivot sur place, puis départ au pas. Jamais de marche arrière.
            if (!charging && !officerMoving && hasYaw)
            {
                var off = Mathf.Abs(delta);
                if (!_pivoting && off > PivotStart && now >= _pivotReadyAt) { _pivoting = true; _pivotSince = now; }
                else if (_pivoting && (off < PivotEnd || now - _pivotSince > PivotMax))
                {
                    _pivoting = false;
                    // Pivot sans effet (cheval qui ne tourne pas à l'arrêt) : on laisse le virage au pas faire le travail.
                    if (off >= PivotEnd) _pivotReadyAt = now + 3f;
                }
                if (_pivoting)
                {
                    HorseDrive(0, Mathf.Sign(delta), now);
                    return false;
                }
            }
            else _pivoting = false;
            if (!charging && hasYaw && Mathf.Abs(delta) > VolteAngle && dist > VolteMinDist && now >= _volteReadyAt
                && officerMoving && _volteArmed && officerSpeed < HorseCanter && EnsureHorse())
            {
                _volteArmed = false;
                _volteStep = 1;
                _volteSign = Mathf.Sign(delta);
                _volteAt = now;
                _volteReadyAt = now + VolteCooldown;
                Volte(now);
                return false;
            }

            int gear;
            if (charging) gear = 4;
            else
            {
                // Allure continue (z58) : vitesse voulue = vitesse de l'officier + correction proportionnelle à l'écart le
                // long de la trace (trailErr : à sa place, et à celui qui le précède dans sa colonne). L'allure en est tirée
                // avec un seuil d'aller-retour (PaceFor), sans palier ni attente : les anciens paliers (un cran à la fois, tenu
                // 0,8 s, après avoir constaté l'écart) laissaient les cavaliers en retard.
                var maxGear = 4;
                var marchYaw = Line.Following ? Line.Yaw : officerYaw;
                var behindBy = Vector3.Dot(Line.Flat(target - pos), Formation.Forward(marchYaw));
                var officerGear = officerMoving ? Mathf.Max(1, GearFor(officerSpeed)) : 0;
                float wanted;
                if (onTrail) wanted = officerSpeed + trailErr * HorseGapGain;
                else if (!officerMoving) wanted = dist * HorseGapGain;
                // Hors trace (raccourci, coin) : devant sa place, on se laisse rattraper ; loin, on y revient au plus vite.
                else if (behindBy < -HorsePlaced) wanted = officerSpeed - HorseDropBack;
                else if (dist > HorsePlaced) wanted = officerSpeed + (dist - HorsePlaced) * HorseGapGain;
                else wanted = officerSpeed + behindBy * HorseGapGain;
                gear = PaceFor(Mathf.Clamp(wanted, 0f, HorseMaxSpeed), _horseGear);
                // L'allure de l'officier est copiée dès qu'elle monte (galop immédiat), le temps que sa vitesse mesurée suive ;
                // sauf pour un cavalier nettement devant sa place.
                if (officerGear > _officerGearSeen) _paceCopyUntil = now + HorsePaceCopy;
                _officerGearSeen = officerGear;
                if (now < _paceCopyUntil && officerMoving && (onTrail ? trailErr : behindBy) > -HorsePlaced)
                    gear = Mathf.Max(gear, officerGear);
                // Mise en place, officier arrêté : au pas tant que la place n'est pas devant, au trot dans les derniers mètres
                // (un cheval lancé dépasse sa place puis doit y revenir).
                if (!officerMoving)
                {
                    if (Mathf.Abs(delta) > 60f) maxGear = 1;
                    else if (dist < HorseFormSlow) maxGear = 2;
                    gear = Mathf.Min(gear, maxGear);
                }
                // Grand écart de cap : on tourne à allure modérée (rayon de virage plus court), sans s'arrêter.
                // En rattrapage, on tourne plus vite (un cran de plus) : le retard se creusait à chaque virage.
                var catchUp = dist > HorseFarBehindCatchUp ? 1 : 0;
                // Officier rapide ou cavalier en retard : pas de freinage dans les courbes (demande de l'utilisateur) ; le
                // cavalier garde son allure quitte à dépasser sa place, puis s'y replace. Seul un but presque derrière lui
                // (plus de 150°) le fait ralentir.
                var keepPace = (officerMoving && officerSpeed >= HorseCanter) || dist > HorsePlaced;
                if (keepPace) { if (Mathf.Abs(delta) > 150f) gear = Mathf.Min(gear, 2); }
                else if (dist > HorseShortcutDist && Mathf.Abs(delta) <= 90f) { }
                else if (Mathf.Abs(delta) > 120f) gear = Mathf.Min(gear, 1 + catchUp);
                else if (Mathf.Abs(delta) > 60f) gear = Mathf.Min(gear, 2 + catchUp);
            }
            // Camarade dans le couloir devant : retenue au contact seulement
            // (on ralentit derrière lui au lieu de le percuter). En charge aussi, sauf au contact seulement.
            if (gear > 1 && hasYaw)
            {
                var mate = MateAhead(pos, myYaw, out var gap);
                // Au contact seulement : pas plus vite que lui (sans cran de moins, qui se propageait dans toute la colonne et
                // la laissait au pas). Plus loin, aucune retenue.
                // Pas en rattrapage : les cavaliers côte à côte en 2 colonnes se retenaient l'un l'autre (allure 3 au lieu de 4
                // derrière un officier au galop).
                if (mate != null && gap < HorseCollideClose && dist <= HorseFarBehindCatchUp) gear = Mathf.Max(1, Mathf.Min(gear, mate.HorseGear));
            }
            // Virage proportionnel à l'écart de cap ; plus doux au galop (grand rayon, pas de godille).
            var turn = 0f;
            if (Mathf.Abs(delta) > HorseTurnDeadZone)
            {
                turn = Mathf.Clamp(delta / HorseTurnFull, -1f, 1f);
                if (gear >= 3 && !charging) turn *= 0.7f;
            }
            HorseDrive(gear, turn, now);
            return false;
        }

        // ---- Demi-tour et cabrage ----
        private const float VolteAngle = 135f;
        private const float VolteMinDist = 6f;
        private const float VolteCooldown = 4f;
        private const float VolteBack = 0.5f;
        private const float VolteSpin = 1.1f;
        private int _volteStep;
        private float _volteSign;
        private float _volteAt;
        private float _volteReadyAt;
        private float _rearReadyAt;
        private bool _volteArmed = true;
        // Pivot sur place : commence au-delà de PivotStart (°) d'écart de cap, finit sous PivotEnd, PivotMax s au plus.
        private const float PivotStart = 100f;
        private const float PivotEnd = 30f;
        private const float PivotMax = 4f;
        private bool _pivoting;
        private float _pivotSince;
        private float _pivotReadyAt;
        // Mise en place : distance (m) sous laquelle le cavalier ne dépasse pas le trot.
        private const float HorseFormSlow = 12f;

        /// <summary>Demi-tour : recul en tournant, puis saut en tournant (le cheval pivote). Vrai tant qu'il dure.</summary>
        private bool Volte(float now)
        {
            if (VehicleId < 0) { _volteStep = 0; return false; }
            if (_volteStep == 1)
            {
                if (now - _volteAt < VolteBack) { SetHorseAxis(_volteSign, -1f); return true; }
                BotCommands.HorseJump(VehicleId);
                _volteStep = 2;
                _volteAt = now;
            }
            if (now - _volteAt < VolteSpin) { SetHorseAxis(_volteSign, 1f); return true; }
            _volteStep = 0;
            _horseGear = 1;
            _gearWanted = -1;
            return false;
        }

        // Retard au-delà duquel le rattrapage peut aller jusqu'au galop (m).
        private const float HorseFarBehindCatchUp = 10f;
        // Cavalier « à sa place » en dessous de cette distance (m) ; au-delà, il s'y remet au galop.
        private const float HorsePlaced = 6f;
        // Au-delà, raccourci droit vers la place au lieu de suivre la trace (m).
        private const float HorseShortcutDist = 20f;

        // Point de suivi : avance (s) sur la place selon la vitesse de l'officier, plafonnée (m).
        private const float HorseLeadTime = 1.2f;
        private const float HorseLeadMax = 8f;
        // Écart de cap (°) pour lequel le cheval tourne à fond.
        private const float HorseTurnFull = 45f;

        // Cône devant le cheval où un camarade compte comme obstacle : longueur, demi-largeur, et distance de contact.
        // Deux colonnes à 4 m : demi-largeur sous 2 m, pour ne pas prendre le voisin de rang pour un obstacle.
        private const float HorseCollideAhead = 10f;
        private const float HorseCollideSide = 1.8f;
        private const float HorseCollideClose = 4f;
        // Allure continue : correction de vitesse (m/s) par mètre d'écart le long de la trace [TEST].
        private const float HorseGapGain = 0.6f;
        // Vitesse la plus haute d'un cheval de bot (m/s, pas de sprint).
        private const float HorseMaxSpeed = 7.2f;
        // Hors trace et devant sa place : vitesse retirée à celle de l'officier pour se laisser rattraper (m/s).
        private const float HorseDropBack = 2f;
        // Durée (s) pendant laquelle l'allure de l'officier qui vient de monter est copiée telle quelle.
        private const float HorsePaceCopy = 1f;
        // Précédent de colonne resté à plus de tant de mètres derrière sa propre place : on ne se règle plus sur lui.
        private const float HorseMateGiveUp = 12f;
        // Précédent de colonne à plus de tant de mètres de la trace : il ne sert plus de repère.
        private const float HorseMateOff = 8f;
        // Halte : distance (m) à sa place sous laquelle le cavalier attend que le rang de devant soit posé.
        private const float HorseHaltQueue = 12f;
        // Vitesses (m/s) de passage entre allures d'un cheval de bot (pas 1,5, trot 3,5, petit galop ~5, galop ~7), et marge
        // d'aller-retour autour de chaque seuil [TEST].
        private static readonly float[] PaceUp = { 0f, 2.5f, 4.3f, 6f };
        private const float PaceMargin = 0.35f;
        private int _officerGearSeen;
        private float _paceCopyUntil;
        private float _trailBehind;
        private float _trailBehindAt = -10f;

        /// <summary>Allure (1 à 4) pour une vitesse voulue, à partir de l'allure en cours : seuil d'aller-retour, pas de palier.</summary>
        private static int PaceFor(float speed, int current)
        {
            var g = Mathf.Clamp(current, 1, 4);
            while (g < 4 && speed > PaceUp[g] + PaceMargin) g++;
            while (g > 1 && speed < PaceUp[g - 1] - PaceMargin) g--;
            return g;
        }

        /// <summary>
        /// Distance du cavalier à l'officier le long de la trace : la dernière mesurée par son propre pilotage (moins de
        /// 0,5 s), sinon mesurée ici. Faux s'il est hors de la trace.
        /// </summary>
        public bool TrailBehindNow(float now, out float behind)
        {
            behind = _trailBehind;
            if (now - _trailBehindAt < 0.5f) return true;
            return TryGetPosition(out var p) && Line.TrailBehindOf(p, out behind, out var off) && off < HorseMateOff;
        }

        /// <summary>Cavalier de l'escadron le plus proche juste devant (dans le couloir du cheval), ou null.</summary>
        private Bot MateAhead(Vector3 pos, float yaw, out float gap)
        {
            gap = float.MaxValue;
            Bot best = null;
            var forward = Formation.Forward(yaw);
            var right = Formation.Right(yaw);
            foreach (var mate in Line.Bots)
            {
                if (mate == this || !mate.Alive || !mate.TryGetPosition(out var mp)) continue;
                var d = Line.Flat(mp - pos);
                var ahead = Vector3.Dot(d, forward);
                if (ahead <= 0f || ahead > HorseCollideAhead || Mathf.Abs(Vector3.Dot(d, right)) > HorseCollideSide || ahead >= gap) continue;
                gap = ahead;
                best = mate;
            }
            return best;
        }

        private static int GearFor(float speed) => speed < 0.8f ? 0 : speed < HorseTrot ? 1 : speed < HorseCanter ? 2 : speed < HorseGallop ? 3 : 4;
        // Arrêté : un cavalier posé ne repart pas tant qu'il reste à moins de tant de mètres de sa place (sinon il piétine ;
        // 12 m laissait des lignes très lâches, un cavalier « arrivé » à 8 m de sa place).
        private const float HorseSettledKeep = 6f;
        // Seuils de vitesse (m/s) entre les allures du cheval : pas, trot, galop, grand galop [TEST]. Abaissés en 0.5.0 l :
        // au galop l'officier allait moins vite que 6 m/s et ses cavaliers restaient au trot.
        // Seuils entre allures, au milieu des vitesses d'un joueur mesurées en jeu (TheCrack, 2026-11-08, z34) : pas 1,4 m/s,
        // trot 2,9, petit galop 5,3, galop 7,1-7,2, sprint 8,8. Cheval d'un bot : 1,5 / 3,5 / 4,1-5,9 / 6,4-7,2 ; pas de sprint
        // possible (le jeu ne l'accorde qu'avec la touche Shift d'un joueur, ServerVehicle).
        private const float HorseTrot = 2.2f;
        private const float HorsePivotDeadZone = 20f;
        private const float HorseCanter = 4.1f;
        private const float HorseGallop = 6.2f;
        private int _horseGear = -1;
        public int HorseGear => _horseGear;
        private int _gearWanted = -1;
        private int _horseCap = -1;
        private float _spdAt;
        private Vector3 _spdPos;
        private float _fwdSpeed;
        private bool _halting;
        private int _haltFixes;
        private float _haltCheckAt;
        // Vitesse (m/s) sous laquelle le cheval est tenu pour arrêté, et au-dessus de laquelle il dérive à l'arrêt.
        // Le pas d'un cheval de bot fait 1,5 m/s (avant comme arrière) : sous 0,9 m/s mesuré, le jeu l'a déjà arrêté.
        private const float HorseStopSpeed = 0.9f;
        private const float HorseDriftSpeed = 0.5f;
        private float _nudgeUntil;
        private float _nudgeY;
        private int _backwardChecks;
        // Impulsion inverse qui annule une dérive à l'arrêt, tenue jusqu'à l'arrêt mesuré et bornée d'après le jeu
        // [CODE, ServerVehicle] : arrêté, y = -1 tenu 0,5 s (delayToSlowdown) lance la marche arrière, et y = 1 tenu 0,25 s
        // (delayToSpeedup) relance le pas. L'ancienne impulsion fixe de 0,3 s en avant dépassait 0,25 s : le cheval sortait
        // de la marche arrière pour repartir au pas (vu en jeu, z59 : dérives de -1,5 puis +1,5 m/s).
        // Depuis le pas, y = -1 arrête le cheval à la première image : impulsion courte, loin des 0,5 s de la marche arrière.
        private const float HorseNudgeBack = 0.2f;
        private const float HorseNudgeForward = 0.12f;
        // Cabrage [CODE, ServerVehicle] : cheval arrêté par le jeu pendant 1,75 s ; aucun changement d'allure ni sortie de
        // marche arrière pendant 3 s (lastVehicleAttackTime). Marges comprises.
        private const float HorseRearHalt = 2f;
        private const float HorseRearLock = 3.2f;
        /// <summary>Instant du dernier cabrage (le délai avant le suivant est de 4 s, voir SteerHorse).</summary>
        private float RearAt => _rearReadyAt - 4f;
        // Corrections de dérive par halte avant de rendre le cheval au jeu (dernier recours).
        private const int HorseHaltFixes = 4;
        private float _brakeUntil;
        private float _haltWatchUntil;
        /// <summary>
        /// Arrêt du cheval en cours (freinage, contrôle de dérive) : le bot doit être piloté à chaque passage, même posé.
        /// Un bot posé n'est piloté que toutes les 0,4 s : le frein restait tenu trop longtemps, d'où la marche arrière.
        /// </summary>
        public bool HorseBusy => Mounted && Clock.Now < _haltWatchUntil;

        private float _dbgLag, _dbgLagAt = -10f, _dbgMateGap = float.NaN;
        /// <summary>
        /// Suivi du cavalier pour « cmd debug on » : allure voulue / allure réelle (d'après la vitesse mesurée, en m/s),
        /// retard le long de la trace (m, positif = en retard ; hors trace : distance à sa place), écart au cavalier
        /// précédent de sa colonne, posé ou non.
        /// </summary>
        public string HorseDebug(float now)
        {
            var real = Mathf.Abs(_fwdSpeed) < HorseDriftSpeed ? 0 : _fwdSpeed < 0f ? -1 : PaceFor(_fwdSpeed, 1);
            var onTrail = now - _dbgLagAt < 1f;
            return "#" + PlayerId + (OnFoot ? " à pied" : " allure " + _horseGear + "/" + real + " (" + ServerConsole.Num(_fwdSpeed) + " m/s)")
                   + (onTrail ? " retard " + ServerConsole.Num(_dbgLag) : " place à " + ServerConsole.Num(LastSteerDistance))
                   + (onTrail && !float.IsNaN(_dbgMateGap) ? " précédent " + ServerConsole.Num(_dbgMateGap) : "")
                   + (Settled ? " posé" : _halting ? " freine" : "");
        }

        /// <summary>
        /// Allure voulue (0 arrêt, 1 pas … 4 galop) et virage. Le jeu [CODE, ServerVehicle] : tant que y = 1, l'allure monte
        /// jusqu'au plafond imposé (forceCappedSpeed : l'allure prend directement la valeur du plafond, sauf depuis le galop) ;
        /// y = 0 garde l'allure ; y = -1 la baisse d'un cran par 0,5 s et arrête le cheval depuis le pas (puis recule : bref).
        /// </summary>
        private void HorseDrive(int gear, float turn, float now)
        {
            if (!EnsureHorse()) return;
            if (Automod.GeneralChargeActive && gear > 2) gear = 2;
            var cap = Mathf.Clamp(gear, 1, 4);
            if (cap != _horseCap && BotCommands.HorseCap(VehicleId, cap)) _horseCap = cap;
            if (gear != _horseGear)
            {
                // Arrêt : freinage jusqu'à l'arrêt mesuré (vitesse relevée à la position), borné par un cran de 0,5 s par
                // allure. L'ancien freinage à durée fixe finissait en marche arrière, que la correction relançait en avant.
                if (gear == 0)
                {
                    _halting = true;
                    _haltFixes = 0;
                    // Un cran de 0,5 s par allure au-dessus du pas, puis l'arrêt depuis le pas : y = -1 ne doit pas rester
                    // tenu 0,5 s après l'arrêt (marche arrière).
                    _brakeUntil = now + 0.5f * (Mathf.Clamp(_horseGear, 1, 4) - 1) + 0.3f;
                    _haltWatchUntil = _brakeUntil + 3f;
                    // Cabrage à l'instant (arrivée lancée) : le jeu arrête lui-même le cheval pendant 1,75 s [CODE,
                    // ServerVehicle.UpdateMovingVariables]. Aucun frein : y = -1 encore tenu à la fin du cabrage lançait la marche
                    // arrière, dont le jeu interdit de sortir pendant 3 s après un cabrage (vu en jeu, z60 : dérives de -1,6 m/s
                    // que les impulsions en avant n'annulaient pas).
                    if (now - RearAt < 0.5f)
                    {
                        _halting = false;
                        _nudgeUntil = 0f;
                        _haltCheckAt = RearAt + HorseRearHalt;
                        _haltWatchUntil = RearAt + HorseRearLock + 3f;
                    }
                }
                else
                {
                    _halting = false;
                    // Freinage depuis le galop (que le plafond ne baisse pas) ; un départ annule tout freinage en cours.
                    _brakeUntil = _horseGear == 4 && gear < 4 ? now + 0.6f : 0f;
                }
                _horseGear = gear;
            }
            // Vitesse du cheval dans son axe (m/s, négative en marche arrière), relevée toutes les 0,2 s.
            var sampled = false;
            if (TryGetPosition(out var hp) && Info != null && Info.TryGetYaw(out var hy))
            {
                if (_spdAt <= 0f || now - _spdAt > 1f) { _spdAt = now; _spdPos = hp; }
                else if (now - _spdAt >= 0.2f)
                {
                    _fwdSpeed = Vector3.Dot(Line.Flat(hp - _spdPos), Formation.Forward(hy)) / (now - _spdAt);
                    _spdAt = now;
                    _spdPos = hp;
                    sampled = true;
                }
            }
            else _spdAt = 0f;
            float y;
            if (gear == 0)
            {
                if (_halting && (now >= _brakeUntil || (sampled && _fwdSpeed < HorseStopSpeed)))
                {
                    _halting = false;
                    _nudgeUntil = 0f;
                    _haltCheckAt = now + 0.5f;
                }
                // Impulsion inverse en cours : lâchée dès que la vitesse mesurée repasse sous le seuil (sinon à sa borne).
                else if (!_halting && now < _nudgeUntil)
                {
                    if (sampled && Mathf.Abs(_fwdSpeed) < HorseStopSpeed)
                    {
                        _nudgeUntil = 0f;
                        _haltCheckAt = now + 0.4f;
                    }
                }
                // Arrêté, y = 0 garde l'allure en cours : un cheval qui avance ou recule encore dériverait sans fin. Impulsion
                // en sens inverse (HorseHaltFixes au plus par halte) ; en dernier recours le contrôle du cheval est repris à zéro.
                else if (!_halting && sampled && now >= _haltCheckAt && Mathf.Abs(_fwdSpeed) > HorseDriftSpeed)
                {
                    // Marche arrière dans les 3 s qui suivent un cabrage : le jeu refuse d'en sortir, on attend sans compter d'essai.
                    if (_fwdSpeed < 0f && now < RearAt + HorseRearLock)
                    {
                        _haltCheckAt = RearAt + HorseRearLock;
                        _haltWatchUntil = _haltCheckAt + 3f;
                    }
                    else if (_haltFixes < HorseHaltFixes)
                    {
                        _haltFixes++;
                        _nudgeY = _fwdSpeed < 0f ? 1f : -1f;
                        _nudgeUntil = now + (_nudgeY > 0f ? HorseNudgeForward : HorseNudgeBack);
                        _haltCheckAt = _nudgeUntil + 0.4f;
                        _haltWatchUntil = _nudgeUntil + 3f;
                    }
                    else if (_haltFixes == HorseHaltFixes)
                    {
                        _haltFixes++;
                        CmdLog.Info(this + " : cheval " + VehicleId + " dérive à l'arrêt (" + _fwdSpeed.ToString("0.0") + " m/s, "
                                    + HorseHaltFixes + " corrections, cabrage il y a " + Mathf.Min(99f, now - RearAt).ToString("0.0") + " s), contrôle repris.");
                        ReleaseHorse();
                        return;
                    }
                }
                y = _halting ? -1f : now < _nudgeUntil ? _nudgeY : 0f;
            }
            else
            {
                // En marche, un cheval qui recule malgré y = 1 est resté en marche arrière (vu en jeu : 50 m à reculons « au
                // galop ») : après 4 relevés de suite (0,8 s), le contrôle du cheval est repris à zéro.
                if (sampled && now >= _brakeUntil)
                {
                    if (_fwdSpeed < -0.6f)
                    {
                        if (++_backwardChecks >= 4)
                        {
                            _backwardChecks = 0;
                            CmdLog.Info(this + " : cheval " + VehicleId + " bloqué en marche arrière, contrôle repris.");
                            ReleaseHorse();
                            return;
                        }
                    }
                    else _backwardChecks = 0;
                }
                y = now < _brakeUntil ? -1f : 1f;
            }
            // Pas de virage pendant le freinage : le cheval finit de s'arrêter, puis pivote.
            SetHorseAxis(y < 0f && (gear > 0 || _halting) ? 0f : turn, y);
        }

        /// <summary>Rend le cheval au jeu (pied à terre) : plus d'axe ni de plafond imposés.</summary>
        public void ReleaseHorse()
        {
            if (VehicleId >= 0 && _horseForced) BotCommands.ForceHorse(VehicleId, false);
            _horseForced = false;
            VehicleId = -1;
        }

        private bool EnsureHorse()
        {
            if (!Alive || PlayerId < 0) return false;
            if (VehicleId < 0)
            {
                if (Clock.Now < _nextVehicleLookup) return false;
                _nextVehicleLookup = Clock.Now + 2f;
                VehicleId = BotCommands.FindHorse(PlayerId);
                if (VehicleId < 0)
                {
                    // Fin de manche ou chargement d'une carte (plus aucun cheval dans la liste du jeu) : ce n'est pas une perte,
                    // on ne passe pas à pied et on ne journalise rien (vu en jeu, z59 : 13 « cheval perdu » au changement de carte).
                    if (LineManager.RoundOver || BotCommands.HorsesListed == 0) return false;
                    // Il avait un cheval et n'en a plus : mort ou perdu.
                    if (_hadHorse && ++_horseMisses >= 2) LoseHorse("introuvable");
                    return false;
                }
                _hadHorse = true;
                _horseMisses = 0;
                _horseForced = false;
                _horseX = _horseY = float.NaN;
                _horseCap = -1;
                _horseGear = -1;
                CmdLog.Info(this + " : cheval " + VehicleId + " trouvé.");
            }
            if (!_horseForced)
            {
                if (!BotCommands.ForceHorse(VehicleId, true)) { VehicleId = -1; return false; }
                _horseForced = true;
            }
            return true;
        }

        private void SetHorseAxis(float x, float y)
        {
            if (!EnsureHorse()) return;
            x = Mathf.Round(x * 10f) / 10f;
            if (x == _horseX && y == _horseY) return;
            if (BotCommands.HorseAxis(VehicleId, x, y))
            {
                _horseX = x;
                _horseY = y;
            }
            // Cheval inconnu du jeu (mort, nouvelle apparition) : on le recherche.
            else VehicleId = -1;
        }

        public void SetAxis(float x, float y)
        {
            x = Mathf.Clamp(Quantize(x), -1f, 1f);
            y = Mathf.Clamp(Quantize(y), -1f, 1f);
            if (x == _sentX && y == _sentY) return;
            if (Sent(BotCommands.Move(PlayerId, x, y)))
            {
                _sentX = x;
                _sentY = y;
            }
        }

        /// <summary>
        /// Regard réel loin du dernier envoyé (vu en jeu : un bot accroupi qui tourne la tête en boucle alors que le mod ne lui
        /// envoie rien) : la rotation est renvoyée, au plus une fois par seconde. Pas pour un cavalier (le cheval tourne).
        /// </summary>
        private void HoldFacing(float now)
        {
            if (Mounted || float.IsNaN(_sentYaw) || now < _nextFacingFix) return;
            var info = Info;
            if (info == null || !info.TryGetYaw(out var real) || Mathf.Abs(Mathf.DeltaAngle(real, _sentYaw)) < FacingTolerance) return;
            _nextFacingFix = now + 1f;
            BotCommands.Rotate(PlayerId, _sentYaw);
        }
        private float _nextFacingFix;
        private const float FacingTolerance = 25f;

        public void SetYaw(float yaw)
        {
            yaw = Mathf.Repeat(yaw, 360f);
            if (!float.IsNaN(_sentYaw) && Mathf.Abs(Mathf.DeltaAngle(_sentYaw, yaw)) < YawStep) return;
            if (Sent(BotCommands.Rotate(PlayerId, yaw))) _sentYaw = yaw;
        }

        /// <summary>Inclinaison du tir (voir BotCommands.Pitch) ; 0 après TakeControl.</summary>
        public void SetPitch(float pitch)
        {
            if (Mathf.Abs(pitch - _sentPitch) < 0.02f) return;
            if (Sent(BotCommands.Pitch(PlayerId, pitch))) _sentPitch = pitch;
        }

        public void SetRunning(bool running)
        {
            var value = running ? 1 : 0;
            if (value == _sentRunning) return;
            if (Sent(BotCommands.SetRunning(PlayerId, running))) _sentRunning = value;
        }

        /// <summary>
        /// Action de joueur : mise en attente, puis envoyée en UNE commande à la fin du passage du bot (FlushActions). Deux
        /// commandes playerAction avant le FixedUpdate suivant s'écrasent [CODE, ServerCarbonPlayersManager.SetPlayerActions].
        /// </summary>
        public void Act(int playerAction)
        {
            if (!_pendingActions.Contains(playerAction)) _pendingActions.Add(playerAction);
        }

        public void FlushActions()
        {
            if (_pendingActions.Count == 0 || PlayerId < 0) return;
            BotCommands.Actions(PlayerId, _pendingActions);
            _pendingActions.Clear();
        }

        private readonly List<int> _pendingActions = new List<int>();

        /// <summary>Nom de la tâche de déplacement et de l'action en cours (diagnostic).</summary>
        public string TaskSummary()
        {
            var move = Movement != null ? Movement.Name : "aucune";
            return Actions.Count > 0 ? move + "+" + Actions[0].Name : move;
        }

        /// <summary>Cap envoyé au jeu (NaN si aucun), pour le diagnostic.</summary>
        public float SentYaw => _sentYaw;

        public void Shout(int voicePhrase)
        {
            BotCommands.Shout(PlayerId, voicePhrase);
        }

        /// <summary>Oublie les valeurs envoyées : tout sera renvoyé (nouveau bot, réapparition).</summary>
        public void ResetSent()
        {
            _sentX = _sentY = _sentYaw = float.NaN;
            _sentRunning = -1;
            _sentPitch = 0f;
        }

        private static float Quantize(float v)
        {
            return Mathf.Round(v / AxisStep) * AxisStep;
        }

        public override string ToString()
        {
            // Noms écrits à la main : Enum.ToString passe par la réflexion.
            return "bot #" + PlayerId + " (" + RoleName(Role) + ", " + GameIds.ClassName(Class) + ")";
        }

        public static string RoleName(BotRole role)
        {
            switch (role)
            {
                case BotRole.FlagBearer: return "porte-drapeau";
                case BotRole.Drummer: return "tambour";
                case BotRole.Officer: return "officier";
                case BotRole.Surgeon: return "médecin";
                default: return "soldat";
            }
        }
    }
}
