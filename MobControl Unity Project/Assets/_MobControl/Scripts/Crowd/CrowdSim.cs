using UnityEngine;

namespace MobControl.Crowd
{
    /// <summary>
    /// One step of the crowd: run, keep apart from your own team, cancel with the other team one for one (a giant
    /// takes as many as its hit points), multiply through gates, hit the tower at the top, reach the cannon at the
    /// bottom. Plain loops over the CrowdState arrays and a grid rebuilt each step; what happened is reported through
    /// the callbacks so the game can draw puffs, play sounds and count. Nothing here touches a GameObject.
    /// </summary>
    public sealed class CrowdSim
    {
        public delegate void UnitEvent(float x, float z, byte team, byte kind);
        public delegate void GateEvent(int gateIndex, float x, float z, int clones);
        public delegate void HitEvent(float x, float z, int amount);

        public UnitEvent Died;
        public GateEvent GatePassed;
        public HitEvent TowerHit;
        public HitEvent CannonReached;
        // a soldier came out of the pipe (x, z, its size as the amount)
        public HitEvent TunnelExit;
        // a soldier went into the pipe (x, z of the mouth, its size as the amount)
        public HitEvent TunnelEnter;

        public readonly CrowdState State;
        public readonly GateDef[] Gates;

        public float LaneHalfWidth = 4.8f;
        public float CannonZ;
        // where the cannon is: red soldiers close to the bottom veer toward it, as attackers do
        public float CannonX;
        public float ChargeFromZ = 7f;
        // past the walls, blue soldiers head for the tower: the game's "next point of interest" pathing
        public float TowerX;
        public float HomeFromZ = 13.5f;
        public float TowerZ = 20f;
        public float BlueSpeed = 3.6f;
        public float RedSpeed = 2.4f;
        // half the width of a soldier at Size 1 (giants scale it)
        public float Radius = 0.28f;
        public float SoldierScale = 0.45f;
        // a giant's speed against a soldier's, both teams (the Game sets it from its Playground field)
        public float GiantPace = 0.5f;
        // a giant's collider against a soldier's (its drawn size is 3)
        public float GiantBody = 1.4f;
        // reds walking toward their line run this much faster above it: they come out of the tower and rush to it
        public float RedRush = 1.8f;
        // a red line the reds hold instead of advancing (z, and only left of RedHoldMaxX): the wall the game builds in
        // front of the gates so the pipe is the way through; float.MinValue = no line
        public float RedHoldZ = float.MinValue;
        public float RedHoldMaxX = 1.9f;
        // on its line the front still walks, slowly (x RedSpeed): stood still it looked stuck (Ugo, 2026-12-10)
        public float RedHoldCreep = 0.3f;
        // a champion reaching the tower hits for its hit points times this
        public float GiantTowerDamage = 1f;
        // how far a soldier is pushed at most in one step: a packed crowd settles instead of exploding
        public float MaxPush = 0.08f;
        // a soldier is only multiplied once it is on the lane, not while still popping out of the cannon
        public float GateMinZ = 1f;

        // the level's boxes (beams, pipe): soldiers slide around them
        private float[] _obstacleMinX = new float[0];
        private float[] _obstacleMaxX = new float[0];
        private float[] _obstacleMinZ = new float[0];
        private float[] _obstacleMaxZ = new float[0];
        private int _obstacleCount;
        // the level's attraction zones (AttractionPoint): x, z, radius, strength, teams
        private float[] _pointX = new float[0];
        private float[] _pointZ = new float[0];
        private float[] _pointRadius = new float[0];
        private float[] _pointStrength = new float[0];
        private float[] _pointStrengthAfter = new float[0];
        private int[] _pointTeams = new int[0];
        private int _pointCount;
        // the pipe: open at both ends, soldiers run through it hidden and come out the other end
        private bool _hasTunnel;
        private float _tunnelMinX;
        private float _tunnelMaxX;
        private float _tunnelZIn;
        private float _tunnelZOut;

        private readonly CrowdGrid _grid;
        private readonly float[] _pushX;
        private readonly float[] _pushZ;
        private readonly float[] _previousZ;
        private float _now;

