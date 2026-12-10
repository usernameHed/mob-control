using MobControl.Crowd;
using MobControl.Playable;
using MobControl.Rendering;
using UnityEngine;

namespace MobControl.Gameplay
{
    /// <summary>
    /// The playable, start to end card: holds the crowd, runs the cannon, the waves, the gates, the tower, draws the
    /// soldiers and the bursts, and decides win and loss. One level, about thirty seconds, never paused for a tutorial:
    /// the hand shows over a game that is already running, with red soldiers already on their way down.
    /// Every number a UA team may want to tune is a Playground field.
    /// </summary>
    [LunaPlaygroundSection("Gameplay", 1)]
    public sealed class Game : MonoBehaviour
    {
        [LunaPlaygroundField("Shots per second", 1, "Gameplay")]
        [SerializeField] private float _fireRate = 2f;
        [LunaPlaygroundField("Blue speed (m/s)", 2, "Gameplay")]
        [SerializeField] private float _blueSpeed = 3.8f;
        [LunaPlaygroundField("Red speed (m/s)", 3, "Gameplay")]
        [SerializeField] private float _redSpeed = 2.2f;
        [LunaPlaygroundField("Tower hit points", 4, "Gameplay")]
        [SerializeField] private int _towerHp = 240;
        [LunaPlaygroundField("Red soldiers per wave", 5, "Gameplay")]
        [SerializeField] private int _waveSize = 25;
        [LunaPlaygroundField("Seconds between waves", 6, "Gameplay")]
        [SerializeField] private float _waveInterval = 4.6f;
        [LunaPlaygroundField("Red soldiers already running at start", 7, "Gameplay")]
        [SerializeField] private int _introRed = 8;
        // before the front fills, the tower spits a few soldiers at a time: the first seconds must not feel one-sided
        [LunaPlaygroundField("Tower trickle: seconds between spits, 0 = none", 32, "Gameplay")]
        [SerializeField] private float _trickleInterval = 0.48f;
        [LunaPlaygroundField("Tower trickle: soldiers per spit", 33, "Gameplay")]
        [SerializeField] private int _trickleSize = 3;
        // a big wave is announced: the tower winds up (anticipation) before it throws the wave out
        [LunaPlaygroundField("Wave wind-up (s)", 34, "Gameplay")]
        [SerializeField] private float _waveWindup = 0.6f;
        // the wall's last charge walks, not runs: time for a player who keeps shooting to break it and finish the tower
        [LunaPlaygroundField("The wall charges at (x red speed)", 36, "Gameplay")]
        [SerializeField] private float _wallPace = 0.35f;
        [LunaPlaygroundField("The front creeps at (x red speed)", 35, "Gameplay")]
        [SerializeField] private float _frontCreep = 0.35f;
        [LunaPlaygroundField("Red giant at (s), 0 = none", 8, "Gameplay")]
        [SerializeField] private float _redGiantAt = 14f;
        [LunaPlaygroundField("Giant hit points", 9, "Gameplay")]
        [SerializeField] private int _giantHp = 18;
        // the player's champion: it multiplies on the gates like everyone (x3 then x2 = six), so each is lighter than a
        // red giant, or six of them would plough through anything
        [LunaPlaygroundField("Champion hit points", 29, "Gameplay")]
        [SerializeField] private int _championHp = 9;
        [LunaPlaygroundField("Champion damage to the tower (x its hit points)", 37, "Gameplay")]
        [SerializeField] private float _championDamage = 7f;
        [LunaPlaygroundField("Giant speed (x a soldier's)", 31, "Gameplay")]
        [SerializeField] private float _giantPace = 0.5f;
        [LunaPlaygroundField("Champion charge (s of fire)", 10, "Gameplay")]
        [SerializeField] private float _championCharge = 8f;
        [LunaPlaygroundField("Enemies through before defeat", 11, "Gameplay")]
        [SerializeField] private int _enemiesToLose = 20;
        // seconds at the start when reds reaching the cannon do not count toward losing
        [LunaPlaygroundField("Grace before a loss counts (s)", 12, "Gameplay")]
        [SerializeField] private float _loseGrace = 12f;
        // what one soldier reaching the tower takes off it, at the start and from _damageRampEnd on
        [LunaPlaygroundField("Damage per soldier at start", 16, "Gameplay")]
        [SerializeField] private float _damageEarly = 0.3f;
        [LunaPlaygroundField("Damage per soldier at the end", 17, "Gameplay")]
        [SerializeField] private float _damageLate = 2.4f;
        [LunaPlaygroundField("Damage ramp length (s)", 18, "Gameplay")]
        [SerializeField] private float _damageRampEnd = 27f;
        // the ad's arc: the player seems to be winning (the tower drops to a sliver by the turn, never below it), then
        // the red wall stops holding, walks down on the cannon and the defence breaks: a defeat that feels like one
        // mistake away from a win, and a Play button to the store
        [LunaPlaygroundField("The wall charges at (s after the first hold)", 19, "Gameplay")]
        [SerializeField] private float _turnAt = 32f;
        [LunaPlaygroundField("Tower hit points left at the turn (%)", 21, "Gameplay")]
        [SerializeField] private float _towerLeftAtTurn = 3f;
        // from this time the front fills up: bigger waves held across the left and middle corridors, so the only way
        // to the tower is the pipe and its x10 (the lesson of the level)
        [LunaPlaygroundField("The front fills at (s)", 25, "Gameplay")]
        [SerializeField] private float _frontAt = 10f;
        [LunaPlaygroundField("Red soldiers per wave at the front", 26, "Gameplay")]
        [SerializeField] private int _frontWaveSize = 48;
        [LunaPlaygroundField("Seconds between waves at the front", 27, "Gameplay")]
        [SerializeField] private float _frontWaveInterval = 3.0f;
        // the line the front holds, just above the x2: the left and middle routes are walled, the pipe is not
        [LunaPlaygroundField("The front holds the line at z", 28, "Gameplay")]
        [SerializeField] private float _frontLineZ = 10.5f;
        [LunaPlaygroundField("Most reds in the front", 30, "Gameplay")]
        [SerializeField] private int _frontMaxRed = 64;
        [LunaPlaygroundField("Force the end, a win, at (s after the first hold)", 13, "Gameplay")]
        [SerializeField] private float _autoEndAt = 48f;
        // while we test on phones the end card's tap replays the scene; the shipped ad opens the store
        [LunaPlaygroundField("End card tap replays (testing only)", 20, "Gameplay")]
        [SerializeField] private bool _replayOnEnd = false;
        [LunaPlaygroundField("Soldier size", 14, "Gameplay")]
        [SerializeField] private float _soldierSize = 1.0f;
        [LunaPlaygroundField("Show FPS (development)", 15, "Gameplay")]
        [SerializeField] private bool _showFps = false;

