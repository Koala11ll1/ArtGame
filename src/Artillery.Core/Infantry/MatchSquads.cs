namespace Artillery.Core;

/// <summary>Infantry rules of the match: hiring, marching, looking for the castle, the assault and the sentries.</summary>
public sealed partial class MatchState
{
    private readonly List<Squad> _squads = new();
    private int _nextSquadId = 1;

    /// <summary>On a replica only those the server lets this client see.</summary>
    public IReadOnlyList<Squad> Squads => _squads;

    /// <summary>Own and allied squads, and enemy ones close to this player's castle.</summary>
    public IEnumerable<Squad> VisibleSquads(int playerId) =>
        _squads.Where(q => IsReplica || AreAllies(q.OwnerId, playerId) || IsNear(q, _players[playerId], Balance.InfantryVisibleRange));

    private bool IsNear(Squad q, PlayerState p, double range) => p.Alive && (q.Position - CastleOf(p)).Length < range;

    private Vec2 CastleOf(PlayerState p)
    {
        var at = SpotOf(p).Position;
        return new Vec2(at.X, at.Z);
    }

    /// <summary>The living enemy whose castle stands in this circle.</summary>
    public PlayerState? EnemyAt(int playerId, int spotIndex) =>
        _players.FirstOrDefault(p => p.Alive && p.SpotIndex == spotIndex && !AreAllies(p.Id, playerId));

    // ───────────── Intents ─────────────

    public HireResult HireSquad(int playerId, SquadKind kind, int spotIndex)
    {
        var p = _players[playerId];
        if (IsOver || !p.Alive || p.MoveTimer > 0) return HireResult.Busy;
        if (_squads.Count(q => q.OwnerId == playerId) >= Balance.SquadLimit) return HireResult.Limit;
        if (EnemyAt(playerId, spotIndex) == null) return HireResult.NoTarget;
        var def = Balance.Squad(kind);
        if (p.Coins < def.Price) return HireResult.NotEnoughCoins;
        if (Queue(new HireSquadIntent(kind, spotIndex))) return HireResult.Ok;
        AddCoins(p, -def.Price);

        // Never closer to home than the edge of the circle: starting at the gate would give the castle away.
        var q = new Squad(_nextSquadId++, playerId, kind, spotIndex);
        var home = Map.Spots[p.SpotIndex].CircleCenter;
        q.Path = Map.Paths.Between(p.SpotIndex, spotIndex);
        while (q.PathAt < q.Path.Count - 1 && (q.Path[q.PathAt] - home).Length < Balance.CircleRadius) q.PathAt++;
        q.Lead = q.Path[q.PathAt];
        q.Facing = Direction(q.Lead - home, q.Facing);
        for (int i = 0; i < q.Men.Count; i++) q.Men[i].Position = q.PlaceOf(i);
        _squads.Add(q);
        return HireResult.Ok;
    }

    public void RecallSquad(int playerId, int squadId)
    {
        var q = _squads.FirstOrDefault(x => x.Id == squadId && x.OwnerId == playerId);
        if (q == null || q.State == SquadState.Retreating || Queue(new RecallSquadIntent(squadId))) return;
        GoHome(q);
    }

    private void ApplySquads(SquadSnapshot[] seen)
    {
        _squads.RemoveAll(q => seen.All(s => s.Id != q.Id));
        foreach (var s in seen)
        {
            var q = _squads.FirstOrDefault(x => x.Id == s.Id);
            if (q == null) _squads.Add(q = new Squad(s.Id, s.OwnerId, s.Kind, s.SpotIndex));
            q.Apply(s);
        }
    }

    // ───────────── Simulation ─────────────

    private void SquadTick(double dt)
    {
        foreach (var p in _players) GuardTick(p, dt);
        for (int i = _squads.Count - 1; i >= 0; i--)
        {
            var q = _squads[i];
            if (q.MenLeft == 0 || !Orders(q, dt)) _squads.RemoveAt(i);
            else
            {
                Walk(q, dt);
                foreach (var p in _players)
                    if (!AreAllies(p.Id, q.OwnerId) && IsNear(q, p, Balance.InfantryVisibleRange) && q.SeenBy.Add(p.Id))
                        _events.Add(new SquadSpotted(p.Id, q.Id, q.OwnerId));
            }
        }
    }

