using System;
using Godot;

namespace NightArtillery.Client;

/// <summary>Player preferences, stored in user://settings.cfg.</summary>
public sealed class Settings
{
    private const string FilePath = "user://settings.cfg";

    public static readonly Vector2I[] Resolutions =
    {
        new(1280, 720), new(1600, 900), new(1920, 1080), new(2560, 1440),
    };

    public string Locale = "uk";
    public bool Fullscreen = true;
    public Vector2I Resolution = new(1920, 1080);
    public GraphicsOptions Graphics = GraphicsOptions.Preset(GraphicsQuality.High);
    public VSync VSync = VSync.On;
    /// <summary>Most frames per second; 0 = as many as there can be.</summary>
    public int FpsLimit;
    public static readonly int[] FpsLimits = { 0, 30, 60, 90, 120, 144, 165, 240 };
    public bool ShowFps;
    public float MouseSensitivity = 1f;
    /// <summary>Side of the minimap in pixels; 0 = none.</summary>
    public int MinimapSize = 260;
    public float MasterVolume = 0.8f, SfxVolume = 1f, UiVolume = 0.7f, AmbientVolume = 0.6f, VoiceVolume = 1f;
    /// <summary>The voice chat of the group in a siege; the microphone's loudness and name (empty = the system's own choice).</summary>
    public Audio.VoiceMode VoiceMode = Audio.VoiceMode.Push;
    public float MicGain = 1f;
    public string Microphone = "";

    // Last "new game" choices
    public string Name = "Vlad";
    public int Bots = 5;
    public bool RandomSeed = true;
    public ulong Seed = 2024;
    /// <summary>Map type and day or night, for offline matches and hosted ones.</summary>
    public Artillery.Core.MapStyle Style;
    public Artillery.Core.BotSkill BotSkill = Artillery.Core.BotSkill.Normal;
    public Artillery.Core.GameMode Mode;
    public Artillery.Core.SiegeMapId SiegeMap;
    /// <summary>Where the player last stood in the lobby of an own siege, and the bots set there.</summary>
    public Artillery.Core.SiegeSide SiegeSide;
    public int SiegeGroup;
    public Artillery.Core.SiegeBotCount SiegeBots;
    /// <summary>A new game is for friends too.</summary>
    public bool Online;
    /// <summary>The first-match hints have been finished or skipped.</summary>
    public bool TutorialDone;
    /// <summary>Achievement id → progress over all matches.</summary>
    public readonly System.Collections.Generic.Dictionary<string, double> Achievements = new();
    // Multiplayer
    public int Port = Artillery.Core.LanDiscovery.DefaultGamePort;
    /// <summary>Bots fill a hosted match up to this many players.</summary>
    public int FillTo = 6;
    public string LastAddress = "";
    /// <summary>This computer's secret for coming back into a match. Servers only get keys made from it (<see cref="SeatKey"/>).</summary>
    public ulong Secret = Artillery.Core.RejoinKeys.NewSecret();
    // The signed-in account (see Account): a session token, never the password
    public string Token = "", Nick = "", Email = "";
    public ulong GameKey;
    /// <summary>Takes the seat back on that server, even after a restart; with an account also from another computer.</summary>
    public ulong SeatKey(string host, int port) => Artillery.Core.RejoinKeys.For(GameKey != 0 ? GameKey : Secret, host, port);
    /// <summary>The look as the account last had it, to tell a change made here from one made on another computer.</summary>
    public string AccountLook = "";
    public double UnsentSeconds;
    /// <summary>The player's soldiers and castle.</summary>
    public Artillery.Core.PlayerLook Look;

