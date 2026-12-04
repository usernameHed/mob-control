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

        public float MinX { get { return (transform.position.x - HalfWidth); } }
        public float MaxX { get { return (transform.position.x + HalfWidth); } }
        public float MinZ { get { return (transform.position.z - HalfDepth); } }
        public float MaxZ { get { return (transform.position.z + HalfDepth); } }
    }
}
