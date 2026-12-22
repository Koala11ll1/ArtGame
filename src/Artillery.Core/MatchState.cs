namespace Artillery.Core;

public sealed record PlayerSlot(string Name, bool IsBot, Team Team = Team.None, PlayerLook Look = default);

/// <summary>A shell currently in the air (server side).</summary>
public sealed class ActiveShell
{
    public required ShotFired Shot { get; init; }
    public required int ShellIndex { get; init; }
    public required ShellSim Sim { get; init; }
    public required WeaponStats Stats { get; init; }
    /// <summary>Where this shell will land (server knowledge; wind is fixed for the whole flight).</summary>
    public required Vec3 PredictedImpact { get; init; }
    /// <summary>Seconds from the barrel to the ground.</summary>
    public required double FlightTime { get; init; }
    /// <summary>Seconds until this shell of a salvo leaves the barrel.</summary>
    public double Delay { get; internal set; }
    internal bool DefenseChecked { get; set; }
    public bool Launched => Delay <= 0;
}

/// <summary>
/// Authoritative match: players, bases, coins, reloads, shells, deaths and respawns.
/// Advance it with <see cref="Tick"/> using a fixed step; read and clear <see cref="Events"/> afterwards.
/// </summary>
public sealed partial class MatchState
{
    private readonly List<PlayerState> _players = new();
    private readonly List<ActiveShell> _shells = new();
    private readonly List<GameEvent> _events = new();
    private readonly List<Intent> _outbox = new();
    private readonly Dictionary<int, BotBrain> _bots = new();
    private readonly HashSet<(int observer, int target)> _revealed = new();
    private readonly Rng _rng, _defenseRng, _fireRng, _placeRng, _squadRng;
    private int _nextShotId = 1;
    private double _accumulator;

    public GameMap Map { get; }
    public ulong Seed => Map.Seed;
    public double Time { get; private set; }
    public bool IsOver { get; private set; }
    /// <summary>The best player of the winning side; everyone allied with them has won.</summary>
    public int WinnerId { get; private set; } = -1;

    public IReadOnlyList<PlayerState> Players => _players;
    public IReadOnlyList<ActiveShell> Shells => _shells;
    public IReadOnlyList<GameEvent> Events => _events;
    /// <summary>
    /// Replica: the client-side copy of a networked match. It never decides anything: intents are checked locally
    /// and queued in <see cref="Outbox"/> for the server; state changes come from <see cref="Apply"/> and
    /// <see cref="ApplySnapshot"/>. Its tick only moves time, reload timers and shells in flight.
    /// </summary>
    public bool IsReplica { get; private init; }
    public IReadOnlyList<Intent> Outbox => _outbox;
    public Vec2 CurrentWind => Wind.At(Seed, Time);

    /// <param name="secret">The server's unpredictable numbers for spread, fire and where castles stand.
    /// Without it they follow from the map seed (offline matches, tests).</param>
    public MatchState(ulong seed, IReadOnlyList<PlayerSlot> slots, MapStyle style = default, BotSkill botSkill = BotSkill.Normal, GameMode mode = GameMode.Battle,
        Func<ulong>? secret = null)
        : this(GameMap.Generate(seed, style), slots, botSkill, mode, secret) { }

    public GameMode Mode { get; }
    /// <summary>Only in <see cref="GameMode.Waves"/>.</summary>
    public WaveInfo Wave { get; private set; }
    /// <summary>A bot of the attacking side in <see cref="GameMode.Waves"/>.</summary>
    public bool IsAttacker(PlayerState p) => Mode == GameMode.Waves && p.Team == Waves.Attackers;

    /// <summary>Difficulty of every bot in this match (also of bots that stand in for players who left).</summary>
    public BotSkill BotSkill { get; }

    public MatchState(GameMap map, IReadOnlyList<PlayerSlot> slots, BotSkill botSkill = BotSkill.Normal, GameMode mode = GameMode.Battle,
        Func<ulong>? secret = null)
    {
        BotSkill = botSkill;
        Mode = mode;
        if (mode == GameMode.Waves) Wave = new WaveInfo(0, Balance.WaveLives(slots.Count(s => s.Team != Waves.Attackers)), Balance.WaveBreakTime, 0);
        if (mode == GameMode.Siege) throw new ArgumentException("A siege is a SiegeMatch");
        if (slots.Count > Balance.MaxPlayers)
            throw new ArgumentException($"At most {Balance.MaxPlayers} players");
        Map = map;
        Rng Stream(ulong salt) => secret != null ? new Rng(secret) : new Rng(Rng.Hash(map.Seed, salt));
        _rng = Stream(0x5E4E4);
        _defenseRng = Stream(0xAD01);
        _fireRng = Stream(0xF14E);
        _placeRng = Stream(0x0FF5E7);
        _squadRng = Stream(0x50AD);

        // Random distinct spots
        var free = Enumerable.Range(0, map.Spots.Count).ToList();
        for (int i = 0; i < slots.Count; i++)
        {
            int k = _rng.NextInt(free.Count);
            var p = new PlayerState(i, slots[i].Name, slots[i].IsBot, slots[i].Team, slots[i].Look) { SpotIndex = free[k] };
            free.RemoveAt(k);
            Settle(p);
            _players.Add(p);
            if (IsAttacker(p)) { p.Alive = false; continue; } // until their wave comes
            if (p.IsBot) _bots[p.Id] = new BotBrain(p.Id, Rng.Hash(map.Seed, (ulong)(1000 + i)), botSkill);
        }
    }

    /// <summary>Client copy of a networked match, see <see cref="IsReplica"/>.</summary>
    public static MatchState Replica(ulong seed, IReadOnlyList<PlayerSlot> slots, MapStyle style = default, GameMode mode = GameMode.Battle) =>
        new(GameMap.Generate(seed, style), slots, mode, replica: true);

    private MatchState(GameMap map, IReadOnlyList<PlayerSlot> slots, GameMode mode, bool replica) : this(map, slots, BotSkill.Normal, mode)
    {
        IsReplica = replica;
        if (replica) _bots.Clear();
    }

    public PlayerState Player(int id) => _players[id];
    /// <summary>The player's circle, with the exact position of the castle in it (the middle where it is not known).</summary>
    public Spot SpotOf(PlayerState p)
    {
        var s = Map.Spots[p.SpotIndex];
        return s with { Position = s.Position + new Vec3(p.Offset.X, 0, p.Offset.Z) };
    }
    public Vec3 MuzzleOf(PlayerState p) => SpotOf(p).Position + new Vec3(0, Balance.MuzzleHeight, 0);

