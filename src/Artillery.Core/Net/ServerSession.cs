using System.Security.Cryptography;

namespace Artillery.Core;

/// <summary>
/// The authoritative server without any transport: lobby, match start, intents from clients, events and snapshots
/// to clients, players leaving (a bot takes over) and coming back. The Godot layer only moves the bytes.
/// Peer ids come from the transport; <see cref="HostPeer"/> is the host's own client when the server runs inside the game.
/// </summary>
public sealed class ServerSession
{
    public const int HostPeer = 1;
    public const int SnapshotEvery = 6; // ticks: 10 per second
    public const double LobbyAfterMatch = 12;
    /// <summary>Chat: messages a player may send in a burst; one more comes back every second.</summary>
    public const int ChatBurst = 5;
    /// <summary>A peer that has not introduced itself by then is dropped, so it can't hold a slot.</summary>
    public const double HelloTimeout = 10;
    /// <summary>A match every human has left is dropped after this long (time to come back after a short outage).</summary>
    public const double EmptyMatchTimeout = 30;

    public enum Phase { Lobby, Match }

    private sealed class Peer(int id)
    {
        public int Id { get; } = id;
        public string? Name;
        public bool Ready;
        public int PlayerId = -1;
        public double SilentFor;
        public Team Team;
        public PlayerLook Look;
        public double ChatLeft = ChatBurst;
    }

    private static readonly string[] BotNames = { "Ворон", "Сокіл", "Беркут", "Яструб", "Пугач", "Шуліка", "Лунь", "Кречет", "Орлан" };

    private readonly List<Peer> _peers = new();
    private readonly List<(int Peer, NetMessage Message)> _out = new();
    private readonly List<int> _kick = new();
    /// <summary>Secret key → player of the running match: whoever holds the key can take that base back.</summary>
    private readonly Dictionary<ulong, int> _seats = new();
    private readonly Func<ulong> _newSeed;
    private int _tick;
    private double _overFor;
    private double _emptyFor;

    public string ServerName { get; set; }
    /// <summary>Map type and lighting for the next match; the host can change it in the lobby.</summary>
    public MapStyle Style { get; private set; }
    /// <summary>Difficulty of the bots in the next match.</summary>
    public BotSkill BotSkill { get; private set; } = BotSkill.Normal;
    /// <summary>Bots fill the match up to this many players.</summary>
    public int FillTo { get; set; }
    public Phase Current { get; private set; } = Phase.Lobby;
    public MatchState? Match { get; private set; }
    /// <summary>Runs the lobby: the host, or on a dedicated server whoever joined first. Peers are kept in joining order.</summary>
    private Peer? Leader => _peers.Find(p => p.Id == HostPeer) ?? _peers.Find(p => p.Name != null);
    public int HumanCount => _peers.Count(p => p.Name != null);

    public ServerSession(string serverName, int fillTo, Func<ulong> newSeed)
    {
        ServerName = serverName;
        FillTo = Math.Clamp(fillTo, 2, Balance.MaxPlayers);
        _newSeed = newSeed;
    }

    /// <summary>Messages to send, in order. The transport sends and clears them.</summary>
    public List<(int Peer, NetMessage Message)> TakeOutgoing()
    {
        var list = new List<(int, NetMessage)>(_out);
        _out.Clear();
        return list;
    }

    /// <summary>Peers to disconnect after their pending messages are sent.</summary>
    public List<int> TakeKicks()
    {
        var list = new List<int>(_kick);
        _kick.Clear();
        return list;
    }

    public void Connect(int peer)
    {
        if (_peers.All(p => p.Id != peer)) _peers.Add(new Peer(peer));
    }

    public void Disconnect(int peer)
    {
        var p = _peers.Find(x => x.Id == peer);
        if (p == null) return;
        _peers.Remove(p);
        if (Current == Phase.Match && p.PlayerId >= 0 && Match != null)
            Match.SetBot(p.PlayerId, true);
        else BroadcastLobby();
    }

