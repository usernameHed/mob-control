using UnityEngine;

namespace MobControl.Rendering
{
    /// <summary>
    /// Draws a whole team of soldiers as one mesh, so a crowd costs one draw call (Luna has no GPU instancing).
    /// Each frame the caller lists the live units (Clear, Add per unit, Flush); every unit is a copy of one baked run
    /// frame moved to its place. All units of a team face the same way (up or down the lane), so placing one is a
    /// translate and a scale: no rotation maths per vertex.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class CrowdRenderer : MonoBehaviour
    {
        // A 16-bit index buffer holds 65,535 vertices: 500 soldiers of 114 vertices fit, and 16-bit indices work on
        // every WebGL device.
        private const int MAX_VERTICES = 65000;

        [SerializeField] private SoldierFrames _frames = null;
        [SerializeField] private bool _facingCamera = false;
        [SerializeField] private int _capacity = 500;

        private Mesh _mesh;
        private Vector3[][] _frameVertices;
        private Vector3[][] _frameNormals;
        private Vector3[] _vertices;
        private Vector3[] _normals;
        private int _verticesPerUnit;
        private int _count;
        private int _drawnLastFlush;

        public int Capacity { get { return (Mathf.Min(_capacity, MAX_VERTICES / _frames.Frames[0].vertexCount)); } }
        public int Count { get { return (_count); } }
        public int FrameCount { get { return (_frames.Frames.Length); } }

        /// The big arrays (two Vector3 per vertex of every soldier: hundreds of thousands of JS objects in Luna) are
        /// made on first use, not on load, so a crowd that is switched off costs no memory.
        private void Initialise()
        {
            Mesh[] frames = _frames.Frames;
            _verticesPerUnit = frames[0].vertexCount;
            _capacity = Mathf.Min(_capacity, MAX_VERTICES / _verticesPerUnit);

            // Red units run toward the camera: their frames are turned half a circle once here, not every frame.
            _frameVertices = new Vector3[frames.Length][];
            _frameNormals = new Vector3[frames.Length][];
            for (int f = 0; f < frames.Length; f++)
            {
                _frameVertices[f] = frames[f].vertices;
                _frameNormals[f] = frames[f].normals;
                if (_facingCamera)
                {
                    TurnHalfCircle(_frameVertices[f]);
                    TurnHalfCircle(_frameNormals[f]);
                }
            }

            int[] frameTriangles = frames[0].triangles;
            int[] triangles = new int[frameTriangles.Length * _capacity];
            for (int unit = 0; unit < _capacity; unit++)
            {
                int offset = unit * _verticesPerUnit;
                int start = unit * frameTriangles.Length;
                for (int t = 0; t < frameTriangles.Length; t++)
                {
                    triangles[start + t] = frameTriangles[t] + offset;
                }
            }

            _vertices = new Vector3[_capacity * _verticesPerUnit];
            _normals = new Vector3[_vertices.Length];
            _mesh = new Mesh();
            _mesh.name = name + " (crowd)";
            _mesh.MarkDynamic();
            _mesh.vertices = _vertices;
            _mesh.normals = _normals;
            _mesh.triangles = triangles;
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }

        private static void TurnHalfCircle(Vector3[] points)
        {
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = new Vector3(-points[i].x, points[i].y, -points[i].z);
            }
        }

        public void Clear()
        {
            if (_mesh == null)
            {
                Initialise();
            }
            _count = 0;
        }

        /// <summary>Adds one unit at a world position (the renderer's transform stays at the origin).</summary>
        public void Add(float x, float y, float z, float scale, int frame)
        {
            if (_count >= _capacity)
            {
                return;
            }
            Vector3[] source = _frameVertices[frame];
            Vector3[] sourceNormals = _frameNormals[frame];
            int start = _count * _verticesPerUnit;
            for (int i = 0; i < _verticesPerUnit; i++)
            {
                Vector3 v = source[i];
                _vertices[start + i] = new Vector3(x + v.x * scale, y + v.y * scale, z + v.z * scale);
                _normals[start + i] = sourceNormals[i];
            }
            _count++;
        }

        public void Flush()
        {
            // Units that left since the last frame collapse to one point: their triangles draw nothing.
            int end = _drawnLastFlush * _verticesPerUnit;
            for (int i = _count * _verticesPerUnit; i < end; i++)
            {
                _vertices[i] = Vector3.zero;
            }
            _drawnLastFlush = _count;
            _mesh.vertices = _vertices;
            _mesh.normals = _normals;
        }
    }
}