    /// <summary>What the squad does this tick; false when it is home and dismissed.</summary>
    private bool Orders(Squad q, double dt)
    {
        q.Velocity = new Vec2(0, 0);
        if (q.State == SquadState.Retreating) return !Follow(q, dt, Balance.CircleRadius);

        var target = EnemyAt(q.OwnerId, q.SpotIndex);
        if (target == null)
        {
            // Destroyed or moved away: on to the nearest enemy circle.
            var next = _players.Where(p => p.Alive && !AreAllies(p.Id, q.OwnerId))
                .MinBy(p => (Map.Spots[p.SpotIndex].CircleCenter - q.Lead).Length);
            // None right now (they are between castles, or between waves): wait here.
            if (next != null) March(q, next.SpotIndex, SquadState.Riding);
            return true;
        }

        switch (q.State)
        {
            case SquadState.Riding:
                if (Follow(q, dt, Balance.TruckStop)) q.State = SquadState.Marching;
                break;
            case SquadState.Marching:
                if (!Follow(q, dt, Balance.CircleRadius)) break;
                q.State = SquadState.Searching;
                q.SearchLeft = _squadRng.Range(Balance.SearchMin, Balance.SearchMax);
                break;
            case SquadState.Searching:
            {
                // Along the edge of the circle, looking in.
                var centre = Map.Spots[q.SpotIndex].CircleCenter;
                var from = q.Lead - centre;
                double angle = Math.Atan2(from.Z, from.X) + q.Def.Speed * 0.5 * dt / Balance.CircleRadius;
                MoveLead(q, centre + new Vec2(Math.Cos(angle), Math.Sin(angle)) * Balance.CircleRadius, dt);
                if ((q.SearchLeft -= dt) > 0) break;
                Reveal(_players[q.OwnerId], target);
                if (q.Def.WallDamage > 0) q.State = SquadState.Assaulting;
                else GoHome(q);
                break;
            }
            case SquadState.Assaulting:
                Assault(q, target, dt);
                break;
        }
        return true;
    }

    private void Assault(Squad q, PlayerState target, double dt)
    {
        var castle = CastleOf(target);
        var out_ = Direction(q.Lead - castle, new Vec2(1, 0));
        var stand = castle + out_ * (Balance.WallHalf + Balance.AssaultDistance);
        var way = stand - q.Lead;
        double step = q.Def.Speed * dt;
        if (way.Length > step)
        {
            MoveLead(q, q.Lead + way * (step / way.Length), dt);
            return;
        }
        q.Lead = stand;
        q.Facing = out_ * -1;

        var owner = _players[q.OwnerId];
        int men = q.MenLeft;
        if (!target.InCover)
        {
            if (target.Guards > 0 && _squadRng.NextDouble() < Balance.ManVsGuard * men * dt) KillGuard(target, owner);
            if (target.Crew > 0 && _squadRng.NextDouble() < Balance.SquadVsCrew * dt)
            {
                target.Crew--;
                _events.Add(new MenKilled(target.Id, owner.Id, 1, 0, target.Crew, target.Builders));
                AddCoins(owner, Balance.CoinsPerManKilled);
            }
        }
        if ((q.VolleyLeft -= dt) > 0) return;
        q.VolleyLeft = Balance.VolleyTime;
        double raw = q.Def.WallDamage * Balance.VolleyTime * men / q.Def.Men * (target.InCover ? Balance.CoverDamage : 1);
        var hit = CastleDamage.Resolve(q.Lead.X - castle.X, q.Lead.Z - castle.Z, raw, 0, target.WallHp, target.Hp, false, false, false);
        target.Hp -= hit.KeepDamage;
        target.WallHp -= hit.WallDamage;
        target.LastDamagedAt = Time;
        owner.DamageDealt += hit.Total;
        _events.Add(new SquadVolley(q.Id, target.Id, owner.Id, hit.Total, target.Hp, target.WallHp));
        AddCoins(owner, Balance.CoinsPerDamage * hit.Total);
        if (target.Hp <= 1e-9) Destroy(target, owner);
    }

    private void March(Squad q, int spot, SquadState state)
    {
        q.State = state;
        q.SpotIndex = spot;
        q.Path = Map.Paths.Find(q.Lead, spot);
        q.PathAt = 0;
    }

    private void GoHome(Squad q) => March(q, _players[q.OwnerId].SpotIndex, SquadState.Retreating);

    /// <summary>Along the path until this close to its end; true once there.</summary>
    private bool Follow(Squad q, double dt, double stopAt)
    {
        double left = q.Speed * dt;
        var at = q.Lead;
        while (left > 0 && q.PathAt < q.Path.Count)
        {
            var d = q.Path[q.PathAt] - at;
            double len = d.Length;
            if (len > left) { at += d * (left / len); left = 0; }
            else { at = q.Path[q.PathAt++]; left -= len; }
        }
        MoveLead(q, at, dt);
        return q.PathAt >= q.Path.Count || (q.Path[^1] - at).Length <= stopAt;
    }

