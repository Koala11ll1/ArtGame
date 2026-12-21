using System;
using System.Threading.Tasks;
using Artillery.Core;
using Godot;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>Sign in, register, or a new password by mail. Opened from the menu; closing it keeps playing without an account.</summary>
public partial class LoginScreen : CanvasLayer
{
    private enum Form { SignIn, Register, Confirm, Forgot, NewPassword }

    private App _app = null!;
    private VBoxContainer _col = null!;
    private string _email = "", _nick = "", _password = "";
    private bool _offline;
    private bool _agreed;

    public static LoginScreen Create(App app) => new() { Name = "Login", Layer = 50, _app = app };

    public override void _Ready()
    {
        var back = new ColorRect { Color = new Color(0, 0, 0, 0.75f) };
        back.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(back);
        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        back.AddChild(center);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(520, 0) };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.03f, 0.04f, 0.06f, 0.97f), 1, 6, 30));
        center.AddChild(panel);
        _col = new VBoxContainer();
        _col.AddThemeConstantOverride("separation", 12);
        panel.AddChild(_col);
        Show(Form.SignIn);
    }

    private static ImageTexture Tick(bool on)
    {
        var image = Image.CreateEmpty(30, 30, false, Image.Format.Rgba8);
        image.Fill(on ? UiStyle.Accent : UiStyle.Text);
        image.FillRect(new Rect2I(3, 3, 24, 24), new Color(0.02f, 0.03f, 0.05f));
        if (on) image.FillRect(new Rect2I(7, 7, 16, 16), UiStyle.Accent);
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Full screen over the registration form: both boxes ticked, or back to the form.</summary>
    public void OpenDeclaration(Action agreed)
    {
        const int width = 900;
        var back = new ColorRect { Color = new Color(0.02f, 0.03f, 0.05f) };
        back.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(back);
        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        back.AddChild(center);
        var col = new VBoxContainer { CustomMinimumSize = new Vector2(width, 0) };
        col.AddThemeConstantOverride("separation", 22);
        center.AddChild(col);

        void Text(string key, int size, Color color)
        {
            var label = UiStyle.Label(T(key), size, color);
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.CustomMinimumSize = new Vector2(width, 0);
            col.AddChild(label);
        }

        CheckBox Box(string key)
        {
            var box = new CheckBox { Text = T(key), AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(width, 0) };
            box.AddThemeFontSizeOverride("font_size", 22);
            box.AddThemeConstantOverride("h_separation", 16);
            // the default box is all but invisible on this background
            box.AddThemeIconOverride("unchecked", Tick(false));
            box.AddThemeIconOverride("checked", Tick(true));
            col.AddChild(box);
            return box;
        }

        Text("decl.title", 36, UiStyle.Accent);
        Text("decl.intro", 22, UiStyle.Text);
        var terror = Box("decl.terrorist");
        var borders = Box("decl.borders");
        var confirm = UiStyle.Button(T("decl.confirm"), () => { _agreed = true; back.QueueFree(); agreed(); }, width);
        confirm.Disabled = true;
        terror.Toggled += _ => confirm.Disabled = !(terror.ButtonPressed && borders.ButtonPressed);
        borders.Toggled += _ => confirm.Disabled = !(terror.ButtonPressed && borders.ButtonPressed);
        col.AddChild(confirm);
        col.AddChild(UiStyle.Button(T("acc.go.SignIn"), () => { back.QueueFree(); Show(Form.SignIn); }, width));
        Text("decl.disclaimer", 16, UiStyle.Dim);
        terror.CallDeferred(Control.MethodName.GrabFocus);
    }

    private void Show(Form form, string? note = null)
    {
        foreach (var c in _col.GetChildren()) { _col.RemoveChild(c); c.QueueFree(); }
        _col.AddChild(UiStyle.Label(T($"acc.title.{form}"), 28, UiStyle.Accent));
        var status = UiStyle.Label(note ?? "", 17, UiStyle.Danger);
        status.AutowrapMode = TextServer.AutowrapMode.WordSmart;

        LineEdit Field(string key, int max, bool secret = false, string text = "")
        {
            var field = new LineEdit { PlaceholderText = T(key), MaxLength = max, Secret = secret, Text = text };
            _col.AddChild(field);
            return field;
        }

        LineEdit? nick = form == Form.Register ? Field("acc.nick", NetCodec.MaxNameLength, text: _nick) : null;
        var email = Field("acc.email", 200, text: _email);
        LineEdit? code = form is Form.NewPassword or Form.Confirm ? Field("acc.code", 6) : null;
        LineEdit? password = form is Form.Forgot or Form.Confirm ? null : Field(form == Form.NewPassword ? "acc.new_password" : "acc.password", 100, secret: true);

        Button submit = null!;
        async Task Send()
        {
            // No account without both declarations. Nothing about the answer is stored or sent: it could be used against the player.
            if (form == Form.Register && !_agreed) { OpenDeclaration(() => _ = Send()); return; }
            _email = email.Text.Trim();
            if (form == Form.Register) (_nick, _password) = (nick!.Text, password!.Text);
            submit.Disabled = true;
            status.Text = T("acc.wait");
            var reply = form switch
            {
                Form.SignIn => await AccountService.Call("login", new { email = _email, password = password!.Text }),
                Form.Register => await AccountService.Call("register", new { email = _email, nick = _nick, password = _password }),
                Form.Confirm => await AccountService.Call("register", new { email = _email, nick = _nick, password = _password, code = code!.Text.Trim() }),
                Form.Forgot => await AccountService.Call("reset", new { email = _email }),
                _ => await AccountService.Call("newpass", new { email = _email, code = code!.Text, password = password!.Text }),
            };
            if (!IsInstanceValid(this) || !IsInstanceValid(submit)) return;
            submit.Disabled = false;
            if (reply.Error != null)
            {
                status.Text = T($"acc.err.{reply.Error}");
                if (reply.Error == "offline" && !_offline)
                {
                    _offline = true;
                    Show(form, status.Text);
                }
                return;
            }
            if (form == Form.Forgot) { Show(Form.NewPassword, T("acc.code_sent")); return; }
            if (form == Form.Register && reply.Token == null) { Show(Form.Confirm, T("acc.code_sent")); return; }
            if (reply.Token == null || reply.Me == null) return;
            _app.SignedIn(reply, form == Form.Confirm);
        }

        submit = UiStyle.Button(T($"acc.submit.{form}"), () => _ = Send(), 460);
        _col.AddChild(submit);
        foreach (var field in new[] { nick, email, code, password })
            if (field != null) field.TextSubmitted += text => _ = Send();
        _col.AddChild(status);

        void Link(Form to) => _col.AddChild(UiStyle.Button(T($"acc.go.{to}"), () => Show(to), 460));
        if (form == Form.SignIn) { Link(Form.Register); Link(Form.Forgot); }
        else if (form == Form.Confirm) Link(Form.Register); // a wrong address, or another code
        else Link(Form.SignIn);
        if (form == Form.Register)
        {
            var terms = UiStyle.Label(T("acc.privacy_note"), 15, UiStyle.Dim);
            terms.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            terms.CustomMinimumSize = new Vector2(460, 0);
            _col.AddChild(terms);
            _col.AddChild(UiStyle.Button(T("acc.privacy_open"), () => OS.ShellOpen(Legal.PrivacyUrl), 460));
        }
        // An account is only for friends, chat and keeping achievements online: the game itself never needs one
        _col.AddChild(UiStyle.Button(T("acc.offline_play"), QueueFree, 460));
        (code != null && form == Form.Confirm ? code : email).CallDeferred(Control.MethodName.GrabFocus);
    }
}
