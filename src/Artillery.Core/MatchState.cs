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
    /// <summary>Seconds until this shell of a salvo leaves the barrel.</summary>
    public double Delay { get; internal set; }
    public bool Launched => Delay <= 0;
}

/// <summary>
/// Authoritative match: players, bases, coins, reloads, shells, deaths and respawns.
/// Advance it with <see cref="Tick"/> using a fixed step; read and clear <see cref="Events"/> afterwards.
/// </summary>
public sealed class MatchState
{
    private readonly List<PlayerState> _players = new();
    private readonly List<ActiveShell> _shells = new();
    private readonly List<GameEvent> _events = new();
    private readonly List<Intent> _outbox = new();
    private readonly Dictionary<int, BotBrain> _bots = new();
    private readonly HashSet<(int observer, int target)> _revealed = new();
    private readonly Rng _rng;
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

    public MatchState(ulong seed, IReadOnlyList<PlayerSlot> slots, MapStyle style = default, BotSkill botSkill = BotSkill.Normal)
        : this(GameMap.Generate(seed, style), slots, botSkill) { }

    /// <summary>Difficulty of every bot in this match (also of bots that stand in for players who left).</summary>
    public BotSkill BotSkill { get; }

    public MatchState(GameMap map, IReadOnlyList<PlayerSlot> slots, BotSkill botSkill = BotSkill.Normal)
    {
        BotSkill = botSkill;
        if (slots.Count > Balance.MaxPlayers)
            throw new ArgumentException($"At most {Balance.MaxPlayers} players");
        Map = map;
        _rng = new Rng(Rng.Hash(map.Seed, 0x5E4E4));

        // Random distinct spots
        var free = Enumerable.Range(0, map.Spots.Count).ToList();
        for (int i = 0; i < slots.Count; i++)
        {
            int k = _rng.NextInt(free.Count);
            var p = new PlayerState(i, slots[i].Name, slots[i].IsBot, slots[i].Team, slots[i].Look) { SpotIndex = free[k] };
            free.RemoveAt(k);
            _players.Add(p);
            if (p.IsBot) _bots[p.Id] = new BotBrain(p.Id, Rng.Hash(map.Seed, (ulong)(1000 + i)), botSkill);
        }
    }

    /// <summary>Client copy of a networked match, see <see cref="IsReplica"/>.</summary>
    public static MatchState Replica(ulong seed, IReadOnlyList<PlayerSlot> slots, MapStyle style = default) =>
        new(GameMap.Generate(seed, style), slots, replica: true);

    private MatchState(GameMap map, IReadOnlyList<PlayerSlot> slots, bool replica) : this(map, slots)
    {
        IsReplica = replica;
        if (replica) _bots.Clear();
    }

