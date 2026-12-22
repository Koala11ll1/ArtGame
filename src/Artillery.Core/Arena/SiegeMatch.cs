namespace Artillery.Core;

public enum SiegeSide : byte { Defence, Attack }

/// <summary>What a fighter wants this tick; all a client may say.</summary>
/// <param name="Pitch">Up is positive.</param>
/// <param name="Use">Pressed once: take the cannon next to you or leave it.</param>
/// <param name="Mend">Held: rebuild the wall in front (defenders).</param>
public readonly record struct Orders(Steps Steps, double Pitch = 0, bool Fire = false, bool Reload = false, bool Use = false, bool Mend = false);

public sealed class Fighter
{
    public required int Id { get; init; }
    public required string Name { get; set; }
    public required SiegeSide Side { get; init; }
    /// <summary>0 to <see cref="Balance.GroupsPerSide"/> − 1.</summary>
    public required int Group { get; init; }
    public required bool IsBot { get; set; }
    public ArenaBody Body { get; internal set; } = new(Vec3.Zero);
    public double Health { get; internal set; }
    public bool Alive => Health > 0;
    public double RespawnIn { get; internal set; }
    public int Rounds { get; internal set; } = Balance.Magazine;
    /// <summary>Seconds until the new magazine is in; 0 = not reloading.</summary>
    public double Reloading { get; internal set; }
    /// <summary>The cannon this fighter serves, or −1.</summary>
    public int Cannon { get; internal set; } = -1;
    /// <summary>The block being rebuilt, or −1.</summary>
    public int Mending { get; internal set; } = -1;
    public int Kills { get; internal set; }
    public int Deaths { get; internal set; }
    public Orders Orders;
    /// <summary>The moment (<see cref="SiegeMatch.Now"/>) this person sees the others at; below 0 = the present.</summary>
    public double Seen = -1;
    /// <summary>Where they looked when they last appeared.</summary>
    public double Facing { get; internal set; }
    internal double Cooldown, Unhurt, Bloom;
    public bool SameGroup(Fighter other) => Side == other.Side && Group == other.Group;
    public Vec3 Eye => Body.Feet + new Vec3(0, Body.Eyes, 0);
    public Vec3 Chest => Body.Feet + new Vec3(0, Body.Height * 0.65, 0);
}

public sealed class CannonState
{
    /// <summary>It stands lower once the floor under it is gone.</summary>
    public Cannon At { get; internal set; }
    public double Yaw { get; internal set; }
    public double Pitch { get; internal set; } = 0.1;
    public double Reload { get; internal set; }
    public int Gunner { get; internal set; } = -1;
    public Vec3 Pivot => At.Foot + new Vec3(0, 1.1, 0);
}

public sealed class Ball
{
    public required int Id { get; init; }
    public required int By { get; init; }
    public required SiegeSide Side { get; init; }
    public Vec3 At { get; internal set; }
    public Vec3 Velocity { get; internal set; }
    internal Vec3 From;
    internal double Age;
}

/// <summary>
/// The siege: attackers break into the castle and hold the throne, defenders shoot, rebuild the walls and wait for the clock.
/// Everything is decided here; a client only sends <see cref="Orders"/> and shows what the events tell.
/// </summary>
public sealed partial class SiegeMatch
{
    public SiegeMap World { get; }
    public IReadOnlyList<Fighter> Fighters => _fighters;
    public IReadOnlyList<CannonState> Cannons { get; }
    public IReadOnlyList<Ball> Balls => _balls;
    public double TimeLeft { get; private set; } = Balance.SiegeSeconds;
    /// <summary>How much of the throne is taken, 0–1.</summary>
    public double Capture { get; private set; }
    public bool Contested { get; private set; }
    /// <summary>Building material of the defenders.</summary>
    public double Stone { get; private set; } = Balance.StoneAtStart;
    public SiegeSide? Winner { get; private set; }
    /// <summary>Ticks since the start.</summary>
    public int Now { get; private set; }

