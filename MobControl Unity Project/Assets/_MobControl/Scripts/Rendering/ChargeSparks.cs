using UnityEngine;

namespace MobControl.Rendering
{
    /// <summary>
    /// The gold streaks shooting out round the charged cannon (the game's champion-ready sparks) and the glow at its
    /// mouth. One mesh of a few flat tapered quads and one camera-facing quad, built once; the ChargeFx shader moves each
    /// from the time and its seed, so a frame costs one draw call and two uniforms. Sits under the cannon's transform,
    /// shown by the cannon while it is charged.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class ChargeSparks : MonoBehaviour
    {
        private const int STREAKS = 18;
        // how many points make a streak: a strip of segments so the taper bends soft, not a kinked diamond
        private const int SEGMENTS = 4;
        // where the mouth's glow sits, on the cannon's own axes (the builder measures it from the barrel)
        [SerializeField] private Vector3 _muzzle = new Vector3(0f, 1f, 1f);

        private Material _material;
        private int _nowId;
        private int _strengthId;
        private float _strength;

        private void Awake()
        {
            GetComponent<MeshFilter>().sharedMesh = BuildMesh(_muzzle);
            MeshRenderer renderer = GetComponent<MeshRenderer>();
            // its own copy: the strength is this cannon's alone
            _material = new Material(renderer.sharedMaterial);
            renderer.sharedMaterial = _material;
            _nowId = Shader.PropertyToID("_Now");
            _strengthId = Shader.PropertyToID("_Strength");
        }

        /// <summary>0 hidden, 1 full: the cannon fades the streaks in on the charge and out on the shot.</summary>
        public void Show(float strength)
        {
            _strength = strength;
            _material.SetFloat(_strengthId, strength);
            _material.SetFloat(_nowId, Time.time);
        }

        private void Update()
        {
            if (_strength > 0f)
            {
                _material.SetFloat(_nowId, Time.time);
            }
        }

        private static Mesh BuildMesh(Vector3 muzzle)
        {
            int columns = SEGMENTS + 1;
            // the streaks, then one quad for the mouth's glow
            Vector3[] vertices = new Vector3[STREAKS * columns * 2 + 4];
            Vector2[] along = new Vector2[vertices.Length];
            Vector2[] seeds = new Vector2[vertices.Length];
            int[] triangles = new int[STREAKS * SEGMENTS * 6 + 6];
            int t = 0;
            for (int s = 0; s < STREAKS; s++)
            {
                // evenly spread angles, each nudged, so no two streaks ever overlap for long
                float seed = (s + 0.5f) / STREAKS;
                int first = s * columns * 2;
                for (int c = 0; c < columns; c++)
                {
                    int v = first + c * 2;
                    float u = c / (float)SEGMENTS;
                    along[v] = new Vector2(u, -1f);
                    along[v + 1] = new Vector2(u, 1f);
                    seeds[v] = new Vector2(seed, 0f);
                    seeds[v + 1] = new Vector2(seed, 0f);
                    if (c < SEGMENTS)
                    {
                        triangles[t++] = v;
                        triangles[t++] = v + 2;
                        triangles[t++] = v + 1;
                        triangles[t++] = v + 1;
                        triangles[t++] = v + 2;
                        triangles[t++] = v + 3;
                    }
                }
            }
            int glow = STREAKS * columns * 2;
            for (int k = 0; k < 4; k++)
            {
                vertices[glow + k] = muzzle;
                along[glow + k] = new Vector2(k == 1 || k == 2 ? 1f : -1f, k >= 2 ? 1f : -1f);
                seeds[glow + k] = new Vector2(0f, 1f);
            }
            triangles[t++] = glow;
            triangles[t++] = glow + 2;
            triangles[t++] = glow + 1;
            triangles[t++] = glow;
            triangles[t++] = glow + 3;
            triangles[t++] = glow + 2;
            Mesh mesh = new Mesh();
            mesh.name = "ChargeSparks";
            mesh.vertices = vertices;
            mesh.uv = along;
            mesh.uv2 = seeds;
            mesh.triangles = triangles;
            // the streaks fly out to about 3.5 units round the cannon: never culled while it is on screen
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(8f, 1f, 8f));
            return (mesh);
        }
    }
}
