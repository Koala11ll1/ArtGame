namespace Artillery.Core;

/// <summary>The server's side of a siege: people's orders in, states and news out, and speech to the speaker's own group.</summary>
public sealed partial class ServerSession
{
    /// <summary>Ticks between two states: 20 a second.</summary>
    public const int SiegeStateEvery = 3;
    /// <summary>Orders that wait for their tick; more only means that they are getting old.</summary>
    private const int OrdersKept = 10, OrdersWanted = 3;
    /// <summary>Someone not heard from for this long stands still instead of running on.</summary>
    private const int SilentTicks = 30;
    /// <summary>Speech a person may send at once and per second, in packets: a little more than talking takes.</summary>
    public const double VoiceBurst = 20, VoicePerSecond = 20;

    public SiegeMatch? Siege { get; private set; }
    private bool InMatch => Match != null || Siege != null;

    private readonly List<SiegeShot> _shots = new();
    private readonly List<int> _fired = new();
    private readonly List<Vec3> _bursts = new();
    private readonly List<SiegeHurt> _hurts = new();
    private readonly List<SiegeDeath> _deaths = new();
    private readonly SortedSet<int> _walls = new();

    // ───────────── Lobby: sides and groups ─────────────

    private bool HasRoom(SiegeSide side, int group, Peer self) =>
        _peers.Count(x => x != self && x.Name != null && x.Side == side && x.Group == group) < Balance.GroupSize;

    /// <summary>Whoever comes in joins the first group with room: friends start out together.</summary>
    private void PlaceInGroup(Peer p)
    {
        for (int g = 0; g < Balance.GroupsPerSide; g++)
            foreach (var side in new[] { SiegeSide.Defence, SiegeSide.Attack })
                if (HasRoom(side, g, p)) { (p.Side, p.Group) = (side, g); return; }
    }

    private void SetGroup(Peer p, JoinGroup j)
    {
        if ((p.Side, p.Group) == (j.Side, j.Group) || j.Group < 0 || j.Group >= Balance.GroupsPerSide || !HasRoom(j.Side, j.Group, p)) return;
        (p.Side, p.Group) = (j.Side, j.Group);
        BroadcastLobby();
    }

    // ───────────── Start, come and go ─────────────

    private void StartSiege(List<Peer> humans)
    {
        var siege = SiegeMatch.WithBots(_newSeed(), humans.Select(p => new SiegeSeat(p.Name!, p.Side, p.Group, false)).ToList(), SiegeMap, SiegeBots, BotSkill);
        Siege = siege;
        foreach (var list in new System.Collections.IList[] { _shots, _fired, _bursts, _hurts, _deaths }) list.Clear();
        _walls.Clear();
        siege.Shot += (who, from, to, hit, stopped) => _shots.Add(new SiegeShot(who, from, to, hit, stopped));
        siege.CannonFired += _fired.Add;
        siege.Burst += _bursts.Add;
        siege.Hurt += (who, by, damage) => _hurts.Add(new SiegeHurt(who, by, damage));
        siege.Died += (who, by, head) => _deaths.Add(new SiegeDeath(who, by, head));
        siege.World.Changed += (block, _) => _walls.Add(block);
        siege.World.Worn += block => _walls.Add(block);
        for (int i = 0; i < humans.Count; i++) humans[i].PlayerId = i;
    }

    /// <summary>Someone who was not here at the start takes a bot's place: with other people, where there is one.</summary>
    private bool LetIntoSiege(Peer p, string name)
    {
        var s = Siege!;
        if (s.Winner != null) return false;
        // Places people have left and may come back to are kept for them
        var free = s.Fighters.Where(f => f.IsBot && _seats.All(x => x.PlayerId != f.Id)).ToList();
        if (free.Count == 0) return false;
        int People(Func<Fighter, bool> where) => s.Fighters.Count(f => !f.IsBot && where(f));
        var place = free.OrderByDescending(f => People(f.SameGroup)).ThenBy(f => People(o => o.Side == f.Side)).ThenBy(f => f.Id).First();
        MoveToEnd(p);
        p.Name = UniqueName(name, p);
        p.Seat = new Seat(SeatKeyFor(p), place.Id, p.Name);
        _seats.Add(p.Seat);
        place.Name = p.Name;
        SitDown(p, p.Seat);
        return true;
    }

