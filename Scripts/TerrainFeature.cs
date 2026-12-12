using UnityEngine;

namespace CommanderImmersion
{
    /// <summary>Champ de bataille marqué : cratères, fusils et shakos laissés au sol jusqu'à la fin de la manche.</summary>
    public class TerrainFeature : Feature
    {
        // PlayerHealthChangedReason du jeu (valeurs entières).
        private const int FellInOcean = 3;
        private const int HitByCannonball = 5;
        private const int ExplosionRadius = 6;
        private const int DirectCannonballHit = 8;
        private const int KilledByAdmin = 9;
        private const int RespawningForNextRound = 10;
        private const int DiedViaTimeout = 14;

        private readonly Craters _craters = new Craters();
        private readonly FallenGear _gear = new FallenGear();
        private readonly ImpactWatcher _impacts;
        private bool _enabled = true;

        public override string Name => "terrain";

        public TerrainFeature() => _impacts = new ImpactWatcher(OnImpact);

        public override void OnConfig(string key, string value)
        {
            if (key == "terrain") _enabled = value != "false";
        }

        private void OnImpact(Vector3 position, ImpactKind kind)
        {
            UniformsFeature.Splash(position, ImpactRules.SplashRadius(kind));
            if (_enabled) _craters.Add(position, kind);
        }

        public override void OnHurt(int playerId, int oldHp, int newHp, int reason)
        {
            var soldier = Soldiers.Get(playerId);
            if (soldier == null || soldier.Body == null) return;
            // Repli : sans les effets du jeu, l'impact est supposé aux pieds de la victime (un tir sans victime ne marque rien).
            if (!_impacts.Ready && (reason == HitByCannonball || reason == DirectCannonballHit || reason == ExplosionRadius))
                OnImpact(soldier.Body.transform.position, reason == ExplosionRadius ? ImpactKind.Explosion : ImpactKind.Ball);
            // Bots retirés par Commander (slay), noyés, changement de manche : pas des morts au combat.
            if (!_enabled || newHp != 0 || reason == FellInOcean || reason == KilledByAdmin || reason == RespawningForNextRound
                || reason == DiedViaTimeout) return;
            _gear.Died(soldier.Body, WearsShako(soldier.Faction, soldier.PlayerClass));
        }

        private static bool WearsShako(int faction, int playerClass)
        {
            if (faction == 9 || faction == 11 || faction == 12) return false; // corsaires, guerre d'indépendance
            switch (playerClass)
            {
                case 1:  // ligne
                case 10: // carabinier
                case 11: // léger
                case 18: // grenadier
                case 19: // musicien
                case 20: // sergent
                    return true;
                default:
                    return false;
            }
        }

        public override void Tick()
        {
            _impacts.Tick();
            if (_enabled) _gear.Tick();
        }

        public override void Clear()
        {
            _craters.Clear();
            _gear.Clear();
        }
    }
}
