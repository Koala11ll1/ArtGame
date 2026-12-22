using System.Security.Cryptography;
using System.Text;

namespace Artillery.Core;

/// <summary>
/// The authoritative server without any transport: lobby, match start, intents from clients, events and snapshots
/// to clients, players leaving (a bot takes over) and coming back. The Godot layer only moves the bytes.
/// Peer ids come from the transport; <see cref="HostPeer"/> is the host's own client when the server runs inside the game.
/// </summary>
public sealed partial class ServerSession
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

    // Keeping order. Numbers a normal player never comes near.
    /// <summary>Messages a peer may send at once (a stalled connection delivers seconds of them together) and per second.</summary>
    public const int MessageBurst = 300, MessagesPerSecond = 60;
    /// <summary>Messages over the limit are dropped; after this many the peer is too.</summary>
    public const int FloodLimit = 600;
    /// <summary>The lobby goes out to everyone on each change; in a rush the changes are sent together.</summary>
    public const int LobbyBurst = 20, LobbyPerSecond = 10;
    /// <summary>Connections from one internet address (a home or a dormitory behind one router).</summary>
    public const int PeersPerAddress = 5;
    /// <summary>Wrong passwords, floods and broken messages from one address, within this many seconds, before it is shut out.</summary>
    public const int StrikesToShut = 8;
    public const double StrikeMemory = 600, StrikeBan = 600;
    /// <summary>Someone kicked by the leader stays out this long.</summary>
    public const double KickBan = 1800;
    /// <summary>In a full lobby, whoever did nothing for this long gives the place to a newcomer.</summary>
    public const double IdlePlace = 300;
    /// <summary>On a dedicated server an idle leader passes the lobby on, so that it can start.</summary>
    public const double IdleLeader = 120;

    public enum Phase { Lobby, Match }

    private sealed class Peer(int id)
    {
        public int Id { get; } = id;
        public string? Name;
        public bool Ready;
        public int PlayerId = -1;
        public ulong Key;
        public double SilentFor;
        public Team Team;
        public PlayerLook Look;
        public double ChatLeft = ChatBurst;
        /// <summary>Serves at this player's gun; null = has an own castle.</summary>
        public Peer? Commander;
        public Station Station;
        public Seat? Seat;
        public string Address = "";
        /// <summary>Turned away: nothing more is heard from them.</summary>
        public bool Gone;
        public double Budget = MessageBurst;
        public int Flood;
        public double IdleFor;
        // Siege
        public SiegeSide Side;
        public int Group;
        public readonly Queue<(int Number, Orders Orders, double Seen)> Orders = new();
        /// <summary>The last order that came in, and the last one carried out.</summary>
        public int LastQueued, LastOrder;
        public int Unheard;
        public bool UsePending;
        public double VoiceLeft = VoiceBurst;
    }

    /// <summary>A place in the running match that its holder can come back to.</summary>
    private sealed record Seat(ulong Key, int PlayerId, string Name);

    public static readonly string[] BotNames = { "Ворон", "Сокіл", "Беркут", "Яструб", "Пугач", "Шуліка", "Лунь", "Кречет", "Орлан" };

    private readonly List<Peer> _peers = new();
    private readonly List<(int Peer, NetMessage Message)> _out = new();
    private readonly List<int> _kick = new();
    /// <summary>Whoever knows a seat's key can take it back during the match.</summary>
    private readonly List<Seat> _seats = new();
    private readonly Func<ulong> _newSeed, _secret;
    private int _tick, _sinceTidy;
    private double _overFor;
    private double _emptyFor;
    private readonly Door _door = new();
    private double _now;
    private double _lobbyBudget = LobbyBurst;
    private bool _lobbyDirty;
    private string _password = "";

    public string ServerName { get; set; }
    /// <summary>Asked of everyone but the host. Empty = open to all.</summary>
    public string Password { get => _password; set => _password = NetCodec.Password(value); }
    /// <summary>Map type and lighting for the next match; the host can change it in the lobby.</summary>
    public MapStyle Style { get; private set; }
    /// <summary>Difficulty of the bots in the next match.</summary>
    public BotSkill BotSkill { get; private set; } = BotSkill.Normal;
    public GameMode Mode { get; private set; }
    /// <summary>Bots fill the match up to this many players.</summary>
    public int FillTo { get; set; }
    public Phase Current { get; private set; } = Phase.Lobby;
    public MatchState? Match { get; private set; }
    /// <summary>Runs the lobby: the host, or on a dedicated server whoever joined first. Peers are kept in joining order.</summary>
    private Peer? Leader => _peers.Find(p => p.Id == HostPeer) ?? _peers.Find(p => p.Name != null);
    public int HumanCount => _peers.Count(p => p.Name != null);

    /// <param name="secret">Numbers the clients must not be able to guess; by default the system's secure ones.</param>
    public ServerSession(string serverName, int fillTo, Func<ulong> newSeed, Func<ulong>? secret = null)
    {
        _secret = secret ?? (() => BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8)));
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

    /// <param name="address">Where the peer connects from, if the transport knows.</param>
    public void Connect(int peer, string address = "")
    {
        if (_peers.Any(p => p.Id == peer)) return;
        var p = new Peer(peer) { Address = Door.Normal(address) };
        if (_door.IsShut(p.Address, _now)) Reject(p, RejectReason.Banned);
        else if (!Door.IsLocal(address) && _peers.Count(x => x.Address == p.Address) >= PeersPerAddress) Reject(p, RejectReason.Full);
        else _peers.Add(p);
    }

    /// <summary>A message as it came from the network. Too long, too many or broken ones are the sender's problem.</summary>
    public void Receive(int peer, byte[] data)
    {
        var p = _peers.Find(x => x.Id == peer);
        if (p == null || p.Gone) return;
        if (data.Length > NetCodec.MaxClientMessage) { Punish(p); return; }
        if (p.Budget < 1)
        {
            if (++p.Flood >= FloodLimit) Punish(p);
            return;
        }
        p.Budget--;
        NetMessage m;
        try { m = NetCodec.Decode(data); }
        catch (InvalidDataException) { Punish(p); return; }
        Receive(peer, m);
    }

    /// <summary>Drops a peer that breaks the rules; an address that keeps doing it is shut out for a while.</summary>
    private void Punish(Peer p)
    {
        Strike(p);
        Remove(p, RejectReason.Kicked);
    }

    private void Strike(Peer p)
    {
        if (_door.Strike(p.Address, _now) && !SharesAddress(p)) _door.Shut(p.Address, 0, _now + StrikeBan, 0);
    }

    /// <summary>Players behind one router or container gateway must not go down together.</summary>
    private bool SharesAddress(Peer p) => _peers.Any(x => x != p && x.Name != null && x.Address == p.Address);

    private void Remove(Peer p, RejectReason reason)
    {
        Reject(p, reason);
        Disconnect(p.Id);
    }

    private void Kick(Peer by, string name)
    {
        var p = _peers.Find(x => x != by && x.Id != HostPeer && x.Name != null && x.Name == name);
        if (p == null) return;
        double until = _now + KickBan;
        _door.Shut(SharesAddress(p) ? "" : p.Address, p.Key, until, by.Id);
        if (p.Seat != null)
        {
            _door.Shut("", p.Seat.Key, until, by.Id);
            _seats.Remove(p.Seat);
        }
        Remove(p, RejectReason.Kicked);
    }

    public void Disconnect(int peer)
    {
        var p = _peers.Find(x => x.Id == peer);
        if (p == null) return;
        _peers.Remove(p);
        if (p.Id != HostPeer) _door.Forgive(p.Id); // a leader who is gone no longer decides who stays out
        foreach (var x in _peers.Where(x => x.Commander == p)) x.Commander = null;
        if (Current == Phase.Match && p.PlayerId >= 0 && Siege != null)
        {
            Siege.SetBot(p.PlayerId, true);
            TellSeat(p.PlayerId);
            SendPeople();
        }
        else if (Current == Phase.Match && p.PlayerId >= 0 && Match != null)
        {
            if (_peers.Any(x => x.PlayerId == p.PlayerId)) { ManGun(p.PlayerId, p); SendCrew(p.PlayerId); }
            else Match.SetBot(p.PlayerId, true);
            SendPeople();
        }
        else BroadcastLobby();
    }

    public void Receive(int peer, NetMessage m)
    {
        var p = _peers.Find(x => x.Id == peer);
        if (p == null || p.Gone) return;
        p.IdleFor = 0;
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
                p.Look = s.Look.Sanitized();
                if (before != (p.Name, p.Team, p.Look)) BroadcastLobby();
                break;
            case SetUpMatch s when p == Leader && Current == Phase.Lobby:
                SetStyle(s.Style);
                SetBotSkill(s.BotSkill);
                SetMode(s.Mode);
                SetSiegeMap(s.Map);
                SetSiegeBots(s.Bots);
                break;
            case StartRequest when p == Leader && Current == Phase.Lobby && Lobby().Problem() == StartProblem.None:
                StartMatch();
                break;
            case KickPlayer k when p == Leader:
                Kick(p, k.Name);
                break;
            case JoinCrew j when p.Name != null && Current == Phase.Lobby:
                SetCommander(p, j.Commander);
                break;
            case JoinGroup g when p.Name != null && Current == Phase.Lobby:
                SetGroup(p, g);
                break;
            case OrdersMsg o when p.PlayerId >= 0 && Siege != null:
                TakeOrders(p, o);
                break;
            case VoiceMsg v when p.PlayerId >= 0 && Siege != null:
                PassVoice(p, v);
                break;
            case SetStation s when p.PlayerId >= 0 && Match != null && p.Station != s.Station:
                // Gun and breech take one person each: asking for a held one swaps posts.
                if (s.Station != Station.Spotter && _peers.Find(x => x.PlayerId == p.PlayerId && x.Station == s.Station) is { } holder)
                    holder.Station = p.Station;
                p.Station = s.Station;
                ManGun(p.PlayerId, p);
                SendCrew(p.PlayerId);
                break;
            case AimMsg a when p.PlayerId >= 0 && Match != null && Serves(p, Station.Gunner):
                foreach (var x in _peers.Where(x => x != p && x.PlayerId == p.PlayerId)) Send(x, a);
                break;
            case WalkerMsg w when p.PlayerId >= 0 && Match != null:
                var walker = w with
                {
                    Name = p.Name!, PlayerId = p.PlayerId, Look = p.Look,
                    X = Math.Clamp(w.X, -60, 60), Z = Math.Clamp(w.Z, -60, 60), Floor = Math.Clamp(w.Floor, -20, 40),
                };
                foreach (var x in _peers.Where(x => x != p && x.PlayerId >= 0 && Match.AreAllies(x.PlayerId, p.PlayerId))) Send(x, walker);
                break;
            case MarkMsg k when p.PlayerId >= 0 && Match != null && p.ChatLeft >= 1:
                p.ChatLeft--;
                foreach (var x in _peers.Where(x => x.PlayerId >= 0 && Match.AreAllies(x.PlayerId, p.PlayerId))) Send(x, k with { From = p.Name! });
                break;
            case Say s when p.Name != null:
                Chat(p, s);
                break;
            case IntentMsg i when Current == Phase.Match && p.PlayerId >= 0 && Match is { IsOver: false }
                && (i.Intent is not FireIntent || Serves(p, Station.Gunner)) && (i.Intent is not LoadStepIntent || Serves(p, Station.Loader)):
                Match.Execute(p.PlayerId, i.Intent);
                break;
        }
    }

    private bool Serves(Peer p, Station s) => p.Station == s || _peers.Count(x => x.PlayerId == p.PlayerId) == 1;

    /// <summary>A gun nobody may fire is useless: if the gunner's post fell empty, someone (not the one who left it) takes it.</summary>
    private void ManGun(int playerId, Peer left)
    {
        var crew = _peers.Where(x => x.PlayerId == playerId).ToList();
        if (crew.Count == 0 || crew.Any(x => x.Station == Station.Gunner)) return;
        (crew.FirstOrDefault(x => x != left) ?? crew[0]).Station = Station.Gunner;
    }

    /// <summary>Tells everyone at this gun who is at which post.</summary>
    private void SendCrew(int playerId)
    {
        var crew = _peers.Where(x => x.PlayerId == playerId).ToList();
        var mates = crew.Select(x => new CrewMate(x.Name!, x.Station)).ToArray();
        for (int i = 0; i < crew.Count; i++) Send(crew[i], new CrewMsg(mates, i));
    }

    /// <summary>Lobby: p goes to serve in someone's castle, or (empty or impossible name) gets an own one.</summary>
    private void SetCommander(Peer p, string name)
    {
        var to = _peers.Find(x => x != p && x.Commander == null && x.Name != null && x.Name == name);
        if (to != null && _peers.Count(x => x.Commander == to && x != p) + 1 >= Balance.MaxGunCrew) to = null;
        if (to == p.Commander) return;
        p.Commander = to;
        if (to != null) foreach (var x in _peers.Where(x => x.Commander == p)) x.Commander = null; // a crew needs a castle
        BroadcastLobby();
    }

    private void Chat(Peer from, Say s)
    {
        string text = NetCodec.Chat(s.Text);
        if (text.Length == 0 || from.ChatLeft < 1) return;
        from.ChatLeft--;
        bool InSide(Peer x) => x.PlayerId >= 0 && (Siege != null ? Siege.Fighters[x.PlayerId].Side == Siege.Fighters[from.PlayerId].Side : Match!.AreAllies(x.PlayerId, from.PlayerId));
        var team = Siege != null && from.PlayerId >= 0 ? Siege.Fighters[from.PlayerId].Side == SiegeSide.Defence ? Team.Blue : Team.Red : from.Team;
        // Someone alone against everyone has no side to whisper to.
        bool teamOnly = s.TeamOnly && Current == Phase.Match && from.PlayerId >= 0
            && (Siege != null || Match!.Player(from.PlayerId).Team != Team.None || _peers.Any(x => x != from && x.PlayerId == from.PlayerId));
        foreach (var p in _peers.Where(x => x.Name != null && (!teamOnly || InSide(x))))
            Send(p, new ChatMsg(from.Name!, team, teamOnly, text));
    }

    private void Join(Peer p, Hello h)
    {
        if (h.Protocol != NetCodec.Protocol) { Reject(p, RejectReason.WrongVersion); return; }
        string name = NetCodec.Name(h.Name);
        p.Key = h.RejoinKey;
        if (p.Id != HostPeer && _door.IsShut(p.Key, _now)) { Reject(p, RejectReason.Banned); return; }
        bool comesBack = Current == Phase.Match && _seats.Any(x => x.Key == h.RejoinKey);
        if (p.Id != HostPeer && !comesBack && !PasswordFits(h.Password))
        {
            if (h.Password.Length > 0) Strike(p);
            Reject(p, h.Password.Length > 0 ? RejectReason.WrongPassword : RejectReason.NeedPassword);
            return;
        }
        if (Current == Phase.Match)
        {
            // Only someone who started this match can come back. Their old connection may not have timed out yet.
            if (_seats.Find(x => x.Key == h.RejoinKey) is { } seat && InMatch)
            {
                int id = seat.PlayerId;
                if (_peers.Find(x => x.Seat == seat) is { } old)
                {
                    _peers.Remove(old);
                    Reject(old, RejectReason.Kicked);
                }
                MoveToEnd(p);
                p.Name = seat.Name;
                p.Seat = seat;
                if (Siege != null)
                {
                    SitDown(p, seat);
                    SendPeople();
                    return;
                }
                p.Team = Match!.Player(id).Team;
                p.Look = Match.Player(id).Look;
                p.PlayerId = id;
                Match.SetBot(id, false);
                // The first one back takes the gun, later ones whatever post is free.
                p.Station = FreeStation(id, p);
                Send(p, StartMessage(seat));
                SendCrew(id);
                SendPeople();
            }
            else if (Siege != null && LetIntoSiege(p, name)) SendPeople();
            else Reject(p, RejectReason.InProgress);
            return;
        }
        if (HumanCount >= Places)
        {
            var idle = _peers.Where(x => x.Name != null && x.Id != HostPeer && x.IdleFor >= IdlePlace).MaxBy(x => x.IdleFor);
            if (idle == null) { Reject(p, RejectReason.Full); return; }
            Remove(idle, RejectReason.Idle);
        }
        MoveToEnd(p);
        p.Name = UniqueName(name, p);
        PlaceInGroup(p);
        BroadcastLobby();
    }

    /// <summary>People there is room for.</summary>
    private int Places => Mode == GameMode.Siege ? Balance.FightersPerSide * 2 : Balance.MaxPlayers;

    private bool PasswordFits(string said) => _password.Length == 0
        || CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(said), Encoding.UTF8.GetBytes(_password));

    /// <summary>Match: tells the leader who else is here.</summary>
    private void SendPeople()
    {
        if (Current != Phase.Match || Leader is not { } leader) return;
        Send(leader, new PeopleMsg(_peers.Where(x => x != leader && x.PlayerId >= 0).Select(x => x.Name!).ToArray()));
    }

    private Station FreeStation(int playerId, Peer self) =>
        Enum.GetValues<Station>().FirstOrDefault(s => _peers.All(x => x == self || x.PlayerId != playerId || x.Station != s), Station.Spotter);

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
        p.Gone = true;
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

    public void SetMode(GameMode mode)
    {
        if (Mode == mode) return;
        Mode = mode;
        if (mode == GameMode.Siege) SiegePaths.Prepare(SiegeMap);
        if (Current == Phase.Lobby) BroadcastLobby();
    }

    /// <summary>Which castle the next siege is about.</summary>
    public SiegeMapId SiegeMap { get; private set; }
    public void SetSiegeMap(SiegeMapId map)
    {
        if (SiegeMap == map) return;
        SiegeMap = map;
        if (Mode == GameMode.Siege) SiegePaths.Prepare(map);
        if (Current == Phase.Lobby) BroadcastLobby();
    }

    /// <summary>How many bots fight in the next siege.</summary>
    public SiegeBotCount SiegeBots { get; private set; }
    public void SetSiegeBots(SiegeBotCount bots)
    {
        if (SiegeBots == bots) return;
        SiegeBots = bots;
        if (Current == Phase.Lobby) BroadcastLobby();
    }

    /// <summary>Starts the match with everyone in the lobby plus bots. Returns false if nobody is there.</summary>
    public bool StartMatch()
    {
        if (Current != Phase.Lobby) return false;
        var humans = _peers.Where(x => x.Name != null).Take(Places).ToList();
        if (humans.Count == 0) return false;
        if (Mode == GameMode.Siege) StartSiege(humans);
        else StartBattle(humans);
        Current = Phase.Match;
        _tick = 0;
        _overFor = 0;
        _emptyFor = 0;
        _seats.Clear();
        foreach (var p in humans)
        {
            p.Ready = false;
            p.Seat = new Seat(SeatKeyFor(p), p.PlayerId, p.Name!);
            _seats.Add(p.Seat);
            p.Orders.Clear();
            (p.LastQueued, p.LastOrder, p.Unheard, p.UsePending) = (0, 0, 0, false);
        }
        foreach (var p in humans) Send(p, StartMessage(p.Seat!));
        if (Match != null)
            foreach (int id in humans.Select(p => p.PlayerId).Distinct()) SendCrew(id);
        SendPeople();
        return true;
    }

    /// <summary>A signed-in player brings their account's key and so can come back from any computer.
    /// It is only good on this server: see RejoinKeys.</summary>
    private ulong SeatKeyFor(Peer p) => p.Key != 0 && _seats.All(x => x.Key != p.Key) ? p.Key : BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8));

    private void StartBattle(List<Peer> humans)
    {
        var owners = humans.Where(x => x.Commander == null).ToList();
        var slots = owners.Select(x => new PlayerSlot(x.Name!, false, x.Team, x.Look)).ToList();
        if (Mode == GameMode.Waves) slots = Waves.Slots(slots, BotNames);
        int total = Mode == GameMode.Waves ? slots.Count : Math.Clamp(Math.Max(FillTo, owners.Count), 2, Balance.MaxPlayers);
        var taken = new HashSet<string>(slots.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var bot in BotNames)
        {
            if (slots.Count >= total) break;
            if (!taken.Contains(bot)) slots.Add(new PlayerSlot(bot, true, TeamForBot(slots)));
        }
        Match = new MatchState(_newSeed(), slots, Style, BotSkill, Mode, _secret);
        Match.Map.PreparePaths();
        foreach (var p in humans) p.PlayerId = owners.IndexOf(p.Commander ?? p);
        for (int i = 0; i < owners.Count; i++)
        {
            int post = 0;
            foreach (var p in humans.Where(p => p.PlayerId == i).OrderBy(p => p.Commander != null))
                p.Station = (Station)(post < 3 ? post++ : (int)Station.Spotter);
        }
    }

    /// <summary>Bots even out the teams the players picked (one team alone gets an opposing one); without teams they play alone.</summary>
    private static Team TeamForBot(List<PlayerSlot> slots)
    {
        var teams = slots.Select(s => s.Team).Where(t => t != Team.None).Distinct().ToList();
        if (teams.Count == 0) return Team.None;
        if (teams.Count == 1) teams.Add(teams[0] == Team.Blue ? Team.Red : Team.Blue);
        return teams.MinBy(t => slots.Count(s => s.Team == t));
    }

    private NetMessage StartMessage(Seat seat)
    {
        if (Siege is { } siege)
            return new SiegeStart(seat.PlayerId, Enumerable.Range(0, siege.Fighters.Count).Select(siege.SeatOf).ToArray(), siege.ChangedWalls(), Style, seat.Key, siege.World.Id);
        var m = Match!;
        int playerId = seat.PlayerId;
        return new MatchStart(m.Seed, m.Players.Select(x => new PlayerSlot(x.Name, x.IsBot, x.Team, x.Look)).ToArray(), playerId,
            m.TakeSnapshot(playerId), m.RevealedFor(playerId).ToArray(), m.Map.Style, seat.Key, m.Mode);
    }

    /// <summary>One fixed step (<see cref="Balance.Dt"/>).</summary>
    public void Tick()
    {
        foreach (var p in _peers.Where(x => x.Name == null && (x.SilentFor += Balance.Dt) >= HelloTimeout).ToList())
        {
            _peers.Remove(p);
            _kick.Add(p.Id);
        }
        _now += Balance.Dt;
        foreach (var p in _peers)
        {
            p.ChatLeft = Math.Min(ChatBurst, p.ChatLeft + Balance.Dt);
            p.IdleFor += Balance.Dt;
            p.Budget = Math.Min(MessageBurst, p.Budget + MessagesPerSecond * Balance.Dt);
            if (p.Budget >= MessageBurst) p.Flood = 0;
        }
        if (++_sinceTidy >= 3600) { _sinceTidy = 0; _door.Forget(_now); }
        _lobbyBudget = Math.Min(LobbyBurst, _lobbyBudget + LobbyPerSecond * Balance.Dt);
        if (Current == Phase.Lobby)
        {
            if (Leader is { } l && l.Id != HostPeer && l.IdleFor >= IdleLeader && _peers.Any(x => x.Name != null && x.IdleFor < IdleLeader))
            {
                MoveToEnd(l);
                BroadcastLobby();
            }
            if (_lobbyDirty) BroadcastLobby();
            return;
        }
        if (Siege != null) TickSiege();
        else TickBattle();

        _emptyFor = HumanCount == 0 ? _emptyFor + Balance.Dt : 0;
        if (_emptyFor >= EmptyMatchTimeout)
        {
            BackToLobby();
            return;
        }

        if (Siege is { Winner: not null } || Match is { IsOver: true })
        {
            _overFor += Balance.Dt;
            if (_overFor >= LobbyAfterMatch) BackToLobby();
        }
    }

    private void TickBattle()
    {
        var m = Match!;
        m.Tick();
        foreach (var e in m.Events)
        {
            foreach (var p in _peers.Where(x => x.PlayerId >= 0))
            {
                // Fog of war: only the observer's side learns where the base is, and coins are the owner's business.
                bool sees = e switch { BaseRevealed r => m.AreAllies(r.ObserverId, p.PlayerId), CoinsChanged c => c.PlayerId == p.PlayerId,
                    SpotReport s => s.PlayerId == p.PlayerId && p.Station == Station.Spotter,
                    SquadSpotted s => s.PlayerId == p.PlayerId,
                    SquadHurt h => m.AreAllies(h.OwnerId, p.PlayerId) || m.AreAllies(h.AttackerId, p.PlayerId),
                    ShellSighted g => !m.AreAllies(g.ShooterId, p.PlayerId), _ => true };
                if (sees) Send(p, new EventMsg(m.AsSeenBy(e, p.PlayerId)));
            }
        }
        // A castle that appeared elsewhere: its owner's side must not wait to learn where.
        bool moved = m.Events.Any(e => e is BaseMoved or PlayerRespawned);
        m.ClearEvents();
        if (++_tick % SnapshotEvery == 0 || moved)
            foreach (var p in _peers.Where(x => x.PlayerId >= 0)) Send(p, new SnapshotMsg(m.TakeSnapshot(p.PlayerId)));
    }

    public void BackToLobby()
    {
        Current = Phase.Lobby;
        Match = null;
        Siege = null;
        _seats.Clear();
        foreach (var p in _peers) { p.PlayerId = -1; p.Ready = false; p.Seat = null; p.IdleFor = 0; }
        BroadcastLobby();
    }

    private void BroadcastLobby()
    {
        if (Current != Phase.Lobby) return;
        _lobbyDirty = _lobbyBudget < 1; // the rest of the rush goes out with a later tick
        if (_lobbyDirty) return;
        _lobbyBudget--;
        var lobby = Lobby();
        foreach (var p in _peers.Where(x => x.Name != null))
            Send(p, lobby with { You = Array.FindIndex(lobby.Players, l => l.Name == p.Name) });
    }

    private LobbyInfo Lobby() => new(ServerName, FillTo,
        _peers.Where(x => x.Name != null).Select(x => new LobbyPlayer(x.Name!, x.Ready, x == Leader, (x.Commander ?? x).Team, x.Look, x.Commander?.Name ?? "", x.Side, x.Group)).ToArray(),
        -1, Style, BotSkill, Mode, SiegeMap, SiegeBots);

    private void Send(Peer p, NetMessage m) => _out.Add((p.Id, m));
}
