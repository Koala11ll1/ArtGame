using System;
using System.Collections.Generic;
using System.Linq;
using Artillery.Core;
using Godot;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client.Siege;

/// <summary>Everything flat on the screen in the siege: crosshair, health, rounds, the throne, the clock, who shot whom.</summary>
public partial class SiegeHud : Control
{
    private SiegeMatch _m = null!;
    private int _me;
    private bool _online;
    private Fighter Me => _m.Fighters[_me];
    private readonly List<(Fighter Who, Label Name, ProgressBar Health)> _group = new();
    private Label _voice = null!;
    private Label _clock = null!, _goal = null!, _health = null!, _rounds = null!, _stone = null!, _hint = null!, _room = null!, _feed = null!, _dead = null!, _score = null!;
    private ProgressBar _throne = null!, _healthBar = null!, _work = null!;
    private readonly List<(string Text, float Left)> _news = new();
    private float _mark, _pain, _painFrom, _age, _aim;
    private bool _killed;
    /// <summary>The wall the player could rebuild now, or −1.</summary>
    public int Mendable = -1;
    /// <summary>The outpost's flag on the screen, if it is ahead, and how far it is.</summary>
    public Vector2? OutpostAt;
    public float OutpostFar;
    private SiegeSide? _outpostNews;
    private float _outpostNewsLeft;

    private float _throneNewsLeft;
    public void ThroneFell() => _throneNewsLeft = 6;
    public void Outpost(SiegeSide side) => (_outpostNews, _outpostNewsLeft) = (side, 5);

    public static SiegeHud Create(SiegeMatch m, int me, bool online)
    {
        var h = new SiegeHud { Name = "SiegeHud", _m = m, _me = me, _online = online, MouseFilter = MouseFilterEnum.Ignore };
        h.SetAnchorsPreset(LayoutPreset.FullRect);
        return h;
    }

    public override void _Ready()
    {
        Label Text(LayoutPreset where, Vector2 at, Vector2 size, int font, Color color, HorizontalAlignment align = HorizontalAlignment.Left)
        {
            var l = UiStyle.Label("", font, color);
            l.HorizontalAlignment = align;
            l.MouseFilter = MouseFilterEnum.Ignore;
            Put(l, where, at, size);
            return l;
        }
        void Put(Control c, LayoutPreset where, Vector2 at, Vector2 size)
        {
            AddChild(c);
            c.SetAnchorsPreset(where);
            (c.OffsetLeft, c.OffsetTop, c.OffsetRight, c.OffsetBottom) = (at.X, at.Y, at.X + size.X, at.Y + size.Y);
        }
        const HorizontalAlignment mid = HorizontalAlignment.Center, right = HorizontalAlignment.Right;
        _clock = Text(LayoutPreset.CenterTop, new(-100, 14), new(200, 40), 32, UiStyle.Text, mid);
        _goal = Text(LayoutPreset.CenterTop, new(-400, 56), new(800, 26), 18, UiStyle.Dim, mid);
        Put(_throne = UiStyle.Bar(SiegeModels.AttackColor.Lightened(0.15f), 12), LayoutPreset.CenterTop, new(-170, 88), new(340, 12));
        _room = Text(LayoutPreset.TopLeft, new(28, 20), new(400, 30), 20, UiStyle.Dim);
        _score = Text(LayoutPreset.TopLeft, new(28, 50), new(400, 30), 18, UiStyle.Dim);
        // The own group: who is in it, how they are and who speaks
        Text(LayoutPreset.TopLeft, new(28, 92), new(400, 26), 18, SiegeModels.GroupColor).Text = T("siege.group", Me.Group + 1);
        float y = 120;
        foreach (var f in _m.Fighters.Where(f => f.SameGroup(Me)).OrderBy(f => f.Id != _me).ThenBy(f => f.Id))
        {
            var name = Text(LayoutPreset.TopLeft, new(28, y), new(260, 24), 17, UiStyle.Text);
            var bar = UiStyle.Bar(SiegeModels.GroupColor, 4);
            Put(bar, LayoutPreset.TopLeft, new(28, y + 23), new(150, 4));
            _group.Add((f, name, bar));
            y += 31;
        }
        _voice = Text(LayoutPreset.TopLeft, new(28, y + 2), new(400, 24), 16, UiStyle.Dim);
        _feed = Text(LayoutPreset.TopRight, new(-528, 40), new(500, 200), 18, UiStyle.Text, right);
        _health = Text(LayoutPreset.BottomLeft, new(28, -92), new(200, 40), 34, UiStyle.Text);
        Put(_healthBar = UiStyle.Bar(UiStyle.Good, 12), LayoutPreset.BottomLeft, new(28, -40), new(260, 12));
        _stone = Text(LayoutPreset.BottomLeft, new(320, -52), new(400, 30), 20, UiStyle.Dim);
        _rounds = Text(LayoutPreset.BottomRight, new(-428, -92), new(400, 50), 38, UiStyle.Text, right);
        _hint = Text(LayoutPreset.Center, new(-400, 200), new(800, 30), 20, UiStyle.Accent, mid);
        Put(_work = UiStyle.Bar(new Color(0.35f, 0.75f, 1f), 10), LayoutPreset.Center, new(-120, 236), new(240, 10));
        _dead = Text(LayoutPreset.Center, new(-400, -60), new(800, 60), 34, UiStyle.Danger, mid);
    }

