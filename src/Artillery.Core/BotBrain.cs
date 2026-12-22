namespace Artillery.Core;

/// <summary>Bot difficulty, from barely hitting anything to the prototype's sharp shooters.</summary>
public enum BotSkill : byte { Recruit, Easy, Normal, Hard, Veteran }

public sealed record BotSkillStats(double ErrorDecay, double Scatter, double WindMin, double WindMax, double Forget, double Slack, double Infantry);

/// <summary>
/// Server-side bot, like the prototype: the first shot lands somewhere inside the target's circle, each next shot
/// shrinks the error and the bot compensates for part of the wind drift. How fast and how well depends on its
/// <see cref="BotSkill"/> (<see cref="Balance.BotSkills"/>).
/// </summary>
public sealed class BotBrain
{
    private readonly int _playerId;
    private readonly Rng _rng;
    private readonly BotSkillStats _skill;
    private readonly double _windSkill;
    private int _targetId = -1;
    private int _targetSpot = -1;
    private Vec2 _error;
    private double _think, _nextSquad;
    private bool _wantsSquad;

    public BotSkill Skill { get; }

    public BotBrain(int playerId, ulong seed, BotSkill skill = BotSkill.Normal)
    {
        _playerId = playerId;
        _rng = new Rng(seed);
        Skill = skill;
        _skill = Balance.BotSkills[skill];
        _windSkill = _rng.Range(_skill.WindMin, _skill.WindMax);
        _think = _rng.Range(1.5, 4.0);
    }

    public int TargetId => _targetId;

    public void Tick(MatchState match, double dt)
    {
        var me = match.Player(_playerId);
        if (!me.Alive) { _targetId = -1; return; }

        _think -= dt;
        if (_think > 0 || !me.CanFire) return;
        _think = _rng.Range(Balance.BotThinkMin, Balance.BotThinkMax) + _rng.Range(0, _skill.Slack);

        if (!match.IsAttacker(me)) Shop(match, me);

        var stats = me.Stats;
        var mySpot = match.SpotOf(me);
        var my2 = new Vec2(mySpot.Position.X, mySpot.Position.Z);

        if (ShootAtSquad(match, stats, my2)) return;

        if (!ValidTarget(match, me, stats))
            PickTarget(match, me, stats, my2);
        if (_targetId < 0) return;

        var target = match.Player(_targetId);
        var tp = match.SpotOf(target).Position;
        double ranging = Math.Max(0, 1 - match.Time / Balance.BotRangingTime);
        var aim = new Vec2(tp.X, tp.Z) + _error + _rng.InDisk(Balance.BotRangingError * ranging);

        if (Shoot(match, stats, my2, aim))
        {
            double decay = Math.Min(0.97, _skill.ErrorDecay * _rng.Range(0.85, 1.15));
            _error = _error * decay + _rng.InDisk(_skill.Scatter);
            // Weak bots lose track of their corrections now and then.
            if (_rng.NextDouble() < _skill.Forget) _error = _rng.InDisk(Balance.BotFirstShotError * 0.7);
        }
    }

    private bool Shoot(MatchState match, WeaponStats stats, Vec2 from, Vec2 aim)
    {
        // Wind compensation: aim against the expected drift.
        aim -= Ballistics.WindDrift((aim - from).Length, stats.LaunchSpeed, match.CurrentWind) * _windSkill;
        double dist = Math.Clamp((aim - from).Length, Balance.MinFireDistance, stats.Range);
        return match.Fire(_playerId, Ballistics.AzimuthTo(from, aim), dist) == FireResult.Ok;
    }

    /// <summary>A squad on its way here comes first: aim where it will be when the shell lands.</summary>
    private bool ShootAtSquad(MatchState match, WeaponStats stats, Vec2 from)
    {
        var squad = match.VisibleSquads(_playerId).Where(q => !match.AreAllies(q.OwnerId, _playerId) && q.State != SquadState.Retreating)
            .MinBy(q => (q.Position - from).Length);
        if (squad == null) return false;
        double pitch = Ballistics.PitchFor((squad.Position - from).Length, stats.LaunchSpeed);
        double flight = 2 * stats.LaunchSpeed * Math.Sin(pitch) / Balance.Gravity;
        var aim = squad.Position + squad.Velocity * flight;
        // Too close for the gun: that one is up to the sentries.
        if ((aim - from).Length < Balance.MinFireDistance) return false;
        return Shoot(match, stats, from, aim + _rng.InDisk(Balance.BotSquadError + _skill.Scatter));
    }

