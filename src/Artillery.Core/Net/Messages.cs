namespace Artillery.Core;

/// <summary>Everything that travels over the network, both ways. Encoded by <see cref="NetCodec"/>.</summary>
public abstract record NetMessage;

// Client → server
/// <param name="RejoinKey">From <see cref="MatchStart"/>: takes the same base back in a running match. 0 = none.</param>
/// <param name="Password">The room's password, if it has one.</param>
public sealed record Hello(string Name, int Protocol, ulong RejoinKey = 0, string Password = "") : NetMessage;
public sealed record SetReady(bool Ready) : NetMessage;
/// <summary>Lobby: the player's own name, team and look.</summary>
public sealed record SetProfile(string Name, Team Team, PlayerLook Look) : NetMessage;
/// <summary>Lobby: serve at another player's gun instead of having an own castle. Empty = own castle.</summary>
public sealed record JoinCrew(string Commander) : NetMessage;
/// <summary>Lobby of a siege: the side to fight on and the group to talk with. A full one stays closed.</summary>
public sealed record JoinGroup(SiegeSide Side, int Group) : NetMessage;
/// <summary>Match: take a post at the shared gun.</summary>
public sealed record SetStation(Station Station) : NetMessage;
/// <summary>Where the gun points: from the gunner to the server, and on to the rest of the crew.</summary>
public sealed record AimMsg(double Azimuth, double Distance) : NetMessage;
/// <summary>A point on the map for the whole side. The server fills in who set it.</summary>
public sealed record MarkMsg(string From, double X, double Z) : NetMessage;
/// <summary>Lobby, leader only: map, bots and rules of the next match.</summary>
/// <param name="Bots">Siege only.</param>
public sealed record SetUpMatch(MapStyle Style, BotSkill BotSkill, GameMode Mode = GameMode.Battle, SiegeMapId Map = SiegeMapId.Palace, SiegeBotCount Bots = default) : NetMessage;

/// <summary>Siege: at most this many bots on each side; people come first. Counted down from a full side, so that the default fills it up.</summary>
public readonly record struct SiegeBotCount(int FewerDefenders, int FewerAttackers)
{
    public static SiegeBotCount Of(int defenders, int attackers) => new(Balance.FightersPerSide - defenders, Balance.FightersPerSide - attackers);
    public int Of(SiegeSide side) => Balance.FightersPerSide - (side == SiegeSide.Defence ? FewerDefenders : FewerAttackers);
    /// <summary>Bots that really play beside so many people.</summary>
    public int Beside(int people, SiegeSide side) => Math.Clamp(Of(side), 0, Math.Max(0, Balance.FightersPerSide - people));
    /// <summary>The same by group: they fill one after another. <paramref name="people"/>: how many are in each.</summary>
    public int[] ByGroup(SiegeSide side, IReadOnlyList<int> people)
    {
        int left = Beside(people.Sum(), side);
        var bots = new int[people.Count];
        for (int g = 0; g < bots.Length; g++) left -= bots[g] = Math.Clamp(Balance.GroupSize - people[g], 0, left);
        return bots;
    }
    /// <summary>For a player who changes sides: the odds stay as they were.</summary>
    public SiegeBotCount Swap() => new(FewerAttackers, FewerDefenders);
}
/// <summary>Lobby, leader only: start the match if <see cref="LobbyInfo.Problem"/> allows it.</summary>
public sealed record StartRequest : NetMessage;
/// <summary>Leader only, lobby or match: this person goes and stays out for a while.</summary>
public sealed record KickPlayer(string Name) : NetMessage;
/// <param name="TeamOnly">In a match, only for the sender's team. Everyone in the lobby sees every message.</param>
public sealed record Say(string Text, bool TeamOnly) : NetMessage;
public sealed record IntentMsg(Intent Intent) : NetMessage;

/// <summary>Posts of people who share one gun. Only the gunner aims and fires and only the loader loads; one person
/// alone does it all. The gun always has a gunner. Buying, cover, water and marks are open to all.</summary>
public enum Station : byte { Gunner, Loader, Spotter }

/// <summary>A person on foot in their castle: sent by the walker, passed on to their side with name, castle and figure
/// filled in by the server. Position is relative to the castle. Out = false once they are back at the gun.</summary>
public sealed record WalkerMsg(string Name, int PlayerId, PlayerLook Look, double X, double Z, double Floor, double Yaw,
    bool Out, bool Carrying) : NetMessage;

/// <summary>Siege: what this fighter does, tick by tick; the last few are repeated in each message, as some get lost.</summary>
/// <param name="First">Number of the first of the orders; they count up from the start.</param>
/// <param name="Seen">The moment of the match the others were shown at.</param>
public sealed record OrdersMsg(int First, double Seen, Orders[] Orders) : NetMessage;
/// <summary>Siege: a piece of speech (<see cref="Voice"/>). The server passes it on to the speaker's own group and to
/// nobody else, and fills in whose it is.</summary>
public sealed record VoiceMsg(int From, ushort Number, byte[] Sound) : NetMessage;

