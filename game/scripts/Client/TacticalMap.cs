using System.Collections.Generic;
using Artillery.Core;
using Godot;
using NightArtillery.Server;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>
/// Black tactical map: enemy circles, own base and range, own impacts, revealed bases.
/// Wheel zooms around the cursor, RMB drags, LMB aims.
/// </summary>
public partial class TacticalMap : Control
{
    private MatchHost _host = null!;
    private int _me;
    private AimController _aim = null!;
    private readonly List<(Vec3 pos, double time, double radius)> _hits = new();
    private float _zoom = 1f;
    private Vector2 _pan;     // map-space center (x, z)
    private bool _dragging;
    public bool RevealAll;

    public static TacticalMap Create(MatchHost host, int me, AimController aim)
    {
        var m = new TacticalMap { _host = host, _me = me, _aim = aim, Name = "TacticalMap", Visible = false };
        m.SetAnchorsPreset(LayoutPreset.FullRect);
        m.MouseFilter = MouseFilterEnum.Stop;
        return m;
    }

    public void CenterOnMe()
    {
        var p = _host.Match.SpotOf(_host.Match.Player(_me)).Position;
        _pan = new Vector2((float)p.X, (float)p.Z);
        _zoom = 1.25f;
    }

    public void OnEvent(GameEvent e)
    {
        if (e is ShellImpact hit && hit.ShooterId == _me)
        {
            _hits.Add((hit.Position, _host.Match.Time, hit.BlastRadius));
            if (_hits.Count > 80) _hits.RemoveAt(0);
        }
    }

    private float PixelsPerMeter => Mathf.Min(Size.X, Size.Y) * 0.92f / (float)Balance.MapSize * _zoom;

    private Vector2 ToScreen(double x, double z) => Size / 2 + (new Vector2((float)x, (float)z) - _pan) * PixelsPerMeter;