    /// <summary>Somewhere new inside the circle.</summary>
    private void Settle(PlayerState p) => p.Offset = _placeRng.InDisk(Balance.CircleMaxOffset);

    public void ClearEvents() => _events.Clear();

    /// <summary>The same player or the same team.</summary>
    public bool AreAllies(int a, int b) => a == b || (_players[a].Team != Team.None && _players[a].Team == _players[b].Team);

    /// <summary>Kills of the player's whole side: the team, or just the player without one.</summary>
    public int SideKills(int playerId) => _players.Where(p => AreAllies(p.Id, playerId)).Sum(p => p.Kills);
    public double SideDamage(int playerId) => _players.Where(p => AreAllies(p.Id, playerId)).Sum(p => p.DamageDealt);

    /// <summary>Fog of war: the exact base position is known only to the owner, to players who hit it and to their teams.</summary>
    public bool IsRevealed(int observerId, int targetId) =>
        AreAllies(observerId, targetId) || _revealed.Any(r => r.target == targetId && AreAllies(r.observer, observerId));

    public Vec3? VisibleBasePosition(int observerId, int targetId) =>
        IsRevealed(observerId, targetId) ? SpotOf(_players[targetId]).Position : null;

    /// <summary>
    /// "Incoming shell" warning: an enemy shell past its apex that will land within
    /// <see cref="Balance.IncomingWarningRadius"/> of the player's base.
    /// </summary>
    public bool IsUnderFire(int playerId)
    {
        var me = _players[playerId];
        if (!me.Alive) return false;
        var basePos = SpotOf(me).Position;
        foreach (var s in _shells)
        {
            if (AreAllies(s.Shot.ShooterId, playerId) || !s.Launched || s.Sim.Velocity.Y > 0) continue;
            if (Vec3.HorizontalDistance(s.PredictedImpact, basePos) < Balance.IncomingWarningRadius) return true;
        }
        return false;
    }

    // ───────────── Intents ─────────────

    public FireResult Fire(int playerId, double azimuth, double distance)
    {
        var p = _players[playerId];
        var r = CanShoot(p, distance);
        if (r != FireResult.Ok) return r;
        p.Order = new CrewOrder(Normalize(azimuth), distance);
        if (IsReplica)
        {
            // Show the reload at once; the server's ShotFired and snapshots correct it.
            p.ReloadTimer = p.Stats.Reload;
            p.ReadyTime = 0;
            _unconfirmedShot = (playerId, Time + ShotConfirmTimeout);
            _outbox.Add(new FireIntent(azimuth, distance));
            return FireResult.Ok;
        }
        Launch(p, azimuth, distance, byCrew: false);
        return FireResult.Ok;
    }

    private FireResult CanShoot(PlayerState p, double distance)
    {
        if (IsOver) return FireResult.MatchOver;
        if (!p.Alive) return FireResult.Dead;
        if (p.InCover || p.MoveTimer > 0 || p.GunLeft) return FireResult.Busy;
        if (p.Rounds <= 0) return FireResult.NoAmmo;
        if (p.ReloadTimer > 0) return FireResult.Reloading;
        if (distance > p.Stats.Range + 1e-6) return FireResult.OutOfRange;
        if (distance < Balance.MinFireDistance) return FireResult.TooClose;
        return FireResult.Ok;
    }

    private void Launch(PlayerState p, double azimuth, double distance, bool byCrew)
    {
        var stats = p.Stats;
        double v = stats.LaunchSpeed;
        var shot = new ShotFired(
            _nextShotId++, p.Id, p.SpotIndex, p.Weapon,
            Normalize(azimuth), Ballistics.PitchFor(distance, v), v, CurrentWind,
            _rng.NextULong(), stats.ShellCount,
            stats.SpreadDeg * (p.LoadStage == Balance.LoadSteps ? Balance.PerfectLoadSpread : 1), stats.SalvoInterval, byCrew, MuzzleOf(p));
        p.LoadStage = 0;
        p.Ammo[(int)p.Weapon]--;

        for (int i = 0; i < shot.ShellCount; i++)
        {
            var probe = ShotSpread.CreateShell(shot, shot.Origin, i);
            while (!probe.Step(Map.Terrain)) { }
            _shells.Add(new ActiveShell
            {
                Shot = shot,
                ShellIndex = i,
                PredictedImpact = probe.Position,
                FlightTime = probe.Time,
                Sim = ShotSpread.CreateShell(shot, shot.Origin, i),
                Stats = stats,
                Delay = i * stats.SalvoInterval,
            });
        }
        p.ReloadTimer = stats.Reload;
        p.ReadyTime = 0;
        _events.Add(shot);
    }

    /// <summary>The crew fires the last order once the player has had <see cref="Balance.CrewDelay"/> to act.</summary>
    private void CrewTick(PlayerState p)
    {
        if (p.Crew <= 0 || p.CrewHold || p.Order is not { } o) return;
        if (p.ReadyTime < Balance.CrewDelay[p.Crew - 1]) return;
        // A weapon with less range than the order: the crew waits for a new one.
        if (CanShoot(p, o.Distance) != FireResult.Ok) return;
        Launch(p, o.Azimuth, o.Distance, byCrew: true);
    }


    public ShopResult BuyWeapon(int playerId, WeaponId id)
    {
        var p = _players[playerId];
        if ((int)id < 0 || (int)id >= Balance.Weapons.Length) return ShopResult.UnknownItem;
        if (p.Owned.Contains(id)) return ShopResult.AlreadyOwned;
        int price = Balance.Weapon(id).Price;
        if (p.Coins < price) return ShopResult.NotEnoughCoins;
        if (Queue(new BuyWeaponIntent(id))) return ShopResult.Ok;
        AddCoins(p, -price);
        p.Owned.Add(id);
        p.Weapon = id;
        return ShopResult.Ok;
    }

    public ShopResult EquipWeapon(int playerId, WeaponId id)
    {
        var p = _players[playerId];
        if (!p.Owned.Contains(id)) return ShopResult.NotOwned;
        if (IsReplica) _outbox.Add(new EquipWeaponIntent(id));
        if (p.Weapon != id)
        {
            p.Weapon = id;
            p.LoadStage = -1; // the drill belongs to the gun that was being loaded
            p.ReloadTimer = Math.Max(p.ReloadTimer, 1.0);
        }
        return ShopResult.Ok;
    }

