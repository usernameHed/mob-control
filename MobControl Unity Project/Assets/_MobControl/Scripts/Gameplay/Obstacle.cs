using UnityEngine;

namespace MobControl.Gameplay
{
    /// <summary>
    /// A box on the lane soldiers walk around (the level's beams and pipe): its footprint, axis aligned, read once by
    /// the game and given to the crowd simulation. Visuals are the object's own renderers.
    /// </summary>
    public sealed class Obstacle : MonoBehaviour
    {
        public float HalfWidth = 0.5f;
        public float HalfDepth = 0.5f;
        // the pipe: not a wall but a passage, open at both ends along z
        public bool Tunnel;
        // the pipe's near mouth (its lip and dark inside): squeezes in and springs out when a soldier goes in
        public Transform[] Mouth = new Transform[0];

        private Vector3 _baseScale;
        private float _pulse;
        private float _gulp = -1f;
        private Vector3[] _mouthScales;

        private void Awake()
        {
            _baseScale = transform.localScale;
        }

        /// <summary>A soldier went in: the mouth swallows (squeeze in, then a springy swell back).</summary>
        public void Gulp()
        {
            if (_mouthScales == null)
            {
                _mouthScales = new Vector3[Mouth.Length];
                for (int i = 0; i < Mouth.Length; i++)
                {
                    _mouthScales[i] = Mouth[i].localScale;
                }
            }
            // a gulp already under way keeps going: a stream must not stutter it back to the start each shot
            if (_gulp < 0f || _gulp > 0.12f)
            {
                _gulp = 0f;
            }
        }

        /// <summary>Something went through: the pipe bulges for a moment.</summary>
        public void Pulse(float amount)
        {
            if (_baseScale == Vector3.zero)
            {
                _baseScale = transform.localScale;
            }
            _pulse = Mathf.Max(_pulse, amount);
        }

#if UNITY_EDITOR
        // the footprint the crowd sees: what blocks (orange) or the passage (green), so it can be checked against the visual
        private void OnDrawGizmos()
        {
            Gizmos.color = Tunnel ? new Color(0.3f, 1f, 0.4f) : new Color(1f, 0.6f, 0.1f);
            Vector3 centre = transform.position;
            Gizmos.DrawWireCube(new Vector3(centre.x, 0.5f, centre.z), new Vector3(HalfWidth * 2f, 1f, HalfDepth * 2f));
        }
#endif

        public void Tick(float dt)
        {
            if (_gulp >= 0f)
            {
                _gulp += dt;
                // in fast (0.06 s), out with an overshoot that settles
                float t = _gulp;
                float k = t < 0.06f ? -0.22f * (t / 0.06f) : Mathf.Exp(-(t - 0.06f) * 10f) * Mathf.Cos((t - 0.06f) * 26f) * -0.22f;
                if (t > 0.5f)
                {
                    k = 0f;
                    _gulp = -1f;
                }
                for (int i = 0; i < Mouth.Length; i++)
                {
                    // a lying cylinder: its local x and z are across the pipe
                    Vector3 b = _mouthScales[i];
                    Mouth[i].localScale = new Vector3(b.x * (1f + k), b.y, b.z * (1f + k));
                }
            }
            if (_pulse <= 0f)
            {
                return;
            }
            _pulse = Mathf.Max(0f, _pulse - dt * 5f);
            float p = _pulse * _pulse;
            // a lying cylinder: its local x and z are across the pipe
            transform.localScale = new Vector3(_baseScale.x * (1f + 0.14f * p), _baseScale.y, _baseScale.z * (1f + 0.14f * p));
        }

        public float MinX { get { return (transform.position.x - HalfWidth); } }
        public float MaxX { get { return (transform.position.x + HalfWidth); } }
        public float MinZ { get { return (transform.position.z - HalfDepth); } }
        public float MaxZ { get { return (transform.position.z + HalfDepth); } }
    }
}
