using UnityEngine;

namespace MobControl.Rendering
{
    /// <summary>
    /// The soldier's shape as plain arrays (baked by Mob Control > Bake > Soldier rest pose), not a Mesh asset: Luna's
    /// mesh pipeline would merge close vertices and lose the per-vertex tags the crowd shader animates with. The crowd
    /// renderer builds its batch meshes from these at start.
    /// Swing.x: -1 / 1 the way a limb swings, 0 still, 2 the shadow disc. Joint: the limb's pivot (height, depth).
    /// </summary>
    public class SoldierMeshData : ScriptableObject
    {
        public Vector3[] Vertices;
        public Vector3[] Normals;
        public Vector2[] Swing;
        public Vector2[] Joint;
        public int[] Triangles;
        // baked ambient occlusion per vertex, 0 shut in to 1 open sky (null: none)
        public float[] Ao;
        // 1 on the parts drawn in the accent colour (the champion's blue wristbands and hair), 0 elsewhere (null: none)
        public float[] Accent;
    }
}
