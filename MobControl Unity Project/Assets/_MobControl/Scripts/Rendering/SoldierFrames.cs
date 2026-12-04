using UnityEngine;

namespace MobControl.Rendering
{
    /// <summary>
    /// The soldier's run cycle as static meshes, one per frame (baked by Mob Control > Bake > Soldier run frames).
    /// The crowd renderer copies a frame's vertices for each unit, so no skinning runs at play time.
    /// </summary>
    public class SoldierFrames : ScriptableObject
    {
        public Mesh[] Frames;
    }
}
