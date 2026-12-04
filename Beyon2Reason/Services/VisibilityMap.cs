namespace Beyon2Reason.Services;

/// <summary>
/// What each team knows about the map, on the coarse navigation cells (32 world units): never seen, seen before, covered by radar
/// (anonymous dots only), or visible right now. It is rebuilt every few ticks from the finished living units of the team: each unit
/// can see as far as its sight range and detect as far as its radar range. A cell that was ever visible stays "explored".
/// Everything is derived from the state of the world, so it is deterministic.
/// </summary>
public sealed class VisibilityMap
{
    public const byte Unexplored = 0;
    public const byte Explored = 1;
    public const byte Radar = 2;
    public const byte Visible = 3;

    readonly NavigationGrid _grid;
    readonly Dictionary<int, TeamLayer> _layerOfTeam = new();

    sealed class TeamLayer
    {
        public required byte[] StateOfCell { get; init; }
        public required bool[] WasEverVisible { get; init; }
        public required float[] SightRangeOfCell { get; init; }
        public required float[] RadarRangeOfCell { get; init; }
    }

    public VisibilityMap(NavigationGrid grid, IEnumerable<int> teams)
    {
        _grid = grid;
        foreach (int team in teams)
        {
            _layerOfTeam[team] = new TeamLayer
            {
                StateOfCell = new byte[grid.CellCount],
                WasEverVisible = new bool[grid.CellCount],
                SightRangeOfCell = new float[grid.CellCount],
                RadarRangeOfCell = new float[grid.CellCount],
            };
        }
    }

    public int ColumnCount => _grid.ColumnCount;
    public int RowCount => _grid.RowCount;
    public bool Tracks(int team) => _layerOfTeam.ContainsKey(team);
    public IEnumerable<int> Teams => _layerOfTeam.Keys;

    /// <summary>Starts a new round for a team: forget what its units could see until now (what was explored is kept).</summary>
    public void BeginUpdate(int team)
    {
        var layer = _layerOfTeam[team];
        Array.Clear(layer.SightRangeOfCell);
        Array.Clear(layer.RadarRangeOfCell);
    }

    /// <summary>One finished living unit of the team. Units in the same cell are merged: the cell keeps the largest ranges.</summary>
    public void AddSource(int team, float positionX, float positionY, float sightRange, float radarRange)
    {
        var layer = _layerOfTeam[team];
        int cellIndex = _grid.CellIndexAt(positionX, positionY);
        if (sightRange > layer.SightRangeOfCell[cellIndex])
            layer.SightRangeOfCell[cellIndex] = sightRange;
        if (radarRange > layer.RadarRangeOfCell[cellIndex])
            layer.RadarRangeOfCell[cellIndex] = radarRange;
    }

    /// <summary>Works out the states of the team from the sources that were added: radar first, then sight (which wins), then memory.</summary>
    public void EndUpdate(int team)
    {
        var layer = _layerOfTeam[team];
        Array.Clear(layer.StateOfCell);

        for (int cellIndex = 0; cellIndex < layer.RadarRangeOfCell.Length; cellIndex++)
        {
            if (layer.RadarRangeOfCell[cellIndex] > 0)
                Stamp(layer.StateOfCell, cellIndex, layer.RadarRangeOfCell[cellIndex], Radar);
        }
        for (int cellIndex = 0; cellIndex < layer.SightRangeOfCell.Length; cellIndex++)
        {
            if (layer.SightRangeOfCell[cellIndex] > 0)
                Stamp(layer.StateOfCell, cellIndex, layer.SightRangeOfCell[cellIndex], Visible);
        }

        for (int cellIndex = 0; cellIndex < layer.StateOfCell.Length; cellIndex++)
        {
            if (layer.StateOfCell[cellIndex] == Visible)
                layer.WasEverVisible[cellIndex] = true;
            else if (layer.StateOfCell[cellIndex] == Unexplored && layer.WasEverVisible[cellIndex])
                layer.StateOfCell[cellIndex] = Explored;
        }
    }

    /// <summary>Raises every cell whose centre is within <paramref name="range"/> of the centre of the source cell to at least <paramref name="state"/>.</summary>
    void Stamp(byte[] stateOfCell, int sourceCellIndex, float range, byte state)
    {
        int sourceColumn = sourceCellIndex % _grid.ColumnCount;
        int sourceRow = sourceCellIndex / _grid.ColumnCount;
        int cellsAround = (int)MathF.Ceiling(range / _grid.CellSize);
        float squaredRange = range * range;

        for (int row = Math.Max(sourceRow - cellsAround, 0); row <= Math.Min(sourceRow + cellsAround, _grid.RowCount - 1); row++)
        {
            float offsetY = (row - sourceRow) * _grid.CellSize;
            for (int column = Math.Max(sourceColumn - cellsAround, 0); column <= Math.Min(sourceColumn + cellsAround, _grid.ColumnCount - 1); column++)
            {
                float offsetX = (column - sourceColumn) * _grid.CellSize;
                if (offsetX * offsetX + offsetY * offsetY > squaredRange)
                    continue;

                int cellIndex = row * _grid.ColumnCount + column;
                if (stateOfCell[cellIndex] < state)
                    stateOfCell[cellIndex] = state;
            }
        }
    }

    public byte StateOfCell(int team, int cellIndex) => _layerOfTeam[team].StateOfCell[cellIndex];

    public byte StateAt(int team, float positionX, float positionY) => _layerOfTeam[team].StateOfCell[_grid.CellIndexAt(positionX, positionY)];

    /// <summary>Two bits per cell, row by row, cell k in bits 2·(k mod 4) of byte k / 4; as base64 text.</summary>
    public string EncodeBase64(int team)
    {
        var stateOfCell = _layerOfTeam[team].StateOfCell;
        var packed = new byte[(stateOfCell.Length + 3) / 4];
        for (int cellIndex = 0; cellIndex < stateOfCell.Length; cellIndex++)
            packed[cellIndex / 4] |= (byte)(stateOfCell[cellIndex] << (2 * (cellIndex % 4)));
        return Convert.ToBase64String(packed);
    }
}
