using System.Text;

namespace Artillery.Core;

/// <summary>
/// Compact binary encoding of <see cref="NetMessage"/>s. The first byte is the message type.
/// <see cref="Decode"/> throws <see cref="InvalidDataException"/> on anything malformed.
/// </summary>
public static partial class NetCodec
{
    /// <summary>Bump on any change to the messages or the rules, so old builds can't join.</summary>
    public const int Protocol = 20;

    public const int MaxNameLength = 16;
    public const int MaxChatLength = 200;
    public const int MaxPasswordLength = 32;
    /// <summary>Bytes. Nothing a client has to say is longer than this.</summary>
    public const int MaxClientMessage = 2048;

    private enum M : byte { Hello = 1, SetReady, Intent, Rejected, Lobby, Start, Event, Snapshot, Profile, SetUp, StartRequest, Say, Chat, JoinCrew, Station, Aim, Mark, Crew, Walker, Kick, People, JoinGroup, Orders, Voice, SiegeStart, Seat, SiegeState, SiegeNews }
    private enum E : byte { Shot = 1, Impact, Damaged, Destroyed, Revealed, Repaired, FortStarted, FortDone, Coins, Respawned, Ended, MenKilled, Loaded, Fire, Moved, Spot, WaveStart, WaveEnd, Sighted, Intercept, SquadSeen, SquadHurt, Volley, Guard }
    private enum I : byte { Fire = 1, BuyWeapon, Equip, Upgrade, Crew, Hold, Builder, Fort, Load, Cover, Douse, Move, Restock, TakeCrate, PlaceCrate, AirDefense, HireSquad, RecallSquad }

