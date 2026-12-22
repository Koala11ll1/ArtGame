namespace Artillery.Core;

/// <summary>
/// Plays the fighters without a person. They see only what is in sight, take time to react and miss like people do.
/// Besiegers: some serve cannons until a way to the throne is open, the rest storm along it. Defenders: two on the roof
/// cannons, some rebuild, some stay by the throne, the others go round the rooms; all but the gunners run to the throne when it is being taken.
/// Nobody goes where a comrade already is, so both sides are spread over the castle.
/// </summary>
internal sealed class SiegeBots
{
    private const double Sight = 75;
    private readonly SiegeBotStats _skill;
    private readonly SiegeMatch _m;
    private readonly Rng _rng;
    private readonly SiegePaths _paths;
    private readonly Mind?[] _minds;
    private readonly Dictionary<(int Goal, bool Through), (SiegePaths.Field Field, int Version)> _fields = new();
    /// <summary>Rooms and posts to go round; the posts; round the throne, within the capture and a little wider; where the guards of the throne stand.</summary>
    private readonly int[] _places, _posts;
    private int[] _ring = [], _hall = [], _guard = [];
    /// <summary>Goals whose ways are never forgotten.</summary>
    private readonly HashSet<int> _kept;
    private int _holding;
    private readonly int _camp, _outpost;
    private int _throne;
    /// <summary>How high the throne lies: it comes down with its floor.</summary>
    private double _throneAt;
    /// <summary>Powder and hanging things.</summary>
    private readonly int[] _traps;
    private int _tick;
    private bool _mayRefresh;
    /// <summary>Besiegers are inside on the storey of the throne.</summary>
    private bool _intruders;

    private sealed class Mind
    {
        public int Enemy = -1;
        /// <summary>Where it goes first, before its task (−1 = nowhere); for how long at most, and how long it stays there.</summary>
        public int Place = -1;
        public double PlaceFor, Rest, NextPick;
        /// <summary>It has made up its mind about a way round in this life.</summary>
        public bool Chosen;
        /// <summary>The way round it took with its group.</summary>
        public bool Together;
        /// <summary>Its spot among those who hold a place together, changed every few seconds.</summary>
        public int Spot = -1;
        public double SpotFor;
        /// <summary>There is room beside the way to keep to its own lane; looked at a few times a second.</summary>
        public bool Lane;
        /// <summary>Seconds it waits at a closed wall before it goes round: not all lose patience at once.</summary>
        public double Patience;
        public double SeenFor, AimError, AimTurn, Strafe, Waited, Stuck, Burst;
        public double Yaw, Pitch;
        public Vec3 Was;
        public Vec3? Shell;
        public int Mend = -1, Trap = -1;
        public double MendFor;
        /// <summary>Walls it found no way to; forgotten after a while.</summary>
        public readonly HashSet<int> Hopeless = new();
    }

    public SiegeBots(SiegeMatch match, Rng rng, SiegeBotStats skill)
    {
        _m = match;
        _skill = skill;
        var map = match.World;
        _paths = SiegePaths.Of(map.Id);
        _rng = rng;
        _minds = match.Fighters.Select(f => f.IsBot ? NewMind() : null).ToArray();
        _camp = _paths.Near(new Vec3(0, 0, 84));
        _posts = map.Posts.Select(p => _paths.Near(p)).Where(p => p >= 0).ToArray();
        _kept = new();
        // While the match is loading, not in its first tick
        FindThrone();
        var home = Way(_throne);
        var rooms = map.Rooms.Where(r => r.Key != "camp").Select(r => (Room: r, Middle: ((r.Min + r.Max) * 0.5) with { Y = r.Min.Y }))
            .Select(r => Enumerable.Range(0, _paths.Count).Where(p => home.Next[p] >= 0 && r.Room.Holds(_paths[p])).OrderBy(p => (_paths[p] - r.Middle).Length).DefaultIfEmpty(-1).First()).Where(p => p >= 0);
        // The hall itself is for those who hold it
        _places = Apart([], _posts.Concat(rooms).Where(p => home.Next[p] >= 0 && (Math.Abs(_paths[p].Y - map.Throne.Y) > 2.5 || Vec3.HorizontalDistance(_paths[p], map.Throne) > Balance.CaptureRadius + 2)), 5);
        _outpost = _paths.Near(map.Outpost.At);
        Way(_outpost);
        Way(_outpost, through: true);
        _kept.UnionWith(_places.Append(_outpost));
        foreach (int p in _kept) Way(p);
        _traps = Enumerable.Range(0, map.Blocks.Count).Where(i => map.Blocks[i].Heavy || map.Blocks[i].Stuff == Stuff.Powder).ToArray();
    }

