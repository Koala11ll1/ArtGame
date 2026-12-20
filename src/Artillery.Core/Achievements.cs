namespace Artillery.Core;

/// <param name="Id">Also the localization key of the name and of how to get it.</param>
/// <param name="Goal">How much of whatever it counts.</param>
public sealed record Achievement(string Id, double Goal);

/// <summary>
/// Turns match events into achievement progress for one player. One instance per match;
/// <see cref="Progress"/> lives on across matches (the client stores it). Purely personal: no effect on the rules.
/// </summary>
public sealed class Achievements
{
    public const double LongShot = 1800;

    public static readonly IReadOnlyList<Achievement> All = new Achievement[]
    {
        new("first_shot", 1), new("first_hit", 1), new("first_kill", 1), new("kills_10", 10), new("kills_50", 50),
        new("damage_5000", 5000), new("shots_100", 100), new("long_shot", 1), new("howitzer", 1), new("rockets", 1),
        new("drill", 1), new("casualties_10", 10), new("fortress", 1), new("rich", 2000),
        new("win", 1), new("wins_10", 10), new("unbroken", 1), new("wave_4", 4), new("wave_8", 8),
    };

    /// <summary>Id → progress so far.</summary>
    public readonly Dictionary<string, double> Progress;
    private double _lastImpactDistance;
    private bool _lost;

    public Achievements(Dictionary<string, double>? progress = null) => Progress = progress ?? new();

    public double Of(string id) => Progress.GetValueOrDefault(id);
    public bool Has(Achievement a) => Of(a.Id) >= a.Goal;

    /// <returns>What this event unlocked, usually nothing.</returns>
    public IReadOnlyList<Achievement> Feed(GameEvent e, MatchState m, int me)
    {
        var had = All.Where(Has).ToHashSet();
        switch (e)
        {
            case ShotFired s when s.ShooterId == me:
                Add("first_shot"); Add("shots_100");
                if (s.Weapon == WeaponId.Howitzer152) Add("howitzer");
                if (s.Weapon == WeaponId.RocketLauncher) Add("rockets");
                break;
            case ShellImpact hit when hit.ShooterId == me:
                _lastImpactDistance = Vec3.HorizontalDistance(hit.Position, m.SpotOf(m.Player(me)).Position);
                break;
            case BaseDamaged d when d.AttackerId == me && d.TargetId != me:
                Add("first_hit"); Add("damage_5000", d.Damage);
                if (_lastImpactDistance >= LongShot) Add("long_shot");
                break;
            case MenKilled k when k.AttackerId == me && k.TargetId != me:
                Add("casualties_10", k.CrewKilled + k.BuildersKilled);
                break;
            case BaseDestroyed d:
                if (d.TargetId == me) _lost = true;
                else if (d.AttackerId == me) { Add("first_kill"); Add("kills_10"); Add("kills_50"); }
                break;
            case LoadStepped l when l.PlayerId == me && l.Stage == 3:
                Add("drill");
                break;
            case FortificationCompleted f when f.PlayerId == me && f.Level >= 3:
                Add("fortress");
                break;
            case CoinsChanged c when c.PlayerId == me:
                Reach("rich", c.Coins);
                break;
            case WaveEnded w when w.Reward > 0:
                Reach("wave_4", w.Wave); Reach("wave_8", w.Wave);
                break;
            case MatchEnded end when end.WinnerId >= 0 && m.AreAllies(end.WinnerId, me):
                Add("win"); Add("wins_10");
                if (!_lost) Add("unbroken");
                break;
        }
        return All.Where(a => Has(a) && !had.Contains(a)).ToList();
    }

    private void Add(string id, double amount = 1) => Progress[id] = Of(id) + amount;
    private void Reach(string id, double value) => Progress[id] = Math.Max(Of(id), value);
}