        [LunaPlaygroundField("Blue team colour", 1, "Look")]
        [SerializeField] private Color _blueColor = new Color(0.03f, 0.64f, 1f);
        [LunaPlaygroundField("Red team colour", 2, "Look")]
        [SerializeField] private Color _redColor = new Color(0.99f, 0.26f, 0.32f);
        [LunaPlaygroundField("Champion colour", 12, "Look")]
        [SerializeField] private Color _championColor = new Color(1f, 0.965f, 0.23f);
        [LunaPlaygroundField("End card title (win)", 3, "Look")]
        [SerializeField] private string _winTitle = "VICTORY!";
        [LunaPlaygroundField("End card title (fail)", 4, "Look")]
        [SerializeField] private string _failTitle = "SO CLOSE!";

        [SerializeField] private Camera _camera = null;
        [SerializeField] private CrowdGpuRenderer _blue = null;
        [SerializeField] private CrowdGpuRenderer _red = null;
        // the player's champions: their own body (a brute, SoldierBaker.BakeBrute)
        [SerializeField] private CrowdGpuRenderer _champions = null;
        // the red giant: the champion's brute, in red
        [SerializeField] private CrowdGpuRenderer _redChampions = null;
        [SerializeField] private PuffRenderer _puffs = null;
        [SerializeField] private Cannon _cannon = null;
        [SerializeField] private Tower _tower = null;
        [SerializeField] private Gate[] _gates = new Gate[0];
        // the next level, built ahead on the lane: after a win the cannon drives there and the ad ends on its call to play
        [SerializeField] private Gate[] _nextGates = new Gate[0];
        [SerializeField] private float _nextLevelZ = 40f;
        // the level's props (gates, beams, pipe, their shades): they pop away after the win, as in the game
        [SerializeField] private Transform[] _levelParts = new Transform[0];
        private Vector3[] _levelScales;
        [LunaPlaygroundField("Intro: the cannon drives in from (m back), 0 = none", 38, "Gameplay")]
        [SerializeField] private float _introDistance = 16f;
        [SerializeField] private Obstacle[] _obstacles = new Obstacle[0];
        [SerializeField] private AttractionPoint[] _points = new AttractionPoint[0];
        // every TeamWall under this object is read at start: add one by duplicating a child
        [SerializeField] private Transform _teamWalls = null;
        [SerializeField] private Hud _hud = null;
        [SerializeField] private GameAudio _audio = null;
        [SerializeField] private FpsCounter _fps = null;

        private const float LANE_HALF_WIDTH = 4.8f;
        private const float TOWER_Z = 20.0f;
        private const float GIANT_SIZE = 3.0f;
        // the champion's body (a brute) is drawn this much of a giant soldier's size: as wide, a little taller
        private const float CHAMPION_BODY = 0.6f;
        private const float STRIDE = 0.42f;
        private const float FLASH_TIME = 0.4f;
        private float _trailAt;
        private float _towerSparkAt;
        private float[] _sparkleAt = new float[8];
        private float _tunnelPuffAt;
        private float _gulpPuffAt;
        private float _towerPuffAt;
        private Obstacle _tunnel;
        private bool _popDone;
        // the rail the sideways dust has covered so far: one burst per stretch, however fast the cannon rolls
        private float _railDustX;
        private float _damage;
        // development switches from the page's address: crowd=0 no crowd drawing, puffs=0 no bursts, sim=0 no simulation
        private bool _drawCrowd = true;
        private bool _drawPuffs = true;
        private bool _runSim = true;
        private int _shots;
        private const float POP_TIME = 0.18f;

        private enum Phase { Intro, Playing, Finishing, Driving, Ended }

        private CrowdState _state;
        private CrowdSim _sim;
        private Phase _phase = Phase.Playing;
        private float _time;
        private float _shotTimer;
        private float _waveTimer;
        private float _trickleTimer;
        // a wave wound up and not thrown yet: its size, and when it leaves (0 = none pending)
        private int _pendingWave;
        private float _pendingWaveAt;
        private float _charge;
        private bool _charged;
        private float _chargedSince;
        private bool _giantSent;
        // the game's clock runs from the first hold: nothing happens while the hand shows how
        private bool _started;
        private bool _turned;
        private int _enemiesThrough;
        private bool _won;
        private float _finishTimer;
        private float _shake;
        private Vector3 _cameraBase;
        private int _redKillCursor;
        private float _blockTapUntil;

