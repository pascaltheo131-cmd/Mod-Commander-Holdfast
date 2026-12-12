using System.Collections.Generic;
using UnityEngine;

namespace CommanderImmersion
{
    /// <summary>Shako simple : fût évasé, visière devant (Z), plaque de laiton (second sous-maillage). Haut selon Y, en mètres.</summary>
    public static class ShakoMesh
    {
        private const int Sides = 14;
        private const float Top = 0.19f;

        public static Mesh Build()
        {
            var vertices = new List<Vector3>();
            var felt = new List<int>();
            var brass = new List<int>();
            var up = Vector3.up;
            for (var i = 0; i < Sides; i++)
            {
                var a = Rim(i);
                var b = Rim(i + 1);
                Quad(vertices, felt, a * 0.1f, a * 0.12f + up * Top, b * 0.12f + up * Top, b * 0.1f);
                Triangle(vertices, felt, a * 0.12f + up * Top, up * Top, b * 0.12f + up * Top);
                // Intérieur, visible quand le shako est couché.
                Quad(vertices, felt, b * 0.1f, b * 0.115f + up * 0.17f, a * 0.115f + up * 0.17f, a * 0.1f);
                Triangle(vertices, felt, b * 0.115f + up * 0.17f, up * 0.17f, a * 0.115f + up * 0.17f);
                if (a.z < 0.35f || b.z < 0.35f) continue;
                var outA = new Vector3(a.x * 0.12f, -0.025f, a.z * 0.17f);
                var outB = new Vector3(b.x * 0.12f, -0.025f, b.z * 0.17f);
                Quad(vertices, felt, outA, a * 0.1f, b * 0.1f, outB);
                Quad(vertices, felt, outB, b * 0.1f, a * 0.1f, outA);
            }
            Quad(vertices, brass, new Vector3(0.04f, 0.04f, 0.107f), new Vector3(0.045f, 0.12f, 0.116f),
                new Vector3(-0.045f, 0.12f, 0.116f), new Vector3(-0.04f, 0.04f, 0.107f));

            var mesh = new Mesh { name = "Shako", subMeshCount = 2 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(felt, 0);
            mesh.SetTriangles(brass, 1);
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Vector3 Rim(int i)
        {
            var angle = i % Sides * Mathf.PI * 2f / Sides;
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        }

        private static void Triangle(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c)
        {
            for (var i = 0; i < 3; i++) triangles.Add(vertices.Count + i);
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
        }

        private static void Quad(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Triangle(vertices, triangles, a, b, c);
            Triangle(vertices, triangles, a, c, d);
        }
    }
}