        public CrowdSim(CrowdState state, GateDef[] gates, float laneHalfWidth, float minZ, float maxZ)
        {
            State = state;
            Gates = gates;
            LaneHalfWidth = laneHalfWidth;
            // cell = a champion and a soldier side by side (3.0 x 0.28 + 0.28 at scale 1, 1.12 m): every
            // contact stays within the 9 cells around a soldier
            _grid = new CrowdGrid(-laneHalfWidth - 1f, laneHalfWidth + 1f, minZ - 2f, maxZ + 2f, 1.15f, state.Capacity);
            _pushX = new float[state.Capacity];
            _pushZ = new float[state.Capacity];
            _previousZ = new float[state.Capacity];
        }

        /// <summary>The level's boxes, as minX, maxX, minZ, maxZ for each (four values per box).</summary>
        public void SetObstacles(float[] boxes)
        {
            _obstacleCount = boxes.Length / 4;
            _obstacleMinX = new float[_obstacleCount];
            _obstacleMaxX = new float[_obstacleCount];
            _obstacleMinZ = new float[_obstacleCount];
            _obstacleMaxZ = new float[_obstacleCount];
            for (int i = 0; i < _obstacleCount; i++)
            {
                _obstacleMinX[i] = boxes[i * 4];
                _obstacleMaxX[i] = boxes[i * 4 + 1];
                _obstacleMinZ[i] = boxes[i * 4 + 2];
                _obstacleMaxZ[i] = boxes[i * 4 + 3];
            }
        }

        /// <summary>
        /// Walls for one team only (TeamWall): centre, half sizes on the ground, the turn round y as cos/sin, the teams
        /// it stops (1 blue, 2 red, 3 both).
        /// </summary>
        public void SetTeamWalls(float[] x, float[] z, float[] halfX, float[] halfZ, float[] cos, float[] sin, int[] teams)
        {
            _wallCount = x.Length;
            _wallX = x;
            _wallZ = z;
            _wallHalfX = halfX;
            _wallHalfZ = halfZ;
            _wallCos = cos;
            _wallSin = sin;
            _wallTeams = teams;
        }

        private int _wallCount;
        private float[] _wallX;
        private float[] _wallZ;
        private float[] _wallHalfX;
        private float[] _wallHalfZ;
        private float[] _wallCos;
        private float[] _wallSin;
        private int[] _wallTeams;

        /// <summary>A soldier inside a wall of its team is moved out through the nearest side, in the wall's own frame.</summary>
        private void LeaveTeamWalls(int i, byte team)
        {
            CrowdState s = State;
            int bit = team == CrowdState.BLUE ? 1 : 2;
            float r = RadiusOf(i);
            for (int w = 0; w < _wallCount; w++)
            {
                if ((_wallTeams[w] & bit) == 0)
                {
                    continue;
                }
                float dx = s.X[i] - _wallX[w];
                float dz = s.Z[i] - _wallZ[w];
                float c = _wallCos[w];
                float n = _wallSin[w];
                // into the wall's frame (Unity turns +y clockwise seen from above)
                float lx = dx * c - dz * n;
                float lz = dx * n + dz * c;
                float ox = _wallHalfX[w] + r - Mathf.Abs(lx);
                float oz = _wallHalfZ[w] + r - Mathf.Abs(lz);
                if (ox <= 0f || oz <= 0f)
                {
                    continue;
                }
                if (ox < oz)
                {
                    lx += lx < 0f ? -ox : ox;
                }
                else
                {
                    lz += lz < 0f ? -oz : oz;
                }
                s.X[i] = _wallX[w] + lx * c + lz * n;
                s.Z[i] = _wallZ[w] - lx * n + lz * c;
            }
        }

        /// <summary>The level's attraction zones: a soldier of the zone's teams inside it, before its point, steers to it.</summary>
        public void SetPoints(float[] x, float[] z, float[] radius, float[] strength, int[] teams, float[] after)
        {
            _pointCount = x.Length;
            _pointX = x;
            _pointZ = z;
            _pointRadius = radius;
            _pointStrength = strength;
            _pointStrengthAfter = after;
            _pointTeams = teams;
        }

        /// <summary>The pipe's footprint: blue soldiers enter at zIn and leave at zOut, red ones the other way.</summary>
        public void SetTunnel(float minX, float maxX, float zIn, float zOut)
        {
            _hasTunnel = true;
            _tunnelMinX = minX;
            _tunnelMaxX = maxX;
            _tunnelZIn = zIn;
            _tunnelZOut = zOut;
        }