    private bool ValidTarget(MatchState match, PlayerState me, WeaponStats stats)
    {
        if (_targetId < 0) return false;
        var t = match.Player(_targetId);
        if (!t.Alive || t.SpotIndex != _targetSpot) return false;
        return InRange(match, me, t, stats);
    }

    private static bool InRange(MatchState match, PlayerState me, PlayerState t, WeaponStats stats) =>
        Vec3.HorizontalDistance(match.SpotOf(me).Position, match.SpotOf(t).Position) <= stats.Range - 20;

    private void PickTarget(MatchState match, PlayerState me, WeaponStats stats, Vec2 my2)
    {
        var candidates = match.Players
            .Where(p => !match.AreAllies(p.Id, me.Id) && p.Alive && InRange(match, me, p, stats))
            .ToList();
        if (candidates.Count == 0) { _targetId = -1; return; }

        // Prefer weakened bases, otherwise random.
        var t = _rng.NextDouble() < 0.4
            ? candidates.OrderBy(p => p.Hp).First()
            : candidates[_rng.NextInt(candidates.Count)];
        _targetId = t.Id;
        _targetSpot = t.SpotIndex;
        _error = match.IsRevealed(me.Id, t.Id)
            ? _rng.InDisk(20)
            : _rng.InDisk(Balance.BotFirstShotError);
    }

    private void Shop(MatchState match, PlayerState me)
    {
        // One goal at a time, saving up for it: guns up to the howitzer, a builder and walls, rockets, then upgrades.
        // No crew: a bot fires as soon as it has reloaded, so gunners would never get a turn.
        if (Wants(WeaponId.Mortar120) || Wants(WeaponId.Howitzer152)) return;
        if (HireSquad(match, me)) return;
        if (me.Builders == 0) { match.BuyBuilder(me.Id); return; }
        if (me.FortLevel == 0 && !me.IsBuilding) { match.StartFortification(me.Id); return; }
        if (me.AirDefense == 0) { match.BuyAirDefense(me.Id); return; }
        if (Wants(WeaponId.RocketLauncher)) return;
        if (me.AirDefense < Balance.MaxAirDefense && me.Upgrades.Sum() >= me.AirDefense)
        {
            match.BuyAirDefense(me.Id);
            return;
        }
        match.BuyUpgrade(me.Id, (UpgradeKind)_rng.NextInt(4));

        bool Wants(WeaponId id)
        {
            if (me.OwnedWeapons.Contains(id)) return false;
            match.BuyWeapon(me.Id, id);
            return true;
        }
    }

    /// <summary>Saves up for a squad (true: buy nothing else) as often as the skill says, and sends it to the nearest whole
    /// castle: a battered one falls to the guns before the men get there.</summary>
    private bool HireSquad(MatchState match, PlayerState me)
    {
        if (match.Time < _nextSquad || match.Squads.Any(q => q.OwnerId == me.Id)) return false;
        if (!_wantsSquad)
        {
            _wantsSquad = _rng.NextDouble() < _skill.Infantry;
            if (!_wantsSquad) { _nextSquad = match.Time + Balance.BotSquadPause; return false; }
        }
        if (me.Coins < Balance.Squad(SquadKind.Assault).Price) return true;
        var here = match.Map.Spots[me.SpotIndex].CircleCenter;
        var target = match.Players.Where(p => p.Alive && !match.AreAllies(p.Id, me.Id))
            .MinBy(p => (match.Map.Spots[p.SpotIndex].CircleCenter - here).Length * (2 - (p.Hp + p.WallHp) / (p.MaxHp + p.MaxWallHp)));
        if (target == null || match.HireSquad(me.Id, SquadKind.Assault, target.SpotIndex) != HireResult.Ok) return false;
        _wantsSquad = false;
        _nextSquad = match.Time + Balance.BotSquadPause;
        return true;
    }
}
