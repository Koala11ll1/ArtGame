using System.Collections.Generic;
using System.Linq;
using Artillery.Core;
using Godot;
using NightArtillery.Server;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

public partial class Hud : Control
{
    private VBoxContainer _unlocked = null!;
    private MatchHost _host = null!;
    private int _me;
    private AimController _aim = null!;
    private Camera3D _cam = null!;

    private Label _name = null!, _hpText = null!, _coins = null!, _weapon = null!, _reloadText = null!, _aimText = null!, _crewText = null!, _workText = null!, _wallText = null!;
    private ProgressBar _hp = null!, _wall = null!, _reload = null!;
    private Label _incoming = null!, _center = null!, _centerSub = null!, _hint = null!;
    private WindGauge _wind = null!;
    private VBoxContainer _feed = null!;
    private PanelContainer _scoreboard = null!;
    private GridContainer _scoreGrid = null!;
    private string _chatHint = "";
    private Label _teams = null!;
    private readonly List<(Label label, double until)> _feedItems = new();
    private double _incomingUntil;
    private double _now;
    private ClientSession? _online;
    private Label _alert = null!, _wave = null!, _posts = null!;
    private LoadBar _load = null!;
    /// <summary>What the player on foot can do here.</summary>
    public string Prompt = "";

    public static Hud Create(MatchHost host, int me, AimController aim, Camera3D cam, ClientSession? online = null)
    {
        var h = new Hud { _online = online, _host = host, _me = me, _aim = aim, _cam = cam, Name = "Hud" };
        h.SetAnchorsPreset(LayoutPreset.FullRect);
        h.MouseFilter = MouseFilterEnum.Ignore;
        h.Build();
        return h;
    }