    /// <summary>The throne and the places round it, where they are now.</summary>
    private void FindThrone()
    {
        var throne = _m.World.ThroneNow;
        _throneAt = throne.Y;
        if (_paths.Near(throne) is >= 0 and var at) _throne = at;
        _ring = Enumerable.Range(0, 8).Select(i => _paths.Near(new Vec3(5 * Math.Sin(i * Math.PI / 4), throne.Y, throne.Z + 1.5 + 4 * Math.Cos(i * Math.PI / 4)))).Where(p => p >= 0 && _paths.Near(_paths[p], Way(_throne)) >= 0).ToArray();
        var home = Way(_throne);
        Way(_throne, through: true);
        // Whoever defends the hall may stand a little farther off, but on the same floor and not behind a wall
        var near = Enumerable.Range(0, _paths.Count).Where(p => home.Next[p] >= 0 && home.Far[p] < Balance.CaptureRadius * 1.6
            && Math.Abs(_paths[p].Y - throne.Y) < 1 && Vec3.HorizontalDistance(_paths[p], throne) < Balance.CaptureRadius - 1);
        _hall = Apart(_ring, near, 3.5);
        _guard = _posts.TakeLast(3).Where(p => Math.Abs(_paths[p].Y - throne.Y) < 2.5).Concat(_hall).Distinct().ToArray();
        if (_guard.Length == 0) _guard = [_throne];
        if (_hall.Length == 0) _hall = [_throne];
        if (_ring.Length == 0) _ring = [_throne];
        _kept.UnionWith(_hall.Concat(_guard).Append(_throne));
    }

    private Mind NewMind() => new() { Patience = _rng.Range(8, 45) };

    public void Seat(int id, bool bot) => _minds[id] = bot ? _minds[id] ?? NewMind() : null;

    /// <summary>Ways change with every breach; at most one is worked out again per tick, as each takes some milliseconds.</summary>
    private SiegePaths.Field Way(int goal, bool through = false)
    {
        bool known = _fields.TryGetValue((goal, through), out var f);
        if (known && (f.Version == _m.World.Version || !_mayRefresh)) return f.Field;
        _mayRefresh = false;
        if (!known && _fields.Count > 90)
        {
            // Ways to walls long rebuilt
            foreach (var old in _fields.Keys.Where(k => !_kept.Contains(k.Goal)).Take(1).ToList()) _fields.Remove(old);
        }
        f = (_paths.To(_m.World, goal, through), _m.World.Version);
        _fields[(goal, through)] = f;
        return f.Field;
    }

