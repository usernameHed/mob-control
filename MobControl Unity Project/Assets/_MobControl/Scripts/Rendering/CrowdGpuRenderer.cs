using UnityEngine;

namespace MobControl.Rendering
{
    /// <summary>
    /// Draws a team of soldiers with the MobControl/Crowd shader. The soldiers' geometry (shadow disc included) is built
    /// once, in batches of 128, and never touched again; each frame the CPU writes one float4 per soldier (x, z, run
    /// phase, size) into arrays that already exist, so a frame makes no garbage, and hands each batch its array.
    /// Use: Clear, Add per soldier, Flush.
    /// </summary>
    public sealed class CrowdGpuRenderer : MonoBehaviour
    {
        // Must match the _Units array size in Crowd.shader.
        public const int BATCH = 128;
        private const float TWO_PI = 6.2831853f;

        [SerializeField] private SoldierMeshData _soldier = null;
        [SerializeField] private Material _material = null;
        [SerializeField] private bool _facingCamera = false;
        [SerializeField] private int _capacity = 512;
        // soldiers per batch mesh (at most BATCH, the shader's array): a batch draws all its slots, filled or not, so
        // a renderer of few big units (the champions) takes small batches
        [SerializeField] private int _batchSize = BATCH;
        private int _per;

        private Material[] _batchMaterials;
        private MeshRenderer[] _batchRenderers;
        private Vector4[][] _units;
        private int _count;
        private int _drawnLastFlush;
        private int _unitsId;
        private bool _ready;

        public int Capacity { get { return (_capacity); } }

        private void Awake()
        {
            Initialise();
        }