    /// <summary>Who shot, from where to where, and whom it hit (−1 = nobody).</summary>
    public event Action<int, Vec3, Vec3, int, bool>? Shot;
    public event Action<int>? CannonFired;
    public event Action<Vec3>? Burst;
    /// <summary>Who was hurt, by whom, how much.</summary>
    public event Action<int, int, double>? Hurt;
    /// <summary>Who died, by whom, and whether it was the head.</summary>
    public event Action<int, int, bool>? Died;
    public event Action<int>? Appeared;

    private readonly List<Fighter> _fighters = new();
    private readonly List<Ball> _balls = new();
    private readonly SiegeBots? _bots;
    private readonly Rng _rng;
    private int _nextBall;

    /// <summary>The groups fill up in order.</summary>
    public SiegeMatch(ulong seed, IEnumerable<(string Name, SiegeSide Side, bool Bot)> people, SiegeMapId map = SiegeMapId.Palace) : this(seed, InGroups(people), map) { }

    private static List<SiegeSeat> InGroups(IEnumerable<(string Name, SiegeSide Side, bool Bot)> people)
    {
        var seats = new List<SiegeSeat>();
        foreach (var (name, side, bot) in people) seats.Add(new SiegeSeat(name, side, seats.Count(s => s.Side == side) / Balance.GroupSize, bot));
        return seats;
    }

    public SiegeMatch(ulong seed, IReadOnlyList<SiegeSeat> seats, SiegeMapId map = SiegeMapId.Palace, BotSkill skill = BotSkill.Normal) : this(seed, seats, map, -1, skill) { }

    private SiegeMatch(ulong seed, IReadOnlyList<SiegeSeat> seats, SiegeMapId map, int you, BotSkill skill = BotSkill.Normal)
    {
        World = SiegeMap.Create(map);
        // What holds what is worked out now: at the first hole in a wall it would stop the battle for 35 ms
        World.Held(0);
        You = you;
        _rng = new Rng(Rng.Hash(seed, 0x51E6E));
        Cannons = World.Cannons.Select(c => new CannonState { At = c, Yaw = c.Yaw, Reload = Balance.CannonsReadyIn }).ToArray();
        foreach (var s in seats) _fighters.Add(new Fighter { Id = _fighters.Count, Name = s.Name, Side = s.Side, Group = s.Group, IsBot = s.Bot });
        if (you >= 0) return;
        _bots = new SiegeBots(this, new Rng(Rng.Hash(seed, 0xB075)), Balance.SiegeBotSkills[skill]);
        foreach (var f in _fighters) Appear(f);
        World.Changed += OnFell;
        Remember();
    }

    public SiegeSeat SeatOf(int id) => new(_fighters[id].Name, _fighters[id].Side, _fighters[id].Group, _fighters[id].IsBot);

    /// <summary>A person takes the place over from a bot, or leaves it to one. Nothing else about the fighter changes.</summary>
    public void SetBot(int id, bool bot)
    {
        var f = _fighters[id];
        (f.IsBot, f.Seen) = (bot, -1);
        f.Orders = new Orders(new Steps(0, 0, f.Orders.Steps.Yaw));
        _bots?.Seat(id, bot);
    }

    private static readonly string[] BotNames =
    {
        "Ворон", "Сокіл", "Беркут", "Яструб", "Пугач", "Шуліка", "Лунь", "Кречет", "Орлан", "Грак", "Сова", "Сич", "Крук", "Дрізд", "Журавель", "Лелека", "Чапля", "Одуд", "Стриж", "Шпак",
        "Снігур", "Щиголь", "Зяблик", "Синиця", "Дятел", "Сойка", "Сорока", "Галка", "Боривітер", "Канюк", "Осоїд", "Могильник", "Підорлик", "Гриф", "Сип", "Тетерук", "Глухар", "Фазан", "Бугай", "Деркач",
    };

