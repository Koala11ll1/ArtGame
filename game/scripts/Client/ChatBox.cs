using Artillery.Core;
using Godot;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>
/// Chat of a networked game. In the lobby it is a panel with an input that is always there; in a match the last
/// messages show for a while at the left edge and the input appears with Enter (<see cref="Open"/>).
/// </summary>
public partial class ChatBox : VBoxContainer
{
    private const double ShownFor = 12;
    private ClientSession _client = null!;
    private bool _inMatch, _teamOnly;
    private RichTextLabel _log = null!;
    private LineEdit _input = null!;
    private double _shownFor;

    public static ChatBox Create(ClientSession client, bool inMatch)
    {
        var c = new ChatBox { Name = "Chat", _client = client, _inMatch = inMatch };
        c.Build();
        return c;
    }

    /// <summary>The keyboard belongs to the chat now.</summary>
    public bool Typing => _input.Visible && _input.HasFocus();

    private void Build()
    {
        _log = new RichTextLabel
        {
            BbcodeEnabled = false, ScrollFollowing = true, SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, _inMatch ? 190 : 150),
            MouseFilter = _inMatch ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop,
        };
        _log.AddThemeFontSizeOverride("normal_font_size", 17);
        _log.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.9f));
        _log.AddThemeConstantOverride("shadow_offset_x", 1);
        _log.AddThemeConstantOverride("shadow_offset_y", 1);
        AddChild(_log);
        _input = new LineEdit
        {
            MaxLength = NetCodec.MaxChatLength, PlaceholderText = T("chat.hint"), Visible = !_inMatch, KeepEditingOnTextSubmit = true,
        };
        _input.AddThemeFontSizeOverride("font_size", 17);
        _input.TextSubmitted += Submit;
        _input.GuiInput += e =>
        {
            if (!_inMatch || e is not InputEventKey { Pressed: true, Keycode: Key.Escape }) return;
            _input.AcceptEvent();
            CloseInput();
        };
        AddChild(_input);
        if (_inMatch)
        {
            MouseFilter = MouseFilterEnum.Ignore;
            SetAnchorsPreset(LayoutPreset.BottomLeft);
            GrowVertical = GrowDirection.Begin;
            Position = new Vector2(24, -290);
            CustomMinimumSize = new Vector2(520, 240);
            _log.Modulate = Colors.Transparent;
        }
        foreach (var m in _client.Chat) Append(m);
    }

    public override void _EnterTree() => _client.ChatReceived += OnChat;
    public override void _ExitTree() => _client.ChatReceived -= OnChat;

    private void OnChat(ChatMsg m)
    {
        Append(m);
        _shownFor = ShownFor;
        Audio.Sfx.Ui(Audio.SoundBank.UiHover, -4);
    }

    /// <summary>Plain text pieces, never BBCode: players write whatever they like.</summary>
    private void Append(ChatMsg m)
    {
        if (_log.GetParsedText().Length > 0) _log.Newline();
        if (m.TeamOnly) Piece(T("chat.team_tag") + " ", UiStyle.Good);
        Piece(m.From, m.Team == Team.None ? UiStyle.Accent : Battlefield.ColorOf(m.Team).Lightened(0.3f));
        Piece(": " + m.Text, UiStyle.Text);

        void Piece(string text, Color color)
        {
            _log.PushColor(color);
            _log.AddText(text);
            _log.Pop();
        }
    }

    /// <summary>Match: show the input.</summary>
    public void Open(bool teamOnly)
    {
        _teamOnly = teamOnly;
        _input.PlaceholderText = T(teamOnly ? "chat.to_team" : "chat.to_all");
        _input.Visible = true;
        _input.GrabFocus();
        _input.Edit();
    }

    private void Submit(string text)
    {
        if (NetCodec.Chat(text).Length > 0) _client.Send(new Say(text, _teamOnly));
        _input.Clear();
        if (_inMatch) CloseInput();
    }

    private void CloseInput()
    {
        _input.Clear();
        _input.ReleaseFocus();
        _input.Visible = false;
    }

    public override void _Process(double delta)
    {
        if (!_inMatch) return;
        _shownFor = _input.Visible ? ShownFor : _shownFor - delta;
        _log.Modulate = new Color(1, 1, 1, Mathf.Clamp((float)_shownFor, 0, 1));
    }
}
