using UnityEngine;

namespace MobControl.Gameplay
{
    /// <summary>
    /// Level design: an invisible wall that stops one team only (a red one keeps reds out of the pipe's exit, blues walk
    /// through it). A box like a cube: move, scale (x and z are its size on the ground) and turn it round y in the scene;
    /// put it under the "Team walls" object, the game reads every one there at start.
    /// </summary>
    public sealed class TeamWall : MonoBehaviour
    {
        [Tooltip("1 blue, 2 red, 3 both")]
        public int Teams = AttractionPoint.RED;

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            Color colour = Teams == AttractionPoint.RED ? new Color(1f, 0.3f, 0.35f) : Teams == AttractionPoint.BLUE ? new Color(0.25f, 0.6f, 1f) : new Color(0.8f, 0.4f, 1f);
            Matrix4x4 old = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(transform.position + Vector3.up * 0.5f, Quaternion.Euler(0f, transform.eulerAngles.y, 0f), new Vector3(transform.lossyScale.x, 1f, transform.lossyScale.z));
            Gizmos.color = new Color(colour.r, colour.g, colour.b, 0.25f);
            Gizmos.DrawCube(Vector3.zero, Vector3.one);
            Gizmos.color = colour;
            Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
            Gizmos.matrix = old;
        }
#endif
    }
}
