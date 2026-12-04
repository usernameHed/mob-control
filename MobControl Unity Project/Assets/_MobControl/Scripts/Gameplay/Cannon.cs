using UnityEngine;

namespace MobControl.Gameplay
{
    /// <summary>
    /// The player's cannon: it slides along its rail with the finger (a drag, one for one in world units, from where
    /// the touch started, so it never jumps under the finger) and fires while the screen is held. Kicks on each shot,
    /// turns gold while the champion is ready, shakes when an enemy gets through.
    /// </summary>
    public sealed class Cannon : MonoBehaviour
    {
        [SerializeField] private Camera _camera = null;
        [SerializeField] private Renderer[] _body = new Renderer[0];
        [SerializeField] private Color _bodyColor = new Color(0.16f, 0.45f, 1f);
        [SerializeField] private Color _chargedColor = new Color(1f, 0.78f, 0.15f);

        public float LaneHalfWidth = 4.2f;
        public float X;
        public bool Held;
        public bool Charged;
        public bool TouchedOnce;
        // where a shot appears, in front of the barrel
        public const float MUZZLE_Z = 1.1f;

        // a test can play instead of a finger (the editor dry run)
        public static bool AutoHold;
        public static float AutoX;

        private float _worldPerPixel;
        private float _dragStartFinger;
        private float _dragStartX;
        private float _kick;
        private float _shake;
        private float _gold;
        private Material _material;
        private int _baseColorId;

        private void Awake()
        {
            // one material for the whole cannon, so its colour can turn gold
            _material = new Material(_body[0].sharedMaterial);
            for (int i = 0; i < _body.Length; i++)
            {
                _body[i].sharedMaterial = _material;
            }
            _baseColorId = Shader.PropertyToID("_BaseColor");
            _material.SetColor(_baseColorId, _bodyColor);
        }

        private void Start()
        {
            // the camera does not roll, so a screen pixel is a fixed width on the rail
            Vector3 left = _camera.WorldToScreenPoint(new Vector3(-1f, 0f, 0f));
            Vector3 right = _camera.WorldToScreenPoint(new Vector3(1f, 0f, 0f));
            _worldPerPixel = 2f / Mathf.Max(1f, right.x - left.x);
        }

        /// <summary>Reads the finger; true while it holds.</summary>
        public bool UpdateInput()
        {
            bool down = Input.GetMouseButton(0) || AutoHold;
            if (AutoHold)
            {
                X = Mathf.Clamp(AutoX, -LaneHalfWidth, LaneHalfWidth);
                Held = true;
                TouchedOnce = true;
                return (true);
            }
            if (down && !Held)
            {
                _dragStartFinger = Input.mousePosition.x;
                _dragStartX = X;
                TouchedOnce = true;
            }
            if (down)
            {
                float target = _dragStartX + (Input.mousePosition.x - _dragStartFinger) * _worldPerPixel;
                X = Mathf.Clamp(target, -LaneHalfWidth, LaneHalfWidth);
            }
            Held = down;
            return (down);
        }

        public void Kick()
        {
            _kick = 1f;
        }

        public void Shake()
        {
            _shake = 1f;
        }

        public void Tick(float dt)
        {
            _kick = Mathf.Max(0f, _kick - dt * 9f);
            _shake = Mathf.Max(0f, _shake - dt * 2.5f);
            float gold = Charged ? 1f : 0f;
            _gold = Mathf.MoveTowards(_gold, gold, dt * 5f);

            float wobble = Mathf.Sin(Time.time * 40f) * _shake * 0.25f;
            transform.position = new Vector3(X + wobble, 0f, 0f);
            // a squash on each shot: shorter and wider, back in a tenth of a second
            float k = _kick * _kick;
            transform.localScale = new Vector3(1f + 0.10f * k, 1f - 0.08f * k, 1f - 0.06f * k);
            if (_gold > 0f || Charged)
            {
                Color colour = Color.Lerp(_bodyColor, _chargedColor, _gold);
                // the ready cannon throbs
                if (Charged)
                {
                    colour = Color.Lerp(colour, Color.white, 0.15f + 0.15f * Mathf.Sin(Time.time * 10f));
                }
                _material.SetColor(_baseColorId, colour);
            }
        }
    }
}
