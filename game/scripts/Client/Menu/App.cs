using System;
using Godot;

namespace NightArtillery.Client;

/// <summary>
/// Root node: loads settings, then shows the main menu or, when the command line asks for it, starts a match at once.
/// Owns the switch between the menu and matches.
/// </summary>
public partial class App : Node
{
    public Settings Settings { get; private set; } = null!;
    private Node? _current;
    private GameArgs _cli = null!;

    public override void _Ready()
    {
        Settings = Settings.Load();
        _cli = GameArgs.Parse(OS.GetCmdlineUserArgs(), Settings);
        Localization.Install(_cli.Locale);
        UiStyle.InstallTheme();
        Audio.Sfx.Install(this, Settings);
        if (_cli.ExportSoundsDir != null)
        {
            Audio.SoundBank.Export(_cli.ExportSoundsDir);
            GetTree().Quit();
            return;
        }
        ProcessMode = ProcessModeEnum.Always;

        bool scripted = _cli.ScreenshotDir != null || _cli.PreviewDir != null || _cli.UiShotsDir != null;
        if (!scripted) Settings.ApplyWindow();

        if (_cli.PreviewDir != null) Swap(ModelPreview.Create(_cli.PreviewDir));
        else if (_cli.UiShotsDir != null) _ = UiShots.Run(this, _cli.UiShotsDir);
        else if (_cli.StartsMatch) StartMatch(_cli);
        else ShowMenu();
    }

    public void ShowMenu() => Swap(MainMenu.Create(this));

    public void StartMatch(GameArgs args)
    {
        Swap(Main.Create(args.Copy(), this));
    }

    /// <summary>Match setup from the saved settings (menu's "new game").</summary>
    public GameArgs ArgsFromSettings()
    {
        var a = GameArgs.FromSettings(Settings);
        a.Locale = Settings.Locale;
        return a;
    }

    public void Quit()
    {
        Settings.Save();
        GetTree().Quit();
    }

    private void Swap(Node next)
    {
        GetTree().Paused = false;
        if (_current != null)
        {
            RemoveChild(_current);
            _current.QueueFree();
        }
        _current = next;
        AddChild(next);
    }

    public Node? Current => _current;
}
