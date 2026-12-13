using System;
using System.Collections.Generic;
using System.Linq;
using Artillery.Core;
using Godot;
using NightArtillery.Server;

namespace NightArtillery.Client;

/// <summary>Command line: -- --seed 42 --bots 5 --name Vlad --lang en --no-volumetric --screenshots DIR --preview DIR</summary>
public sealed class GameArgs
{
    public ulong Seed = 2024;
    public int Bots = 5;
    public string Name = "Vlad";
    public string Locale = "uk";
    public bool VolumetricFog = true;
    public float TreeDensity = 1f;
    public string? ScreenshotDir;
    public string? PreviewDir;

    public static GameArgs Parse(string[] a)
    {
        var g = new GameArgs();
        for (int i = 0; i < a.Length; i++)
        {
            string Next() => i + 1 < a.Length ? a[++i] : "";
            switch (a[i])
            {
                case "--seed": g.Seed = ulong.Parse(Next()); break;
                case "--bots": g.Bots = Math.Clamp(int.Parse(Next()), 1, 9); break;
                case "--name": g.Name = Next(); break;
                case "--lang": g.Locale = Next(); break;
                case "--no-volumetric": g.VolumetricFog = false; break;
                case "--trees": g.TreeDensity = Math.Clamp(float.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture), 0f, 4f); break;
                case "--screenshots": g.ScreenshotDir = Next(); break;
                case "--preview": g.PreviewDir = Next(); break;
            }
        }
        return g;
    }
}

public partial class Main : Node3D
{
    public const int LocalId = 0;

    public GameArgs Args { get; private set; } = null!;
    public MatchHost Host { get; private set; } = null!;
    public Battlefield Field { get; private set; } = null!;
    public CameraRig Cam { get; private set; } = null!;
    public AimController Aim { get; private set; } = null!;
    public Hud Hud { get; private set; } = null!;
    public TacticalMap Map { get; private set; } = null!;
    public ShopPanel Shop { get; private set; } = null!;
    public TerrainRenderer Terrain { get; private set; } = null!;
    public NightEnvironment Night { get; private set; } = null!;

    private bool _rotating;

    public override void _Ready()
    {
        Args = GameArgs.Parse(OS.GetCmdlineUserArgs());
        Localization.Install(Args.Locale);
        if (Args.PreviewDir != null)
        {
            SetProcess(false);
            SetProcessUnhandledInput(false);
            AddChild(ModelPreview.Create(Args.PreviewDir));
            return;
        }

        var slots = new List<PlayerSlot> { new(Args.Name, false) };
        string[] botNames = { "Ворон", "Сокіл", "Беркут", "Яструб", "Пугач", "Шуліка", "Лунь", "Кречет", "Орлан" };
        for (int i = 0; i < Args.Bots; i++) slots.Add(new PlayerSlot(botNames[i], true));

        Host = MatchHost.Create(Args.Seed, slots);
        AddChild(Host);
        var match = Host.Match;

        Night = NightEnvironment.Create(Args.VolumetricFog);
        AddChild(Night);
        var t0 = Time.GetTicksMsec();
        Terrain = TerrainRenderer.Create(match.Map);
        AddChild(Terrain);
        AddChild(Vegetation.Create(match.Map, Terrain, Args.TreeDensity));
        GD.Print($"World built in {Time.GetTicksMsec() - t0} ms");

        Field = Battlefield.Create(match, LocalId);
        AddChild(Field);

        Aim = AimController.Create(Host, LocalId);
        AddChild(Aim);
        // Start facing the middle of the map
        Aim.AimAt(new Vec2(0, 0));
        Aim.Distance = 700;

        Cam = new CameraRig
        {
            Name = "Camera",
            Field = Field,
            WeaponPose = () =>
            {
                var p = match.SpotOf(match.Player(LocalId)).Position.ToGd();
                return (p, (float)Aim.Azimuth);
            },
        };
        AddChild(Cam);
        Cam.MakeCurrent();
        Field.Camera = Cam;

        var ui = new CanvasLayer { Name = "UI" };
        AddChild(ui);
        Hud = Hud.Create(Host, LocalId, Aim, Cam);
        ui.AddChild(Hud);
        Map = TacticalMap.Create(Host, LocalId, Aim);
        ui.AddChild(Map);
        Shop = ShopPanel.Create(Host, LocalId);
        ui.AddChild(Shop);

        Host.EventRaised += e =>
        {
            Field.OnEvent(e);
            Hud.OnEvent(e);
            Map.OnEvent(e);
        };

        if (Args.ScreenshotDir != null)
        {
            Host.AutoRun = false;
            AddChild(new ScreenshotDirector(this, Args.ScreenshotDir));
        }
    }

