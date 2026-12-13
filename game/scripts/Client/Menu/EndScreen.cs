using System.Linq;
using Artillery.Core;
using Godot;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>Shown when the match is over: result, final scoreboard, play again / main menu.</summary>
public partial class EndScreen : Control
{
    public static EndScreen Create(MatchState m, int me, App app, GameArgs args)
    {
        var s = new EndScreen { Name = "EndScreen" };
        s.SetAnchorsPreset(LayoutPreset.FullRect);
        s.Build(m, me, app, args);
        return s;
    }

    private void Build(MatchState m, int me, App app, GameArgs args)
    {
        AddChild(UiStyle.Veil(0.55f));
        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var col = new VBoxContainer { CustomMinimumSize = new Vector2(900, 0) };
        col.AddThemeConstantOverride("separation", 12);
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.03f, 0.04f, 0.06f, 0.92f), 1, 6, 34));
        panel.AddChild(col);
        center.AddChild(panel);

        var winner = m.Player(m.WinnerId);
        bool won = m.WinnerId == me;
        var title = UiStyle.Label(T(won ? "end.victory" : "end.defeat"), 64, won ? UiStyle.Accent : UiStyle.Danger);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(title);
        var sub = UiStyle.Label(T("end.winner", winner.Name, winner.Kills, winner.DamageDealt.ToString("0")), 22);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(sub);
        int secs = (int)m.Time;
        var dur = UiStyle.Label(T("end.duration", $"{secs / 60}:{secs % 60:00}"), 16, UiStyle.Dim);
        dur.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(dur);
        col.AddChild(new HSeparator());

        var grid = new GridContainer { Columns = 5 };
        grid.AddThemeConstantOverride("h_separation", 40);
        grid.AddThemeConstantOverride("v_separation", 8);
        grid.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        col.AddChild(grid);
        foreach (var h in new[] { "score.name", "score.kills", "score.deaths", "score.damage", "score.weapon" })
            grid.AddChild(UiStyle.Label(T(h), 16, UiStyle.Dim));
        int place = 1;
        foreach (var p in m.Players.OrderByDescending(p => p.Kills).ThenByDescending(p => p.DamageDealt))
        {
            var c = p.Id == me ? UiStyle.Accent : UiStyle.Text;
            grid.AddChild(UiStyle.Label($"{place++}. {p.Name}", 20, c));
            grid.AddChild(UiStyle.Label(p.Kills.ToString(), 20, c));
            grid.AddChild(UiStyle.Label(p.Deaths.ToString(), 20, c));
            grid.AddChild(UiStyle.Label(p.DamageDealt.ToString("0"), 20, c));
            grid.AddChild(UiStyle.Label(T(Balance.Weapon(p.Weapon).Key), 20, c));
        }

        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 16) });
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 24);
        col.AddChild(buttons);
        var again = UiStyle.Button(T("end.again"), () =>
        {
            var next = args.Copy();
            if (next.RandomSeed) next.Seed = GameArgs.NewSeed();
            app.StartMatch(next);
        }, 260);
        buttons.AddChild(again);
        buttons.AddChild(UiStyle.Button(T("end.menu"), app.ShowMenu, 260));
        again.CallDeferred(Control.MethodName.GrabFocus);
    }
}