    public void Marked(bool killed) => (_mark, _killed) = (0.25f, killed);
    /// <param name="from">Direction of the shooter from where the player looks, clockwise.</param>
    public void Hurt(float from, float damage) => (_painFrom, _pain) = (from, Mathf.Min(1, _pain + damage / 45));

    public void Fell(Fighter by, Fighter who, bool head)
    {
        _news.Add(($"{by.Name}  {(head ? "◎" : "›")}  {who.Name}", 6));
        if (_news.Count > 6) _news.RemoveAt(0);
    }

    public void Tick(float dt, float aim)
    {
        (_age, _aim) = (_age + dt, aim);
        _mark = Mathf.Max(0, _mark - dt);
        _pain = Mathf.Max(0, _pain - dt * 0.9f);
        _outpostNewsLeft -= dt;
        _throneNewsLeft -= dt;
        for (int i = _news.Count - 1; i >= 0; i--)
        {
            _news[i] = (_news[i].Text, _news[i].Left - dt);
            if (_news[i].Left <= 0) _news.RemoveAt(i);
        }
        int left = (int)Math.Ceiling(Math.Max(0, _m.TimeLeft));
        _clock.Text = $"{left / 60}:{left % 60:00}";
        bool mine = Me.Side == SiegeSide.Defence;
        _goal.Text = _throneNewsLeft > 0 ? T("siege.throne_fell") : _m.Contested ? T("siege.contested") : _m.Capture > 0 ? T(mine ? "siege.losing" : "siege.taking", (int)(_m.Capture * 100))
            : _outpostNewsLeft > 0 ? T(_outpostNews == SiegeSide.Attack ? "siege.outpost_taken" : "siege.outpost_back") : _m.AtOutpost(Me) && (mine ? _m.OutpostTaken > 0 : _m.OutpostTaken < 1) ? T(mine ? "siege.outpost_retake" : "siege.outpost_take", (int)((mine ? 1 - _m.OutpostTaken : _m.OutpostTaken) * 100)) : _age < 14 || !Me.Alive ? T(mine ? "siege.goal_defence" : "siege.goal_attack") : "";
        _goal.AddThemeColorOverride("font_color", _m.Capture > 0 ? (mine ? UiStyle.Danger : UiStyle.Good) : UiStyle.Text);
        _throne.Visible = _m.Capture > 0;
        _throne.Value = _m.Capture;
        _room.Text = _m.World.RoomAt(Me.Body.Feet) is { } r ? T($"room.{r.Key}") : "";
        _score.Text = T("siege.score", Me.Kills, Me.Deaths);
        _feed.Text = string.Join("\n", _news.Select(n => n.Text));
        ShowGroup();
        _health.Text = $"{Math.Ceiling(Me.Health):0}";
        _healthBar.Value = Me.Health / Balance.BodyHealth;
        _stone.Text = mine ? T("siege.stone", (int)_m.Stone) : "";
        var gun = Me.Cannon >= 0 ? _m.Cannons[Me.Cannon] : null;
        _rounds.Text = gun != null ? (gun.Reload > 0 ? T("siege.loading", gun.Reload.ToString("0.0")) : T("siege.ready"))
            : Me.Reloading > 0 ? T("siege.reloading") : $"{Me.Rounds} / {Balance.Magazine}";
        _hint.Text = !Me.Alive || _m.Winner != null ? "" : gun != null ? T("siege.leave_cannon") : _m.CannonNear(Me) != null ? T("siege.take_cannon")
            : Mendable >= 0 ? T(_m.Stone < 1 ? "siege.no_stone" : "siege.mend") : "";
        _work.Visible = Me.Alive && Mendable >= 0 && gun == null;
        if (_work.Visible) _work.Value = _m.World.StrengthOf(Mendable) / _m.World.Blocks[Mendable].Strength;
        _dead.Text = Me.Alive || _m.Winner != null ? "" : T("siege.dead", Math.Ceiling(Math.Max(0, Me.RespawnIn)));
        QueueRedraw();
    }