    public void Receive(int peer, NetMessage m)
    {
        var p = _peers.Find(x => x.Id == peer);
        if (p == null) return;
        switch (m)
        {
            case Hello h when p.Name == null:
                Join(p, h);
                break;
            case SetReady r when p.Name != null && Current == Phase.Lobby && p.Ready != r.Ready:
                p.Ready = r.Ready;
                BroadcastLobby();
                break;
            case SetProfile s when p.Name != null && Current == Phase.Lobby:
                var before = (p.Name, p.Team, p.Look);
                p.Name = UniqueName(NetCodec.Name(s.Name), p);
                p.Team = s.Team;
                p.Look = s.Look;
                if (before != (p.Name, p.Team, p.Look)) BroadcastLobby();
                break;
            case SetUpMatch s when p == Leader && Current == Phase.Lobby:
                SetStyle(s.Style);
                SetBotSkill(s.BotSkill);
                break;
            case StartRequest when p == Leader && Current == Phase.Lobby && Lobby().Problem() == StartProblem.None:
                StartMatch();
                break;
            case Say s when p.Name != null:
                Chat(p, s);
                break;
            case IntentMsg i when Current == Phase.Match && p.PlayerId >= 0 && Match is { IsOver: false }:
                Match.Execute(p.PlayerId, i.Intent);
                break;
        }
    }

    private void Chat(Peer from, Say s)
    {
        string text = NetCodec.Chat(s.Text);
        if (text.Length == 0 || from.ChatLeft < 1) return;
        from.ChatLeft--;
        bool teamOnly = s.TeamOnly && Current == Phase.Match && from.Team != Team.None;
        foreach (var p in _peers.Where(x => x.Name != null && (!teamOnly || x.Team == from.Team)))
            Send(p, new ChatMsg(from.Name!, from.Team, teamOnly, text));
    }

    private void Join(Peer p, Hello h)
    {
        if (h.Protocol != NetCodec.Protocol) { Reject(p, RejectReason.WrongVersion); return; }
        string name = NetCodec.Name(h.Name);
        if (Current == Phase.Match)
        {
            // Only someone who started this match can come back. Their old connection may not have timed out yet.
            if (_seats.TryGetValue(h.RejoinKey, out int id) && Match != null)
            {
                if (_peers.Find(x => x.PlayerId == id) is { } old)
                {
                    _peers.Remove(old);
                    Reject(old, RejectReason.Kicked);
                }
                MoveToEnd(p);
                p.Name = Match.Player(id).Name;
                p.Team = Match.Player(id).Team;
                p.Look = Match.Player(id).Look;
                p.PlayerId = id;
                Match.SetBot(id, false);
                Send(p, StartMessage(id));
            }
            else Reject(p, RejectReason.InProgress);
            return;
        }
        if (HumanCount >= Balance.MaxPlayers) { Reject(p, RejectReason.Full); return; }
        MoveToEnd(p);
        p.Name = UniqueName(name, p);
        BroadcastLobby();
    }

    /// <summary>Joining order decides who leads, not who opened a connection first.</summary>
    private void MoveToEnd(Peer p)
    {
        _peers.Remove(p);
        _peers.Add(p);
    }