    public ShopResult BuyUpgrade(int playerId, UpgradeKind kind)
    {
        var p = _players[playerId];
        int level = p.Upgrades[(int)kind];
        if (level >= Balance.MaxUpgradeLevel) return ShopResult.MaxLevel;
        int price = Balance.UpgradePrices[level];
        if (p.Coins < price) return ShopResult.NotEnoughCoins;
        if (Queue(new BuyUpgradeIntent(kind))) return ShopResult.Ok;
        AddCoins(p, -price);
        p.Upgrades[(int)kind]++;
        return ShopResult.Ok;
    }

    public ShopResult BuyCrew(int playerId)
    {
        var p = _players[playerId];
        if (p.Crew >= Balance.MaxCrew) return ShopResult.MaxLevel;
        int price = Balance.CrewPrices[p.Crew];
        if (p.Coins < price) return ShopResult.NotEnoughCoins;
        if (Queue(new BuyCrewIntent())) return ShopResult.Ok;
        AddCoins(p, -price);
        p.Crew++;
        return ShopResult.Ok;
    }

    public ShopResult BuyAirDefense(int playerId)
    {
        var p = _players[playerId];
        if (!p.Alive) return ShopResult.Busy;
        if (p.AirDefense >= Balance.MaxAirDefense) return ShopResult.MaxLevel;
        int price = Balance.AirDefensePrices[p.AirDefense];
        if (p.Coins < price) return ShopResult.NotEnoughCoins;
        if (Queue(new BuyAirDefenseIntent())) return ShopResult.Ok;
        AddCoins(p, -price);
        p.AirDefense++;
        return ShopResult.Ok;
    }

    public ShopResult BuyBuilder(int playerId)
    {
        var p = _players[playerId];
        if (p.Builders >= Balance.MaxBuilders) return ShopResult.MaxLevel;
        int price = Balance.BuilderPrices[p.Builders];
        if (p.Coins < price) return ShopResult.NotEnoughCoins;
        if (Queue(new BuyBuilderIntent())) return ShopResult.Ok;
        AddCoins(p, -price);
        p.Builders++;
        return ShopResult.Ok;
    }

    /// <summary>Orders the next fortification level. Paid up front; builders need time to finish it.</summary>
    public ShopResult StartFortification(int playerId)
    {
        var p = _players[playerId];
        if (p.FortLevel >= Balance.MaxFortLevel) return ShopResult.MaxLevel;
        if (p.Builders <= 0) return ShopResult.NoBuilders;
        if (p.IsBuilding) return ShopResult.Busy;
        if (!p.Alive) return ShopResult.Busy;
        int price = Balance.FortPrices[p.FortLevel];
        if (p.Coins < price) return ShopResult.NotEnoughCoins;
        if (Queue(new StartFortificationIntent())) return ShopResult.Ok;
        AddCoins(p, -price);
        p.BuildingLevel = p.FortLevel + 1;
        p.BuildProgress = 0;
        _events.Add(new FortificationStarted(p.Id, p.BuildingLevel));
        return ShopResult.Ok;
    }

    /// <summary>One action of the gun drill. Good timing shortens the reload, bad timing lengthens it and ends the drill.</summary>
    public void LoadStep(int playerId, double progress)
    {
        var p = _players[playerId];
        if (IsOver || !p.Alive || p.InCover || p.MoveTimer > 0 || p.Rounds <= 0 || p.GunLeft || p.ReloadTimer <= 0 || p.LoadStage is < 0 or >= Balance.LoadSteps) return;
        if (Queue(new LoadStepIntent(progress))) return;
        double reload = p.Stats.Reload, now = p.ReloadProgress;
        double at = Math.Clamp(progress, now - Balance.LoadLagTolerance / reload, now);
        bool good = Math.Abs(at - Balance.LoadMarks[p.LoadStage]) <= Balance.LoadWindow;
        p.LoadStage = good ? p.LoadStage + 1 : -1;
        p.ReloadTimer = Math.Clamp(p.ReloadTimer + reload * (good ? -Balance.LoadBonus : Balance.LoadPenalty), 0, reload);
        _events.Add(new LoadStepped(p.Id, p.LoadStage));
    }

    public void SetCover(int playerId, bool cover)
    {
        var p = _players[playerId];
        if (IsOver || !p.Alive || p.InCover == cover || p.MoveTimer > 0) return;
        if (IsReplica) _outbox.Add(new SetCoverIntent(cover));
        p.InCover = cover;
        p.ReadyTime = 0;
        if (!cover) p.ReloadTimer = Math.Max(p.ReloadTimer, Balance.CoverLeaveTime);
    }

    /// <summary>One bucket of water on the fire.</summary>
    public void Douse(int playerId)
    {
        var p = _players[playerId];
        if (IsOver || !p.Alive || p.Fire <= 0 || Time - p.LastDouse < Balance.DouseInterval) return;
        p.LastDouse = Time;
        if (Queue(new DouseIntent())) return;
        p.Fire = Math.Max(0, p.Fire - Balance.DouseStep);
    }

    /// <summary>Packs up and moves to a random free spot, as it is. The base can't shoot meanwhile.</summary>
    public ShopResult MoveBase(int playerId)
    {
        var p = _players[playerId];
        if (IsOver || !p.Alive || p.MoveTimer > 0) return ShopResult.Busy;
        if (p.Coins < Balance.MovePrice) return ShopResult.NotEnoughCoins;
        if (Queue(new MoveBaseIntent())) return ShopResult.Ok;
        AddCoins(p, -Balance.MovePrice);
        p.InCover = false;
        p.MoveTimer = Balance.MoveTime;
        return ShopResult.Ok;
    }

    /// <summary>Sends a man to the depot for a full crate.</summary>
    public ShopResult Restock(int playerId)
    {
        var p = _players[playerId];
        if (IsOver || !p.Alive || p.InCover || p.MoveTimer > 0 || p.RestockTimer > 0) return ShopResult.Busy;
        if (p.Rounds >= p.MaxRounds) return ShopResult.MaxLevel;
        if (Queue(new RestockIntent())) return ShopResult.Ok;
        p.RestockTimer = Balance.RestockTime;
        return ShopResult.Ok;
    }

    /// <summary>The player goes on foot: takes a crate in the depot. Walking itself is the client's business.</summary>
    public ShopResult TakeCrate(int playerId)
    {
        var p = _players[playerId];
        if (IsOver || !p.Alive || p.MoveTimer > 0 || p.Carrying) return ShopResult.Busy;
        if (IsReplica) _outbox.Add(new TakeCrateIntent());
        p.Carrying = true;
        p.CrateTakenAt = Time;
        return ShopResult.Ok;
    }