        private void Start()
        {
            LunaBridge.Init();
            LunaBridge.Paused += OnPaused;
            LunaBridge.Resumed += OnResumed;

            int capacity = _blue.Capacity + _red.Capacity;
            _state = new CrowdState(capacity);
            GateDef[] defs = new GateDef[_gates.Length];
            for (int i = 0; i < _gates.Length; i++)
            {
                _gates[i].Init(i);
                defs[i] = _gates[i].Def;
            }
            _sim = new CrowdSim(_state, defs, LANE_HALF_WIDTH, -2f, TOWER_Z + 2f);
            _sim.BlueSpeed = _blueSpeed;
            _sim.RedSpeed = _redSpeed;
            _sim.GiantTowerDamage = _championDamage;
            // development only: ?bot=1 in the page's address plays by itself (videos, balance checks)
            _bot = DevSwitches.Get("bot", 0f) > 0.5f;
            _sim.SoldierScale = _soldierSize;
            _sim.GiantPace = _giantPace;
            _sim.TowerZ = TOWER_Z;
            // the pipe is both: a passage for the blue soldiers at its mouth, a solid block for everyone else
            float[] boxes = new float[_obstacles.Length * 4];
            int b = 0;
            for (int i = 0; i < _obstacles.Length; i++)
            {
                if (_obstacles[i].Tunnel)
                {
                    _tunnel = _obstacles[i];
                    _sim.SetTunnel(_obstacles[i].MinX, _obstacles[i].MaxX, _obstacles[i].MinZ, _obstacles[i].MaxZ);
                }
                boxes[b * 4] = _obstacles[i].MinX;
                boxes[b * 4 + 1] = _obstacles[i].MaxX;
                boxes[b * 4 + 2] = _obstacles[i].MinZ;
                boxes[b * 4 + 3] = _obstacles[i].MaxZ;
                b++;
            }
            _sim.SetObstacles(boxes);
            if (_teamWalls != null)
            {
                TeamWall[] walls = _teamWalls.GetComponentsInChildren<TeamWall>();
                int n = walls.Length;
                float[] wx = new float[n];
                float[] wz = new float[n];
                float[] whx = new float[n];
                float[] whz = new float[n];
                float[] wc = new float[n];
                float[] ws = new float[n];
                int[] wt = new int[n];
                for (int w = 0; w < n; w++)
                {
                    Transform t = walls[w].transform;
                    float turn = t.eulerAngles.y * Mathf.Deg2Rad;
                    wx[w] = t.position.x;
                    wz[w] = t.position.z;
                    whx[w] = Mathf.Abs(t.lossyScale.x) * 0.5f;
                    whz[w] = Mathf.Abs(t.lossyScale.z) * 0.5f;
                    wc[w] = Mathf.Cos(turn);
                    ws[w] = Mathf.Sin(turn);
                    wt[w] = walls[w].Teams;
                }
                _sim.SetTeamWalls(wx, wz, whx, whz, wc, ws, wt);
            }
            // a point deleted from the scene leaves an empty slot in the list: skipped
            int pointCount = 0;
            for (int i = 0; i < _points.Length; i++)
            {
                if (_points[i] != null)
                {
                    pointCount++;
                }
            }
            float[] px = new float[pointCount];
            float[] pz = new float[pointCount];
            float[] pr = new float[pointCount];
            float[] ps = new float[pointCount];
            float[] pa = new float[pointCount];
            int[] pt = new int[pointCount];
            int k = 0;
            for (int i = 0; i < _points.Length; i++)
            {
                if (_points[i] == null)
                {
                    continue;
                }
                Vector3 at = _points[i].transform.position;
                px[k] = at.x;
                pz[k] = at.z;
                pr[k] = _points[i].Radius;
                ps[k] = _points[i].Strength;
                pa[k] = _points[i].StrengthAfter;
                pt[k] = _points[i].Teams;
                k++;
            }
            _sim.SetPoints(px, pz, pr, ps, pt, pa);
            _sim.CannonZ = 0.2f;
            _sim.Died = OnDied;
            _sim.GatePassed = OnGatePassed;
            _sim.TowerHit = OnTowerHit;
            _sim.CannonReached = OnCannonReached;
            _sim.TunnelExit = OnTunnelExit;
            _sim.TunnelEnter = OnTunnelEnter;

            _blue.SetColor(_blueColor);
            _blue.SetGiantColor(_championColor);
            _red.SetColor(_redColor);
            _red.SetGiantColor(_redColor);
            if (_redChampions != null)
            {
                _redChampions.SetColor(_redColor);
                _redChampions.SetGiantColor(_redColor);
            }
            if (_champions != null)
            {
                _champions.SetColor(_championColor);
                _champions.SetGiantColor(_championColor);
            }
            _cannon.LaneHalfWidth = LANE_HALF_WIDTH - 0.8f;
            _tower.Init(_towerHp);
            _hud.Init(_towerHp, _showFps);
            _labelGates = new Gate[_gates.Length + _nextGates.Length];
            for (int i = 0; i < _gates.Length; i++)
            {
                _labelGates[i] = _gates[i];
            }
            for (int i = 0; i < _nextGates.Length; i++)
            {
                _nextGates[i].Init(20 + i);
                _labelGates[_gates.Length + i] = _nextGates[i];
            }
            _hud.SetGateLabels(_labelGates);
            _cameraBase = _camera.transform.position;
            if (_introDistance > 0f)
            {
                // the game's arrival: the cannon drives in from the lane behind, then the hand shows how to play
                _phase = Phase.Intro;
                StartDrive(-_introDistance, 0f);
                _cannon.DriveZ = -_introDistance;
                // it arrives driving: hull along the lane, turned to its rail once there
                _cannon.HullYaw = 90f;
                _cameraZ = -_introDistance;
                _hud.SuspendTutorial();
                _hud.SetMeterVisible(false);
            }
            // everything drawn once before the drive (the iPhone stuttered as each piece first came into view): from the
            // play position and from level 2's, two frames each
            Vector3[] poses = { _cameraBase, _cameraBase + new Vector3(0f, 0f, _nextLevelZ) };
            // development: ?warm=0 skips it, to compare
            if (DevSwitches.Get("warm", 1f) > 0.5f)
            {
                _warmup = ShaderWarmup.Begin(_camera, poses, 2);
                SetCrowdWarm(true);
            }
            _drawCrowd = DevSwitches.Get("crowd", 1f) > 0.5f;
            _drawPuffs = DevSwitches.Get("puffs", 1f) > 0.5f;
            _runSim = DevSwitches.Get("sim", 1f) > 0.5f;
            if (!_drawPuffs)
            {
                _puffs.gameObject.SetActive(false);
            }
            _waveTimer = 7f;
            // the first press fires at once; the cooldown comes after it
            _shotTimer = 1f / _fireRate;
            _levelScales = new Vector3[_levelParts.Length];
            for (int i = 0; i < _levelParts.Length; i++)
            {
                _levelScales[i] = _levelParts[i] != null ? _levelParts[i].localScale : Vector3.one;
            }
            LunaBridge.TutorialStarted();
        }

        private void OnDestroy()
        {
            LunaBridge.Paused -= OnPaused;
            LunaBridge.Resumed -= OnResumed;
        }

        private void OnPaused()
        {
            Time.timeScale = 0f;
            _audio.SetPaused(true);
        }

