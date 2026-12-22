namespace Artillery.Core;

/// <summary>Riding and Retreating: in the truck, there and back home.</summary>
public enum SquadState : byte { Riding, Marching, Searching, Assaulting, Retreating }

public enum HireResult { Ok, NotEnoughCoins, Limit, NoTarget, Busy }

public sealed class SquadSoldier
{
    public Vec2 Position { get; internal set; }
    public double Hp { get; internal set; }
    public bool Alive => Hp > 0;
}

/// <summary>
/// Hired infantry. The player only picks the circle; the squad walks there, finds the castle and attacks on its own.
/// When nobody is left in its circle it goes for the nearest enemy one.
/// </summary>
public sealed class Squad
{
    public int Id { get; }
    public int OwnerId { get; }
    public SquadKind Kind { get; }
    public SquadDef Def => Balance.Squad(Kind);
    public SquadState State { get; internal set; }
    /// <summary>The circle it goes to; −1 for enemies who see the squad but not its orders.</summary>
    public int SpotIndex { get; internal set; }
    public IReadOnlyList<SquadSoldier> Men { get; }
    public bool InTruck => State is SquadState.Riding or SquadState.Retreating;
    internal double Speed => InTruck ? Balance.TruckSpeed : Def.Speed;
    public int MenLeft => Men.Count(m => m.Alive);

    /// <summary>The middle of the living men.</summary>
    public Vec2 Position
    {
        get
        {
            var sum = new Vec2(0, 0);
            int n = 0;
            foreach (var m in Men) if (m.Alive) { sum += m.Position; n++; }
            return n == 0 ? Men[0].Position : sum * (1.0 / n);
        }
    }

    // Server only
    /// <summary>Where the formation should be; the men walk after it.</summary>
    internal Vec2 Lead;
    internal Vec2 Facing = new(0, -1);
    internal IReadOnlyList<Vec2> Path = [];
    internal int PathAt;
    internal double SearchLeft, VolleyLeft;
    internal readonly HashSet<int> SeenBy = [];
    /// <summary>m/s; the gunners lead a moving target by it.</summary>
    internal Vec2 Velocity;

    public Squad(int id, int ownerId, SquadKind kind, int spotIndex)
    {
        (Id, OwnerId, Kind, SpotIndex) = (id, ownerId, kind, spotIndex);
        Men = Enumerable.Range(0, Def.Men).Select(_ => new SquadSoldier { Hp = Def.ManHp }).ToList();
    }

    /// <summary>Place of a man around <see cref="Lead"/>: two files on the march (and on the truck's benches), one line under the walls.</summary>
    internal Vec2 PlaceOf(int man)
    {
        var right = new Vec2(-Facing.Z, Facing.X);
        double gap = InTruck ? 1.2 : Balance.SquadSpacing;
        if (State == SquadState.Assaulting) return Lead + right * ((man - (Men.Count - 1) / 2.0) * gap);
        return Lead + right * ((man % 2 - 0.5) * gap) - Facing * ((man / 2 - (Men.Count - 1) / 2 / 2.0) * gap);
    }

    public SquadSnapshot Snapshot(bool orders) => new(Id, OwnerId, Kind, State, orders ? SpotIndex : -1,
        Men.Select(m => new ManSnapshot((float)m.Position.X, (float)m.Position.Z, m.Alive)).ToArray());

    /// <summary>Replica: the squad as the server last sent it.</summary>
    internal void Apply(SquadSnapshot s)
    {
        State = s.State;
        SpotIndex = s.SpotIndex;
        for (int i = 0; i < Men.Count && i < s.Men.Length; i++)
        {
            Men[i].Position = new Vec2(s.Men[i].X, s.Men[i].Z);
            Men[i].Hp = s.Men[i].Alive ? Def.ManHp : 0;
        }
    }
}

public readonly record struct ManSnapshot(float X, float Z, bool Alive);

public sealed record SquadSnapshot(int Id, int OwnerId, SquadKind Kind, SquadState State, int SpotIndex, ManSnapshot[] Men);