    public ShopResult PlaceCrate(int playerId)
    {
        var p = _players[playerId];
        if (IsOver || !p.Alive || !p.Carrying || Time - p.CrateTakenAt < Balance.CarryMinTime) return ShopResult.Busy;
        if (Queue(new PlaceCrateIntent())) return ShopResult.Ok;
        p.Carrying = false;
        p.RestockTimer = 0; // whoever went as well can turn back
        p.Ammo[(int)p.Weapon] = p.MaxRounds;
        return ShopResult.Ok;
    }

    private void RestockTick(PlayerState p, double dt)
    {
        if (p.RestockTimer > 0)
        {
            if (p.InCover || p.MoveTimer > 0) return;
            p.RestockTimer = Math.Max(0, p.RestockTimer - dt);
            if (p.RestockTimer <= 0 && !IsReplica) p.Ammo[(int)p.Weapon] = p.MaxRounds;
        }
        else if (!IsReplica && (p.Crew > 0 ? p.Rounds <= p.MaxRounds * Balance.RestockAt : p.IsBot && p.Rounds <= 0)) Restock(p.Id);
    }

    private void FinishMove(PlayerState p)
    {
        p.MoveTimer = 0;
        p.SpotIndex = FreeSpot(p);
        Settle(p);
        p.Order = null;
        _revealed.RemoveWhere(r => r.target == p.Id);
        _events.Add(new BaseMoved(p.Id, p.SpotIndex));
    }

    private static void ReloadTick(PlayerState p, double dt)
    {
        if (p.InCover || p.MoveTimer > 0 || p.Rounds <= 0 || p.GunLeft) return;
        if (p.ReloadTimer > 0) p.ReloadTimer = Math.Max(0, p.ReloadTimer - dt);
        else p.ReadyTime += dt;
    }

    private static void FireTick(PlayerState p, double dt)
    {
        if (p.Fire <= 0) return;
        p.Hp = Math.Max(Math.Min(p.Hp, 1), p.Hp - Balance.FireDamage * p.Fire * dt);
        p.Fire = Math.Max(0, p.Fire - dt * (Balance.FireFade + Balance.FireFadePerBuilder * p.Builders + (p.IsBot ? Balance.FireFadeBot : 0)));
    }

    public BuilderActivity ActivityOf(int playerId)
    {
        var p = _players[playerId];
        if (p.Builders <= 0 || !p.Alive) return BuilderActivity.None;
        if (p.InCover || p.MoveTimer > 0 || Time - p.LastDamagedAt < Balance.BuilderShelterTime) return BuilderActivity.Sheltering;
        if (p.IsBuilding) return BuilderActivity.Building;
        if (p.NeedsRepair) return BuilderActivity.Repairing;
        return BuilderActivity.Idle;
    }

    private readonly Dictionary<int, double> _repairUnsent = new();

    private void BuilderTick(PlayerState p, double dt)
    {
        switch (ActivityOf(p.Id))
        {
            case BuilderActivity.Building:
                p.BuildProgress += p.Builders * dt / Balance.FortWork[p.BuildingLevel - 1];
                if (p.BuildProgress >= 1)
                {
                    double oldMax = p.MaxHp, oldWall = p.MaxWallHp;
                    p.FortLevel = p.BuildingLevel;
                    p.BuildingLevel = 0;
                    p.BuildProgress = 0;
                    p.Hp += p.MaxHp - oldMax;
                    p.WallHp += p.MaxWallHp - oldWall;
                    _events.Add(new FortificationCompleted(p.Id, p.FortLevel, p.MaxHp, p.Hp, p.WallHp));
                }
                break;
            case BuilderActivity.Repairing:
                // The keep first (it is what falls), then the walls.
                double budget = Balance.RepairRate[p.Builders - 1] * dt;
                double toKeep = Math.Min(budget, p.MaxHp - p.Hp);
                double toWall = Math.Min(budget - toKeep, p.MaxWallHp - p.WallHp);
                p.Hp += toKeep;
                p.WallHp += toWall;
                _repairUnsent[p.Id] = _repairUnsent.GetValueOrDefault(p.Id) + toKeep + toWall;
                if (_repairUnsent[p.Id] >= 10 || !p.NeedsRepair)
                {
                    _repairUnsent[p.Id] = 0;
                    _events.Add(new BaseRepaired(p.Id, p.Hp, p.WallHp));
                }
                break;
        }
    }

    public void SetCrewHold(int playerId, bool hold)
    {
        _players[playerId].CrewHold = hold;
        if (IsReplica) _outbox.Add(new SetCrewHoldIntent(hold));
    }

    /// <summary>On a replica: queue the intent for the server instead of changing anything.</summary>
    private bool Queue(Intent intent)
    {
        if (!IsReplica) return false;
        _outbox.Add(intent);
        return true;
    }

    public List<Intent> TakeOutbox()
    {
        var list = new List<Intent>(_outbox);
        _outbox.Clear();
        return list;
    }

    /// <summary>Server: carries out an intent received from the player's client.</summary>
    public object Execute(int playerId, Intent intent) => intent switch
    {
        FireIntent f => Fire(playerId, f.Azimuth, f.Distance),
        BuyWeaponIntent b => BuyWeapon(playerId, b.Weapon),
        EquipWeaponIntent e => EquipWeapon(playerId, e.Weapon),
        BuyUpgradeIntent u => BuyUpgrade(playerId, u.Kind),
        BuyCrewIntent => BuyCrew(playerId),
        BuyAirDefenseIntent => BuyAirDefense(playerId),
        BuyBuilderIntent => BuyBuilder(playerId),
        StartFortificationIntent => StartFortification(playerId),
        SetCrewHoldIntent h => Do(() => SetCrewHold(playerId, h.Hold)),
        LoadStepIntent l => Do(() => LoadStep(playerId, l.Progress)),
        SetCoverIntent c => Do(() => SetCover(playerId, c.Cover)),
        DouseIntent => Do(() => Douse(playerId)),
        MoveBaseIntent => MoveBase(playerId),
        RestockIntent => Restock(playerId),
        TakeCrateIntent => TakeCrate(playerId),
        PlaceCrateIntent => PlaceCrate(playerId),
        HireSquadIntent h => HireSquad(playerId, h.Kind, h.SpotIndex),
        RecallSquadIntent r => Do(() => RecallSquad(playerId, r.SquadId)),
        _ => ShopResult.UnknownItem,
    };

    private static ShopResult Do(Action action)
    {
        action();
        return ShopResult.Ok;
    }

