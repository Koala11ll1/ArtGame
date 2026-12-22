using System.Linq;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;

namespace NightArtillery.Client.Siege;

/// <summary>The automatic rifle, the cannon and the people of the siege.</summary>
internal static class SiegeModels
{
    /// <summary>The player's own group among their side.</summary>
    public static readonly Color GroupColor = new(0.45f, 0.95f, 0.45f);
    public static readonly Color DefenceColor = new(0.16f, 0.36f, 0.85f), AttackColor = new(0.8f, 0.16f, 0.1f);
    public static Color ColorOf(SiegeSide s) => s == SiegeSide.Defence ? DefenceColor : AttackColor;

    /// <summary>Points along −Z; the origin is the grip.</summary>
    private static readonly ArrayMesh?[] Rifles = new ArrayMesh?[2];
    public static readonly Vector3 Muzzle = new(0, 0.065f, -0.68f);

    /// <param name="own">In the player's own hands: the stock is at their cheek and would only hide the view.</param>
    public static Mesh Rifle(bool own = false)
    {
        if (Rifles[own ? 1 : 0] is { } made) return made;
        var b = new MeshBuilder();
        b.Box("metal_dark", new(0, 0.06f, -0.09f), new(0.05f, 0.075f, 0.3f), true);      // receiver
        b.Box("metal_dark", new(0, 0.105f, -0.07f), new(0.042f, 0.025f, 0.24f));          // dust cover
        b.Box("wood", new(0, 0.05f, -0.34f), new(0.052f, 0.055f, 0.2f), true);            // handguard
        b.Box("wood", new(0, 0.098f, -0.33f), new(0.038f, 0.026f, 0.16f));
        b.Tube("metal_dark", new(0, 0.065f, -0.42f), Muzzle, 0.011f, 0.011f, 8);
        b.Tube("metal_dark", new(0, 0.065f, -0.62f), Muzzle, 0.017f, 0.019f, 8);
        b.Box("metal_dark", new(0, 0.1f, -0.58f), new(0.01f, 0.06f, 0.015f));             // sights
        b.Box("metal_dark", new(0, 0.128f, -0.2f), new(0.034f, 0.018f, 0.03f));
        b.Box("steel", new(0.032f, 0.085f, -0.1f), new(0.02f, 0.014f, 0.05f), true);      // bolt handle
        for (int i = 0; i < 4; i++)                                                        // curved magazine
        {
            var at = new Transform3D(new Basis(Vector3.Right, 0.12f + i * 0.13f), new Vector3(0, 0.0f - i * 0.052f, -0.155f - i * i * 0.006f - i * 0.008f));
            b.Xform = at;
            b.Box("metal_dark", Vector3.Zero, new(0.03f, 0.06f, 0.075f), true);
        }
        b.Xform = new Transform3D(new Basis(Vector3.Right, -0.35f), new Vector3(0, -0.02f, 0.01f));
        b.Box("wood_dark", Vector3.Zero, new(0.036f, 0.11f, 0.045f), true);               // grip
        if (!own)
        {
            b.Xform = new Transform3D(new Basis(Vector3.Right, 0.1f), new Vector3(0, 0.035f, 0.2f));
            b.Box("wood", Vector3.Zero, new(0.04f, 0.075f, 0.3f), true);                  // stock
            b.Box("metal_dark", new(0, -0.012f, 0.155f), new(0.042f, 0.12f, 0.02f), true);
        }
        b.Xform = Transform3D.Identity;
        return Rifles[own ? 1 : 0] = b.Build(Materials.All);
    }

    /// <summary>The player's own arms around the rifle.</summary>
    public static Mesh Arms()
    {
        var b = new MeshBuilder();
        b.Tube("uniform", new(0.2f, -0.24f, 0.32f), new(0.02f, -0.05f, 0.07f), 0.07f, 0.048f, 10);
        b.Sphere("glove", new(0.005f, -0.035f, 0.03f), new(0.045f, 0.05f, 0.06f));
        b.Tube("uniform", new(-0.24f, -0.26f, 0.1f), new(-0.03f, 0.0f, -0.29f), 0.07f, 0.045f, 10);
        b.Sphere("glove", new(-0.01f, 0.02f, -0.33f), new(0.045f, 0.04f, 0.06f));
        return b.Build(Materials.All);
    }

