using System;
using Artillery.Core;
using Godot;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>First-match hints: one task at a time, the next one comes once the player has done it.</summary>
public partial class Tutorial : PanelContainer
{
    private Main _main = null!;
    private Action _done = null!;
    private Label _title = null!, _text = null!;
    private int _step = -1;
    private double _azimuth, _distance, _shown;
    private int _shots, _loads, _impacts;
    private bool _mapSeen, _shopSeen, _coverSeen;
    private const int Steps = 7;

    public static Tutorial Create(Main main, Action done)
    {
        var t = new Tutorial { Name = "Tutorial", _main = main, _done = done, MouseFilter = MouseFilterEnum.Ignore };
        t.AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.03f, 0.04f, 0.06f, 0.88f), 2, 6, 18));
        var col = new VBoxContainer();
        t._title = UiStyle.Label("", 20, UiStyle.Accent);
        t._text = UiStyle.Label("", 18);
        t._text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        t._text.CustomMinimumSize = new Vector2(400, 0);
        col.AddChild(t._title);
        col.AddChild(t._text);
        col.AddChild(UiStyle.Label(T("tut.skip"), 14, UiStyle.Dim));
        t.AddChild(col);
        t.Position = new Vector2(24, 240);
        return t;
    }

    public override void _Ready() => Next();

    public void OnEvent(GameEvent e)
    {
        switch (e)
        {
            case ShotFired s when s.ShooterId == _main.LocalId: _shots++; break;
            case LoadStepped { Stage: > 0 } l when l.PlayerId == _main.LocalId: _loads++; break;
            case ShellImpact i when i.ShooterId == _main.LocalId: _impacts++; break;
        }
    }

    private void Next()
    {
        _step++;
        if (_step >= Steps) { Finish(); return; }
        (_azimuth, _distance, _shown) = (_main.Aim.Azimuth, _main.Aim.Distance, 0);
        _shots = _loads = _impacts = 0;
        _mapSeen = _shopSeen = _coverSeen = false;
        _title.Text = T("tut.title", _step + 1, Steps);
        _text.Text = T($"tut.{_step}");
    }

    public void Finish()
    {
        _done();
        QueueFree();
    }

    public override void _Process(double delta)
    {
        _shown += delta;
        _text.Text = T($"tut.{_step}"); // the keys may be changed on the way
        _mapSeen |= _main.Map.Visible;
        _shopSeen |= _main.Shop.Visible;
        _coverSeen |= _main.Host.Match.Player(_main.LocalId).InCover;
        bool turned = Math.Abs(_main.Aim.Azimuth - _azimuth) > 0.05, ranged = Math.Abs(_main.Aim.Distance - _distance) > 20;
        bool done = _step switch
        {
            0 => turned && ranged,
            1 => _mapSeen && !_main.Map.Visible && (turned || ranged),
            2 => _shots > 0,
            3 => _loads >= 2,
            4 => _impacts > 0 && _shown > 8,
            5 => _coverSeen,
            _ => _shopSeen && !_main.Shop.Visible,
        };
        if (done) Next();
    }
}