    private static void MoveLead(Squad q, Vec2 to, double dt)
    {
        var step = to - q.Lead;
        q.Lead = to;
        if (step.Length < 1e-9) return;
        q.Velocity = step * (1 / dt);
        // Turn within about half a second, or the files would jump at every bend.
        var dir = Direction(step, q.Facing);
        q.Facing = Direction(q.Facing + dir * Math.Min(1, dt * 4), dir);
    }

    private static void Walk(Squad q, double dt)
    {
        double step = q.Speed * 1.4 * dt;
        for (int i = 0; i < q.Men.Count; i++)
        {
            var m = q.Men[i];
            if (!m.Alive) continue;
            var d = q.PlaceOf(i) - m.Position;
            m.Position += d.Length <= step ? d : d * (step / d.Length);
        }
    }

    private static Vec2 Direction(Vec2 v, Vec2 fallback) => v.Length > 1e-9 ? v * (1 / v.Length) : fallback;

    // ───────────── Losses ─────────────

    /// <summary>The sentries shoot at the nearest enemy squad; builders put up new ones in quiet moments.</summary>
    private void GuardTick(PlayerState p, double dt)
    {
        if (!p.Alive) return;
        if (p.Guards < Balance.GuardCount && p.Builders > 0 && ActivityOf(p.Id) != BuilderActivity.Sheltering)
        {
            p.GuardTimer += dt;
            if (p.GuardTimer >= Balance.GuardReturnTime) { p.GuardTimer = 0; p.Guards++; }
        }
        if (_squads.Count == 0 || p.Guards == 0 || p.InCover || p.MoveTimer > 0) return;
        var castle = CastleOf(p);
        var q = _squads.Where(x => x.MenLeft > 0 && !AreAllies(x.OwnerId, p.Id)).MinBy(x => (x.Position - castle).Length);
        if (q == null) return;
        double d = (q.Position - castle).Length;
        if (d > Balance.GuardRange) return;
        double chance = Balance.GuardHitChance * (1 - 0.5 * d / Balance.GuardRange) * q.Def.Exposure * dt;
        for (int g = 0; g < p.Guards; g++)
        {
            if (_squadRng.NextDouble() >= chance) continue;
            // All at the same man, the one already hurt
            var man = q.Men.Where(m => m.Alive).MinBy(m => m.Hp);
            if (man == null) return;
            Wound(q, [(man, Balance.GuardDamage)], p, byGuards: true);
        }
    }

    private void KillGuard(PlayerState target, PlayerState attacker)
    {
        target.Guards--;
        target.GuardTimer = 0;
        _events.Add(new GuardKilled(target.Id, attacker.Id, target.Guards));
        AddCoins(attacker, Balance.CoinsPerGuardKilled);
    }

    private void ShellSquads(ActiveShell s, Vec2 at, PlayerState attacker)
    {
        double blast = s.Stats.BlastRadius;
        foreach (var q in _squads)
        {
            if (AreAllies(q.OwnerId, attacker.Id)) continue; // no friendly fire
            var hits = q.Men.Where(m => m.Alive).Select(m => (m, Balance.ShellVsMen * s.Stats.Damage * (1 - (m.Position - at).Length / blast)))
                .Where(h => h.Item2 > 0).ToList();
            if (hits.Count > 0) Wound(q, hits, attacker, byGuards: false);
        }
    }

    private void Wound(Squad q, List<(SquadSoldier man, double damage)> hits, PlayerState attacker, bool byGuards)
    {
        int before = q.MenLeft;
        foreach (var (man, damage) in hits) man.Hp = Math.Max(0, man.Hp - damage);
        int left = q.MenLeft;
        if (left == before) return;
        _events.Add(new SquadHurt(q.Id, q.OwnerId, attacker.Id, q.Kind, before - left, left, byGuards));
        if (left == 0) AddCoins(attacker, Balance.SquadBounty * q.Def.Price);
    }

    /// <summary>Test helper: a mortar shell of this player lands here.</summary>
    internal void DebugShell(int shooterId, Vec2 at)
    {
        var p = _players[shooterId];
        ShellSquads(new ActiveShell
        {
            Shot = null!, ShellIndex = 0, Sim = null!, Stats = p.Stats, PredictedImpact = default, FlightTime = 0,
        }, at, p);
    }
}
