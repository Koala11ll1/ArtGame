using System;
using System.Linq;
using System.Threading.Tasks;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>The account tab of the main menu: hours, achievements, friends and the chat with them.</summary>
public partial class AccountPanel : PanelContainer
{
    private App _app = null!;
    private Action _achievements = null!;
    private VBoxContainer _col = null!;
    private Label _stats = null!, _status = null!;
    private VBoxContainer _friends = null!, _lines = null!, _talk = null!;
    private ScrollContainer _scroll = null!;
    private Label _with = null!;
    private SubViewport _stage = null!;
    private Soldier? _figure;
    private Friend? _open;
    private string _shownFriends = "-", _shownChat = "-";
    private bool _asking;

    public static AccountPanel Create(App app, Action achievements) =>
        new() { Name = "AccountPanel", CustomMinimumSize = new Vector2(640, 0), _app = app, _achievements = achievements };

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.03f, 0.04f, 0.06f, 0.94f), 1, 6, 26));
        _col = new VBoxContainer();
        _col.AddThemeConstantOverride("separation", 10);
        AddChild(_col);
        var s = _app.Settings;
        var top = new HBoxContainer();
        _col.AddChild(top);
        var about = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        about.AddThemeConstantOverride("separation", 10);
        top.AddChild(about);
        about.AddChild(UiStyle.Label(s.Nick, 28, UiStyle.Accent));
        about.AddChild(UiStyle.Label(s.Email, 16, UiStyle.Dim));
        _stats = UiStyle.Label("", 18, UiStyle.Text);
        about.AddChild(_stats);
        about.AddChild(CharacterPicker());
        top.AddChild(Preview());
        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 12);
        _col.AddChild(buttons);
        buttons.AddChild(UiStyle.Button(T("menu.achievements"), _achievements, 280));
        buttons.AddChild(UiStyle.Button(T("acc.sign_out"), () => _ = _app.SignOut(), 280));
        _col.AddChild(DeleteRow());

        _col.AddChild(new HSeparator());
        _col.AddChild(UiStyle.Label(T("acc.friends"), 22, UiStyle.Accent));
        var add = new HBoxContainer();
        add.AddThemeConstantOverride("separation", 12);
        _col.AddChild(add);
        var who = new LineEdit { PlaceholderText = T("acc.friend_nick"), MaxLength = NetCodec.MaxNameLength, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        add.AddChild(who);
        async Task Add()
        {
            if (who.Text.Trim() == "") return;
            if (await Act("friend", new { nick = who.Text })) who.Text = "";
        }
        who.TextSubmitted += text => _ = Add();
        add.AddChild(UiStyle.Button(T("acc.add"), () => _ = Add(), 180));
        _status = UiStyle.Label("", 16, UiStyle.Danger);
        _col.AddChild(_status);
        _friends = new VBoxContainer();
        _friends.AddThemeConstantOverride("separation", 6);
        _col.AddChild(_friends);

        _talk = new VBoxContainer { Visible = false };
        _talk.AddThemeConstantOverride("separation", 8);
        _col.AddChild(_talk);
        _talk.AddChild(new HSeparator());
        _with = UiStyle.Label("", 20, UiStyle.Accent);
        _talk.AddChild(_with);
        _scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 180), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _talk.AddChild(_scroll);
        _lines = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _scroll.AddChild(_lines);
        var say = new LineEdit { PlaceholderText = T("acc.message"), MaxLength = 200 };
        say.TextSubmitted += text =>
        {
            say.Text = "";
            if (text.Trim() != "") _ = Talk(text);
        };
        _talk.AddChild(say);

        var timer = new Timer { WaitTime = 3, Autostart = true };
        AddChild(timer);
        timer.Timeout += () => _ = Refresh();
        Redraw();
        _ = Refresh();
    }

    private Control CharacterPicker()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        row.AddChild(UiStyle.Label(T("look.character"), 18, UiStyle.Dim));
        var pick = new OptionButton { CustomMinimumSize = new Vector2(220, 0) };
        var values = Enum.GetValues<CharacterStyle>();
        foreach (var v in values) pick.AddItem(T($"look.CharacterStyle.{v}"));
        pick.Selected = Array.IndexOf(values, _app.Settings.Look.Character);
        pick.ItemSelected += i =>
        {
            _app.Settings.Look = _app.Settings.Look with { Character = values[i] };
            _app.Settings.Save();
            ShowFigure();
            _ = _app.Account.Sync();
        };
        row.AddChild(pick);
        return row;
    }

    private Control Preview()
    {
        var view = new SubViewportContainer { Stretch = true, CustomMinimumSize = new Vector2(180, 250), MouseFilter = MouseFilterEnum.Ignore };
        _stage = new SubViewport { OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X };
        view.AddChild(_stage);
        _stage.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.07f, 0.08f, 0.1f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.75f, 0.8f, 0.9f), AmbientLightEnergy = 0.6f,
                TonemapMode = Godot.Environment.ToneMapper.Agx,
            },
        });
        _stage.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-35, 155, 0), LightEnergy = 1.6f });
        var cam = new Camera3D { Fov = 30 };
        _stage.AddChild(cam);
        cam.Position = new Vector3(0, 1.05f, -4.2f);
        cam.RotationDegrees = new Vector3(-2, 180, 0);
        ShowFigure();
        return view;
    }

    /// <summary>"Delete account": asks for the password, then erases the account on the service.</summary>
    private Control DeleteRow()
    {
        var box = new VBoxContainer();
        var open = UiStyle.Button(T("acc.delete"), () => { }, 280);
        box.AddChild(open);
        var confirm = new VBoxContainer { Visible = false };
        confirm.AddThemeConstantOverride("separation", 8);
        box.AddChild(confirm);
        var warn = UiStyle.Label(T("acc.delete_warn"), 16, UiStyle.Danger);
        warn.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        warn.CustomMinimumSize = new Vector2(560, 0);
        confirm.AddChild(warn);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        confirm.AddChild(row);
        var password = new LineEdit { PlaceholderText = T("acc.password"), Secret = true, MaxLength = 100, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(password);
        var status = UiStyle.Label("", 16, UiStyle.Danger);
        Button go = null!;
        async Task Delete()
        {
            if (password.Text == "") return;
            go.Disabled = true;
            status.Text = T("acc.wait");
            var error = await _app.DeleteAccount(password.Text);
            if (!IsInstanceValid(this)) return;
            go.Disabled = false;
            status.Text = error == null ? "" : T($"acc.err.{error}");
        }
        go = UiStyle.Button(T("acc.delete_confirm"), () => _ = Delete(), 220);
        row.AddChild(go);
        password.TextSubmitted += text => _ = Delete();
        confirm.AddChild(status);
        open.Pressed += () =>
        {
            confirm.Visible = !confirm.Visible;
            if (confirm.Visible) password.GrabFocus();
        };
        return box;
    }

    private void ShowFigure()
    {
        _figure?.QueueFree();
        _figure = Soldier.Create(ProfilePanel.ColorFor(Team.None), Outfit.Gunner, 0.37f, _app.Settings.Look);
        _stage.AddChild(_figure);
    }

    public override void _Process(double delta)
    {
        if (_figure != null) _figure.Rotation = new Vector3(0, Mathf.Sin(Time.GetTicksMsec() / 1800f) * 0.7f, 0);
    }

    /// <summary>Dev (menu screenshots).</summary>
    public void OpenFirstChat() => Open(_app.Account.Profile?.Friends.FirstOrDefault(f => f.State == "friend"));

    private async Task Refresh()
    {
        if (_asking) return;
        _asking = true;
        try
        {
            await _app.Account.Sync();
            if (!IsInstanceValid(this)) return;
            Redraw();
            if (_open != null) await Talk(null);
        }
        finally { _asking = false; }
    }

    private async Task<bool> Act(string action, object body)
    {
        var error = await _app.Account.Act(action, body);
        if (!IsInstanceValid(this)) return false;
        _status.Text = error == null ? "" : T($"acc.err.{error}");
        Redraw();
        return error == null;
    }

    private void Redraw()
    {
        var done = new Achievements(_app.Settings.Achievements);
        double seconds = _app.Account.Seconds;
        _stats.Text = T("acc.stats", $"{seconds / 3600:0.0}", Achievements.All.Count(done.Has), Achievements.All.Count);

        var friends = _app.Account.Profile?.Friends ?? Array.Empty<Friend>();
        string key = _app.Account.Profile == null ? "?" : string.Join("|", friends.Select(f => $"{f.Id}{f.State}{f.Online}{f.Unread}{f.Seconds / 360}"));
        if (key == _shownFriends) return;
        _shownFriends = key;
        foreach (var c in _friends.GetChildren()) { _friends.RemoveChild(c); c.QueueFree(); }
        if (friends.Length == 0)
            _friends.AddChild(UiStyle.Label(T(_app.Account.Profile == null ? "acc.wait" : "acc.no_friends"), 16, UiStyle.Dim));
        if (_open != null && !friends.Any(f => f.Id == _open.Id && f.State == "friend")) Open(null);
        foreach (var f in friends)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            _friends.AddChild(row);
            string text = f.State switch
            {
                "incoming" => T("acc.asks", f.Nick),
                "outgoing" => T("acc.asked", f.Nick),
                _ => $"{(f.Online ? "●" : "○")} {f.Nick}  ·  {T("acc.hours", $"{f.Seconds / 3600.0:0.0}")}"
                     + (f.Unread > 0 ? $"  ·  {T("acc.unread", f.Unread)}" : ""),
            };
            if (f.State == "friend")
            {
                var open = UiStyle.Button(text, () => Open(f), 480);
                open.Alignment = HorizontalAlignment.Left;
                row.AddChild(open);
            }
            else
            {
                var label = UiStyle.Label(text, 18, UiStyle.Text);
                label.CustomMinimumSize = new Vector2(360, 0);
                row.AddChild(label);
                if (f.State == "incoming") row.AddChild(UiStyle.Button(T("acc.accept"), () => _ = Act("friend", new { nick = f.Nick }), 110));
            }
            row.AddChild(UiStyle.Button("✕", () => _ = Act("unfriend", new { id = f.Id }), 50));
        }
    }

    private void Open(Friend? friend)
    {
        _open = friend;
        _talk.Visible = friend != null;
        _shownChat = "-";
        foreach (var c in _lines.GetChildren()) { _lines.RemoveChild(c); c.QueueFree(); }
        if (friend == null) return;
        _with.Text = T("acc.chat_with", friend.Nick);
        _ = Talk(null);
    }

    private async Task Talk(string? text)
    {
        if (_open is not { } friend) return;
        var reply = await _app.Account.Chat(friend.Id, text);
        if (!IsInstanceValid(this) || _open?.Id != friend.Id) return;
        if (reply.Messages == null)
        {
            if (text != null) _status.Text = T($"acc.err.{reply.Error ?? "offline"}");
            return;
        }
        _status.Text = "";
        string key = $"{reply.Messages.Length}:{reply.Messages.LastOrDefault()?.At}:{reply.Messages.LastOrDefault()?.Text}";
        if (key == _shownChat) return;
        _shownChat = key;
        foreach (var c in _lines.GetChildren()) { _lines.RemoveChild(c); c.QueueFree(); }
        foreach (var m in reply.Messages)
        {
            var line = UiStyle.Label($"{(m.Mine ? _app.Settings.Nick : friend.Nick)}: {m.Text}", 17, m.Mine ? UiStyle.Dim : UiStyle.Text);
            line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            line.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _lines.AddChild(line);
        }
        // Scroll to the newest once the lines have their size
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (IsInstanceValid(this)) _scroll.ScrollVertical = (int)_scroll.GetVScrollBar().MaxValue;
    }
}
