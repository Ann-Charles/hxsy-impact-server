namespace Impact.Server.Domain;

// Current SMP2.0: two half-unit cells per world unit, four two-bit cells
// per byte. Main SMP tests 0x40, auxiliary FSMP tests 0x80, MSB first.
public sealed class SceneCollisionGrid
{
    private readonly byte[] cells;
    public short OriginX { get; }
    public short OriginY { get; }
    public ushort Width { get; }
    public ushort Height { get; }
    public byte BlockMask { get; }
    public SceneCollisionGrid(short originX, short originY, ushort width, ushort height,
        byte blockMask, ReadOnlySpan<byte> cells)
    {
        if (width == 0 || height == 0 || blockMask is not (0x40 or 0x80)
            || cells.Length != checked((int)width * height))
            throw new InvalidDataException("collision-grid-layout-unavailable");
        OriginX = originX; OriginY = originY; Width = width; Height = height;
        BlockMask = blockMask; this.cells = cells.ToArray();
    }
    public bool IsBlocked(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width * 2 || y >= Height * 2) return true;
        var index = x + y * Width * 2;
        return (cells[index >> 2] & (BlockMask >> (2 * (x & 3)))) != 0;
    }
}

// SceneQuery .58 1411FB6E0: original1 ID; 2/3 half-cell X bounds;
// 4/5 half-cell Y bounds; remaining values are row-major nonzero block bits.
public sealed class SceneCollisionPatch(uint id, int x, int y, int width, int height, IReadOnlyList<bool> cells)
{
    private readonly bool[] blockedCells = cells.Count == checked(width * height) && width >= 0 && height >= 0
        ? cells.ToArray() : throw new InvalidDataException("collision-dynamic-patch-layout-unavailable");
    public uint Id { get; } = id;
    public bool IsBlocked(int halfX, int halfY)
    {
        var dx = (long)halfX - x; var dy = (long)halfY - y;
        return dx >= 0 && dy >= 0 && dx < width && dy < height && blockedCells[checked((int)(dx + dy * width))];
    }
}

public sealed record SceneCollisionMove(ScenePoint Position, bool Blocked, string? Reason);

public sealed class SceneCollisionMap(SceneCollisionGrid grid, SceneCollisionGrid? auxiliary = null, IReadOnlyList<SceneCollisionPatch>? patches = null)
{
    private readonly SceneCollisionPatch[] dynamicPatches = patches?.ToArray() ?? [];
    public SceneCollisionGrid Grid { get; } = grid;
    public SceneCollisionGrid? Auxiliary { get; } = ValidateAuxiliary(grid, auxiliary);
    private static SceneCollisionGrid? ValidateAuxiliary(SceneCollisionGrid grid, SceneCollisionGrid? auxiliary)
    {
        ArgumentNullException.ThrowIfNull(grid);
        if (auxiliary is not null && (grid.OriginX != auxiliary.OriginX || grid.OriginY != auxiliary.OriginY
            || grid.Width != auxiliary.Width || grid.Height != auxiliary.Height))
            throw new InvalidDataException("collision-auxiliary-bounds-mismatch");
        return auxiliary;
    }
    public bool IsBlocked(ScenePoint point) => !float.IsFinite(point.X) || !float.IsFinite(point.Y)
        || Blocked((int)MathF.Floor((point.X - Grid.OriginX) * 2), (int)MathF.Floor((point.Y - Grid.OriginY) * 2));
    private bool Blocked(int x, int y) => Grid.IsBlocked(x, y) || Auxiliary?.IsBlocked(x, y) == true
        || dynamicPatches.Any(patch => patch.IsBlocked(x, y));

    // Exact grid traversal rather than fixed-distance endpoint sampling. At a
    // corner both touched neighbours participate, so diagonal corner cutting
    // and even a single half-cell wall cannot be skipped by a long knockback.
    public SceneCollisionMove ClipMove(ScenePoint from, ScenePoint target)
    {
        if (IsBlocked(from)) return new(from, true, "collision-source-blocked-or-outside");
        if (!float.IsFinite(target.X) || !float.IsFinite(target.Y))
            return new(from, true, "collision-target-not-finite");
        double dx = target.X - (double)from.X, dy = target.Y - (double)from.Y;
        if (dx == 0 && dy == 0) return new(from, false, null);
        int x = (int)Math.Floor((from.X - Grid.OriginX) * 2d), y = (int)Math.Floor((from.Y - Grid.OriginY) * 2d);
        var sx = Math.Sign(dx); var sy = Math.Sign(dy);
        var stepX = dx == 0 ? double.PositiveInfinity : .5 / Math.Abs(dx);
        var stepY = dy == 0 ? double.PositiveInfinity : .5 / Math.Abs(dy);
        var tx = dx == 0 ? double.PositiveInfinity : (Grid.OriginX + (x + (sx > 0 ? 1 : 0)) * .5 - from.X) / dx;
        var ty = dy == 0 ? double.PositiveInfinity : (Grid.OriginY + (y + (sy > 0 ? 1 : 0)) * .5 - from.Y) / dy;
        while (Math.Min(tx, ty) <= 1 + 1e-12)
        {
            var entry = Math.Min(1, Math.Min(tx, ty));
            if (Math.Abs(tx - ty) <= 1e-12)
            {
                if (Blocked(x + sx, y) || Blocked(x, y + sy) || Blocked(x + sx, y + sy)) return Stop(entry);
                x += sx; y += sy; tx += stepX; ty += stepY;
            }
            else if (tx < ty)
            {
                if (Blocked(x + sx, y)) return Stop(entry);
                x += sx; tx += stepX;
            }
            else
            {
                if (Blocked(x, y + sy)) return Stop(entry);
                y += sy; ty += stepY;
            }
        }
        return new(target, false, null);

        SceneCollisionMove Stop(double entry)
        {
            // Keep one native wire unit before the first barrier. Round toward
            // the source, never into the blocked cell after wire quantization.
            var t = Math.Max(0, entry - (1d / 16) / Math.Max(Math.Abs(dx), Math.Abs(dy)));
            var px = from.X + dx * t; var py = from.Y + dy * t;
            var position = new ScenePoint((float)((dx > 0 ? Math.Floor(px * 16 + 1e-9) : dx < 0 ? Math.Ceiling(px * 16 - 1e-9) : px * 16) / 16),
                (float)((dy > 0 ? Math.Floor(py * 16 + 1e-9) : dy < 0 ? Math.Ceiling(py * 16 - 1e-9) : py * 16) / 16));
            if (IsBlocked(position)) return new(from, true, "collision-wire-stop-blocked");
            return new(position, true, "collision-segment-blocked");
        }
    }
}