        /// <summary>A soldier put on the lane by the game (the cannon, a wave): the slot, or -1 when full.</summary>
        public int Spawn(byte team, byte kind, float x, float z, float vz, float hp, float size, float now)
        {
            int i = State.Add(team, kind, x, z, vz, hp, size, 0, now, Random.value);
            if (i >= 0)
            {
                // a fresh soldier has not crossed anything yet
                _previousZ[i] = z;
            }
            return (i);
        }

        public float RadiusOf(int i)
        {
            // a giant is drawn three times a soldier but jostles like a big soldier (Ugo, 2026-12-06): champions can
            // walk close together instead of filling the corridor
            float size = State.Size[i];
            return (Radius * (size > 1.5f ? GiantBody : size) * SoldierScale);
        }

        public void Step(float dt, float now)
        {
            _now = now;
            _dt = dt;
            Move(dt);
            _grid.Build(State);
            Contacts();
            ApplyPushes();
            PassGates();
            Ends();
        }

        private void Move(float dt)
        {
            CrowdState s = State;
            int count = s.Count;
            float ease = dt * 5f;
            if (ease > 1f)
            {
                ease = 1f;
            }
            for (int i = 0; i < count; i++)
            {
                byte team = s.Team[i];
                if (team == CrowdState.NONE)
                {
                    continue;
                }
                _previousZ[i] = s.Z[i];
                if (s.Tunnel[i] > 0f)
                {
                    // inside the pipe: straight along it, out at the far end when the time is up
                    s.Tunnel[i] -= dt;
                    s.Z[i] += s.VZ[i] * dt;
                    if (s.Tunnel[i] <= 0f)
                    {
                        s.Tunnel[i] = 0f;
                        bool up = team == CrowdState.BLUE;
                        s.Z[i] = (up ? _tunnelZOut : _tunnelZIn) + (up ? 0.35f : -0.35f);
                        s.X[i] = (_tunnelMinX + _tunnelMaxX) * 0.5f + (s.Phase[i] - 0.5f) * 0.5f;
                        // out with a jump forward
                        s.VZ[i] = (up ? 1f : -1f) * (up ? BlueSpeed : RedSpeed) * 1.6f;
                        if (TunnelExit != null)
                        {
                            TunnelExit(s.X[i], s.Z[i], (int)s.Size[i]);
                        }
                    }
                    continue;
                }
                float target = team == CrowdState.BLUE ? BlueSpeed : -RedSpeed;
                if (team == CrowdState.RED && RedHoldZ > float.MinValue && s.Z[i] > RedHoldZ + 0.5f && s.X[i] < RedHoldMaxX)
                {
                    target *= RedRush;
                }
                if (team == CrowdState.RED && s.Z[i] <= RedHoldZ && s.X[i] < RedHoldMaxX)
                {
                    // on the line: a slow press down, a wall that the stream has to chew through
                    target *= RedHoldCreep;
                }
                // a giant lumbers: half a soldier's pace (Ugo, 2026-12-05: they ran too fast)
                if (s.Kind[i] == CrowdState.GIANT)
                {
                    target *= GiantPace;
                }
                s.VZ[i] += (target - s.VZ[i]) * ease;
                s.Z[i] += s.VZ[i] * dt;
                if (_pointCount > 0)
                {
                    Attract(i, team, dt);
                }
                if (team == CrowdState.RED && s.Z[i] < ChargeFromZ)
                {
                    // the closer to the cannon, the harder they aim at it
                    float pull = (1f - s.Z[i] / ChargeFromZ) * 0.9f * dt;
                    s.X[i] += (CannonX - s.X[i]) * (pull > 1f ? 1f : pull);
                }
                if (_hasTunnel && EnterTunnel(i, team))
                {
                    continue;
                }
                float limit = LaneHalfWidth - RadiusOf(i);
                if (s.X[i] > limit)
                {
                    s.X[i] = limit;
                }
                else if (s.X[i] < -limit)
                {
                    s.X[i] = -limit;
                }
                if (_obstacleCount > 0)
                {
                    LeaveObstacles(i, dt);
                }
                if (_wallCount > 0)
                {
                    LeaveTeamWalls(i, team);
                }
            }
        }

