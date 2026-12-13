using Artillery.Core;
using Godot;

namespace NightArtillery.Client;

/// <summary>Night scene behind the main menu: one fortified castle with crew and builders, slow orbiting camera.</summary>
public partial class MenuBackdrop : Node3D
{
    private const ulong Seed = 7;
    private BaseView _base = null!;
    private Camera3D _cam = null!;
    private Vector3 _center;
    private float _t;
    private float _reload;

    public NightEnvironment Night { get; private set; } = null!;

    public static MenuBackdrop Create(Settings s)
    {
        var b = new MenuBackdrop { Name = "Backdrop" };
        b.Build(s);
        return b;
    }

    private void Build(Settings s)
    {
        Night = NightEnvironment.Create(s.VolumetricFog);
        AddChild(Night);
        var map = GameMap.Generate(Seed);
        var terrain = TerrainRenderer.Create(map);
        AddChild(terrain);
        AddChild(Vegetation.Create(map, terrain, Mathf.Min(s.TreeDensity, 1f)));

        var spot = map.Spots[0];
        _center = spot.Position.ToGd();
        _base = BaseView.Create(0, Battlefield.TeamColors[0], WeaponId.Howitzer152);
        _base.Position = _center;
        AddChild(_base);
        _base.Weapon.SetAim(2.4f, Mathf.DegToRad(58));

        _cam = new Camera3D { Fov = 55, Far = 4000 };
        AddChild(_cam);
        _cam.MakeCurrent();
        Place(0);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _t += dt;
        _reload = (_reload + dt / 7f) % 1f;
        // Builders keep raising the next fortification level, the crew keeps serving the gun.
        _base.UpdateWorks(3, 2, 3, 0.35, BuilderActivity.Building, dt);
        _base.Crew.Tick(WeaponId.Howitzer152, 3, _reload, _base.Weapon.Yaw.Rotation.Y, dt);
        Place(_t);
    }

    private void Place(float t)
    {
        float a = 0.6f + t * 0.035f;
        var eye = _center + new Vector3(Mathf.Sin(a) * 62, 24 + Mathf.Sin(t * 0.21f) * 3, Mathf.Cos(a) * 62);
        // Aim left of the castle so it sits in the right half of the screen, clear of the menu
        var dir = (_center - eye).Normalized();
        var right = dir.Cross(Vector3.Up).Normalized();
        _cam.LookAtFromPosition(eye, _center + new Vector3(0, 5, 0) - right * 26, Vector3.Up);
    }
}
