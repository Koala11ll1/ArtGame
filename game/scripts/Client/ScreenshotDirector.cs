using System.Linq;
using System.Threading.Tasks;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;

namespace NightArtillery.Client;

/// <summary>
/// Scripted camera tour that saves PNGs and quits. Run with a fixed frame rate so effects advance
/// the same amount every frame regardless of how slow the renderer is:
///   godot --path game --fixed-fps 30 -- --screenshots /abs/dir
/// </summary>
public partial class ScreenshotDirector : Node
{
    private readonly Main _main;
    private readonly string _dir;

    public ScreenshotDirector(Main main, string dir)
    {
        _main = main;
        _dir = dir;
    }

    public override void _Ready() => _ = Run();

    private async Task Frames(int n)
    {
        for (int i = 0; i < n; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task Shot(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        _main.SaveScreenshot($"{_dir}/{name}.png");
    }

    private void FreeCam(Vector3 from, Vector3 lookAt, float fov = 60)
    {
        _main.Cam.Mode = CameraMode.Free;
        _main.Cam.Fov = fov;
        _main.Cam.GlobalPosition = from;
        _main.Cam.LookAt(lookAt, Vector3.Up);
    }

    private async Task Run()
    {
        var m = _main.Host.Match;
        var me = m.Player(Main.LocalId);
        var myPos = m.SpotOf(me).Position.ToGd();
        _main.Hud.ShowHints(true);
        await Frames(8);

        // Choose the nearest enemy as the target of the demo shots.
        var target = m.Players.Where(p => p.Id != me.Id)
            .OrderBy(p => Vec3.HorizontalDistance(m.SpotOf(p).Position, m.SpotOf(me).Position)).First();
        var targetPos = m.SpotOf(target).Position;
        // Give the player money so the demo can show bigger guns later.
        m.BuyUpgrade(me.Id, UpgradeKind.Accuracy); // no-op without coins, intent path stays honest

        // 1. Behind the weapon, aiming at the enemy's circle
        _main.Aim.AimAt(target.SpotIndex >= 0 ? m.Map.Spots[target.SpotIndex].CircleCenter : new Vec2(0, 0));
        _main.Cam.Mode = CameraMode.Weapon;
        await Frames(20);
        await Shot("01_weapon_view");

        // 2. Castle close-up
        FreeCam(myPos + new Vector3(-38, 16, 46), myPos + new Vector3(0, 7, 0), 55);
        await Frames(4);
        await Shot("02_castle");

        // 3. Castle from the walls, looking at the mortar pit
        FreeCam(myPos + new Vector3(9, 9, 13), myPos + new Vector3(0, 0.5f, 0), 50);
        await Frames(4);
        await Shot("03_courtyard");

        // 4. Aerial view of the valley
        FreeCam(myPos + new Vector3(-260, 190, 330), myPos + new Vector3(250, 0, -300), 65);
        await Frames(4);
        await Shot("04_valley");

        // 5. Fire at the target with a solved aim (wind included) and follow the shell
        _main.Field.RevealAll = true;
        _main.Field.SyncBases();
        var stats = me.Stats;
        var (az, dist) = Ballistics.SolveAim(m.MuzzleOf(me), new Vec2(targetPos.X, targetPos.Z), stats.LaunchSpeed, stats.Range, m.CurrentWind, m.Map.Terrain);
        _main.Aim.Azimuth = az;
        _main.Aim.Distance = dist;
        _main.Cam.Mode = CameraMode.Weapon;
        await Frames(3);
        _main.Aim.Fire();
        _main.Host.Flush();
        _main.Host.Step();
        await Frames(3);
        await Shot("05_fire");

        var shell = m.Shells.First(s => s.Shot.ShooterId == me.Id);
        double flight = Ballistics.FlightTime(dist, stats.LaunchSpeed);
        _main.Host.Run(flight * 0.7);
        _main.Cam.Mode = CameraMode.Shell;
        await Frames(3);
        await Shot("06_shell_camera");

        // 6. Impact seen from the side of the enemy castle
        var tp = targetPos.ToGd();
        var side = (tp - myPos).Normalized().Cross(Vector3.Up);
        FreeCam(tp + side * 110 + Vector3.Up * 35 - (tp - myPos).Normalized() * 40, tp + Vector3.Up * 8, 55);
        while (m.Shells.Any(s => s == shell)) _main.Host.Step();
        await Frames(5);
        await Shot("07_impact");
        await Frames(25);
        await Shot("08_impact_smoke");

        // 7. Tactical map after a few more shots
        for (int i = 0; i < 4; i++)
        {
            while (!me.CanFire) _main.Host.Step();
            var aim = Ballistics.SolveAim(m.MuzzleOf(me), new Vec2(targetPos.X + (i - 2) * 25, targetPos.Z + i * 15), stats.LaunchSpeed, stats.Range, m.CurrentWind, m.Map.Terrain);
            m.Fire(me.Id, aim.azimuth, aim.distance);
            _main.Host.Step();
        }
        _main.Host.Run(12);
        _main.Field.RevealAll = false;
        _main.Field.SyncBases();
        _main.Aim.AimAt(m.Map.Spots[target.SpotIndex].CircleCenter);
        _main.Map.Visible = true;
        _main.Map.CenterOnMe();
        await Frames(3);
        await Shot("09_tactical_map");
        _main.Map.Visible = false;

        // 8. Arsenal: all four weapons lined up next to the castle gate
        var showcase = new Node3D { Name = "Showcase" };
        _main.AddChild(showcase);
        var basePoint = myPos + new Vector3(0, 0, 40);
        float x = -9;
        foreach (WeaponId id in System.Enum.GetValues<WeaponId>())
        {
            var rig = WeaponRig.Create(id);
            showcase.AddChild(rig);
            float gx = basePoint.X + x, gz = basePoint.Z;
            rig.GlobalPosition = new Vector3(gx, (float)m.Map.Terrain.HeightAt(gx, gz), gz);
            rig.SetAim(Mathf.Pi * 0.85f, Mathf.DegToRad(id is WeaponId.Mortar82 or WeaponId.Mortar120 ? 62 : 35));
            x += id == WeaponId.Mortar120 ? 6.5f : 5.5f;
        }
        foreach (var lp in new[] { new Vector3(-6, 5, 7), new Vector3(6, 5, 8), new Vector3(0, 7, -3) })
            showcase.AddChild(new FireLight { Position = basePoint + lp, OmniRange = 22, LightEnergy = 3.2f });
        FreeCam(basePoint + new Vector3(0, 7.5f, 15), basePoint + new Vector3(0, 1.2f, 0), 60);
        await Frames(4);
        await Shot("10_arsenal");
        showcase.QueueFree();

        // 9. Night battle: let the bots fight, then frame the next explosion
        _main.Field.RevealAll = true;
        _main.Field.SyncBases();
        _main.Host.Run(25);
        ShellImpact? impact = null;
        void Catch(GameEvent e) { if (e is ShellImpact si && si.ShooterId != me.Id) impact ??= si; }
        _main.Host.EventRaised += Catch;
        for (int i = 0; i < 60 * 60 && impact == null; i++) _main.Host.Step();
        _main.Host.EventRaised -= Catch;
        if (impact != null)
        {
            var ip = impact.Position.ToGd();
            var shooterPos = m.SpotOf(m.Player(impact.ShooterId)).Position.ToGd();
            var back = (ip - shooterPos).Normalized();
            FreeCam(ip - back * 260 + back.Cross(Vector3.Up) * 120 + Vector3.Up * 90, ip + Vector3.Up * 10, 60);
            await Frames(4);
            await Shot("11_battle");
        }

        // 10. HUD with the scoreboard
        _main.Field.RevealAll = false;
        _main.Field.SyncBases();
        _main.Host.Run(30);
        _main.Cam.Mode = CameraMode.Weapon;
        _main.Hud.ScoreboardVisible = true;
        await Frames(10);
        await Shot("12_scoreboard");
        _main.Hud.ScoreboardVisible = false;

        // 11. Shop
        _main.Shop.Toggle();
        await Frames(3);
        await Shot("13_shop");

        GetTree().Quit();
    }
}