        /// <summary>
        /// The strongest zone this soldier is in pulls it sideways toward the zone's point, harder near the point; a
        /// soldier already past the point (beyond it in its running direction) is left alone.
        /// </summary>
        private void Attract(int i, byte team, float dt)
        {
            CrowdState s = State;
            int mask = team == CrowdState.BLUE ? 1 : 2;
            float x = s.X[i];
            float z = s.Z[i];
            float best = 0f;
            float targetX = x;
            for (int p = 0; p < _pointCount; p++)
            {
                if ((_pointTeams[p] & mask) == 0)
                {
                    continue;
                }
                float dz = _pointZ[p] - z;
                // past the point: blues carry on; reds feel the point's "after" strength, halved (0: they carry on)
                bool past = team == CrowdState.BLUE ? dz < 0f : dz > 0f;
                float strength = _pointStrength[p];
                if (past)
                {
                    if (team == CrowdState.BLUE || _pointStrengthAfter[p] <= 0f)
                    {
                        continue;
                    }
                    strength = _pointStrengthAfter[p] * 0.5f;
                }
                float dx = _pointX[p] - x;
                float r = _pointRadius[p];
                float sq = dx * dx + dz * dz;
                if (sq >= r * r)
                {
                    continue;
                }
                float closeness = 1f - Mathf.Sqrt(sq) / r;
                float pull = strength * (0.35f + closeness);
                if (pull > best)
                {
                    best = pull;
                    targetX = _pointX[p];
                }
            }
            if (best > 0f)
            {
                float k = best * 2f * dt;
                s.X[i] += (targetX - x) * (k > 1f ? 1f : k);
            }
        }

        /// <summary>A soldier at the pipe's mouth, going its way, goes in: hidden, twice as fast, out the far end.</summary>
        private bool EnterTunnel(int i, byte team)
        {
            // only the player's soldiers use the pipe; reds walk round it
            if (team != CrowdState.BLUE)
            {
                return (false);
            }
            CrowdState s = State;
            // the pipe's box is the whole corridor between its beams: a soldier reaching the mouth anywhere in it goes
            // in (a narrower mouth left the others pushed back out of the box, stuck at the entrance)
            float x = s.X[i];
            float centre = (_tunnelMinX + _tunnelMaxX) * 0.5f;
            if (Mathf.Abs(x - centre) > (_tunnelMaxX - _tunnelMinX) * 0.5f + RadiusOf(i))
            {
                return (false);
            }
            float z = s.Z[i];
            bool up = team == CrowdState.BLUE;
            float mouth = up ? _tunnelZIn : _tunnelZOut;
            float distance = up ? mouth - z : z - mouth;
            // a big one (the champion) is stopped by the walls further out: the mouth reaches it there
            float reach = 0.4f + RadiusOf(i);
            if (distance > reach || distance < -0.3f || (up ? s.VZ[i] <= 0f : s.VZ[i] >= 0f))
            {
                return (false);
            }
            float length = _tunnelZOut - _tunnelZIn;
            // a little faster than on foot, not a teleport: the game's soldiers take their time in the pipe
            float speed = (up ? BlueSpeed : RedSpeed) * 1.3f;
            s.VZ[i] = up ? speed : -speed;
            s.Z[i] = mouth;
            s.X[i] = (_tunnelMinX + _tunnelMaxX) * 0.5f;
            s.Tunnel[i] = length / speed;
            if (TunnelEnter != null)
            {
                TunnelEnter(s.X[i], mouth, (int)s.Size[i]);
            }
            return (true);
        }

        /// <summary>A soldier inside a box is moved out through its nearest face: it slides along the wall.</summary>
        private void LeaveObstacles(int i, float dt)
        {
            CrowdState s = State;
            float r = RadiusOf(i);
            float x = s.X[i];
            float z = s.Z[i];
            for (int o = 0; o < _obstacleCount; o++)
            {
                float left = x - (_obstacleMinX[o] - r);
                float right = (_obstacleMaxX[o] + r) - x;
                float back = z - (_obstacleMinZ[o] - r);
                float front = (_obstacleMaxZ[o] + r) - z;
                if (left <= 0f || right <= 0f || back <= 0f || front <= 0f)
                {
                    continue;
                }
                // the smallest overlap is the way out
                float smallest = left;
                int way = 0;
                if (right < smallest) { smallest = right; way = 1; }
                if (back < smallest) { smallest = back; way = 2; }
                if (front < smallest) { smallest = front; way = 3; }
                if (way == 0) { x -= left; }
                else if (way == 1) { x += right; }
                else
                {
                    // ran into the end of a wall: slow down and slide toward its nearer side
                    if (way == 2) { z -= back; if (s.VZ[i] > 0f) { s.VZ[i] *= 0.3f; } }
                    else { z += front; if (s.VZ[i] < 0f) { s.VZ[i] *= 0.3f; } }
                    float middle = (_obstacleMinX[o] + _obstacleMaxX[o]) * 0.5f;
                    x += (x < middle ? -1.6f : 1.6f) * dt;
                }
            }
            s.X[i] = x;
            s.Z[i] = z;
        }

