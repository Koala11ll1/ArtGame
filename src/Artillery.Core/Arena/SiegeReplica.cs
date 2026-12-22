namespace Artillery.Core;

/// <summary>
/// The siege on a client of a networked game. The server decides everything; here the own fighter moves at once by the
/// same rules and is put right when the server answers, and the others are shown a moment late, between two of its messages.
/// </summary>
public sealed partial class SiegeMatch
{
    /// <summary>Ticks the others are shown behind the newest message, so that a late one does not make them jump.</summary>
    private const int ShownBehind = 6;
    private const int KeptStates = 16, KeptOrders = 180;

    /// <summary>The client's own fighter in a replica, −1 where the rules are decided.</summary>
    public int You { get; } = -1;
    public bool IsReplica => You >= 0;
    /// <summary>The moment the others are shown at.</summary>
    public double Shown { get; private set; } = -1;
    /// <summary>How far the server has just put the own fighter somewhere else; the view may take it back slowly. Taken once.</summary>
    public Vec3 TakeSlip()
    {
        var s = _slip;
        _slip = Vec3.Zero;
        return s;
    }

    private readonly List<SiegeState> _states = new();
    private readonly List<(int Number, Orders Orders)> _unanswered = new();
    private int _order;
    private bool _catchingUp;
    private Vec3 _slip;

    public static SiegeMatch Replica(IReadOnlyList<SiegeSeat> seats, int you, SiegeMapId map = SiegeMapId.Palace) => new(0, seats, map, Math.Clamp(you, 0, seats.Count - 1));

    /// <summary>Replica: one tick with the own orders. The message, if one is due, tells the server of them and repeats
    /// the ones before in case they got lost.</summary>
    public OrdersMsg? Step(Orders o)
    {
        const double dt = Balance.Dt;
        o = NetCodec.Rounded(o);
        _unanswered.Add((++_order, o));
        if (_unanswered.Count > KeptOrders) _unanswered.RemoveAt(0);
        if (_states.Count > 0 && Winner == null)
        {
            TimeLeft = Math.Max(0, TimeLeft - dt);
            foreach (var c in Cannons) c.Reload = Math.Max(0, c.Reload - dt);
            foreach (var b in _balls)
            {
                b.At += b.Velocity * dt;
                b.Velocity -= new Vec3(0, Balance.CannonGravity * dt, 0);
            }
            var me = _fighters[You];
            me.Orders = o;
            if (me.Alive) Act(me);
            else me.RespawnIn = Math.Max(0, me.RespawnIn - dt);
        }
        ShowOthers();
        if (_order % 2 != 0) return null;
        var last = _unanswered.TakeLast(6).ToArray();
        return new OrdersMsg(last[0].Number, Shown, last.Select(x => x.Orders).ToArray());
    }

    public void Apply(SiegeState s)
    {
        if (s.Fighters.Length != _fighters.Count || s.Cannons.Length != Cannons.Count || (_states.Count > 0 && s.Tick <= _states[^1].Tick)) return;
        bool first = _states.Count == 0;
        _states.Add(s);
        if (_states.Count > KeptStates) _states.RemoveAt(0);
        (Now, TimeLeft, Capture, Contested, Stone, Winner) = (s.Tick, s.TimeLeft, s.Capture, s.Contested, s.Stone, s.Winner);
        OutpostTaken = s.OutpostTaken;
        SinkCannons();
        if (OutpostOf != s.OutpostOf)
        {
            OutpostOf = s.OutpostOf;
            if (!first) OutpostChanged?.Invoke(OutpostOf);
        }
        for (int i = 0; i < Cannons.Count; i++)
        {
            var (c, g) = (Cannons[i], s.Cannons[i]);
            (c.Reload, c.Gunner) = (g.Reload, g.Gunner);
            if (g.Gunner != You) (c.Yaw, c.Pitch) = (g.Yaw, g.Pitch);
        }
        _balls.Clear();
        foreach (var b in s.Balls)
            if (b.By >= 0 && b.By < _fighters.Count) _balls.Add(new Ball { Id = b.Id, By = b.By, Side = _fighters[b.By].Side, At = b.At, Velocity = b.Velocity });

        var (me, own, seen) = (_fighters[You], s.You, s.Fighters[You]);
        bool was = me.Alive;
        var before = me.Body.Feet;
        (me.Health, me.Kills, me.Deaths, me.RespawnIn, me.Facing) = (seen.Health, seen.Kills, seen.Deaths, own.RespawnIn, own.Facing);
        me.Cannon = seen.Cannon < Cannons.Count ? seen.Cannon : -1;
        (me.Rounds, me.Reloading, me.Cooldown, me.Bloom) = (own.Rounds, own.Reloading, own.Cooldown, own.Bloom);
        me.Body.Set(own.Feet, own.Velocity, own.Grounded, own.Crouched);
        _unanswered.RemoveAll(x => x.Number <= own.Order);
        if (me.Alive && was && Winner == null)
        {
            _catchingUp = true;
            foreach (var (_, o) in _unanswered)
            {
                me.Orders = o;
                Act(me);
            }
            _catchingUp = false;
            var off = before - me.Body.Feet;
            _slip = off.Length < 2 ? _slip + off : Vec3.Zero;
        }
        else _slip = Vec3.Zero;
        if (first) { Shown = Math.Max(0, s.Tick - ShownBehind); ShowOthers(); }
        if (me.Alive && (!was || first))
        {
            me.Orders = new Orders(new Steps(0, 0, own.Facing));
            Appeared?.Invoke(You);
        }
    }