    /// <summary>Server: a player who left is played by a bot until they come back.</summary>
    public void SetBot(int playerId, bool bot)
    {
        var p = _players[playerId];
        p.IsBot = bot;
        if (bot && !IsReplica) _bots[playerId] = new BotBrain(playerId, Rng.Hash(Seed, (ulong)(2000 + playerId) + (ulong)(Time * 60)), BotSkill);
        else _bots.Remove(playerId);
    }

    /// <summary>Server: the bases this observer or their team has already hit (sent to a client that joins mid-match).</summary>
    public List<BaseRevealed> RevealedFor(int observerId) =>
        _revealed.Where(r => AreAllies(r.observer, observerId))
            .Select(r => new BaseRevealed(r.observer, r.target, _players[r.target].SpotIndex, SpotOf(_players[r.target]).Position))
            .ToList();

    // ───────────── Replica ─────────────

    /// <summary>Replica: give up waiting for the server's ShotFired after this long (the shot was refused).</summary>
    private const double ShotConfirmTimeout = 2;
    private (int PlayerId, double Until)? _unconfirmedShot;

    /// <summary>Server: everything this player's client needs to show the match, without the other players' secrets.</summary>
    public MatchSnapshot TakeSnapshot(int viewerId) => new(Time, _players.Select(p =>
    {
        var s = p.Id == viewerId ? PlayerSnapshot.Of(p) : PlayerSnapshot.Of(p).ForOthers();
        return IsRevealed(viewerId, p.Id) ? s : s with { Offset = default };
    }).ToArray(), Wave, VisibleSquads(viewerId).Select(q => q.Snapshot(orders: AreAllies(q.OwnerId, viewerId))).ToArray());

    /// <summary>Server: the event as this player's client may get it.</summary>
    public GameEvent AsSeenBy(GameEvent e, int viewerId) => e switch
    {
        ShellIntercepted a when a.DefenderId != viewerId => a with { DefenderId = -1 },
        ShotFired s when !IsRevealed(viewerId, s.ShooterId) => s with { Azimuth = 0, Pitch = 0, Velocity = 0, Seed = 0, SpreadDeg = 0, Origin = default },
        _ => e,
    };

    /// <summary>Replica: takes the server's view of every player.</summary>
    public void ApplySnapshot(MatchSnapshot s)
    {
        // Small clock differences are latency; only jump on a real gap.
        if (Math.Abs(s.Time - Time) > 0.5) Time = s.Time;
        Wave = s.Wave;
        ApplySquads(s.Squads ?? []);
        for (int i = 0; i < s.Players.Length && i < _players.Count; i++)
        {
            var p = _players[i];
            var (reload, order) = (p.ReloadTimer, p.Order);
            s.Players[i].ApplyTo(p);
            if (_unconfirmedShot is not { } shot || shot.PlayerId != i || Time >= shot.Until || !p.Alive) continue;
            // The server took this snapshot before our shot reached it: keep showing the reload.
            p.ReloadTimer = Math.Max(p.ReloadTimer, reload);
            p.ReadyTime = 0;
            p.Order = order;
        }
    }

    /// <summary>
    /// Replica: applies one event from the server and queues it in <see cref="Events"/>, so the client reacts to it
    /// exactly as it does offline.
    /// </summary>
    public void Apply(GameEvent e)
    {
        switch (e)
        {
            case ShotFired shot:
            {
                if (_unconfirmedShot?.PlayerId == shot.ShooterId) _unconfirmedShot = null;
                var p = _players[shot.ShooterId];
                p.SpotIndex = shot.SpotIndex;
                p.Weapon = shot.Weapon;
                p.LoadStage = 0;
                p.Ammo[(int)shot.Weapon] = Math.Max(0, p.Ammo[(int)shot.Weapon] - 1);
                var stats = WeaponStats.Compute(shot.Weapon, p.Upgrades);
                p.ReloadTimer = stats.Reload;
                p.ReadyTime = 0;
                if (shot.Hidden) break; // its shells come with ShellSighted
                for (int i = 0; i < shot.ShellCount; i++)
                {
                    var probe = ShotSpread.CreateShell(shot, shot.Origin, i);
                    while (!probe.Step(Map.Terrain)) { }
                    _shells.Add(new ActiveShell
                    {
                        Shot = shot, ShellIndex = i, Sim = ShotSpread.CreateShell(shot, shot.Origin, i), Stats = stats,
                        PredictedImpact = probe.Position, FlightTime = probe.Time, Delay = i * shot.SalvoInterval,
                    });
                }
                break;
            }
            case ShellSighted s:
            {
                if (_shells.Any(x => x.Shot.ShotId == s.ShotId && x.ShellIndex == s.ShellIndex)) break; // known from its ShotFired
                var p = _players[s.ShooterId];
                var probe = new ShellSim(s.Position, s.Velocity, s.Wind, s.Time);
                while (!probe.Step(Map.Terrain)) { }
                _shells.Add(new ActiveShell
                {
                    Shot = new ShotFired(s.ShotId, s.ShooterId, p.SpotIndex, s.Weapon, 0, 0, 0, s.Wind, 0, s.ShellIndex + 1, 0, 0),
                    ShellIndex = s.ShellIndex, Sim = new ShellSim(s.Position, s.Velocity, s.Wind, s.Time),
                    Stats = WeaponStats.Compute(s.Weapon, p.Upgrades), PredictedImpact = probe.Position, FlightTime = probe.Time,
                });
                break;
            }
            case ShellIntercepted burst:
                _shells.RemoveAll(s => s.Shot.ShotId == burst.ShotId && s.ShellIndex == burst.ShellIndex);
                break;
            case ShellImpact hit:
                _shells.RemoveAll(s => s.Shot.ShotId == hit.ShotId && s.ShellIndex == hit.ShellIndex);
                break;
            case BaseDamaged d:
                _players[d.TargetId].Hp = d.HpLeft;
                _players[d.TargetId].WallHp = d.WallHpLeft;
                _players[d.TargetId].LastDamagedAt = Time;
                _players[d.AttackerId].DamageDealt += d.Damage;
                break;
            case MenKilled k:
                _players[k.TargetId].Crew = Math.Clamp(k.Crew, 0, Balance.MaxCrew);
                _players[k.TargetId].Builders = Math.Clamp(k.Builders, 0, Balance.MaxBuilders);
                break;
            case SquadVolley v:
                _players[v.TargetId].Hp = v.HpLeft;
                _players[v.TargetId].WallHp = v.WallHpLeft;
                _players[v.TargetId].LastDamagedAt = Time;
                _players[v.AttackerId].DamageDealt += v.Damage;
                break;
            case GuardKilled g:
                _players[g.TargetId].Guards = Math.Clamp(g.Guards, 0, Balance.GuardCount);
                break;
            case BaseDestroyed d:
            {
                var t = _players[d.TargetId];
                t.Hp = 0;
                t.WallHp = 0;
                t.Alive = false;
                t.Deaths++;
                t.RespawnTimer = Balance.RespawnDelay;
                t.Order = null;
                t.AirDefense = Math.Max(0, t.AirDefense - Balance.AirDefenseLoss);
                t.FortLevel = Math.Max(0, t.FortLevel - Balance.FortLevelsLostOnDestroy);
                t.BuildingLevel = 0;
                t.BuildProgress = 0;
                ClearTroubles(t);
                _players[d.AttackerId].Kills++;
                _revealed.RemoveWhere(r => r.target == d.TargetId);
                break;
            }
            case BaseRevealed r:
                _players[r.TargetId].SpotIndex = r.SpotIndex;
                var at = r.Position - Map.Spots[r.SpotIndex].Position;
                _players[r.TargetId].Offset = new Vec2(at.X, at.Z);
                _revealed.Add((r.ObserverId, r.TargetId));
                break;
            case BaseRepaired r:
                _players[r.PlayerId].Hp = r.Hp;
                _players[r.PlayerId].WallHp = r.WallHp;
                break;
            case FortificationStarted f:
                _players[f.PlayerId].BuildingLevel = f.Level;
                _players[f.PlayerId].BuildProgress = 0;
                break;
            case FortificationCompleted f:
            {
                var p = _players[f.PlayerId];
                p.FortLevel = f.Level;
                p.BuildingLevel = 0;
                p.BuildProgress = 0;
                p.Hp = f.Hp;
                p.WallHp = f.WallHp;
                break;
            }
            case CoinsChanged c:
                _players[c.PlayerId].Coins = c.Coins;
                break;
            case PlayerRespawned r:
            {
                var p = _players[r.PlayerId];
                p.SpotIndex = r.SpotIndex;
                p.Offset = default; // the snapshot brings it to those who may know
                p.Hp = p.MaxHp;
                p.WallHp = p.MaxWallHp;
                p.Alive = true;
                p.LastDamagedAt = double.NegativeInfinity;
                p.ReloadTimer = 0;
                p.RespawnTimer = 0;
                break;
            }
            case LoadStepped l:
                // The reload itself follows with the next snapshot, at most 0.1 s later.
                _players[l.PlayerId].LoadStage = Math.Clamp(l.Stage, -1, Balance.LoadSteps);
                break;
            case FireStarted f:
                _players[f.PlayerId].Fire = 1;
                break;
            case BaseMoved b:
                _players[b.PlayerId].MoveTimer = 0;
                _players[b.PlayerId].SpotIndex = b.SpotIndex;
                _players[b.PlayerId].Offset = default;
                _players[b.PlayerId].Order = null;
                _revealed.RemoveWhere(r => r.target == b.PlayerId);
                break;
            case WaveStarted w:
                Wave = Wave with { Number = w.Wave, Break = 0, Left = Balance.WaveTime };
                break;
            case WaveEnded w:
                Wave = Wave with { Number = w.Wave, Break = Balance.WaveBreakTime, Left = 0 };
                foreach (var a in _players.Where(IsAttacker)) Withdraw(a);
                break;
            case MatchEnded m:
                IsOver = true;
                WinnerId = m.WinnerId;
                break;
        }
        _events.Add(e);
    }

