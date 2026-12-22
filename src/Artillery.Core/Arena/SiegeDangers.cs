namespace Artillery.Core;

/// <summary>What makes the maps dangerous by themselves: powder that blows up, heavy things that hang over people's heads,
/// and the outpost from which the besiegers come back when they hold it.</summary>
public sealed partial class SiegeMatch
{
    /// <summary>How much of the outpost the besiegers have, 0–1.</summary>
    public double OutpostTaken { get; private set; }
    /// <summary>Whose it is. It changes hands only when all of it is taken.</summary>
    public SiegeSide OutpostOf { get; private set; } = SiegeSide.Defence;
    public event Action<SiegeSide>? OutpostChanged;

    /// <summary>Things on their way: powder with a burning fuse, a bell in the air.</summary>
    private readonly List<(int Block, double In, Fighter By)> _soon = new();
    /// <summary>When what was used up is there again.</summary>
    private readonly List<(int Block, double In)> _back = new();
    /// <summary>Whoever is breaking things right now.</summary>
    private Fighter? _by;

    private void OnFell(int block, bool fell)
    {
        var b = World.Blocks[block];
        if (!fell || !(b.Hangs || b.Stuff == Stuff.Powder) || _by == null) return;
        _back.Add((block, b.Stuff == Stuff.Awning ? Balance.AwningBack : Balance.DangerBack));
        if (b.Stuff == Stuff.Powder) _soon.Add((block, Balance.PowderFuse, _by));
        else if (b.Heavy) _soon.Add((block, Math.Sqrt(2 * (b.Min.Y - Under(b)) / Balance.BodyGravity), _by));
    }

    /// <summary>The floor a hanging thing falls on.</summary>
    public double Under(Block b) => World.FloorAt(b.Middle.X, b.Middle.Z, b.Min.Y);

    private void Dangers()
    {
        for (int i = _soon.Count - 1; i >= 0; i--)
        {
            var (block, left, by) = _soon[i];
            if ((left -= Balance.Dt) > 0) { _soon[i] = (block, left, by); continue; }
            _soon.RemoveAt(i);
            var b = World.Blocks[block];
            if (b.Stuff == Stuff.Powder) Explode(b.Middle, by, Balance.PowderDamage, Balance.PowderRadius, Balance.PowderHurt, Balance.PowderHurtRadius);
            else Crush(b, by);
        }
        for (int i = _back.Count - 1; i >= 0; i--)
        {
            var (block, left) = _back[i];
            var b = World.Blocks[block];
            _back[i] = (block, left -= Balance.Dt);
            if (left > 0 || _fighters.Any(f => f.Alive && b.DistanceTo(f.Body.Feet with { Y = Math.Clamp(b.Middle.Y, f.Body.Feet.Y, f.Body.Feet.Y + f.Body.Height) }) < 1)) continue;
            // Nothing to stand on or to hang from
            if (!World.Held(block)) continue;
            _back.RemoveAt(i);
            World.Restore(block);
        }
    }

    /// <summary>Own people are spared as from any shot, but not whoever did it.</summary>
    private static bool Harms(Fighter by, Fighter e) => e.Alive && (e.Side != by.Side || e == by);

    private void Crush(Block b, Fighter by)
    {
        double floor = Under(b), reach = Math.Max(b.Size.X, b.Size.Z) / 2 + Balance.CrushReach;
        foreach (var e in _fighters)
            if (Harms(by, e) && Math.Abs(e.Body.Feet.Y - floor) < 1.5 && Vec3.HorizontalDistance(e.Body.Feet, b.Middle) < reach) Hit(e, by, Balance.CrushDamage, false);
    }

    /// <summary>For the bots: would setting this off now hurt an enemy, and not oneself?</summary>
    internal bool WorthIt(int block, Fighter f)
    {
        var b = World.Blocks[block];
        double reach = b.Heavy ? Math.Max(b.Size.X, b.Size.Z) / 2 + Balance.CrushReach * 0.7 : Balance.PowderHurtRadius * 0.6;
        double floor = b.Heavy ? Under(b) : b.Min.Y;
        if (Vec3.HorizontalDistance(f.Body.Feet, b.Middle) < (b.Heavy ? reach : Balance.PowderHurtRadius) + 1) return false;
        return _fighters.Any(e => e.Alive && e.Side != f.Side && Math.Abs(e.Body.Feet.Y - floor) < 2 && Vec3.HorizontalDistance(e.Body.Feet, b.Middle) < reach);
    }

    // ───────────── The outpost ─────────────

    public bool AtOutpost(Fighter f) => f.Alive && Math.Abs(f.Body.Feet.Y - World.OutpostNow.Y) < 2.5
        && Vec3.HorizontalDistance(f.Body.Feet, World.Outpost.At) < Balance.OutpostRadius;

    private void Outpost()
    {
        bool taking = _fighters.Any(f => f.Side == SiegeSide.Attack && AtOutpost(f)), holding = _fighters.Any(f => f.Side == SiegeSide.Defence && AtOutpost(f));
        if (taking && holding) return;
        bool up = taking || (!holding && OutpostOf == SiegeSide.Attack);
        // Left alone it goes back to whoever has it
        OutpostTaken = Math.Clamp(OutpostTaken + (up ? 1 : -1) * (taking || holding ? 1 : 0.5) * Balance.Dt / Balance.OutpostSeconds, 0, 1);
        var now = OutpostTaken >= 1 ? SiegeSide.Attack : OutpostTaken <= 0 ? SiegeSide.Defence : OutpostOf;
        if (now == OutpostOf) return;
        OutpostOf = now;
        OutpostChanged?.Invoke(now);
    }

    /// <summary>The besiegers come from the outpost while it is theirs and no defender stands in it.</summary>
    private IReadOnlyList<SpawnPoint> PlacesOf(SiegeSide side) => side == SiegeSide.Defence ? World.Defence
        : OutpostOf == SiegeSide.Attack && !_fighters.Any(f => f.Side == SiegeSide.Defence && AtOutpost(f)) ? World.Outpost.Spawns : World.Attack;
}
