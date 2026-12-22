using System.Collections.Generic;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;

namespace NightArtillery.Client;

public static class Conv
{
    public static Vector3 ToGd(this Vec3 v) => new((float)v.X, (float)v.Y, (float)v.Z);
}

/// <summary>Ribbon trail that faces the camera, rebuilt every frame from recent points.</summary>
public partial class Trail : MeshInstance3D
{
    private readonly List<Vector3> _points = new();
    private ImmediateMesh _im = new();
    public int MaxPoints = 90;
    public float Width = 0.9f;

    public static Trail Create(Color color, float intensity, float width)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/trail.gdshader") };
        m.SetShaderParameter("color", color);
        m.SetShaderParameter("intensity", intensity);
        var t = new Trail { Width = width, MaterialOverride = m, CastShadow = ShadowCastingSetting.Off, TopLevel = true };
        t.Mesh = t._im;
        return t;
    }

    public void Push(Vector3 p)
    {
        if (_points.Count > 0 && _points[^1].DistanceSquaredTo(p) < 0.25f) return;
        _points.Add(p);
        if (_points.Count > MaxPoints) _points.RemoveAt(0);
    }

    public void Clear() => _points.Clear();

    public override void _Process(double delta)
    {
        _im.ClearSurfaces();
        var cam = GetViewport().GetCamera3D();
        if (_points.Count < 2 || cam == null) return;
        var eye = cam.GlobalPosition;
        _im.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i < _points.Count; i++)
        {
            var p = _points[i];
            var dir = (i < _points.Count - 1 ? _points[i + 1] - p : p - _points[i - 1]).Normalized();
            var side = dir.Cross(eye - p).Normalized() * Width * (0.4f + 0.6f * i / _points.Count);
            float a = (float)i / (_points.Count - 1);
            _im.SurfaceSetColor(new Color(1, 1, 1, a * a));
            _im.SurfaceSetUV(new Vector2(a, 0));
            _im.SurfaceAddVertex(p - side);
            _im.SurfaceSetColor(new Color(1, 1, 1, a * a));
            _im.SurfaceSetUV(new Vector2(a, 1));
            _im.SurfaceAddVertex(p + side);
        }
        _im.SurfaceEnd();
    }
}

/// <summary>A visible shell: body, glowing tracer, small light and a trail.</summary>
public partial class ShellView : Node3D
{
    public Trail Trail { get; private set; } = null!;
    public bool IsRocket;