    public void Think()
    {
        _tick++;
        _mayRefresh = _tick % 6 == 0;
        if (_m.World.ThroneNow.Y != _throneAt) FindThrone();
        _intruders = _m.Fighters.Any(f => f.Alive && f.Side == SiegeSide.Attack && (In(_m.World.Heart, f.Body.Feet) || _m.AtThrone(f)));
        _holding = _m.Fighters.Count(f => f.Side == SiegeSide.Attack && _m.AtThrone(f));
        int gunners = 0, builders = 0, guards = 0;
        bool open = FirstWall() < 0;
        int side = _m.Fighters.Count(f => f.Side == SiegeSide.Defence), attackers = _m.Fighters.Count(f => f.Side == SiegeSide.Attack);
        // A handful cannot spare many hands: someone has to go for the throne, or stand by it
        int crews = attackers < 6 ? 1 : Math.Clamp(attackers / 6, 2, 3), batteries = side < 3 ? 0 : side < 6 ? 1 : 2, masons = side < 3 ? 0 : Math.Max(1, side / 6);
        for (int i = 0; i < _minds.Length; i++)
        {
            if (_minds[i] is not { } mind) continue;
            var f = _m.Fighters[i];
            int want = f.Side == SiegeSide.Attack ? !open ? crews : attackers < 6 ? 0 : 1 : batteries;
            // The roles go by order on the side, whether alive or not, so that nobody drops a task to replace the dead
            bool gunner = f.Side == SiegeSide.Attack ? _m.Fighters.Count(o => o.IsBot && o.Side == f.Side && o.Id < i) < want : gunners++ < want;
            bool builder = f.Side == SiegeSide.Defence && !gunner && builders++ < masons;
            bool guard = f.Side == SiegeSide.Defence && !gunner && !builder && guards++ < Math.Max(1, side / 6);
            if (f.Alive) f.Orders = Decide(f, mind, gunner, gunners == batteries, builder, guard);
            else (mind.Waited, mind.Place, mind.Spot, mind.Chosen) = (0, -1, -1, false);
        }
    }

    private static bool In((Vec3 Min, Vec3 Max) box, Vec3 p) => p.X > box.Min.X && p.X < box.Max.X && p.Y > box.Min.Y && p.Y < box.Max.Y && p.Z > box.Min.Z && p.Z < box.Max.Z;

    private Orders Decide(Fighter f, Mind m, bool gunner, bool second, bool builder, bool guard)
    {
        if ((_tick + f.Id * 3) % 12 == 0) Look(f, m);
        if ((_tick + f.Id * 7) % 45 == 0) m.Trap = Trap(f);
        bool alarm = f.Side == SiegeSide.Defence && (builder ? _m.Capture > 0.3 : _intruders);
        // One of the gunners comes down when it gets serious
        if (alarm && gunner && _m.Capture > 0.2 && second) gunner = false;
        if (f.Cannon >= 0)
        {
            if (gunner && !(m.Enemy >= 0 && (_m.Fighters[m.Enemy].Body.Feet - f.Body.Feet).Length < 12)) return Gun(f, m);
            return f.Orders with { Use = true, Fire = false };
        }
        if (gunner && _m.CannonNear(f) != null && m.Enemy < 0) return f.Orders with { Use = true, Fire = false };

        // Where to
        SiegePaths.Field? way = null;
        if (gunner)
        {
            int best = int.MaxValue;
            // Not the front steps: they are for people who dare
            for (int i = f.Side == SiegeSide.Defence ? 0 : 4; i < (f.Side == SiegeSide.Defence ? 2 : _m.Cannons.Count); i++)
            {
                if (_m.Cannons[i].Gunner >= 0 || _paths.Near(BehindCannon(_m.Cannons[i])) is not (>= 0 and var spot)) continue;
                var w = Way(spot);
                if (_paths.Near(f.Body.Feet, w) is >= 0 and var at && w.Far[at] < best) (way, best) = (w, w.Far[at]);
            }
        }
        // Some keep their rooms until it gets serious: the enemy may come from anywhere
        if (alarm && !guard && !builder && !gunner && f.Id % 5 < Balance.BotsLateOfFive && _m.Capture < Balance.BotsAlarmed) alarm = false;
        if (alarm)
        {
            m.Place = -1;
            way = Way(Spot(f, m, _hall));
        }
        else if (f.Side == SiegeSide.Attack)
        {
            // Nobody waits for the cannons for ever when there is a way round
            if (m.Waited > m.Patience && Way(_throne) is var round && _paths.Near(f.Body.Feet, round) >= 0) way ??= round;
            // Some take the outpost first, so that everybody's way back is short
            if (f.Id / 2 % 3 == 0 && _m.OutpostOf == SiegeSide.Defence && _paths.Stands(_m.World, _outpost) && !_m.AtThrone(f)) way ??= Way(_outpost, through: true);
            if (way == null)
            {
                // While a defender is about, they look into every corner of the hall for them
                bool there = _m.AtThrone(f), urgent = _m.TimeLeft < 60;
                // A few are enough to hold the throne; the others keep the rooms around it, until they are needed again
                if (urgent || (_holding < 3 && m.Chosen && _m.Capture > 0)) m.Place = -1;
                else if (there && m.Place < 0 && m.Enemy < 0 && !_m.Contested && _holding > Balance.BotsAtThrone && Ahead(f) >= Balance.BotsAtThrone)
                    Pick(f, m, _rng.Range(1.5, 4), 45);
                // Once there is a way in, many come through other rooms than the shortest way does
                else if (!there && !m.Chosen && Way(_throne) is var inside && _paths.Near(f.Body.Feet, inside) is >= 0 and var here)
                {
                    m.Chosen = true;
                    double most = inside.Far[here] * 1.4 + 14;
                    // A comrade of the group who goes round takes the others along
                    if (_m.Fighters.FirstOrDefault(o => o != f && o.Alive && o.SameGroup(f) && _minds[o.Id] is { Together: true, Place: >= 0 }) is { } leader
                        && Way(_minds[leader.Id]!.Place) is var his && _paths.Near(f.Body.Feet, his) is >= 0 and var from && his.Far[from] + inside.Far[his.Goal] <= most)
                        (m.Place, m.PlaceFor, m.Rest, m.Together) = (his.Goal, 25, _rng.Range(0.1, 0.6), true);
                    else if (_rng.NextDouble() < Balance.BotsRoundabout)
                    {
                        Pick(f, m, _rng.Range(0.2, 1), most, inside);
                        m.Together = m.Place >= 0;
                    }
                }
                way = Going(f, m) ?? (there ? Way(Spot(f, m, _m.Contested ? _hall : _ring)) : Way(_throne, through: true));
            }
        }
        else if (way == null)
        {
            if (builder && Repair(f, m) is { } work) return work;
            if (!guard && !builder && f.Id / 2 % 3 == 0 && _m.OutpostTaken > 0.3 && _paths.Stands(_m.World, _outpost)) way = Way(_outpost);
            else if (guard) way = Way(Spot(f, m, _guard));
            else
            {
                if (m.Place < 0) Pick(f, m, _rng.Range(2, 6), int.MaxValue / 4);
                way = Going(f, m) ?? Way(Spot(f, m, _guard));
            }
        }
        return Fight(f, m, way);
    }