    public static Settings Load()
    {
        var s = new Settings();
        var cfg = new ConfigFile();
        if (cfg.Load(FilePath) != Error.Ok) return s;
        s.Locale = (string)cfg.GetValue("display", "locale", s.Locale);
        s.Fullscreen = (bool)cfg.GetValue("display", "fullscreen", s.Fullscreen);
        s.Resolution = (Vector2I)cfg.GetValue("display", "resolution", s.Resolution);
        s.Graphics = GraphicsOptions.Load(cfg);
        if (Enum.TryParse<VSync>((string)cfg.GetValue("display", "vsync", s.VSync.ToString()), out var sync) && Enum.IsDefined(sync)) s.VSync = sync;
        if ((int)cfg.GetValue("display", "fps_limit", 0) is var limit && Array.IndexOf(FpsLimits, limit) >= 0) s.FpsLimit = limit;
        s.ShowFps = (bool)cfg.GetValue("graphics", "show_fps", false);
        s.MouseSensitivity = Math.Clamp((float)cfg.GetValue("input", "mouse_sensitivity", s.MouseSensitivity), 0.25f, 3f);
        float Vol(string key, float def) => Math.Clamp((float)cfg.GetValue("audio", key, def), 0f, 1f);
        s.MasterVolume = Vol("master", s.MasterVolume);
        s.SfxVolume = Vol("effects", s.SfxVolume);
        s.UiVolume = Vol("interface", s.UiVolume);
        s.AmbientVolume = Vol("ambience", s.AmbientVolume);
        s.VoiceVolume = Vol("voice", s.VoiceVolume);
        if (Enum.TryParse<Audio.VoiceMode>((string)cfg.GetValue("audio", "voice_mode", s.VoiceMode.ToString()), out var voice) && Enum.IsDefined(voice)) s.VoiceMode = voice;
        s.MicGain = Math.Clamp((float)cfg.GetValue("audio", "mic_gain", s.MicGain), 0.5f, 4f);
        s.Microphone = (string)cfg.GetValue("audio", "microphone", "");
        s.Name = (string)cfg.GetValue("game", "name", s.Name);
        s.Bots = Math.Clamp((int)cfg.GetValue("game", "bots", s.Bots), 1, 9);
        s.RandomSeed = (bool)cfg.GetValue("game", "random_seed", s.RandomSeed);
        s.Seed = (ulong)(long)cfg.GetValue("game", "seed", (long)s.Seed);
        Artillery.Core.MapStyle.TryParseBiome((string)cfg.GetValue("game", "map", s.Style.Biome.ToString()), out var biome);
        Artillery.Core.MapStyle.TryParseTime((string)cfg.GetValue("game", "time", s.Style.Time.ToString()), out var time);
        s.Style = new Artillery.Core.MapStyle(biome, time);
        if (Enum.TryParse<Artillery.Core.BotSkill>((string)cfg.GetValue("game", "bot_skill", s.BotSkill.ToString()), out var skill)
            && Enum.IsDefined(skill)) s.BotSkill = skill;
        if (Enum.TryParse<Artillery.Core.GameMode>((string)cfg.GetValue("game", "mode", s.Mode.ToString()), out var mode) && Enum.IsDefined(mode)) s.Mode = mode;
        if (Enum.TryParse<Artillery.Core.SiegeMapId>((string)cfg.GetValue("game", "siege_map", s.SiegeMap.ToString()), out var siege) && Enum.IsDefined(siege)) s.SiegeMap = siege;
        if (Enum.TryParse<Artillery.Core.SiegeSide>((string)cfg.GetValue("game", "siege_side", s.SiegeSide.ToString()), out var side) && Enum.IsDefined(side)) s.SiegeSide = side;
        s.SiegeGroup = Math.Clamp((int)cfg.GetValue("game", "siege_group", 0), 0, Artillery.Core.Balance.GroupsPerSide - 1);
        int SiegeBots(string key) => Math.Clamp((int)cfg.GetValue("game", key, Artillery.Core.Balance.FightersPerSide), 0, Artillery.Core.Balance.FightersPerSide);
        s.SiegeBots = Artillery.Core.SiegeBotCount.Of(SiegeBots("siege_defenders"), SiegeBots("siege_attackers"));
        s.Online = (bool)cfg.GetValue("game", "online", false);
        s.TutorialDone = (bool)cfg.GetValue("game", "tutorial_done", false);
        foreach (var a in Artillery.Core.Achievements.All) s.Achievements[a.Id] = Math.Max(0, (double)cfg.GetValue("achievements", a.Id, 0.0));
        s.Port = Math.Clamp((int)cfg.GetValue("net", "port", s.Port), 1024, 65535);
        s.FillTo = Math.Clamp((int)cfg.GetValue("net", "fill_to", s.FillTo), 2, 10);
        s.LastAddress = (string)cfg.GetValue("net", "last_address", s.LastAddress);
        if ((ulong)(long)cfg.GetValue("net", "secret", 0L) is var secret and not 0) s.Secret = secret;
        s.Token = (string)cfg.GetValue("account", "token", "");
        s.Nick = (string)cfg.GetValue("account", "nick", "");
        s.Email = (string)cfg.GetValue("account", "email", "");
        s.MinimapSize = Math.Clamp((int)cfg.GetValue("game", "minimap", s.MinimapSize), 0, 420);
        s.AccountLook = (string)cfg.GetValue("account", "look", "");
        s.GameKey = (ulong)(long)cfg.GetValue("account", "game_key", 0L);
        s.UnsentSeconds = Math.Max(0, (double)cfg.GetValue("account", "unsent_seconds", 0.0));
        if (s.Token != "") s.Name = s.Nick;
        try { Artillery.Core.PlayerLook.TryRead(Convert.FromHexString((string)cfg.GetValue("game", "look", "")), out s.Look); }
        catch (FormatException) { } // edited by hand: keep the default look
        Controls.Load(cfg);
        if (s.Locale != "uk" && s.Locale != "en") s.Locale = "uk";
        return s;
    }