    private void ShowGroup()
    {
        var voice = _online ? Audio.VoiceChat.Instance : null;
        foreach (var (f, name, bar) in _group)
        {
            bool speaks = voice != null && (f.Id == _me ? voice.Talking : voice.Speaks(f.Id));
            name.Text = (speaks ? "◉ " : "") + f.Name + (_online && f.IsBot ? $"  ({T("siege.bot")})" : "") + (voice != null && voice.IsMuted(f.Name) ? "  ×" : "");
            name.AddThemeColorOverride("font_color", speaks ? UiStyle.Good : !f.Alive ? UiStyle.Danger : f.IsBot ? UiStyle.Dim : UiStyle.Text);
            bar.Value = f.Health / Balance.BodyHealth;
        }
        if (voice == null) return;
        _voice.Text = voice.Off ? "" : !voice.Mates.Any() ? T("voice.alone") : voice.MicFailed ? T("voice.no_mic") : voice.Talking ? T("voice.talking") : voice.PushToTalk ? T("voice.hold") : "";
        _voice.AddThemeColorOverride("font_color", voice.MicFailed ? UiStyle.Danger : voice.Talking ? UiStyle.Good : UiStyle.Dim);
    }

    public override void _Draw()
    {
        var c = Size / 2;
        DrawOutpost(c);
        if (_pain > 0)
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.6f, 0, 0, 0.22f * _pain));
            var d = Vector2.Up.Rotated(_painFrom);
            DrawArc(c, 130, _painFrom - Mathf.Pi / 2 - 0.35f, _painFrom - Mathf.Pi / 2 + 0.35f, 18, new Color(1, 0.2f, 0.12f, _pain), 7, true);
        }
        if (!Me.Alive || _m.Winner != null) return;
        if (Me.Cannon < 0 && _aim < 0.6f)
        {
            // As wide as the rifle really strays now
            float gap = 3 + Mathf.Tan((float)SiegeMatch.SpreadOf(Me)) / Mathf.Tan(Mathf.DegToRad(37)) * c.Y;
            foreach (var d in new[] { Vector2.Up, Vector2.Down, Vector2.Left, Vector2.Right })
            {
                DrawLine(c + d * gap, c + d * (gap + 11), new Color(0, 0, 0, 0.6f), 4);
                DrawLine(c + d * gap, c + d * (gap + 11), UiStyle.Text, 2);
            }
        }
        if (_mark > 0)
            foreach (float a in new[] { 0.785f, 2.356f, 3.927f, 5.498f })
            {
                var d = Vector2.Right.Rotated(a);
                DrawLine(c + d * 9, c + d * 20, _killed ? UiStyle.Danger : Colors.White, 3);
            }
    }

    /// <summary>A small flag in its owner's colour, with a ring that shows how much of the outpost is taken.</summary>
    private void DrawOutpost(Vector2 c)
    {
        if (OutpostAt is not { } at || _m.Winner != null || _aim > 0.6f || at.X < 0 || at.X > Size.X || at.Y > Size.Y) return;
        at.Y = Mathf.Max(at.Y, 130);
        // Fades where one is looking, so as not to cover an enemy
        float strong = Mathf.Clamp(at.DistanceTo(c) / 160, 0.25f, 0.9f);
        var color = SiegeModels.ColorOf(_m.OutpostOf).Lightened(0.25f) with { A = strong };
        DrawCircle(at, 15, new Color(0, 0, 0, 0.45f * strong));
        DrawArc(at, 15, 0, Mathf.Tau, 28, new Color(1, 1, 1, 0.25f * strong), 2, true);
        if (_m.OutpostTaken > 0) DrawArc(at, 15, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * (float)_m.OutpostTaken, 28, SiegeModels.AttackColor.Lightened(0.3f) with { A = strong }, 3, true);
        DrawLine(at + new Vector2(-5, -8), at + new Vector2(-5, 9), Colors.White with { A = strong }, 2);
        DrawRect(new Rect2(at + new Vector2(-4, -8), new Vector2(12, 8)), color);
        DrawString(ThemeDB.FallbackFont, at + new Vector2(-30, 32), T("siege.metres", (int)OutpostFar), HorizontalAlignment.Center, 60, 14, Colors.White with { A = strong });
    }

    public void ShowEnd(bool won, Action? again, Action? other, Action menu, Action? lobby = null)
    {
        AddChild(UiStyle.Veil(0.6f));
        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        center.AddChild(col);
        void Line(string text, int size, Color color)
        {
            var l = UiStyle.Label(text, size, color);
            l.HorizontalAlignment = HorizontalAlignment.Center;
            col.AddChild(l);
        }
        Line(T(won ? "siege.won" : "siege.lost"), 60, won ? UiStyle.Good : UiStyle.Danger);
        Line(T(_m.Winner == SiegeSide.Attack ? "siege.taken" : "siege.held"), 22, UiStyle.Text);
        // The sides next to each other
        var sides = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        sides.AddThemeConstantOverride("separation", 90);
        col.AddChild(sides);
        foreach (var side in new[] { SiegeSide.Defence, SiegeSide.Attack })
        {
            var color = SiegeModels.ColorOf(side);
            var table = new GridContainer { Columns = 2 };
            table.AddThemeConstantOverride("h_separation", 30);
            table.AddThemeConstantOverride("v_separation", 0);
            sides.AddChild(table);
            void Row(string name, string score, int size, Color c)
            {
                var l = UiStyle.Label(name, size, c);
                l.CustomMinimumSize = new Vector2(220, 0);
                table.AddChild(l);
                table.AddChild(UiStyle.Label(score, size, c));
            }
            var people = _m.Fighters.Where(f => f.Side == side).OrderByDescending(f => f.Kills).ThenBy(f => f.Deaths).ToList();
            Row(T(side == SiegeSide.Defence ? "siege.defenders" : "siege.attackers"), $"{people.Sum(f => f.Kills)} / {people.Sum(f => f.Deaths)}", 20, color.Lightened(0.6f));
            foreach (var f in people) Row(f.Name, $"{f.Kills} / {f.Deaths}", 16, f == Me ? UiStyle.Accent : color.Lightened(0.4f));
        }
        void Do(string key, Action action)
        {
            var b = UiStyle.Button(T(key), action, 360);
            b.AddThemeFontSizeOverride("font_size", 22);
            b.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            col.AddChild(b);
        }
        if (again != null) Do("siege.again", again);
        if (other != null) Do("siege.swap", other);
        if (lobby != null) Do("pause.to_lobby", lobby);
        if (_online) Line(T("end.lobby_soon"), 18, UiStyle.Dim); // the server takes everyone there by itself
        Do(_online ? "end.leave" : "pause.to_menu", menu);
    }
}
