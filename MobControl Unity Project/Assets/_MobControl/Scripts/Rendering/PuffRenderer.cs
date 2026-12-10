using UnityEngine;

namespace MobControl.Rendering
{
    /// <summary>
    /// The game's bursts (MobControl/Puff shader): 128 slots of 7 quads built once; starting a burst writes one float4
    /// (x, z, time, kind) into the next slot, and each frame sends the time. The shader animates and fades them: no
    /// particle system, no per-particle work in JavaScript.
    /// </summary>
    public sealed class PuffRenderer : MonoBehaviour
    {
        public const int SLOTS = 128;
        // the last slots belong to the tower's explosion and coins: the win also pops every red at once, and those
        // bursts would otherwise reuse the explosion's slots before it is over
        private const int BIG_SLOTS = 16;
        public const int CANCEL = 0;
        public const int TOWER = 1;
        public const int CONFETTI = 2;
        public const int SHOT = 3;
        public const int MUZZLE = 4;
        public const int SPARKLE = 5;
        // a soldier popping: CANCEL for blue, CANCEL_RED for red
        public const int CANCEL_RED = 6;
        // wheel smoke: clouds from the smoke sheet
        public const int SMOKE = 7;
        // a wave on its way: sparks drawn into the tower's door (CHARGE), then a fire burst as it throws (LAUNCH)
        public const int CHARGE = 8;
        public const int LAUNCH = 9;
        // into the pipe: blue sparks drawn into its mouth, a little blue ball shrinking away inside
        public const int GULP = 10;
        // the tower's end: a fireball with debris and dark smoke (EXPLODE), seven gold coins flying to the counter (COIN)
        public const int EXPLODE = 11;
        public const int COIN = 12;
        // the rail's dust: two rows of lumpy grey balls behind the wheels, one burst per RAIL_DUST_STEP of rail; DUST
        // rolling right, DUST_LEFT rolling left (the balls trail the other way)
        public const int DUST = 13;
        public const int DUST_LEFT = 17;
        // metres of rail one DUST burst covers (two balls a row, spaced to touch the next burst's)
        public const float RAIL_DUST_STEP = 1.2f;
        // the tower turret's shot at a blue soldier near it: flies from BoltFrom to its target
        public const int BOLT = 14;
        // the drive's dust, as the game's: two unbroken lines of grey balls, one burst per stretch of road (not per
        // time), so the lines stay dense at any speed; lives longer than the rail dust so the lines reach the screen's foot
        public const int DRIVE_DUST = 15;
        // the tower's doorway spitting soldiers: a red flash in the door, sparks scattering down the lane
        public const int DOOR = 16;
        // a gate's electric sprigs (the game's): zigzags blinking up a post while soldiers pass, one kind per side
        public const int ARC_LEFT = 18;
        public const int ARC_RIGHT = 19;
        // metres of road one DRIVE_DUST burst covers (three balls a side, the shader spaces them to fill it)
        public const float DRIVE_DUST_STEP = 1.2f;
        private const int QUADS = 7;

        [SerializeField] private Material _material = null;

        private Material _instance;
        private Vector4[] _puffs;
        private int _next;
        private int _nextBig;
        private int _puffsId;
        private int _nowId;
        private bool _dirty;
        private MeshRenderer _renderer;

        // the game's clock (its own, paused with it), set by the game each frame
        public float Now;
        // the tower turret's muzzle: kind BOLT flies from here
        public Vector3 BoltFrom;
        // half the cannon's wheel spacing (x across, y front to back): the dust lines start behind each wheel
        public Vector2 WheelHalf = new Vector2(0.5f, 0.5f);

        private void Awake()
        {
            _puffsId = Shader.PropertyToID("_Puffs");
            _nowId = Shader.PropertyToID("_Now");
            _puffs = new Vector4[SLOTS];
            for (int i = 0; i < SLOTS; i++)
            {
                // kind -1: an empty slot, the shader draws nothing
                _puffs[i] = new Vector4(0f, 0f, -100f, -1f);
            }
            _instance = new Material(_material);
            _instance.SetVectorArray(_puffsId, _puffs);

            GameObject child = new GameObject("Puffs");
            child.transform.SetParent(transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = BuildMesh();
            _renderer = child.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _instance;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
        }

        private static Mesh BuildMesh()
        {
            int quads = SLOTS * QUADS;
            Vector3[] vertices = new Vector3[quads * 4];
            Vector2[] corners = new Vector2[quads * 4];
            Vector2[] which = new Vector2[quads * 4];
            int[] triangles = new int[quads * 6];
            for (int q = 0; q < quads; q++)
            {
                int slot = q / QUADS;
                int petal = q % QUADS;
                int v = q * 4;
                corners[v] = new Vector2(-1f, -1f);
                corners[v + 1] = new Vector2(1f, -1f);
                corners[v + 2] = new Vector2(1f, 1f);
                corners[v + 3] = new Vector2(-1f, 1f);
                for (int k = 0; k < 4; k++)
                {
                    which[v + k] = new Vector2(slot, petal);
                    vertices[v + k] = Vector3.zero;
                }
                int t = q * 6;
                triangles[t] = v;
                triangles[t + 1] = v + 2;
                triangles[t + 2] = v + 1;
                triangles[t + 3] = v;
                triangles[t + 4] = v + 3;
                triangles[t + 5] = v + 2;
            }
            Mesh mesh = new Mesh();
            mesh.name = "Puffs";
            mesh.vertices = vertices;
            mesh.uv = corners;
            mesh.uv2 = which;
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(new Vector3(0f, 2f, 20f), new Vector3(40f, 12f, 60f));
            return (mesh);
        }

        public void Burst(float x, float z, int kind, float now)
        {
            BurstLater(x, z, kind, 0f);
        }

        /// <summary>A burst that starts `delay` seconds from now (the shader draws nothing before): a sequence is
        /// written in one go, no timers.</summary>
        public void BurstLater(float x, float z, int kind, float delay)
        {
            Vector4[] puffs = _puffs;
            int i;
            if (kind == EXPLODE || kind == COIN)
            {
                i = SLOTS - BIG_SLOTS + _nextBig;
                _nextBig = (_nextBig + 1) % BIG_SLOTS;
            }
            else
            {
                i = _next;
                _next = (i + 1) % (SLOTS - BIG_SLOTS);
            }
            puffs[i].x = x;
            puffs[i].y = z;
            // the renderer's own clock (Game sets Now every frame, even while the game clock waits for the first hold)
            puffs[i].z = Now + delay;
            puffs[i].w = kind;
            _dirty = true;
        }

        private void LateUpdate()
        {
            _instance.SetFloat(_nowId, Now);
            _instance.SetVector("_BoltFrom", BoltFrom);
            _instance.SetVector("_WheelHalf", WheelHalf);
            if (_dirty)
            {
                _instance.SetVectorArray(_puffsId, _puffs);
                _dirty = false;
            }
        }
    }
}