    public static byte[] Encode(NetMessage m)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms, Encoding.UTF8);
        switch (m)
        {
            case Hello h: w.Write((byte)M.Hello); w.Write(h.Name); w.Write(h.Protocol); w.Write(h.RejoinKey); w.Write(h.Password); break;
            case KickPlayer k: w.Write((byte)M.Kick); w.Write(k.Name); break;
            case PeopleMsg p:
                w.Write((byte)M.People); w.Write(p.Others.Length);
                foreach (var n in p.Others) w.Write(n);
                break;
            case SetReady r: w.Write((byte)M.SetReady); w.Write(r.Ready); break;
            case SetProfile p: w.Write((byte)M.Profile); w.Write(p.Name); w.Write((byte)p.Team); w.Write(p.Look.ToBytes()); break;
            case SetUpMatch u: w.Write((byte)M.SetUp); Write(w, u.Style); w.Write((byte)u.BotSkill); w.Write((byte)u.Mode); w.Write((byte)u.Map); Write(w, u.Bots); break;
            case StartRequest: w.Write((byte)M.StartRequest); break;
            case JoinCrew j: w.Write((byte)M.JoinCrew); w.Write(j.Commander); break;
            case SetStation s: w.Write((byte)M.Station); w.Write((byte)s.Station); break;
            case AimMsg a: w.Write((byte)M.Aim); w.Write(a.Azimuth); w.Write(a.Distance); break;
            case WalkerMsg f:
                w.Write((byte)M.Walker); w.Write(f.Name); w.Write(f.PlayerId); w.Write(f.Look.ToBytes());
                w.Write(f.X); w.Write(f.Z); w.Write(f.Floor); w.Write(f.Yaw); w.Write(f.Out); w.Write(f.Carrying);
                break;
            case MarkMsg k: w.Write((byte)M.Mark); w.Write(k.From); w.Write(k.X); w.Write(k.Z); break;
            case CrewMsg c:
                w.Write((byte)M.Crew); w.Write(c.You); w.Write(c.Mates.Length);
                foreach (var x in c.Mates) { w.Write(x.Name); w.Write((byte)x.Station); }
                break;
            case Say s: w.Write((byte)M.Say); w.Write(s.Text); w.Write(s.TeamOnly); break;
            case ChatMsg c: w.Write((byte)M.Chat); w.Write(c.From); w.Write((byte)c.Team); w.Write(c.TeamOnly); w.Write(c.Text); break;
            case IntentMsg i: w.Write((byte)M.Intent); Write(w, i.Intent); break;
            case Rejected r: w.Write((byte)M.Rejected); w.Write((byte)r.Reason); break;
            case LobbyInfo l:
                w.Write((byte)M.Lobby); w.Write(l.ServerName); w.Write(l.FillTo); w.Write(l.You);
                w.Write(l.Players.Length);
                foreach (var p in l.Players) { w.Write(p.Name); w.Write(p.Ready); w.Write(p.IsLeader); w.Write((byte)p.Team); w.Write(p.Look.ToBytes()); w.Write(p.CrewOf); w.Write((byte)p.Side); w.Write((byte)p.Group); }
                Write(w, l.Style);
                w.Write((byte)l.BotSkill);
                w.Write((byte)l.Mode);
                w.Write((byte)l.Map);
                Write(w, l.Bots);
                break;
            case MatchStart s:
                w.Write((byte)M.Start); w.Write(s.Seed); w.Write(s.YourId);
                w.Write(s.Slots.Length);
                foreach (var p in s.Slots) { w.Write(p.Name); w.Write(p.IsBot); w.Write((byte)p.Team); w.Write(p.Look.ToBytes()); }
                Write(w, s.State);
                w.Write(s.Revealed.Length);
                foreach (var r in s.Revealed) Write(w, r);
                Write(w, s.Style);
                w.Write(s.RejoinKey);
                w.Write((byte)s.Mode);
                break;
            case EventMsg e: w.Write((byte)M.Event); Write(w, e.Event); break;
            case SnapshotMsg s: w.Write((byte)M.Snapshot); Write(w, s.State); break;
            case JoinGroup or OrdersMsg or VoiceMsg or SiegeStart or SeatMsg or SiegeState or SiegeNews: WriteSiege(w, m); break;
            default: throw new ArgumentException($"Unknown message {m.GetType().Name}");
        }
        return ms.ToArray();
    }

    public static NetMessage Decode(byte[] data)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
            NetMessage m = (M)r.ReadByte() switch
            {
                M.Hello => ReadHello(r),
                M.SetReady => new SetReady(r.ReadBoolean()),
                M.Profile => new SetProfile(Name(r.ReadString()), ReadTeam(r), ReadLook(r, profile: true)),
                M.SetUp => new SetUpMatch(ReadStyle(r), ReadSkill(r), ReadMode(r), ReadMap(r), ReadBots(r)),
                M.JoinCrew => new JoinCrew(Clean(r.ReadString(), MaxNameLength)),
                M.Kick => new KickPlayer(Clean(r.ReadString(), MaxNameLength)),
                M.People => ReadPeople(r),
                M.Station => new SetStation(ReadStation(r)),
                M.Aim => new AimMsg(Finite(r.ReadDouble()), Finite(r.ReadDouble())),
                M.Mark => new MarkMsg(r.ReadString(), Finite(r.ReadDouble()), Finite(r.ReadDouble())),
                M.Crew => ReadCrew(r),
                M.Walker => new WalkerMsg(r.ReadString(), r.ReadInt32(), ReadLook(r),
                    Finite(r.ReadDouble()), Finite(r.ReadDouble()), Finite(r.ReadDouble()), Finite(r.ReadDouble()), r.ReadBoolean(), r.ReadBoolean()),
                M.StartRequest => new StartRequest(),
                M.Say => new Say(Chat(r.ReadString()), r.ReadBoolean()),
                M.Chat => new ChatMsg(r.ReadString(), ReadTeam(r), r.ReadBoolean(), Chat(r.ReadString())),
                M.Intent => new IntentMsg(ReadIntent(r)),
                M.Rejected => new Rejected((RejectReason)r.ReadByte()),
                M.Lobby => ReadLobby(r),
                M.Start => ReadStart(r),
                M.Event => new EventMsg(ReadEvent(r)),
                M.Snapshot => new SnapshotMsg(ReadSnapshot(r)),
                >= M.JoinGroup and <= M.SiegeNews and var t => ReadSiege(r, t),
                var t => throw new InvalidDataException($"Unknown message type {t}"),
            };
            if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("Trailing bytes");
            return m;
        }
        catch (Exception e) when (e is EndOfStreamException or IOException or ArgumentException or DecoderFallbackException or FormatException or InvalidCastException or OverflowException)
        {
            throw new InvalidDataException("Malformed message", e);
        }
    }

    /// <summary>Trims and shortens a player name; empty names become "?".</summary>
    public static string Name(string s)
    {
        s = Clean(s, MaxNameLength);
        return s.Length == 0 ? "?" : s;
    }

    /// <summary>One line of chat, trimmed and shortened.</summary>
    public static string Chat(string s) => Clean(s, MaxChatLength);

    public static string Password(string s) => Clean(s, MaxPasswordLength);

    private static string Clean(string s, int max)
    {
        s = new string(s.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return s.Length > max ? s[..max] : s;
    }

    private static Team ReadTeam(BinaryReader r)
    {
        var t = (Team)r.ReadByte();
        return Enum.IsDefined(t) ? t : throw new InvalidDataException("Bad team");
    }

    private static PlayerLook ReadLook(BinaryReader r, bool profile = false)
    {
        var bytes = r.ReadBytes(PlayerLook.Size);
        if (bytes.Length != PlayerLook.Size) throw new InvalidDataException("Short look");
        if (profile) return PlayerLook.Read(bytes).Sanitized();
        if (PlayerLook.TryRead(bytes, out var look)) return look;
        throw new InvalidDataException("Bad look");
    }

    private static BotSkill ReadSkill(BinaryReader r)
    {
        var skill = (BotSkill)r.ReadByte();
        return Enum.IsDefined(skill) ? skill : throw new InvalidDataException("Bad bot skill");
    }

    private static GameMode ReadMode(BinaryReader r)
    {
        var mode = (GameMode)r.ReadByte();
        return Enum.IsDefined(mode) ? mode : throw new InvalidDataException("Bad mode");
    }

    private static Station ReadStation(BinaryReader r)
    {
        var s = (Station)r.ReadByte();
        return Enum.IsDefined(s) ? s : throw new InvalidDataException("Bad station");
    }

    private static CrewMsg ReadCrew(BinaryReader r)
    {
        int you = r.ReadInt32();
        var mates = new CrewMate[Count(r, Balance.MaxGunCrew)];
        for (int i = 0; i < mates.Length; i++) mates[i] = new CrewMate(r.ReadString(), ReadStation(r));
        return new CrewMsg(mates, you);
    }

    private static PeopleMsg ReadPeople(BinaryReader r)
    {
        var names = new string[Count(r, 64)];
        for (int i = 0; i < names.Length; i++) names[i] = Name(r.ReadString());
        return new PeopleMsg(names);
    }

    private static int Count(BinaryReader r, int max)
    {
        int n = r.ReadInt32();
        if (n < 0 || n > max) throw new InvalidDataException($"Bad count {n}");
        return n;
    }

    private static Hello ReadHello(BinaryReader r)
    {
        string name = Name(r.ReadString());
        int protocol = r.ReadInt32();
        if (protocol == Protocol) return new Hello(name, protocol, r.ReadUInt64(), Password(r.ReadString()));
        // Another version may say more or less after this; it only has to be told that its version is wrong.
        r.BaseStream.Seek(0, SeekOrigin.End);
        return new Hello(name, protocol);
    }

    private static LobbyInfo ReadLobby(BinaryReader r)
    {
        string name = r.ReadString();
        int fill = r.ReadInt32(), you = r.ReadInt32();
        var players = new LobbyPlayer[Count(r, 64)];
        for (int i = 0; i < players.Length; i++) players[i] = new LobbyPlayer(r.ReadString(), r.ReadBoolean(), r.ReadBoolean(), ReadTeam(r), ReadLook(r), r.ReadString(), ReadSide(r), ReadGroup(r));
        var style = ReadStyle(r);
        return new LobbyInfo(name, fill, players, you, style, ReadSkill(r), ReadMode(r), ReadMap(r), ReadBots(r));
    }

    private static void Write(BinaryWriter w, SiegeBotCount b) { w.Write((byte)b.Of(SiegeSide.Defence)); w.Write((byte)b.Of(SiegeSide.Attack)); }

    private static SiegeBotCount ReadBots(BinaryReader r)
    {
        int defenders = r.ReadByte(), attackers = r.ReadByte();
        return defenders <= Balance.FightersPerSide && attackers <= Balance.FightersPerSide ? SiegeBotCount.Of(defenders, attackers) : throw new InvalidDataException("Too many bots");
    }

    private static SiegeMapId ReadMap(BinaryReader r)
    {
        var map = (SiegeMapId)r.ReadByte();
        return Enum.IsDefined(map) ? map : throw new InvalidDataException("Bad siege map");
    }

    private static void Write(BinaryWriter w, MapStyle s)
    {
        w.Write((byte)s.Biome);
        w.Write((byte)s.Time);
    }

    private static MapStyle ReadStyle(BinaryReader r)
    {
        var biome = (Biome)r.ReadByte();
        var time = (DayTime)r.ReadByte();
        if (!Enum.IsDefined(biome) || !Enum.IsDefined(time)) throw new InvalidDataException("Bad map style");
        return new MapStyle(biome, time);
    }

    private static MatchStart ReadStart(BinaryReader r)
    {
        ulong seed = r.ReadUInt64();
        int you = r.ReadInt32();
        var slots = new PlayerSlot[Count(r, Balance.MaxPlayers)];
        for (int i = 0; i < slots.Length; i++) slots[i] = new PlayerSlot(r.ReadString(), r.ReadBoolean(), ReadTeam(r), ReadLook(r));
        var state = ReadSnapshot(r);
        var rev = new BaseRevealed[Count(r, 64)];
        for (int i = 0; i < rev.Length; i++) rev[i] = (BaseRevealed)ReadEvent(r);
        return new MatchStart(seed, slots, you, state, rev, ReadStyle(r), r.ReadUInt64(), ReadMode(r));
    }

    // ── Intents ──

    private static void Write(BinaryWriter w, Intent i)
    {
        switch (i)
        {
            case FireIntent f: w.Write((byte)I.Fire); w.Write(f.Azimuth); w.Write(f.Distance); break;
            case BuyWeaponIntent b: w.Write((byte)I.BuyWeapon); w.Write((byte)b.Weapon); break;
            case EquipWeaponIntent e: w.Write((byte)I.Equip); w.Write((byte)e.Weapon); break;
            case BuyUpgradeIntent u: w.Write((byte)I.Upgrade); w.Write((byte)u.Kind); break;
            case BuyCrewIntent: w.Write((byte)I.Crew); break;
            case SetCrewHoldIntent h: w.Write((byte)I.Hold); w.Write(h.Hold); break;
            case BuyAirDefenseIntent: w.Write((byte)I.AirDefense); break;
            case BuyBuilderIntent: w.Write((byte)I.Builder); break;
            case StartFortificationIntent: w.Write((byte)I.Fort); break;
            case LoadStepIntent l: w.Write((byte)I.Load); w.Write(l.Progress); break;
            case SetCoverIntent c: w.Write((byte)I.Cover); w.Write(c.Cover); break;
            case DouseIntent: w.Write((byte)I.Douse); break;
            case MoveBaseIntent: w.Write((byte)I.Move); break;
            case RestockIntent: w.Write((byte)I.Restock); break;
            case TakeCrateIntent: w.Write((byte)I.TakeCrate); break;
            case PlaceCrateIntent: w.Write((byte)I.PlaceCrate); break;
            case HireSquadIntent h: w.Write((byte)I.HireSquad); w.Write((byte)h.Kind); w.Write(h.SpotIndex); break;
            case RecallSquadIntent b: w.Write((byte)I.RecallSquad); w.Write(b.SquadId); break;
            default: throw new ArgumentException($"Unknown intent {i.GetType().Name}");
        }
    }

    private static Intent ReadIntent(BinaryReader r) => (I)r.ReadByte() switch
    {
        I.Fire => new FireIntent(Finite(r.ReadDouble()), Finite(r.ReadDouble())),
        I.BuyWeapon => new BuyWeaponIntent(Weapon(r)),
        I.Equip => new EquipWeaponIntent(Weapon(r)),
        I.Upgrade => new BuyUpgradeIntent(r.ReadByte() is var k && k < 4 ? (UpgradeKind)k : throw new InvalidDataException("Bad upgrade")),
        I.Crew => new BuyCrewIntent(),
        I.Hold => new SetCrewHoldIntent(r.ReadBoolean()),
        I.AirDefense => new BuyAirDefenseIntent(),
        I.Builder => new BuyBuilderIntent(),
        I.Load => new LoadStepIntent(Finite(r.ReadDouble())),
        I.Cover => new SetCoverIntent(r.ReadBoolean()),
        I.Douse => new DouseIntent(),
        I.Move => new MoveBaseIntent(),
        I.Restock => new RestockIntent(),
        I.TakeCrate => new TakeCrateIntent(),
        I.PlaceCrate => new PlaceCrateIntent(),
        I.HireSquad => new HireSquadIntent(ReadSquadKind(r), r.ReadInt32()),
        I.RecallSquad => new RecallSquadIntent(r.ReadInt32()),
        I.Fort => new StartFortificationIntent(),
        var t => throw new InvalidDataException($"Unknown intent {t}"),
    };

    private static WeaponId Weapon(BinaryReader r)
    {
        byte b = r.ReadByte();
        if (b >= Balance.Weapons.Length) throw new InvalidDataException("Bad weapon");
        return (WeaponId)b;
    }

    private static SquadKind ReadSquadKind(BinaryReader r)
    {
        var k = (SquadKind)r.ReadByte();
        return Enum.IsDefined(k) ? k : throw new InvalidDataException("Bad squad");
    }

    private static double Finite(double d) => double.IsFinite(d) ? d : throw new InvalidDataException("Not a number");

    // ── Events ──

    private static void Write(BinaryWriter w, Vec3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
    private static Vec3 Vec3(BinaryReader r) => new(r.ReadDouble(), r.ReadDouble(), r.ReadDouble());

    private static void Write(BinaryWriter w, GameEvent e)
    {
        switch (e)
        {
            case ShotFired s:
                w.Write((byte)E.Shot); w.Write(s.ShotId); w.Write(s.ShooterId); w.Write(s.SpotIndex); w.Write((byte)s.Weapon);
                w.Write(s.Azimuth); w.Write(s.Pitch); w.Write(s.Velocity); w.Write(s.Wind.X); w.Write(s.Wind.Z); w.Write(s.Seed);
                w.Write(s.ShellCount); w.Write(s.SpreadDeg); w.Write(s.SalvoInterval); w.Write(s.ByCrew); Write(w, s.Origin);
                break;
            case ShellSighted g:
                w.Write((byte)E.Sighted); w.Write(g.ShotId); w.Write(g.ShellIndex); w.Write(g.ShooterId); w.Write((byte)g.Weapon);
                Write(w, g.Position); Write(w, g.Velocity); w.Write(g.Wind.X); w.Write(g.Wind.Z); w.Write(g.Time);
                break;
            case ShellIntercepted a:
                w.Write((byte)E.Intercept); w.Write(a.ShotId); w.Write(a.ShellIndex);
                w.Write(a.ShooterId); w.Write(a.DefenderId); Write(w, a.Position);
                break;
            case ShellImpact i:
                w.Write((byte)E.Impact); w.Write(i.ShotId); w.Write(i.ShellIndex); w.Write(i.ShooterId); w.Write((byte)i.Weapon);
                Write(w, i.Position); w.Write(i.BlastRadius);
                break;
            case BaseDamaged d: w.Write((byte)E.Damaged); w.Write(d.TargetId); w.Write(d.AttackerId); w.Write(d.Damage); w.Write(d.HpLeft); w.Write(d.WallHpLeft); break;
            case BaseDestroyed d: w.Write((byte)E.Destroyed); w.Write(d.TargetId); w.Write(d.AttackerId); break;
            case BaseRevealed r: w.Write((byte)E.Revealed); w.Write(r.ObserverId); w.Write(r.TargetId); w.Write(r.SpotIndex); Write(w, r.Position); break;
            case BaseRepaired r: w.Write((byte)E.Repaired); w.Write(r.PlayerId); w.Write(r.Hp); w.Write(r.WallHp); break;
            case FortificationStarted f: w.Write((byte)E.FortStarted); w.Write(f.PlayerId); w.Write(f.Level); break;
            case FortificationCompleted f: w.Write((byte)E.FortDone); w.Write(f.PlayerId); w.Write(f.Level); w.Write(f.MaxHp); w.Write(f.Hp); w.Write(f.WallHp); break;
            case CoinsChanged c: w.Write((byte)E.Coins); w.Write(c.PlayerId); w.Write(c.Coins); w.Write(c.Delta); break;
            case PlayerRespawned p: w.Write((byte)E.Respawned); w.Write(p.PlayerId); w.Write(p.SpotIndex); break;
            case MatchEnded m: w.Write((byte)E.Ended); w.Write(m.WinnerId); break;
            case MenKilled k:
                w.Write((byte)E.MenKilled); w.Write(k.TargetId); w.Write(k.AttackerId); w.Write(k.CrewKilled); w.Write(k.BuildersKilled);
                w.Write(k.Crew); w.Write(k.Builders);
                break;
            case LoadStepped l: w.Write((byte)E.Loaded); w.Write(l.PlayerId); w.Write(l.Stage); break;
            case FireStarted f: w.Write((byte)E.Fire); w.Write(f.PlayerId); break;
            case BaseMoved b: w.Write((byte)E.Moved); w.Write(b.PlayerId); w.Write(b.SpotIndex); break;
            case SpotReport s: w.Write((byte)E.Spot); w.Write(s.PlayerId); w.Write(s.TargetId); w.Write(s.Add); w.Write(s.Right); break;
            case WaveStarted v: w.Write((byte)E.WaveStart); w.Write(v.Wave); w.Write(v.Attackers); break;
            case WaveEnded v: w.Write((byte)E.WaveEnd); w.Write(v.Wave); w.Write(v.Reward); break;
            case SquadSpotted s: w.Write((byte)E.SquadSeen); w.Write(s.PlayerId); w.Write(s.SquadId); w.Write(s.OwnerId); break;
            case SquadHurt h:
                w.Write((byte)E.SquadHurt); w.Write(h.SquadId); w.Write(h.OwnerId); w.Write(h.AttackerId); w.Write((byte)h.Kind);
                w.Write(h.Killed); w.Write(h.Left); w.Write(h.ByGuards);
                break;
            case SquadVolley v:
                w.Write((byte)E.Volley); w.Write(v.SquadId); w.Write(v.TargetId); w.Write(v.AttackerId); w.Write(v.Damage); w.Write(v.HpLeft); w.Write(v.WallHpLeft);
                break;
            case GuardKilled g: w.Write((byte)E.Guard); w.Write(g.TargetId); w.Write(g.AttackerId); w.Write(g.Guards); break;
            default: throw new ArgumentException($"Unknown event {e.GetType().Name}");
        }
    }

    private static GameEvent ReadEvent(BinaryReader r) => (E)r.ReadByte() switch
    {
        E.Shot => new ShotFired(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), Weapon(r), r.ReadDouble(), r.ReadDouble(), r.ReadDouble(),
            new Vec2(r.ReadDouble(), r.ReadDouble()), r.ReadUInt64(), r.ReadInt32(), r.ReadDouble(), r.ReadDouble(), r.ReadBoolean(), Vec3(r)),
        E.Sighted => new ShellSighted(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), Weapon(r), Vec3(r), Vec3(r), new Vec2(r.ReadDouble(), r.ReadDouble()), r.ReadDouble()),
        E.Intercept => new ShellIntercepted(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), Vec3(r)),
        E.Impact => new ShellImpact(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), Weapon(r), Vec3(r), r.ReadDouble()),
        E.Damaged => new BaseDamaged(r.ReadInt32(), r.ReadInt32(), r.ReadDouble(), r.ReadDouble(), r.ReadDouble()),
        E.Destroyed => new BaseDestroyed(r.ReadInt32(), r.ReadInt32()),
        E.Revealed => new BaseRevealed(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), Vec3(r)),
        E.Repaired => new BaseRepaired(r.ReadInt32(), r.ReadDouble(), r.ReadDouble()),
        E.FortStarted => new FortificationStarted(r.ReadInt32(), r.ReadInt32()),
        E.FortDone => new FortificationCompleted(r.ReadInt32(), r.ReadInt32(), r.ReadDouble(), r.ReadDouble(), r.ReadDouble()),
        E.Coins => new CoinsChanged(r.ReadInt32(), r.ReadDouble(), r.ReadDouble()),
        E.Respawned => new PlayerRespawned(r.ReadInt32(), r.ReadInt32()),
        E.Ended => new MatchEnded(r.ReadInt32()),
        E.Loaded => new LoadStepped(r.ReadInt32(), r.ReadInt32()),
        E.Fire => new FireStarted(r.ReadInt32()),
        E.Moved => new BaseMoved(r.ReadInt32(), r.ReadInt32()),
        E.Spot => new SpotReport(r.ReadInt32(), r.ReadInt32(), r.ReadDouble(), r.ReadDouble()),
        E.WaveStart => new WaveStarted(r.ReadInt32(), r.ReadInt32()),
        E.WaveEnd => new WaveEnded(r.ReadInt32(), r.ReadDouble()),
        E.MenKilled => new MenKilled(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32()),
        E.SquadSeen => new SquadSpotted(r.ReadInt32(), r.ReadInt32(), r.ReadInt32()),
        E.SquadHurt => new SquadHurt(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), ReadSquadKind(r), r.ReadInt32(), r.ReadInt32(), r.ReadBoolean()),
        E.Volley => new SquadVolley(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadDouble(), r.ReadDouble(), r.ReadDouble()),
        E.Guard => new GuardKilled(r.ReadInt32(), r.ReadInt32(), r.ReadInt32()),
        var t => throw new InvalidDataException($"Unknown event {t}"),
    };

    // ── Snapshots ──

    private static void Write(BinaryWriter w, MatchSnapshot s)
    {
        w.Write(s.Time);
        w.Write(s.Wave.Number); w.Write(s.Wave.Lives); w.Write(s.Wave.Break); w.Write(s.Wave.Left);
        w.Write(s.Players.Length);
        foreach (var p in s.Players)
        {
            w.Write(p.SpotIndex); w.Write(p.Hp); w.Write(p.WallHp); w.Write(p.Coins); w.Write(p.Alive); w.Write(p.IsBot); w.Write(p.RespawnTimer);
            w.Write(p.ReloadTimer); w.Write(p.ReadyTime); w.Write((byte)p.Weapon); w.Write(p.Kills); w.Write(p.Deaths);
            w.Write(p.DamageDealt); w.Write(p.Crew); w.Write(p.CrewHold);
            w.Write(p.Order.HasValue);
            if (p.Order is { } o) { w.Write(o.Azimuth); w.Write(o.Distance); }
            w.Write(p.Builders); w.Write(p.FortLevel); w.Write(p.BuildingLevel); w.Write(p.BuildProgress); w.Write(p.LastDamagedAt);
            w.Write(p.OwnedMask);
            w.Write(p.Upgrades.Length);
            foreach (var u in p.Upgrades) w.Write(u);
            w.Write(p.LoadStage); w.Write(p.InCover); w.Write(p.Fire); w.Write(p.MoveTimer);
            w.Write(p.Ammo?.Length ?? 0);
            foreach (int n in p.Ammo ?? []) w.Write(n);
            w.Write(p.RestockTimer); w.Write(p.Carrying); w.Write(p.Offset.X); w.Write(p.Offset.Z); w.Write(p.AirDefense); w.Write(p.Guards);
        }
        w.Write(s.Squads?.Length ?? 0);
        foreach (var q in s.Squads ?? [])
        {
            w.Write(q.Id); w.Write(q.OwnerId); w.Write((byte)q.Kind); w.Write((byte)q.State); w.Write(q.SpotIndex);
            w.Write(q.Men.Length);
            foreach (var man in q.Men) { w.Write(man.X); w.Write(man.Z); w.Write(man.Alive); }
        }
    }

    private static int[]? ReadAmmo(BinaryReader r)
    {
        var ammo = new int[Count(r, Balance.Weapons.Length)];
        for (int i = 0; i < ammo.Length; i++) ammo[i] = r.ReadInt32();
        return ammo.Length == 0 ? null : ammo;
    }

    private static MatchSnapshot ReadSnapshot(BinaryReader r)
    {
        double time = r.ReadDouble();
        var wave = new WaveInfo(r.ReadInt32(), r.ReadInt32(), r.ReadDouble(), r.ReadDouble());
        var players = new PlayerSnapshot[Count(r, Balance.MaxPlayers)];
        for (int i = 0; i < players.Length; i++)
        {
            int spot = r.ReadInt32();
            if (spot < 0 || spot >= Balance.SpotCount) throw new InvalidDataException("Bad spot");
            double hp = r.ReadDouble(), wall = r.ReadDouble(), coins = r.ReadDouble();
            bool alive = r.ReadBoolean(), bot = r.ReadBoolean();
            double respawn = r.ReadDouble(), reload = r.ReadDouble(), ready = r.ReadDouble();
            var weapon = Weapon(r);
            int kills = r.ReadInt32(), deaths = r.ReadInt32();
            double dmg = r.ReadDouble();
            int crew = r.ReadInt32();
            bool hold = r.ReadBoolean();
            CrewOrder? order = r.ReadBoolean() ? new CrewOrder(r.ReadDouble(), r.ReadDouble()) : null;
            int builders = r.ReadInt32(), fort = r.ReadInt32(), building = r.ReadInt32();
            double progress = r.ReadDouble(), lastDamaged = r.ReadDouble();
            int owned = r.ReadInt32();
            var ups = new int[Count(r, 8)];
            for (int k = 0; k < ups.Length; k++) ups[k] = r.ReadInt32();
            players[i] = new PlayerSnapshot(spot, hp, wall, coins, alive, bot, respawn, reload, ready, weapon, kills, deaths, dmg, crew, hold,
                order, builders, fort, building, progress, lastDamaged, owned, ups,
                r.ReadInt32(), r.ReadBoolean(), r.ReadDouble(), r.ReadDouble(), ReadAmmo(r), r.ReadDouble(), r.ReadBoolean(), new Vec2(Finite(r.ReadDouble()), Finite(r.ReadDouble())), Count(r, Balance.MaxAirDefense), Count(r, Balance.GuardCount));
        }
        var squads = new SquadSnapshot[Count(r, Balance.MaxPlayers * Balance.SquadLimit)];
        for (int i = 0; i < squads.Length; i++) squads[i] = ReadSquad(r, players.Length);
        return new MatchSnapshot(time, players, wave, squads);
    }

    private static SquadSnapshot ReadSquad(BinaryReader r, int players)
    {
        int id = r.ReadInt32(), owner = r.ReadInt32();
        if (owner < 0 || owner >= players) throw new InvalidDataException("Bad squad owner");
        var kind = ReadSquadKind(r);
        var state = (SquadState)r.ReadByte();
        int spot = r.ReadInt32();
        if (!Enum.IsDefined(state) || spot < -1 || spot >= Balance.SpotCount) throw new InvalidDataException("Bad squad");
        var men = new ManSnapshot[Count(r, Balance.Squad(kind).Men)];
        for (int i = 0; i < men.Length; i++) men[i] = new ManSnapshot((float)Finite(r.ReadSingle()), (float)Finite(r.ReadSingle()), r.ReadBoolean());
        return new SquadSnapshot(id, owner, kind, state, spot, men);
    }
}
