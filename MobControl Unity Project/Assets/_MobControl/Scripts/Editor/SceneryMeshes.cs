using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MobControl.EditorTools
{
    /// <summary>
    /// The few meshes the scenery needs and the kit does not have: the beach with its wavy shore, the foam strips,
    /// a palm leaf, a lumpy rock. Each is built from plain lists and saved as an asset so the scene keeps it.
    /// </summary>
    public static class SceneryMeshes
    {
        public const string FOLDER = "Assets/_MobControl/Art/Models/Scenery/";

        /// <summary>Where the shore is at depth z, for one side (sign -1 left, 1 right): the beach widens toward the tower.</summary>
        public static float Shore(float z, float sign)
        {
            float phase = sign > 0f ? 2.3f : 0.4f;
            // measured on the game's recording: wide at the bottom, pinched beside the beams, wide around the
            // tower, water again in the top corners
            float width = Table(z, SHORE_Z, SHORE_W);
            // the game's edge is a clean, straight embankment: only a faint drift, so it never reads as a wavy line
            return (width + 0.04f * Mathf.Sin(z * 0.31f + phase));
        }

        // past z 36 the next level repeats the first one's shape, NEXT_LEVEL_Z (40) further
        private static readonly float[] SHORE_Z = { -20f, -6f, 0f, 4f, 9f, 13f, 17f, 22f, 26f, 30f, 36f, 40f, 44f, 49f, 53f, 57f, 62f, 66f, 70f, 76f, 120f };
        // half-widths measured on the game's frame (sand edge through the camera): 5.4 at the cannon, 6.1 along the walls,
        // 4.5 past the tower
        private static readonly float[] SHORE_W = { 6.0f, 5.6f, 5.5f, 5.9f, 6.15f, 6.0f, 5.9f, 5.4f, 4.8f, 4.5f, 4.4f, 5.5f, 5.9f, 6.15f, 6.0f, 5.9f, 5.4f, 4.8f, 4.5f, 4.4f, 4.4f };

        private static float Table(float z, float[] zs, float[] ws)
        {
            if (z <= zs[0])
            {
                return (ws[0]);
            }
            for (int i = 1; i < zs.Length; i++)
            {
                if (z <= zs[i])
                {
                    float t = (z - zs[i - 1]) / (zs[i] - zs[i - 1]);
                    // smooth between the points
                    t = t * t * (3f - 2f * t);
                    return (Mathf.Lerp(ws[i - 1], ws[i], t));
                }
            }
            return (ws[ws.Length - 1]);
        }

        /// <summary>The beach: rows of two shore points from zFrom to zTo, textured in world metres (one tile per 10 m).</summary>
        public static Mesh Beach(float zFrom, float zTo, float step)
        {
            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> triangles = new List<int>();
            int rows = Mathf.CeilToInt((zTo - zFrom) / step) + 1;
            for (int r = 0; r < rows; r++)
            {
                float z = zFrom + r * step;
                // the sand ends at the top of the raised edge (SceneryBuilder's shore strip slopes down from there)
                float left = -Shore(z, -1f) + 0.1f;
                float right = Shore(z, 1f) - 0.1f;
                vertices.Add(new Vector3(left, 0f, z));
                vertices.Add(new Vector3(0f, 0f, z));
                vertices.Add(new Vector3(right, 0f, z));
                uvs.Add(new Vector2(left / 14f, z / 14f));
                uvs.Add(new Vector2(0f, z / 14f));
                uvs.Add(new Vector2(right / 14f, z / 14f));
                if (r > 0)
                {
                    int a = (r - 1) * 3;
                    int b = r * 3;
                    Quad(triangles, a, a + 1, b + 1, b);
                    Quad(triangles, a + 1, a + 2, b + 2, b + 1);
                }
            }
            return (Finish("Beach", vertices, uvs, null, triangles));
        }

        /// <summary>
        /// A band following one shore, from inner to outer metres past the shore line, with the alpha given at the
        /// inner, middle and outer edge: the foam that laps onto the sand, and the fainter wave line offshore.
        /// </summary>
        public static Mesh ShoreBand(string name, float sign, float zFrom, float zTo, float step, float inner, float outer, float alphaInner, float alphaMiddle, float alphaOuter)
        {
            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<Color> colours = new List<Color>();
            List<int> triangles = new List<int>();
            int rows = Mathf.CeilToInt((zTo - zFrom) / step) + 1;
            float middle = (inner + outer) * 0.5f;
            for (int r = 0; r < rows; r++)
            {
                float z = zFrom + r * step;
                float shore = Shore(z, sign);
                // the band breathes a little along the shore, so it does not read as a ruled line
                float sway = 0.03f * Mathf.Sin(z * 1.7f + sign);
                vertices.Add(new Vector3(sign * (shore + inner + sway), 0f, z));
                vertices.Add(new Vector3(sign * (shore + middle + sway), 0f, z));
                vertices.Add(new Vector3(sign * (shore + outer + sway), 0f, z));
                for (int k = 0; k < 3; k++)
                {
                    uvs.Add(new Vector2(0.5f, 0.5f));
                }
                colours.Add(new Color(1f, 1f, 1f, alphaInner));
                colours.Add(new Color(1f, 1f, 1f, alphaMiddle));
                colours.Add(new Color(1f, 1f, 1f, alphaOuter));
                if (r > 0)
                {
                    int a = (r - 1) * 3;
                    int b = r * 3;
                    Quad(triangles, a, a + 1, b + 1, b);
                    Quad(triangles, a + 1, a + 2, b + 2, b + 1);
                }
            }
            return (Finish(name, vertices, uvs, colours, triangles));
        }

        /// <summary>
        /// A strip following one shore, one column of vertices per entry: metres past the shore line, height and
        /// colour (alpha included) at each. The raised sand edge sloping down to the water, the foam on the water and
        /// the mint shallows are one strip, so they cost one draw call together.
        /// </summary>
        public static Mesh ShoreStrip(string name, float sign, float zFrom, float zTo, float step, float[] offsets, float[] heights, Color[] colours)
        {
            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<Color> tints = new List<Color>();
            List<int> triangles = new List<int>();
            int columns = offsets.Length;
            int rows = Mathf.CeilToInt((zTo - zFrom) / step) + 1;
            for (int r = 0; r < rows; r++)
            {
                float z = zFrom + r * step;
                float shore = Shore(z, sign);
                // the foam's outer edge laps a little, as the game's; the sand edge itself stays straight
                float lap = 0.1f * Mathf.Sin(z * 1.3f + sign) + 0.05f * Mathf.Sin(z * 3.1f);
                for (int k = 0; k < columns; k++)
                {
                    float wave = offsets[k] > 0.6f ? lap : 0f;
                    vertices.Add(new Vector3(sign * (shore + offsets[k] + wave), heights[k], z));
                    uvs.Add(new Vector2(0.5f, 0.5f));
                    // vertex colours are not gamma corrected in a linear project: convert, so the colour shows as written
                    tints.Add(colours[k].linear);
                }
                if (r > 0)
                {
                    int a = (r - 1) * columns;
                    int b = r * columns;
                    for (int k = 0; k < columns - 1; k++)
                    {
                        Quad(triangles, a + k, a + k + 1, b + k + 1, b + k);
                    }
                }
            }
            return (Finish(name, vertices, uvs, tints, triangles));
        }

        /// <summary>
        /// A palm leaf along +X, as the game's: a broad blade with rounded leaflets bulging along both edges (scallops,
        /// not saw teeth: the game's palms read lush and soft), a drooping rib. The colour is in the vertices: a deep
        /// green at the trunk and at each leaflet's root, a yellow-lime toward the tips, darker underneath.
        /// </summary>
        public static Mesh Leaf(float length, float width)
        {
            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<Color> colours = new List<Color>();
            List<int> triangles = new List<int>();
            // 10 is smooth enough for broad fronds: 24 made the palms 2.3 MB of the playable
            const int segments = 10;
            // the game's fronds are broad blades with two soft notches, not a fern of small leaflets
            const int leaflets = 2;
            // measured on the game: #4f9a2c in the shade, #9bd04a lit; the Foliage shader's light is ~0.85 on top
            Color deep = new Color(0.36f, 0.70f, 0.20f);
            Color lime = new Color(0.78f, 1f, 0.4f);
            for (int face = 0; face < 2; face++)
            {
                int first = vertices.Count;
                for (int s = 0; s <= segments; s++)
                {
                    float t = s / (float)segments;
                    float x = t * length;
                    // rises a little then droops
                    float y = 0.35f * Mathf.Sin(t * 2.4f) - 0.7f * t * t;
                    // the blade: widest past the middle, a round end; each leaflet a rounded bulge
                    float outline = Mathf.Sin(Mathf.Pow(t, 0.7f) * Mathf.PI * 0.92f + 0.12f);
                    float tooth = Mathf.Repeat(t * leaflets + 0.1f, 1f);
                    float bulge = Mathf.Sqrt(Mathf.Sin(tooth * Mathf.PI));
                    float lobe = Mathf.Lerp(0.8f, 1f, bulge);
                    float half = width * 0.5f * outline * (t < 0.1f ? 0.7f : lobe) + 0.02f;
                    // the blade folds down from the rib, a soft V
                    // a shallow fold: a deep V broke each leaflet into a lit and a dark facet
                    float fold = half * 0.16f;
                    float sweep = half * 0.3f;
                    vertices.Add(new Vector3(x + sweep, y - fold, -half));
                    vertices.Add(new Vector3(x, y + 0.03f, 0f));
                    vertices.Add(new Vector3(x + sweep, y - fold, half));
                    for (int k = 0; k < 3; k++)
                    {
                        uvs.Add(new Vector2(t, k * 0.5f));
                        Color tint;
                        if (face == 0)
                        {
                            // each leaflet lit at its round edge, deep where it meets the rib and the next one
                            float lit = Mathf.Clamp01(t * 0.8f + 0.3f) * Mathf.Lerp(0.75f, 1f, bulge);
                            tint = Color.Lerp(deep, lime, k == 1 ? lit * 0.6f : lit);
                        }
                        else
                        {
                            // the underside matches the top: a darker back face read as a second, clashing green
                            float under = Mathf.Clamp01(t * 0.8f + 0.3f) * Mathf.Lerp(0.75f, 1f, bulge);
                            tint = Color.Lerp(deep, lime, under * 0.85f);
                        }
                        // vertex colours are not gamma corrected in a linear project: convert, so the greens show as measured
                        colours.Add(tint.linear);
                    }
                    if (s > 0)
                    {
                        int a = first + (s - 1) * 3;
                        int b = first + s * 3;
                        if (face == 0)
                        {
                            Quad(triangles, a, a + 1, b + 1, b);
                            Quad(triangles, a + 1, a + 2, b + 2, b + 1);
                        }
                        else
                        {
                            Quad(triangles, b, b + 1, a + 1, a);
                            Quad(triangles, b + 1, b + 2, a + 2, a + 1);
                        }
                    }
                }
            }
            return (Finish("Leaf", vertices, uvs, colours, triangles));
        }

        /// <summary>
        /// A unit box (-0.5..0.5) with its top edges chamfered, flat shaded: the stone beams' soft lit edge. The
        /// chamfer is `bevel` of the unit size; the object's scale then makes it a beam.
        /// </summary>
        public static Mesh BevelBox(float bevelX, float bevelY, float bevelZ)
        {
            float h = 0.5f;
            float tx = h - bevelX;
            float tz = h - bevelZ;
            float ty = h - bevelY;
            Vector3[] top = { new Vector3(-tx, h, -tz), new Vector3(tx, h, -tz), new Vector3(tx, h, tz), new Vector3(-tx, h, tz) };
            Vector3[] mid = { new Vector3(-h, ty, -h), new Vector3(h, ty, -h), new Vector3(h, ty, h), new Vector3(-h, ty, h) };
            Vector3[] bottom = { new Vector3(-h, -h, -h), new Vector3(h, -h, -h), new Vector3(h, -h, h), new Vector3(-h, -h, h) };
            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> triangles = new List<int>();
            // one quad per face, its own four vertices (flat shading), wound so it faces out
            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                uvs.Add(Vector2.zero); uvs.Add(Vector2.right); uvs.Add(Vector2.one); uvs.Add(Vector2.up);
                triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
                triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 3);
            }
            Face(top[0], top[3], top[2], top[1]);
            for (int k = 0; k < 4; k++)
            {
                int n = (k + 1) % 4;
                Face(mid[k], top[k], top[n], mid[n]);
                Face(bottom[k], mid[k], mid[n], bottom[n]);
            }
            return (Finish("BevelBox", vertices, uvs, null, triangles));
        }

        /// <summary>
        /// A raised bank: a unit prism of `sides` uneven faces (radius 0.5, y 0..1), its top rim chamfered, flat shaded,
        /// as the game's blocky tan cliffs in the top corners. `seed` varies the outline so two banks differ.
        /// </summary>
        public static Mesh Cliff(int sides, int seed)
        {
            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> triangles = new List<int>();
            Vector3[] foot = new Vector3[sides];
            Vector3[] rim = new Vector3[sides];
            Vector3[] top = new Vector3[sides];
            for (int k = 0; k < sides; k++)
            {
                float angle = k * Mathf.PI * 2f / sides + Mathf.Sin(seed * 3.1f + k * 2.3f) * 0.18f;
                float radius = 0.5f * (0.86f + 0.14f * Mathf.Sin(seed * 1.7f + k * 1.9f));
                Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                foot[k] = outward * radius;
                rim[k] = outward * radius + Vector3.up * 0.86f;
                top[k] = outward * (radius - 0.1f) + Vector3.up;
            }
            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                uvs.Add(Vector2.zero); uvs.Add(Vector2.right); uvs.Add(Vector2.one); uvs.Add(Vector2.up);
                triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
                triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 3);
            }
            int centre = vertices.Count;
            vertices.Add(Vector3.up);
            uvs.Add(new Vector2(0.5f, 0.5f));
            for (int k = 0; k < sides; k++)
            {
                int n = (k + 1) % sides;
                Face(foot[k], rim[k], rim[n], foot[n]);
                Face(rim[k], top[k], top[n], rim[n]);
                int i = vertices.Count;
                vertices.Add(top[k]); vertices.Add(top[n]);
                uvs.Add(Vector2.zero); uvs.Add(Vector2.right);
                triangles.Add(centre); triangles.Add(i + 1); triangles.Add(i);
            }
            return (Finish("Cliff", vertices, uvs, null, triangles));
        }

        /// <summary>A unit upright quad (x -0.5..0.5, y -0.5..0.5, z 0) facing -z, uv 0..1: the gates' light sheet.</summary>
        public static Mesh Sheet()
        {
            List<Vector3> vertices = new List<Vector3> { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
            List<Vector2> uvs = new List<Vector2> { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            List<int> triangles = new List<int> { 0, 2, 1, 0, 3, 2 };
            return (Finish("Sheet", vertices, uvs, null, triangles));
        }

        /// <summary>A lumpy boulder: a subdivided octahedron pushed in and out, flat shaded.</summary>
        public static Mesh Rock(int seed, int passes)
        {
            return (Rock(seed, passes, 0.22f));
        }

        /// <summary>
        /// A tube coral as the game's: a finger widening from its foot to a rounded lip, smooth shaded. Radius 1
        /// under the lip, 1 tall, the mouth is CoralMouth laid on its top.
        /// </summary>
        public static Mesh CoralTube(int sides, int seed)
        {
            Random.State saved = Random.state;
            Random.InitState(seed);
            // the profile up the tube, a thimble as the game's: narrow at the foot, widest just under the lip
            float[] heights = { 0f, 0.42f, 0.86f, 1f };
            float[] radii = { 0.6f, 0.8f, 1f, 0.9f };
            Vector3[,] rings = new Vector3[heights.Length, sides];
            // a slight bend so the fingers are not all straight sticks
            Vector2 bend = new Vector2(Random.Range(-0.14f, 0.14f), Random.Range(-0.14f, 0.14f));
            for (int ring = 0; ring < heights.Length; ring++)
            {
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * Mathf.PI * 2f / sides;
                    float r = radii[ring] * (1f + Random.Range(-0.03f, 0.03f));
                    float lean = heights[ring] * heights[ring];
                    rings[ring, i] = new Vector3(Mathf.Cos(angle) * r + bend.x * lean, heights[ring], Mathf.Sin(angle) * r + bend.y * lean);
                }
            }
            // smooth shaded (shared ring vertices): the game's tubes are rounded, not faceted
            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> triangles = new List<int>();
            for (int ring = 0; ring < heights.Length; ring++)
            {
                for (int i = 0; i < sides; i++)
                {
                    vertices.Add(rings[ring, i]);
                }
            }
            for (int ring = 0; ring < heights.Length - 1; ring++)
            {
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    Quad(triangles, ring * sides + i, ring * sides + j, (ring + 1) * sides + j, (ring + 1) * sides + i);
                }
            }
            // the lip: a fan closing the top, its centre shared so the lip rounds over
            Vector3 top = Vector3.zero;
            int last = (heights.Length - 1) * sides;
            for (int i = 0; i < sides; i++)
            {
                top += rings[heights.Length - 1, i];
            }
            top /= sides;
            int centre = vertices.Count;
            vertices.Add(top);
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                triangles.Add(centre);
                triangles.Add(last + j);
                triangles.Add(last + i);
            }
            for (int i = 0; i < vertices.Count; i++)
            {
                uvs.Add(Vector2.zero);
            }
            Random.state = saved;
            return (Finish("CoralTube" + seed, vertices, uvs, null, triangles));
        }

        /// <summary>The dark hole in a tube coral's top: a flat disc of radius 1 (its own dark material).</summary>
        public static Mesh CoralMouth(int sides)
        {
            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> triangles = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                int first = vertices.Count;
                vertices.Add(Vector3.zero);
                vertices.Add(new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)));
                vertices.Add(new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)));
                triangles.Add(first);
                triangles.Add(first + 1);
                triangles.Add(first + 2);
                uvs.Add(Vector2.zero);
                uvs.Add(Vector2.zero);
                uvs.Add(Vector2.zero);
            }
            return (Finish("CoralMouth", vertices, uvs, null, triangles));
        }

        /// <summary>A lumpy rock; bump is how far its surface wanders (0.22 the pebbles, more for the game's craggy boulders).</summary>
        public static Mesh Rock(int seed, int passes, float bump)
        {
            Random.State saved = Random.state;
            Random.InitState(seed);
            List<Vector3> points = new List<Vector3>();
            List<int> faces = new List<int>();
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward, Vector3.left, Vector3.down, Vector3.back };
            points.AddRange(axes);
            int[] octa = { 0, 1, 2, 2, 1, 3, 3, 1, 5, 5, 1, 0, 2, 4, 0, 3, 4, 2, 5, 4, 3, 0, 4, 5 };
            faces.AddRange(octa);
            for (int pass = 0; pass < passes; pass++)
            {
                List<int> next = new List<int>();
                for (int i = 0; i < faces.Count; i += 3)
                {
                    int a = faces[i];
                    int b = faces[i + 1];
                    int c = faces[i + 2];
                    int ab = Mid(points, a, b);
                    int bc = Mid(points, b, c);
                    int ca = Mid(points, c, a);
                    next.AddRange(new[] { a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca });
                }
                faces = next;
            }
            // push each point in or out, more at the top so the rock sits flat
            Vector3 bumps = new Vector3(Random.Range(0f, 9f), Random.Range(0f, 9f), Random.Range(0f, 9f));
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 p = points[i].normalized;
                float n = Mathf.Sin(p.x * 3.1f + bumps.x) * Mathf.Sin(p.y * 2.7f + bumps.y) * 0.5f + Mathf.Sin(p.z * 4.3f + bumps.z) * 0.3f;
                float r = 1f + n * bump;
                p *= r;
                if (p.y < -0.25f)
                {
                    // a flat bottom, half buried
                    p.y = -0.25f;
                }
                points[i] = p;
            }
            // flat shading: one vertex per face corner
            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> triangles = new List<int>();
            for (int i = 0; i < faces.Count; i++)
            {
                vertices.Add(points[faces[i]]);
                uvs.Add(Vector2.zero);
                triangles.Add(i);
            }
            Random.state = saved;
            return (Finish("Rock" + seed, vertices, uvs, null, triangles));
        }

        private static int Mid(List<Vector3> points, int a, int b)
        {
            points.Add((points[a] + points[b]) * 0.5f);
            return (points.Count - 1);
        }

        private static void Quad(List<int> triangles, int a, int b, int c, int d)
        {
            triangles.Add(a);
            triangles.Add(c);
            triangles.Add(b);
            triangles.Add(a);
            triangles.Add(d);
            triangles.Add(c);
        }

        private static Mesh Finish(string name, List<Vector3> vertices, List<Vector2> uvs, List<Color> colours, List<int> triangles)
        {
            Mesh mesh = new Mesh();
            mesh.name = name;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            if (colours != null)
            {
                mesh.SetColors(colours);
            }
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return (mesh);
        }

        /// <summary>Saves a full mesh (sub-meshes, colours, every channel) as an asset, replacing one of its name.</summary>
        public static Mesh SaveCopy(Mesh mesh)
        {
            System.IO.Directory.CreateDirectory(FOLDER);
            string path = FOLDER + mesh.name + ".asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null)
            {
                AssetDatabase.DeleteAsset(path);
            }
            AssetDatabase.CreateAsset(mesh, path);
            return (mesh);
        }

        /// <summary>
        /// Saves a mesh with its own normals, colours and sub-meshes, updating an existing asset of its name in place
        /// (so objects already pointing at it keep it): for a mesh shared by several objects built in one run.
        /// </summary>
        public static Mesh SaveFull(Mesh mesh)
        {
            System.IO.Directory.CreateDirectory(FOLDER);
            string path = FOLDER + mesh.name + ".asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return (mesh);
            }
            existing.Clear();
            existing.indexFormat = mesh.indexFormat;
            existing.SetVertices(mesh.vertices);
            existing.SetNormals(mesh.normals);
            existing.SetColors(mesh.colors);
            existing.subMeshCount = mesh.subMeshCount;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                existing.SetTriangles(mesh.GetTriangles(s), s);
            }
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
            return (existing);
        }

        /// <summary>Saves (or replaces) the mesh as an asset and returns the saved copy.</summary>
        public static Mesh Save(Mesh mesh)
        {
            System.IO.Directory.CreateDirectory(FOLDER);
            string path = FOLDER + mesh.name + ".asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                existing.Clear();
                existing.indexFormat = mesh.indexFormat;
                existing.SetVertices(mesh.vertices);
                existing.SetUVs(0, mesh.uv);
                existing.SetColors(mesh.colors);
                existing.SetTriangles(mesh.triangles, 0);
                existing.RecalculateNormals();
                existing.RecalculateBounds();
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(mesh);
                return (existing);
            }
            AssetDatabase.CreateAsset(mesh, path);
            return (mesh);
        }
    }
}