        private void OnResumed()
        {
            Time.timeScale = 1f;
            _audio.SetPaused(false);
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>One frame of the game; Update calls it, and so can a test with a fixed step.</summary>
        public void Tick(float dt)
        {
            // a long frame (a tab switch) must not jump the simulation
            if (dt > 0.05f)
            {
                dt = 0.05f;
            }
            if (_started)
            {
                _time += dt;
            }

            if (_phase == Phase.Ended)
            {
                if (Input.GetMouseButtonDown(0) && Time.unscaledTime >= _blockTapUntil && !TapsSoundButton())
                {
                    LunaBridge.OpenStore(_replayOnEnd);
                }
                // the cannon's springs settle after the drive's turn (frozen mid-swing otherwise, Ugo 2026-12-10)
                _cannon.Tick(dt);
                Draw();
                _fxTime += dt;
                _hud.Tick(dt, _labelGates, _tower, _cannon.transform.position, _charge / _championCharge, false);
                return;
            }

            if (Input.GetMouseButtonDown(0) && TapsSoundButton())
            {
                _cannon.IgnoreUntilRelease = true;
            }
            _fxTime += dt;
            if (_phase == Phase.Intro || _phase == Phase.Driving)
            {
                Drive(dt);
            }
            else if (_phase == Phase.Playing)
            {
                Play(dt);
            }
            else
            {
                Finish(dt);
            }

            // two half steps when the frame is long: packed soldiers stay packed
            // after a win the crowd stops where it stands: no more gate passes (their sound), nobody out of the pipe
            if (_runSim && !(_won && _phase != Phase.Playing))
            {
                // a long frame gets two half steps: the crowd stays stable at 30 Hz
                if (dt > 0.025f)
                {
                    _sim.Step(dt * 0.5f, _time);
                    _sim.Step(dt * 0.5f, _time);
                }
                else
                {
                    _sim.Step(dt, _time);
                }
            }

            for (int i = 0; i < _labelGates.Length; i++)
            {
                _labelGates[i].Tick(dt);
            }

            if (_tunnel != null)

            {

                _tunnel.Tick(dt);

            }
            _cannon.Tick(dt);
            _tower.Tick(dt);
            // the tower's engine chuffs: an exhaust cloud behind it now and then
            if (_phase == Phase.Playing && _time >= _towerPuffAt)
            {
                _towerPuffAt = _time + 1.4f + Random.value * 0.8f;
                Vector3 chimney = _tower.Chimney;
                _puffs.Burst(chimney.x + (Random.value - 0.5f) * 0.6f, chimney.z, PuffRenderer.SMOKE, _time);
            }
            Draw();
            _hud.Tick(dt, _labelGates, _tower, _cannon.transform.position, _charge / _championCharge, _charged);
            _hud.SetTowerHp(_tower.Hp);
            if (_fps != null)
            {
                _fps.Soldiers = _state.BlueAlive + _state.RedAlive;
            }
        }

        private void LateUpdate()
        {
            Vector3 shake = Vector3.zero;
            if (_shake > 0f)
            {
                _shake = Mathf.Max(0f, _shake - Time.deltaTime * 3f);
                float s = _shake * _shake * 0.35f;
                shake = new Vector3(Mathf.Sin(Time.time * 47f) * s, Mathf.Sin(Time.time * 39f) * s, 0f);
            }
            _camera.transform.position = _cameraBase + new Vector3(0f, 0f, _cameraZ) + shake;
        }

        private void Play(float dt)
        {
            if (_bot)
            {
                Bot(dt);
            }
            bool held = _cannon.UpdateInput(dt);
            _sim.CannonX = _cannon.X;
            if (_cannon.TouchedOnce && !_started)
            {
                // the first hold starts the game: a small red group sets off from the tower (the game's opening)
                _started = true;
                _hud.HideTutorial();
                Column(-1.25f, TOWER_Z - 0.6f, _introRed, 3);
            }
            if (!_started)
            {
                return;
            }

            if (held)
            {
                _shotTimer += dt;
                float interval = 1f / _fireRate;
                while (_shotTimer >= interval)
                {
                    _shotTimer -= interval;
                    Shoot(CrowdState.SOLDIER);
                }
                if (!_charged)
                {
                    _charge += dt;
                    if (_charge >= _championCharge)
                    {
                        _charge = _championCharge;
                        _charged = true;
                        _chargedSince = _time;
                    }
                }
                else if (_time - _chargedSince > 2.5f)
                {
                    // a player who never lets go still gets the champion
                    SendChampion();
                }
            }
            else
            {
                // the timer keeps counting while the finger is up, capped at one shot: a tap fires at most what a
                // hold would have (tapping fast must not beat holding)
                _shotTimer = Mathf.Min(_shotTimer + dt, 1f / _fireRate);
                if (_charged)
                {
                    SendChampion();
                }
            }
            _cannon.Charged = _charged;
            // along the rail: dust behind the wheels, one burst per stretch of rail (not per time, as the drive's), so
            // the rows stay as dense as the game's at any speed; a slow roll (under 2 m/s) leaves none (Ugo, 2026-12-10)
            if (Mathf.Abs(_cannon.Speed) > 2f)
            {
                while (Mathf.Abs(_cannon.X - _railDustX) >= PuffRenderer.RAIL_DUST_STEP)
                {
                    bool right = _cannon.X > _railDustX;
                    _railDustX += right ? PuffRenderer.RAIL_DUST_STEP : -PuffRenderer.RAIL_DUST_STEP;
                    _puffs.WheelHalf = _cannon.WheelHalf;
                    // from where the cannon is now, on its rail: the balls pop at the wheels' trailing edge, as the game's
                    _puffs.Burst(_cannon.X, _cannon.DriveZ, right ? PuffRenderer.DUST : PuffRenderer.DUST_LEFT, _time);
                }
            }
            else
            {
                _railDustX = _cannon.X;
            }


            // between the front's start and the turn the reds hold their line; at the turn the wall charges
            _sim.RedHoldZ = _time >= _frontAt && !_turned ? _frontLineZ : float.MinValue;
            if (!_turned && _time >= _turnAt)
            {
                // the wall stops holding and walks down on the cannon: no banner, no extra waves (Ugo, 2026-12-06:
                // with the lower fire rate the defence breaks by itself)
                _turned = true;
                _sim.RedSpeed = _redSpeed * _wallPace;
            }
            _sim.RedHoldCreep = _frontCreep;
            _waveTimer -= dt;
            // once the wall charges, no more waves: the last push is the wall alone, so a player who keeps shooting
            // wins it close (Ugo, 2026-12-10)
            if (_waveTimer <= 0f && !_turned)
            {
                bool front = _time >= _frontAt;
                _waveTimer = front ? _frontWaveInterval : _waveInterval;
                // the wall is fed, not flooded: no wave while it already holds enough
                if (_pendingWave == 0 && !(front && _sim.State.RedAlive > _frontMaxRed))
                {
                    _pendingWave = front ? _frontWaveSize : _waveSize;
                    _pendingWaveAt = _time + _waveWindup;
                    _tower.WindUp(_waveWindup);
                    _puffs.Burst(_tower.Mouth.x, _tower.Mouth.z, PuffRenderer.CHARGE, _time);
                }
            }
            if (_pendingWave > 0 && _time >= _pendingWaveAt)
            {
                SpawnWave(_pendingWave);
                _pendingWave = 0;
                _tower.Launch();
                _puffs.Burst(_tower.Mouth.x, _tower.Mouth.z, PuffRenderer.LAUNCH, _time);
                _audio.Smash();
                _shake = Mathf.Max(_shake, 0.25f);
            }
            // between the big waves the tower keeps spitting a few, slower once the front is up (Ugo, 2026-12-10)
            if (_trickleInterval > 0f && _pendingWave == 0)
            {
                _trickleTimer -= dt;
                if (_trickleTimer <= 0f)
                {
                    _trickleTimer = _time < _frontAt ? _trickleInterval : _trickleInterval * 2f;
                    Spit(_trickleSize);
                }
            }
            Turret();
            if (!_giantSent && _redGiantAt > 0f && _time >= _redGiantAt)
            {
                _giantSent = true;
                _sim.Spawn(CrowdState.RED, CrowdState.GIANT, (Random.value - 0.5f) * 3f, TOWER_Z - 1.5f, -_redSpeed * _giantPace, _giantHp, GIANT_SIZE, _time);
                _audio.Smash();
                _shake = 0.5f;
            }
            if (_autoEndAt > 0f && _time >= _autoEndAt)
            {
                // the ad must end on its climax: past this time, whoever is ahead decides (a player who never let a red
                // through has done well: the tower falls)
                Win();
            }
        }

        private void Shoot(byte kind)
        {
            // two or three abreast, as the game's stream
            // single file, as the game's cannon: the multipliers make the crowd
            _shots++;
            float x = _cannon.X + (Random.value - 0.5f) * 0.16f;
            // shot out faster than they run, then they settle to the run speed
            float hp = kind == CrowdState.GIANT ? _championHp : 1f;
            float size = kind == CrowdState.GIANT ? GIANT_SIZE : 1f;
            int i = _sim.Spawn(CrowdState.BLUE, kind, x, _cannon.MuzzleZ, _blueSpeed * 1.8f, hp, size, _time);
            if (i < 0)
            {
                return;
            }
            _cannon.Kick();
            _puffs.Burst(_cannon.X, _cannon.MuzzleZ - 0.55f, PuffRenderer.MUZZLE, _time);
            _audio.Shot();
        }

        private void SendChampion()
        {
            _charged = false;
            _charge = 0f;
            Shoot(CrowdState.GIANT);
            _puffs.Burst(_cannon.X, _cannon.MuzzleZ + 0.5f, PuffRenderer.SHOT, _time);
            _audio.Champion();
            _shake = 0.6f;
        }

        private bool _bot;
        private float _botClock;
        private float _botReleaseUntil;
        // the bot's finger: eased moves like a hand on a screen, landing a little off, then a small correction
        private float _botFrom;
        private float _botTo;
        private float _botGoal = float.NaN;
        private float _botMoveStart;
        private float _botMoveLength = 1f;
        private bool _botCorrected = true;
        private float _botVisitUntil;
        private float _botVisitBase;
        private bool _botAtPipe = true;
        private float _botWave;
        private float _botWaveSpeed = 3f;
        private float _botLiftAt = 6f;

        /// <summary>
        /// Development only (?bot=1): a snappy player. Lets the tutorial show 2.5 s, then holds: aims at the red closest
        /// to the cannon when one comes near, otherwise feeds the x3/x2 and the pipe in turns; with the champion full
        /// for 0.5 s it dashes to the pipe, lets go there, and comes back.
        /// </summary>
        private void Bot(float dt)
        {
            _botClock += dt;
            if (_botClock < 2.5f)
            {
                Cannon.AutoHold = false;
                return;
            }
            const float PIPE_X = 3.6f;
            if (_botClock >= _botVisitUntil)
            {
                // a new stay: the barriers or the pipe, never the exact same spot twice
                _botAtPipe = !_botAtPipe && Random.value < 0.75f;
                _botVisitUntil = _botClock + Random.Range(3f, 6f);
                _botVisitBase = _botAtPipe ? PIPE_X - Random.Range(0f, 0.7f) : -0.35f + Random.Range(-0.9f, 0.7f);
                // on the barriers, sometimes a slow sweep: the stream comes out in a wave
                _botWave = !_botAtPipe && Random.value < 0.55f ? Random.Range(0.45f, 0.9f) : 0f;
                _botWaveSpeed = Random.Range(2.5f, 4.5f);
            }
            float target = _botVisitBase + _botWave * Mathf.Sin(_botClock * _botWaveSpeed);
            CrowdState s = _state;
            float nearest = 7f;
            for (int i = 0; i < s.Count; i++)
            {
                if (s.Team[i] == CrowdState.RED && s.Z[i] < nearest)
                {
                    nearest = s.Z[i];
                    target = s.X[i];
                }
            }
            bool release = false;
            if (_charged && _time - _chargedSince > 0.5f)
            {
                target = PIPE_X;
                if (Mathf.Abs(_cannon.X - PIPE_X) < 0.3f)
                {
                    _botReleaseUntil = _botClock + 0.15f;
                }
            }
            else if (_botClock >= _botLiftAt && !_charged)
            {
                // now and then the thumb lifts and lands again a little elsewhere, as a real one re-placing itself
                _botLiftAt = _botClock + Random.Range(5f, 9f);
                _botReleaseUntil = _botClock + Random.Range(0.12f, 0.3f);
                _botTo = _botFrom = target + (Random.value - 0.5f) * 0.6f;
                _botGoal = target;
                _botMoveStart = _botClock;
                _botMoveLength = 0.0001f;
                _botCorrected = false;
            }
            if (_botClock < _botReleaseUntil)
            {
                release = true;
            }
            Cannon.AutoHold = !release;
            // a thumb is never quite still
            float wobble = (Mathf.PerlinNoise(_botClock * 1.7f, 0.3f) - 0.5f) * 0.22f;
            Cannon.AutoX = BotFinger(target) + wobble;
        }

        private float BotFinger(float goal)
        {
            float now = _botClock;
            float k = Mathf.Clamp01((now - _botMoveStart) / _botMoveLength);
            float finger = Mathf.Lerp(_botFrom, _botTo, k * k * (3f - 2f * k));
            if (float.IsNaN(_botGoal) || Mathf.Abs(goal - _botGoal) > 0.6f)
            {
                // a new aim: a quick eased swipe that lands a little before or past it
                _botGoal = goal;
                _botFrom = finger;
                _botTo = goal + (Random.value - 0.5f) * 0.7f;
                _botMoveStart = now;
                _botMoveLength = 0.16f + Mathf.Abs(_botTo - _botFrom) * 0.035f + Random.value * 0.08f;
                _botCorrected = false;
            }
            else if (k >= 1f && !_botCorrected && now - _botMoveStart > _botMoveLength + 0.08f + Random.value * 0.1f)
            {
                // the small correction once it sees where it landed
                _botFrom = finger;
                _botTo = goal + (Random.value - 0.5f) * 0.12f;
                _botMoveStart = now;
                _botMoveLength = 0.14f;
                _botCorrected = true;
            }
            else if (k >= 1f && _botCorrected)
            {
                // a target that drifts (a walking red): followed with small steps
                _botGoal = goal;
                _botFrom = finger;
                _botTo = Mathf.MoveTowards(finger, goal, 4f * Time.deltaTime);
                _botMoveStart = now;
                _botMoveLength = 0.0001f;
            }
            return (finger);
        }

        // the tower's turret: it turns on the blue soldier nearest its door and fires a bolt, as the game's tower does
        [LunaPlaygroundField("Tower turret: seconds between shots, 0 = never", 39, "Gameplay")]
        [SerializeField] private float _turretInterval = 0.6f;
        [LunaPlaygroundField("Tower turret: reach (m from the tower)", 40, "Gameplay")]
        [SerializeField] private float _turretReach = 7f;
        private float _turretAt;
        private int _boltTarget = -1;
        private float _boltTargetSpawn;
        private float _boltHitAt;

        private void Turret()
        {
            if (_boltTarget >= 0 && _time >= _boltHitAt)
            {
                // the bolt lands: a soldier dies, a champion loses one hit point
                int i = _boltTarget;
                _boltTarget = -1;
                CrowdState s = _state;
                // the same soldier, not a fresh one spawned into the slot after the target died mid-flight (it killed
                // soldiers straight out of the cannon, Ugo 2026-12-10)
                if (s.Team[i] == CrowdState.BLUE && s.Tunnel[i] <= 0f && s.Spawn[i] == _boltTargetSpawn)
                {
                    _puffs.Burst(s.X[i], s.Z[i], PuffRenderer.CANCEL, _fxTime);
                    s.Hp[i] -= 1f;
                    if (s.Hp[i] <= 0f)
                    {
                        s.Kill(i);
                    }
                }
            }
            if (_turretInterval <= 0f || _tower.Collapsed)
            {
                return;
            }
            int target = -1;
            float nearest = _turretReach;
            Vector3 door = _tower.Mouth;
            CrowdState state = _state;
            for (int i = 0; i < state.Count; i++)
            {
                if (state.Team[i] != CrowdState.BLUE || state.Tunnel[i] > 0f)
                {
                    continue;
                }
                float dx = state.X[i] - door.x;
                float dz = state.Z[i] - door.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < nearest)
                {
                    nearest = d;
                    target = i;
                }
            }
            if (target < 0)
            {
                return;
            }
            _tower.AimAt(state.X[target], state.Z[target]);
            if (_time < _turretAt || !_tower.Aimed || _boltTarget >= 0)
            {
                return;
            }
            _turretAt = _time + _turretInterval;
            _puffs.BoltFrom = _tower.Muzzle;
            _puffs.Burst(state.X[target], state.Z[target], PuffRenderer.BOLT, _fxTime);
            _tower.Fired();
            _boltTarget = target;
            _boltTargetSpawn = state.Spawn[target];
            // the fireball's flight (Puff.shader BOLT_FLIGHT): the soldier dies as it lands
            _boltHitAt = _time + 0.4f;
        }

