using System;
using System.Collections.Generic;
using UnityEngine;

namespace CommanderImmersion
{
    /// <summary>
    /// Points d'impact réels des boulets et des explosions. Aucun événement ne les donne aux mods, mais le jeu y pose une gerbe de
    /// terre ou une explosion prise dans une réserve d'objets nommée : on regarde ces objets s'allumer.
    /// </summary>
    public class ImpactWatcher
    {
        private const float ScanInterval = 0.1f; // une gerbe reste allumée bien plus longtemps
        private const float SearchInterval = 5f;

        private class Effect
        {
            public Transform Transform;
            public ImpactKind Kind;
            public bool Active;
            public Vector3 Position;
        }

        private class Pool
        {
            public string Name;
            public Transform Root;
            public int Count;
            public readonly HashSet<int> Seen = new HashSet<int>();
            public readonly List<Effect> Effects = new List<Effect>();
        }

        private readonly Pool[] _pools =
        {
            new Pool { Name = "Impacts Pool" },
            new Pool { Name = "Explosion Particle Effects Pool" },
        };

        private readonly Action<Vector3, ImpactKind> _onImpact;
        private float _nextScan;
        private float _nextSearch;

        public ImpactWatcher(Action<Vector3, ImpactKind> onImpact) => _onImpact = onImpact;

        /// <summary>Faux si le jeu a renommé ses réserves : on se rabat sur la position des victimes.</summary>
        public bool Ready => _pools[0].Root != null && _pools[1].Root != null;

        public void Tick()
        {
            var now = Time.time;
            if (now < _nextScan) return;
            _nextScan = now + ScanInterval;
            if (now >= _nextSearch && !Ready)
            {
                _nextSearch = now + SearchInterval;
                foreach (var pool in _pools) if (pool.Root == null) Attach(pool);
            }
            foreach (var pool in _pools)
            {
                if (pool.Root == null) continue;
                if (pool.Root.childCount != pool.Count) ReadNew(pool);
                Scan(pool);
            }
        }

        private static void Attach(Pool pool)
        {
            var found = GameObject.Find(pool.Name);
            pool.Root = found == null ? null : found.transform;
            pool.Count = 0;
            pool.Seen.Clear();
            pool.Effects.Clear();
        }

        /// <summary>Les noms ne sont lus qu'une fois par objet : Object.name alloue.</summary>
        private static void ReadNew(Pool pool)
        {
            pool.Count = pool.Root.childCount;
            for (var i = 0; i < pool.Count; i++)
            {
                var child = pool.Root.GetChild(i);
                if (!pool.Seen.Add(child.GetInstanceID())) continue;
                var kind = ImpactRules.KindOf(child.name);
                if (kind != ImpactKind.None) pool.Effects.Add(new Effect { Transform = child, Kind = kind });
            }
        }

        private void Scan(Pool pool)
        {
            for (var i = pool.Effects.Count - 1; i >= 0; i--)
            {
                var effect = pool.Effects[i];
                if (effect.Transform == null)
                {
                    pool.Effects.RemoveAt(i);
                    continue;
                }
                var active = effect.Transform.gameObject.activeSelf;
                if (active)
                {
                    var position = effect.Transform.position;
                    // Même objet resservi ailleurs entre deux passages : c'est un nouvel impact.
                    var impact = !effect.Active || (position - effect.Position).sqrMagnitude > 0.01f;
                    effect.Position = position;
                    effect.Active = true;
                    if (impact) _onImpact(position, effect.Kind);
                }
                else effect.Active = false;
            }
        }
    }
}