    public static ShellView Create(WeaponId weapon, bool own)
    {
        var v = new ShellView { IsRocket = weapon == WeaponId.RocketLauncher };
        var b = new MeshBuilder();
        float s = weapon switch { WeaponId.Howitzer152 => 1.8f, WeaponId.Mortar120 => 1.4f, _ => 1.0f };
        if (v.IsRocket)
        {
            b.Tube("metal", new Vector3(0, 0, 0.9f), new Vector3(0, 0, -0.7f), 0.12f, 0.12f, 8);
            b.Tube("rocket_tip", new Vector3(0, 0, -0.7f), new Vector3(0, 0, -1.1f), 0.12f, 0.01f, 8);
        }
        else
        {
            b.Tube("metal_tan", new Vector3(0, 0, 0.3f * s), new Vector3(0, 0, -0.15f * s), 0.06f * s, 0.07f * s, 8);
            b.Tube("metal_dark", new Vector3(0, 0, -0.15f * s), new Vector3(0, 0, -0.4f * s), 0.07f * s, 0.01f, 8);
        }
        v.AddChild(new MeshInstance3D { Mesh = b.Build(Materials.All) });

        var glowColor = v.IsRocket ? new Color(1f, 0.55f, 0.2f) : own ? new Color(1f, 0.75f, 0.4f) : new Color(1f, 0.35f, 0.25f);
        var glow = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = v.IsRocket ? 0.9f : 0.45f, Height = v.IsRocket ? 1.8f : 0.9f, RadialSegments = 10, Rings = 6 },
            MaterialOverride = Materials.Fx(glowColor, v.IsRocket ? 6f : 3f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = v.IsRocket ? new Vector3(0, 0, 1.0f) : Vector3.Zero,
        };
        v.AddChild(glow);
        v.AddChild(new OmniLight3D
        {
            LightColor = glowColor,
            LightEnergy = v.IsRocket ? 3f : 0.8f,
            OmniRange = v.IsRocket ? 40f : 14f,
            Position = new Vector3(0, 0, 1),
        });
        v.Trail = Trail.Create(v.IsRocket ? new Color(1f, 0.6f, 0.3f) : glowColor, v.IsRocket ? 4f : 2.3f, v.IsRocket ? 1.6f : 0.72f);
        v.AddChild(v.Trail);
        return v;
    }

    private AudioStreamPlayer3D? _sound;
    private string? _soundName;

    /// <summary>
    /// Rocket motor roar early in flight; then the classic falling whistle, which drops in pitch and grows louder
    /// as the shell nears the ground. Only audible close by.
    /// </summary>
    public void UpdateSound(float heightAboveGround, float verticalSpeed, double flightTime)
    {
        string? want = IsRocket && flightTime < 2.5 ? Audio.SoundBank.RocketBurn
            : verticalSpeed < 0 && heightAboveGround < 650 ? Audio.SoundBank.Whistle : null;
        if (want != _soundName)
        {
            _sound?.QueueFree();
            _sound = null;
            _soundName = want;
            if (want != null)
            {
                _sound = new AudioStreamPlayer3D
                {
                    Stream = Audio.SoundBank.Get(want), Bus = Audio.Sfx.BusSfx, Autoplay = true,
                    UnitSize = want == Audio.SoundBank.Whistle ? 18 : 30, MaxDistance = want == Audio.SoundBank.Whistle ? 700 : 900,
                    AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                };
                AddChild(_sound);
            }
        }
        if (_sound != null && _soundName == Audio.SoundBank.Whistle)
        {
            float k = Mathf.Clamp(heightAboveGround / 650f, 0, 1);
            _sound.PitchScale = Mathf.Lerp(0.62f, 1.3f, k);
            _sound.VolumeDb = Mathf.Lerp(-4f, -22f, k);
        }
    }

    public void UpdateFrom(Vec3 position, Vec3 velocity)
    {
        var p = position.ToGd();
        var vel = velocity.ToGd();
        GlobalPosition = p;
        if (vel.LengthSquared() > 1e-3f)
            LookAt(p + vel, Mathf.Abs(vel.Normalized().Y) > 0.99f ? Vector3.Forward : Vector3.Up);
        Trail.Push(p);
    }
}

/// <summary>Muzzle flash + smoke at the barrel.</summary>
public partial class MuzzleFlash : Node3D
{
    private float _t;
    private OmniLight3D _light = null!;
    private MeshInstance3D _ball = null!;

    private Vector3 _axis;
    private float _length;
    private ShaderMaterial _glow = null!;