    // ───────────── Spreading out ─────────────

    /// <summary>These points and as many of the others as are this far from all taken so far.</summary>
    private int[] Apart(IEnumerable<int> first, IEnumerable<int> others, double metres)
    {
        var all = first.Distinct().ToList();
        foreach (int p in others)
            if (all.All(o => (_paths[o] - _paths[p]).Length >= metres)) all.Add(p);
        return all.ToArray();
    }

    /// <summary>How many of the besiegers at the throne come before this one.</summary>
    private int Ahead(Fighter f) => _m.Fighters.Count(o => o.Id < f.Id && o.Side == f.Side && _m.AtThrone(o));

    /// <summary>One of the spots, a new one every few seconds and rather not a comrade's.</summary>
    private int Spot(Fighter f, Mind m, int[] spots)
    {
        if ((m.SpotFor -= Balance.Dt) <= 0 || Array.IndexOf(spots, m.Spot) < 0)
        {
            m.SpotFor = _rng.Range(3, 7);
            for (int i = 0; i < 4; i++)
            {
                m.Spot = spots[_rng.NextInt(spots.Length)];
                if (!Taken(f, m.Spot) && _paths.Stands(_m.World, m.Spot)) break;
            }
        }
        return m.Spot;
    }

    private bool Taken(Fighter f, int point) => _m.Fighters.Any(o => o != f && o.Side == f.Side && o.Alive && _minds[o.Id] is { } mind && (mind.Place == point || (mind.Place < 0 && mind.Spot == point)));

    /// <summary>A comrade already goes to this place or to one close by.</summary>
    private bool Kept(Fighter f, int place) => _m.Fighters.Any(o => o != f && o.Side == f.Side && o.Alive && _minds[o.Id] is { Place: >= 0 } mind
        && Math.Abs(_paths[mind.Place].Y - _paths[place].Y) < 3 && Vec3.HorizontalDistance(_paths[mind.Place], _paths[place]) < 12);