    private void Build()
    {
        // Top-left: player panel
        var tl = new VBoxContainer { CustomMinimumSize = new Vector2(330, 0) };
        _name = UiStyle.Label("", 20, UiStyle.Accent);
        tl.AddChild(_name);
        var hpRow = new HBoxContainer();
        hpRow.AddChild(UiStyle.Label(T("hud.hp"), 15, UiStyle.Dim));
        _hpText = UiStyle.Label("", 15);
        _hpText.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _hpText.HorizontalAlignment = HorizontalAlignment.Right;
        hpRow.AddChild(_hpText);
        tl.AddChild(hpRow);
        _hp = UiStyle.Bar(new Color(0.35f, 0.80f, 0.35f), 12);
        tl.AddChild(_hp);
        var wallRow = new HBoxContainer();
        wallRow.AddChild(UiStyle.Label(T("hud.walls"), 15, UiStyle.Dim));
        _wallText = UiStyle.Label("", 15);
        _wallText.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _wallText.HorizontalAlignment = HorizontalAlignment.Right;
        wallRow.AddChild(_wallText);
        tl.AddChild(wallRow);
        _wall = UiStyle.Bar(new Color(0.62f, 0.60f, 0.55f), 8);
        tl.AddChild(_wall);
        _workText = UiStyle.Label("", 14, new Color(0.95f, 0.75f, 0.4f));
        tl.AddChild(_workText);
        _coins = UiStyle.Label("", 22, new Color(1f, 0.84f, 0.35f));
        tl.AddChild(_coins);
        var tlp = UiStyle.PanelOf(tl);
        tlp.Position = new Vector2(24, 24);
        AddChild(tlp);

        // Top-right: wind
        _wind = new WindGauge { CustomMinimumSize = new Vector2(220, 170) };
        var wp = UiStyle.PanelOf(_wind);
        wp.SetAnchorsPreset(LayoutPreset.TopRight);
        wp.Position = new Vector2(-260, 24);
        wp.GrowHorizontal = GrowDirection.Begin;
        AddChild(wp);

        // Bottom-right: weapon, reload, aim; the gun itself stands in the middle of the screen
        var bc = new VBoxContainer { CustomMinimumSize = new Vector2(460, 0) };
        _weapon = UiStyle.Label("", 22, UiStyle.Accent);
        _weapon.HorizontalAlignment = HorizontalAlignment.Center;
        bc.AddChild(_weapon);
        _reload = UiStyle.Bar(UiStyle.Accent, 10);
        bc.AddChild(_reload);
        _reloadText = UiStyle.Label("", 14, UiStyle.Dim);
        _reloadText.HorizontalAlignment = HorizontalAlignment.Center;
        bc.AddChild(_reloadText);
        _crewText = UiStyle.Label("", 14, new Color(0.75f, 0.85f, 0.6f));
        _crewText.HorizontalAlignment = HorizontalAlignment.Center;
        bc.AddChild(_crewText);
        _posts = UiStyle.Label("", 15);
        _posts.HorizontalAlignment = HorizontalAlignment.Center;
        bc.AddChild(_posts);
        _aimText = UiStyle.Label("", 24);
        _aimText.HorizontalAlignment = HorizontalAlignment.Center;
        bc.AddChild(_aimText);
        var bcp = UiStyle.PanelOf(bc);
        bcp.SetAnchorsPreset(LayoutPreset.BottomRight);
        bcp.GrowHorizontal = GrowDirection.Begin;
        bcp.GrowVertical = GrowDirection.Begin;
        bcp.OffsetLeft = bcp.OffsetRight = -24;
        bcp.OffsetTop = bcp.OffsetBottom = -24;
        AddChild(bcp);

        // Bottom-center: the gun drill
        _load = LoadBar.Create(_host.Match.Player(_me));
        _load.SetAnchorsPreset(LayoutPreset.CenterBottom);
        _load.Position = new Vector2(-260, -130);
        AddChild(_load);

        // Top-center: waves, and what has to be done right now
        _wave = UiStyle.Label("", 24, UiStyle.Accent);
        _alert = UiStyle.Label("", 24, UiStyle.Accent);
        foreach (var (l, y) in new[] { (_wave, 24), (_alert, 165) })
        {
            l.SetAnchorsPreset(LayoutPreset.CenterTop);
            l.HorizontalAlignment = HorizontalAlignment.Center;
            l.CustomMinimumSize = new Vector2(900, 0);
            l.Position = new Vector2(-450, y);
            AddChild(l);
        }

        // Kill feed under the wind gauge
        _feed = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Begin };
        _feed.SetAnchorsPreset(LayoutPreset.TopRight);
        _feed.Position = new Vector2(-460, FeedTop);
        _feed.CustomMinimumSize = new Vector2(430, 0);
        AddChild(_feed);

        // Incoming warning
        _incoming = UiStyle.Label(T("hud.incoming"), 34, UiStyle.Danger);
        _incoming.SetAnchorsPreset(LayoutPreset.CenterTop);
        _incoming.CustomMinimumSize = new Vector2(900, 0);
        _incoming.HorizontalAlignment = HorizontalAlignment.Center;
        _incoming.Position = new Vector2(-450, 110);
        _incoming.Visible = false;
        AddChild(_incoming);

        // Unlocked achievements, above the gun panel
        _unlocked = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _unlocked.SetAnchorsPreset(LayoutPreset.CenterTop);
        _unlocked.Position = new Vector2(-230, 215);
        _unlocked.CustomMinimumSize = new Vector2(460, 0);
        AddChild(_unlocked);

        // Center message (destroyed / match over)
        var cbox = new VBoxContainer();
        cbox.SetAnchorsPreset(LayoutPreset.Center);
        cbox.Position = new Vector2(-300, -90);
        cbox.CustomMinimumSize = new Vector2(600, 0);
        _center = UiStyle.Label("", 48, UiStyle.Danger);
        _center.HorizontalAlignment = HorizontalAlignment.Center;
        _centerSub = UiStyle.Label("", 22);
        _centerSub.HorizontalAlignment = HorizontalAlignment.Center;
        cbox.AddChild(_center);
        cbox.AddChild(_centerSub);
        AddChild(cbox);