// Server → client
public sealed record CrewMate(string Name, Station Station);
/// <summary>The people at this client's gun, sent whenever it changes. One person alone gets it too.</summary>
public sealed record CrewMsg(CrewMate[] Mates, int You) : NetMessage;
public enum RejectReason { WrongVersion = 0, Full = 1, InProgress = 2, NameTaken = 3, Kicked = 4, Banned = 5, NeedPassword = 6, WrongPassword = 7, Idle = 8 }
public sealed record Rejected(RejectReason Reason) : NetMessage;

public sealed record LobbyPlayer(string Name, bool Ready, bool IsLeader, Team Team = Team.None, PlayerLook Look = default, string CrewOf = "",
    SiegeSide Side = SiegeSide.Defence, int Group = 0);
public enum StartProblem { None, NotReady, NoOpponents, TooManyCastles, TooManyPeople }
/// <param name="FillTo">The match is filled with bots up to this many players.</param>
public sealed record LobbyInfo(string ServerName, int FillTo, LobbyPlayer[] Players, int You, MapStyle Style = default, BotSkill BotSkill = BotSkill.Normal, GameMode Mode = GameMode.Battle, SiegeMapId Map = SiegeMapId.Palace, SiegeBotCount Bots = default) : NetMessage
{
    /// <summary>Players with a castle of their own (the others serve in one of these).</summary>
    public IEnumerable<LobbyPlayer> Castles => Players.Where(p => p.CrewOf.Length == 0);

    /// <summary>People the next match has room for.</summary>
    public int Places => Mode == GameMode.Siege ? Balance.FightersPerSide * 2 : Balance.MaxPlayers;

    /// <summary>Siege.</summary>
    public int PeopleOn(SiegeSide side) => Players.Count(p => p.Side == side);
    public int BotsOn(SiegeSide side) => Bots.Beside(PeopleOn(side), side);
    public int[] BotsByGroup(SiegeSide side) => Bots.ByGroup(side, Enumerable.Range(0, Balance.GroupsPerSide).Select(g => Players.Count(p => p.Side == side && p.Group == g)).ToArray());

    /// <summary>What keeps the leader from starting. The leader starts the match, so they need not be ready.</summary>
    public StartProblem Problem()
    {
        if (Players.Any(p => !p.Ready && !p.IsLeader)) return StartProblem.NotReady;
        if (Players.Length > Places) return StartProblem.TooManyPeople;
        if (Mode == GameMode.Siege) return Enum.GetValues<SiegeSide>().Any(s => PeopleOn(s) + BotsOn(s) == 0) ? StartProblem.NoOpponents : StartProblem.None;
        if (Mode == GameMode.Waves) return Castles.Count() > Balance.MaxWaveDefenders ? StartProblem.TooManyCastles : StartProblem.None;
        var castles = Castles.ToList();
        bool bots = FillTo > castles.Count;
        bool oneSide = castles.Count < 2 || (castles[0].Team != Team.None && castles.All(p => p.Team == castles[0].Team));
        return oneSide && !bots ? StartProblem.NoOpponents : StartProblem.None;
    }
}

public sealed record ChatMsg(string From, Team Team, bool TeamOnly, string Text) : NetMessage;

/// <summary>Starts (or, after a reconnect, resumes) a match on the client.</summary>
public sealed record MatchStart(ulong Seed, PlayerSlot[] Slots, int YourId, MatchSnapshot State, BaseRevealed[] Revealed, MapStyle Style = default, ulong RejoinKey = 0, GameMode Mode = GameMode.Battle) : NetMessage;
/// <summary>Match, to the leader only: the other people here, whom they may kick.</summary>
public sealed record PeopleMsg(string[] Others) : NetMessage;
/// <summary>Starts a siege on the client, or lets them in on one that is running.</summary>
/// <param name="Walls">Those that are not as they were built.</param>
public sealed record SiegeStart(int You, SiegeSeat[] Seats, WallState[] Walls, MapStyle Style, ulong RejoinKey, SiegeMapId Map = SiegeMapId.Palace) : NetMessage;
/// <summary>Someone took this place, or left it to a bot.</summary>
public sealed record SeatMsg(int Id, SiegeSeat Seat) : NetMessage;
/// <summary>Siege, many times a second: how everything stands. A lost one is not sent again.</summary>
public sealed record SiegeState(int Tick, double TimeLeft, double Capture, bool Contested, double Stone, SiegeSide? Winner,
    FighterState[] Fighters, GunState[] Cannons, BallState[] Balls, OwnState You,
    double OutpostTaken = 0, SiegeSide OutpostOf = SiegeSide.Defence) : NetMessage;
/// <summary>Siege: what happened since the last one; always arrives.</summary>
public sealed record SiegeNews(SiegeShot[] Shots, int[] Cannons, Vec3[] Bursts, SiegeHurt[] Hurts, SiegeDeath[] Deaths, WallState[] Walls) : NetMessage;
public sealed record EventMsg(GameEvent Event) : NetMessage;
public sealed record SnapshotMsg(MatchSnapshot State) : NetMessage;
