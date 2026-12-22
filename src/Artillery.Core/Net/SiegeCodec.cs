namespace Artillery.Core;

/// <summary>The siege's messages. <see cref="SiegeState"/> goes out twenty times a second to everyone, so what is only
/// looked at is rounded: places to a centimetre, turns to a hundredth of a degree.</summary>
public static partial class NetCodec
{
    private const int MaxFighters = Balance.FightersPerSide * 2, MaxOrders = 8;

    /// <summary>Messages that are no use late: they go the fast way and may get lost.</summary>
    public static bool MayGetLost(NetMessage m) => m is OrdersMsg or SiegeState or VoiceMsg;

    /// <summary>Orders as they come out at the other end, so that both sides reckon with the same numbers.</summary>
    public static Orders Rounded(Orders o) => o with
    {
        Pitch = Angle(o.Pitch),
        Steps = o.Steps with { Forward = Math.Round(Math.Clamp(o.Steps.Forward, -1, 1) * 100) / 100, Right = Math.Round(Math.Clamp(o.Steps.Right, -1, 1) * 100) / 100, Yaw = Angle(o.Steps.Yaw) },
    };

    private static float Angle(double a) => double.IsFinite(a) ? (float)a : 0;

    private static void WriteSiege(BinaryWriter w, NetMessage m)
    {
        switch (m)
        {
            case JoinGroup j: w.Write((byte)M.JoinGroup); w.Write((byte)j.Side); w.Write((byte)j.Group); break;
            case OrdersMsg o:
                w.Write((byte)M.Orders); w.Write(o.First); w.Write((float)o.Seen); w.Write((byte)o.Orders.Length);
                foreach (var x in o.Orders)
                {
                    var s = x.Steps;
                    w.Write((byte)((s.Run ? 1 : 0) | (s.Jump ? 2 : 0) | (s.Crouch ? 4 : 0) | (x.Fire ? 8 : 0) | (x.Reload ? 16 : 0) | (x.Use ? 32 : 0) | (x.Mend ? 64 : 0)));
                    w.Write((sbyte)Math.Round(s.Forward * 100)); w.Write((sbyte)Math.Round(s.Right * 100)); w.Write((float)s.Yaw); w.Write((float)x.Pitch);
                }
                break;
            case VoiceMsg v: w.Write((byte)M.Voice); w.Write((sbyte)v.From); w.Write(v.Number); w.Write(v.Sound); break;
            case SiegeStart s:
                w.Write((byte)M.SiegeStart); w.Write((byte)s.You); w.Write(s.Seats.Length);
                foreach (var x in s.Seats) Write(w, x);
                Write(w, s.Walls); Write(w, s.Style); w.Write(s.RejoinKey); w.Write((byte)s.Map);
                break;
            case SeatMsg s: w.Write((byte)M.Seat); w.Write((byte)s.Id); Write(w, s.Seat); break;
            case SiegeState s:
                w.Write((byte)M.SiegeState); w.Write(s.Tick); w.Write((float)s.TimeLeft); w.Write((float)s.Capture); w.Write(s.Contested); w.Write((float)s.Stone);
                w.Write((byte)(s.Winner is { } won ? 1 + (int)won : 0));
                w.Write((byte)s.Fighters.Length);
                foreach (var f in s.Fighters)
                {
                    w.Write((byte)((f.Grounded ? 1 : 0) | (f.Crouched ? 2 : 0) | (f.Mending ? 4 : 0) | (f.Reloading ? 8 : 0)));
                    w.Write((byte)Math.Clamp(Math.Ceiling(f.Health), 0, 255)); // whoever lives has at least one
                    Place(w, f.Feet);
                    foreach (double v in new[] { f.Velocity.X, f.Velocity.Y, f.Velocity.Z }) w.Write((sbyte)Math.Clamp(Math.Round(v * 10), -127, 127));
                    w.Write((ushort)(int)Math.Round(Math.IEEERemainder(f.Yaw, Math.Tau) / Math.Tau * 65536));
                    w.Write((sbyte)Math.Round(f.Pitch * 80));
                    w.Write((sbyte)f.Cannon);
                    w.Write((byte)Math.Min(255, f.Kills)); w.Write((byte)Math.Min(255, f.Deaths));
                }
                w.Write((byte)s.Cannons.Length);
                foreach (var c in s.Cannons) { w.Write((float)c.Yaw); w.Write((float)c.Pitch); w.Write((float)c.Reload); w.Write((sbyte)c.Gunner); }
                w.Write((byte)Math.Min(s.Balls.Length, 32));
                foreach (var b in s.Balls.Take(32)) { w.Write(b.Id); w.Write((byte)b.By); Place(w, b.At); Place(w, b.Velocity); }
                var y = s.You;
                w.Write(y.Order); Exact(w, y.Feet); Exact(w, y.Velocity); w.Write(y.Grounded); w.Write(y.Crouched); w.Write((byte)y.Rounds);
                w.Write((float)y.Reloading); w.Write((float)y.Cooldown); w.Write((float)y.Bloom); w.Write((float)y.RespawnIn); w.Write((float)y.Facing);
                w.Write((float)s.OutpostTaken); w.Write((byte)s.OutpostOf);
                break;
            case SiegeNews n:
                w.Write((byte)M.SiegeNews);
                w.Write(n.Shots.Length);
                foreach (var s in n.Shots) { w.Write((byte)s.Who); Place(w, s.From); Place(w, s.To); w.Write((sbyte)s.Hit); w.Write(s.Stopped); }
                w.Write(n.Cannons.Length);
                foreach (int c in n.Cannons) w.Write((byte)c);
                w.Write(n.Bursts.Length);
                foreach (var b in n.Bursts) Place(w, b);
                w.Write(n.Hurts.Length);
                foreach (var h in n.Hurts) { w.Write((byte)h.Who); w.Write((byte)h.By); w.Write((float)h.Damage); }
                w.Write(n.Deaths.Length);
                foreach (var d in n.Deaths) { w.Write((byte)d.Who); w.Write((byte)d.By); w.Write(d.Head); }
                Write(w, n.Walls);
                break;
        }
    }

