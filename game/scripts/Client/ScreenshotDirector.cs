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
    /// <summary>No HUD and no name tags in the pictures.</summary>
    private bool _clean;

    public ScreenshotDirector(Main main, string dir)
    {
        _main = main;
        _dir = dir;
    }

    public override async void _Ready()
    {
        try
        {
            if (_main.Args.ShotsOnly == "squads") await Squads();
            else if (_main.Args.ShotsOnly == "assault") await Assault();
            else if (_main.Args.ShotsOnly == "site") await Site();
            else
            {
                await Run();
                await Squads();
            }
            GetTree().Quit();
        }
        catch (System.Exception e)
        {
            GD.PushError($"Screenshot tour failed: {e}");
            GetTree().Quit(1);
        }
    }

    /// <summary>Steps the match until the condition holds, the match ends, or the time limit passes.</summary>
    private void StepUntil(System.Func<bool> done, double maxSeconds = 60)
    {
        int limit = (int)(maxSeconds / Balance.Dt);
        for (int i = 0; i < limit && !done() && !_main.Host.Match.IsOver; i++) _main.Host.Step();
    }

    private async Task Frames(int n)
    {
        for (int i = 0; i < n; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task Shot(string name)
    {
        if (_clean)
        {
            foreach (var layer in _main.FindChildren("*", nameof(CanvasLayer), true, false)) ((CanvasLayer)layer).Visible = false;
            foreach (var tag in _main.FindChildren("*", nameof(Label3D), true, false)) ((Label3D)tag).Visible = false;
            await Frames(1);
        }
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        _main.SaveScreenshot($"{_dir}/{name}.png");
    }

    private void FreeCam(Vector3 from, Vector3 lookAt, float fov = 60)
    {
        _main.Cam.Fov = fov;
        _main.Cam.SetFree(from, lookAt);
    }

    /// <summary>Infantry: the shop tab, picking a circle, the truck, the march, the assault on the enemy's castle and on mine.</summary>
    private async Task Squads()
    {
        var m = _main.Host.Match;
        var me = m.Player(_main.LocalId);
        await Frames(8);
        PlayerState Nearest() => m.Players.Where(p => p.Alive && p.Id != me.Id)
            .MinBy(p => Vec3.HorizontalDistance(m.SpotOf(p).Position, m.SpotOf(me).Position))!;
        m.Apply(new CoinsChanged(me.Id, 5000, 5000));
        _main.Host.Flush();
        m.HireSquad(me.Id, SquadKind.Assault, Nearest().SpotIndex);
        var q = m.Squads.Last(x => x.OwnerId == me.Id);
        Vector3 At() => new((float)q.Position.X, (float)m.Map.Terrain.HeightAt(q.Position.X, q.Position.Z), (float)q.Position.Z);
        _main.Shop.Visible = true;
        _main.Shop.OpenTab(true);
        await Frames(4);
        await Shot("42_squad_shop");
        _main.Shop.Visible = false;

        async Task Watch(string name, Vector3 from, float up = 1.2f)
        {
            for (int i = 0; i < 20; i++) { _main.Host.Run(0.05); await Frames(1); }
            FreeCam(At() + from, At() + Vector3.Up * up, 60);
            for (int i = 0; i < 3; i++) { _main.Host.Run(0.05); await Frames(1); }
            await Shot(name);
        }
        await Watch("42b_truck", new Vector3(12, 5, 9));
        StepUntil(() => q.State == SquadState.Marching, 120);
        _main.Host.Run(4);
        await Watch("42c_march", new Vector3(11, 5, 11));
        _main.Map.Pick = SquadKind.Scouts;
        _main.Map.Visible = true;
        _main.Map.ShowAll();
        await Frames(3);
        await Shot("42d_map");
        _main.Map.Pick = null;
        _main.Map.Visible = false;
        await Assault();
    }

    /// <summary>Squads under the walls: mine at an enemy castle, then an enemy one at mine. Many fall on the way, so it sends new ones.</summary>
    private async Task Assault()
    {
        var m = _main.Host.Match;
        var me = m.Player(_main.LocalId);
        await Frames(4);
        foreach (bool mine in new[] { true, false })
        {
            Squad? There() => m.Squads.FirstOrDefault(q => q.State == SquadState.Assaulting && q.MenLeft >= 3
                && (mine ? q.OwnerId == me.Id : m.EnemyAt(q.OwnerId, q.SpotIndex) == me));
            for (int i = 0; i < 40 && There() == null && !m.IsOver; i++)
            {
                foreach (var p in m.Players.Where(p => p.Alive && (p.Id == me.Id) == mine))
                {
                    m.Apply(new CoinsChanged(p.Id, 5000, 0));
                    var to = mine ? m.Players.Where(x => x.Alive && x.Id != me.Id)
                        .MinBy(x => Vec3.HorizontalDistance(m.SpotOf(x).Position, m.SpotOf(me).Position)) : me;
                    if (to != null) m.HireSquad(p.Id, SquadKind.Assault, to.SpotIndex);
                }
                StepUntil(() => There() != null, 15);
            }
            _main.Host.Run(4);
            if (There() is not { } squad || m.EnemyAt(squad.OwnerId, squad.SpotIndex) is not { } target) continue;
            var castle = m.SpotOf(target).Position.ToGd();
            var at = new Vector3((float)squad.Position.X, castle.Y, (float)squad.Position.Z);
            var back = (at - castle).Normalized();
            FreeCam(at + back * 14 + back.Cross(Vector3.Up) * 12 + Vector3.Up * 7, castle + back * 26 + Vector3.Up * 3, 65);
            for (int i = 0; i < 24; i++) { _main.Host.Run(0.05); await Frames(1); }
            await Shot(mine ? "42e_assault" : "42f_defence");
        }
    }

    /// <summary>Pictures for the web site: no HUD and no name tags. The map and the time of day come from the command line.</summary>
    private async Task Site()
    {
        var m = _main.Host.Match;
        var me = m.Player(_main.LocalId);
        await Frames(8);
        _clean = true;

        var target = m.Players.Where(p => p.Id != me.Id).MinBy(p => Vec3.HorizontalDistance(m.SpotOf(p).Position, m.SpotOf(me).Position))!;
        var mine = m.SpotOf(me).Position.ToGd();
        var theirs = m.SpotOf(target).Position.ToGd();
        _main.Aim.AimAt(new Vec2(m.SpotOf(target).Position.X, m.SpotOf(target).Position.Z));
        FreeCam(mine + new Vector3(-44, 11, 50), mine + new Vector3(4, 9, 0), 58);
        await Frames(6);
        await Shot("site_castle");
        m.Apply(new CoinsChanged(me.Id, 5000, 5000));
        for (int i = 0; i < 3; i++) m.BuyCrew(me.Id);
        _main.Host.Flush();
        FreeCam(mine + new Vector3(7, 3.4f, 8.5f), mine + new Vector3(-0.5f, 1.7f, 0), 52);
        await Frames(12);
        await Shot("site_crew");

        // A big hit on the neighbour's castle, seen from the ground
        _main.Field.RevealAll = true;
        _main.Field.SyncBases();
        var across = (theirs - mine).Normalized().Cross(Vector3.Up);
        FreeCam(theirs + across * 85 + Vector3.Up * 16, theirs + Vector3.Up * 9, 55);
        await Frames(4);
        ShellImpact? hit = null;
        void Catch(GameEvent e) { if (e is ShellImpact s && Vec3.HorizontalDistance(s.Position, m.SpotOf(target).Position) < 32) hit ??= s; }
        _main.Host.EventRaised += Catch;
        for (int i = 0; i < 25 && hit == null; i++)
        {
            var (az, dist) = Ballistics.SolveAim(m.MuzzleOf(me), new Vec2(m.SpotOf(target).Position.X, m.SpotOf(target).Position.Z), me.Stats.LaunchSpeed, me.Stats.Range, m.CurrentWind, m.Map.Terrain);
            m.Fire(me.Id, az, dist);
            StepUntil(() => hit != null || me.CanFire && m.Shells.Count == 0, 25);
        }
        _main.Host.EventRaised -= Catch;
        await Frames(4);
        await Shot("site_impact");
        await Assault();
    }

    private async Task Run()
    {
        var m = _main.Host.Match;
        var me = m.Player(_main.LocalId);
        var myPos = m.SpotOf(me).Position.ToGd();
        _main.Hud.ShowHints(true);
        await Frames(8);

        // Choose the nearest enemy as the target of the demo shots.
        var target = m.Players.Where(p => p.Id != me.Id)
            .OrderBy(p => Vec3.HorizontalDistance(m.SpotOf(p).Position, m.SpotOf(me).Position)).First();
        var targetPos = m.SpotOf(target).Position;

        // 1. Behind the weapon, aiming at the enemy's circle
        _main.Aim.AimAt(m.Map.Spots[target.SpotIndex].CircleCenter);
        _main.Cam.Mode = CameraMode.Weapon;
        await Frames(20);
        await Shot("01_weapon_view");
        _main.Cam.High = true;
        await Frames(20);
        await Shot("01b_over_the_walls");
        _main.Cam.High = false;
        await Frames(20);

        // 2. Castle close-up
        FreeCam(myPos + new Vector3(-38, 16, 46), myPos + new Vector3(0, 7, 0), 55);
        await Frames(4);
        await Shot("02_castle");

        // 3. Castle from the walls, looking at the mortar pit
        FreeCam(myPos + new Vector3(9, 9, 13), myPos + new Vector3(0, 0.5f, 0), 50);
        await Frames(4);
        await Shot("03_courtyard");

        // On foot: out of the gun, in the yard and up on the west wall
        _main.SetOnFoot(true);
        _main.Walker.Teleport(new Vector2(-6, 9), Mathf.DegToRad(-60));
        _main.Walker.Pitch = -0.2f;
        await Frames(6);
        await Shot("36_on_foot_yard");
        _main.Walker.Teleport(new Vector2(-23.9f, 2), Mathf.DegToRad(10));
        _main.Walker.Pitch = -0.32f;
        await Frames(6);
        await Shot("37_on_foot_wall");
        // The way from the gun to the depot and back must stay walkable
        var (at, floor) = (CastleWalk.Start, 0f);
        var up = new Vector2(DepotModel.StairX0 - 1, DepotModel.MidZ);
        var down = new Vector2(DepotModel.Pick.X, DepotModel.Pick.Z);
        foreach (var to in new[] { up, down, up, CastleWalk.Start })
        {
            for (int i = 0; i < 200 && at.DistanceTo(to) > 0.06f; i++) (at, floor) = CastleWalk.Move(at, floor, (to - at).Normalized() * 0.1f);
            if (at.DistanceTo(to) > 0.06f) throw new System.InvalidOperationException($"Stuck on the way to the depot at {at}, floor {floor}");
            GD.Print($"walked to {to}, floor {floor}");
        }

        // The depot: from the yard, on the stairs, inside, and back at the gun with a crate
        _main.Walker.Teleport(new Vector2(-1.5f, DepotModel.MidZ), Mathf.DegToRad(90));
        _main.Walker.Pitch = -0.3f;
        await Frames(6);
        await Shot("38_depot_entrance");
        _main.Walker.Teleport(new Vector2(4f, DepotModel.MidZ), Mathf.DegToRad(90), underground: true);
        await Frames(6);
        await Shot("38b_depot_stairs");
        _main.Walker.Teleport(new Vector2(8.6f, DepotModel.MidZ), Mathf.DegToRad(90), underground: true);
        _main.Walker.Pitch = -0.1f;
        await Frames(6);
        await Shot("38c_depot_room");
        m.TakeCrate(me.Id);
        _main.Walker.Teleport(new Vector2(8.6f, DepotModel.MidZ), Mathf.DegToRad(-60), underground: true);
        await Frames(6);
        await Shot("38d_depot_crate");
        _main.Walker.Teleport(new Vector2(0, 7.4f), 0);
        await Frames(6);
        await Shot("38e_crate_at_gun");
        _main.Host.Run(2);
        m.PlaceCrate(me.Id);
        _main.SetOnFoot(false);

        // Walls: a howitzer shell on the east one, a mortar bomb on the north one, a chip from a far splash
        double wallHp = me.WallHp;
        var spot = m.SpotOf(me).Position;
        foreach (var (dx, dz, damage) in new[] { (26.0, 2.0, 210.0), (3.0, -25.0, 77.0), (-29.0, 8.0, 12.0) })
        {
            m.Apply(new ShellImpact(0, 0, target.Id, WeaponId.Howitzer152, new Vec3(spot.X + dx, spot.Y, spot.Z + dz), 55));
            m.Apply(new BaseDamaged(me.Id, target.Id, damage, me.Hp, me.WallHp - damage));
        }
        _main.Host.Flush();
        FreeCam(myPos + new Vector3(-5, 9, 10), myPos + new Vector3(15, 3, -5), 70);
        await Frames(12);
        await Shot("39_wall_hit");
        await Frames(170);
        await Shot("39b_wall_breach");
        FreeCam(myPos + new Vector3(44, 14, -38), myPos + new Vector3(12, 3, -8), 60);
        await Frames(4);
        await Shot("39c_breach_outside");
        FreeCam(myPos + new Vector3(13, 5, 2), myPos + new Vector3(24, 2, 2), 60);
        await Frames(4);
        await Shot("39d_breach_close");
        // Every other part: towers, gatehouse, keep, hall. The base is whole again before each pair of shots.
        double hp = me.Hp;
        foreach (var (name, a, b) in new[]
        {
            ("tower_keep", (26.0, 26.0, 77.0), (-7.0, -7.0, 110.0)),
            ("gate_hall", (1.0, 28.0, 110.0), (9.0, -9.0, 77.0)),
            ("heavy", (-26.0, 25.0, 300.0), (-9.0, -6.0, 210.0)),
        })
        {
            m.Apply(new BaseRepaired(me.Id, hp, wallHp));
            _main.Host.Flush();
            await Frames(4);
            foreach (var (dx, dz, damage) in new[] { a, b })
            {
                m.Apply(new ShellImpact(0, 0, target.Id, WeaponId.Howitzer152, new Vec3(spot.X + dx, spot.Y, spot.Z + dz), 55));
                m.Apply(new BaseDamaged(me.Id, target.Id, damage, me.Hp - damage, me.WallHp));
                _main.Host.Flush();
            }
            FreeCam(myPos + new Vector3(name == "heavy" ? -34 : 34, 26, 44), myPos + new Vector3(name == "heavy" ? -8 : 4, 5, 6), 60);
            await Frames(200);
            await Shot($"39e_{name}");
            FreeCam(myPos + new Vector3(4, 12, 12), myPos + new Vector3(name == "gate_hall" ? 8 : -9, 7, -9), 65);
            await Frames(4);
            await Shot($"39f_{name}_inside");
        }
        m.Apply(new BaseRepaired(me.Id, hp, wallHp));
        _main.Host.Flush();

        // The yard between the buildings and the walls
        FreeCam(myPos + new Vector3(6, 30, 40), myPos + new Vector3(-2, 0, 0), 65);
        await Frames(120);
        await Shot("39g_yard");
        FreeCam(myPos + new Vector3(-6, 14, -6), myPos + new Vector3(16, 1, 14), 70);
        await Frames(4);
        await Shot("39h_yard_east");
        FreeCam(myPos + new Vector3(20, 12, 62), myPos + new Vector3(0, 7, 20), 60);
        await Frames(4);
        await Shot("39i_front");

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
        var fired = _main.Aim.Fire();
        if (fired != FireResult.Ok) throw new System.InvalidOperationException($"Demo shot rejected: {fired}");
        _main.Host.Flush();
        _main.Host.Step();
        await Frames(3);
        await Shot("05_fire");
        await Frames(10);
        StepUntil(() => me.ReloadProgress >= Balance.LoadMarks[0], 5);
        m.LoadStep(me.Id, me.ReloadProgress);
        StepUntil(() => me.ReloadProgress >= Balance.LoadMarks[1], 5);
        await Frames(20);
        await Shot("05b_gun_drill");
        m.SetCover(me.Id, true);
        m.Apply(new FireStarted(me.Id));
        _main.Host.Flush();
        await Frames(60);
        await Shot("05c_cover_and_fire");
        m.SetCover(me.Id, false);
        while (me.Fire > 0) { m.Douse(me.Id); _main.Host.Step(); }

        m.Restock(me.Id);
        foreach (var (name, wait) in new[] { ("05d_man_goes", 2.5), ("05e_man_on_stairs", 1.7), ("05f_man_returns", 6.5) })
        {
            StepUntil(() => false, wait);
            FreeCam(myPos + new Vector3(-5.5f, 5.5f, 13.5f), myPos + new Vector3(1.5f, 0, 6f), 65);
            await Frames(4);
            await Shot(name);
        }
        StepUntil(() => me.CanFire, 20);
        _main.Cam.Mode = CameraMode.Weapon;
        m.Fire(me.Id, az, dist);
        _main.Host.Flush();
        _main.Host.Step();

        var shell = m.Shells.First(s => s.Shot.ShooterId == me.Id);
        double flight = Ballistics.FlightTime(dist, stats.LaunchSpeed);
        _main.Host.Run(System.Math.Max(0, flight * 0.7 - shell.Sim.Time));
        _main.Cam.Mode = CameraMode.Shell;
        await Frames(3);
        await Shot("06_shell_camera");

        // 6. Impact seen from the side of the enemy castle
        var tp = targetPos.ToGd();
        var side = (tp - myPos).Normalized().Cross(Vector3.Up);
        FreeCam(tp + side * 110 + Vector3.Up * 35 - (tp - myPos).Normalized() * 40, tp + Vector3.Up * 8, 55);
        StepUntil(() => !m.Shells.Any(s => s == shell), 30);
        await Frames(5);
        await Shot("07_impact");
        await Frames(25);
        await Shot("08_impact_smoke");

        // 7. Tactical map after a few more shots
        for (int i = 0; i < 4; i++)
        {
            StepUntil(() => me.CanFire, 30);
            var aim = Ballistics.SolveAim(m.MuzzleOf(me), new Vec2(targetPos.X + (i - 2) * 25, targetPos.Z + i * 15), stats.LaunchSpeed, stats.Range, m.CurrentWind, m.Map.Terrain);
            m.Fire(me.Id, aim.azimuth, aim.distance);
            _main.Host.Step();
        }
        _main.Host.Run(12);
        _main.Field.RevealAll = false;
        _main.Field.SyncBases();
        _main.Aim.AimAt(m.Map.Spots[target.SpotIndex].CircleCenter);
        _main.Map.Visible = true;
        _main.Map.ShowAll();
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
        StepUntil(() => impact != null, 60);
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
    }
}
