using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;

namespace NightArtillery.Client;

/// <summary>Everything a key can be set for. The names are saved in the settings file and used in texts as &lt;Name&gt;.</summary>
public enum Act
{
    Forward, Back, Left, Right, Fast, Chat, Screenshot,
    Fire, Load, Map, Shop, Restock, Cover, Douse, Move, HoldCrew, ShellCam, HighView, OnFoot, Post, Players, Photo, SkipHints, Gun1, Gun2, Gun3, Gun4,
    Shoot, Aim, Reload, Use, Jump, Crouch, Talk,
}

/// <summary>Where an action counts: everywhere, at the castle's gun, or in a siege.</summary>
public enum ActGroup { Common, Gun, Siege }

/// <summary>
/// Which key or mouse button does what. Keys go by their place on the keyboard, so they work in any layout.
/// The same key may serve in both games, but never two actions of one.
/// </summary>
public static class Controls
{
    // A key is its physical code, a mouse button its number with a minus
    private static readonly Dictionary<Act, long> Defaults = new()
    {
        [Act.Forward] = K(Key.W), [Act.Back] = K(Key.S), [Act.Left] = K(Key.A), [Act.Right] = K(Key.D), [Act.Fast] = K(Key.Shift),
        [Act.Chat] = K(Key.Enter), [Act.Screenshot] = K(Key.F12),
        [Act.Fire] = K(Key.Space), [Act.Load] = K(Key.E), [Act.Map] = K(Key.M), [Act.Shop] = K(Key.B), [Act.Restock] = K(Key.N),
        [Act.Cover] = K(Key.Q), [Act.Douse] = K(Key.R), [Act.Move] = K(Key.H), [Act.HoldCrew] = K(Key.G), [Act.ShellCam] = K(Key.C),
        [Act.HighView] = K(Key.V), [Act.OnFoot] = K(Key.F), [Act.Post] = K(Key.T), [Act.Players] = K(Key.Tab), [Act.Photo] = K(Key.P), [Act.SkipHints] = K(Key.X),
        [Act.Gun1] = K(Key.Key1), [Act.Gun2] = K(Key.Key2), [Act.Gun3] = K(Key.Key3), [Act.Gun4] = K(Key.Key4),
        [Act.Shoot] = B(MouseButton.Left), [Act.Aim] = B(MouseButton.Right), [Act.Reload] = K(Key.R), [Act.Use] = K(Key.E),
        [Act.Jump] = K(Key.Space), [Act.Crouch] = K(Key.Ctrl), [Act.Talk] = K(Key.V),
    };
    private static Dictionary<Act, long> _now = new(Defaults);

    private static long K(Key k) => (long)k;
    private static long B(MouseButton b) => -(long)b;

    public static ActGroup GroupOf(Act a) => a < Act.Fire ? ActGroup.Common : a < Act.Shoot ? ActGroup.Gun : ActGroup.Siege;
    public static IEnumerable<Act> Of(ActGroup g) => Enum.GetValues<Act>().Where(a => GroupOf(a) == g);

    // ───────────── In the game ─────────────

    public static bool Down(Act a) => _now[a] is var c && c > 0 ? Input.IsPhysicalKeyPressed((Key)c) : Input.IsMouseButtonPressed((MouseButton)(-c));

    /// <summary>What this press is for, if anything.</summary>
    public static Act? Pressed(InputEvent e, ActGroup game) => CodeOf(e) is { } code
        ? _now.Where(b => b.Value == code && (GroupOf(b.Key) == ActGroup.Common || GroupOf(b.Key) == game)).Select(b => (Act?)b.Key).FirstOrDefault() : null;

    private static long? CodeOf(InputEvent e) => e switch
    {
        InputEventKey { Pressed: true, Echo: false } k => K((k.PhysicalKeycode != Key.None ? k.PhysicalKeycode : k.Keycode) is var p && p == Key.KpEnter ? Key.Enter : p),
        InputEventMouseButton { Pressed: true } b => B(b.ButtonIndex),
        _ => null,
    };