        // Crosshair-free hint line
        _hint = UiStyle.Label(T("hud.hint"), 13, new Color(0.75f, 0.75f, 0.72f, 0.75f));
        _hint.SetAnchorsPreset(LayoutPreset.BottomLeft);
        _hint.Position = new Vector2(24, -52);
        AddChild(_hint);

        // Scoreboard
        _scoreGrid = new GridContainer { Columns = 6 };
        _scoreGrid.AddThemeConstantOverride("h_separation", 28);
        _scoreGrid.AddThemeConstantOverride("v_separation", 6);
        var sv = new VBoxContainer();
        var st = UiStyle.Label(T("score.title"), 26, UiStyle.Accent);
        st.HorizontalAlignment = HorizontalAlignment.Center;
        sv.AddChild(st);
        _teams = UiStyle.Label("", 20);
        _teams.HorizontalAlignment = HorizontalAlignment.Center;
        sv.AddChild(_teams);
        sv.AddChild(_scoreGrid);
        _scoreboard = UiStyle.PanelOf(sv, new Color(0.02f, 0.03f, 0.05f, 0.88f));
        _scoreboard.SetAnchorsPreset(LayoutPreset.Center);
        _scoreboard.Position = new Vector2(-380, -220);
        _scoreboard.CustomMinimumSize = new Vector2(760, 0);
        _scoreboard.Visible = false;
        AddChild(_scoreboard);
    }

    public bool ScoreboardVisible
    {
        get => _scoreboard.Visible;
        set => _scoreboard.Visible = value;
    }

    public void ShowHints(bool v) => _hint.Visible = v;

    public void SetOnFoot(bool on) => _hint.Text = T(on ? "hud.hint_foot" : "hud.hint") + _chatHint;

    /// <summary>Online: the key line also explains the chat.</summary>
    public void ShowChatHint()
    {
        _chatHint = " · " + T("hud.hint_chat");
        SetOnFoot(false);
    }

    public void ShowAchievement(Achievement a)
    {
        var col = new VBoxContainer();
        col.AddChild(UiStyle.AchievementIcon(a.Id, 96));
        foreach (var (text, size, color) in new[] { (T("ach.unlocked"), 16, UiStyle.Dim), (T($"ach.{a.Id}.name"), 26, UiStyle.Accent), (T($"ach.{a.Id}.how"), 16, UiStyle.Text) })
        {
            var l = UiStyle.Label(text, size, color);
            l.HorizontalAlignment = HorizontalAlignment.Center;
            col.AddChild(l);
        }
        var panel = UiStyle.PanelOf(col, new Color(0.03f, 0.04f, 0.06f, 0.9f));
        panel.MouseFilter = MouseFilterEnum.Ignore;
        _unlocked.AddChild(panel);
        var tween = panel.CreateTween();
        tween.TweenInterval(5);
        tween.TweenProperty(panel, "modulate:a", 0f, 0.8);
        tween.TweenCallback(Callable.From(panel.QueueFree));
        Audio.Sfx.Ui(Audio.SoundBank.Achievement, -4);
    }

    public void OnEvent(GameEvent e)
    {
        var m = _host.Match;
        switch (e)
        {
            case BaseDestroyed d:
                AddFeed(T("hud.killfeed", m.Player(d.AttackerId).Name, m.Player(d.TargetId).Name),
                    m.AreAllies(d.AttackerId, _me) ? UiStyle.Good : m.AreAllies(d.TargetId, _me) ? UiStyle.Danger : UiStyle.Text);
                break;
            case ShellIntercepted burst when burst.DefenderId == _me:
                AddFeed(T("ad.saved"), UiStyle.Good);
                break;
            case ShellIntercepted burst when burst.ShooterId == _me:
                AddFeed(T("ad.lost"), UiStyle.Danger);
                break;
            case BaseDamaged dmg when dmg.AttackerId == _me:
                AddFeed(T("hud.hit", Mathf.RoundToInt((float)dmg.Damage)), UiStyle.Accent);
                break;
            case MenKilled k when k.AttackerId == _me:
                AddFeed(MenText("hud.men_killed", k), UiStyle.Good);
                break;
            case MenKilled k when k.TargetId == _me:
                AddFeed(MenText("hud.men_lost", k), UiStyle.Danger);
                break;
            case SquadSpotted s when s.PlayerId == _me:
                AddFeed(T("squad.spotted", m.Player(s.OwnerId).Name), UiStyle.Danger);
                break;
            case SquadHurt { Left: 0 } h when m.AreAllies(h.AttackerId, _me):
                AddFeed(T(h.ByGuards ? "squad.wiped_guards" : "squad.wiped", m.Player(h.OwnerId).Name), UiStyle.Good);
                break;
            case SquadHurt { ByGuards: false } h when h.AttackerId == _me:
                AddFeed(T("squad.hit", h.Killed, h.Left), UiStyle.Accent);
                break;
            case SquadHurt { Left: 0 } h when h.OwnerId == _me:
                AddFeed(T("squad.lost", T(Balance.Squad(h.Kind).Key)), UiStyle.Danger);
                break;
            case GuardKilled g when g.TargetId == _me:
                AddFeed(T("squad.guard_lost", g.Guards), UiStyle.Danger);
                break;
            case LoadStepped l when l.PlayerId == _me:
                _load.Flash(l.Stage > 0);
                if (l.Stage == Balance.LoadSteps) AddFeed(T("load.perfect"), UiStyle.Good);
                else if (l.Stage < 0) AddFeed(T("load.fumbled"), UiStyle.Danger);
                break;
            case SpotReport s:
                AddFeed(Correction(s), UiStyle.Good);
                break;
            case BaseMoved b when b.PlayerId == _me:
                AddFeed(T("move.done"), UiStyle.Good);
                break;
            case WaveStarted w:
                AddFeed(T("wave.started", w.Wave, w.Attackers), UiStyle.Danger);
                break;
            case WaveEnded w:
                AddFeed(w.Reward > 0 ? T("wave.beaten", w.Wave, w.Reward) : T("wave.left", w.Wave), UiStyle.Good);
                break;
            case BaseRevealed r when m.AreAllies(r.ObserverId, _me):
                AddFeed(T("hud.revealed", m.Player(r.TargetId).Name), new Color(1f, 0.55f, 0.4f));
                break;
        }
    }

    private static string Correction(SpotReport s)
    {
        if (s.Add == 0 && s.Right == 0) return T("spot.on_target");
        var parts = new List<string>();
        if (s.Add != 0) parts.Add(T(s.Add > 0 ? "spot.add" : "spot.drop", System.Math.Abs(s.Add)));
        if (s.Right != 0) parts.Add(T(s.Right > 0 ? "spot.right" : "spot.left", System.Math.Abs(s.Right)));
        return T("spot.report", string.Join(", ", parts));
    }

    private string Alert(PlayerState me)
    {
        if (!me.Alive || _host.Match.IsOver) return "";
        if (me.MoveTimer > 0) return T("move.going", System.Math.Ceiling(me.MoveTimer));
        string fire = me.Fire > 0 ? T("fire.alert", (me.Fire * 100).ToString("0")) : "";
        if (Prompt.Length > 0) return fire + (fire.Length > 0 ? "\n" : "") + Prompt;
        string cover = me.InCover ? T("cover.on") : _now < _incomingUntil ? T("cover.hint")
            : me.GunLeft ? T("ammo.fetching", System.Math.Ceiling(me.RestockTimer)) : me.Rounds <= 0 && me.RestockTimer <= 0 ? T("ammo.out") : "";
        return fire + (fire.Length > 0 && cover.Length > 0 ? "\n" : "") + cover;
    }

    private static string WaveStatus(MatchState m)
    {
        if (m.Mode != GameMode.Waves || m.IsOver) return "";
        var w = m.Wave;
        string lives = T("wave.lives", w.Lives);
        return w.Break > 0 ? $"{T("wave.next", w.Number + 1, Balance.WaveCount, System.Math.Ceiling(w.Break))}   ·   {lives}"
            : $"{T("wave.now", w.Number, Balance.WaveCount, m.Players.Count(p => m.IsAttacker(p) && p.Alive), System.Math.Ceiling(w.Left))}   ·   {lives}";
    }

    private static string MenText(string key, MenKilled k)
    {
        var who = new System.Collections.Generic.List<string>();
        if (k.CrewKilled > 0) who.Add(T("men.gunner"));
        if (k.BuildersKilled > 0) who.Add(T("men.builder"));
        return T(key, string.Join(", ", who));
    }

    private static string WorkStatus(MatchState m, PlayerState me)
    {
        var lines = new System.Collections.Generic.List<string>();
        if (me.AirDefense > 0) lines.Add(T("ad.title", me.AirDefense));
        if (me.FortLevel > 0) lines.Add(T("work.fort_level", me.FortLevel, Balance.MaxFortLevel));
        string? b = m.ActivityOf(me.Id) switch
        {
            BuilderActivity.Sheltering => T("work.sheltering", me.Builders),
            BuilderActivity.Building => T("work.building", me.Builders, me.BuildingLevel, (me.BuildProgress * 100).ToString("0")),
            BuilderActivity.Repairing => T("work.repairing", me.Builders, Balance.RepairRate[me.Builders - 1].ToString("0")),
            BuilderActivity.Idle => T("work.idle", me.Builders),
            _ => null,
        };
        if (b != null) lines.Add(b);
        return string.Join("\n", lines);
    }

    private static string CrewStatus(PlayerState me)
    {
        if (me.Crew <= 0) return "";
        if (me.CrewHold) return T("crew.hold", me.Crew);
        if (me.Order is not { } o) return T("crew.no_order", me.Crew);
        if (o.Distance > me.Stats.Range) return T("crew.out_of_range", me.Crew);
        if (!me.CanFire) return T("crew.loading", me.Crew);
        double left = System.Math.Max(0, Balance.CrewDelay[me.Crew - 1] - me.ReadyTime);
        return T("crew.firing_in", me.Crew, left.ToString("0.0"));
    }

    private const float FeedTop = 230;
    /// <summary>Height of the minimap above the feed.</summary>
    public int FeedBelow { set => _feed.Position = new Vector2(-460, FeedTop + value); }

    public void AddFeed(string text, Color color)
    {
        var l = UiStyle.Label(text, 17, color);
        l.HorizontalAlignment = HorizontalAlignment.Right;
        l.CustomMinimumSize = new Vector2(430, 0);
        _feed.AddChild(l);
        _feedItems.Add((l, _now + 7));
        if (_feedItems.Count > 6)
        {
            _feedItems[0].label.QueueFree();
            _feedItems.RemoveAt(0);
        }
    }

    public override void _Process(double delta)
    {
        _now += delta;
        var m = _host.Match;
        var me = m.Player(_me);
        var stats = me.Stats;

        _name.Text = me.Name;
        _hp.Value = me.Hp / me.MaxHp;
        _hpText.Text = $"{me.Hp:0} / {me.MaxHp:0}";
        _wall.Value = me.WallHp / me.MaxWallHp;
        _wallText.Text = me.WallHp <= 0.5 && me.Alive ? T("hud.walls_down") : $"{me.WallHp:0} / {me.MaxWallHp:0}";
        _coins.Text = $"◉ {me.Coins:0}";
        _weapon.Text = T(Balance.Weapon(me.Weapon).Key);
        _reload.Value = me.ReloadProgress;
        _reloadText.Text = me.InCover || me.GunLeft ? T("cover.gun") : me.Rounds <= 0 ? T("ammo.none") : me.CanFire ? T("hud.ready") : $"{T("hud.reload")} {T("unit.s_value", me.ReloadTimer.ToString("0.0"))}";
        _reloadText.Text += $"   ·   {T("ammo.count", me.Rounds, me.MaxRounds)}"
            + (me.RestockTimer > 0 ? $"   ·   {T("ammo.coming", System.Math.Ceiling(me.RestockTimer))}" : "");
        _workText.Text = WorkStatus(m, me);
        _workText.Visible = _workText.Text.Length > 0;
        _crewText.Visible = me.Crew > 0;
        _crewText.Text = CrewStatus(me);
        _aimText.Text = $"{T("hud.azimuth")} {Mathf.RadToDeg((float)_aim.Azimuth):000.0}°   ·   {T("hud.distance")} {_aim.Distance:0} / {T("unit.m_value", stats.Range.ToString("0"))}";

        _alert.Text = Alert(me);
        _wave.Text = WaveStatus(m);
        _load.Mine = _online?.Serves(Station.Loader) ?? true;
        bool crew = _online != null && _online.Crew.Mates.Length > 1;
        _posts.Visible = crew;
        if (crew)
            _posts.Text = string.Join("  ·  ", _online!.Crew.Mates.Select((x, i) => $"{T($"station.{x.Station}")}: {(i == _online.Crew.You ? T("lobby.you") : x.Name)}"))
                + "\n" + T("crew.change_post");

        var wind = m.CurrentWind;
        _wind.Wind = new Vector2((float)wind.X, (float)wind.Z);
        _wind.CameraYaw = _cam.GlobalRotation.Y;
        _wind.Change = Wind.TimeToChange(m.Time);

        if (m.IsUnderFire(_me)) _incomingUntil = _now + 1.0;
        _incoming.Visible = _now < _incomingUntil && ((int)(_now * 3) % 2 == 0);

        for (int i = _feedItems.Count - 1; i >= 0; i--)
            if (_feedItems[i].until < _now)
            {
                _feedItems[i].label.QueueFree();
                _feedItems.RemoveAt(i);
            }

        if (m.IsOver)
        {
            _center.Text = T("hud.match_over");
            _center.AddThemeColorOverride("font_color", UiStyle.Accent);
            _centerSub.Text = T("hud.winner", SideName(m.Player(m.WinnerId)));
        }
        else if (!me.Alive)
        {
            _center.Text = T("hud.destroyed");
            _centerSub.Text = double.IsInfinity(me.RespawnTimer) ? T("wave.out") : T("hud.respawn", System.Math.Ceiling(me.RespawnTimer));
        }
        else
        {
            _center.Text = "";
            _centerSub.Text = "";
        }

        if (_scoreboard.Visible) RefreshScoreboard();
    }

    /// <summary>The team's name, or the player's own without a team.</summary>
    public static string SideName(PlayerState p) => p.Team == Team.None ? p.Name : T($"team.{p.Team}");

    /// <summary>"Blue 5 · Red 3", best first; empty without teams.</summary>
    public static string TeamScores(MatchState m) => string.Join("   ·   ", m.Players.Where(p => p.Team != Team.None)
        .GroupBy(p => p.Team).OrderByDescending(g => g.Sum(p => p.Kills)).Select(g => $"{T($"team.{g.Key}")}  {g.Sum(p => p.Kills)}"));

    /// <summary>Best side first, its players together.</summary>
    public static IEnumerable<PlayerState> Ranking(MatchState m) => m.Players
        .OrderByDescending(p => m.SideKills(p.Id)).ThenByDescending(p => m.SideDamage(p.Id)).ThenBy(p => p.Team)
        .ThenByDescending(p => p.Kills).ThenByDescending(p => p.DamageDealt);

    /// <summary>A name with the colored square of its team or castle.</summary>
    public static Control NameCell(MatchState m, PlayerState p, string prefix, int size, Color c)
    {
        var row = new HBoxContainer();
        row.AddChild(UiStyle.Label("■", size, Battlefield.ColorOf(m, p)));
        row.AddChild(UiStyle.Label(prefix + p.Name, size, c));
        return row;
    }

    private void RefreshScoreboard()
    {
        _teams.Text = TeamScores(_host.Match);
        _teams.Visible = _teams.Text.Length > 0;
        foreach (var c in _scoreGrid.GetChildren()) c.QueueFree();
        foreach (var h in new[] { "score.name", "score.kills", "score.deaths", "score.damage", "score.weapon", "score.integrity" })
            _scoreGrid.AddChild(UiStyle.Label(T(h), 16, UiStyle.Dim));
        foreach (var p in Ranking(_host.Match))
        {
            var c = p.Id == _me ? UiStyle.Accent : UiStyle.Text;
            _scoreGrid.AddChild(NameCell(_host.Match, p, "", 18, c));
            _scoreGrid.AddChild(UiStyle.Label(p.Kills.ToString(), 18, c));
            _scoreGrid.AddChild(UiStyle.Label(p.Deaths.ToString(), 18, c));
            _scoreGrid.AddChild(UiStyle.Label(p.DamageDealt.ToString("0"), 18, c));
            _scoreGrid.AddChild(UiStyle.Label(T(Balance.Weapon(p.Weapon).Key), 18, c));
            _scoreGrid.AddChild(UiStyle.Label(p.Alive ? $"{p.Hp:0} / {p.WallHp:0}" : "—", 18, p.Alive ? c : UiStyle.Danger));
        }
    }
}

