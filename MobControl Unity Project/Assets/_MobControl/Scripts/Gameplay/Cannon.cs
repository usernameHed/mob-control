using UnityEngine;

namespace MobControl.Gameplay
{
    /// <summary>
    /// The player's cannon: the finger's x on the screen is where it must go on its rail (a slider, not a joystick:
    /// a tap anywhere sends it there, it rolls over with its own smoothing), and it fires while the screen is held. Kicks on each shot,
    /// turns gold while the champion is ready, shakes when an enemy gets through.
    /// </summary>
    public sealed class Cannon : MonoBehaviour
    {
        [SerializeField] private Camera _camera = null;
        [SerializeField] private Renderer[] _body = new Renderer[0];
        // the texture is already blue: white keeps it as drawn
        [SerializeField] private Color _bodyColor = Color.white;
        [SerializeField] private Texture _goldTexture = null;
        [SerializeField] private Renderer _glow = null;
        // the gold streaks shooting out round the charged cannon
        [SerializeField] private MobControl.Rendering.ChargeSparks _sparks = null;
        // spun round their axle (local z) as the cannon rolls along the rail
        [SerializeField] private Transform[] _wheels = new Transform[0];
        // the chassis and wheels together: HullYaw turns this, the barrel keeps facing up the lane
        [SerializeField] private Transform _hull = null;

        // metres a second along the rail, this frame (the game puffs smoke from the wheels when it is fast)
        public float Speed;

        public float LaneHalfWidth = 4.2f;
        public float X;
        public bool Held;
        public bool Charged;
        public bool TouchedOnce;
        // how far along the lane it has driven (the level intro, the drive to the next level): added to its depth
        public float DriveZ;
        // the hull's turn (degrees): 0 on the rail (wheels roll sideways), 90 driving along the lane, as the game's tank
        public float HullYaw;
        // half the wheel spacing, metres: x across the axles, y front to back
        public Vector2 WheelHalf;
        // the middle of the wheels from the cannon's pivot, on the hull's own axes (scaled)
        private Vector3 _wheelMid;
        private float _lastDriveZ;
        // where a shot appears, in front of the barrel
        public const float MUZZLE_Z = 1.6f;
        // the barrel mesh: the shots and the flash follow it when it is moved in the scene (Ugo moved it, 2026-12-10)
        [SerializeField] private Transform _barrel = null;

        /// <summary>Where the soldiers come out: the barrel's mouth, in world z.</summary>
        public float MuzzleZ
        {
            get { return (MUZZLE_Z + (_barrel != null ? _barrel.localPosition.z * transform.localScale.z : 0f)); }
        }

        // a test can play instead of a finger (the editor dry run)
        public static bool AutoHold;
        public static float AutoX;

        // the finger's x is read as a position on the rail: the cannon rolls there at this rate (per second)
        private const float FOLLOW = 16f;
        private float _worldPerPixel;
        private float _screenCentreX;
        private float _target;
        // a touch that began on a HUD button (sound) is not a shot: ignored until the finger lifts
        public bool IgnoreUntilRelease;
        private float _kick;
        private float _lean;
        private float _wheelTurn;
        private float _pitch;
        // the body on its springs (degrees, degrees per second): it rocks back on a shot, dips when braking, lifts when
        // pulling away, leans through the hull's turn, then settles with a small bounce (Ugo, 2026-12-10)
        private float _rockPitch;
        private float _rockPitchSpeed;
        private float _rockRoll;
        private float _rockRollSpeed;
        // the top (barrel and body) dragged round by the hull's turn, then swinging back to face up the lane
        private float _rockYaw;
        private float _rockYawSpeed;
        private float _forwardSpeed;
        private float _lastHullYaw;
        private float _lastX;
        private Vector3 _baseScale;
        private float _shake;
        private Material _material;
        private int _baseColorId;
        private int _baseMapId;
        private Texture _blueTexture;
        private bool _isGold;
        private float _flash;
        private Material _glowMaterial;
        private Color _glowColor;

        private void Awake()
        {
            // one material for the whole cannon, so its colour can turn gold
            _material = new Material(_body[0].sharedMaterial);
            for (int i = 0; i < _body.Length; i++)
            {
                _body[i].sharedMaterial = _material;
            }
            _baseScale = transform.localScale;
            // the wheels' spread, measured once on the hull's own axes (it may start turned for the intro drive): half
            // the distance between the axles, not the farthest wheel (the hubs sit off the pivot: the dust rows and the
            // tyre tracks must follow the wheels, not the pivot)
            Vector3 low = Vector3.positiveInfinity;
            Vector3 high = Vector3.negativeInfinity;
            for (int i = 0; i < _wheels.Length; i++)
            {
                Vector3 p = Vector3.Scale(_wheels[i].localPosition, _baseScale);
                low = Vector3.Min(low, p);
                high = Vector3.Max(high, p);
                _wheelMid += p / _wheels.Length;
            }
            WheelHalf = new Vector2((high.x - low.x) * 0.5f, (high.z - low.z) * 0.5f);
            if (_hull != null)
            {
                _wheelMid += Vector3.Scale(_hull.localPosition, _baseScale);
            }
            _wheelMid.y = 0f;
            _target = X;
            _baseColorId = Shader.PropertyToID("_BaseColor");
            _baseMapId = Shader.PropertyToID("_BaseMap");
            _blueTexture = _material.GetTexture(_baseMapId);
            _material.SetColor(_baseColorId, _bodyColor);
            if (_glow != null)
            {
                _glowMaterial = new Material(_glow.sharedMaterial);
                _glow.sharedMaterial = _glowMaterial;
                _glowColor = _glowMaterial.GetColor(_baseColorId);
                _glow.gameObject.SetActive(false);
            }
            if (_sparks != null)
            {
                _sparks.gameObject.SetActive(false);
            }
        }

