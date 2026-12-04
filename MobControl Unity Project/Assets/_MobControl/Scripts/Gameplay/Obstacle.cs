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