    public override void _Process(double delta)
    {
        var me = Host.Match.Player(LocalId);
        // Own weapon follows the aim live
        Field.BaseOf(LocalId).Weapon.SetAim((float)Aim.Azimuth, Aim.Pitch);

        if (Args.ScreenshotDir != null || Shop.Visible) return;
        float dt = (float)delta;
        float fast = Input.IsKeyPressed(Key.Shift) ? 4f : 1f;
        if (Input.IsKeyPressed(Key.A)) Aim.Azimuth -= dt * 0.35 * fast;
        if (Input.IsKeyPressed(Key.D)) Aim.Azimuth += dt * 0.35 * fast;
        if (Input.IsKeyPressed(Key.W)) Aim.Distance += dt * 120 * fast;
        if (Input.IsKeyPressed(Key.S)) Aim.Distance -= dt * 120 * fast;
        Hud.ScoreboardVisible = Input.IsKeyPressed(Key.Tab);
        _ = me;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Args.ScreenshotDir != null) return;
        if (e is InputEventKey { Pressed: true, Echo: false } k)
        {
            switch (k.Keycode)
            {
                case Key.Space: Fire(); break;
                case Key.M:
                    Map.Visible = !Map.Visible;
                    if (Map.Visible) Map.CenterOnMe();
                    break;
                case Key.B: Shop.Toggle(); break;
                case Key.G: Host.Match.SetCrewHold(LocalId, !Host.Match.Player(LocalId).CrewHold); break;
                case Key.C: Cam.Mode = Cam.Mode == CameraMode.Shell ? CameraMode.Weapon : CameraMode.Shell; break;
                case Key.Key1: Host.Match.EquipWeapon(LocalId, WeaponId.Mortar82); break;
                case Key.Key2: Host.Match.EquipWeapon(LocalId, WeaponId.Mortar120); break;
                case Key.Key3: Host.Match.EquipWeapon(LocalId, WeaponId.Howitzer152); break;
                case Key.Key4: Host.Match.EquipWeapon(LocalId, WeaponId.RocketLauncher); break;
                case Key.Escape:
                    if (Map.Visible || Shop.Visible) { Map.Visible = false; Shop.Visible = false; }
                    break;
                case Key.F12: SaveScreenshot($"user://screenshot_{Time.GetUnixTimeFromSystem():0}.png"); break;
            }
        }
        else if (e is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Right) _rotating = mb.Pressed;
            else if (mb.ButtonIndex == MouseButton.Left && mb.Pressed && !Map.Visible && !Shop.Visible) Fire();
            else if (mb.ButtonIndex == MouseButton.WheelUp) Aim.Distance += Input.IsKeyPressed(Key.Shift) ? 100 : 20;
            else if (mb.ButtonIndex == MouseButton.WheelDown) Aim.Distance -= Input.IsKeyPressed(Key.Shift) ? 100 : 20;
        }
        else if (e is InputEventMouseMotion mm && _rotating)
        {
            Aim.Azimuth += mm.Relative.X * 0.0025;
            Cam.LookPitch = Mathf.Clamp(Cam.LookPitch - mm.Relative.Y * 0.003f, -0.6f, 0.9f);
        }
    }

    private void Fire()
    {
        if (Aim.Fire() == FireResult.Ok && Host.Match.Player(LocalId).Weapon == WeaponId.RocketLauncher)
            Cam.Shake(0.3f);
    }

    public void SaveScreenshot(string path)
    {
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(path);
        GD.Print($"Saved {ProjectSettings.GlobalizePath(path)}");
    }
}