        /// <summary>A few soldiers out of the tower's door, fast at first, as if shot out.</summary>
        private void Spit(int count)
        {
            Vector3 mouth = _tower.Mouth;
            for (int k = 0; k < count; k++)
            {
                // born inside the tower, behind its doorway: they run out from under it (Ugo, 2026-12-10)
                float x = mouth.x + (Random.value - 0.5f) * 0.8f;
                _sim.Spawn(CrowdState.RED, CrowdState.SOLDIER, x, mouth.z + 0.5f + Random.value * 0.3f, -_redSpeed * 1.6f, 1f, 1f, _time);
            }
            _puffs.Burst(mouth.x, mouth.z - 0.1f, PuffRenderer.DOOR, _fxTime);
            _tower.Kick();
        }

        private void SpawnWave(int count)
        {
            // dropped on the player's side of the lane: they fall onto the stream, as the game's red blobs do
            // never over the pipe's corridor (x > ~1.6): a red wave dropped there walks into the pipe's dead end
            float centre = Mathf.Clamp(_cannon.X * 0.7f + (Random.value - 0.5f) * 3f, -3.2f, 1.0f);
            if (_time >= _frontAt)
            {
                // the front: out of the tower, rushing down to their line above the x2 (CrowdSim.RedRush), across the
                // corridor between the beams, none in the pipe's (Ugo: dropped mid-lane they came from nowhere)
                Clump(-1.0f, TOWER_Z - 1.6f, count / 2, _time);
                Clump(0.5f, TOWER_Z - 1.6f, count - count / 2, _time);
                return;
            }
            Clump(centre, TOWER_Z - 1.6f, count, _time);
        }