    /// <summary>A field cannon: the carriage stays, the barrel (second node) turns up and down about its trunnions.</summary>
    public static (Node3D Turn, Node3D Barrel) Cannon(Node3D parent, Cannon at)
    {
        var turn = new Node3D { Position = at.Foot.ToGd() };
        parent.AddChild(turn);
        var b = new MeshBuilder();
        foreach (int s in new[] { -1, 1 })
        {
            b.Box("wood", new(s * 0.27f, 0.72f, 0.25f), new(0.12f, 0.42f, 1.5f), true);
            b.Xform = new Transform3D(new Basis(Vector3.Forward, Mathf.Pi / 2), new Vector3(s * 0.55f, 0.62f, -0.15f));
            b.Torus("wood_dark", Vector3.Zero, 0.56f, 0.06f, 22, 6);
            b.Cylinder("metal_dark", new(0, -0.12f, 0), 0.12f, 0.12f, 0.24f, 10, capBottom: true);
            for (int i = 0; i < 8; i++) b.BoxRotated("wood", Vector3.Zero, new(1.08f, 0.05f, 0.06f), Mathf.Pi * i / 8, true);
            b.Xform = Transform3D.Identity;
        }
        b.Box("wood_dark", new(0, 0.62f, -0.15f), new(1.0f, 0.14f, 0.16f), true);
        b.Xform = new Transform3D(new Basis(Vector3.Right, 0.36f), new Vector3(0, 0.42f, 1.25f));
        b.Box("wood", Vector3.Zero, new(0.3f, 0.2f, 1.5f), true);
        b.Xform = Transform3D.Identity;
        for (int i = 0; i < 4; i++) b.Sphere("metal_dark", new(1.25f + (i % 2) * 0.24f, 0.12f, 0.5f + i / 2 * 0.24f), Vector3.One * 0.12f, 6, 10);
        b.Sphere("metal_dark", new(1.37f, 0.3f, 0.62f), Vector3.One * 0.12f, 6, 10);
        turn.AddChild(new MeshInstance3D { Mesh = b.Build(Materials.All) });
        var barrel = new Node3D { Position = new(0, 1.1f, -0.1f) };
        turn.AddChild(barrel);
        b = new MeshBuilder();
        b.Tube("brass", new(0, 0, 0.75f), new(0, 0, -1.35f), 0.23f, 0.15f, 16);
        b.Tube("brass", new(0, 0, -1.25f), new(0, 0, -1.42f), 0.19f, 0.19f, 16);
        b.Tube("dark", new(0, 0, -1.4f), new(0, 0, -1.43f), 0.1f, 0.1f, 12);
        foreach (float z in new[] { 0.7f, 0.3f, -0.4f }) b.Tube("brass", new(0, 0, z), new(0, 0, z - 0.07f), 0.25f - (0.7f - z) * 0.03f, 0.25f - (0.7f - z) * 0.03f, 16);
        b.Sphere("brass", new(0, 0, 0.88f), Vector3.One * 0.11f);
        barrel.AddChild(new MeshInstance3D { Mesh = b.Build(Materials.All) });
        return (turn, barrel);
    }
}

/// <summary>A cannonball strikes: a short flash, dust and flying stones, at the scale of people.</summary>
public partial class BallBurst : Node3D
{
    private OmniLight3D _light = null!;
    private float _t;
    private static ParticleProcessMaterial? _flight;
    private static BoxMesh? _stone;

