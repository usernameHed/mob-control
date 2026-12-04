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

        private Vector3 _baseScale;
        private float _pulse;

        private void Awake()
        {
            _baseScale = transform.localScale;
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
