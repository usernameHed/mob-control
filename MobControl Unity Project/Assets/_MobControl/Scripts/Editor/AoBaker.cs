using System.Collections.Generic;
using UnityEngine;

namespace MobControl.EditorTools
{
    /// <summary>
    /// Baked ambient occlusion, per vertex: from each vertex, rays over its hemisphere; the share that escape (no
    /// triangle and not the ground within reach) is how much sky it sees. Stored in the vertex colour (all four
    /// channels), read by the Toy and Crowd shaders: the soft dark creases and contact shadows of the game's art.
    /// Triangles are found through a coarse grid, so a few thousand triangles bake in a moment.
    /// </summary>
    public static class AoBaker
    {
        private const int RAYS = 32;

        /// <summary>One value per vertex, 0 (shut in) to 1 (open sky), for vertices in the same space as the occluders.</summary>
        public static float[] Bake(Vector3[] positions, Vector3[] normals, List<Vector3> occluders, float reach, float groundY, bool ground)
        {
            Grid grid = new Grid(occluders, reach);
            Vector3[] hemisphere = Directions();
            float[] ao = new float[positions.Length];
            for (int v = 0; v < positions.Length; v++)
            {
                Vector3 n = normals[v].sqrMagnitude > 0.0001f ? normals[v].normalized : Vector3.up;
                Quaternion toNormal = Quaternion.FromToRotation(Vector3.up, n);
                Vector3 origin = positions[v] + n * (reach * 0.01f);
                float open = 0f;
                float total = 0f;
                for (int r = 0; r < hemisphere.Length; r++)
                {
                    Vector3 dir = toNormal * hemisphere[r];
                    // cosine weight: rays near the normal count most
                    float weight = Vector3.Dot(dir, n);
                    total += weight;
                    bool blocked = ground && dir.y < -0.01f && (origin.y - groundY) / -dir.y < reach;
                    if (!blocked)
                    {
                        blocked = grid.Hit(origin, dir, reach);
                    }
                    if (!blocked)
                    {
                        open += weight;
                    }
                }
                ao[v] = total > 0f ? open / total : 1f;
            }
            return (ao);
        }

        private static float[] Neutral(int count)
        {
            float[] ao = new float[count];
            for (int i = 0; i < count; i++)
            {
                ao[i] = 1f;
            }
            return (ao);
        }

        /// <summary>Evenly spread directions over the upper hemisphere (Fibonacci).</summary>
        private static Vector3[] Directions()
        {
            Vector3[] dirs = new Vector3[RAYS];
            float golden = Mathf.PI * (3f - Mathf.Sqrt(5f));
            for (int i = 0; i < RAYS; i++)
            {
                float y = 1f - (i + 0.5f) / RAYS;
                float r = Mathf.Sqrt(1f - y * y);
                float a = golden * i;
                dirs[i] = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
            }
            return (dirs);
        }

        /// <summary>Triangles (three points each) bucketed by the cells their bounds touch.</summary>
        private sealed class Grid
        {
            private readonly List<Vector3> _points;
            private readonly Dictionary<Vector3Int, List<int>> _cells = new Dictionary<Vector3Int, List<int>>();
            private readonly float _cell;
            private readonly float _near;
            private readonly HashSet<int> _seen = new HashSet<int>();

            public Grid(List<Vector3> points, float reach)
            {
                _points = points;
                _cell = Mathf.Max(0.05f, reach * 0.5f);
                _near = reach * 0.08f;
                for (int t = 0; t + 2 < points.Count; t += 3)
                {
                    Vector3 min = Vector3.Min(points[t], Vector3.Min(points[t + 1], points[t + 2]));
                    Vector3 max = Vector3.Max(points[t], Vector3.Max(points[t + 1], points[t + 2]));
                    Vector3Int a = CellOf(min);
                    Vector3Int b = CellOf(max);
                    for (int x = a.x; x <= b.x; x++)
                    {
                        for (int y = a.y; y <= b.y; y++)
                        {
                            for (int z = a.z; z <= b.z; z++)
                            {
                                Vector3Int key = new Vector3Int(x, y, z);
                                List<int> list;
                                if (!_cells.TryGetValue(key, out list))
                                {
                                    list = new List<int>();
                                    _cells.Add(key, list);
                                }
                                list.Add(t);
                            }
                        }
                    }
                }
            }

            private Vector3Int CellOf(Vector3 p)
            {
                return (new Vector3Int(Mathf.FloorToInt(p.x / _cell), Mathf.FloorToInt(p.y / _cell), Mathf.FloorToInt(p.z / _cell)));
            }