    public static BallBurst Create()
    {
        var b = new BallBurst();
        b.AddChild(b._light = new OmniLight3D { LightColor = new Color(1f, 0.65f, 0.35f), LightEnergy = 9, OmniRange = 16 });
        b.AddChild(Explosion.Smoke(12, 2.6f, 2.2f, new Color(0.5f, 0.46f, 0.41f), 3.2f));
        b.AddChild(Explosion.Smoke(6, 1.3f, 2.5f, new Color(1f, 0.55f, 0.25f), 0.45f, emission: 4));
        _flight ??= new ParticleProcessMaterial
        {
            Direction = Vector3.Up, Spread = 80, InitialVelocityMin = 3, InitialVelocityMax = 10, Gravity = new Vector3(0, -16, 0),
            ScaleMin = 0.3f, ScaleMax = 1.2f, AngularVelocityMin = -300, AngularVelocityMax = 300,
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere, EmissionSphereRadius = 0.8f,
        };
        _stone ??= new BoxMesh { Size = new Vector3(0.24f, 0.16f, 0.2f), Material = Materials.Get("rock") };
        b.AddChild(new GpuParticles3D
        {
            Amount = 26, Lifetime = 1.6f, OneShot = true, Explosiveness = 1, Emitting = true, ProcessMaterial = _flight, DrawPass1 = _stone,
            LocalCoords = false, VisibilityAabb = new Aabb(new Vector3(-12, -8, -12), new Vector3(24, 20, 24)),
        });
        return b;
    }

    public override void _Process(double delta)
    {
        _t += (float)delta;
        _light.LightEnergy = 9 * Mathf.Exp(-_t * 9);
        if (_t > 4) QueueFree();
    }
}

/// <summary>One person of the siege as others see them: walks, aims, falls.</summary>
public partial class FighterView : Node3D
{
    private Soldier _man = null!;
    private Node3D _rifle = null!;
    private Fighter _f = null!;
    private Label3D? _tag;
    private bool _group;
    /// <summary>The player looks at this comrade: only then those of other groups are named.</summary>
    public bool Pointed { private get; set; }
    /// <summary>What a comrade right before the eyes is made of, to be seen through.</summary>
    private GeometryInstance3D[]? _parts;
    private float _clear;
    private float _phase, _fallen, _yaw;
    private Vector3 _shown;
    private bool _wasAlive = true, _near;
    private float _late;
    private static readonly System.Collections.Generic.Dictionary<SiegeSide, StandardMaterial3D> Uniforms = new();

    public static FighterView Create(Fighter f, bool friend, PlayerLook look, bool group = false)
    {
        var color = SiegeModels.ColorOf(f.Side);
        var v = new FighterView { _f = f, Name = $"Fighter{f.Id}" };
        v._man = Soldier.Create(color, Outfit.Gunner, f.Id * 0.37f, look);
        v._man.OwnRifle = true;
        v.AddChild(v._man);
        // The whole uniform in the side's colour: who is who must be plain at once
        if (!Uniforms.TryGetValue(f.Side, out var uniform))
            Uniforms[f.Side] = uniform = new StandardMaterial3D { AlbedoColor = f.Side == SiegeSide.Defence ? new Color(0.09f, 0.17f, 0.42f) : new Color(0.45f, 0.08f, 0.05f), Roughness = 0.9f };
        foreach (MeshInstance3D body in v._man.FindChildren("*", nameof(MeshInstance3D), true, false))
            if (body.Skin != null && body.Mesh.GetSurfaceCount() > 1) body.SetSurfaceOverrideMaterial(0, uniform);
        v._rifle = new MeshInstance3D { Mesh = SiegeModels.Rifle() };
        v._man.AddChild(v._rifle);
        // Only the own side is named: an enemy's name through a wall would give them away
        // and nineteen names from all over the castle would cover the view
        if (friend)
        {
            // The own group stands out and is found from afar, the others are named when looked at
            v._group = group;
            var tag = v._tag = BaseView.NameTag(f.Name, group ? SiegeModels.GroupColor : color, new Vector3(0, 2.1f, 0));
            tag.VisibilityRangeEnd = group ? 200 : 0;
            tag.Visible = false;
            v._man.AddChild(tag);
        }
        if (friend) v._parts = v._man.FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>().Where(p => p is not Label3D).ToArray();
        v._shown = f.Body.Feet.ToGd();
        return v;
    }

    public Vector3 MuzzleAt => _rifle.GlobalTransform * SiegeModels.Muzzle;

