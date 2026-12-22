using Artillery.Core;
using Godot;

namespace NightArtillery.Client;

/// <summary>The gun drill: a marker runs along the reload, press E inside each lit window.</summary>
public partial class LoadBar : Control
{
    public PlayerState Player = null!;
    /// <summary>This person loads (or nobody else does).</summary>
    public bool Mine = true;
    private double _flash;
    private bool _flashGood;

    public static LoadBar Create(PlayerState player) =>
        new() { Player = player, CustomMinimumSize = new Vector2(520, 62), MouseFilter = MouseFilterEnum.Ignore };

    public void Flash(bool good)
    {
        _flash = 0.35;
        _flashGood = good;
    }

    public override void _Process(double delta)
    {
        _flash -= delta;
        Visible = Player.Alive && !Player.InCover && Player.MoveTimer <= 0 && Player.Rounds > 0 && !Player.GunLeft && (Player.ReloadTimer > 0 || _flash > 0);
        if (Visible) QueueRedraw();
    }

    public override void _Draw()
    {
        var font = GetThemeDefaultFont();
        const float top = 26, h = 20;
        var bar = new Rect2(0, top, Size.X, h);
        DrawRect(bar, new Color(0, 0, 0, 0.65f));
        float now = (float)Player.ReloadProgress;
        DrawRect(new Rect2(0, top, Size.X * now, h), new Color(UiStyle.Accent, 0.25f));
        int stage = Player.LoadStage;
        for (int i = 0; i < Balance.LoadSteps; i++)
        {
            float from = (float)(Balance.LoadMarks[i] - Balance.LoadWindow), to = (float)(Balance.LoadMarks[i] + Balance.LoadWindow);
            bool next = stage == i, hot = next && now >= from && now <= to;
            var c = stage < 0 ? new Color(0.4f, 0.4f, 0.4f, 0.4f) : stage > i ? UiStyle.Good : hot ? Colors.White : new Color(UiStyle.Accent, next ? 0.8f : 0.35f);
            DrawRect(new Rect2(Size.X * from, top, Size.X * (to - from), h), c);
            string name = Localization.T($"load.{i}");
            float w = font.GetStringSize(name, HorizontalAlignment.Left, -1, 15).X;
            DrawString(font, new Vector2(Size.X * (float)Balance.LoadMarks[i] - w / 2, top - 8), name, HorizontalAlignment.Left, -1, 15, c with { A = 1 });
            if (next && Mine) DrawString(font, new Vector2(Size.X * (float)Balance.LoadMarks[i] - 5, top + 16), Controls.Name(Act.Load), HorizontalAlignment.Left, -1, 16, Colors.Black);
        }
        DrawRect(new Rect2(Size.X * now - 2, top - 5, 4, h + 10), Colors.White);
        if (_flash > 0) DrawRect(bar, (_flashGood ? UiStyle.Good : UiStyle.Danger) with { A = (float)_flash * 1.6f });
        DrawRect(bar, UiStyle.Border, false, 1);
    }
}