        /// <summary>Same team: pushed apart (Jacobi: everyone reads the old positions, the pushes apply after).
        /// Other team: both lose hit points, the weaker dies; each pair is handled once, from its lower index.</summary>
        private void Contacts()
        {
            CrowdState s = State;
            int count = s.Count;
            int cols = _grid.Cols;
            int rows = _grid.Rows;
            int[] cellStart = _grid.CellStart;
            int[] sorted = _grid.Sorted;
            for (int i = 0; i < count; i++)
            {
                _pushX[i] = 0f;
                _pushZ[i] = 0f;
            }
            for (int i = 0; i < count; i++)
            {
                byte team = s.Team[i];
                if (team == CrowdState.NONE || s.Tunnel[i] > 0f)
                {
                    continue;
                }
                float xi = s.X[i];
                float zi = s.Z[i];
                float ri = RadiusOf(i);
                int column = _grid.ColumnOf(xi);
                int row = _grid.RowOf(zi);
                int c0 = column > 0 ? column - 1 : 0;
                int c1 = column < cols - 1 ? column + 1 : cols - 1;
                int r0 = row > 0 ? row - 1 : 0;
                int r1 = row < rows - 1 ? row + 1 : rows - 1;
                for (int r = r0; r <= r1; r++)
                {
                    for (int c = c0; c <= c1; c++)
                    {
                        int cell = r * cols + c;
                        int end = cellStart[cell + 1];
                        for (int k = cellStart[cell]; k < end; k++)
                        {
                            int j = sorted[k];
                            if (j == i)
                            {
                                continue;
                            }
                            byte other = s.Team[j];
                            if (other == CrowdState.NONE)
                            {
                                continue;
                            }
                            float dx = xi - s.X[j];
                            float dz = zi - s.Z[j];
                            float reach = ri + RadiusOf(j);
                            float sq = dx * dx + dz * dz;
                            if (sq >= reach * reach)
                            {
                                continue;
                            }
                            if (other == team)
                            {
                                float d = Mathf.Sqrt(sq);
                                float overlap = reach - d;
                                float nx;
                                float nz;
                                if (d > 0.0001f)
                                {
                                    nx = dx / d;
                                    nz = dz / d;
                                }
                                else
                                {
                                    // two soldiers on the same spot (a fresh clone): split them sideways
                                    nx = (i & 1) == 0 ? 1f : -1f;
                                    nz = 0f;
                                }
                                // the lighter one moves the most; a champion ploughs through soldiers, they part around it
                                float share = s.Size[i] > s.Size[j] * 1.5f ? 0f : s.Size[i] * 1.5f < s.Size[j] ? 1f : s.Size[j] / (s.Size[i] + s.Size[j]);
                                _pushX[i] += nx * overlap * share;
                                _pushZ[i] += nz * overlap * share;
                            }
                            else if (i < j)
                            {
                                Fight(i, j);
                                if (s.Team[i] == CrowdState.NONE)
                                {
                                    // this one is gone: nothing more to check for it
                                    r = r1 + 1;
                                    c = c1 + 1;
                                    break;
                                }
                            }
                        }
                    }
                }
            }
        }

        // how long two soldiers wrestle before one goes: the game's fronts hold a moment and the crowd piles up behind
        private const float GRAPPLE_TIME = 0.16f;
        private float _dt;

        /// <summary>Blue meets red: both stop and lean on each other, the weaker dies after GRAPPLE_TIME of contact (a
        /// champion wears several down at once). The ones behind bump into the stalled front: the game's "bouchon".</summary>
        private void Fight(int a, int b)
        {
            CrowdState s = State;
            // the two push off each other a little and lose their run: the fight holds the line
            float dx = s.X[a] - s.X[b];
            float dz = s.Z[a] - s.Z[b];
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            float overlap = RadiusOf(a) + RadiusOf(b) - d;
            if (d > 0.0001f && overlap > 0f)
            {
                _pushX[a] += dx / d * overlap * 0.5f;
                _pushZ[a] += dz / d * overlap * 0.5f;
                _pushX[b] -= dx / d * overlap * 0.5f;
                _pushZ[b] -= dz / d * overlap * 0.5f;
            }
            // a softer check than a full stop (Ugo: the jam slowed them too much)
            s.VZ[a] *= 0.55f;
            s.VZ[b] *= 0.55f;
            float weaker = s.Hp[a] < s.Hp[b] ? s.Hp[a] : s.Hp[b];
            float damage = _dt / GRAPPLE_TIME;
            if (damage > weaker)
            {
                damage = weaker;
            }
            s.Hp[a] -= damage;
            s.Hp[b] -= damage;
            if (s.Hp[a] <= 0f)
            {
                Die(a);
            }
            if (s.Hp[b] <= 0f)
            {
                Die(b);
            }
        }