    public static MuzzleFlash Create(WeaponId weapon, Vector3 axis, float size = 1)
    {
        var (scale, length, tint) = weapon switch
        {
            WeaponId.Howitzer152 => (1.85f, 3.9f, new Color(1,.58f,.19f)),
            WeaponId.Mortar120 => (1.36f, 2.2f, new Color(1,.72f,.33f)),
            WeaponId.RocketLauncher => (.83f, 4.8f, new Color(1,.88f,.63f)),
            _ => (.95f, 1.65f, new Color(1,.68f,.27f))
        };
        scale *= size;
        var f = new MuzzleFlash { _axis = axis, _length = length, _glow = Materials.Fx(tint, 8) };
        f._light = new OmniLight3D { LightColor = new Color(1f, 0.7f, 0.35f), LightEnergy = 22f * scale, OmniRange = 30f * scale };
        f.AddChild(f._light);
        f._ball = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 1.2f * scale, Height = 2.4f * scale, RadialSegments = 12, Rings = 6 },
            MaterialOverride = f._glow,
            Quaternion = new Quaternion(Vector3.Up, axis),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        f.AddChild(f._ball);
        var plume = Explosion.Smoke(12, 1.6f * scale, 6f, new Color(.52f,.49f,.45f), 4f);
        ((ParticleProcessMaterial)plume.ProcessMaterial).Direction = axis;
        f.AddChild(plume);
        f.AddChild(Explosion.PressureWave(scale*.24f, axis));
        f._Process(0);
        return f;
    }

    public override void _Process(double delta)
    {
        _t += (float)delta;
        float k = Mathf.Max(0, 1 - _t / 0.18f);
        if (_t > .22f)
        {
            if (_t > 4.5f) QueueFree();
            else { _ball.Visible = false; _light.Visible = false; }
            return;
        }
        _light.LightEnergy *= Mathf.Exp(-21f * (float)delta);
        float stretch = _length * (.55f + .45f * Mathf.Sin(k*Mathf.Pi));
        _ball.Scale = new Vector3(.35f+.42f*k, stretch, .35f+.42f*k);
        _ball.Position = _axis * (stretch * ((SphereMesh)_ball.Mesh).Radius * .86f);
        _glow.SetShaderParameter("intensity", 9*k*k);
        _ball.Visible = k > 0;
    }
}

/// <summary>
/// Explosion: a flash visible from far away, fireball, smoke column, sparks and a crater decal.
/// </summary>
public partial class Explosion : Node3D
{
    private float _t;
    private OmniLight3D _flash = null!;
    private MeshInstance3D _fireball = null!;
    private MeshInstance3D _shock = null!;
    private bool _airborne;
    private float _size;
    private float _flashEnergy;
    private ShaderMaterial _fireMat = null!;

    private static Texture2D? _craterTex;

    public static Explosion Create(float blastRadius, bool big = false, bool airborne = false)
    {
        var e = new Explosion { _airborne = airborne, _size = blastRadius / 30f * (big ? 2.2f : 1f) };
        float s = e._size;
        e._flashEnergy = 42f * s;
        e._flash = new OmniLight3D
        {
            LightColor = new Color(1f, 0.62f, 0.3f),
            LightEnergy = e._flashEnergy,
            OmniRange = 140f * Mathf.Sqrt(s),
            OmniAttenuation = 1.2f,
            Position = Vector3.Up * 6 * s,
            ShadowEnabled = false,
        };
        e.AddChild(e._flash);

        e._fireMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/fireball.gdshader") };
        e._fireMat.SetShaderParameter("seed", (float)GD.RandRange(0, 100));
        e._fireball = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 1, Height = 2, RadialSegments = 28, Rings = 14 },
            MaterialOverride = e._fireMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        e.AddChild(e._fireball);