    /// <summary>Picks a room or a post no comrade goes to, if there is one within so many steps, on to the end of the way when one is given.</summary>
    private void Pick(Fighter f, Mind m, double rest, double steps, SiegePaths.Field? on = null)
    {
        if (_m.TimeLeft > m.NextPick && m.NextPick > 0) return;
        m.NextPick = _m.TimeLeft - 1.5;
        var free = new List<int>();
        foreach (int p in _places)
        {
            // Defenders keep to the posts, which are chosen for them; the garden and the walls outside belong to the besiegers
            if (f.Side == SiegeSide.Defence && (_paths[p].Z > _m.World.MendSouth || !_posts.Contains(p))) continue;
            var way = Way(p);
            if (_paths.Near(f.Body.Feet, way) is not (>= 0 and var at) || way.Far[at] < 6) continue;
            if (way.Far[at] + (on == null ? 0 : on.Next[p] < 0 ? int.MaxValue / 2 : on.Far[p]) <= steps && !Kept(f, p)) free.Add(p);
        }
        if (free.Count > 0) (m.Place, m.PlaceFor, m.Rest) = (free[_rng.NextInt(free.Count)], 25, rest);
    }

    /// <summary>The way to the picked place; null once it has been there, or cannot get there.</summary>
    private SiegePaths.Field? Going(Fighter f, Mind m)
    {
        if (m.Place < 0) return null;
        var way = Way(m.Place);
        int at = _paths.Near(f.Body.Feet, way);
        if ((m.PlaceFor -= Balance.Dt) > 0 && at >= 0 && (way.Far[at] > 2 || (m.Rest -= Balance.Dt) > 0)) return way;
        (m.Place, m.Together) = (-1, false);
        return null;
    }

    private static Vec3 BehindCannon(CannonState c) => c.At.Foot - SiegeMatch.Direction(c.At.Yaw, 0) * 1.6;

    /// <summary>Something to shoot at that will do more than a bullet, or −1.</summary>
    private int Trap(Fighter f)
    {
        // Not everyone thinks of it every time
        if (_rng.NextInt(2) == 0) return -1;
        foreach (int i in _traps)
        {
            if (!_m.World.Stands(i)) continue;
            var to = _m.World.Blocks[i].Middle - f.Eye;
            double d = to.Length;
            if (d < 45 && _m.WorthIt(i, f) && _m.World.Ray(f.Eye, to * (1 / d), d) is { } hit && hit.Block == i) return i;
        }
        return -1;
    }

    /// <summary>Picks the nearest enemy in sight.</summary>
    private void Look(Fighter f, Mind m)
    {
        int best = -1;
        double near = Sight;
        foreach (var e in _m.Fighters)
        {
            if (!e.Alive || e.Side == f.Side) continue;
            double d = (e.Body.Feet - f.Body.Feet).Length;
            // Behind the back only steps close by are noticed
            var to = e.Chest - f.Eye;
            double ahead = (to.X * Math.Sin(m.Yaw) - to.Z * Math.Cos(m.Yaw)) / Math.Max(0.1, to.HorizontalLength);
            if (d < near && (ahead > 0.2 || d < 9) && _m.World.Sees(f.Eye, e.Chest)) (best, near) = (e.Id, d);
        }
        if (best != m.Enemy) (m.SeenFor, m.AimError, m.AimTurn) = (0, _rng.Range(_skill.FirstError, _skill.FirstError * 2), _rng.Range(0, Math.Tau));
        m.Enemy = best;
    }

