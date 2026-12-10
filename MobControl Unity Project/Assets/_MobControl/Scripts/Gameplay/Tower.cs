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
        // the top (eyes, drum, dome): turns toward its target and kicks back when it fires
        [SerializeField] private Transform _turret = null;
        private float _turretYaw;
        private float _aimYaw;
        private float _turretKick;
        // the two barrels take turns, as the game's twin gun
        private float _barrel = 1f;
        // a champion's blow: an anime hit, strobing white, a hard squash and a big shake (Smash), counts down from 1
        private float _smash;
        // a wave's throw: winding up (anticipation) for _windupLength, then the launch spring (_launch counts down)
        private float _windup = -1f;
        private float _windupLength;
        private float _launch;
        private float _launchStrength;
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

        /// <summary>The foot of its front, where its soldiers come out (world, on the ground).</summary>
        public Vector3 Mouth
        {
            get { return (new Vector3(_basePosition.x, 0f, _basePosition.z - 1.5f)); }
        }

        /// <summary>Starts the anticipation of a wave: it crouches and trembles for `seconds`, then Launch.</summary>
        public void WindUp(float seconds)
        {
            _windup = 0f;
            _windupLength = Mathf.Max(0.05f, seconds);
        }

        /// <summary>The throw: a snap up, then a wobble back to rest.</summary>
        public void Launch()
        {
            _windup = -1f;
            _launch = 1f;
            _launchStrength = 1f;
        }

        /// <summary>A small throw, for a few soldiers spat out.</summary>
        public void Kick()
        {
            if (_launch < 0.3f)
            {
                _launch = 1f;
                _launchStrength = 0.3f;
            }
        }

        public Vector3 LabelPoint
        {
            // the centre of the black sign on its front (GameModels.BuildTower), so the HP reads as printed on it and
            // rides along when it bobs or squashes
            get { return (transform.TransformPoint(new Vector3(0f, SIGN_Y, SIGN_Z))); }
        }

        /// <summary>The sign's top edge (world), for the HUD to size the HP text to it.</summary>
        public Vector3 SignTop
        {
            get { return (transform.TransformPoint(new Vector3(0f, SIGN_Y + SIGN_HALF_HEIGHT, SIGN_Z))); }
        }

        // where GameModels.BuildTower puts the black sign (local)
        private const float SIGN_Y = 1.6f;
        private const float SIGN_Z = -1.09f;
        private const float SIGN_HALF_HEIGHT = 0.3f;
        private static readonly int s_fresnelId = Shader.PropertyToID("_Fresnel");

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
        /// <summary>Turns the turret toward a point on the lane (it faces -z, the player, at rest).</summary>
        public void AimAt(float x, float z)
        {
            _aimYaw = Mathf.Atan2(-(x - transform.position.x), -(z - transform.position.z)) * Mathf.Rad2Deg;
        }

        public bool Aimed
        {
            get { return (Mathf.Abs(Mathf.DeltaAngle(_turretYaw, _aimYaw)) < 8f); }
        }

        /// <summary>Where its shots leave: between the eyes, at the front of the turret (world).</summary>
        public Vector3 Muzzle
        {
            get
            {
                // the bore of the barrel whose turn it is (GameModels.BuildTower)
                Vector3 local = new Vector3(_barrel * 0.37f * _baseScale.x, 2.6f * _baseScale.y, -1.5f * _baseScale.z);
                return (_basePosition + Quaternion.Euler(0f, _turretYaw, 0f) * local);
            }
        }

        public void Fired()
        {
            _turretKick = 1f;
            _barrel = -_barrel;
        }

        /// <summary>A heavy blow (a champion): strobes white three times, squashes hard, shakes, hops.</summary>
        public void Smash()
        {
            _smash = 1f;
        }

        public bool Hit(int amount)
        {
            if (Collapsed || Hp <= 0)
            {
                return (false);
            }
            Hp -= amount;
            // under a stream of hits it blinks rather than staying white: a new punch only once the last has faded
            if (_punch < 0.35f)
            {
                _punch = 1f;
            }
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
            if (_turret != null)
            {
                _turretYaw = Mathf.MoveTowardsAngle(_turretYaw, _aimYaw, 420f * dt);
                _turretKick = Mathf.Max(0f, _turretKick - dt * 5f);
                // fired: it jerks back along its aim and twists toward the barrel that fired, then settles
                float kick = _turretKick * _turretKick;
                Vector3 back = Quaternion.Euler(0f, _turretYaw, 0f) * new Vector3(0f, 0.04f * kick, 0.32f * kick);
                _turret.localRotation = Quaternion.Euler(0f, _turretYaw - _barrel * 7f * kick, 0f);
                _turret.localPosition = back;
            }
            if (_collapse >= 0f)
            {
                // the game's fall: it squashes flat and trembles as it turns white, stretches up all white, then pops,
                // gone just after the explosion starts (Game bursts it at 0.36 s)
                _collapse += dt;
                float t = _collapse;
                Vector3 scale;
                Vector3 shake = Vector3.zero;
                if (t < 0.14f)
                {
                    float k = t / 0.14f;
                    float ease = k * (2f - k);
                    scale = new Vector3(1f + 0.2f * ease, 1f - 0.3f * ease, 1f + 0.2f * ease);
                    shake = new Vector3(Mathf.Sin(t * 90f) * 0.1f, 0f, Mathf.Sin(t * 70f) * 0.05f);
                }
                else if (t < 0.34f)
                {
                    float k = (t - 0.14f) / 0.2f;
                    float ease = k * k * (3f - 2f * k);
                    scale = new Vector3(1.2f - 0.12f * ease, 0.7f + 0.55f * ease, 1.2f - 0.12f * ease);
                    shake = new Vector3(Mathf.Sin(t * 90f) * 0.06f * (1f - k), 0f, 0f);
                }
                else
                {
                    // a last swell, then nothing: the explosion takes its place
                    float k = Mathf.Clamp01((t - 0.34f) / 0.08f);
                    scale = new Vector3(1.08f, 1.25f, 1.08f) * (1f + 0.25f * k) * (1f - k * k * k);
                }
                transform.localScale = Vector3.Scale(_baseScale, scale);
                transform.position = _basePosition + shake;
                // the colour multiplies the palette: only a large factor saturates red to white, a small one gives pink
                float white = Mathf.Clamp01(t / 0.16f);
                for (int i = 0; i < _materials.Length; i++)
                {
                    _materials[i].SetColor(_baseColorId, Color.Lerp(_baseColors[i], new Color(10f, 10f, 10f), white));
                }
                if (t >= 0.42f)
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
            float squash = 0f;
            float warm = 0f;
            if (_windup >= 0f)
            {
                // anticipation: crouch ever lower and wider, trembling harder, warming up red
                _windup += dt;
                float k = Mathf.Clamp01(_windup / _windupLength);
                float ease = k * k * (3f - 2f * k);
                squash = -0.2f * ease;
                warm = ease;
                transform.position += new Vector3(Mathf.Sin(_idle * 80f) * 0.06f * ease, 0f, 0f);
            }
            else if (_launch > 0f)
            {
                // the throw: a snap to tall in a few frames, then a damped wobble back (follow-through)
                _launch = Mathf.Max(0f, _launch - dt * 2.2f);
                float age = (1f - _launch) / 2.2f;
                float snap = Mathf.Clamp01(age / 0.05f);
                float wobble = Mathf.Exp(-age * 9f) * Mathf.Cos(age * 30f);
                squash = (age < 0.05f ? Mathf.Lerp(-0.2f, 0.28f, snap) : 0.28f * wobble) * _launchStrength;
                warm = Mathf.Exp(-age * 12f) * _launchStrength;
            }
            if (squash != 0f)
            {
                // volume kept: taller is thinner
                transform.localScale = Vector3.Scale(transform.localScale, new Vector3(1f - squash * 0.5f, 1f + squash, 1f - squash * 0.5f));
            }
            if (_punch <= 0f && _materials != null)
            {
                for (int i = 0; i < _materials.Length; i++)
                {
                    _materials[i].SetColor(_baseColorId, Color.Lerp(_baseColors[i], new Color(1.5f, 0.55f, 0.45f), warm * 0.45f));
                    _materials[i].SetFloat(s_fresnelId, 0f);
                }
            }
            if (_punch > 0f)
            {
                _punch = Mathf.Max(0f, _punch - dt * 5f);
                float p = _punch * _punch;
                // the game's hit flash is a short blink that keeps the colours readable: brighter, with a white rim
                float flash = Mathf.Clamp01((_punch - 0.6f) / 0.25f);
                transform.localScale = new Vector3(_baseScale.x * (1f + 0.12f * p), _baseScale.y * (1f - 0.10f * p), _baseScale.z * (1f + 0.12f * p));
                // and shakes, as the game's tower does under fire
                transform.position += new Vector3(Mathf.Sin(_idle * 70f) * 0.09f * p, 0f, Mathf.Sin(_idle * 53f) * 0.05f * p);
                for (int i = 0; i < _materials.Length; i++)
                {
                    // a light flash (a champion's Smash is the one that turns it all white)
                    _materials[i].SetColor(_baseColorId, Color.Lerp(_baseColors[i], new Color(2f, 2f, 2f), flash * 0.45f));
                    _materials[i].SetFloat(s_fresnelId, flash * 1.6f);
                }
            }
            if (_smash > 0f && _collapse < 0f)
            {
                _smash = Mathf.Max(0f, _smash - dt / 0.4f);
                float age = (1f - _smash) * 0.4f;
                // white on, off, on, off, on: 50 ms each, the anime hit blink
                bool white = age < 0.25f && ((int)(age / 0.05f) % 2) == 0;
                // squashed flat at once, then springing back past its height
                float flatten = Mathf.Exp(-age * 9f) * Mathf.Cos(age * 26f) * 0.28f;
                transform.localScale = new Vector3(_baseScale.x * (1f + flatten * 0.6f), _baseScale.y * (1f - flatten), _baseScale.z * (1f + flatten * 0.6f));
                float shake = _smash * _smash * 0.22f;
                transform.position += new Vector3(Mathf.Sin(_idle * 90f) * shake, Mathf.Max(0f, -flatten) * 0.6f, Mathf.Sin(_idle * 71f) * shake * 0.5f);
                for (int i = 0; i < _materials.Length; i++)
                {
                    _materials[i].SetColor(_baseColorId, white ? new Color(8f, 8f, 8f) : _baseColors[i]);
                }
            }
        }
    }
}
