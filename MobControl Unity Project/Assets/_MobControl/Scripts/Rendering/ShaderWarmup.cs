using UnityEngine;

namespace MobControl.Rendering
{
    /// <summary>
    /// The first frames' warm-up (Ugo's iPhone, 2026-12-10: the opening drive stuttered). WebGL compiles a shader and
    /// uploads a mesh or a texture the first time it is drawn: during the drive the level comes into view piece by piece,
    /// each piece costing a frame. A second camera, drawn first into a few pixels of the corner (the main camera paints
    /// over them), looks at each level with a very wide view for a few frames, so everything is drawn once before the
    /// drive starts. Then it removes itself.
    /// </summary>
    public class ShaderWarmup : MonoBehaviour
    {
        private Camera _camera;
        private Vector3[] _poses;
        private int _framesEach;
        private int _frame;

        public bool Done { get; private set; }

        public static ShaderWarmup Begin(Camera main, Vector3[] poses, int framesEach)
        {
            GameObject holder = new GameObject("Shader warm-up");
            ShaderWarmup warmup = holder.AddComponent<ShaderWarmup>();
            Camera camera = holder.AddComponent<Camera>();
            camera.clearFlags = main.clearFlags;
            camera.backgroundColor = main.backgroundColor;
            camera.cullingMask = main.cullingMask;
            camera.nearClipPlane = main.nearClipPlane;
            camera.farClipPlane = main.farClipPlane;
            // wide enough that the whole level is inside the view from the play position
            camera.fieldOfView = 150f;
            camera.depth = main.depth - 1f;
            camera.rect = new Rect(0f, 0f, 0.02f, 0.02f);
            holder.transform.rotation = main.transform.rotation;
            holder.transform.position = poses[0];
            warmup._camera = camera;
            warmup._poses = poses;
            warmup._framesEach = framesEach;
            return (warmup);
        }

        private void Update()
        {
            int pose = _frame / _framesEach;
            if (pose >= _poses.Length)
            {
                Done = true;
                Destroy(gameObject);
                return;
            }
            transform.position = _poses[pose];
            _frame++;
        }
    }
}