    private void ReplicaTick(double dt)
    {
        foreach (var p in _players)
        {
            if (p.Alive)
            {
                p.Coins += Balance.PassiveIncomePerSec * dt;
                ReloadTick(p, dt);
                FireTick(p, dt);
                RestockTick(p, dt);
                p.MoveTimer = Math.Max(0, p.MoveTimer - dt);
                if (p.IsBuilding && ActivityOf(p.Id) == BuilderActivity.Building)
                    p.BuildProgress = Math.Min(1, p.BuildProgress + p.Builders * dt / Balance.FortWork[p.BuildingLevel - 1]);
            }
            else p.RespawnTimer = Math.Max(0, p.RespawnTimer - dt);
        }
        Wave = Wave with { Break = Math.Max(0, Wave.Break - dt), Left = Math.Max(0, Wave.Left - dt) };
        for (int i = _shells.Count - 1; i >= 0; i--)
        {
            var s = _shells[i];
            if (s.Delay > 0) { s.Delay -= dt; continue; }
            // The server's ShellImpact brings the explosion; a shell that lands here first just waits for it out of sight.
            if (s.Sim.Step(Map.Terrain)) _shells.RemoveAt(i);
        }
    }

    // ───────────── Simulation ─────────────

    /// <summary>Advances the match by real time, internally in fixed steps of <see cref="Balance.Dt"/>.</summary>
    public void Advance(double seconds)
    {
        _accumulator += seconds;
        while (_accumulator >= Balance.Dt)
        {
            Tick();
            _accumulator -= Balance.Dt;
        }
    }

    /// <summary>One fixed step.</summary>
    public void Tick()
    {
        if (IsOver) return;
        const double dt = Balance.Dt;
        Time += dt;
        if (IsReplica)
        {
            ReplicaTick(dt);
            return;
        }

        foreach (var p in _players)
        {
            if (p.Alive)
            {
                p.Coins += Balance.PassiveIncomePerSec * dt;
                ReloadTick(p, dt);
                FireTick(p, dt);
                RestockTick(p, dt);
                if (p.MoveTimer > 0 && (p.MoveTimer -= dt) <= 0) FinishMove(p);
                CrewTick(p);
                BuilderTick(p, dt);
            }
            else if (!IsAttacker(p))
            {
                p.RespawnTimer -= dt;
                if (p.RespawnTimer <= 0) Respawn(p);
            }
        }

        SquadTick(dt);
        foreach (var bot in _bots.Values) bot.Tick(this, dt);

        for (int i = _shells.Count - 1; i >= 0; i--)
        {
            var s = _shells[i];
            if (s.Delay > 0)
            {
                s.Delay -= dt;
                continue;
            }
            bool rising = s.Sim.Velocity.Y > 0;
            if (s.Sim.Step(Map.Terrain))
            {
                _shells.RemoveAt(i);
                Detonate(s);
            }
            else if (!s.DefenseChecked && s.FlightTime - s.Sim.Time <= Balance.InterceptLead)
            {
                s.DefenseChecked = true;
                if (Intercept(s)) _shells.RemoveAt(i);
            }
            else if (rising && s.Sim.Velocity.Y <= 0) Sight(s);
        }

        _squads.RemoveAll(q => q.MenLeft == 0);
        if (Mode == GameMode.Waves) WaveTick(dt);
        else if (Time >= Balance.MatchDuration) EndMatch();
    }