    private void SitDown(Peer p, Seat seat)
    {
        var f = Siege!.Fighters[seat.PlayerId];
        p.PlayerId = f.Id;
        (p.Side, p.Group) = (f.Side, f.Group);
        p.Orders.Clear();
        (p.LastQueued, p.LastOrder, p.Unheard, p.UsePending) = (0, 0, 0, false);
        Siege.SetBot(f.Id, false);
        Send(p, StartMessage(seat));
        TellSeat(f.Id, p);
    }

    private void TellSeat(int id, Peer? but = null)
    {
        foreach (var x in _peers.Where(x => x != but && x.PlayerId >= 0)) Send(x, new SeatMsg(id, Siege!.SeatOf(id)));
    }

    // ───────────── Orders ─────────────

    private static void TakeOrders(Peer p, OrdersMsg m)
    {
        for (int i = 0; i < m.Orders.Length; i++)
        {
            int number = m.First + i;
            // A number far ahead would shut out everything that comes after it
            if (number <= p.LastQueued || number > p.LastQueued + 100_000) continue;
            p.LastQueued = number;
            p.Orders.Enqueue((number, m.Orders[i], m.Seen - (m.Orders.Length - 1 - i)));
        }
        if (p.Orders.Count <= OrdersKept) return;
        // They came in a bunch: only the newest still matter, but a press of a key is not forgotten
        bool use = false;
        while (p.Orders.Count > OrdersWanted) use |= p.Orders.Dequeue().Orders.Use;
        if (use) p.UsePending = true;
    }

    private void GiveOrders(Peer p)
    {
        var f = Siege!.Fighters[p.PlayerId];
        if (p.Orders.TryDequeue(out var next))
        {
            p.Unheard = 0;
            p.LastOrder = next.Number;
            f.Orders = next.Orders with { Use = next.Orders.Use || p.UsePending };
            f.Seen = next.Seen;
            p.UsePending = false;
        }
        else if (++p.Unheard > SilentTicks) f.Orders = new Orders(new Steps(0, 0, f.Orders.Steps.Yaw), f.Orders.Pitch);
    }

    private void TickSiege()
    {
        var s = Siege!;
        var people = _peers.Where(x => x.PlayerId >= 0).ToList();
        foreach (var p in people)
        {
            p.VoiceLeft = Math.Min(VoiceBurst, p.VoiceLeft + VoicePerSecond * Balance.Dt);
            GiveOrders(p);
        }
        s.Tick();
        if (++_tick % SiegeStateEvery != 0) return;
        if (_shots.Count + _fired.Count + _bursts.Count + _hurts.Count + _deaths.Count + _walls.Count > 0)
        {
            var news = new SiegeNews(_shots.ToArray(), _fired.ToArray(), _bursts.ToArray(), Array.Empty<SiegeHurt>(), _deaths.ToArray(), _walls.Select(s.World.StateOf).ToArray());
            // A wound is known to the two it concerns
            foreach (var p in people) Send(p, news with { Hurts = _hurts.Where(h => h.Who == p.PlayerId || h.By == p.PlayerId).ToArray() });
            _shots.Clear(); _fired.Clear(); _bursts.Clear(); _hurts.Clear(); _deaths.Clear(); _walls.Clear();
        }
        var all = s.FighterStates();
        foreach (var p in people) Send(p, s.StateFor(p.PlayerId, p.LastOrder, all));
    }

    // ───────────── Voice ─────────────

    /// <summary>Speech goes to the people of the speaker's own group. Who that is, only the server says.</summary>
    private void PassVoice(Peer from, VoiceMsg v)
    {
        if (v.Sound.Length != Voice.FrameBytes || from.VoiceLeft < 1) return;
        from.VoiceLeft--;
        var speaker = Siege!.Fighters[from.PlayerId];
        foreach (var p in _peers)
            if (p != from && p.PlayerId >= 0 && Siege.Fighters[p.PlayerId].SameGroup(speaker)) Send(p, v with { From = speaker.Id });
    }
}
