using System;
using System.Linq;
using Artillery.Core;
using Godot;
using NightArtillery.Net;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>
/// Root node: loads settings, then shows the main menu or, when the command line asks for it, starts a match at once.
/// Owns the switch between the menu, the network lobby and matches, and the network connection that outlives them.
/// </summary>
public partial class App : Node
{
    public Settings Settings { get; private set; } = null!;
    private Node? _current;
    private GameArgs _cli = null!;
    public NetNode Net { get; private set; } = null!;
    public GameArgs Cli => _cli;

    /// <summary>A dev run that drives itself (screenshots, previews).</summary>
    public bool Scripted => _cli.ScreenshotDir != null || _cli.PreviewDir != null || _cli.UiShotsDir != null;

    public override void _Ready()
    {
        CrashLog.Install();
        Settings = Settings.Load();
        Account = new Account(Settings);
        // An expired session only drops back to playing without an account; the menu shows "Sign in" again.
        Account.Expired += () => { if (_current is MainMenu) ShowMenu(); };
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
        Net = NetNode.Create();
        AddChild(Net);
        Net.Failed += key => ShowMenu(T(key));

        if (_cli.Server)
        {
            RunDedicated();
            return;
        }

        bool scripted = Scripted;
        if (!scripted) Settings.ApplyWindow();

        if (_cli.PreviewDir != null) Swap(ModelPreview.Create(_cli.PreviewDir));
        else if (_cli.UiShotsDir != null) _ = UiShots.Run(this, _cli.UiShotsDir);
        else if (_cli.HostFromCli) HostGame(_cli.Name, _cli.Port, _cli.FillTo, _cli.Style);
        else if (_cli.Connect != null && LanDiscovery.ParseAddress(_cli.Connect) is { } a) JoinGame(a.Host, a.Port, _cli.Name);
        else if (_cli.StartsMatch) StartMatch(_cli);
        else
        {
            // The game is playable without an account (bots, LAN, join by address); signing in is offered in the menu.
            ShowMenu();
            // Keeps friends informed that this player is in the game, and saves hours and achievements
            var heartbeat = new Godot.Timer { WaitTime = 20, Autostart = true };
            AddChild(heartbeat);
            heartbeat.Timeout += () => _ = Account.Sync();
            _ = Account.Sync();
            _ = Updater.Run(this, () => _current is MainMenu);
            OfferCrashReport();
        }
    }

    /// <summary>After a crash, asks once whether to send its file; nothing leaves the computer without a yes.</summary>
    private void OfferCrashReport()
    {
        if (CrashLog.TakeUnsent() is not { } report) return;
        var ask = new ConfirmationDialog
        {
            Title = T("crash.title"), DialogText = T("crash.ask"), DialogAutowrap = true,
            OkButtonText = T("crash.send"), CancelButtonText = T("crash.no"),
        };
        ask.Confirmed += () => _ = CrashLog.Send(report);
        AddChild(ask);
        ask.PopupCentered(new Vector2I(520, 200));
    }

    public Account Account { get; private set; } = null!;

    public void AskToSignIn() => AddChild(LoginScreen.Create(this));

    public void SignedIn(AccountReply reply, bool registered)
    {
        Account.SignIn(reply, registered);
        GetNodeOrNull("Login")?.QueueFree();
        ShowMenu();
        _ = Account.Sync();
    }

    public async System.Threading.Tasks.Task SignOut()
    {
        await Account.SignOut();
        ShowMenu();
    }

    /// <returns>Null when the account is gone, else the error key.</returns>
    public async System.Threading.Tasks.Task<string?> DeleteAccount(string password)
    {
        var error = await Account.Delete(password);
        if (error == null) ShowMenu(T("acc.deleted"));
        return error;
    }

    public override void _Process(double delta)
    {
        if (_current is Main) Account?.AddPlayTime(delta);
    }