    private Orders Fight(Fighter f, Mind m, SiegePaths.Field? way)
    {
        const double dt = Balance.Dt;
        double wantYaw = m.Yaw, wantPitch = 0, wx = 0, wz = 0;
        bool fire = false, run = m.Enemy < 0, jump = false;
        if (way != null && _paths.Near(f.Body.Feet, way) is >= 0 and var at)
        {
            int next = way.Next[at], wall = _paths.Between(_m.World, at, next);
            // A little ahead rounds the corners, unless stuck on one
            int target = next;
            if (m.Stuck < 0.3)
                for (int i = 0; i < 2 && way.Next[target] != target && _paths.Between(_m.World, target, way.Next[target]) < 0; i++) target = way.Next[target];
            var gap = _paths[target] - f.Body.Feet;
            // Not all on one line: each keeps to the left, the middle or the right where there is room
            if (f.Id % 3 != 1 && m.Stuck < 0.1 && way.Far[target] > 3 && gap.HorizontalLength > 0.8)
            {
                double lane = (f.Id % 3 - 1) * 1.3 / gap.HorizontalLength;
                var beside = gap + new Vec3(-gap.Z * lane, 0, gap.X * lane);
                double length = beside.HorizontalLength;
                if ((_tick + f.Id) % 8 == 0)
                    m.Lane = _paths.Near(f.Body.Feet + beside, way) is >= 0 and var other && way.Far[other] < way.Far[at]
                        && _m.World.Ray(f.Body.Feet + new Vec3(0, 0.9, 0), beside * (1 / beside.Length), length + 0.6) == null;
                if (m.Lane) gap = beside;
            }
            // Waits a few metres from a wall that is still up, for the cannons to open it
            bool closed = wall >= 0;
            for (int i = 0, p = next; i < 9 && !closed && way.Next[p] != p; i++, p = way.Next[p]) closed = _paths.Between(_m.World, p, way.Next[p]) >= 0;
            if (!closed && way.Goal != at && gap.HorizontalLength > 0.05) (wx, wz) = (gap.X / gap.HorizontalLength, gap.Z / gap.HorizontalLength);
            if (closed) m.Waited += dt;
            if (way.Goal == at) wantYaw = m.Yaw + 0.02; // on the post: looks round
            if (wx != 0 || wz != 0) wantYaw = Math.Atan2(wx, -wz);
        }
        if (m.Enemy >= 0 && _m.Fighters[m.Enemy] is { Alive: true } e)
        {
            m.SeenFor += dt;
            m.AimError = Math.Max(_skill.Steady, m.AimError - _skill.Settle * dt);
            m.AimTurn += dt * 2.3;
            var to = e.Chest - f.Eye;
            wantYaw = Math.Atan2(to.X, -to.Z) + Math.Cos(m.AimTurn) * m.AimError;
            wantPitch = Math.Atan2(to.Y, to.HorizontalLength) + Math.Sin(m.AimTurn * 1.3) * m.AimError * 0.5;
            m.Burst -= dt;
            if (m.Burst < -_rng.Range(0.3, 0.7)) m.Burst = _rng.Range(0.3, 0.8);
            fire = m.SeenFor > _skill.Reaction && m.Burst > 0 && Math.Abs(Math.IEEERemainder(wantYaw - m.Yaw, Math.Tau)) < 0.12;
            // Sidesteps in a fight; the besiegers keep pressing on
            if ((m.Strafe -= dt) < -1) m.Strafe = 1;
            double side = m.Strafe > 0 ? 1 : -1, press = f.Side == SiegeSide.Attack || way == null ? 0.7 : 0.25;
            (wx, wz) = (wx * press - to.Z / to.HorizontalLength * side * 0.6, wz * press + to.X / to.HorizontalLength * side * 0.6);
        }
        if (m.Trap >= 0 && _m.World.Stands(m.Trap))
        {
            var to = _m.World.Blocks[m.Trap].Middle - f.Eye;
            (wantYaw, wantPitch) = (Math.Atan2(to.X, -to.Z), Math.Atan2(to.Y, to.HorizontalLength));
            fire = Math.Abs(Math.IEEERemainder(wantYaw - m.Yaw, Math.Tau)) < 0.05 && Math.Abs(wantPitch - m.Pitch) < 0.05;
        }
        double turn = (m.Enemy >= 0 ? _skill.Turn : 9) * dt;
        m.Yaw += Math.Clamp(Math.IEEERemainder(wantYaw - m.Yaw, Math.Tau), -turn, turn);
        m.Pitch += Math.Clamp(wantPitch - m.Pitch, -turn, turn);

        bool going = wx * wx + wz * wz > 0.2;
        m.Stuck = going && (f.Body.Feet - m.Was).HorizontalLength < Balance.WalkSpeed * dt * 0.3 ? m.Stuck + dt : Math.Max(0, m.Stuck - dt * 0.5);
        m.Was = f.Body.Feet;
        if (m.Stuck > 1)
        {
            // Backs out sideways
            jump = true;
            double a = _rng.Range(0, Math.Tau);
            (wx, wz) = (Math.Cos(a), Math.Sin(a));
            if (m.Stuck > 1.4) m.Stuck = 0.2;
        }
        // The keys are relative to where the bot looks
        double sin = Math.Sin(m.Yaw), cos = Math.Cos(m.Yaw);
        return new Orders(new Steps(wx * sin - wz * cos, wx * cos + wz * sin, m.Yaw, run, jump), m.Pitch, fire, Reload: m.Enemy < 0 && f.Rounds < 12);
    }