    private string UniqueName(string name, Peer self)
    {
        bool Taken(string n) => _peers.Any(x => x != self && x.Name != null && string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase));
        if (!Taken(name)) return name;
        for (int i = 2; ; i++)
        {
            string suffix = $" {i}";
            string n = (name.Length + suffix.Length > NetCodec.MaxNameLength ? name[..(NetCodec.MaxNameLength - suffix.Length)] : name) + suffix;
            if (!Taken(n)) return n;
        }
    }

    private void Reject(Peer p, RejectReason reason)
    {
        Send(p, new Rejected(reason));
        _kick.Add(p.Id);
    }

    /// <summary>Changes the map for the next match (lobby only) and tells everyone.</summary>
    public void SetStyle(MapStyle style)
    {
        if (Style == style) return;
        Style = style;
        if (Current == Phase.Lobby) BroadcastLobby();
    }

    public void SetBotSkill(BotSkill skill)
    {
        if (BotSkill == skill) return;
        BotSkill = skill;
        if (Current == Phase.Lobby) BroadcastLobby();
    }

    /// <summary>Starts the match with everyone in the lobby plus bots. Returns false if nobody is there.</summary>
    public bool StartMatch()
    {
        if (Current != Phase.Lobby) return false;
        var humans = _peers.Where(x => x.Name != null).Take(Balance.MaxPlayers).ToList();
        if (humans.Count == 0) return false;
        var slots = humans.Select(x => new PlayerSlot(x.Name!, false, x.Team, x.Look)).ToList();
        int total = Math.Clamp(Math.Max(FillTo, humans.Count), 2, Balance.MaxPlayers);
        var taken = new HashSet<string>(slots.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var bot in BotNames)
        {
            if (slots.Count >= total) break;
            if (!taken.Contains(bot)) slots.Add(new PlayerSlot(bot, true, TeamForBot(slots)));
        }
        Match = new MatchState(_newSeed(), slots, Style, BotSkill);
        Current = Phase.Match;
        _tick = 0;
        _overFor = 0;
        _emptyFor = 0;
        _seats.Clear();
        for (int i = 0; i < humans.Count; i++)
        {
            humans[i].PlayerId = i;
            humans[i].Ready = false;
            _seats[BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8))] = i;
            Send(humans[i], StartMessage(i));
        }
        return true;
    }

    /// <summary>Bots even out the teams the players picked (one team alone gets an opposing one); without teams they play alone.</summary>
    private static Team TeamForBot(List<PlayerSlot> slots)
    {
        var teams = slots.Select(s => s.Team).Where(t => t != Team.None).Distinct().ToList();
        if (teams.Count == 0) return Team.None;
        if (teams.Count == 1) teams.Add(teams[0] == Team.Blue ? Team.Red : Team.Blue);
        return teams.MinBy(t => slots.Count(s => s.Team == t));
    }

    private MatchStart StartMessage(int playerId)
    {
        var m = Match!;
        return new MatchStart(m.Seed, m.Players.Select(x => new PlayerSlot(x.Name, x.IsBot, x.Team, x.Look)).ToArray(), playerId,
            m.TakeSnapshot(playerId), m.RevealedFor(playerId).ToArray(), m.Map.Style, _seats.First(s => s.Value == playerId).Key);
    }

    /// <summary>One fixed step (<see cref="Balance.Dt"/>).</summary>
    public void Tick()
    {
        foreach (var p in _peers.Where(x => x.Name == null && (x.SilentFor += Balance.Dt) >= HelloTimeout).ToList())
        {
            _peers.Remove(p);
            _kick.Add(p.Id);
        }
        foreach (var p in _peers) p.ChatLeft = Math.Min(ChatBurst, p.ChatLeft + Balance.Dt);
        if (Current == Phase.Lobby) return;
        var m = Match!;
        m.Tick();
        foreach (var e in m.Events)
        {
            foreach (var p in _peers.Where(x => x.PlayerId >= 0))
            {
                // Fog of war: only the observer's side learns where the base is, and coins are the owner's business.
                bool sees = e switch { BaseRevealed r => m.AreAllies(r.ObserverId, p.PlayerId), CoinsChanged c => c.PlayerId == p.PlayerId, _ => true };
                if (sees) Send(p, new EventMsg(e));
            }
        }
        m.ClearEvents();
        if (++_tick % SnapshotEvery == 0)
            foreach (var p in _peers.Where(x => x.PlayerId >= 0)) Send(p, new SnapshotMsg(m.TakeSnapshot(p.PlayerId)));

        _emptyFor = HumanCount == 0 ? _emptyFor + Balance.Dt : 0;
        if (_emptyFor >= EmptyMatchTimeout)
        {
            BackToLobby();
            return;
        }

        if (m.IsOver)
        {
            _overFor += Balance.Dt;
            if (_overFor >= LobbyAfterMatch) BackToLobby();
        }
    }

    public void BackToLobby()
    {
        Current = Phase.Lobby;
        Match = null;
        _seats.Clear();
        foreach (var p in _peers) { p.PlayerId = -1; p.Ready = false; }
        BroadcastLobby();
    }

    private void BroadcastLobby()
    {
        if (Current != Phase.Lobby) return;
        var lobby = Lobby();
        foreach (var p in _peers.Where(x => x.Name != null))
            Send(p, lobby with { You = Array.FindIndex(lobby.Players, l => l.Name == p.Name) });
    }

    private LobbyInfo Lobby() => new(ServerName, FillTo,
        _peers.Where(x => x.Name != null).Select(x => new LobbyPlayer(x.Name!, x.Ready, x == Leader, x.Team, x.Look)).ToArray(),
        -1, Style, BotSkill);

    private void Send(Peer p, NetMessage m) => _out.Add((p.Id, m));
}
