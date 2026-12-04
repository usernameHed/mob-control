using MobControl.Rendering;
using UnityEngine;

namespace MobControl.Spike
{
    /// <summary>
    /// Step 1 test, removed once the real crowd exists: blue soldiers run up the lane, red ones run down, looping, in
    /// tight round clumps like the real game (Ugo's recording: clumps of 100-200 shoulder to shoulder, not a scattered
    /// field). The counts and sizes are Playground fields: raise them in Luna's Playground until the FPS drops.
    /// </summary>
    [LunaPlaygroundSection("Crowd test", 0)]
    public sealed class CrowdSpike : MonoBehaviour
    {
        // The lane of ReferenceLayout: 10 m wide, cannon at z 0, tower at z 20.
        private const float LANE_HALF_WIDTH = 4.6f;
        private const float LANE_START = 1.5f;
        private const float LANE_END = 19f;
        private const float RUN_SPEED = 3.5f;
        private const float CLIP_LENGTH = 1.1f;
        // The GPU soldier's swing is a sine: a quicker stride reads better than the clip's at this size.
        private const float GPU_STRIDE = 0.45f;
        // Golden angle: points placed at k * this angle and sqrt(k) radius fill a disc evenly (a sunflower).
        private const float GOLDEN_ANGLE = 2.3999632f;

        [LunaPlaygroundField("Blue soldiers", 1, "Crowd test")]
        [SerializeField] private int _blueCount = 300;
        [LunaPlaygroundField("Red soldiers", 2, "Crowd test")]
        [SerializeField] private int _redCount = 150;
        [LunaPlaygroundField("GPU crowd (off: CPU, the first try)", 3, "Crowd test")]
        [SerializeField] private bool _useGpu = true;
        [LunaPlaygroundField("Soldier size (1 = 1.1 m)", 4, "Crowd test")]
        [SerializeField] private float _soldierSize = 0.45f;
        [LunaPlaygroundField("Soldiers per clump", 5, "Crowd test")]
        [SerializeField] private int _clumpSize = 120;

        [SerializeField] private CrowdRenderer _blue = null;
        [SerializeField] private CrowdRenderer _red = null;
        [SerializeField] private CrowdGpuRenderer _blueGpu = null;
        [SerializeField] private CrowdGpuRenderer _redGpu = null;

        // One entry per soldier, blue first then red (struct of arrays, as in the Burst project): its place in its clump.
        private float[] _offsetX;
        private float[] _offsetZ;
        private float[] _phase;
        private int[] _clumpOf;
        // One entry per clump: where its centre is.
        private float[] _clumpX;
        private float[] _clumpZ;
        private float[] _clumpRadius;
        private bool[] _clumpBlue;

        public int Total { get { return (_blueCount + _redCount); } }