    // ───────────── Cannons ─────────────

    private Orders Gun(Fighter f, Mind m)
    {
        var c = _m.Cannons[f.Cannon];
        if (c.Reload > 0 || m.Shell == null)
        {
            if (c.Reload < 1.5 && m.Shell == null)
            {
                m.Shell = f.Side == SiegeSide.Attack ? WallToBreak() : PeopleToHit(c);
                if (m.Shell is { } t)
                {
                    double miss = (t - c.Pivot).Length * _skill.Shell;
                    m.Shell = t + new Vec3(_rng.NextGaussian() * miss, _rng.NextGaussian() * miss * 0.6, _rng.NextGaussian() * miss);
                }
            }
            if (m.Shell == null) return new Orders(new Steps(0, 0, m.Yaw), m.Pitch);
        }
        var to = m.Shell.Value - c.Pivot;
        double yaw = Math.Atan2(to.X, -to.Z), pitch = SiegeMatch.PitchFor(c.Pivot, m.Shell.Value) ?? 0.3, turn = Balance.Dt * 1.2;
        double left = Math.IEEERemainder(yaw - m.Yaw, Math.Tau);
        m.Yaw += Math.Clamp(left, -turn, turn);
        m.Pitch += Math.Clamp(pitch - m.Pitch, -turn, turn);
        bool ready = c.Reload <= 0 && Math.Abs(left) < 0.01 && Math.Abs(pitch - m.Pitch) < 0.01;
        if (ready || Math.Abs(Math.IEEERemainder(yaw - c.At.Yaw, Math.Tau)) > Balance.CannonTurn) m.Shell = null;
        return new Orders(new Steps(0, 0, m.Yaw), m.Pitch, Fire: ready);
    }

    /// <summary>The first wall on the shortest way from the camp to the throne, or −1.</summary>
    private int FirstWall()
    {
        var way = Way(_throne, through: true);
        for (int p = _camp; way.Next[p] >= 0 && way.Next[p] != p; p = way.Next[p])
            if (_paths.Between(_m.World, p, way.Next[p]) is >= 0 and var wall) return wall;
        return -1;
    }

    /// <summary>The first wall on the shortest way to the throne; when that is out of the cannons' sight, any part of the front.</summary>
    private Vec3 WallToBreak()
    {
        if (FirstWall() is >= 0 and var wall && _m.World.Blocks[wall].Middle.Z > _m.World.FrontZ - 1) return _m.World.Blocks[wall].Middle;
        var front = Enumerable.Range(0, _m.World.Blocks.Count).Where(i => _m.World.Stands(i) && _m.World.Blocks[i] is { Repairable: true } b
            && Math.Abs(b.Middle.Z - _m.World.FrontZ) < 0.5 && b.Middle.Y > _m.World.FrontFrom).ToList();
        return front.Count == 0 ? _m.World.ThroneNow : _m.World.Blocks[front[_rng.NextInt(front.Count)]].Middle;
    }

