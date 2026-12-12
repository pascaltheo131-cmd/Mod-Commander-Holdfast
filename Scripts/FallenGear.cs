using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CommanderImmersion
{
    /// <summary>
    /// Fusil et shako laissés là où un homme est tombé. Posés quand le jeu retire le corps : tant qu'il est là, il porte encore sa
    /// coiffure. Le fusil reprend le maillage de l'arme tenue (packs compris), le shako est généré.
    /// </summary>
    public class FallenGear
    {
        private const int Max = 160;
        private const int GroundLayers = (1 << 9) | (1 << 13); // terrain et décor fixe ; ni eau, ni pont de navire
        private const float SweepInterval = 0.5f;
        private const float ReusedJump = 12f; // corps déplacé d'un coup : le jeu a resservi le modèle à un autre
        private const int MaxVertices = 2500;

        private struct Corpse
        {
            public Transform Hip;
            public Vector3 Position;
            public Mesh Weapon;
            public Material[] WeaponMaterials;
            public Vector3 WeaponScale;
            public bool Shako;
        }

        private static readonly List<Renderer> Found = new List<Renderer>();
        private readonly List<Corpse> _corpses = new List<Corpse>();
        private readonly Queue<GameObject> _items = new Queue<GameObject>();
        private GameObject _root;
        private Mesh _shako;
        private Material[] _shakoMaterials;
        private float _nextSweep;

        /// <summary>À appeler quand l'homme meurt, avant que le jeu ne range son arme (OnPlayerHurt à 0 PV).</summary>
        public void Died(GameObject body, bool shako)
        {
            var model = SoldierModel.Find(body);
            if (model == null) return;
            var corpse = new Corpse { Shako = shako, Position = model.position };
            model.GetComponentsInChildren(false, Found);
            foreach (var renderer in Found)
            {
                var skin = renderer as SkinnedMeshRenderer;
                if (SoldierModel.IsClothing(renderer))
                {
                    if (corpse.Hip == null && skin != null) corpse.Hip = skin.rootBone;
                    continue;
                }
                var filter = skin == null ? renderer.GetComponent<MeshFilter>() : null;
                var mesh = skin != null ? skin.sharedMesh : filter != null ? filter.sharedMesh : null;
                if (mesh == null) continue;
                var scale = renderer.transform.lossyScale;
                var size = Vector3.Scale(mesh.bounds.size, scale);
                var length = Mathf.Max(size.x, size.y, size.z);
                if (length < 1f || length > 2.4f || !Better(mesh, corpse.Weapon)) continue; // ni sac, ni drapeau
                corpse.Weapon = mesh;
                corpse.WeaponMaterials = renderer.sharedMaterials;
                corpse.WeaponScale = scale;
            }
            Found.Clear();
            if (corpse.Hip != null && (corpse.Shako || corpse.Weapon != null)) _corpses.Add(corpse);
        }

        /// <summary>Le plus détaillé des niveaux de détail qui reste léger.</summary>
        private static bool Better(Mesh candidate, Mesh current)
        {
            if (current == null) return true;
            if (current.vertexCount > MaxVertices) return candidate.vertexCount < current.vertexCount;
            return candidate.vertexCount <= MaxVertices && candidate.vertexCount > current.vertexCount;
        }

        public void Tick()
        {
            if (Time.time < _nextSweep) return;
            _nextSweep = Time.time + SweepInterval;
            for (var i = _corpses.Count - 1; i >= 0; i--)
            {
                var corpse = _corpses[i];
                if (corpse.Hip != null && corpse.Hip.gameObject.activeInHierarchy)
                {
                    var position = corpse.Hip.position;
                    if ((position - corpse.Position).sqrMagnitude < ReusedJump * ReusedJump)
                    {
                        corpse.Position = position;
                        _corpses[i] = corpse;
                        continue;
                    }
                }
                _corpses.RemoveAt(i);
                Drop(corpse);
            }
        }

        private void Drop(Corpse corpse)
        {
            if (!Physics.Raycast(corpse.Position + Vector3.up, Vector3.down, out var hit, 4f, GroundLayers, QueryTriggerInteraction.Ignore)) return;
            if (_root == null)
            {
                _root = new GameObject("CommanderImmersion Gear");
                Object.DontDestroyOnLoad(_root);
            }
            // Fusil et shako côte à côte, dans une direction au hasard le long de la pente.
            var lie = Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            if (corpse.Weapon != null)
            {
                var size = Vector3.Scale(corpse.Weapon.bounds.size, corpse.WeaponScale);
                Place(corpse.Weapon, corpse.WeaponMaterials, corpse.WeaponScale,
                    hit.point + hit.normal * (Mathf.Min(size.x, size.y, size.z) * 0.4f), lie * Flat(size));
            }
            if (corpse.Shako && PrepareShako())
            {
                // Couché sur le flanc, visière et plaque visibles.
                var pose = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Quaternion.Euler(84f, 0f, 0f) * Quaternion.Euler(0f, 125f, 0f);
                Place(_shako, _shakoMaterials, Vector3.one, hit.point + lie * new Vector3(Random.Range(0.35f, 0.8f), 0.11f, 0f), lie * pose);
            }
        }

        /// <summary>Rotation qui couche un maillage : son axe le plus fin devient vertical (Y), le plus long horizontal (Z).</summary>
        private static Quaternion Flat(Vector3 size)
        {
            var thin = size.x <= size.y && size.x <= size.z ? Vector3.right : size.y <= size.z ? Vector3.up : Vector3.forward;
            var longest = size.x >= size.y && size.x >= size.z ? Vector3.right : size.y >= size.z ? Vector3.up : Vector3.forward;
            return thin == longest ? Quaternion.identity : Quaternion.Inverse(Quaternion.LookRotation(longest, thin));
        }

        private void Place(Mesh mesh, Material[] materials, Vector3 scale, Vector3 center, Quaternion rotation)
        {
            var item = _items.Count >= Max ? _items.Dequeue() : NewItem();
            _items.Enqueue(item);
            item.transform.localScale = scale;
            item.transform.SetPositionAndRotation(center - rotation * Vector3.Scale(mesh.bounds.center, scale), rotation);
            item.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = item.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            var group = item.GetComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(0.012f, new Renderer[] { renderer }) }); // plus rien à afficher au loin
            group.RecalculateBounds();
        }

        private GameObject NewItem()
        {
            var item = new GameObject("Gear");
            item.transform.SetParent(_root.transform);
            item.AddComponent<MeshFilter>();
            item.AddComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            item.AddComponent<LODGroup>();
            return item;
        }

        private bool PrepareShako()
        {
            if (_shako != null) return true;
            var shader = Shader.Find("HoldfastURPLit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                Log.Warn("shader d'objet introuvable : pas de shakos");
                return false;
            }
            _shakoMaterials = new[]
            {
                Plain(shader, new Color(0.035f, 0.035f, 0.04f), 0.25f, 0f),
                Plain(shader, new Color(0.6f, 0.43f, 0.17f), 0.35f, 0.4f),
            };
            _shako = ShakoMesh.Build();
            return true;
        }

        private static Material Plain(Shader shader, Color color, float smoothness, float metallic)
        {
            var material = new Material(shader) { enableInstancing = true };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            return material;
        }

        public void Clear()
        {
            if (_root != null) Object.Destroy(_root);
            if (_shako != null) Object.Destroy(_shako);
            if (_shakoMaterials != null) foreach (var material in _shakoMaterials) Object.Destroy(material);
            // Destroy n'agit qu'en fin d'image.
            _root = null;
            _shako = null;
            _shakoMaterials = null;
            _corpses.Clear();
            _items.Clear();
        }
    }
}