        private void Start()
        {
            _blue.gameObject.SetActive(!_useGpu);
            _red.gameObject.SetActive(!_useGpu);
            _blueGpu.gameObject.SetActive(_useGpu);
            _redGpu.gameObject.SetActive(_useGpu);
            _blueCount = Mathf.Clamp(_blueCount, 0, _useGpu ? _blueGpu.Capacity : _blue.Capacity);
            _redCount = Mathf.Clamp(_redCount, 0, _useGpu ? _redGpu.Capacity : _red.Capacity);
            _clumpSize = Mathf.Max(1, _clumpSize);
            _soldierSize = Mathf.Clamp(_soldierSize, 0.2f, 2f);

            int blueClumps = (_blueCount + _clumpSize - 1) / _clumpSize;
            int redClumps = (_redCount + _clumpSize - 1) / _clumpSize;
            int clumps = blueClumps + redClumps;
            _clumpX = new float[clumps];
            _clumpZ = new float[clumps];
            _clumpRadius = new float[clumps];
            _clumpBlue = new bool[clumps];

            int total = _blueCount + _redCount;
            _offsetX = new float[total];
            _offsetZ = new float[total];
            _phase = new float[total];
            _clumpOf = new int[total];

            // Shoulder to shoulder: the soldier is about 0.55 m wide at size 1.
            float spacing = 0.55f * _soldierSize;
            float step = spacing / 1.77f;
            for (int i = 0; i < total; i++)
            {
                bool blue = i < _blueCount;
                int indexInTeam = blue ? i : i - _blueCount;
                int clump = (blue ? 0 : blueClumps) + indexInTeam / _clumpSize;
                int k = indexInTeam % _clumpSize;
                float radius = step * Mathf.Sqrt(k + 0.5f);
                float angle = k * GOLDEN_ANGLE;
                _offsetX[i] = Mathf.Cos(angle) * radius;
                _offsetZ[i] = Mathf.Sin(angle) * radius;
                _phase[i] = Random.value * CLIP_LENGTH;
                _clumpOf[i] = clump;
                _clumpRadius[clump] = Mathf.Max(_clumpRadius[clump], radius);
                _clumpBlue[clump] = blue;
            }
            for (int c = 0; c < clumps; c++)
            {
                bool blue = _clumpBlue[c];
                int indexInTeam = blue ? c : c - blueClumps;
                int count = blue ? blueClumps : redClumps;
                // Spread along the lane so the clumps keep coming, as waves do in the game.
                _clumpZ[c] = LANE_START + (LANE_END - LANE_START) * (indexInTeam + (blue ? 0f : 0.5f)) / Mathf.Max(1, count);
                RandomiseX(c);
            }
        }

        private void RandomiseX(int clump)
        {
            float room = Mathf.Max(0f, LANE_HALF_WIDTH - _clumpRadius[clump]);
            _clumpX[clump] = Random.Range(-room, room);
        }

        private void Update()
        {
            float step = RUN_SPEED * Time.deltaTime;
            for (int c = 0; c < _clumpZ.Length; c++)
            {
                float z = _clumpZ[c] + (_clumpBlue[c] ? step : -step);
                if (z > LANE_END)
                {
                    z = LANE_START;
                    RandomiseX(c);
                }
                else if (z < LANE_START)
                {
                    z = LANE_END;
                    RandomiseX(c);
                }
                _clumpZ[c] = z;
            }

            if (_useGpu)
            {
                DrawGpu();
            }
            else
            {
                DrawCpu();
            }
        }

        private void DrawGpu()
        {
            float time = Time.time;
            _blueGpu.Clear();
            _redGpu.Clear();
            for (int i = 0; i < _offsetX.Length; i++)
            {
                int clump = _clumpOf[i];
                float cycle = (time + _phase[i]) / GPU_STRIDE;
                cycle -= Mathf.Floor(cycle);
                float x = _clumpX[clump] + _offsetX[i];
                float z = _clumpZ[clump] + _offsetZ[i];
                if (_clumpBlue[clump])
                {
                    _blueGpu.Add(x, z, _soldierSize, cycle);
                }
                else
                {
                    _redGpu.Add(x, z, _soldierSize, cycle);
                }
            }
            _blueGpu.Flush();
            _redGpu.Flush();
        }

        private void DrawCpu()
        {
            float time = Time.time;
            int frames = _blue.FrameCount;
            _blue.Clear();
            _red.Clear();
            for (int i = 0; i < _offsetX.Length; i++)
            {
                int clump = _clumpOf[i];
                int frame = (int)((time + _phase[i]) / CLIP_LENGTH * frames) % frames;
                float x = _clumpX[clump] + _offsetX[i];
                float z = _clumpZ[clump] + _offsetZ[i];
                if (_clumpBlue[clump])
                {
                    _blue.Add(x, 0f, z, _soldierSize, frame);
                }
                else
                {
                    _red.Add(x, 0f, z, _soldierSize, frame);
                }
            }
            _blue.Flush();
            _red.Flush();
        }
    }
}
