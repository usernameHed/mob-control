using UnityEngine;

namespace MobControl.Gameplay
{
    /// <summary>
    /// The enemy tower: hit points shown by the HUD, a punch and a red flash per hit, a collapse when they run out.
    /// </summary>
    public sealed class Tower : MonoBehaviour
    {
        [SerializeField] private Renderer[] _body = new Renderer[0];

        public int Hp;
        public int MaxHp;
        public bool Collapsed;

        private float _punch;
        private float _collapse = -1f;
        private Vector3 _baseScale;
        private Vector3 _basePosition;
        private Material[] _materials;
        private Color[] _baseColors;
        private int _baseColorId;

        public Vector3 LabelPoint
        {
            // on the tower's front, as the game's plate
            get { return (_basePosition + new Vector3(0f, 1.5f, -1.5f)); }
        }

        public void Init(int hp)
        {
            Hp = hp;
            MaxHp = hp;
            _baseScale = transform.localScale;
            _basePosition = transform.position;
            _baseColorId = Shader.PropertyToID("_BaseColor");
            _materials = new Material[_body.Length];
            _baseColors = new Color[_body.Length];
            for (int i = 0; i < _body.Length; i++)
            {
                _materials[i] = new Material(_body[i].sharedMaterial);
                _body[i].sharedMaterial = _materials[i];
                _baseColors[i] = _materials[i].GetColor(_baseColorId);
            }
        }

        /// <summary>Takes a hit; true when this one brought it down.</summary>
        public bool Hit(int amount)
        {
            if (Collapsed || Hp <= 0)
            {
                return (false);
            }
            Hp -= amount;
            _punch = 1f;
            if (Hp <= 0)
            {
                Hp = 0;
                Collapsed = true;
                _collapse = 0f;
                return (true);
            }
            return (false);
        }

        public void Tick(float dt)
        {
            if (_collapse >= 0f)
            {
                // tips forward and sinks into the sand, then gone
                _collapse += dt;
                float t = Mathf.Clamp01(_collapse / 0.9f);
                float e = t * t;
                transform.rotation = Quaternion.Euler(-70f * e, 0f, 8f * Mathf.Sin(t * 12f) * (1f - t));
                transform.position = _basePosition + new Vector3(0f, -2.2f * e, 0f);
                transform.localScale = _baseScale * (1f - 0.3f * e);
                if (t >= 1f)
                {
                    gameObject.SetActive(false);
                }
                return;
            }
            if (_punch > 0f)
            {
                _punch = Mathf.Max(0f, _punch - dt * 4f);
                float p = _punch * _punch;
                transform.localScale = new Vector3(_baseScale.x * (1f + 0.12f * p), _baseScale.y * (1f - 0.10f * p), _baseScale.z * (1f + 0.12f * p));
                for (int i = 0; i < _materials.Length; i++)
                {
                    // flashes white on each blow, as the game's tower
                    _materials[i].SetColor(_baseColorId, Color.Lerp(_baseColors[i], new Color(1.6f, 1.6f, 1.6f), p * 0.55f));
                }
            }
        }
    }
}