    // ───────────── Names ─────────────

    public static string Name(Act a)
    {
        long c = _now[a];
        if (c < 0) return (MouseButton)(-c) switch
        {
            MouseButton.Left => Localization.T("key.lmb"),
            MouseButton.Right => Localization.T("key.rmb"),
            MouseButton.Middle => Localization.T("key.mmb"),
            _ => Localization.T("key.mouse", -c - 4), // the side buttons come after the wheel's four ways
        };
        // What is printed on it in Latin letters, whatever the layout is now
        var label = DisplayServer.GetName() == "headless" ? Key.None : DisplayServer.KeyboardGetKeycodeFromPhysical((Key)c);
        return OS.GetKeycodeString(label is >= Key.A and <= Key.Z ? label : (Key)c);
    }

    private static readonly Regex Token = new("<([A-Z][A-Za-z0-9]+)>", RegexOptions.Compiled);

    /// <summary>Puts the keys as they are set now in place of &lt;Load&gt; and the like.</summary>
    public static string Fill(string text) => !text.Contains('<') ? text : Token.Replace(text, m => Enum.TryParse<Act>(m.Groups[1].Value, out var a) ? Name(a) : m.Value);

    // ───────────── Changing ─────────────

    public enum Result { Done, Cancelled, NotAllowed, Taken }

    /// <summary>Gives the action what was just pressed. If another action has it, the two swap, unless that would leave
    /// two actions of one game on one key. Null: not a press.</summary>
    public static (Result Result, Act? Other)? Bind(Act a, InputEvent e)
    {
        if (CodeOf(e) is not { } code) return null;
        if (code == K(Key.Escape)) return (Result.Cancelled, null);
        if (!Allowed(a, code)) return (Result.NotAllowed, null);
        var next = new Dictionary<Act, long>(_now) { [a] = code };
        Act? other = null;
        foreach (var b in _now.Keys.Where(b => b != a && _now[b] == code && Together(a, b)))
        {
            other = b;
            next[b] = _now[a];
        }
        if (!Fits(next)) return (Result.Taken, other);
        _now = next;
        return (Result.Done, other);
    }

    private static bool Together(Act a, Act b) => GroupOf(a) == GroupOf(b) || GroupOf(a) == ActGroup.Common || GroupOf(b) == ActGroup.Common;

    /// <summary>The wheel is never a key; at the castle the two main buttons aim, look and press things on the map.</summary>
    private static bool Allowed(Act a, long code) => code > 0 ? code != K(Key.Escape)
        : code != 0 && (MouseButton)(-code) is not (MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight)
        && (GroupOf(a) == ActGroup.Siege || (MouseButton)(-code) is not (MouseButton.Left or MouseButton.Right));

    private static bool Fits(Dictionary<Act, long> all) => all.All(x => Allowed(x.Key, x.Value))
        && !all.Any(x => all.Any(y => x.Key < y.Key && x.Value == y.Value && Together(x.Key, y.Key)));

    public static bool IsDefault(Act a) => _now[a] == Defaults[a];
    public static void Reset() => _now = new(Defaults);

    // ───────────── File ─────────────

    public static void Load(ConfigFile cfg)
    {
        var next = new Dictionary<Act, long>(Defaults);
        foreach (var a in Defaults.Keys) if (cfg.GetValue("keys", a.ToString(), Defaults[a]) is { VariantType: Variant.Type.Int } v) next[a] = (long)v;
        _now = Fits(next) ? next : new(Defaults); // edited by hand, or a new action took a key that was given away
    }

    public static void Save(ConfigFile cfg)
    {
        foreach (var a in Defaults.Keys) if (!IsDefault(a)) cfg.SetValue("keys", a.ToString(), _now[a]);
    }
}