        private void Start()
        {
            // the camera does not roll, so a screen pixel is a fixed width on the rail
            Vector3 left = _camera.WorldToScreenPoint(new Vector3(-1f, 0f, 0f));
            Vector3 right = _camera.WorldToScreenPoint(new Vector3(1f, 0f, 0f));
            _worldPerPixel = 2f / Mathf.Max(1f, right.x - left.x);
            _screenCentreX = (left.x + right.x) * 0.5f;
        }

        /// <summary>Reads the finger; true while it holds. The cannon rolls toward the finger's x.</summary>
        public bool UpdateInput(float dt)
        {
            bool down = Input.GetMouseButton(0) || AutoHold;
            if (IgnoreUntilRelease)
            {
                IgnoreUntilRelease = down;
                down = false;
            }
            if (AutoHold)
            {
                _target = AutoX;
                TouchedOnce = true;
            }
            else if (down)
            {
                _target = (Input.mousePosition.x - _screenCentreX) * _worldPerPixel;
                TouchedOnce = true;
            }
            _target = Mathf.Clamp(_target, -LaneHalfWidth, LaneHalfWidth);
            X = Mathf.Lerp(X, _target, 1f - Mathf.Exp(-dt * FOLLOW));
            Held = down;
            return (down);
        }

        public void Kick()
        {
            _kick = 1f;
            // the recoil lifts the barrel's nose, the springs bring it back down
            _rockPitchSpeed -= 110f;
        }

        /// <summary>
        /// Where the two tyre tracks are laid (world, on the ground): either side of the wheels, left and right while the
        /// hull drives along the lane, front and back while it rolls across on the rail. Taken from where the cannon
        /// travels, not from the wheels: the lean into a drag and the shot's recoil would swing the strips (Ugo, 2026-12-10).
        /// </summary>
        public void TrackPoints(out Vector3 first, out Vector3 second)
        {
            Quaternion yaw = Quaternion.Euler(0f, HullYaw, 0f);
            Vector3 centre = new Vector3(X, 0f, DriveZ) + yaw * _wheelMid;
            Vector3 side = yaw * new Vector3(0f, 0f, WheelHalf.y);
            first = centre - side;
            second = centre + side;
        }

        /// <summary>
        /// The body on its springs: braking dips the nose, pulling away lifts it, the hull's turn leans it; each spring
        /// is a little under-damped so it overshoots once before it settles, as a heavy toy on soft wheels.
        /// </summary>
        private void Rock(float dt, float forward)
        {
            if (dt <= 0f)
            {
                return;
            }
            dt = Mathf.Min(dt, 0.05f);
            // a jump (placed for the intro, a level change) is not a drive or a turn
            if (Mathf.Abs(forward) > 80f)
            {
                forward = _forwardSpeed;
            }
            if (Mathf.Abs(HullYaw - _lastHullYaw) > 30f)
            {
                _lastHullYaw = HullYaw;
            }
            // the drive's acceleration, smoothed: one frame's difference is too jumpy to lean on
            float smoothed = Mathf.Lerp(_forwardSpeed, forward, 1f - Mathf.Exp(-dt * 20f));
            float accel = (smoothed - _forwardSpeed) / dt;
            _forwardSpeed = smoothed;
            float yawRate = (HullYaw - _lastHullYaw) / dt;
            _lastHullYaw = HullYaw;
            // positive pitch tips the nose down: braking dips it, pulling away lifts it
            float pitchTarget = Mathf.Clamp(-accel * 0.45f, -22f, 22f);
            float rollTarget = Mathf.Clamp(yawRate * 0.025f, -8f, 8f);
            Spring(ref _rockPitch, ref _rockPitchSpeed, pitchTarget, dt);
            Spring(ref _rockRoll, ref _rockRollSpeed, rollTarget, dt);
            // carried along by the hull (less than it turns), back to straight once it stops, with a little overshoot
            Spring(ref _rockYaw, ref _rockYawSpeed, Mathf.Clamp(yawRate * 0.07f, -28f, 28f), dt);
        }

