using System.Collections.Generic;
using UnityEngine;

namespace MobControl.EditorTools
{
    /// <summary>
    /// A model put together from simple shapes (box, cylinder, sphere, capsule), each painted with one cell of a small
    /// palette texture through its UVs: one mesh, one material, and a second palette (the gold cannon) swaps every colour
    /// at once. Used for the game's cannon and tower, which Voodoo's kit does not have in their in-game form.
    /// </summary>
    public sealed class PartsMesh
    {
        public const int CELLS = 8;

        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Vector3> _normals = new List<Vector3>();
        private readonly List<Vector2> _uvs = new List<Vector2>();
        private readonly List<int> _triangles = new List<int>();

        private static readonly Dictionary<PrimitiveType, Mesh> s_shapes = new Dictionary<PrimitiveType, Mesh>();

        private static Mesh Shape(PrimitiveType type)
        {
            Mesh mesh;
            if (!s_shapes.TryGetValue(type, out mesh) || mesh == null)
            {
                GameObject temporary = GameObject.CreatePrimitive(type);
                mesh = temporary.GetComponent<MeshFilter>().sharedMesh;
                Object.DestroyImmediate(temporary);
                s_shapes[type] = mesh;
            }
            return (mesh);
        }

        /// <summary>One shape placed by `at` (Unity's unit primitives: cube 1, cylinder 1 wide 2 tall, sphere 1, capsule 1 x 2)
        /// in palette cell `cell`.</summary>
        public void Add(PrimitiveType type, Matrix4x4 at, int cell)
        {
            Add(Shape(type), at, cell);
        }

        public void Add(Mesh mesh, Matrix4x4 at, int cell)
        {
            int first = _vertices.Count;
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Matrix4x4 normalMatrix = at.inverse.transpose;
            Vector2 uv = new Vector2((cell + 0.5f) / CELLS, 0.5f);
            for (int v = 0; v < vertices.Length; v++)
            {
                _vertices.Add(at.MultiplyPoint3x4(vertices[v]));
                _normals.Add(normalMatrix.MultiplyVector(normals[v]).normalized);
                _uvs.Add(uv);
            }
            int[] triangles = mesh.triangles;
            // a mirrored placement (negative scale) turns the faces inside out: wind them back
            bool flip = at.determinant < 0f;
            for (int t = 0; t < triangles.Length; t += 3)
            {
                _triangles.Add(first + triangles[t]);
                _triangles.Add(first + (flip ? triangles[t + 2] : triangles[t + 1]));
                _triangles.Add(first + (flip ? triangles[t + 1] : triangles[t + 2]));
            }
        }

        public static Matrix4x4 At(Vector3 position, Vector3 euler, Vector3 scale)
        {
            return (Matrix4x4.TRS(position, Quaternion.Euler(euler), scale));
        }

        public Mesh ToMesh(string name)
        {
            Mesh mesh = new Mesh();
            mesh.name = name;
            mesh.indexFormat = _vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(_vertices);
            mesh.SetNormals(_normals);
            mesh.SetUVs(0, _uvs);
            mesh.SetTriangles(_triangles, 0);
            mesh.RecalculateBounds();
            return (mesh);
        }

        /// <summary>A palette picture: CELLS colours side by side, one pixel each, sampled at their centres.</summary>
        public static Texture2D Palette(Color[] colours)
        {
            Texture2D texture = new Texture2D(CELLS, 1, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[CELLS];
            for (int i = 0; i < CELLS; i++)
            {
                pixels[i] = i < colours.Length ? colours[i] : Color.magenta;
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return (texture);
        }
    }
}