        e._shock = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.85f, OuterRadius = 1f, Rings = 32, RingSegments = 6 },
            MaterialOverride = Materials.Fx(new Color(1f, 0.7f, 0.45f), 0.8f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = Vector3.Up * 0.5f,
        };
        e.AddChild(e._shock);

        e.AddChild(Smoke(25, 7.8f * s, 13f * s, new Color(0.30f, 0.27f, 0.24f), 9f));
        e.AddChild(Smoke(10, 4f * s, 3f * s, new Color(1.0f, 0.55f, 0.25f), 1.4f, emission: 4f));
        e.AddChild(Sparks(s));
        if (airborne) return e;
        e.AddChild(Dirt(s));
        e.AddChild(PressureWave(s));

        var decal = new Decal
        {
            Size = new Vector3(blastRadius * 0.9f, 12, blastRadius * 0.9f),
            TextureAlbedo = CraterTexture(),
            Modulate = new Color(1, 1, 1, 0.92f),
            UpperFade = 0.4f,
            LowerFade = 0.4f,
            CullMask = 1,
        };
        decal.RotationDegrees = new Vector3(0, (float)GD.RandRange(0, 360), 0);
        e.AddChild(decal);
        return e;
    }

    public override void _Process(double delta)
    {
        _t += (float)delta;
        if (_t > 2.5f)
        {
            _flash.Visible = false;
            if (_t < 10) return;
            if (_airborne) { QueueFree(); return; }
            foreach (var child in GetChildren())
                if (child is not Decal) child.QueueFree();
            SetProcess(false);
            return;
        }
        float s = _size;
        _flash.LightEnergy = _flashEnergy * Mathf.Exp(-_t * 6f) + 3f * s * Mathf.Max(0, 1 - _t / 2.5f);
        float grow = 1 - Mathf.Exp(-_t * 14f);
        _fireball.Scale = new Vector3(1, .61f + .74f*grow, 1) * (1f + 10f * s * grow);
        _fireball.Position = Vector3.Up * (4f * s * grow + _t * 6f);
        float fade = Mathf.Clamp(1 - _t / 1.1f, 0, 1);
        _fireMat.SetShaderParameter("intensity", 10f * fade);
        _fireMat.SetShaderParameter("age", 1 - fade);
        _fireball.Visible = fade > 0;
        float shock = Mathf.Clamp(_t / 0.35f, 0, 1);
        _shock.Scale = new Vector3(1, .06f, 1) * (2 + 26f * s * Mathf.Sqrt(shock));
        _shock.Visible = !_airborne && shock < 1;
        ((ShaderMaterial)_shock.MaterialOverride).SetShaderParameter("intensity", 2.4f * (1 - shock) * (1 - shock));
    }

    private static int Budget(int amount) => Graphics.Effects switch
    {
        GraphicsQuality.Low => Mathf.Max(3, amount / 3),
        GraphicsQuality.Medium => amount * 2 / 3,
        _ => amount
    };

    // Emit from a narrow annulus, then spread in the plane normal to the barrel or ground.
    public static GpuParticles3D PressureWave(float size, Vector3? muzzle = null)
    {
        var axis = muzzle ?? Vector3.Up;
        var wave = Smoke(muzzle.HasValue ? 18 : 32, 4.4f*size, muzzle.HasValue ? 6 : .6f,
            muzzle.HasValue ? new Color(.72f,.7f,.66f) : new Color(.42f,.33f,.23f), muzzle.HasValue ? 1.1f : 2.3f);
        wave.Explosiveness = 1;
        var pm = (ParticleProcessMaterial)wave.ProcessMaterial;
        pm.Direction = pm.EmissionRingAxis = axis;
        pm.Spread = 4;
        pm.EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Ring;
        pm.EmissionRingHeight = .1f;
        pm.EmissionRingInnerRadius = 2.5f*size;
        pm.EmissionRingRadius = 3*size;
        pm.RadialVelocityMin = 10*size;
        pm.RadialVelocityMax = 15*size;
        return wave;
    }

    public static GpuParticles3D Smoke(int amount, float size, float rise, Color color, float lifetime, float emission = 0f)
    {
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/smoke.gdshader") };
        mat.SetShaderParameter("smoke_color", new Color(1, 1, 1));
        mat.SetShaderParameter("emission", emission);
        var ramp = new Gradient();
        ramp.SetColor(0, new Color(color, 0f));
        ramp.SetColor(1, new Color(color * 0.6f, 0f));
        ramp.AddPoint(0.08f, new Color(color, 0.9f));
        ramp.AddPoint(0.5f, new Color(color * 0.8f, 0.55f));
        var scale = new Curve();
        scale.AddPoint(new Vector2(0, 0.3f));
        scale.AddPoint(new Vector2(0.3f, 0.8f));
        scale.AddPoint(new Vector2(1, 1.6f));
        var pm = new ParticleProcessMaterial
        {
            Direction = Vector3.Up,
            Spread = 35f,
            InitialVelocityMin = rise * 0.4f,
            InitialVelocityMax = rise,
            Gravity = new Vector3(0.6f, 0.8f, 0.2f),
            DampingMin = 1.5f,
            DampingMax = 3f,
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = size * 0.4f,
            ScaleMin = size * 0.7f,
            ScaleMax = size * 1.3f,
            ScaleCurve = new CurveTexture { Curve = scale },
            ColorRamp = new GradientTexture1D { Gradient = ramp },
            AngleMin = 0,
            AngleMax = 360,
        };
        return new GpuParticles3D
        {
            Amount = Budget(amount),
            Lifetime = lifetime,
            OneShot = true,
            Explosiveness = 0.9f,
            Emitting = true,
            ProcessMaterial = pm,
            DrawPass1 = new QuadMesh { Size = Vector2.One, Material = mat },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityAabb = new Aabb(new Vector3(-60, -10, -60), new Vector3(120, 120, 120)),
            LocalCoords = false,
        };
    }

    private static GpuParticles3D Sparks(float s)
    {
        var pm = new ParticleProcessMaterial
        {
            Direction = Vector3.Up,
            Spread = 70f,
            InitialVelocityMin = 25f * Mathf.Sqrt(s),
            InitialVelocityMax = 60f * Mathf.Sqrt(s),
            Gravity = new Vector3(0, -40, 0),
            ScaleMin = 0.5f,
            ScaleMax = 1.4f,
        };
        var mesh = new BoxMesh { Size = new Vector3(0.14f, 1.45f, 0.14f), Material = Materials.Fx(new Color(1f, 0.7f, 0.3f), 8f) };
        pm.ParticleFlagAlignY = true;
        return new GpuParticles3D
        {
            Amount = Budget(84),
            Lifetime = 1.6f,
            OneShot = true,
            Explosiveness = 1f,
            Emitting = true,
            ProcessMaterial = pm,
            DrawPass1 = mesh,
            LocalCoords = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityAabb = new Aabb(new Vector3(-80, -10, -80), new Vector3(160, 100, 160)),
        };
    }

    public static GpuParticles3D Dirt(float s)
    {
        var pm = new ParticleProcessMaterial
        {
            Direction = Vector3.Up,
            Spread = 40f,
            InitialVelocityMin = 12f * Mathf.Sqrt(s),
            InitialVelocityMax = 32f * Mathf.Sqrt(s),
            Gravity = new Vector3(0, -30, 0),
            ScaleMin = 0.3f,
            ScaleMax = 1.2f,
            AngularVelocityMin = -300,
            AngularVelocityMax = 300,
        };
        var mesh = new BoxMesh { Size = new Vector3(0.5f, 0.35f, 0.4f), Material = Materials.Get("rock") };
        return new GpuParticles3D
        {
            Amount = Budget(38),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Lifetime = 2.5f,
            OneShot = true,
            Explosiveness = 1f,
            Emitting = true,
            ProcessMaterial = pm,
            DrawPass1 = mesh,
            LocalCoords = false,
            VisibilityAabb = new Aabb(new Vector3(-60, -10, -60), new Vector3(120, 80, 120)),
        };
    }

    private static Texture2D CraterTexture()
    {
        if (_craterTex != null) return _craterTex;
        const int n = 128;
        var img = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
        var noise = new PerlinNoise(5);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x - n / 2f) / (n / 2f), dy = (y - n / 2f) / (n / 2f);
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                float jag = (float)noise.Fbm(Mathf.Cos(ang) * 2 + 5, Mathf.Sin(ang) * 2 + 5, 3) * 0.25f;
                float rr = r + jag + .055f * Mathf.Sin(ang*23 + jag*8) * r;
                float a = 1 - Mathf.SmoothStep(0.55f, 1.0f, rr);
                float rim = Mathf.SmoothStep(0.45f, 0.65f, rr) * (1 - Mathf.SmoothStep(0.65f, 0.9f, rr));
                float speck = (float)noise.Sample(x * 0.3, y * 0.3) * 0.5f + 0.5f;
                var c = new Color(0.035f, 0.03f, 0.025f).Lerp(new Color(0.16f, 0.12f, 0.09f), rim * 0.8f + speck * 0.15f);
                img.SetPixel(x, y, new Color(c, a * (0.75f + 0.25f * speck)));
            }
        img.GenerateMipmaps();
        _craterTex = ImageTexture.CreateFromImage(img);
        return _craterTex;
    }
}