    /// <summary>Tells the other sides about a falling shell without telling them where it came from.</summary>
    private void Sight(ActiveShell s)
    {
        double left = s.FlightTime - s.Sim.Time;
        if (left <= 0) return;
        // Shifted and bent so that it lands where the real one does, and traced back it starts over the circle's middle.
        var off = Map.Spots[s.Shot.SpotIndex].Position - s.Shot.Origin;
        var shift = new Vec3(off.X, 0, off.Z) * (left / s.FlightTime);
        _events.Add(new ShellSighted(s.Shot.ShotId, s.ShellIndex, s.Shot.ShooterId, s.Shot.Weapon,
            s.Sim.Position + shift, s.Sim.Velocity - shift * (1 / left), s.Shot.Wind, s.Sim.Time));
    }

    // ───────────── Waves ─────────────

    private void WaveTick(double dt)
    {
        if (IsOver) return;
        if (Wave.Break > 0)
        {
            Wave = Wave with { Break = Math.Max(0, Wave.Break - dt) };
            if (Wave.Break <= 0) StartWave();
            return;
        }
        Wave = Wave with { Left = Wave.Left - dt };
        bool beaten = !_players.Any(p => IsAttacker(p) && p.Alive);
        if (beaten || Wave.Left <= 0) EndWave(beaten);
    }

    private void StartWave()
    {
        int wave = Wave.Number + 1;
        var defenders = _players.Where(p => !IsAttacker(p)).ToList();
        var attackers = _players.Where(IsAttacker).Take(Balance.WaveSize(wave, defenders.Count)).ToList();
        var skill = Waves.Skill(BotSkill, wave);
        for (int i = 0; i < attackers.Count; i++)
        {
            var a = attackers[i];
            // As close as possible, or neither side could reach the other with the first guns.
            var taken = _players.Where(p => p.Id != a.Id && (p.Alive || !IsAttacker(p))).Select(p => p.SpotIndex).ToHashSet();
            a.SpotIndex = Enumerable.Range(0, Map.Spots.Count).Where(s => !taken.Contains(s))
                .MinBy(s => defenders.Min(d => Vec3.HorizontalDistance(Map.Spots[s].Position, SpotOf(d).Position)));
            PlaceBase(a);
            a.Hp *= Balance.AttackerHp;
            a.WallHp *= Balance.AttackerHp;
            a.Weapon = Waves.Weapon(wave, i);
            a.Owned.Add(a.Weapon);
            _bots[a.Id] = new BotBrain(a.Id, Rng.Hash(Seed, (ulong)(3000 + wave * 100 + i)), skill);
            _events.Add(new PlayerRespawned(a.Id, a.SpotIndex));
        }
        Wave = Wave with { Number = wave, Left = Balance.WaveTime };
        _events.Add(new WaveStarted(wave, attackers.Count));
    }

    private void EndWave(bool beaten)
    {
        double reward = beaten ? Balance.WaveReward(Wave.Number) : 0;
        _events.Add(new WaveEnded(Wave.Number, reward));
        foreach (var p in _players)
        {
            if (IsAttacker(p)) { Withdraw(p); continue; }
            if (reward > 0) AddCoins(p, reward);
            if (p.Alive)
            {
                p.Hp = Math.Min(p.MaxHp, p.Hp + p.MaxHp * Balance.WaveHeal);
                p.WallHp = Math.Min(p.MaxWallHp, p.WallHp + p.MaxWallHp * Balance.WaveHeal);
            }
            else p.RespawnTimer = Math.Min(p.RespawnTimer, Balance.RespawnDelay); // the fallen come back for the next wave
        }
        Wave = Wave with { Break = Balance.WaveBreakTime, Left = 0 };
        if (Wave.Number >= Balance.WaveCount) EndMatch();
    }

    private void Withdraw(PlayerState attacker)
    {
        attacker.Alive = false;
        _bots.Remove(attacker.Id);
        _revealed.RemoveWhere(r => r.target == attacker.Id);
    }

    /// <summary>A defender fell: spend a spare castle, or stay out until the wave is over.</summary>
    private void LoseLife(PlayerState p)
    {
        if (Wave.Lives > 0) Wave = Wave with { Lives = Wave.Lives - 1 };
        else p.RespawnTimer = double.PositiveInfinity;
        if (_players.All(x => IsAttacker(x) || (!x.Alive && double.IsPositiveInfinity(x.RespawnTimer)))) EndMatch();
    }

    private bool Intercept(ActiveShell shell)
    {
        int shooter = shell.Shot.ShooterId;
        foreach (var target in _players)
        {
            if (!target.Alive || target.AirDefense == 0 || AreAllies(target.Id, shooter)) continue;
            double distance = Vec3.HorizontalDistance(shell.PredictedImpact, SpotOf(target).Position);
            if (DamageModel.At(distance, shell.Stats.Damage, shell.Stats.BlastRadius) <= 0) continue;
            if (_defenseRng.NextDouble() >= Balance.AirDefenseChance[target.AirDefense]) continue;
            _events.Add(new ShellIntercepted(shell.Shot.ShotId, shell.ShellIndex, shooter, target.Id, shell.Sim.Position));
            return true;
        }
        return false;
    }