        /// <summary>A marching column of enemies, `wide` abreast, its head at headZ, going back up the lane.</summary>
        private void Column(float centreX, float headZ, int count, int wide)
        {
            float spacing = _sim.Radius * 2f * 1.05f;
            for (int k = 0; k < count; k++)
            {
                // ragged, not drilled rows: the game's opening group is a loose crowd
                float x = centreX + (k % wide - (wide - 1) * 0.5f) * spacing + (Random.value - 0.5f) * spacing * 0.6f;
                float z = headZ + (k / wide) * spacing + (Random.value - 0.5f) * spacing * 0.6f;
                _sim.Spawn(CrowdState.RED, CrowdState.SOLDIER, x, z, -_redSpeed, 1f, 1f, 0f);
            }
        }

        /// <summary>A tight round group of enemies (a sunflower pattern: even, no holes), as the game's red blobs.</summary>
        private void Clump(float centreX, float centreZ, int count, float now)
        {
            float spacing = _sim.Radius * 2f * 0.95f;
            for (int k = 0; k < count; k++)
            {
                float r = spacing * 0.6f * Mathf.Sqrt(k + 0.5f);
                float a = k * 2.39996f;
                _sim.Spawn(CrowdState.RED, CrowdState.SOLDIER, centreX + Mathf.Cos(a) * r, centreZ + Mathf.Sin(a) * r, -_redSpeed, 1f, 1f, now);
            }
        }

        private void OnDied(float x, float z, byte team, byte kind)
        {
            _puffs.Burst(x, z, team == CrowdState.RED ? PuffRenderer.CANCEL_RED : PuffRenderer.CANCEL, _time);
            _audio.Pop();
            if (kind == CrowdState.GIANT)
            {
                _shake = Mathf.Max(_shake, 0.4f);
            }
        }

        private void OnGatePassed(int gate, float x, float z, int clones)
        {
            _gates[gate].Passed();
            // a star where they cross, a few a second per pad at most
            if (_time >= _sparkleAt[gate])
            {
                _sparkleAt[gate] = _time + 0.09f;
                _puffs.Burst(x, z + 0.25f, PuffRenderer.SPARKLE, _time);
                // the game's electric sprigs blink up both posts while soldiers pass
                Gate passed = _gates[gate];
                _puffs.Burst(passed.Def.X - passed.PostOffset, z, PuffRenderer.ARC_LEFT, _time);
                _puffs.Burst(passed.Def.X + passed.PostOffset, z, PuffRenderer.ARC_RIGHT, _time);
            }
            _audio.Gate();
        }

        private void OnTunnelEnter(float x, float z, int size)
        {
            if (_tunnel != null)
            {
                _tunnel.Gulp();
            }
            if (_time >= _gulpPuffAt || size > 1)
            {
                _gulpPuffAt = _time + 0.1f;
                // at the very lip of the pipe's mouth (Ugo, 2026-12-10: 0.45 m short of it read as in front of the pipe)
                _puffs.Burst(x, z - 0.1f, PuffRenderer.GULP, _time);
            }
        }

        private void OnTunnelExit(float x, float z, int size)
        {
            if (_tunnel != null)
            {
                _tunnel.Pulse(size > 1 ? 1f : 0.45f);
            }
            if (_time >= _tunnelPuffAt || size > 1)
            {
                _tunnelPuffAt = _time + 0.08f;
                _puffs.Burst(x, z, PuffRenderer.SHOT, _time);
            }
        }

