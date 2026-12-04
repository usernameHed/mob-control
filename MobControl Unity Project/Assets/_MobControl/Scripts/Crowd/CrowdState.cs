namespace MobControl.Crowd
{
    /// <summary>
    /// Every soldier of both teams, as flat arrays (one per field) allocated once: in Luna each C# struct is a
    /// JavaScript object, so a crowd of objects would be garbage for the browser's collector on every frame, where a
    /// float array is one typed buffer. A dead soldier's slot is parked on a free list and reused by the next spawn.
    /// </summary>
    public sealed class CrowdState
    {
        public const byte NONE = 0;
        public const byte BLUE = 1;
        public const byte RED = 2;

        public const byte SOLDIER = 0;
        public const byte GIANT = 1;

        public readonly int Capacity;
        public readonly float[] X;
        public readonly float[] Z;
        // forward speed along the lane: positive up (blue), negative down (red); eases back to the team's run speed
        public readonly float[] VZ;
        public readonly float[] Hp;
        // when it appeared: the first tenths of a second it pops from nothing to its size
        public readonly float[] Spawn;
        // where it is in its run cycle, so a crowd does not march in lockstep
        public readonly float[] Phase;
        // 1 for a soldier, bigger for a giant
        public readonly float[] Size;
        public readonly byte[] Team;
        public readonly byte[] Kind;
        // one bit per gate it already went through: a clone is never multiplied again by the gate that made it
        public readonly int[] GateMask;
        // seconds left inside the pipe (0: on the lane); a soldier in the pipe is not drawn and meets nobody
        public readonly float[] Tunnel;

        // slots 0 to Count-1 may be alive; dead slots inside are on the free list
        public int Count;
        public int BlueAlive;
        public int RedAlive;

        private readonly int[] _free;
        private int _freeCount;

        public CrowdState(int capacity)
        {
            Capacity = capacity;
            X = new float[capacity];
            Z = new float[capacity];
            VZ = new float[capacity];
            Hp = new float[capacity];
            Spawn = new float[capacity];
            Phase = new float[capacity];
            Size = new float[capacity];
            Team = new byte[capacity];
            Kind = new byte[capacity];
            GateMask = new int[capacity];
            Tunnel = new float[capacity];
            _free = new int[capacity];
        }

        public int Alive(byte team)
        {
            return (team == BLUE ? BlueAlive : RedAlive);
        }

        /// <summary>The slot of the new soldier, or -1 when the crowd is full.</summary>
        public int Add(byte team, byte kind, float x, float z, float vz, float hp, float size, int gateMask, float now, float phase)
        {
            int i;
            if (_freeCount > 0)
            {
                _freeCount--;
                i = _free[_freeCount];
            }
            else
            {
                if (Count >= Capacity)
                {
                    return (-1);
                }
                i = Count;
                Count++;
            }
            X[i] = x;
            Z[i] = z;
            VZ[i] = vz;
            Hp[i] = hp;
            Spawn[i] = now;
            Phase[i] = phase;
            Size[i] = size;
            Team[i] = team;
            Kind[i] = kind;
            GateMask[i] = gateMask;
            Tunnel[i] = 0f;
            if (team == BLUE)
            {
                BlueAlive++;
            }
            else
            {
                RedAlive++;
            }
            return (i);
        }

        public void Kill(int i)
        {
            if (Team[i] == NONE)
            {
                return;
            }
            if (Team[i] == BLUE)
            {
                BlueAlive--;
            }
            else
            {
                RedAlive--;
            }
            Team[i] = NONE;
            _free[_freeCount] = i;
            _freeCount++;
        }

        public void Clear()
        {
            for (int i = 0; i < Count; i++)
            {
                Team[i] = NONE;
            }
            Count = 0;
            _freeCount = 0;
            BlueAlive = 0;
            RedAlive = 0;
        }
    }
}