    /// <summary>A besieger in the open, the nearest first.</summary>
    private Vec3? PeopleToHit(CannonState c)
    {
        var seen = _m.Fighters.Where(e => e.Alive && e.Side == SiegeSide.Attack && e.Body.Feet.Z > _m.World.FrontZ + 3 && _m.World.Sees(c.Pivot + SiegeMatch.Direction(c.At.Yaw, 0) * 2.6, e.Chest))
            .OrderBy(e => (e.Body.Feet - c.Pivot).Length).FirstOrDefault();
        return seen == null ? null : seen.Body.Feet + (seen.Body.Velocity with { Y = 0 }) * ((seen.Body.Feet - c.Pivot).Length / Balance.CannonSpeed);
    }

    // ───────────── Rebuilding ─────────────

    private Orders? Repair(Fighter f, Mind m)
    {
        if (_m.Stone < 60 || (m.Enemy >= 0 && (_m.Fighters[m.Enemy].Body.Feet - f.Body.Feet).Length < 25)) return null;
        var world = _m.World;
        if ((m.MendFor -= Balance.Dt) <= 0 || m.Mend < 0 || world.StrengthOf(m.Mend) >= world.Blocks[m.Mend].Strength)
        {
            // What lets the enemy in comes first, then the rest by distance; the garden wall is left to people
            m.Mend = -1;
            m.MendFor = 25;
            if (_rng.NextInt(4) == 0) m.Hopeless.Clear();
            double best = double.PositiveInfinity;
            for (int i = 0; i < world.Blocks.Count; i++)
            {
                var b = world.Blocks[i];
                if (!b.Repairable || b.Frame || world.StrengthOf(i) >= b.Strength || m.Hopeless.Contains(i) || _minds.Any(o => o != null && o != m && o.Mend == i) || b.Min.Y >= world.MendTop || b.Middle.Z > world.MendSouth || (!world.Stands(i) && !world.Held(i))) continue;
                double floor = Math.Floor((b.Min.Y + 0.2) / SiegeMap.Storey) * SiegeMap.Storey;
                if (b.Min.Y > floor + 3) continue;
                double d = (b.Middle - f.Body.Feet).Length + (world.Stands(i) ? 40 : 0) + _rng.Range(0, 5);
                if (d < best) (m.Mend, best) = (i, d);
            }
            if (m.Mend < 0) return null;
        }
        var wall = world.Blocks[m.Mend];
        var gap = wall.Middle - f.Eye;
        // Close enough and in sight: turn to it and hold the key
        if (wall.DistanceTo(f.Eye) < Balance.MendReach - 1.2 && Math.Abs(wall.Min.Y - f.Body.Feet.Y) < 3)
        {
            double wantYaw = Math.Atan2(gap.X, -gap.Z), wantPitch = Math.Atan2(gap.Y, Math.Max(0.1, gap.HorizontalLength)), turn = 6 * Balance.Dt;
            m.Yaw += Math.Clamp(Math.IEEERemainder(wantYaw - m.Yaw, Math.Tau), -turn, turn);
            m.Pitch += Math.Clamp(wantPitch - m.Pitch, -turn, turn);
            // Stands clear of the hole
            double back = wall.DistanceTo(f.Body.Feet with { Y = wall.Middle.Y }) < 0.7 ? -0.5 : 0;
            return new Orders(new Steps(back, 0, m.Yaw), m.Pitch, Mend: true);
        }
        double foot = Math.Floor((wall.Min.Y + 0.2) / SiegeMap.Storey) * SiegeMap.Storey;
        // From inside the house: the panel's middle, moved a little towards the middle of the castle
        var stand = new Vec3(wall.Middle.X - Math.Sign(wall.Middle.X) * (wall.Size.X < 1.3 ? 1.6 : 0), foot, wall.Middle.Z - Math.Sign(wall.Middle.Z) * (wall.Size.Z < 1.3 ? 1.6 : 0));
        int spot = _paths.Near(stand);
        if (spot >= 0 && !_mayRefresh && !_fields.ContainsKey((spot, false))) return null;
        if (spot < 0 || _paths.Near(f.Body.Feet, Way(spot)) < 0)
        {
            m.Hopeless.Add(m.Mend);
            m.Mend = -1;
            return null;
        }
        return Fight(f, m, Way(spot));
    }
}