        private void OnTowerHit(float x, float z, int amount)
        {
            if (_phase != Phase.Playing)
            {
                return;
            }
            // a spark where it lands, a few a second at most: hundreds of hits must not wall the lane in dust
            if (_time >= _towerSparkAt)
            {
                _towerSparkAt = _time + 0.07f;
                _puffs.Burst(x, z + 0.2f, PuffRenderer.TOWER, _time);
            }
            _audio.Pop();
            if (amount > 1)
            {
                // a champion lands: the tower takes an anime hit, debris and sparks fly all round its face
                _tower.Smash();
                _shake = Mathf.Max(_shake, 0.55f);
                for (int n = 0; n < 4; n++)
                {
                    _puffs.Burst(x + (n - 1.5f) * 0.6f, z - 0.2f + (n % 2) * 0.4f, PuffRenderer.TOWER, _fxTime);
                }
                _puffs.Burst(x, z, PuffRenderer.SPARKLE, _fxTime);
                _audio.Smash();
            }
            // the ad should end near the same time whatever the route: a blow counts little early, more and more
            // later (the pipe's x10 finds the tower at 8 s, the left route at 14 s)
            _damage += amount * Mathf.Lerp(_damageEarly, _damageLate, Mathf.Clamp01(_time / _damageRampEnd));
            int blows = (int)_damage;
            _damage -= blows;
            // and it holds until the turn: its hit points cannot fall below a line going from full to a sliver then;
            // after the turn the floor is gone (Ugo, 2026-12-06): a player who keeps the pipe busy can still win
            if (_time < _turnAt)
            {
                float left = _towerLeftAtTurn * 0.01f;
                int floor = Mathf.CeilToInt(_tower.MaxHp * Mathf.Lerp(1f, left, Mathf.Clamp01(_time / _turnAt)));
                blows = Mathf.Min(blows, Mathf.Max(0, _tower.Hp - floor));
            }
            if (blows > 0 && _tower.Hit(blows))
            {
                Win();
            }
        }

        private void OnCannonReached(float x, float z, int amount)
        {
            if (_phase != Phase.Playing)
            {
                return;
            }
            _puffs.Burst(x, z + 0.5f, PuffRenderer.CANCEL_RED, _time);
            _cannon.Shake();
            _audio.Smash();
            _shake = 0.5f;
            // a few reds at the cannon are the defeat (one was, until Ugo 2026-12-10: the ad ends on a close win), but
            // not in the first seconds: a first-time player learns where to aim before a loss can count
            if (_time < _loseGrace)
            {
                return;
            }
            _enemiesThrough += amount;
            if (_enemiesThrough >= _enemiesToLose)
            {
                Lose();
            }
        }

        private void Win()
        {
            if (_phase != Phase.Playing)
            {
                return;
            }
            _phase = Phase.Finishing;
            _won = true;
            _finishTimer = 0f;
            _shake = 1f;
            _tower.Hit(_tower.Hp + 1);
            _popDone = false;
            _audio.Win();
            _hud.ShowBanner(_winTitle, new Color(1f, 0.85f, 0.2f));
            LunaBridge.LevelWon();
        }

        private void Lose()
        {
            if (_phase != Phase.Playing)
            {
                return;
            }
            _phase = Phase.Finishing;
            _won = false;
            _finishTimer = 0f;
            _hud.ShowBanner("BATTLE FAILED", new Color(1f, 0.3f, 0.3f));
            LunaBridge.LevelFailed();
        }

        /// <summary>The seconds between the last hit and the end card: confetti and the tower going down, or the
        /// enemies pouring past the cannon.</summary>
        private void Finish(float dt)
        {
            _cannon.UpdateInput(dt);
            _cannon.Charged = false;
            _finishTimer += dt;
            if (_won)
            {
                // the tower pops: debris and confetti all round, a hard shake
                if (!_popDone && _finishTimer >= 0.36f)
                {
                    _popDone = true;
                    _shake = 1.2f;
                    _audio.Smash();
                    // as the game's: a fireball with debris and dark smoke, a second blast a beat later, then gold coins
                    _puffs.Burst(0f, TOWER_Z + 0.3f, PuffRenderer.EXPLODE, _time);
                    _puffs.BurstLater(0.6f, TOWER_Z - 0.2f, PuffRenderer.EXPLODE, 0.12f);
                    for (int n = 0; n < 3; n++)
                    {
                        _puffs.BurstLater(-0.3f + n * 0.3f, TOWER_Z, PuffRenderer.COIN, 0.3f + n * 0.1f);
                    }
                }
                // the red army gives up, a few at a time, with a burst each
                for (int n = 0; n < 6; n++)
                {
                    if (_state.RedAlive == 0)
                    {
                        break;
                    }
                    _redKillCursor = (_redKillCursor + 1) % _state.Count;
                    if (_state.Team[_redKillCursor] == CrowdState.RED)
                    {
                        _puffs.Burst(_state.X[_redKillCursor], _state.Z[_redKillCursor], PuffRenderer.CANCEL_RED, _time);
                        _state.Kill(_redKillCursor);
                    }
                }
            }
            float wait = _won ? 1.8f : 1.4f;
            if (_finishTimer >= wait)
            {
                if (_won && _nextLevelZ > 0f)
                {
                    // on to the next level, as the game does: the cannon drives there, the camera after it
                    _phase = Phase.Driving;
                    StartDrive(0f, _nextLevelZ);
                    _hud.SetMeterVisible(false);
                }
                else
                {
                    End();
                }
            }
        }

        /// <summary>A tap on the HUD's speaker toggles the sound and is not a game touch.</summary>
        private bool TapsSoundButton()
        {
            if (!_hud.IsOnSoundButton(Input.mousePosition))
            {
                return (false);
            }
            _audio.SetMuted(!_audio.Muted);
            _hud.SetMuted(_audio.Muted);
            return (true);
        }

        private Gate[] _labelGates = new Gate[0];
        // an effects clock that never waits (puffs during the intro, before the game's clock starts)
        private float _fxTime;
        private float _cameraZ;
        private float _driveClock;
        private float _driveFrom;
        private float _driveTo;
        private float _driveStartX;
        // the road the drive's dust has covered so far: one burst per stretch, however fast the cannon goes
        private float _dustZ;

        /// <summary>The soldiers left on the level pop away with it, a few a frame, each in a small puff.</summary>
        private void PopCrowd()
        {
            CrowdState s = _state;
            int popped = 0;
            for (int i = 0; i < s.Count && popped < 10; i++)
            {
                if (s.Team[i] == CrowdState.NONE)
                {
                    continue;
                }
                if (s.Tunnel[i] <= 0f)
                {
                    _puffs.Burst(s.X[i], s.Z[i], PuffRenderer.CANCEL, _fxTime);
                }
                s.Kill(i);
                popped++;
            }
        }

        /// <summary>The level's props pop away one after another: a little swell, then down to nothing.</summary>
        private void PopLevel(float t)
        {
            for (int i = 0; i < _levelParts.Length; i++)
            {
                Transform part = _levelParts[i];
                if (part == null || !part.gameObject.activeSelf)
                {
                    continue;
                }
                float k = (t - Mathf.Min(i * 0.025f, 0.5f)) / 0.32f;
                if (k <= 0f)
                {
                    continue;
                }
                if (k >= 1f)
                {
                    part.gameObject.SetActive(false);
                    continue;
                }
                float size = k < 0.3f ? 1f + 0.15f * (k / 0.3f) : 1.15f * (1f - Ease((k - 0.3f) / 0.7f));
                part.localScale = _levelScales[i] * size;
            }
        }