    private Vector2 ToMap(Vector2 screen) => (screen - Size / 2) / PixelsPerMeter + _pan;

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown && mb.Pressed)
            {
                var before = ToMap(mb.Position);
                _zoom = Mathf.Clamp(_zoom * (mb.ButtonIndex == MouseButton.WheelUp ? 1.15f : 1 / 1.15f), 0.6f, 8f);
                var after = ToMap(mb.Position);
                _pan += before - after;
            }
            else if (mb.ButtonIndex is MouseButton.Right or MouseButton.Middle)
            {
                _dragging = mb.Pressed;
            }
            else if (mb.ButtonIndex == MouseButton.Left && mb.Pressed)
            {
                var p = ToMap(mb.Position);
                _aim.AimAt(new Vec2(p.X, p.Y));
            }
            AcceptEvent();
        }
        else if (e is InputEventMouseMotion mm && _dragging)
        {
            _pan -= mm.Relative / PixelsPerMeter;
            AcceptEvent();
        }
    }

    public override void _Process(double delta)
    {
        if (Visible) QueueRedraw();
    }

    public override void _Draw()
    {
        var m = _host.Match;
        var me = m.Player(_me);
        var font = GetThemeDefaultFont();
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 1f));

        // Grid every 300 m and map border
        var gridColor = new Color(0.25f, 0.3f, 0.35f, 0.25f);
        for (double g = -Balance.MapHalf; g <= Balance.MapHalf + 1; g += 300)
        {
            DrawLine(ToScreen(g, -Balance.MapHalf), ToScreen(g, Balance.MapHalf), gridColor, 1);
            DrawLine(ToScreen(-Balance.MapHalf, g), ToScreen(Balance.MapHalf, g), gridColor, 1);
        }
        var a = ToScreen(-Balance.MapHalf, -Balance.MapHalf);
        var b = ToScreen(Balance.MapHalf, Balance.MapHalf);
        DrawRect(new Rect2(a, b - a), new Color(0.6f, 0.55f, 0.4f, 0.6f), false, 2);
        float ppm = PixelsPerMeter;

        // Own range
        var myPos = m.SpotOf(me).Position;
        var myScreen = ToScreen(myPos.X, myPos.Z);
        DrawDashedCircle(myScreen, (float)me.Stats.Range * ppm, new Color(1f, 0.72f, 0.32f, 0.35f));

        // Enemies: circle (public info) or exact base (revealed)
        foreach (var p in m.Players)
        {
            if (p.Id == _me || !p.Alive) continue;
            var spot = m.SpotOf(p);
            var col = Battlefield.ColorOf(m, p);
            bool ally = m.AreAllies(_me, p.Id);
            var cc = ToScreen(spot.CircleCenter.X, spot.CircleCenter.Z);
            bool revealed = RevealAll || m.IsRevealed(_me, p.Id);
            if (!ally) DrawCircle(cc, (float)Balance.CircleRadius * ppm, new Color(0.9f, 0.2f, 0.15f, 0.10f));
            if (!ally) DrawArc(cc, (float)Balance.CircleRadius * ppm, 0, Mathf.Tau, 64, new Color(0.95f, 0.3f, 0.2f, 0.9f), 2, true);
            if (revealed)
            {
                var bp = ToScreen(spot.Position.X, spot.Position.Z);
                float s = Mathf.Max(6, (float)Balance.CastleRadius * ppm);
                DrawRect(new Rect2(bp - new Vector2(s, s) / 2, new Vector2(s, s)), new Color(col, 0.85f));
                DrawRect(new Rect2(bp - new Vector2(s, s) / 2, new Vector2(s, s)), Colors.White, false, 1.5f);
            }
            DrawString(font, cc + new Vector2(-40, -(float)Balance.CircleRadius * ppm - 8), $"{p.Name}  {p.Hp:0}", HorizontalAlignment.Left, -1, 16, ally ? UiStyle.Good : new Color(1f, 0.6f, 0.5f));
        }

        // Own hits
        foreach (var (pos, time, radius) in _hits)
        {
            float age = (float)(m.Time - time);
            float alpha = Mathf.Clamp(1 - age / 120f, 0.25f, 1f);
            var hp = ToScreen(pos.X, pos.Z);
            DrawCircle(hp, 4, new Color(1f, 0.6f, 0.2f, alpha));
            DrawArc(hp, (float)radius * ppm, 0, Mathf.Tau, 24, new Color(1f, 0.6f, 0.2f, alpha * 0.3f), 1);
        }

        // Own base
        DrawRect(new Rect2(myScreen - new Vector2(9, 9), new Vector2(18, 18)), new Color(0.3f, 0.9f, 0.4f));
        DrawString(font, myScreen + new Vector2(14, 6), T("map.you"), HorizontalAlignment.Left, -1, 18, new Color(0.4f, 1f, 0.5f));

        // Aim line and predicted point (no wind)
        var aimPoint = new Vec2(myPos.X, myPos.Z) + new Vec2(System.Math.Sin(_aim.Azimuth), -System.Math.Cos(_aim.Azimuth)) * _aim.Distance;
        var ap = ToScreen(aimPoint.X, aimPoint.Z);
        DrawLine(myScreen, ap, new Color(1f, 0.8f, 0.4f, 0.6f), 1.5f);
        DrawArc(ap, 10, 0, Mathf.Tau, 24, UiStyle.Accent, 2);
        DrawLine(ap - new Vector2(16, 0), ap + new Vector2(16, 0), UiStyle.Accent, 1.5f);
        DrawLine(ap - new Vector2(0, 16), ap + new Vector2(0, 16), UiStyle.Accent, 1.5f);

        // Shells in flight (own: whole path, enemy: after apex only)
        foreach (var s in m.Shells)
        {
            if (!s.Launched) continue;
            bool friendly = m.AreAllies(_me, s.Shot.ShooterId);
            if (!friendly && s.Sim.Velocity.Y > 0) continue;
            var sp = ToScreen(s.Sim.Position.X, s.Sim.Position.Z);
            DrawCircle(sp, 3.5f, s.Shot.ShooterId == _me ? UiStyle.Accent : friendly ? UiStyle.Good : UiStyle.Danger);
        }

        // Title, legend, scale bar
        DrawString(font, new Vector2(30, 46), T("map.title"), HorizontalAlignment.Left, -1, 26, UiStyle.Accent);
        DrawString(font, new Vector2(30, 72), T("map.hint"), HorizontalAlignment.Left, -1, 15, UiStyle.Dim);
        float bar = 500 * ppm;
        var bl = new Vector2(30, Size.Y - 40);
        DrawLine(bl, bl + new Vector2(bar, 0), UiStyle.Text, 2);
        DrawLine(bl, bl - new Vector2(0, 8), UiStyle.Text, 2);
        DrawLine(bl + new Vector2(bar, 0), bl + new Vector2(bar, -8), UiStyle.Text, 2);
        DrawString(font, bl + new Vector2(0, -14), Localization.T("unit.m_value", 500), HorizontalAlignment.Left, -1, 14, UiStyle.Text);
    }

    private void DrawDashedCircle(Vector2 c, float r, Color color)
    {
        const int n = 120;
        for (int i = 0; i < n; i += 2)
        {
            float a0 = Mathf.Tau * i / n, a1 = Mathf.Tau * (i + 1) / n;
            DrawLine(c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r, c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r, color, 1.5f);
        }
    }
}
