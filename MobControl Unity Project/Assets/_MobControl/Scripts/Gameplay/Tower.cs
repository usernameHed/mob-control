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
        private float _idle;
        private Vector3 _baseScale;
        private Vector3 _basePosition;
        private Material[] _materials;
        private Color[] _baseColors;
        private int _baseColorId;

        /// <summary>Where its engine puffs exhaust, behind it (world).</summary>
        public Vector3 Chimney
        {
            get { return (transform.position + new Vector3(0f, 2.9f * transform.localScale.y, 1.3f)); }
        }

        public Vector3 LabelPoint
        {
            // on the tower's front, as the game's plate
            get { return (_basePosition + new Vector3(0f, 1.6f, -1.3f)); }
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
                // squashes, swells white, then pops: gone in half a second
                _collapse += dt;
                float t = _collapse;
                Vector3 scale;
                if (t < 0.12f)
                {
                    float k = t / 0.12f;
                    scale = new Vector3(1f + 0.18f * k, 1f - 0.25f * k, 1f + 0.18f * k);
                }
                else if (t < 0.32f)
                {
                    float k = (t - 0.12f) / 0.2f;
                    scale = new Vector3(1.18f - 0.08f * k, 0.75f + 0.55f * k, 1.18f - 0.08f * k);
                }
                else
                {
                    float k = Mathf.Clamp01((t - 0.32f) / 0.16f);
                    scale = new Vector3(1.1f, 1.3f, 1.1f) * (1f - k * k);
                }
                transform.localScale = Vector3.Scale(_baseScale, scale);
                transform.rotation = Quaternion.Euler(0f, 90f * Mathf.Clamp01((t - 0.12f) / 0.36f), 0f);
                float white = Mathf.Clamp01((t - 0.08f) / 0.2f);
                for (int i = 0; i < _materials.Length; i++)
                {
                    _materials[i].SetColor(_baseColorId, Color.Lerp(_baseColors[i], new Color(2f, 2f, 2f), white));
                }
                if (t >= 0.48f)
                {
                    gameObject.SetActive(false);
                }
                return;
            }
            // alive at rest: it breathes, and bobs a little as if the engine inside were running
            _idle += dt;
            float breathe = Mathf.Sin(_idle * 2.4f) * 0.012f;
            float bob = Mathf.Abs(Mathf.Sin(_idle * 4.8f)) * 0.03f;
            transform.position = _basePosition + new Vector3(0f, bob, 0f);
            transform.localScale = new Vector3(_baseScale.x * (1f - breathe), _baseScale.y * (1f + breathe * 2f), _baseScale.z * (1f - breathe));
            if (_punch > 0f)
            {
                _punch = Mathf.Max(0f, _punch - dt * 4f);
                float p = _punch * _punch;
                transform.localScale = new Vector3(_baseScale.x * (1f + 0.12f * p), _baseScale.y * (1f - 0.10f * p), _baseScale.z * (1f + 0.12f * p));
                // and shakes, as the game's tower does under fire
                transform.position += new Vector3(Mathf.Sin(_idle * 70f) * 0.09f * p, 0f, Mathf.Sin(_idle * 53f) * 0.05f * p);
                for (int i = 0; i < _materials.Length; i++)
                {
                    // flashes white on each blow, as the game's tower
                    _materials[i].SetColor(_baseColorId, Color.Lerp(_baseColors[i], new Color(1.6f, 1.6f, 1.6f), p * 0.55f));
                }
            }
        }
    }
}