/// <summary>Wind arrow relative to the camera view direction.</summary>
public partial class WindGauge : Control
{
    public Vector2 Wind;
    public float CameraYaw;
    public double Change;

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        var font = GetThemeDefaultFont();
        var center = new Vector2(Size.X / 2, 78);
        const float r = 52;
        DrawArc(center, r, 0, Mathf.Tau, 48, new Color(1, 1, 1, 0.25f), 2, true);
        for (int i = 0; i < 12; i++)
        {
            float a = Mathf.Tau * i / 12;
            var d = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
            DrawLine(center + d * (r - (i % 3 == 0 ? 9 : 5)), center + d * r, new Color(1, 1, 1, 0.4f), 2);
        }
        // Up on the gauge = the direction the camera looks.
        float windAngleWorld = Mathf.Atan2(Wind.X, -Wind.Y); // 0 = north (−Z)
        float camHeading = -CameraYaw;                         // camera forward heading
        float a2 = windAngleWorld - camHeading;
        var dir = new Vector2(Mathf.Sin(a2), -Mathf.Cos(a2));
        float strength = Wind.Length();
        float len = r * (0.35f + 0.6f * Mathf.Clamp(strength / 3f, 0, 1));
        var tip = center + dir * len;
        var tail = center - dir * len * 0.6f;
        var col = UiStyle.Accent;
        DrawLine(tail, tip, col, 4, true);
        var side = new Vector2(-dir.Y, dir.X);
        DrawColoredPolygon(new[] { tip + dir * 6, tip - dir * 12 + side * 9, tip - dir * 12 - side * 9 }, col);
        // North marker
        float na = -camHeading;
        var nd = new Vector2(Mathf.Sin(na), -Mathf.Cos(na));
        DrawString(font, center + nd * (r + 12) - new Vector2(5, -6), "N", HorizontalAlignment.Left, -1, 14, UiStyle.Danger);

        DrawString(font, new Vector2(8, 152), $"{Localization.T("hud.wind")} {Localization.T("unit.accel_value", strength.ToString("0.0"))}", HorizontalAlignment.Left, -1, 18, UiStyle.Text);
        DrawString(font, new Vector2(8, 170), Localization.T("hud.wind_change", Mathf.CeilToInt((float)Change)), HorizontalAlignment.Left, -1, 13, UiStyle.Dim);
    }
}