        private ShaderWarmup _warmup;

        private void SetCrowdWarm(bool on)
        {
            _blue.Warm = on;
            _red.Warm = on;
            if (_champions != null)
            {
                _champions.Warm = on;
            }
            if (_redChampions != null)
            {
                _redChampions.Warm = on;
            }
        }

        private void StartDrive(float from, float to)
        {
            _driveClock = 0f;
            _driveFrom = from;
            _driveTo = to;
            _driveStartX = _cannon.X;
            _dustZ = from;
        }

        // smootherstep: eases in and out with no jerk at either end
        private static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return (t * t * t * (t * (t * 6f - 15f) + 10f));
        }

        /// <summary>
        /// The game's drive between levels (from its footage): the cannon rolls to the middle of its rail, drives off
        /// ahead of the camera (it climbs the screen), the camera eases after it and the cannon settles back on its rail
        /// at the bottom, two trails of dust behind its wheels.
        /// </summary>
        private void Drive(float dt)
        {
            if (_warmup != null)
            {
                if (!_warmup.Done)
                {
                    return;
                }
                _warmup = null;
                SetCrowdWarm(false);
            }
            _driveClock += dt;
            float t = _driveClock;
            bool leaving = _phase == Phase.Driving;
            // leaving: the level pops away and the hull turns along the lane before it drives off
            float start = leaving ? 0.8f : 0.35f;
            if (leaving)
            {
                PopLevel(t);
                PopCrowd();
                _cannon.HullYaw = 90f * Ease((t - 0.45f) / 0.3f);
            }
            _cannon.X = Mathf.Lerp(_driveStartX, 0f, Ease(t / 0.45f));
            float before = _cannon.DriveZ;
            // the intro: same start and end, but quicker through the middle than the camera, so it runs ahead and the
            // camera seems to follow it up (Ugo, 2026-12-10)
            float drive = Ease((t - start) / 1.6f);
            if (!leaving)
            {
                drive = Mathf.Lerp(drive, Ease(drive), 0.8f);
            }
            _cannon.DriveZ = Mathf.Lerp(_driveFrom, _driveTo, drive);
            _cameraZ = Mathf.Lerp(_driveFrom, _driveTo, Ease((t - start) / 2.15f));
            // there: the hull turns back across, onto its rail
            float arrive = start + 1.6f;
            if (t > arrive)
            {
                _cannon.HullYaw = 90f * (1f - Ease((t - arrive) / 0.35f));
            }
            float speed = (_cannon.DriveZ - before) / Mathf.Max(dt, 0.0001f);
            if (speed > 1.5f)
            {
                // one burst draws both wheels' lines over a stretch of road; at full speed a frame covers several
                while (_cannon.DriveZ - _dustZ >= PuffRenderer.DRIVE_DUST_STEP)
                {
                    _dustZ += PuffRenderer.DRIVE_DUST_STEP;
                    _puffs.WheelHalf = _cannon.WheelHalf;
                    _puffs.Burst(_cannon.X, _dustZ - 0.5f, PuffRenderer.DRIVE_DUST, _fxTime);
                }
            }
            else
            {
                _dustZ = _cannon.DriveZ;
            }

            if (t < start + 2.25f)
            {
                return;
            }
            _cannon.HullYaw = 0f;
            _cannon.DriveZ = _driveTo;
            _cameraZ = _driveTo;
            if (_phase == Phase.Intro)
            {
                _phase = Phase.Playing;
                _hud.ShowTutorial();
                _hud.SetMeterVisible(true);
                return;
            }
            // arrived: the next level waits, the hand shows how to play it, a tap opens the store
            _phase = Phase.Ended;
            _blockTapUntil = Time.unscaledTime + 0.6f;
            _hud.ShowNextLevel();
            LunaBridge.EndCardShown();
            LunaBridge.GameEnded();
        }

        private void End()
        {
            _phase = Phase.Ended;
            // a finger still held from the game must not open the store by itself
            _blockTapUntil = Time.unscaledTime + 0.6f;
            _hud.ShowEndCard(_won ? _winTitle : _failTitle);
            LunaBridge.EndCardShown();
            LunaBridge.GameEnded();
        }

        private void Draw()
        {
            if (!_drawCrowd)
            {
                return;
            }
            CrowdState s = _state;
            int count = s.Count;
            float now = _time;
            _puffs.Now = _fxTime;
            _blue.Clear();
            _red.Clear();
            if (_redChampions != null)
            {
                _redChampions.Clear();
            }
            if (_champions != null)
            {
                _champions.Clear();
            }
            for (int i = 0; i < count; i++)
            {
                byte team = s.Team[i];
                if (team == CrowdState.NONE || s.Tunnel[i] > 0f)
                {
                    continue;
                }
                // pops from nothing to its size in a few frames
                float age = now - s.Spawn[i];
                float pop = age >= POP_TIME ? 1f : age / POP_TIME;
                pop = 1f - (1f - pop) * (1f - pop);
                float scale = s.Size[i] * _soldierSize * pop;
                float stride = s.Kind[i] == CrowdState.GIANT ? STRIDE * 1.9f : STRIDE;
                float cycle = now / stride + s.Phase[i];
                cycle -= (int)cycle;
                if (team == CrowdState.BLUE)
                {
                    // fresh out of the cannon: white, back to blue in a quarter second; the champion always glows
                    float flash = age < FLASH_TIME ? 1f - age / FLASH_TIME : 0f;
                    // a gate's clone pops white, only a cannon shot glows gold (negative: Crowd.shader tells them apart)
                    flash = s.GateMask[i] != 0 ? -flash : flash;
                    if (s.Kind[i] == CrowdState.GIANT)
                    {
                        if (now >= _trailAt)
                        {
                            // white streaks on the sand behind it
                            _trailAt = now + 0.06f;
                            _puffs.Burst(s.X[i] + (Random.value - 0.5f) * 0.6f, s.Z[i] - 0.5f, PuffRenderer.SHOT, now);
                        }
                        if (_champions != null)
                        {
                            // the game's champion pops out white and turns gold; the brute is broader than a soldier
                            _champions.Add(s.X[i], s.Z[i], scale * CHAMPION_BODY, cycle, flash);
                            continue;
                        }
                    }
                    _blue.Add(s.X[i], s.Z[i], scale, cycle, flash);
                }
                else
                {
                    if (s.Kind[i] == CrowdState.GIANT && _redChampions != null)
                    {
                        _redChampions.Add(s.X[i], s.Z[i], scale * CHAMPION_BODY, cycle, 0f);
                        continue;
                    }
                    _red.Add(s.X[i], s.Z[i], scale, cycle, 0f);
                }
            }
            _blue.Flush();
            _red.Flush();
            if (_redChampions != null)
            {
                _redChampions.Flush();
            }
            if (_champions != null)
            {
                _champions.Flush();
            }
        }
    }
}
