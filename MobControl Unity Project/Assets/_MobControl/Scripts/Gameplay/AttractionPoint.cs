using UnityEngine;

namespace MobControl.Gameplay
{
    /// <summary>
    /// Level design: a zone that draws soldiers to a point, the game's "next point of interest". A soldier inside the
    /// sphere (Radius around this object, on the ground) and not yet past the point steers toward it; once past it, it
    /// carries straight on. Place them in the scene (gizmo: the zone, the point, the arrow of the team it pulls).
    /// </summary>
    public sealed class AttractionPoint : MonoBehaviour
    {
        public const int BLUE = 1;
        public const int RED = 2;

        [Tooltip("The zone's radius, in metres, around this object")]
        public float Radius = 3f;
        [Tooltip("How hard soldiers turn toward the point (1 = strong)")]
        [Range(0.1f, 4f)]
        public float Strength = 1.5f;
        [Tooltip("Reds only: the pull once a red has crossed the point's line (applied at half). 0 = none, as before")]
        [Range(0f, 4f)]
        public float StrengthAfter = 0f;
        [Tooltip("1 blue, 2 red, 3 both")]
        public int Teams = BLUE;

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            Color colour = Teams == RED ? new Color(1f, 0.3f, 0.35f) : Teams == BLUE ? new Color(0.25f, 0.6f, 1f) : new Color(0.8f, 0.4f, 1f);
            Vector3 at = transform.position;
            Gizmos.color = new Color(colour.r, colour.g, colour.b, 0.12f);
            Gizmos.DrawSphere(at, Radius);
            Gizmos.color = colour;
            Gizmos.DrawWireSphere(at, Radius);
            Gizmos.DrawSphere(at + Vector3.up * 0.3f, 0.3f);
            // the way the pulled soldiers run: up the lane for blue, down for red
            Vector3 forward = Teams == RED ? Vector3.back : Vector3.forward;
            Gizmos.DrawLine(at + Vector3.up * 0.3f, at + Vector3.up * 0.3f + forward * 1.5f);
        }
#endif
    }
}
