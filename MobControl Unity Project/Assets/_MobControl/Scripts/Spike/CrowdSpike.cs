using MobControl.Rendering;
using UnityEngine;

namespace MobControl.Spike
{
    /// <summary>
    /// Step 1 test, removed once the real crowd exists: blue soldiers run up the lane, red ones run down, looping, so
    /// we can read the frame rate of the crowd renderer in Luna on a cheap phone. The counts are Playground fields:
    /// raise them in Luna's Playground until the FPS drops, that number is our budget.
    /// </summary>
    [LunaPlaygroundSection("Crowd test", 0)]
    public sealed class CrowdSpike : MonoBehaviour
    {
        private const float LANE_HALF_WIDTH = 4.5f;
        private const float LANE_START = 1.5f;
        private const float LANE_END = 36f;
        // The run clip lasts 1.1 s; at this speed the feet do not slide.
        private const float RUN_SPEED = 4.5f;
        private const float CLIP_LENGTH = 1.1f;
        // The GPU soldier's swing is a sine: a quicker stride reads better than the clip's at this size.
        private const float GPU_STRIDE = 0.55f;

        [LunaPlaygroundField("Blue soldiers", 1, "Crowd test")]
        [SerializeField] private int _blueCount = 300;
        [LunaPlaygroundField("Red soldiers", 2, "Crowd test")]
        [SerializeField] private int _redCount = 150;

        [LunaPlaygroundField("GPU crowd (off: CPU, the first try)", 3, "Crowd test")]
        [SerializeField] private bool _useGpu = true;

        [SerializeField] private CrowdRenderer _blue = null;
        [SerializeField] private CrowdRenderer _red = null;
        [SerializeField] private CrowdGpuRenderer _blueGpu = null;
        [SerializeField] private CrowdGpuRenderer _redGpu = null;

        // One entry per soldier, blue first then red (struct of arrays, as in the Burst project).
        private float[] _x;
        private float[] _z;
        private float[] _phase;

        public int Total { get { return (_blueCount + _redCount); } }

        private void Start()
        {
            _blue.gameObject.SetActive(!_useGpu);
            _red.gameObject.SetActive(!_useGpu);
            _blueGpu.gameObject.SetActive(_useGpu);
            _redGpu.gameObject.SetActive(_useGpu);
            _blueCount = Mathf.Clamp(_blueCount, 0, _useGpu ? _blueGpu.Capacity : _blue.Capacity);
            _redCount = Mathf.Clamp(_redCount, 0, _useGpu ? _redGpu.Capacity : _red.Capacity);
            int total = _blueCount + _redCount;
            _x = new float[total];
            _z = new float[total];
            _phase = new float[total];
            for (int i = 0; i < total; i++)
            {
                _x[i] = Random.Range(-LANE_HALF_WIDTH, LANE_HALF_WIDTH);
                _z[i] = Random.Range(LANE_START, LANE_END);
                _phase[i] = Random.value * CLIP_LENGTH;
            }
        }

        private void Update()
        {
            if (_useGpu)
            {
                UpdateGpu();
                return;
            }
            float step = RUN_SPEED * Time.deltaTime;
            float time = Time.time;
            int frames = _blue.FrameCount;

            _blue.Clear();
            _red.Clear();
            for (int i = 0; i < _x.Length; i++)
            {
                bool blue = i < _blueCount;
                float z = _z[i] + (blue ? step : -step);
                if (z > LANE_END)
                {
                    z = LANE_START;
                }
                else if (z < LANE_START)
                {
                    z = LANE_END;
                }
                _z[i] = z;

                int frame = (int)((time + _phase[i]) / CLIP_LENGTH * frames) % frames;
                if (blue)
                {
                    _blue.Add(_x[i], 0f, z, 1f, frame);
                }
                else
                {
                    _red.Add(_x[i], 0f, z, 1f, frame);
                }
            }
            _blue.Flush();
            _red.Flush();
        }

        private void UpdateGpu()
        {
            float step = RUN_SPEED * Time.deltaTime;
            float time = Time.time;
            _blueGpu.Clear();
            _redGpu.Clear();
            for (int i = 0; i < _x.Length; i++)
            {
                bool blue = i < _blueCount;
                float z = _z[i] + (blue ? step : -step);
                if (z > LANE_END)
                {
                    z = LANE_START;
                }
                else if (z < LANE_START)
                {
                    z = LANE_END;
                }
                _z[i] = z;

                float cycle = (time + _phase[i]) / GPU_STRIDE;
                cycle -= Mathf.Floor(cycle);
                if (blue)
                {
                    _blueGpu.Add(_x[i], z, 1f, cycle);
                }
                else
                {
                    _redGpu.Add(_x[i], z, 1f, cycle);
                }
            }
            _blueGpu.Flush();
            _redGpu.Flush();
        }
    }
}