    /// <summary>Main menu. Leaves any network game (a host's server closes with it).</summary>
    public void ShowMenu(string? notice = null)
    {
        Net.Stop();
        Swap(MainMenu.Create(this, notice));
        _ = Account.Sync(); // what the match just earned
    }

    // ───────────── Network ─────────────

    /// <summary>Starts a server in this game and opens the lobby as its host.</summary>
    public Error HostGame(string name, int port, int fillTo, MapStyle style)
    {
        var err = Net.Host(name, port, fillTo);
        if (err != Error.Ok) return err;
        Net.Server!.SetStyle(style);
        Net.Server.SetBotSkill(Settings.BotSkill);
        Net.Server.SetMode(_cli.HostFromCli ? _cli.Mode : Settings.Mode);
        Follow(Net.Client!);
        Swap(LobbyScreen.Create(this));
        return Error.Ok;
    }

    public void JoinGame(string host, int port, string name)
    {
        if (Net.Join(host, port, name, Settings.RejoinKey) != Error.Ok)
        {
            ShowMenu(T("net.failed"));
            return;
        }
        Follow(Net.Client!);
        Swap(LobbyScreen.Create(this, $"{host}:{port}"));
    }

    /// <summary>Switches screens as the server moves the client between the lobby and matches.</summary>
    private void Follow(ClientSession client)
    {
        client.Send(new SetProfile(client.Name, _cli.Team, Settings.Look));
        bool Current() => Net.Client == client;
        client.MatchStarted += () => Callable.From(() =>
        {
            if (!Current() || client.Match == null) return;
            GD.Print($"Match started: {client.Match.Players.Count} players, you are #{client.LocalId}");
            Settings.RejoinKey = client.RejoinKey;
            Settings.Save();
            var args = ArgsFromSettings();
            args.TreeDensity = _cli.TreeDensity;
            Swap(Main.CreateOnline(args, this, client));
        }).CallDeferred();
        client.LobbyChanged += () => Callable.From(() =>
        {
            if (!Current()) return;
            if (_cli.AutoReady && client.Lobby is { } l)
            {
                // Dev (network tests): everyone is ready, the leader starts once there are two players
                client.SetReady(true);
                if (_cli.Crew != null && l.You >= 0 && l.Players[l.You].CrewOf != _cli.Crew && l.Players.Any(p => p.Name == _cli.Crew))
                    client.Send(new JoinCrew(_cli.Crew));
                if (l.Players.Length > 1 && l.Players[l.You].IsLeader && l.Problem() == StartProblem.None) client.Send(new StartRequest());
            }
            if (_current is not LobbyScreen) Swap(LobbyScreen.Create(this));
        }).CallDeferred();
        client.RejectedByServer += () => Callable.From(() =>
        {
            if (Current()) ShowMenu(T($"reject.{client.Reason}"));
        }).CallDeferred();
    }

    private void RunDedicated()
    {
        Engine.MaxFps = 60; // nothing to draw; don't burn a CPU core
        string name = _cli.Name == "Vlad" ? "Night Artillery" : _cli.Name;
        var err = Net.RunDedicated(name, _cli.Port, _cli.FillTo);
        if (err != Error.Ok)
        {
            GD.PrintErr($"Could not listen on UDP {_cli.Port}: {err}");
            GetTree().Quit(1);
            return;
        }
        if (_cli.PublicAddress != null) (Net.Public, Net.PublicAddress) = (true, _cli.PublicAddress);
        Net.Server!.SetStyle(_cli.Style);
        Net.Server.SetBotSkill(_cli.BotSkill);
        Net.Server.SetMode(_cli.Mode);
        GD.Print($"Dedicated server \"{name}\" on UDP {_cli.Port}, bots ({_cli.BotSkill}) fill up to {_cli.FillTo} players, map {_cli.Style.Biome}, {_cli.Style.Time}.");
        GD.Print($"Same network: {string.Join(", ", NetNode.LocalAddresses())}. Whoever joins first leads the lobby and starts the match.");
    }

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