    private static NetMessage ReadSiege(BinaryReader r, M type)
    {
        switch (type)
        {
            case M.JoinGroup: return new JoinGroup(ReadSide(r), ReadGroup(r));
            case M.Orders:
            {
                int first = r.ReadInt32();
                double seen = Finite(r.ReadSingle());
                var orders = new Orders[Few(r, MaxOrders)];
                for (int i = 0; i < orders.Length; i++)
                {
                    int f = r.ReadByte();
                    double forward = Math.Clamp(r.ReadSByte() / 100.0, -1, 1), right = Math.Clamp(r.ReadSByte() / 100.0, -1, 1);
                    orders[i] = new Orders(new Steps(forward, right, Finite(r.ReadSingle()), (f & 1) != 0, (f & 2) != 0, (f & 4) != 0),
                        Finite(r.ReadSingle()), (f & 8) != 0, (f & 16) != 0, (f & 32) != 0, (f & 64) != 0);
                }
                return new OrdersMsg(first, seen, orders);
            }
            case M.Voice:
            {
                int from = r.ReadSByte();
                ushort number = r.ReadUInt16();
                var sound = r.ReadBytes(Voice.FrameBytes);
                if (sound.Length != Voice.FrameBytes) throw new InvalidDataException("Short voice");
                return new VoiceMsg(from, number, sound);
            }
            case M.SiegeStart:
            {
                int you = r.ReadByte();
                var seats = new SiegeSeat[Count(r, MaxFighters)];
                for (int i = 0; i < seats.Length; i++) seats[i] = ReadSeat(r);
                if (you >= seats.Length) throw new InvalidDataException("Bad place");
                return new SiegeStart(you, seats, ReadWalls(r), ReadStyle(r), r.ReadUInt64(), ReadMap(r));
            }
            case M.Seat: return new SeatMsg(r.ReadByte(), ReadSeat(r));
            case M.SiegeState:
            {
                int tick = r.ReadInt32();
                double left = Finite(r.ReadSingle()), capture = Finite(r.ReadSingle());
                bool contested = r.ReadBoolean();
                double stone = Finite(r.ReadSingle());
                SiegeSide? winner = r.ReadByte() switch { 0 => null, 1 => SiegeSide.Defence, 2 => SiegeSide.Attack, _ => throw new InvalidDataException("Bad winner") };
                var fighters = new FighterState[Few(r, MaxFighters)];
                for (int i = 0; i < fighters.Length; i++)
                {
                    int f = r.ReadByte(), health = r.ReadByte();
                    var feet = ReadPlace(r);
                    var velocity = new Vec3(r.ReadSByte() / 10.0, r.ReadSByte() / 10.0, r.ReadSByte() / 10.0);
                    double yaw = r.ReadUInt16() * Math.Tau / 65536, pitch = r.ReadSByte() / 80.0;
                    fighters[i] = new FighterState(feet, velocity, yaw, pitch, health, r.ReadSByte(), (f & 1) != 0, (f & 2) != 0, (f & 4) != 0, (f & 8) != 0, r.ReadByte(), r.ReadByte());
                }
                var cannons = new GunState[Few(r, 32)];
                for (int i = 0; i < cannons.Length; i++) cannons[i] = new GunState(Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle()), r.ReadSByte());
                var balls = new BallState[Few(r, 32)];
                for (int i = 0; i < balls.Length; i++) balls[i] = new BallState(r.ReadInt32(), r.ReadByte(), ReadPlace(r), ReadPlace(r));
                var you = new OwnState(r.ReadInt32(), ReadExact(r), ReadExact(r), r.ReadBoolean(), r.ReadBoolean(), r.ReadByte(),
                    Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle()));
                return new SiegeState(tick, left, capture, contested, stone, winner, fighters, cannons, balls, you, Finite(r.ReadSingle()), ReadSide(r));
            }
            default:
            {
                var shots = new SiegeShot[Count(r, 4096)];
                for (int i = 0; i < shots.Length; i++) shots[i] = new SiegeShot(r.ReadByte(), ReadPlace(r), ReadPlace(r), r.ReadSByte(), r.ReadBoolean());
                var cannons = new int[Count(r, 256)];
                for (int i = 0; i < cannons.Length; i++) cannons[i] = r.ReadByte();
                var bursts = new Vec3[Count(r, 256)];
                for (int i = 0; i < bursts.Length; i++) bursts[i] = ReadPlace(r);
                var hurts = new SiegeHurt[Count(r, 4096)];
                for (int i = 0; i < hurts.Length; i++) hurts[i] = new SiegeHurt(r.ReadByte(), r.ReadByte(), Finite(r.ReadSingle()));
                var deaths = new SiegeDeath[Count(r, 1024)];
                for (int i = 0; i < deaths.Length; i++) deaths[i] = new SiegeDeath(r.ReadByte(), r.ReadByte(), r.ReadBoolean());
                return new SiegeNews(shots, cannons, bursts, hurts, deaths, ReadWalls(r));
            }
        }
    }

    private static int Few(BinaryReader r, int max) => r.ReadByte() is var n && n <= max ? n : throw new InvalidDataException($"Bad count {n}");

    private static SiegeSide ReadSide(BinaryReader r) => (SiegeSide)r.ReadByte() is var s && Enum.IsDefined(s) ? s : throw new InvalidDataException("Bad side");
    private static int ReadGroup(BinaryReader r) => Few(r, Balance.GroupsPerSide - 1);

    private static void Write(BinaryWriter w, SiegeSeat s) { w.Write(s.Name); w.Write((byte)s.Side); w.Write((byte)s.Group); w.Write(s.Bot); }
    private static SiegeSeat ReadSeat(BinaryReader r) => new(Name(r.ReadString()), ReadSide(r), ReadGroup(r), r.ReadBoolean());

    private static void Write(BinaryWriter w, WallState[] walls)
    {
        w.Write(walls.Length);
        foreach (var x in walls) { w.Write((ushort)x.Block); w.Write((float)x.Strength); w.Write(x.Stands); }
    }

    private static WallState[] ReadWalls(BinaryReader r)
    {
        var walls = new WallState[Count(r, ushort.MaxValue)];
        for (int i = 0; i < walls.Length; i++) walls[i] = new WallState(r.ReadUInt16(), Finite(r.ReadSingle()), r.ReadBoolean());
        return walls;
    }

    /// <summary>To a centimetre, up to 327 m from the middle.</summary>
    private static void Place(BinaryWriter w, Vec3 p)
    {
        foreach (double v in new[] { p.X, p.Y, p.Z }) w.Write((short)Math.Clamp(Math.Round(v * 100), short.MinValue, short.MaxValue));
    }

    private static Vec3 ReadPlace(BinaryReader r) => new(r.ReadInt16() / 100.0, r.ReadInt16() / 100.0, r.ReadInt16() / 100.0);
    private static void Exact(BinaryWriter w, Vec3 p) { w.Write(p.X); w.Write(p.Y); w.Write(p.Z); }
    private static Vec3 ReadExact(BinaryReader r) => new(Finite(r.ReadDouble()), Finite(r.ReadDouble()), Finite(r.ReadDouble()));
}
