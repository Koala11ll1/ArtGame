using Artillery.Core;
using Godot;

namespace NightArtillery.Client;

/// <summary>Night scene behind the main menu: one fortified castle with crew and builders, slow orbiting camera.</summary>
public partial class MenuBackdrop : Node3D
{
    private const ulong Seed = 7;
    private BaseView _base = null!;
    private Camera3D _cam = null!;
    /// <summary>How far left of the castle the camera aims: 26 puts it in the right half of the screen, 0 in the middle.</summary>
    private float _aside = 26;
    private Vector3 _center;
    public int ProfilePage = -1;
    private (Color Team, PlayerLook Look) _shown;
    private float _t;
    private float _reload;
    private float _nextBoom = 3f;
    private readonly System.Random _rng = new(3);

    public NightEnvironment Night { get; private set; } = null!;

    public static MenuBackdrop Create(Settings s)
    {
        var b = new MenuBackdrop { Name = "Backdrop" };
        b.Build(s);
        return b;
    }

    private GraphicsOptions _graphics = null!;

    public override void _Ready() => Graphics.Apply(this, _graphics);

    private void Build(Settings s)
    {
        _graphics = s.Graphics;
        Night = NightEnvironment.Create(s.Graphics.Fog);
        AddChild(Night);
        var map = GameMap.Generate(Seed);
        var terrain = TerrainRenderer.Create(map);
        AddChild(terrain);
        AddChild(Vegetation.Create(map, terrain, Mathf.Min(s.Graphics.Trees, 1f)));

        var spot = map.Spots[0];
        _center = spot.Position.ToGd();
        terrain.SetHoles(new[] { _center });
        Show(Battlefield.TeamColors[0], s.Look);

        _cam = new Camera3D { Fov = 55, Far = 4000 };
        AddChild(_cam);
        _cam.MakeCurrent();
        Place(0);
        AddChild(new Audio.Ambience { Strength = 0.35f });
    }

    /// <summary>Rebuilds the castle in this color and look.</summary>
    public void Show(Color team, PlayerLook look)
    {
        // Edits to the cloth need only a new texture on this castle's material.
        var previous = _shown;
        _shown = (team, look);
        if (previous.Team == team && previous.Look == (look with
            {
                Banner = previous.Look.Banner, Field = previous.Look.Field, Accent = previous.Look.Accent,
                Crest = previous.Look.Crest, Symbol = previous.Look.Symbol,
            }) && _base?.Castle.FindChild("Banner", true, false) is MeshInstance3D { MaterialOverride: ShaderMaterial cloth })
        {
            cloth.SetShaderParameter("design", Models.FlagArt.Texture(team, look));
            return;
        }
        _base?.QueueFree();
        _base = BaseView.Create(0, team, WeaponId.Howitzer152, look);
        _base.Position = _center;
        AddChild(_base);
        _base.Weapon.SetAim(2.4f, Mathf.DegToRad(58));
    }

    /// <summary>Lobby: the castle in the middle, seen from the banner's side and lit from the camera (the night hides the colors).</summary>
    public void ShowOff()
    {
        _aside = 4;
        _t = 75;
        _cam.AddChild(new SpotLight3D
        {
            SpotRange = 130, SpotAngle = 40, LightEnergy = 14, SpotAttenuation = 0.6f, LightColor = new Color(1f, 0.95f, 0.86f), LightVolumetricFogEnergy = 0,
        });
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _t += dt;
        _reload = (_reload + dt / 7f) % 1f;
        // Builders keep raising the next fortification level, the crew keeps serving the gun.
        _base.UpdateWorks(3, 2, 3, 140, BuilderActivity.Building, dt);
        _base.UpdateCrew(3, _reload, 4, null, dt);
        Place(_t);

        // The war goes on somewhere beyond the hills
        _nextBoom -= dt;
        if (_nextBoom <= 0)
        {
            _nextBoom = 5f + (float)_rng.NextDouble() * 10f;
            float a = (float)(_rng.NextDouble() * Mathf.Tau), d = 700 + (float)_rng.NextDouble() * 900;
            var far = _center + new Vector3(Mathf.Sin(a) * d, 0, Mathf.Cos(a) * d);
            Audio.Sfx.At(this, _rng.NextDouble() < 0.7 ? Audio.SoundBank.BoomFar : Audio.SoundBank.FireHowitzer, far, unitSize: 160, db: -4);
        }
    }

    private void Place(float t)
    {
        if (ProfilePage == 2)
        {
            // Frame the keep flag to the right of the editor controls.
            var target = _center + new Vector3(-8.5f, 18.4f, -10.5f);
            _cam.LookAtFromPosition(target + new Vector3(-2, .7f, 8), target - Vector3.Right * 2.7f, Vector3.Up);
            return;
        }
        if (ProfilePage == 1)
        {
            var offset = new Vector3(Mathf.Sin(t * .17f) * 28, 38, 70);
            var rightAxis = Vector3.Up.Cross(offset).Normalized();
            _cam.LookAtFromPosition(_center + offset, _center + Vector3.Up * 6 - rightAxis * 24, Vector3.Up);
            return;
        }
        float a = 0.6f + t * 0.035f;
        var eye = _center + new Vector3(Mathf.Sin(a) * 62, 24 + Mathf.Sin(t * 0.21f) * 3, Mathf.Cos(a) * 62);
        var dir = (_center - eye).Normalized();
        var right = dir.Cross(Vector3.Up).Normalized();
        _cam.LookAtFromPosition(eye, _center + new Vector3(0, 5, 0) - right * _aside, Vector3.Up);
    }
}