    /// <summary>The local player on one side; bots take all the other places on both.</summary>
    public static SiegeMatch WithBots(ulong seed, string name, SiegeSide side, SiegeMapId map = SiegeMapId.Palace)
        => WithBots(seed, new[] { new SiegeSeat(name, side, 0, false) }, map);

    /// <summary>These people first, in this order; bots fill the groups up one after another, as many as there are to be.</summary>
    public static SiegeMatch WithBots(ulong seed, IReadOnlyList<SiegeSeat> people, SiegeMapId map = SiegeMapId.Palace, SiegeBotCount bots = default, BotSkill skill = BotSkill.Normal)
    {
        var names = new Queue<string>(BotNames.Where(n => people.All(p => !string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase))));
        var seats = people.ToList();
        var first = people.Count > 0 ? people[0].Side : SiegeSide.Defence;
        foreach (var side in new[] { first, Other(first) })
        {
            var groups = bots.ByGroup(side, Enumerable.Range(0, Balance.GroupsPerSide).Select(g => people.Count(p => p.Side == side && p.Group == g)).ToArray());
            for (int g = 0; g < groups.Length; g++)
                for (int n = 0; n < groups[g]; n++)
                    seats.Add(new SiegeSeat(names.TryDequeue(out var name) ? name : $"Bot {seats.Count}", side, g, true));
        }
        return new SiegeMatch(seed, seats, map, skill);
    }

    public static SiegeSide Other(SiegeSide side) => side == SiegeSide.Attack ? SiegeSide.Defence : SiegeSide.Attack;

    public static Vec3 Direction(double yaw, double pitch) => new(Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch), -Math.Cos(yaw) * Math.Cos(pitch));

    public void Tick()
    {
        if (Winner != null) return;
        const double dt = Balance.Dt;
        _bots!.Think();
        Stone = Math.Min(Balance.StoneMax, Stone + Balance.StonePerSecond * dt);
        foreach (var c in Cannons) c.Reload = Math.Max(0, c.Reload - dt);
        foreach (var f in _fighters)
        {
            if (f.Alive) Act(f);
            else if ((f.RespawnIn -= dt) <= 0) Appear(f);
        }
        foreach (var b in _balls.ToList()) Fly(b);
        SinkCannons();
        Dangers();
        Outpost();
        Throne();
        TimeLeft -= dt;
        if (Winner == null && TimeLeft <= 0) Winner = SiegeSide.Defence;
        Now++;
        Remember();
    }

    private void Appear(Fighter f)
    {
        // Out of a few random places the one farthest from the enemy
        var places = PlacesOf(f.Side);
        // Where the floor is gone nobody appears, while there is another place
        if (places.Where(p => World.Sunk(p.Feet).Y > p.Feet.Y - 1).ToArray() is { Length: > 0 } whole) places = whole;
        SpawnPoint best = places[0];
        double far = -1;
        for (int i = 0; i < 6; i++)
        {
            var p = places[_rng.NextInt(places.Count)];
            double d = _fighters.Where(o => o.Alive).Select(o => (o.Body.Feet - p.Feet).Length * (o.Side == f.Side ? 3 : 1)).DefaultIfEmpty(0).Min();
            if (d > far) (best, far) = (p, d);
        }
        f.Body = new ArenaBody(best.Feet);
        f.Orders = new Orders(new Steps(0, 0, best.Yaw));
        f.Facing = best.Yaw;
        (f.Health, f.Rounds, f.Reloading, f.Cooldown, f.Bloom) = (Balance.BodyHealth, Balance.Magazine, 0, 0, 0);
        Appeared?.Invoke(f.Id);
    }

    private void Act(Fighter f)
    {
        const double dt = Balance.Dt;
        var o = f.Orders;
        // Messages from outside may hold anything
        if (!double.IsFinite(o.Pitch + o.Steps.Yaw + o.Steps.Forward + o.Steps.Right)) o = default;
        double pitch = Math.Clamp(o.Pitch, -1.5, 1.5);
        f.Unhurt += dt;
        if (!IsReplica && f.Unhurt > Balance.HealAfter) f.Health = Math.Min(Balance.BodyHealth, f.Health + Balance.HealPerSecond * dt);
        f.Cooldown = Math.Max(0, f.Cooldown - dt);
        f.Bloom = Math.Max(0, f.Bloom - Balance.RifleBloomFade * dt);
        f.Mending = -1;
        if (o.Use)
        {
            f.Orders = f.Orders with { Use = false };
            if (IsReplica) { } // the server says who stands at a cannon
            else if (f.Cannon >= 0) Leave(f);
            else if (CannonNear(f) is { } free) (f.Cannon, Cannons[free].Gunner) = (free, f.Id);
        }
        if (f.Cannon >= 0)
        {
            Serve(f, Cannons[f.Cannon], o, pitch);
            return;
        }
        f.Body.Tick(World, o.Steps with { Forward = Math.Clamp(o.Steps.Forward, -1, 1), Right = Math.Clamp(o.Steps.Right, -1, 1) }, Shove(f));

        if (f.Reloading > 0 && (f.Reloading -= dt) <= 0) (f.Reloading, f.Rounds) = (0, Balance.Magazine);
        if (o.Mend && f.Side == SiegeSide.Defence)
        {
            if (!IsReplica) Mend(f, pitch);
            else if (Stone >= 1) f.Mending = MendTarget(f, pitch);
            if (f.Mending >= 0) return;
        }
        if (f.Reloading > 0) return;
        if (f.Rounds == 0 || (o.Reload && f.Rounds < Balance.Magazine)) f.Reloading = Balance.RifleReload;
        else if (o.Fire && f.Cooldown <= 0) Shoot(f, pitch);
    }

    /// <summary>People do not stand inside each other, but squeeze past in a doorway.</summary>
    private Vec3 Shove(Fighter f)
    {
        double x = 0, z = 0;
        foreach (var o in _fighters)
        {
            if (o == f || !o.Alive || Math.Abs(o.Body.Feet.Y - f.Body.Feet.Y) > 1.2) continue;
            double dx = f.Body.Feet.X - o.Body.Feet.X, dz = f.Body.Feet.Z - o.Body.Feet.Z, d = Math.Sqrt(dx * dx + dz * dz);
            if (d >= Balance.ShoulderRoom) continue;
            // In the very same place each goes their own way
            if (d < 0.01) (dx, dz, d) = (Math.Sin(f.Id), Math.Cos(f.Id), 1);
            double push = Balance.ShoveSpeed * (1 - d / Balance.ShoulderRoom) / d;
            (x, z) = (x + dx * push, z + dz * push);
        }
        double all = Math.Sqrt(x * x + z * z), most = Balance.ShoveSpeed;
        return all > most ? new Vec3(x * most / all, 0, z * most / all) : new Vec3(x, 0, z);
    }

    // ───────────── Rifles ─────────────

    private readonly record struct Stood(Vec3 Feet, double Height);

    /// <summary>Where everyone stood in the last ticks: a person far away sees them a little late, and what they aimed at is what they hit.</summary>
    private readonly (int Tick, Stood?[] All)[] _past = new (int, Stood?[])[Balance.SiegeRewind + 1];

    private void Remember()
    {
        ref var slot = ref _past[Now % _past.Length];
        slot.Tick = Now;
        slot.All ??= new Stood?[_fighters.Count];
        for (int i = 0; i < _fighters.Count; i++) slot.All[i] = _fighters[i] is { Alive: true } f ? new Stood(f.Body.Feet, f.Body.Height) : null;
    }

    private Stood? Where(Fighter e, double seen)
    {
        var now = new Stood(e.Body.Feet, e.Body.Height);
        if (IsReplica || !(seen >= 0) || seen >= Now) return now;
        seen = Math.Max(seen, Math.Max(0, Now - Balance.SiegeRewind));
        int a = (int)seen;
        if (_past[a % _past.Length] is not { All: { } before } x || x.Tick != a || before[e.Id] is not { } p) return null; // not there yet
        var q = a + 1 <= Now && _past[(a + 1) % _past.Length].All?[e.Id] is { } next ? next : p;
        return new Stood((q.Feet - p.Feet).Length < 2 ? Vec3.Lerp(p.Feet, q.Feet, seen - a) : p.Feet, p.Height);
    }

    /// <summary>Half the cone a shot can stray in now, radians.</summary>
    public static double SpreadOf(Fighter f)
    {
        double moving = Math.Min(1, f.Body.Velocity.HorizontalLength / Balance.WalkSpeed) * (f.Body.Grounded ? 1 : 2);
        return (Balance.RifleSpread * (f.Body.Crouched ? 0.6 : 1) + Balance.RifleMovingSpread * moving + f.Bloom) * Math.PI / 180;
    }

    private void Shoot(Fighter f, double pitch)
    {
        double spread = SpreadOf(f) * Math.Sqrt(_rng.NextDouble()), turn = _rng.Range(0, Math.Tau);
        var dir = Direction(f.Orders.Steps.Yaw + Math.Cos(turn) * spread / Math.Max(0.1, Math.Cos(pitch)), pitch + Math.Sin(turn) * spread);
        f.Rounds--;
        f.Cooldown = Balance.RifleInterval;
        f.Bloom = Math.Min(Balance.RifleBloomMax, f.Bloom + Balance.RifleBloom);
        var from = f.Eye;
        _by = f;
        double range = Balance.RifleRange;
        // Glass breaks and lets the bullet on
        ArenaWorld.Hit? wall;
        for (int panes = 0; ; panes++)
        {
            wall = World.Ray(from, dir, range);
            if (!IsReplica && panes < 6 && wall is { Block: >= 0 } w && World.Blocks[w.Block].Stuff == Stuff.Glass) World.Damage(w.Block, 1);
            else break;
        }
        double at = wall?.Distance ?? range;
        Fighter? hit = null;
        var stood = default(Stood);
        foreach (var e in _fighters)
            if (e.Alive && e.Side != f.Side && Where(e, f.Seen) is { } was && BodyHit(was, from, dir) is var d && d < at) (hit, at, stood) = (e, d, was);
        var end = from + dir * at;
        if (IsReplica)
        {
            // Shown at once; whom it hit, the server tells
            if (!_catchingUp) Shot?.Invoke(f.Id, from, end, -1, wall != null && hit == null);
            return;
        }
        Shot?.Invoke(f.Id, from, end, hit?.Id ?? -1, wall != null || hit != null);
        if (hit != null)
        {
            bool head = end.Y > stood.Feet.Y + stood.Height - 0.32;
            Hit(hit, f, Balance.RifleDamage * (head ? Balance.HeadFactor : 1), head);
        }
        else if (wall is { Block: >= 0 } b && World.Blocks[b.Block].Soft) World.Damage(b.Block, Balance.RifleDamage);
    }

    /// <summary>Distance along the ray to an upright body, or infinity.</summary>
    private static double BodyHit(Stood e, Vec3 from, Vec3 dir)
    {
        double ox = from.X - e.Feet.X, oz = from.Z - e.Feet.Z, a = dir.X * dir.X + dir.Z * dir.Z;
        double low = e.Feet.Y, high = low + e.Height;
        if (a < 1e-9) return double.PositiveInfinity;
        double b = ox * dir.X + oz * dir.Z, c = ox * ox + oz * oz - Balance.BodyRadius * Balance.BodyRadius, root = b * b - a * c;
        if (root < 0) return double.PositiveInfinity;
        double near = Math.Max(0, (-b - Math.Sqrt(root)) / a), far = (-b + Math.Sqrt(root)) / a;
        if (far < 0) return double.PositiveInfinity;
        // Within the round of the body, is it ever between the feet and the top of the head?
        if (Math.Abs(dir.Y) > 1e-9)
        {
            double t0 = (low - from.Y) / dir.Y, t1 = (high - from.Y) / dir.Y;
            near = Math.Max(near, Math.Min(t0, t1));
            far = Math.Min(far, Math.Max(t0, t1));
        }
        else if (from.Y < low || from.Y > high) return double.PositiveInfinity;
        return near <= far ? near : double.PositiveInfinity;
    }

    private void Hit(Fighter e, Fighter by, double damage, bool head)
    {
        e.Health -= damage;
        e.Unhurt = 0;
        Hurt?.Invoke(e.Id, by.Id, damage);
        if (e.Alive) return;
        e.Health = 0;
        e.Deaths++;
        if (by != e) by.Kills++;
        e.RespawnIn = Balance.RespawnMin + Math.Max(0, TimeLeft - Balance.RespawnMin) % (e.Side == SiegeSide.Attack ? Balance.RespawnWave : Balance.DefenceWave);
        e.Mending = -1;
        if (e.Cannon >= 0) Leave(e);
        Died?.Invoke(e.Id, by.Id, head);
    }

    // ───────────── Cannons ─────────────

    /// <summary>A free cannon of the fighter's side within reach.</summary>
    public int? CannonNear(Fighter f)
    {
        for (int i = 0; i < Cannons.Count; i++)
            if (Cannons[i].Gunner < 0 && Cannons[i].At.Side == f.Side && (Cannons[i].At.Foot - f.Body.Feet).Length < Balance.CannonReach) return i;
        return null;
    }

    private int _sunk;
    /// <summary>A cannon falls with the floor it stands on; whoever served it has to jump clear.</summary>
    private void SinkCannons()
    {
        if (_sunk == World.Version) return;
        _sunk = World.Version;
        for (int i = 0; i < Cannons.Count; i++)
        {
            var foot = World.Sunk(World.Cannons[i].Foot);
            if (foot == Cannons[i].At.Foot) continue;
            Cannons[i].At = Cannons[i].At with { Foot = foot };
            if (!IsReplica && Cannons[i].Gunner >= 0) Leave(_fighters[Cannons[i].Gunner]);
        }
    }

    private void Leave(Fighter f)
    {
        Cannons[f.Cannon].Gunner = -1;
        f.Cannon = -1;
    }

    private void Serve(Fighter f, CannonState c, Orders o, double pitch)
    {
        double turn = Math.IEEERemainder(o.Steps.Yaw - c.At.Yaw, Math.Tau);
        c.Yaw = c.At.Yaw + Math.Clamp(turn, -Balance.CannonTurn, Balance.CannonTurn);
        c.Pitch = Math.Clamp(pitch, Balance.CannonLow, Balance.CannonHigh);
        if (!o.Fire || c.Reload > 0 || IsReplica) return;
        c.Reload = Balance.CannonReload;
        _balls.Add(new Ball { Id = _nextBall++, By = f.Id, Side = f.Side, From = c.Pivot, At = c.Pivot, Velocity = Direction(c.Yaw, c.Pitch) * Balance.CannonSpeed });
        CannonFired?.Invoke(f.Cannon);
    }

    /// <summary>The flat angle that hits a point, or null when it is too far.</summary>
    public static double? PitchFor(Vec3 from, Vec3 to)
    {
        const double v2 = Balance.CannonSpeed * Balance.CannonSpeed, g = Balance.CannonGravity;
        double d = Vec3.HorizontalDistance(from, to), h = to.Y - from.Y, root = v2 * v2 - g * (g * d * d + 2 * h * v2);
        return root < 0 || d < 0.1 ? null : Math.Atan((v2 - Math.Sqrt(root)) / (g * d));
    }

    private void Fly(Ball b)
    {
        const double dt = Balance.Dt;
        var move = b.Velocity * dt;
        double length = move.Length;
        var dir = move * (1 / length);
        b.Age += dt;
        // The gun stands at an embrasure: the first metres of its own parapet do not stop the ball
        double skip = Math.Max(0, 3.5 - (b.At - b.From).Length), hit = double.PositiveInfinity;
        if (skip < length && World.Ray(b.At + dir * skip, dir, length - skip) is { } wall) hit = skip + wall.Distance;
        foreach (var e in _fighters)
            if (e.Alive && e.Side != b.Side && BodyHit(new Stood(e.Body.Feet, e.Body.Height), b.At, dir) is var d && d <= length && d < hit) hit = d;
        if (double.IsInfinity(hit) && b.Age < 12)
        {
            b.At += move;
            b.Velocity -= new Vec3(0, Balance.CannonGravity * dt, 0);
            return;
        }
        _balls.Remove(b);
        Explode(b.At + dir * Math.Max(0, Math.Min(hit, length) - 0.05), _fighters[b.By], Balance.BallDamage, Balance.BallRadius, Balance.BallHurt, Balance.BallHurtRadius);
    }

    private void Explode(Vec3 p, Fighter by, double damage, double radius, double hurt, double hurtRadius)
    {
        _by = by;
        // People first: the wall they stand behind still covers them
        foreach (var e in _fighters)
        {
            if (!Harms(by, e)) continue;
            double d = (e.Chest - p).Length;
            if (d < hurtRadius && World.Sees(p, e.Chest)) Hit(e, by, hurt * (1 - d / hurtRadius), false);
        }
        World.Blast(p, damage, radius);
        Burst?.Invoke(p);
    }

    // ───────────── Walls and the throne ─────────────

    /// <summary>The damaged or fallen wall panel this fighter looks at, or −1.</summary>
    public int MendTarget(Fighter f, double pitch)
    {
        var dir = Direction(f.Orders.Steps.Yaw, pitch);
        int best = -1;
        double near = Balance.MendReach;
        foreach (int i in World.Within(f.Eye, Balance.MendReach))
        {
            var b = World.Blocks[i];
            if (!b.Repairable || World.StrengthOf(i) >= b.Strength || (!World.Stands(i) && !World.Held(i))) continue;
            double d = b.Ray(f.Eye, dir);
            if (d < near && (World.Ray(f.Eye, dir, d) is not { } wall || wall.Block == i || wall.Distance > d - 0.05)) (best, near) = (i, d);
        }
        return best;
    }

    private void Mend(Fighter f, double pitch)
    {
        int i = MendTarget(f, pitch);
        if (i < 0 || Stone < 1) return;
        f.Mending = i;
        var b = World.Blocks[i];
        bool clear = _fighters.All(p => !p.Alive || b.Min.Y > p.Body.Feet.Y + p.Body.Height || b.Max.Y < p.Body.Feet.Y + 0.05
            || b.DistanceTo(p.Body.Feet with { Y = b.Middle.Y }) > Balance.BodyRadius + 0.02);
        Stone -= World.Mend(i, Math.Min(Stone, Balance.MendPerSecond * Balance.Dt), clear);
    }

    public bool AtThrone(Fighter f) => f.Alive && Math.Abs(f.Body.Feet.Y - World.ThroneNow.Y) < 2.5
        && Vec3.HorizontalDistance(f.Body.Feet, World.Throne) < Balance.CaptureRadius;

    private void Throne()
    {
        bool taking = _fighters.Any(f => f.Side == SiegeSide.Attack && AtThrone(f)), holding = _fighters.Any(f => f.Side == SiegeSide.Defence && AtThrone(f));
        Contested = taking && holding;
        if (Contested) return;
        Capture = Math.Clamp(Capture + Balance.Dt / Balance.CaptureSeconds * (taking ? 1 : -0.5), 0, 1);
        if (Capture >= 1) Winner = SiegeSide.Attack;
    }
}
