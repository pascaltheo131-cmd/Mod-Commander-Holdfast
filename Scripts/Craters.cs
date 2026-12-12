using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace CommanderImmersion
{
    /// <summary>Cratères en decals URP (le rendu du jeu les gère déjà, et en exclut les soldats). Nombre fixe, le plus ancien resservi.</summary>
    public class Craters
    {
        private const int Max = 150;
        private const float DrawDistance = 150f;
        private const int TextureSize = 256;
        private const int TerrainLayer = 1 << 9;
        private const int StaticLayer = 1 << 13;

        private readonly List<DecalProjector> _decals = new List<DecalProjector>();
        private int _next;
        private bool _unavailable;
        private GameObject _root;
        private Material _material;
        private Texture2D _color;
        private Texture2D _normal;

        public void Add(Vector3 position, ImpactKind kind)
        {
            if (_unavailable) return;
            // Une explosion peut avoir lieu sur un plancher : terrain seulement. La gerbe de terre, elle, prouve un sol meuble.
            var layers = kind == ImpactKind.Ball ? TerrainLayer | StaticLayer : TerrainLayer;
            if (!Physics.Raycast(position + Vector3.up, Vector3.down, out var hit, 3.5f, layers, QueryTriggerInteraction.Ignore)
                || hit.normal.y < 0.6f) return;
            if (_material == null && !Create()) return;

            var size = ImpactRules.Diameter(kind) * Random.Range(0.85f, 1.2f);
            foreach (var old in _decals)
            {
                if ((old.transform.position - hit.point).sqrMagnitude > 0.5f) continue;
                // Deux coups au même endroit : un trou plus large, pas un decal de plus.
                var wider = Mathf.Min(6f, Mathf.Max(old.size.x, size) * 1.1f);
                old.size = new Vector3(wider, wider, old.size.z);
                return;
            }
            var decal = Next();
            decal.transform.SetPositionAndRotation(hit.point,
                Quaternion.LookRotation(-hit.normal, Vector3.ProjectOnPlane(Random.onUnitSphere, hit.normal)));
            decal.size = new Vector3(size, size, 1.2f);
        }

        private DecalProjector Next()
        {
            if (_decals.Count == Max)
            {
                _next = (_next + 1) % Max;
                return _decals[_next];
            }
            var host = new GameObject("Crater");
            host.transform.SetParent(_root.transform);
            var decal = host.AddComponent<DecalProjector>();
            decal.material = _material;
            decal.pivot = Vector3.zero;
            decal.drawDistance = DrawDistance;
            _decals.Add(decal);
            return decal;
        }

        private bool Create()
        {
            var shader = Shader.Find("Shader Graphs/Decal");
            if (shader == null)
            {
                _unavailable = true;
                Log.Warn("shader de decal introuvable : pas de cratères");
                return false;
            }
            BuildTextures();
            _material = new Material(shader);
            _material.SetTexture("Base_Map", _color);
            _material.SetTexture("Normal_Map", _normal);
            _material.SetFloat("Normal_Blend", 1f);
            _root = new GameObject("CommanderImmersion Craters");
            Object.DontDestroyOnLoad(_root);
            return true;
        }

        private void BuildTextures()
        {
            var colors = new Color32[TextureSize * TextureSize];
            var normals = new Color32[colors.Length];
            for (var y = 0; y < TextureSize; y++)
            for (var x = 0; x < TextureSize; x++)
            {
                var r = Radius(x, y);
                var grain = Mathf.PerlinNoise(x * 0.11f, y * 0.11f);
                var burnt = Mathf.Clamp01(1f - r * 1.7f);
                var earth = Color.Lerp(new Color(0.25f, 0.18f, 0.11f), new Color(0.06f, 0.05f, 0.04f), burnt) * (0.7f + grain * 0.6f);
                // Éclats rayonnants : bruit lu le long de l'angle.
                var angle = Mathf.Atan2(y - TextureSize * 0.5f, x - TextureSize * 0.5f);
                var rays = Mathf.PerlinNoise(5f + Mathf.Cos(angle) * 4f, 5f + Mathf.Sin(angle) * 4f);
                earth.a = ImpactRules.CraterAlpha(r, rays * 0.7f + grain * 0.3f) * 0.92f;
                colors[y * TextureSize + x] = earth;

                var slopeX = (Height(x + 1, y) - Height(x - 1, y)) * 9f;
                var slopeY = (Height(x, y + 1) - Height(x, y - 1)) * 9f;
                var n = new Vector3(-slopeX, -slopeY, 1f).normalized;
                // x dans l'alpha, y dans le vert : lecture des normales d'URP sur PC (UnpackNormalmapRGorAG).
                normals[y * TextureSize + x] = new Color(1f, n.y * 0.5f + 0.5f, 1f, n.x * 0.5f + 0.5f);
            }
            _color = Upload(colors, false);
            _normal = Upload(normals, true);
        }

        private static float Radius(int x, int y) =>
            new Vector2(x - TextureSize * 0.5f, y - TextureSize * 0.5f).magnitude / (TextureSize * 0.5f - 1f);

        private static float Height(int x, int y) =>
            ImpactRules.CraterHeight(Radius(x, y)) + Mathf.PerlinNoise(x * 0.15f, y * 0.15f) * 0.25f;

        private static Texture2D Upload(Color32[] pixels, bool linear)
        {
            var texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, true, linear) { wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        public void Clear()
        {
            if (_root != null) Object.Destroy(_root);
            if (_material != null) Object.Destroy(_material);
            if (_color != null) Object.Destroy(_color);
            if (_normal != null) Object.Destroy(_normal);
            _material = null; // Destroy n'agit qu'en fin d'image
            _decals.Clear();
            _next = 0;
        }
    }
}