        private void Die(int i)
        {
            CrowdState s = State;
            if (Died != null)
            {
                Died(s.X[i], s.Z[i], s.Team[i], s.Kind[i]);
            }
            s.Kill(i);
        }

        private void ApplyPushes()
        {
            CrowdState s = State;
            int count = s.Count;
            float max = MaxPush;
            for (int i = 0; i < count; i++)
            {
                if (s.Team[i] == CrowdState.NONE || s.Tunnel[i] > 0f)
                {
                    continue;
                }
                float px = _pushX[i];
                float pz = _pushZ[i];
                float sq = px * px + pz * pz;
                if (sq > max * max)
                {
                    float k = max / Mathf.Sqrt(sq);
                    px *= k;
                    pz *= k;
                }
                s.X[i] += px;
                s.Z[i] += pz;
            }
        }

        private void PassGates()
        {
            CrowdState s = State;
            int count = s.Count;
            for (int g = 0; g < Gates.Length; g++)
            {
                GateDef gate = Gates[g];
                int clones = gate.Clones;
                if (clones <= 0)
                {
                    continue;
                }
                for (int i = 0; i < count; i++)
                {
                    if (s.Team[i] != CrowdState.BLUE || (s.GateMask[i] & gate.Bit) != 0 || s.Tunnel[i] > 0f)
                    {
                        continue;
                    }
                    if (_previousZ[i] >= gate.Z || s.Z[i] < gate.Z || _previousZ[i] < GateMinZ)
                    {
                        continue;
                    }
                    float dx = s.X[i] - gate.X;
                    if (dx < -gate.HalfWidth || dx > gate.HalfWidth)
                    {
                        continue;
                    }
                    s.GateMask[i] |= gate.Bit;
                    int made = 0;
                    for (int n = 0; n < clones; n++)
                    {
                        float spread = RadiusOf(i) * 2.2f;
                        float x = s.X[i] + (Random.value - 0.5f) * spread * 2f;
                        float z = s.Z[i] + Random.value * spread;
                        int j = s.Add(CrowdState.BLUE, s.Kind[i], x, z, s.VZ[i], s.Hp[i], s.Size[i], s.GateMask[i], _now, Random.value);
                        if (j < 0)
                        {
                            break;
                        }
                        // a clone born past the gate must not be counted as crossing it again
                        _previousZ[j] = z;
                        made++;
                    }
                    if (GatePassed != null)
                    {
                        GatePassed(g, s.X[i], gate.Z, made);
                    }
                }
            }
        }

        /// <summary>Blue soldiers reaching the tower's line hit it (a giant for its hit points), red ones reaching the
        /// cannon's line are through the defence. Both leave the lane.</summary>
        private void Ends()
        {
            CrowdState s = State;
            int count = s.Count;
            for (int i = 0; i < count; i++)
            {
                byte team = s.Team[i];
                if (s.Tunnel[i] > 0f)
                {
                    continue;
                }
                if (team == CrowdState.BLUE)
                {
                    if (s.Z[i] >= TowerZ)
                    {
                        int amount = s.Kind[i] == CrowdState.GIANT ? Mathf.CeilToInt(s.Hp[i] * GiantTowerDamage) : 1;
                        float x = s.X[i];
                        s.Kill(i);
                        if (TowerHit != null)
                        {
                            TowerHit(x, TowerZ, amount);
                        }
                    }
                }
                else if (team == CrowdState.RED)
                {
                    if (s.Z[i] <= CannonZ)
                    {
                        int amount = s.Kind[i] == CrowdState.GIANT ? 3 : 1;
                        float x = s.X[i];
                        s.Kill(i);
                        if (CannonReached != null)
                        {
                            CannonReached(x, CannonZ, amount);
                        }
                    }
                }
            }
        }
    }
}