    public void Save()
    {
        var cfg = new ConfigFile();
        cfg.SetValue("display", "locale", Locale);
        cfg.SetValue("display", "fullscreen", Fullscreen);
        cfg.SetValue("display", "resolution", Resolution);
        cfg.SetValue("display", "vsync", VSync.ToString());
        cfg.SetValue("display", "fps_limit", FpsLimit);
        Graphics.Save(cfg);
        cfg.SetValue("graphics", "show_fps", ShowFps);
        cfg.SetValue("input", "mouse_sensitivity", MouseSensitivity);
        Controls.Save(cfg);
        cfg.SetValue("game", "minimap", MinimapSize);
        cfg.SetValue("audio", "master", MasterVolume);
        cfg.SetValue("audio", "effects", SfxVolume);
        cfg.SetValue("audio", "interface", UiVolume);
        cfg.SetValue("audio", "ambience", AmbientVolume);
        cfg.SetValue("audio", "voice", VoiceVolume);
        cfg.SetValue("audio", "voice_mode", VoiceMode.ToString());
        cfg.SetValue("audio", "mic_gain", MicGain);
        cfg.SetValue("audio", "microphone", Microphone);
        cfg.SetValue("game", "name", Name);
        cfg.SetValue("game", "bots", Bots);
        cfg.SetValue("game", "random_seed", RandomSeed);
        cfg.SetValue("game", "seed", (long)Seed);
        cfg.SetValue("game", "map", Style.Biome.ToString());
        cfg.SetValue("game", "time", Style.Time.ToString());
        cfg.SetValue("game", "bot_skill", BotSkill.ToString());
        cfg.SetValue("game", "mode", Mode.ToString());
        cfg.SetValue("game", "siege_map", SiegeMap.ToString());
        cfg.SetValue("game", "siege_side", SiegeSide.ToString());
        cfg.SetValue("game", "siege_group", SiegeGroup);
        cfg.SetValue("game", "siege_defenders", SiegeBots.Of(Artillery.Core.SiegeSide.Defence));
        cfg.SetValue("game", "siege_attackers", SiegeBots.Of(Artillery.Core.SiegeSide.Attack));
        cfg.SetValue("game", "online", Online);
        cfg.SetValue("game", "tutorial_done", TutorialDone);
        cfg.SetValue("net", "port", Port);
        cfg.SetValue("net", "fill_to", FillTo);
        cfg.SetValue("net", "last_address", LastAddress);
        cfg.SetValue("net", "secret", (long)Secret);
        cfg.SetValue("account", "token", Token);
        cfg.SetValue("account", "nick", Nick);
        cfg.SetValue("account", "email", Email);
        cfg.SetValue("account", "game_key", (long)GameKey);
        cfg.SetValue("account", "look", AccountLook);
        cfg.SetValue("account", "unsent_seconds", UnsentSeconds);
        cfg.SetValue("game", "look", Convert.ToHexString(Look.ToBytes()));
        foreach (var (id, progress) in Achievements) cfg.SetValue("achievements", id, progress);
        var err = cfg.Save(FilePath);
        if (err != Error.Ok) GD.PushWarning($"Could not save settings: {err}");
    }

    /// <summary>Applies window mode and size. Does nothing without a real window (headless).</summary>
    public void ApplyMicrophone() => AudioServer.InputDevice = Microphone.Length > 0 ? Microphone : "Default";

    public void ApplyWindow()
    {
        if (DisplayServer.GetName() == "headless") return;
        if (Fullscreen)
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
            return;
        }
        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        var screen = DisplayServer.ScreenGetUsableRect();
        var size = new Vector2I(Math.Min(Resolution.X, screen.Size.X), Math.Min(Resolution.Y, screen.Size.Y));
        DisplayServer.WindowSetSize(size);
        DisplayServer.WindowSetPosition(screen.Position + (screen.Size - size) / 2);
    }
}
