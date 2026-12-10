using MobControl.Crowd;
using UnityEngine;

namespace MobControl.Gameplay
{
    /// <summary>
    /// A gate pad on the lane. Its numbers go to the simulation as a GateDef; the pad itself slides when it has an
    /// amplitude, flashes and pops when soldiers go through. The HUD draws its label ("x2") over LabelPoint.
    /// </summary>
    public sealed class Gate : MonoBehaviour
    {
        public int Multiply = 2;
        public int Add = 0;
        public float HalfWidth = 1.3f;
        // a sliding gate: how far from its start, and how many times a second it goes back and forth
        public float MoveAmplitude = 0f;
        public float MoveSpeed = 0.5f;

        [SerializeField] private Renderer _top = null;
        [SerializeField] private Color _topColor = new Color(0.32f, 0.72f, 1f);
        // the number printed on the gate (soldiers pass in front of it); only right while the gate keeps the value it
        // was built with: a value changed in the Playground falls back to the HUD's label
        [SerializeField] private Renderer _number = null;
        [SerializeField] private string _numberLabel = "";

        public bool HasNumber { get; private set; }

        public GateDef Def;
        // 1 right after a crossing, back to 0 in a third of a second: the HUD pops the label with it
        public float Punch;
        public string Label;

        private float _baseX;
        private float _time;
        private Material _material;
        private int _baseColorId;

        // how far from the gate's centre its picture's posts stand: the picture's width (GameSceneBuilder.Pad: the
        // gameplay span plus 0.3 m, 12% narrower, the x10 2% wider), half of it
        public float PostOffset
        {
            get { return ((HalfWidth * 2f + 0.3f) * (Multiply == 10 ? 1.02f : 0.88f) * 0.5f); }
        }

        public Vector3 LabelPoint
        {
            // the middle of the gate's picture, a billboard facing the camera (GameSceneBuilder.Pad)
            get { return (transform.position + Quaternion.Euler(53f, 0f, 0f) * Vector3.up * 0.5f); }
        }

        public void Init(int index)
        {
            _baseX = transform.position.x;
            Def = new GateDef(index, _baseX, transform.position.z, HalfWidth, Multiply, Add);
            Label = Multiply > 1 ? "x" + Multiply : "+" + Add;
            HasNumber = _number != null && Label == _numberLabel;
            if (_number != null)
            {
                _number.enabled = HasNumber;
            }
            _material = new Material(_top.sharedMaterial);
            _top.sharedMaterial = _material;
            _baseColorId = Shader.PropertyToID("_BaseColor");
            _material.SetColor(_baseColorId, _topColor);
            // a sliding gate starts anywhere in its sweep
            _time = Random.value * 10f;
        }

        public void Passed()
        {
            Punch = 1f;
        }

        public void Tick(float dt)
        {
            if (MoveAmplitude > 0f)
            {
                _time += dt;
                float x = _baseX + Mathf.Sin(_time * MoveSpeed * 6.2831853f) * MoveAmplitude;
                transform.position = new Vector3(x, transform.position.y, transform.position.z);
                Def.X = x;
            }
            if (Punch > 0f)
            {
                Punch = Mathf.Max(0f, Punch - dt * 3f);
                float p = Punch * Punch;
                transform.localScale = new Vector3(1f + 0.06f * p, 1f, 1f + 0.10f * p);
                // the panel lights up: past white the colour multiplies the picture up
                _material.SetColor(_baseColorId, Color.Lerp(_topColor, new Color(1.5f, 1.5f, 1.5f, 1f), p));
            }
        }
    }
}
