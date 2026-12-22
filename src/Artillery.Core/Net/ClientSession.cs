namespace Artillery.Core;

/// <summary>
/// One player's side of a networked game, without any transport: says hello, follows the lobby, builds the replica
/// match on <see cref="MatchStart"/> and feeds it events and snapshots. Intents queued by the replica go back as messages.
/// </summary>
public sealed class ClientSession
{
    public enum State { Connecting, Lobby, Match, Rejected }

    private const int ChatKept = 100;
    private readonly List<NetMessage> _out = new();
    private readonly List<ChatMsg> _chat = new();

    public State Current { get; private set; } = State.Connecting;
    public RejectReason? Reason { get; private set; }
    public LobbyInfo? Lobby { get; private set; }
    public MatchState? Match { get; private set; }
    /// <summary>The running siege, if that is what is played instead of a <see cref="Match"/>.</summary>
    public SiegeMatch? Siege { get; private set; }
    public int LocalId { get; private set; } = -1;
    /// <summary>Landscape and light around the siege.</summary>
    public MapStyle Style { get; private set; }
    public string Name { get; }
    /// <summary>Secret that takes this player's base back after a lost connection; an account keeps the same one.</summary>
    public ulong RejoinKey { get; private set; }

    /// <summary>The people at this gun in the running match, and which of them is this client.</summary>
    public CrewMsg Crew { get; private set; } = Alone;
    private static readonly CrewMsg Alone = new(new[] { new CrewMate("", Station.Gunner) }, 0);
    public Station Station => Crew.Mates[Crew.You].Station;
    /// <summary>May this person do the post's work? True as well while nobody holds the post.</summary>
    public bool Serves(Station s) => Station == s || Crew.Mates.Length == 1;
    /// <summary>Where the gunner points the shared gun; null until the first word from them.</summary>
    public AimMsg? CrewAim { get; private set; }
    /// <summary>Someone of this side moved on foot.</summary>
    public event Action<WalkerMsg>? Walked;
    public event Action<MarkMsg>? Marked;
    /// <summary>Someone of this client's group in the siege speaks.</summary>
    public event Action<VoiceMsg>? Heard;

    /// <summary>In a match, for its leader only: the other people here.</summary>
    public IReadOnlyList<string> People { get; private set; } = Array.Empty<string>();

    /// <summary>The last messages, kept from the lobby into the match and back.</summary>
    public IReadOnlyList<ChatMsg> Chat => _chat;
    public event Action<ChatMsg>? ChatReceived;
    /// <summary>Raised after the lobby changed or the client went back to it.</summary>
    public event Action? LobbyChanged;
    /// <summary>Raised when a match starts (or is resumed after a reconnect).</summary>
    public event Action? MatchStarted;
    public event Action? RejectedByServer;

    public ClientSession(string name, ulong rejoinKey = 0, string password = "")
    {
        Name = NetCodec.Name(name);
        _out.Add(new Hello(Name, NetCodec.Protocol, rejoinKey, NetCodec.Password(password)));
    }

    public void SetReady(bool ready) => _out.Add(new SetReady(ready));
    /// <summary>For everything else the lobby and the chat send.</summary>
    public void Send(NetMessage m) => _out.Add(m);

    /// <summary>Siege: one tick with these orders.</summary>
    public void StepSiege(Orders o)
    {
        if (Siege?.Step(o) is { } m) _out.Add(m);
    }

    /// <summary>Messages for the server, intents of the replica included.</summary>
    public List<NetMessage> TakeOutgoing()
    {
        if (Match != null)
            foreach (var i in Match.TakeOutbox()) _out.Add(new IntentMsg(i));
        var list = new List<NetMessage>(_out);
        _out.Clear();
        return list;
    }

    public void Receive(NetMessage m)
    {
        switch (m)
        {
            case Rejected r:
                Reason = r.Reason;
                Current = State.Rejected;
                RejectedByServer?.Invoke();
                break;
            case ChatMsg c:
                _chat.Add(c);
                if (_chat.Count > ChatKept) _chat.RemoveAt(0);
                ChatReceived?.Invoke(c);
                break;
            case CrewMsg c when c.You >= 0 && c.You < c.Mates.Length:
                Crew = c;
                break;
            case PeopleMsg p:
                People = p.Others;
                break;
            case WalkerMsg w:
                Walked?.Invoke(w);
                break;
            case AimMsg a:
                CrewAim = a;
                break;
            case MarkMsg k:
                Marked?.Invoke(k);
                break;
            case LobbyInfo l:
                Lobby = l;
                Match = null;
                Siege = null;
                LocalId = -1;
                Crew = Alone;
                People = Array.Empty<string>();
                CrewAim = null;
                Current = State.Lobby;
                LobbyChanged?.Invoke();
                break;
            case MatchStart s:
                var match = MatchState.Replica(s.Seed, s.Slots, s.Style, s.Mode);
                match.ApplySnapshot(s.State);
                foreach (var r in s.Revealed) match.Apply(r);
                match.ClearEvents();
                Match = match;
                LocalId = s.YourId;
                RejoinKey = s.RejoinKey;
                Current = State.Match;
                MatchStarted?.Invoke();
                break;
            case SiegeStart s:
                Siege = SiegeMatch.Replica(s.Seats, s.You, s.Map);
                foreach (var w in s.Walls) Siege.World.Set(w);
                Match = null;
                LocalId = s.You;
                RejoinKey = s.RejoinKey;
                Style = s.Style;
                Current = State.Match;
                MatchStarted?.Invoke();
                break;
            case SiegeState s:
                Siege?.Apply(s);
                break;
            case SiegeNews n:
                Siege?.Apply(n);
                break;
            case SeatMsg s:
                Siege?.Apply(s);
                break;
            case VoiceMsg v when Siege != null && v.From >= 0 && v.From < Siege.Fighters.Count:
                Heard?.Invoke(v);
                break;
            case EventMsg e:
                Match?.Apply(e.Event);
                break;
            case SnapshotMsg s:
                Match?.ApplySnapshot(s.State);
                break;
        }
    }
}