    private void ShowOthers()
    {
        if (_states.Count == 0) return;
        // Runs on evenly and drifts to where it should be; jumps only after a real gap
        double off = _states[^1].Tick - ShownBehind - ++Shown;
        Shown = Math.Max(0, Math.Abs(off) > 30 ? Shown + off : Shown + off * 0.05);
        Shown = Math.Min(Shown, _states[^1].Tick);
        int i = _states.Count - 1;
        while (i > 0 && _states[i].Tick > Shown) i--;
        var (a, b) = (_states[i], _states[Math.Min(i + 1, _states.Count - 1)]);
        double k = b.Tick > a.Tick ? Math.Clamp((Shown - a.Tick) / (b.Tick - a.Tick), 0, 1) : 0;
        foreach (var f in _fighters)
        {
            if (f.Id == You) continue;
            var (p, q) = (a.Fighters[f.Id], b.Fighters[f.Id]);
            bool jumped = (q.Feet - p.Feet).Length > 2;
            f.Body.Set(jumped ? p.Feet : Vec3.Lerp(p.Feet, q.Feet, k), p.Velocity, p.Grounded, p.Crouched);
            f.Orders = new Orders(new Steps(0, 0, p.Yaw + (jumped ? 0 : Math.IEEERemainder(q.Yaw - p.Yaw, Math.Tau) * k)), p.Pitch + (jumped ? 0 : (q.Pitch - p.Pitch) * k));
            (f.Health, f.Kills, f.Deaths) = (p.Health, p.Kills, p.Deaths);
            (f.Cannon, f.Mending, f.Reloading) = (p.Cannon < Cannons.Count ? p.Cannon : -1, p.Mending ? 0 : -1, p.Reloading ? 1 : 0);
        }
    }

    public void Apply(SiegeNews n)
    {
        bool Known(int id) => id >= 0 && id < _fighters.Count;
        foreach (var w in n.Walls) World.Set(w);
        SinkCannons();
        foreach (var s in n.Shots)
            if (Known(s.Who) && s.Who != You && s.Hit < _fighters.Count) Shot?.Invoke(s.Who, s.From, s.To, s.Hit, s.Stopped); // the own one has been seen
        foreach (int c in n.Cannons)
            if (c >= 0 && c < Cannons.Count) CannonFired?.Invoke(c);
        foreach (var b in n.Bursts) Burst?.Invoke(b);
        foreach (var h in n.Hurts)
            if (Known(h.Who) && Known(h.By)) Hurt?.Invoke(h.Who, h.By, h.Damage);
        foreach (var d in n.Deaths)
            if (Known(d.Who) && Known(d.By)) Died?.Invoke(d.Who, d.By, d.Head);
    }

    public void Apply(SeatMsg m)
    {
        if (m.Id >= 0 && m.Id < _fighters.Count) (_fighters[m.Id].Name, _fighters[m.Id].IsBot) = (m.Seat.Name, m.Seat.Bot);
    }

    // ───────────── The server's side of it ─────────────

    /// <param name="to">The receiver's fighter.</param>
    /// <param name="order">The last of their orders that is already in.</param>
    public SiegeState StateFor(int to, int order, FighterState[] all)
    {
        var f = _fighters[to];
        return new SiegeState(Now, TimeLeft, Capture, Contested, Stone, Winner, all,
            Cannons.Select(c => new GunState(c.Yaw, c.Pitch, c.Reload, c.Gunner)).ToArray(),
            _balls.Select(b => new BallState(b.Id, b.By, b.At, b.Velocity)).ToArray(),
            new OwnState(order, f.Body.Feet, f.Body.Velocity, f.Body.Grounded, f.Body.Crouched, f.Rounds, f.Reloading, f.Cooldown, f.Bloom, f.RespawnIn, f.Facing), OutpostTaken, OutpostOf);
    }

    public FighterState[] FighterStates() => _fighters.Select(f => new FighterState(f.Body.Feet, f.Body.Velocity, f.Orders.Steps.Yaw, Math.Clamp(f.Orders.Pitch, -1.5, 1.5),
        f.Health, f.Cannon, f.Body.Grounded, f.Body.Crouched, f.Mending >= 0, f.Reloading > 0, f.Kills, f.Deaths)).ToArray();

    /// <summary>Every wall that is not as it was built.</summary>
    public WallState[] ChangedWalls() => Enumerable.Range(0, World.Blocks.Count)
        .Where(i => !World.Stands(i) || World.StrengthOf(i) < World.Blocks[i].Strength).Select(World.StateOf).ToArray();
}