        private static void Spring(ref float angle, ref float speed, float target, float dt)
        {
            const float OMEGA = 12f;
            const float DAMPING = 0.3f;
            speed += (OMEGA * OMEGA * (target - angle) - 2f * DAMPING * OMEGA * speed) * dt;
            angle += speed * dt;
        }

        public void Shake()
        {
            _shake = 1f;
        }

        public void Tick(float dt)
        {
            _kick = Mathf.Max(0f, _kick - dt * 9f);
            _shake = Mathf.Max(0f, _shake - dt * 2.5f);
            _flash = Mathf.Max(0f, _flash - dt * 4f);

            float wobble = Mathf.Sin(Time.time * 40f) * _shake * 0.25f;
            // on each shot it jumps back a hand's width and comes back, squashed then stretched
            float k = _kick * _kick;
            transform.position = new Vector3(X + wobble, 0f, -0.32f * k + DriveZ);
            transform.localScale = new Vector3(_baseScale.x * (1f + 0.12f * k), _baseScale.y * (1f - 0.10f * k), _baseScale.z * (1f - 0.12f * k));
            // it leans into the drag, as the game's cannon rolling on its rail, and rocks back on each shot
            float speed = dt > 0f ? (X - _lastX) / dt : 0f;
            _lastX = X;
            Speed = speed;
            _lean = Mathf.Lerp(_lean, Mathf.Clamp(-speed * 2.2f, -14f, 14f), 1f - Mathf.Exp(-dt * 12f));
            _pitch = Mathf.Lerp(_pitch, -9f * k, 1f - Mathf.Exp(-dt * 30f));
            float forward = dt > 0f ? (DriveZ - _lastDriveZ) / dt : 0f;
            _lastDriveZ = DriveZ;
            Rock(dt, forward);
            // the turn's lean is about the hull's own length, so it turns with the hull
            Vector3 hullLength = Quaternion.Euler(0f, HullYaw, 0f) * Vector3.right;
            transform.rotation = Quaternion.AngleAxis(_rockRoll, hullLength) * Quaternion.Euler(_pitch + _rockPitch, _lean * 0.6f + _rockYaw, _lean);
            // it rocks on its wheels, not round its middle: nose up on the back wheels, nose down on the front ones
            float axle = HullYaw > 45f ? WheelHalf.x : WheelHalf.y;
            Vector3 pivot = new Vector3(0f, 0f, _rockPitch < 0f ? -axle : axle);
            transform.position += pivot - Quaternion.Euler(_rockPitch, 0f, 0f) * pivot;
            // the wheels roll: a turn of 2 pi radius per 2 pi radius of rail (radius about 0.45 m before scale)
            // turned along the lane, the wheels roll with the drive; across, with the rail
            float roll = HullYaw > 45f ? -forward : speed;
            _wheelTurn -= roll * dt / (0.45f * transform.localScale.x) * Mathf.Rad2Deg;
            for (int i = 0; i < _wheels.Length; i++)
            {
                _wheels[i].localRotation = Quaternion.Euler(0f, 0f, _wheelTurn);
            }
            if (_hull != null)
            {
                // the whole cannon carries the top's swing: the hull takes it back off, so only the top swings
                _hull.localRotation = Quaternion.Euler(0f, HullYaw - _rockYaw, 0f);
            }
            // charged: the cannon turns gold at once in a white flash, as in the game, and glows
            if (Charged != _isGold && _goldTexture != null)
            {
                _isGold = Charged;
                _material.SetTexture(_baseMapId, _isGold ? _goldTexture : _blueTexture);
                // the flash marks the charge only; back to blue it simply turns
                _flash = _isGold ? 1f : 0f;
                if (_glow != null)
                {
                    _glow.gameObject.SetActive(_isGold);
                }
                if (_sparks != null)
                {
                    _sparks.gameObject.SetActive(_isGold);
                    _sparks.Show(_isGold ? 1f : 0f);
                }
            }
            if (_flash > 0f || _isGold)
            {
                // a small throb: past white the gold texture washes out to lemon, the game keeps an orange gold
                float throb = _isGold ? 0.03f + 0.03f * Mathf.Sin(Time.time * 10f) : 0f;
                // HDR-free brightening: past white the colour multiplies the texture up
                float bright = 1f + _flash * 0.9f + throb;
                _material.SetColor(_baseColorId, new Color(_bodyColor.r * bright, _bodyColor.g * bright, _bodyColor.b * bright, 1f));
            }
            if (_isGold && _glow != null)
            {
                // the game's ring breathes gently; the streaks flicker on their own in the shader
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 5f);
                float scale = 3.0f + 0.15f * pulse;
                _glow.transform.localScale = new Vector3(scale, 1f, scale);
                _glowMaterial.SetColor(_baseColorId, new Color(_glowColor.r, _glowColor.g, _glowColor.b, _glowColor.a * (0.8f + 0.2f * pulse)));
            }
        }
    }
}
