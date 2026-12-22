using System;
using System.Collections.Generic;
using System.Linq;
using Artillery.Core;
using Godot;
using NightArtillery.Net;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>A siege against bots: where the player stands, and who else is there.</summary>
public sealed record SiegePlan(SiegeSide Side, int Group, SiegeMapId Map, MapStyle Style, BotSkill Skill, SiegeBotCount Bots);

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
    public bool Scripted => _cli.ScreenshotDir != null || _cli.PreviewDir != null || _cli.UiShotsDir != null || _cli.SiegeShotsDir != null || _cli.Film != null;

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
        Settings.ApplyMicrophone();
        AddChild(Audio.VoiceChat.Create(Settings));
        Audio.VoiceChat.Instance!.Tone = _cli.Tone;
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
        if (!scripted)
        {
            Settings.ApplyWindow();
            if (_cli.BenchmarkFile != null) Graphics.ApplyPace(VSync.Off, 0); // nothing may hold the numbers down
            else Graphics.ApplyPace(Settings.VSync, Settings.FpsLimit);
        }

        if (_cli.PreviewDir != null) Swap(ModelPreview.Create(_cli.PreviewDir));
        else if (_cli.UiShotsDir != null) _ = UiShots.Run(this, _cli.UiShotsDir);
        else if (_cli.Siege is { } side) StartSiege(new SiegePlan(side, 0, _cli.SiegeMap ?? Settings.SiegeMap, _cli.Style, BotSkill.Normal, default));
        else if (_cli.HostFromCli) HostGame(_cli.Name, _cli.Port, _cli.FillTo, _cli.Style, _cli.Password);
        else if (_cli.Connect != null && LanDiscovery.ParseAddress(_cli.Connect) is { } a) JoinGame(a.Host, a.Port, _cli.Name, _cli.Password);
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
    public Error HostGame(string name, int port, int fillTo, MapStyle style, string password = "")
    {
        var err = Net.Host(name, port, fillTo);
        if (err != Error.Ok) return err;
        Net.Server!.Password = password;
        Net.Server.SetStyle(style);
        Net.Server.SetBotSkill(Settings.BotSkill);
        Net.Server.SetMode(_cli.HostFromCli ? _cli.Mode : Settings.Mode);
        Net.Server.SetSiegeMap(_cli.SiegeMap ?? Settings.SiegeMap);
        if (!_cli.HostFromCli) Net.Server.SetSiegeBots(Settings.SiegeBots);
        Follow(Net.Client!);
        if (!_cli.HostFromCli) Net.Client!.Send(new JoinGroup(Settings.SiegeSide, Settings.SiegeGroup));
        Swap(LobbyScreen.Create(this));
        return Error.Ok;
    }

    /// <summary>The lobby of a siege against bots only, as it was left last time.</summary>
    public void OpenSiegeLobby()
    {
        Net.HostLocal(Settings.Name);
        var server = Net.Server!;
        server.SetStyle(Settings.Style);
        server.SetBotSkill(Settings.BotSkill);
        server.SetMode(GameMode.Siege);
        server.SetSiegeMap(Settings.SiegeMap);
        server.SetSiegeBots(Settings.SiegeBots);
        Follow(Net.Client!);
        Net.Client!.Send(new JoinGroup(Settings.SiegeSide, Settings.SiegeGroup));
        Swap(LobbyScreen.Create(this));
    }

    /// <summary>Keys that servers gave us in place of our own, which someone else there already used (one account twice).</summary>
    private readonly System.Collections.Generic.Dictionary<string, ulong> _givenKeys = new();

    public void JoinGame(string host, int port, string name, string password = "")
    {
        Settings.Save(); // the secret behind the key must outlive a crash
        ulong own = Settings.SeatKey(host, port);
        string server = $"{host}:{port}";
        if (Net.Join(host, port, name, _givenKeys.GetValueOrDefault(server, own), password) != Error.Ok)
        {
            ShowMenu(T("net.failed"));
            return;
        }
        var client = Net.Client!;
        Follow(client);
        client.MatchStarted += () =>
        {
            if (client.RejoinKey == own) _givenKeys.Remove(server);
            else _givenKeys[server] = client.RejoinKey;
        };
        client.RejectedByServer += () => Callable.From(() =>
        {
            if (client.Reason is RejectReason.NeedPassword or RejectReason.WrongPassword) AskPassword(host, port, name);
        }).CallDeferred();
        Swap(LobbyScreen.Create(this, server));
    }

    private void AskPassword(string host, int port, string name)
    {
        if (_current is not MainMenu menu) return;
        var ask = new ConfirmationDialog { Title = T("mp.password"), OkButtonText = T("mp.connect"), CancelButtonText = T("mp.cancel") };
        var col = new VBoxContainer();
        col.AddChild(UiStyle.Label(T("mp.password_ask", $"{host}:{port}"), 18, UiStyle.Text));
        var field = new LineEdit { MaxLength = NetCodec.MaxPasswordLength, CustomMinimumSize = new Vector2(380, 0) };
        col.AddChild(field);
        ask.AddChild(col);
        ask.RegisterTextEnter(field);
        ask.Confirmed += () => JoinGame(host, port, name, field.Text);
        menu.AddChild(ask);
        ask.PopupCentered();
        field.GrabFocus();
    }

    /// <summary>The leader sends someone away, after a question: a slip of the mouse would cost them half an hour.</summary>
    public void AskKick(Node over, string player, Action? done = null)
    {
        var client = Net.Client;
        var ask = new ConfirmationDialog
        {
            Title = T("kick.title"), DialogText = T("kick.ask", player, (int)(ServerSession.KickBan / 60)), DialogAutowrap = true,
            OkButtonText = T("kick.do"), CancelButtonText = T("mp.cancel"), ProcessMode = ProcessModeEnum.Always,
        };
        ask.Confirmed += () =>
        {
            client?.Send(new KickPlayer(player));
            done?.Invoke();
        };
        over.AddChild(ask);
        ask.PopupCentered(new Vector2I(520, 180));
    }

    /// <summary>Switches screens as the server moves the client between the lobby and matches.</summary>
    private void Follow(ClientSession client)
    {
        client.Send(new SetProfile(client.Name, _cli.Team, Settings.Look));
        bool Current() => Net.Client == client;
        client.MatchStarted += () => Callable.From(() =>
        {
            if (!Current()) return;
            if (client.Siege is { } siege)
            {
                GD.Print($"Siege started: you are {siege.SeatOf(client.LocalId)}");
                Swap(Siege.SiegeGame.CreateOnline(this, client));
                return;
            }
            if (client.Match == null) return;
            GD.Print($"Match started: {client.Match.Players.Count} players, you are #{client.LocalId}");
            var args = ArgsFromSettings();
            args.Graphics = args.Graphics with { Trees = _cli.Graphics.Trees };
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
                if (_cli.Group is { } g && l.You >= 0 && (l.Players[l.You].Side, l.Players[l.You].Group) != g) client.Send(new JoinGroup(g.Side, g.Group));
                if (l.Players.Length > 1 && l.Players[l.You].IsLeader && l.Problem() == StartProblem.None) client.Send(new StartRequest());
            }
            if (_current is not LobbyScreen) Swap(LobbyScreen.Create(this));
        }).CallDeferred();
        client.RejectedByServer += () => Callable.From(() =>
        {
            GD.Print($"Turned away: {client.Reason}");
            if (Current()) ShowMenu(T($"reject.{client.Reason}"));
        }).CallDeferred();
    }

    private void RunDedicated()
    {
        Engine.MaxFps = 60; // nothing to draw; don't burn a CPU core
        string name = _cli.Name == "Vlad" ? "Undershot" : _cli.Name;
        var err = Net.RunDedicated(name, _cli.Port, _cli.FillTo);
        if (err != Error.Ok)
        {
            GD.PrintErr($"Could not listen on UDP {_cli.Port}: {err}");
            GetTree().Quit(1);
            return;
        }
        if (_cli.PublicAddress != null) (Net.Public, Net.PublicAddress) = (true, _cli.PublicAddress);
        Net.Server!.Password = _cli.Password;
        Net.Server.SetStyle(_cli.Style);
        Net.Server.SetBotSkill(_cli.BotSkill);
        Net.Server.SetMode(_cli.Mode);
        Net.Server.SetSiegeMap(_cli.SiegeMap ?? default);
        GD.Print($"Dedicated server \"{name}\" on UDP {_cli.Port}, bots ({_cli.BotSkill}) fill up to {_cli.FillTo} players, map {_cli.Style.Biome}, {_cli.Style.Time}.");
        GD.Print($"Same network: {string.Join(", ", NetNode.LocalAddresses())}. Whoever joins first leads the lobby and starts the match.");
    }

    public void StartMatch(GameArgs args)
    {
        Swap(Main.Create(args.Copy(), this));
    }

    /// <summary>The first-person siege against bots. The rules run right here, without the lobby's server, so it can be paused.</summary>
    public void StartSiege(SiegePlan plan)
    {
        Net.Stop();
        if (_cli.Siege == null) // not a dev run
        {
            (Settings.SiegeSide, Settings.SiegeGroup, Settings.SiegeMap, Settings.Style, Settings.BotSkill, Settings.SiegeBots) = (plan.Side, plan.Group, plan.Map, plan.Style, plan.Skill, plan.Bots);
            Settings.Save();
        }
        Swap(Siege.SiegeGame.Create(this, plan, _cli.BenchmarkFile != null ? 2024 : GameArgs.NewSeed(), _cli.SiegeShotsDir));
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
