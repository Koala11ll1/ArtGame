namespace Artillery.Core;

/// <summary>Everything that travels over the network, both ways. Encoded by <see cref="NetCodec"/>.</summary>
public abstract record NetMessage;

// Client → server
/// <param name="RejoinKey">From <see cref="MatchStart"/>: takes the same base back in a running match. 0 = none.</param>
public sealed record Hello(string Name, int Protocol, ulong RejoinKey = 0) : NetMessage;
public sealed record SetReady(bool Ready) : NetMessage;
public sealed record IntentMsg(Intent Intent) : NetMessage;

// Server → client
public enum RejectReason { WrongVersion = 0, Full = 1, InProgress = 2, NameTaken = 3, Kicked = 4 }
public sealed record Rejected(RejectReason Reason) : NetMessage;

public sealed record LobbyPlayer(string Name, bool Ready, bool IsHost);
/// <param name="FillTo">The match is filled with bots up to this many players.</param>
public sealed record LobbyInfo(string ServerName, int FillTo, LobbyPlayer[] Players, int You, MapStyle Style = default, BotSkill BotSkill = BotSkill.Normal) : NetMessage;

/// <summary>Starts (or, after a reconnect, resumes) a match on the client.</summary>
public sealed record MatchStart(ulong Seed, PlayerSlot[] Slots, int YourId, MatchSnapshot State, BaseRevealed[] Revealed, MapStyle Style = default, ulong RejoinKey = 0) : NetMessage;
public sealed record EventMsg(GameEvent Event) : NetMessage;
public sealed record SnapshotMsg(MatchSnapshot State) : NetMessage;