    /// <summary>A comrade who stands in the way of the eyes fades, and is gone altogether at arm's length. Enemies never do.</summary>
    private void Clear()
    {
        if (_parts == null || GetViewport().GetCamera3D() is not { } cam) return;
        // From the eye to the line from the feet to the head
        var eye = _man.GlobalTransform.AffineInverse() * cam.GlobalPosition;
        float away = eye.DistanceTo(new Vector3(0, Mathf.Clamp(eye.Y, 0, 1.7f), 0)), clear = Mathf.Clamp((2.1f - away) / 1.2f, 0, 1);
        _tag!.Visible = _f.Alive && clear < 0.5f && (_group || Pointed);
        if (Mathf.IsEqualApprox(clear, _clear)) return;
        _clear = clear;
        foreach (var part in _parts)
        {
            part.Transparency = clear * 0.85f;
            // The bright band on the arm would still catch the eye
            if (part.MaterialOverride != null) part.Visible = clear < 0.25f;
            // Shadows stay: only the eyes look through
            part.CastShadow = clear < 1 ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var at = _f.Body.Feet.ToGd();
        if (_tag != null && _tag.Text != _f.Name) _tag.Text = _f.Name; // someone else took the place
        if (_f.Alive && !_wasAlive) (_shown, _fallen) = (at, 0);
        _wasAlive = _f.Alive;
        _shown = _shown.DistanceTo(at) > 4 ? at : _shown.Lerp(at, 1 - Mathf.Exp(-dt * 22));
        _man.Position = _shown;
        if (!_f.Alive)
        {
            _fallen += dt;
            float k = Mathf.Min(1, _fallen * 2.6f);
            _man.Rotation = new Vector3(Mathf.Pi / 2 * k * k, -_yaw, 0);
            _man.Position += Vector3.Up * (0.14f * k);
            Visible = _fallen < 3.5f;
            Clear();
            return;
        }
        Visible = true;
        Clear();
        // Out of sight or far away he need not move his arms and legs in every frame
        if (GetViewport().GetCamera3D() is { } cam)
        {
            float away = cam.GlobalPosition.DistanceTo(_man.GlobalPosition);
            int every = away > 8 && !cam.IsPositionInFrustum(_man.GlobalPosition + Vector3.Up) ? 8 : away > 45 ? 3 : 1;
            _late += dt;
            if ((Engine.GetProcessFrames() + (ulong)_f.Id) % (ulong)every != 0) return;
            (dt, _late, _near) = (_late, 0, away < 45);
        }
        var o = _f.Orders;
        _yaw = Mathf.LerpAngle(_yaw, (float)o.Steps.Yaw, 1 - Mathf.Exp(-dt * 16));
        _man.Rotation = new Vector3(0, -_yaw, 0);
        var v = _f.Body.Velocity;
        float speed = (float)v.HorizontalLength;
        Pose legs;
        if (_f.Cannon < 0 && speed > 0.4f)
        {
            float before = _phase;
            bool run = speed > 5.5f;
            _phase += dt * speed * Mathf.Tau / (run ? 2.6f : 1.9f);
            legs = run ? Pose.Run(_phase) : Pose.Walk(_phase);
            if (_near && _f.Body.Grounded && Mathf.Floor(_phase / Mathf.Pi) != Mathf.Floor(before / Mathf.Pi))
                Audio.Sfx.At(this, Audio.SoundBank.Step, _man.GlobalPosition, unitSize: 5, db: run ? -5 : -11, pitchJitter: 0.15f, maxDistance: 45);
        }
        else legs = _f.Body.Crouched ? Pose.Kneel : Pose.Stand;
        bool build = _f.Mending >= 0, serve = _f.Cannon >= 0;
        _rifle.Visible = !build && !serve;
        if (build) _man.Snap(Pose.Hammer((float)Time.GetTicksMsec() / 1000f * 9, false));
        else if (serve) _man.Snap(Pose.Stoop);
        else
        {
            float pitch = (float)o.Pitch, chest = legs.HipsY + 0.33f;
            // The rifle at the shoulder, turned with the look; both hands find it
            var hold = new Transform3D(new Basis(Vector3.Right, pitch), new Vector3(0.11f, chest, -0.4f));
            _rifle.Transform = hold;
            _man.Snap(legs.Reach(hold * new Vector3(-0.01f, 0.0f, -0.3f), hold * new Vector3(0, -0.03f, 0.02f)));
        }
    }
}
