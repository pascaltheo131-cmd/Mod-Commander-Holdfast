using System.Collections.Generic;
using UnityEngine;

namespace CommanderImmersion
{
    /// <summary>
    /// Uniformes qui se salissent. On teinte la couleur du matériau par un MaterialPropertyBlock : les matériaux partagés du jeu et
    /// des packs d'uniformes ne sont jamais modifiés. Un rendu teinté sort du SRP Batcher : d'où la distance maximale.
    /// </summary>
    public class UniformsFeature : Feature
    {
        private const float MaxDistance = 70f;
        private const float HeadWeight = 0.35f; // visage et coiffure sont dans le même matériau
        private const int PerFrame = 8;

        private static readonly int BetterLitTint = Shader.PropertyToID("_Tint");
        private static readonly int UrpBaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly List<Renderer> Found = new List<Renderer>();
        private static readonly List<Material> Materials = new List<Material>();

        private struct Part
        {
            public Renderer Renderer;
            public int Property;
            public Color Clean;
            public float Weight;
            public bool HadBlock;
        }

        private class Man
        {
            public int Id;
            public Transform Model;
            public readonly List<Part> Parts = new List<Part>();
            public Grime Grime;
            public int Applied;
            public float LastTick;
            public bool Dead;
        }

        private static UniformsFeature _instance;
        private readonly Dictionary<int, Man> _living = new Dictionary<int, Man>();
        private readonly List<Man> _all = new List<Man>(); // vivants, et morts dont le corps est encore affiché
        private MaterialPropertyBlock _block;
        private bool _enabled = true;
        private bool _resync = true;
        private int _cursor;

        public override string Name => "uniformes";

        public UniformsFeature() => _instance = this;

        public override void OnConfig(string key, string value)
        {
            if (key == "uniformes") _enabled = value != "false";
        }

        /// <summary>Terre projetée par un impact (TerrainFeature).</summary>
        public static void Splash(Vector3 position, float radius)
        {
            foreach (var man in _instance._all)
                if (!man.Dead && man.Model != null) man.Grime.Splash(Vector3.Distance(man.Model.position, position), radius);
        }

        public override void OnSpawned(int playerId, int faction, int playerClass, GameObject body)
        {
            if (!_enabled) return;
            OnLeft(playerId);
            Track(playerId, body);
        }

        public override void OnShoot(int playerId, bool dryShot)
        {
            if (!dryShot && _living.TryGetValue(playerId, out var man)) man.Grime.Shot();
        }

        /// <summary>Le corps garde sa saleté ; ses rendus sont remis à neuf quand le jeu les reprend (Refresh).</summary>
        public override void OnHurt(int playerId, int oldHp, int newHp, int reason)
        {
            if (newHp == 0) OnLeft(playerId);
        }

        public override void OnLeft(int playerId)
        {
            if (!_living.TryGetValue(playerId, out var man)) return;
            man.Dead = true;
            _living.Remove(playerId);
        }

        public override void Tick()
        {
            if (!_enabled) return;
            if (_resync)
            {
                // Mod rallumé en cours de manche : les hommes déjà là repartent propres.
                _resync = false;
                foreach (var s in Soldiers.All.Values)
                    if (s.Alive && s.Body != null && !_living.ContainsKey(s.Id)) Track(s.Id, s.Body);
            }
            var camera = Camera.main;
            if (camera == null) return;
            var eye = camera.transform.position;
            for (var n = Mathf.Min(PerFrame, _all.Count); n > 0 && _all.Count > 0; n--)
            {
                if (--_cursor < 0 || _cursor >= _all.Count) _cursor = _all.Count - 1;
                if (!Refresh(_all[_cursor], eye)) _all.RemoveAt(_cursor);
            }
        }

