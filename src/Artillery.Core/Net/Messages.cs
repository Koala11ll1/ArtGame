namespace Artillery.Core;

/// <summary>Everything that travels over the network, both ways. Encoded by <see cref="NetCodec"/>.</summary>
public abstract record NetMessage;

// Client → server
/// <param name="RejoinKey">From <see cref="MatchStart"/>: takes the same base back in a running match. 0 = none.</param>
public sealed record Hello(string Name, int Protocol, ulong RejoinKey = 0) : NetMessage;
public sealed record SetReady(bool Ready) : NetMessage;
/// <summary>Lobby: the player's own name, team and look.</summary>
public sealed record SetProfile(string Name, Team Team, PlayerLook Look) : NetMessage;
/// <summary>Lobby, leader only: map and bots of the next match.</summary>
public sealed record SetUpMatch(MapStyle Style, BotSkill BotSkill) : NetMessage;
/// <summary>Lobby, leader only: start the match if <see cref="LobbyInfo.Problem"/> allows it.</summary>
public sealed record StartRequest : NetMessage;
/// <param name="TeamOnly">In a match, only for the sender's team. Everyone in the lobby sees every message.</param>
public sealed record Say(string Text, bool TeamOnly) : NetMessage;
public sealed record IntentMsg(Intent Intent) : NetMessage;

// Server → client
public enum RejectReason { WrongVersion = 0, Full = 1, InProgress = 2, NameTaken = 3, Kicked = 4 }
public sealed record Rejected(RejectReason Reason) : NetMessage;

public sealed record LobbyPlayer(string Name, bool Ready, bool IsLeader, Team Team = Team.None, PlayerLook Look = default);
public enum StartProblem { None, NotReady, NoOpponents }
/// <param name="FillTo">The match is filled with bots up to this many players.</param>
public sealed record LobbyInfo(string ServerName, int FillTo, LobbyPlayer[] Players, int You, MapStyle Style = default, BotSkill BotSkill = BotSkill.Normal) : NetMessage
{
    /// <summary>What keeps the leader from starting. The leader starts the match, so they need not be ready.</summary>
    public StartProblem Problem()
    {
        if (Players.Any(p => !p.Ready && !p.IsLeader)) return StartProblem.NotReady;
        bool bots = FillTo > Players.Length;
        bool oneSide = Players.Length < 2 || (Players[0].Team != Team.None && Players.All(p => p.Team == Players[0].Team));
        return oneSide && !bots ? StartProblem.NoOpponents : StartProblem.None;
    }
}

public sealed record ChatMsg(string From, Team Team, bool TeamOnly, string Text) : NetMessage;

/// <summary>Starts (or, after a reconnect, resumes) a match on the client.</summary>
public sealed record MatchStart(ulong Seed, PlayerSlot[] Slots, int YourId, MatchSnapshot State, BaseRevealed[] Revealed, MapStyle Style = default, ulong RejoinKey = 0) : NetMessage;
public sealed record EventMsg(GameEvent Event) : NetMessage;
public sealed record SnapshotMsg(MatchSnapshot State) : NetMessage;