    public PlayerState Player(int id) => _players[id];
    public Spot SpotOf(PlayerState p) => Map.Spots[p.SpotIndex];
    public Vec3 MuzzleOf(PlayerState p) => SpotOf(p).Position + new Vec3(0, Balance.MuzzleHeight, 0);
    public Vec3 MuzzleOfSpot(int spotIndex) => Map.Spots[spotIndex].Position + new Vec3(0, Balance.MuzzleHeight, 0);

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
            _rng.NextULong(), stats.ShellCount, stats.SpreadDeg, stats.SalvoInterval, byCrew);

        var origin = MuzzleOf(p);
        for (int i = 0; i < shot.ShellCount; i++)
        {
            var probe = ShotSpread.CreateShell(shot, origin, i);
            while (!probe.Step(Map.Terrain)) { }
            _shells.Add(new ActiveShell
            {
                Shot = shot,
                ShellIndex = i,
                PredictedImpact = probe.Position,
                Sim = ShotSpread.CreateShell(shot, origin, i),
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

    public BuilderActivity ActivityOf(int playerId)
    {
        var p = _players[playerId];
        if (p.Builders <= 0 || !p.Alive) return BuilderActivity.None;
        if (Time - p.LastDamagedAt < Balance.BuilderShelterTime) return BuilderActivity.Sheltering;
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
        BuyBuilderIntent => BuyBuilder(playerId),
        StartFortificationIntent => StartFortification(playerId),
        SetCrewHoldIntent h => Hold(playerId, h.Hold),
        _ => ShopResult.UnknownItem,
    };

    private ShopResult Hold(int playerId, bool hold)
    {
        SetCrewHold(playerId, hold);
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
    public MatchSnapshot TakeSnapshot(int viewerId) => new(Time, _players
        .Select(p => p.Id == viewerId ? PlayerSnapshot.Of(p) : PlayerSnapshot.Of(p).ForOthers()).ToArray());

    /// <summary>Replica: takes the server's view of every player.</summary>
    public void ApplySnapshot(MatchSnapshot s)
    {
        // Small clock differences are latency; only jump on a real gap.
        if (Math.Abs(s.Time - Time) > 0.5) Time = s.Time;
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
                var stats = WeaponStats.Compute(shot.Weapon, p.Upgrades);
                p.ReloadTimer = stats.Reload;
                p.ReadyTime = 0;
                var origin = MuzzleOfSpot(shot.SpotIndex);
                for (int i = 0; i < shot.ShellCount; i++)
                {
                    var sim = ShotSpread.CreateShell(shot, origin, i);
                    var probe = ShotSpread.CreateShell(shot, origin, i);
                    while (!probe.Step(Map.Terrain)) { }
                    _shells.Add(new ActiveShell
                    {
                        Shot = shot, ShellIndex = i, Sim = sim, Stats = stats, PredictedImpact = probe.Position,
                        Delay = i * shot.SalvoInterval,
                    });
                }
                break;
            }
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
            case BaseDestroyed d:
            {
                var t = _players[d.TargetId];
                t.Hp = 0;
                t.WallHp = 0;
                t.Alive = false;
                t.Deaths++;
                t.RespawnTimer = Balance.RespawnDelay;
                t.Order = null;
                t.FortLevel = Math.Max(0, t.FortLevel - Balance.FortLevelsLostOnDestroy);
                t.BuildingLevel = 0;
                t.BuildProgress = 0;
                _players[d.AttackerId].Kills++;
                _revealed.RemoveWhere(r => r.target == d.TargetId);
                break;
            }
            case BaseRevealed r:
                _players[r.TargetId].SpotIndex = r.SpotIndex;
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
                p.Hp = p.MaxHp;
                p.WallHp = p.MaxWallHp;
                p.Alive = true;
                p.LastDamagedAt = double.NegativeInfinity;
                p.ReloadTimer = 0;
                p.RespawnTimer = 0;
                break;
            }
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
                if (p.ReloadTimer > 0) p.ReloadTimer = Math.Max(0, p.ReloadTimer - dt);
                else p.ReadyTime += dt;
                if (p.IsBuilding && ActivityOf(p.Id) == BuilderActivity.Building)
                    p.BuildProgress = Math.Min(1, p.BuildProgress + p.Builders * dt / Balance.FortWork[p.BuildingLevel - 1]);
            }
            else p.RespawnTimer = Math.Max(0, p.RespawnTimer - dt);
        }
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
                if (p.ReloadTimer > 0) p.ReloadTimer = Math.Max(0, p.ReloadTimer - dt);
                else p.ReadyTime += dt;
                CrewTick(p);
                BuilderTick(p, dt);
            }
            else
            {
                p.RespawnTimer -= dt;
                if (p.RespawnTimer <= 0) Respawn(p);
            }
        }

        foreach (var bot in _bots.Values) bot.Tick(this, dt);

        for (int i = _shells.Count - 1; i >= 0; i--)
        {
            var s = _shells[i];
            if (s.Delay > 0)
            {
                s.Delay -= dt;
                continue;
            }
            if (s.Sim.Step(Map.Terrain))
            {
                _shells.RemoveAt(i);
                Detonate(s);
            }
        }

        if (Time >= Balance.MatchDuration) EndMatch();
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
            bool working = ActivityOf(target.Id) is BuilderActivity.Repairing or BuilderActivity.Building;
            var hit = CastleDamage.Resolve(at.X - basePos.X, at.Z - basePos.Z, raw, s.Stats.BlastRadius,
                target.WallHp, target.Hp, target.Crew > 0, target.Builders > 0, working);
            double dmg = hit.Total;
            target.Hp -= hit.KeepDamage;
            target.WallHp -= hit.WallDamage;
            target.LastDamagedAt = Time;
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

            if (_revealed.Add((attacker.Id, target.Id)))
                _events.Add(new BaseRevealed(attacker.Id, target.Id, target.SpotIndex, basePos));

            if (target.Hp <= 1e-9) Destroy(target, attacker);
        }
    }

    private void Destroy(PlayerState target, PlayerState attacker)
    {
        target.Hp = 0;
        target.WallHp = 0;
        target.Alive = false;
        target.Deaths++;
        target.RespawnTimer = Balance.RespawnDelay;
        target.Order = null; // the old aim means nothing from a new spot
        target.FortLevel = Math.Max(0, target.FortLevel - Balance.FortLevelsLostOnDestroy);
        target.BuildingLevel = 0; // unfinished work is lost with the base
        target.BuildProgress = 0;
        AddCoins(target, -target.Coins * Balance.DeathCoinPenalty);
        attacker.Kills++;
        AddCoins(attacker, Balance.KillBonus);
        _revealed.RemoveWhere(r => r.target == target.Id);
        _events.Add(new BaseDestroyed(target.Id, attacker.Id));
        if (SideKills(attacker.Id) >= Balance.KillsToWin) EndMatch();
    }

    private void Respawn(PlayerState p)
    {
        var occupied = _players.Where(o => o.Id != p.Id).Select(o => o.SpotIndex).ToHashSet();
        // Prefer a spot different from the one just lost when possible.
        var free = Enumerable.Range(0, Map.Spots.Count)
            .Where(i => !occupied.Contains(i) && i != p.SpotIndex).ToList();
        if (free.Count == 0) free.Add(p.SpotIndex);
        p.SpotIndex = free[_rng.NextInt(free.Count)];
        p.Hp = p.MaxHp;
        p.WallHp = p.MaxWallHp;
        p.LastDamagedAt = double.NegativeInfinity;
        p.Alive = true;
        p.ReloadTimer = 0;
        p.RespawnTimer = 0;
        _events.Add(new PlayerRespawned(p.Id, p.SpotIndex));
    }

    private void EndMatch()
    {
        if (IsOver) return;
        IsOver = true;
        WinnerId = _players.OrderByDescending(p => SideKills(p.Id)).ThenByDescending(p => SideDamage(p.Id))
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