            public bool Hit(Vector3 origin, Vector3 dir, float reach)
            {
                _seen.Clear();
                int steps = Mathf.CeilToInt(reach / (_cell * 0.5f));
                for (int s = 0; s <= steps; s++)
                {
                    Vector3Int key = CellOf(origin + dir * (reach * s / steps));
                    List<int> list;
                    if (!_cells.TryGetValue(key, out list))
                    {
                        continue;
                    }
                    for (int i = 0; i < list.Count; i++)
                    {
                        int t = list[i];
                        if (!_seen.Add(t))
                        {
                            continue;
                        }
                        if (Intersects(origin, dir, _points[t], _points[t + 1], _points[t + 2], reach, _near))
                        {
                            return (true);
                        }
                    }
                }
                return (false);
            }

            // Moller-Trumbore, both faces
            // hits nearer than `near` are skipped: pieces that overlap (a trunk segment inside the next, the grass on its
            // cliff) would otherwise shut a vertex in
            private static bool Intersects(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, float reach, float near)
            {
                Vector3 e1 = b - a;
                Vector3 e2 = c - a;
                Vector3 p = Vector3.Cross(d, e2);
                float det = Vector3.Dot(e1, p);
                if (det > -1e-7f && det < 1e-7f)
                {
                    return (false);
                }
                float inv = 1f / det;
                Vector3 s = o - a;
                float u = Vector3.Dot(s, p) * inv;
                if (u < 0f || u > 1f)
                {
                    return (false);
                }
                Vector3 q = Vector3.Cross(s, e1);
                float v = Vector3.Dot(d, q) * inv;
                if (v < 0f || u + v > 1f)
                {
                    return (false);
                }
                float t = Vector3.Dot(e2, q) * inv;
                return (t > near && t < reach);
            }
        }

        /// <summary>
        /// Every mesh under `root` drawn with a material of `shader`: baked against all of them and the ground (world
        /// y = groundY), each replaced by a saved copy carrying its occlusion in its vertex colours.
        /// </summary>
        public static void BakeHierarchy(Transform root, Shader shader, float reach, float groundY, string prefix)
        {
            List<MeshFilter> filters = new List<MeshFilter>();
            List<Vector3> occluders = new List<Vector3>();
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>())
            {
                MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
                // the rig's empty helper meshes (WGT-...) and unreadable ones have nothing to bake
                if (filter.sharedMesh == null || renderer == null || !renderer.enabled || !filter.gameObject.activeInHierarchy
                    || !filter.sharedMesh.isReadable || filter.sharedMesh.vertexCount == 0)
                {
                    continue;
                }
                bool ours = renderer.sharedMaterial != null && renderer.sharedMaterial.shader == shader;
                Mesh mesh = filter.sharedMesh;
                Vector3[] vertices = mesh.vertices;
                int[] triangles = mesh.triangles;
                Matrix4x4 world = filter.transform.localToWorldMatrix;
                // everything solid occludes, decals (flat, transparent) do not
                if (renderer.sharedMaterial != null && renderer.sharedMaterial.renderQueue < 2500)
                {
                    for (int t = 0; t < triangles.Length; t++)
                    {
                        occluders.Add(world.MultiplyPoint3x4(vertices[triangles[t]]));
                    }
                }
                if (ours)
                {
                    filters.Add(filter);
                }
            }
            int index = 0;
            foreach (MeshFilter filter in filters)
            {
                index++;
                Mesh source = filter.sharedMesh;
                Matrix4x4 world = filter.transform.localToWorldMatrix;
                Vector3[] vertices = source.vertices;
                Vector3[] normals = source.normals;
                Vector3[] wp = new Vector3[vertices.Length];
                Vector3[] wn = new Vector3[vertices.Length];
                for (int v = 0; v < vertices.Length; v++)
                {
                    wp[v] = world.MultiplyPoint3x4(vertices[v]);
                    wn[v] = normals.Length == vertices.Length ? world.MultiplyVector(normals[v]).normalized : Vector3.up;
                }
                // a long piece with few vertices (a beam, the pipe) would smear its ends' darkness along its length:
                // it stays neutral, the Toy shader's contact darkening shades it
                float edge = 0f;
                int[] tris = source.triangles;
                for (int t = 0; t < tris.Length; t += 3)
                {
                    edge += Vector3.Distance(wp[tris[t]], wp[tris[t + 1]]);
                }
                edge /= Mathf.Max(1, tris.Length / 3);
                float[] ao = edge > reach * 1.2f ? Neutral(vertices.Length) : Bake(wp, wn, occluders, reach, groundY, true);
                Mesh copy = Object.Instantiate(source);
                // one asset per object: two cubes or cylinders share a source mesh but not their occlusion
                copy.name = prefix + "_" + index + "_" + filter.name.Replace(".", "_").Replace(" ", "_");
                Color[] colours = new Color[vertices.Length];
                for (int v = 0; v < vertices.Length; v++)
                {
                    colours[v] = new Color(ao[v], ao[v], ao[v], 1f);
                }
                copy.colors = colours;
                filter.sharedMesh = SceneryMeshes.SaveCopy(copy);
            }
        }
    }
}
