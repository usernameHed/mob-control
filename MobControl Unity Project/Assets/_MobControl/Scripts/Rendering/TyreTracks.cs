using MobControl.Gameplay;
using UnityEngine;

namespace MobControl.Rendering
{
    /// <summary>
    /// The cannon's tyre tracks, as the game's: two pale tread strips on the sand, one per side of the cannon, as wide
    /// as a tyre, fading behind it. Each strip is a ring of points laid as the wheels roll (along the lane when it
    /// drives, across it on the rail); one small mesh, its vertices rewritten only when a point is added, its alphas
    /// every frame.
    /// </summary>
    public sealed class TyreTracks : MonoBehaviour
    {
        [SerializeField] private Cannon _cannon = null;
        [SerializeField] private float _width = 0.6f;
        [SerializeField] private float _life = 0.8f;
        // tread repeats every this many metres
        [SerializeField] private float _tread = 0.9f;

        private const int POINTS = 48;
        private const float STEP = 0.16f;
        private const float GROUND = 0.02f;

        private readonly Vector3[][] _points = { new Vector3[POINTS], new Vector3[POINTS] };
        private readonly float[][] _born = { new float[POINTS], new float[POINTS] };
        private readonly float[][] _along = { new float[POINTS], new float[POINTS] };
        // a point that starts a new piece (after a jump): no quad to the point before it
        private readonly bool[][] _cut = { new bool[POINTS], new bool[POINTS] };
        private readonly int[] _count = new int[2];
        private readonly int[] _head = new int[2];
        private readonly float[] _distance = new float[2];

        private Mesh _mesh;
        private Vector3[] _vertices;
        private Vector2[] _uvs;
        private Color[] _colours;
        private float _clock;

        private void Start()
        {
            _mesh = new Mesh();
            _mesh.name = "TyreTracks";
            int vertexCount = 2 * POINTS * 2;
            _vertices = new Vector3[vertexCount];
            _uvs = new Vector2[vertexCount];
            _colours = new Color[vertexCount];
            int[] triangles = new int[2 * (POINTS - 1) * 6];
            int t = 0;
            for (int line = 0; line < 2; line++)
            {
                int first = line * POINTS * 2;
                for (int k = 0; k < POINTS - 1; k++)
                {
                    int a = first + k * 2;
                    triangles[t++] = a;
                    triangles[t++] = a + 2;
                    triangles[t++] = a + 1;
                    triangles[t++] = a + 1;
                    triangles[t++] = a + 2;
                    triangles[t++] = a + 3;
                }
            }
            _mesh.vertices = _vertices;
            _mesh.uv = _uvs;
            _mesh.colors = _colours;
            _mesh.triangles = triangles;
            _mesh.bounds = new Bounds(new Vector3(0f, 0f, 20f), new Vector3(30f, 2f, 120f));
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }

        private void LateUpdate()
        {
            if (_mesh == null || _cannon == null)
            {
                return;
            }
            _clock += Time.deltaTime;
            Vector3 left;
            Vector3 right;
            _cannon.TrackPoints(out left, out right);
            bool added = Lay(0, left) | Lay(1, right);
            if (added)
            {
                Rebuild();
            }
            Fade();
        }

        /// <summary>Adds a point to a strip once its wheel has rolled a step from the last one.</summary>
        private bool Lay(int line, Vector3 at)
        {
            at.y = GROUND;
            if (_count[line] > 0)
            {
                Vector3 last = _points[line][(_head[line] + POINTS - 1) % POINTS];
                float moved = Vector3.Distance(last, at);
                if (moved < STEP)
                {
                    return (false);
                }
                // a jump (a level change, a teleport): start a new piece rather than a long smear
                _cut[line][_head[line]] = moved > 1.2f;
                _distance[line] += moved;
            }
            else
            {
                _cut[line][_head[line]] = true;
            }
            int i = _head[line];
            _points[line][i] = at;
            _born[line][i] = _clock;
            _along[line][i] = _distance[line];
            _head[line] = (i + 1) % POINTS;
            _count[line] = Mathf.Min(_count[line] + 1, POINTS);
            return (true);
        }

        private void Rebuild()
        {
            float half = _width * 0.5f;
            for (int line = 0; line < 2; line++)
            {
                int first = line * POINTS * 2;
                int count = _count[line];
                // oldest to newest, so the fixed triangles join neighbours
                int start = (_head[line] + POINTS - count) % POINTS;
                for (int k = 0; k < POINTS; k++)
                {
                    int v = first + k * 2;
                    if (k >= count)
                    {
                        // unused: folded onto the newest point (at the origin they drew a streak from the cannon to it)
                        Vector3 newest = _points[line][(_head[line] + POINTS - 1) % POINTS];
                        _vertices[v] = _vertices[v + 1] = newest;
                        continue;
                    }
                    int i = (start + k) % POINTS;
                    int before = (start + Mathf.Max(k - 1, 0)) % POINTS;
                    int after = (start + Mathf.Min(k + 1, count - 1)) % POINTS;
                    Vector3 direction = _points[line][after] - _points[line][before];
                    direction.y = 0f;
                    if (direction.sqrMagnitude < 0.0001f)
                    {
                        direction = Vector3.forward;
                    }
                    direction.Normalize();
                    Vector3 side = new Vector3(direction.z, 0f, -direction.x) * half;
                    _vertices[v] = _points[line][i] - side;
                    _vertices[v + 1] = _points[line][i] + side;
                    float u = _along[line][i] / _tread;
                    _uvs[v] = new Vector2(0f, u);
                    _uvs[v + 1] = new Vector2(1f, u);
                }
            }
            _mesh.vertices = _vertices;
            _mesh.uv = _uvs;
        }

        private void Fade()
        {
            for (int line = 0; line < 2; line++)
            {
                int first = line * POINTS * 2;
                int count = _count[line];
                int start = (_head[line] + POINTS - count) % POINTS;
                for (int k = 0; k < POINTS; k++)
                {
                    int v = first + k * 2;
                    float alpha = 0f;
                    if (k < count)
                    {
                        int i = (start + k) % POINTS;
                        // a point that starts a piece is clear, so the quad bridging a jump to it never shows
                        alpha = _cut[line][i] ? 0f : Mathf.Clamp01(1f - (_clock - _born[line][i]) / _life);
                    }
                    Color colour = new Color(1f, 1f, 1f, alpha);
                    _colours[v] = colour;
                    _colours[v + 1] = colour;
                }
            }
            _mesh.colors = _colours;
        }
    }
}
