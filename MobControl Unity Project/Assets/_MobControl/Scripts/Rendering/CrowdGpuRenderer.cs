using UnityEngine;

namespace MobControl.Rendering
{
    /// <summary>
    /// Draws a team of soldiers with the MobControl/Crowd shader: the soldiers' geometry is built once, in batches of
    /// 128, and never touched again. Each frame only one Vector4 per soldier goes to the GPU (x, z, run phase, size),
    /// so the JavaScript cost is a few hundred small writes instead of rewriting every vertex.
    /// Same use as CrowdRenderer: Clear, Add per unit, Flush.
    /// </summary>
    public sealed class CrowdGpuRenderer : MonoBehaviour
    {
        // Must match the _Units array size in Crowd.shader.
        private const int BATCH = 128;
        private const float TWO_PI = 6.2831853f;

        [SerializeField] private Mesh _soldier = null;
        [SerializeField] private Material _material = null;
        [SerializeField] private bool _facingCamera = false;
        [SerializeField] private int _capacity = 512;

        private Material[] _batchMaterials;
        private MeshRenderer[] _batchRenderers;
        private Vector4[][] _units;
        private int _count;
        private int _drawnLastFlush;
        private int _unitsId;

        public int Capacity { get { return (_capacity); } }

        private void Awake()
        {
            _unitsId = Shader.PropertyToID("_Units");
            int batches = (_capacity + BATCH - 1) / BATCH;
            _capacity = batches * BATCH;
            Mesh batchMesh = BuildBatchMesh();

            _batchMaterials = new Material[batches];
            _batchRenderers = new MeshRenderer[batches];
            _units = new Vector4[batches][];
            for (int b = 0; b < batches; b++)
            {
                GameObject child = new GameObject(name + " batch " + b);
                child.transform.SetParent(transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = batchMesh;
                // Each batch needs its own copy of the material: the soldier positions are material values.
                Material material = new Material(_material);
                material.SetFloat("_Facing", _facingCamera ? -1f : 1f);
                _units[b] = new Vector4[BATCH];
                material.SetVectorArray(_unitsId, _units[b]);
                MeshRenderer batchRenderer = child.AddComponent<MeshRenderer>();
                batchRenderer.sharedMaterial = material;
                batchRenderer.enabled = false;
                _batchMaterials[b] = material;
                _batchRenderers[b] = batchRenderer;
            }
        }

        /// <summary>128 copies of the rest pose, each tagged with its index in the batch.</summary>
        private Mesh BuildBatchMesh()
        {
            Vector3[] vertices = _soldier.vertices;
            Vector3[] normals = _soldier.normals;
            Vector2[] swing = _soldier.uv;
            Vector2[] joints = _soldier.uv2;
            int[] triangles = _soldier.triangles;
            int perUnit = vertices.Length;

            Vector3[] allVertices = new Vector3[perUnit * BATCH];
            Vector3[] allNormals = new Vector3[allVertices.Length];
            Vector2[] allSwing = new Vector2[allVertices.Length];
            Vector2[] allJoints = new Vector2[allVertices.Length];
            int[] allTriangles = new int[triangles.Length * BATCH];
            for (int unit = 0; unit < BATCH; unit++)
            {
                int offset = unit * perUnit;
                for (int i = 0; i < perUnit; i++)
                {
                    allVertices[offset + i] = vertices[i];
                    allNormals[offset + i] = normals[i];
                    allSwing[offset + i] = new Vector2(swing[i].x, unit);
                    allJoints[offset + i] = joints[i];
                }
                int start = unit * triangles.Length;
                for (int t = 0; t < triangles.Length; t++)
                {
                    allTriangles[start + t] = triangles[t] + offset;
                }
            }

            Mesh mesh = new Mesh();
            mesh.name = "Crowd batch (" + BATCH + " soldiers)";
            mesh.vertices = allVertices;
            mesh.normals = allNormals;
            mesh.uv = allSwing;
            mesh.uv2 = allJoints;
            mesh.triangles = allTriangles;
            // The shader moves soldiers anywhere on the lane: bounds over the whole lane so the batch is never culled.
            mesh.bounds = new Bounds(new Vector3(0f, 2f, 20f), new Vector3(40f, 10f, 60f));
            return (mesh);
        }

        public void Clear()
        {
            _count = 0;
        }

        /// <summary>Adds one soldier. cycle: where it is in its run, 0 to 1 is one stride of both legs.</summary>
        public void Add(float x, float z, float scale, float cycle)
        {
            if (_count >= _capacity)
            {
                return;
            }
            _units[_count / BATCH][_count % BATCH] = new Vector4(x, z, cycle * TWO_PI, scale);
            _count++;
        }

        public void Flush()
        {
            // Soldiers that left since the last frame get size 0: their triangles collapse to a point.
            for (int i = _count; i < _drawnLastFlush; i++)
            {
                _units[i / BATCH][i % BATCH] = Vector4.zero;
            }
            int used = Mathf.Max(_count, _drawnLastFlush);
            _drawnLastFlush = _count;

            for (int b = 0; b < _batchMaterials.Length; b++)
            {
                if (b * BATCH < used)
                {
                    _batchMaterials[b].SetVectorArray(_unitsId, _units[b]);
                }
                // an empty batch is not drawn at all
                _batchRenderers[b].enabled = b * BATCH < _count;
            }
        }
    }
}