        private void Initialise()
        {
            if (_ready)
            {
                return;
            }
            _ready = true;
            _unitsId = Shader.PropertyToID("_Units");
            _per = Mathf.Clamp(_batchSize, 1, BATCH);
            int batches = (_capacity + _per - 1) / _per;
            _capacity = batches * _per;
            Mesh batchMesh = BuildBatchMesh();

            _batchMaterials = new Material[batches];
            _batchRenderers = new MeshRenderer[batches];
            _units = new Vector4[batches][];
            for (int b = 0; b < batches; b++)
            {
                GameObject child = new GameObject(name + " batch " + b);
                child.transform.SetParent(transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = batchMesh;
                // Each batch needs its own copy of the material: the soldier positions are material values.
                Material material = new Material(_material);
                material.SetFloat("_Facing", _facingCamera ? -1f : 1f);
                Vector4[] units = new Vector4[BATCH];
                for (int i = 0; i < BATCH; i++)
                {
                    units[i] = new Vector4(0f, 0f, 0f, 0f);
                }
                _units[b] = units;
                material.SetVectorArray(_unitsId, units);
                MeshRenderer batchRenderer = child.AddComponent<MeshRenderer>();
                batchRenderer.sharedMaterial = material;
                batchRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                batchRenderer.receiveShadows = false;
                batchRenderer.enabled = false;
                _batchMaterials[b] = material;
                _batchRenderers[b] = batchRenderer;
            }
        }

        /// <summary>The team's colour, for the Playground's colour fields.</summary>
        public void SetColor(Color color)
        {
            Initialise();
            // a red soldier's shade stays a red (the game's darkest 5% are #991727): the soldier ramp leans on its shade
            // more than the giants' does, and 0.3 turned the red crowd brown
            Color shade = Shade(color, 0.45f);
            Color light = Light(color);
            for (int b = 0; b < _batchMaterials.Length; b++)
            {
                _batchMaterials[b].SetColor("_BaseColor", color);
                _batchMaterials[b].SetColor("_ShadeColor", shade);
                _batchMaterials[b].SetColor("_LightColor", light);
            }
        }

        /// <summary>The colour of this crowd's giants (the shader tells them by their size): the game's champion is gold.</summary>
        public void SetGiantColor(Color color)
        {
            Initialise();
            Color shade = Shade(color);
            Color light = Light(color);
            for (int b = 0; b < _batchMaterials.Length; b++)
            {
                _batchMaterials[b].SetColor("_GiantColor", color);
                _batchMaterials[b].SetColor("_GiantShadeColor", shade);
                _batchMaterials[b].SetColor("_GiantLightColor", light);
            }
        }

        /// <summary>The shaded side, as the game paints it: deeper, fully saturated, the hue a touch toward purple
        /// (measured on its footage: blue #137eec shades to #0d389f, red #e8404f to #a5262e).</summary>
        private static Color Shade(Color color)
        {
            return (Shade(color, 0.3f));
        }

        /// <param name="warmValue">How bright a red's shade stays (a fraction of its value).</param>
        private static Color Shade(Color color, float warmValue)
        {
            float h;
            float s;
            float v;
            Color.RGBToHSV(color, out h, out s, out v);
            // red shades toward magenta (the game's), yellow toward orange: a yellow turned toward green reads olive
            // a yellow (the champion) stays bright in its shade: the game's brute is lemon all over, its shade a warm amber
            bool yellow = h > 0.06f && h < 0.25f;
            bool cool = h > 0.42f && h < 0.75f;
            // audit 2026-12-10: the game's blue shades to #0a3492 (#012360 at its darkest), its red to a pure deep red #7d0d11, its lemon to #c79a12
            float turn = yellow ? -0.03f : cool ? 0.035f : 0f;
            // deeper than the first measure (Ugo, 2026-12-10: lights lighter, darks darker, as the game's)
            // blue measured again on a packed crowd (heads pass): its deepest 5% are #0e489e, a lighter navy than 0.26 gave
            float value = yellow ? 0.78f : cool ? 0.5f : warmValue;
            return (Color.HSVToRGB(Mathf.Repeat(h + turn, 1f), Mathf.Clamp01(s + 0.15f), v * value));
        }

        /// <summary>The lit top: brighter and turned toward cyan for cool colours (the game's blue tops at #49e2fe),
        /// toward a bright red for warm ones (its red tops between #ff3f50 and #ff667e).</summary>
        private static Color Light(Color color)
        {
            float h;
            float s;
            float v;
            Color.RGBToHSV(color, out h, out s, out v);
            bool cool = h > 0.42f && h < 0.75f;
            bool yellow = h > 0.06f && h < 0.25f;
            // a yellow's top stays lemon (the champion), a red's turns a little warmer
            float hue = cool ? Mathf.Lerp(h, 0.505f, 0.9f) : yellow ? h + 0.01f : Mathf.Repeat(h - 0.015f, 1f);
            // audit 2026-12-10: the game's red tops are a pink (#fb6580); its blue tops measured again on a packed crowd
            // (heads pass, 2026-12-10): a saturated cyan (#03edfa), the old pale sky blue washed the crowd out
            float sat = cool ? 0.9f : yellow ? Mathf.Clamp01(s * 0.95f) : Mathf.Clamp01(s * 0.7f);
            return (Color.HSVToRGB(hue, sat, 1f));
        }

        /// <summary>128 copies of the rest pose, each tagged with its index in the batch.</summary>
        private Mesh BuildBatchMesh()
        {
            Vector3[] vertices = _soldier.Vertices;
            Vector3[] normals = _soldier.Normals;
            Vector2[] swing = _soldier.Swing;
            Vector2[] joints = _soldier.Joint;
            int[] triangles = _soldier.Triangles;
            int perUnit = vertices.Length;

            Vector3[] allVertices = new Vector3[perUnit * _per];
            Vector3[] allNormals = new Vector3[allVertices.Length];
            Vector2[] allSwing = new Vector2[allVertices.Length];
            Vector2[] allJoints = new Vector2[allVertices.Length];
            Color[] allColours = new Color[allVertices.Length];
            int[] allTriangles = new int[triangles.Length * _per];
            for (int unit = 0; unit < _per; unit++)
            {
                int offset = unit * perUnit;
                for (int i = 0; i < perUnit; i++)
                {
                    allVertices[offset + i] = vertices[i];
                    allNormals[offset + i] = normals[i];
                    allSwing[offset + i] = new Vector2(swing[i].x, unit);
                    allJoints[offset + i] = joints[i];
                    float ao = _soldier.Ao != null && _soldier.Ao.Length == perUnit ? _soldier.Ao[i] : 1f;
                    float accent = _soldier.Accent != null && _soldier.Accent.Length == perUnit ? _soldier.Accent[i] : 0f;
                    allColours[offset + i] = new Color(ao, ao, accent, 1f);
                }
                int start = unit * triangles.Length;
                for (int t = 0; t < triangles.Length; t++)
                {
                    allTriangles[start + t] = triangles[t] + offset;
                }
            }

            Mesh mesh = new Mesh();
            mesh.name = "Crowd batch (" + _per + " soldiers)";
            // over 65535 vertices a 16-bit index wraps and draws long stray triangles
            if (allVertices.Length > 65535)
            {
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }
            mesh.vertices = allVertices;
            mesh.normals = allNormals;
            mesh.uv = allSwing;
            mesh.uv2 = allJoints;
            mesh.colors = allColours;
            mesh.triangles = allTriangles;
            // The shader moves soldiers anywhere on the lane: bounds over the whole lane so the batch is never culled.
            mesh.bounds = new Bounds(new Vector3(0f, 2f, 20f), new Vector3(40f, 10f, 60f));
            return (mesh);
        }

        /// <summary>Draws the first batch even when empty (all soldiers size 0: nothing shows), for ShaderWarmup.</summary>
        public bool Warm;

        public void Clear()
        {
            _count = 0;
        }

        /// <summary>Adds one soldier. cycle: where it is in its run, 0 to 1 is one stride of both legs.</summary>
        /// <summary>One soldier this frame. `flash` (0-1) whitens it: a soldier just shot out of the cannon pops white,
        /// as in the game. It rides in the phase as whole extra turns (sin does not see them), so no extra data.</summary>
        public void Add(float x, float z, float scale, float cycle, float flash)
        {
            if (_count >= _capacity)
            {
                return;
            }
            // written field by field into the existing struct: no new object per soldier per frame in Luna
            Vector4[] units = _units[_count / _per];
            int i = _count % _per;
            units[i].x = x;
            units[i].y = z;
            // 32 levels: fine enough for the shot's arc (Crowd.shader lifts a fresh soldier by it) to move every frame
            // a negative flash (a gate's clone) rides 32 turns higher, so the shader can colour it apart from a shot
            int level = (int)(Mathf.Abs(flash) * 31.99f) + (flash < 0f ? 32 : 0);
            units[i].z = (cycle + level) * TWO_PI;
            units[i].w = scale;
            _count++;
        }

        public void Flush()
        {
            // Soldiers that left since the last frame get size 0: their triangles collapse to a point.
            for (int i = _count; i < _drawnLastFlush; i++)
            {
                _units[i / _per][i % _per].w = 0f;
            }
            int used = _count > _drawnLastFlush ? _count : _drawnLastFlush;
            _drawnLastFlush = _count;

            for (int b = 0; b < _batchMaterials.Length; b++)
            {
                if (b * _per < used)
                {
                    _batchMaterials[b].SetVectorArray(_unitsId, _units[b]);
                }
                // an empty batch is not drawn at all, but during the warm-up (ShaderWarmup) the first one is, its soldiers
                // all size 0, so its shader is ready before the first soldier appears
                _batchRenderers[b].enabled = b * _per < _count || (Warm && b == 0);
            }
        }
    }
}