        /// <summary>Faux quand il n'y a plus rien à suivre.</summary>
        private bool Refresh(Man man, Vector3 eye)
        {
            var first = man.Parts[0].Renderer;
            if (first == null)
            {
                Forget(man);
                return false;
            }
            if (man.Dead)
            {
                if (first.gameObject.activeInHierarchy) return true;
                Clean(man);
                return false;
            }
            man.Grime.Wear(Time.time - man.LastTick);
            man.LastTick = Time.time;
            var level = man.Grime.Level;
            if (level == man.Applied || man.Model == null || (man.Model.position - eye).sqrMagnitude > MaxDistance * MaxDistance) return true;
            man.Applied = level;
            foreach (var part in man.Parts) Paint(part, man.Grime.Apply(part.Clean, part.Weight));
            return true;
        }

        private void Track(int playerId, GameObject body)
        {
            var model = SoldierModel.Find(body);
            if (model == null) return;
            var man = new Man { Id = playerId, Model = model, LastTick = Time.time };
            model.GetComponentsInChildren(true, Found);
            foreach (var renderer in Found)
                if (SoldierModel.IsClothing(renderer)) AddPart(man, renderer);
            Found.Clear();
            if (man.Parts.Count == 0) return;
            _living[playerId] = man;
            _all.Add(man);
        }

        private void AddPart(Man man, Renderer renderer)
        {
            // Rendu resservi par le jeu avant notre passage : l'ancien porteur est nettoyé d'abord.
            if (renderer.HasPropertyBlock()) CleanFormerWearer(renderer);

            renderer.GetSharedMaterials(Materials);
            var property = 0;
            var clean = Color.white;
            for (var i = 0; i < Materials.Count; i++)
            {
                var material = Materials[i];
                var id = material == null ? 0
                    : material.HasProperty(BetterLitTint) ? BetterLitTint
                    : material.HasProperty(UrpBaseColor) ? UrpBaseColor : 0;
                // Shader inconnu, ou plusieurs couleurs sur un même rendu (un seul bloc pour toutes) : on n'y touche pas.
                if (id == 0 || (i > 0 && (id != property || material.GetColor(id) != clean)))
                {
                    property = 0;
                    break;
                }
                property = id;
                clean = material.GetColor(id);
            }
            Materials.Clear();
            if (property == 0) return;

            // L'uniforme est attaché à la hanche, la tête au buste ; les coiffures rigides n'ont pas d'os mais sont sous la tête.
            var skin = renderer as SkinnedMeshRenderer;
            var head = skin != null ? skin.rootBone != null && skin.rootBone.name == "Chest" : renderer.transform.parent != man.Model;
            man.Parts.Add(new Part
            {
                Renderer = renderer,
                Property = property,
                Clean = clean,
                Weight = head ? HeadWeight : 1f,
                HadBlock = renderer.HasPropertyBlock(),
            });
        }

        private void CleanFormerWearer(Renderer renderer)
        {
            for (var i = _all.Count - 1; i >= 0; i--)
            {
                var former = _all[i];
                foreach (var part in former.Parts)
                {
                    if (part.Renderer != renderer) continue;
                    Clean(former);
                    Forget(former);
                    _all.RemoveAt(i);
                    return;
                }
            }
        }

        private void Forget(Man man)
        {
            if (_living.TryGetValue(man.Id, out var current) && current == man) _living.Remove(man.Id);
        }

        private void Paint(Part part, Color color)
        {
            if (part.Renderer == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            part.Renderer.GetPropertyBlock(_block); // garde ce qu'un autre mod y aurait mis
            _block.SetColor(part.Property, color);
            part.Renderer.SetPropertyBlock(_block);
        }

        private void Clean(Man man)
        {
            if (man.Applied == 0) return;
            foreach (var part in man.Parts)
            {
                if (part.HadBlock) Paint(part, part.Clean);
                else if (part.Renderer != null) part.Renderer.SetPropertyBlock(null);
            }
        }

        public override void Clear()
        {
            foreach (var man in _all) Clean(man);
            _all.Clear();
            _living.Clear();
            _resync = true;
        }
    }
}