    private void Detonate(ActiveShell s)
    {
        var at = s.Sim.Position;
        var attacker = _players[s.Shot.ShooterId];
        _events.Add(new ShellImpact(s.Shot.ShotId, s.ShellIndex, attacker.Id, s.Shot.Weapon, at, s.Stats.BlastRadius));

        foreach (var target in _players)
        {
            if (!target.Alive || AreAllies(target.Id, attacker.Id)) continue; // no friendly fire
            var basePos = SpotOf(target).Position;
            double raw = DamageModel.At(Vec3.HorizontalDistance(at, basePos), s.Stats.Damage, s.Stats.BlastRadius);
            if (raw <= 0) continue;
            if (target.InCover) raw *= Balance.CoverDamage;
            bool working = ActivityOf(target.Id) is BuilderActivity.Repairing or BuilderActivity.Building;
            var hit = CastleDamage.Resolve(at.X - basePos.X, at.Z - basePos.Z, raw, s.Stats.BlastRadius,
                target.WallHp, target.Hp, target.Crew > 0 && !target.InCover, target.Builders > 0, working);
            double dmg = hit.Total;
            target.Hp -= hit.KeepDamage;
            target.WallHp -= hit.WallDamage;
            target.LastDamagedAt = Time;
            Reveal(attacker, target);
            attacker.DamageDealt += dmg;
            _events.Add(new BaseDamaged(target.Id, attacker.Id, dmg, target.Hp, target.WallHp));
            AddCoins(attacker, Balance.CoinsPerDamage * dmg);

            if (hit.CrewKilled || hit.BuilderKilled)
            {
                int crew = hit.CrewKilled ? 1 : 0, builders = hit.BuilderKilled ? 1 : 0;
                target.Crew -= crew;
                target.Builders -= builders;
                _events.Add(new MenKilled(target.Id, attacker.Id, crew, builders, target.Crew, target.Builders));
                AddCoins(attacker, Balance.CoinsPerManKilled * (crew + builders));
            }

            if (target.Guards > 0 && !target.InCover
                && Math.Abs(Math.Max(Math.Abs(at.X - basePos.X), Math.Abs(at.Z - basePos.Z)) - Balance.WallHalf) < Balance.CasualtyRadius(s.Stats.BlastRadius))
                KillGuard(target, attacker);

            if (target.Hp <= 1e-9) Destroy(target, attacker);
            else if (hit.KeepDamage >= Balance.FireMinHit && target.Fire <= 0 && _fireRng.NextDouble() < Balance.FireChance)
            {
                target.Fire = 1;
                _events.Add(new FireStarted(target.Id));
            }
        }
        ShellSquads(s, new Vec2(at.X, at.Z), attacker);
        if (s.ShellIndex == 0) Spot(attacker, s.Shot, at);
    }

    private void Reveal(PlayerState observer, PlayerState target)
    {
        if (_revealed.Add((observer.Id, target.Id)))
            _events.Add(new BaseRevealed(observer.Id, target.Id, target.SpotIndex, SpotOf(target).Position));
    }

    /// <summary>Correction for the spotter: the nearest enemy base seen from the splash, along the line of fire.</summary>
    private void Spot(PlayerState attacker, ShotFired shot, Vec3 at)
    {
        var near = _players.Where(p => p.Alive && !AreAllies(p.Id, attacker.Id))
            .MinBy(p => Vec3.HorizontalDistance(SpotOf(p).Position, at));
        if (near == null || Vec3.HorizontalDistance(SpotOf(near).Position, at) > Balance.SpotRadius) return;
        var to = SpotOf(near).Position;
        double dx = to.X - at.X, dz = to.Z - at.Z, sin = Math.Sin(shot.Azimuth), cos = Math.Cos(shot.Azimuth);
        _events.Add(new SpotReport(attacker.Id, near.Id, Round(dx * sin - dz * cos), Round(dx * cos + dz * sin)));
        static double Round(double d) => Math.Round(d / Balance.SpotStep) * Balance.SpotStep;
    }

    private static void ClearTroubles(PlayerState p)
    {
        p.InCover = false;
        p.Fire = 0;
        p.MoveTimer = 0;
        p.LoadStage = 0;
        p.RestockTimer = 0;
        p.Carrying = false;
        for (int i = 0; i < p.Ammo.Length; i++) p.Ammo[i] = Balance.Weapons[i].Rounds; // the next base is fully stocked
    }

    private void Destroy(PlayerState target, PlayerState attacker)
    {
        target.Hp = 0;
        target.WallHp = 0;
        target.Alive = false;
        target.Deaths++;
        target.RespawnTimer = Balance.RespawnDelay;
        target.Order = null; // the old aim means nothing from a new spot
        target.AirDefense = Math.Max(0, target.AirDefense - Balance.AirDefenseLoss);
        target.FortLevel = Math.Max(0, target.FortLevel - Balance.FortLevelsLostOnDestroy);
        target.BuildingLevel = 0; // unfinished work is lost with the base
        target.BuildProgress = 0;
        ClearTroubles(target);
        AddCoins(target, -target.Coins * Balance.DeathCoinPenalty);
        attacker.Kills++;
        AddCoins(attacker, Balance.KillBonus);
        _revealed.RemoveWhere(r => r.target == target.Id);
        _events.Add(new BaseDestroyed(target.Id, attacker.Id));
        if (Mode == GameMode.Waves) { if (!IsAttacker(target)) LoseLife(target); }
        else if (SideKills(attacker.Id) >= Balance.KillsToWin) EndMatch();
    }

    private void Respawn(PlayerState p)
    {
        p.SpotIndex = FreeSpot(p);
        PlaceBase(p);
        _events.Add(new PlayerRespawned(p.Id, p.SpotIndex));
    }

    private int FreeSpot(PlayerState p)
    {
        var occupied = _players.Where(o => o.Id != p.Id).Select(o => o.SpotIndex).ToHashSet();
        // Prefer a spot different from the one just lost when possible.
        var free = Enumerable.Range(0, Map.Spots.Count)
            .Where(i => !occupied.Contains(i) && i != p.SpotIndex).ToList();
        if (free.Count == 0) free.Add(p.SpotIndex);
        return free[_rng.NextInt(free.Count)];
    }

    private void PlaceBase(PlayerState p)
    {
        Settle(p);
        p.Hp = p.MaxHp;
        p.WallHp = p.MaxWallHp;
        p.Guards = Balance.GuardCount;
        p.LastDamagedAt = double.NegativeInfinity;
        p.Alive = true;
        p.ReloadTimer = 0;
        p.RespawnTimer = 0;
        ClearTroubles(p);
    }

    private void EndMatch()
    {
        if (IsOver) return;
        IsOver = true;
        bool held = _players.Any(p => !IsAttacker(p) && (p.Alive || double.IsFinite(p.RespawnTimer)));
        WinnerId = _players.Where(p => Mode == GameMode.Battle || IsAttacker(p) != held).OrderByDescending(p => SideKills(p.Id)).ThenByDescending(p => SideDamage(p.Id))
            .ThenByDescending(p => p.Kills).ThenByDescending(p => p.DamageDealt).First().Id;
        _events.Add(new MatchEnded(WinnerId));
    }

    private void AddCoins(PlayerState p, double delta)
    {
        p.Coins = Math.Max(0, p.Coins + delta);
        _events.Add(new CoinsChanged(p.Id, p.Coins, delta));
    }

    private static double Normalize(double a)
    {
        a %= 2 * Math.PI;
        return a < 0 ? a + 2 * Math.PI : a;
    }

    /// <summary>Test/debug helper.</summary>
    internal void SetCoins(int playerId, double coins) => _players[playerId].Coins = coins;
}
