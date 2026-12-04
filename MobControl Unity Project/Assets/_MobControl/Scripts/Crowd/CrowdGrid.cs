namespace MobControl.Crowd
{
    /// <summary>
    /// A dense grid over the lane, rebuilt every step by counting sort (the Burst project's grid, in two dimensions):
    /// cell s holds the soldiers Sorted[CellStart[s]] to Sorted[CellStart[s + 1] - 1]. With a cell at least as wide as
    /// two soldiers, every contact is inside the 9 cells around a soldier. No allocation after the constructor.
    /// </summary>
    public sealed class CrowdGrid
    {
        public readonly int Cols;
        public readonly int Rows;
        public readonly float Cell;
        public readonly int[] CellStart;
        public readonly int[] Sorted;

        private readonly float _minX;
        private readonly float _minZ;
        private readonly int[] _cellOf;
        private readonly int[] _cursor;

        public CrowdGrid(float minX, float maxX, float minZ, float maxZ, float cell, int capacity)
        {
            _minX = minX;
            _minZ = minZ;
            Cell = cell;
            Cols = (int)((maxX - minX) / cell) + 1;
            Rows = (int)((maxZ - minZ) / cell) + 1;
            CellStart = new int[Cols * Rows + 1];
            _cursor = new int[Cols * Rows + 1];
            Sorted = new int[capacity];
            _cellOf = new int[capacity];
        }

        public int ColumnOf(float x)
        {
            int c = (int)((x - _minX) / Cell);
            return (c < 0 ? 0 : (c >= Cols ? Cols - 1 : c));
        }

        public int RowOf(float z)
        {
            int r = (int)((z - _minZ) / Cell);
            return (r < 0 ? 0 : (r >= Rows ? Rows - 1 : r));
        }

        public void Build(CrowdState s)
        {
            int cells = Cols * Rows;
            for (int c = 0; c <= cells; c++)
            {
                CellStart[c] = 0;
            }
            int count = s.Count;
            for (int i = 0; i < count; i++)
            {
                if (s.Team[i] == CrowdState.NONE || s.Tunnel[i] > 0f)
                {
                    _cellOf[i] = -1;
                    continue;
                }
                int cell = RowOf(s.Z[i]) * Cols + ColumnOf(s.X[i]);
                _cellOf[i] = cell;
                CellStart[cell + 1]++;
            }
            // CellStart[c] becomes where cell c begins
            for (int c = 1; c <= cells; c++)
            {
                CellStart[c] += CellStart[c - 1];
                _cursor[c] = CellStart[c];
            }
            _cursor[0] = 0;
            for (int i = 0; i < count; i++)
            {
                int cell = _cellOf[i];
                if (cell < 0)
                {
                    continue;
                }
                Sorted[_cursor[cell]] = i;
                _cursor[cell]++;
            }
        }
    }
}
