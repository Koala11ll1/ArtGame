using System.Collections.Generic;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>Joint angles of a <see cref="Soldier"/>, degrees. Positive limb angles swing forward (−Z).</summary>
public struct Pose
{
    public float HipsY, Torso, Head;
    public float LShoulder, RShoulder, LShoulderOut, RShoulderOut, LElbow, RElbow;
    public float LHip, RHip, LKnee, RKnee;

    public static Pose Lerp(in Pose a, in Pose b, float t) => new()
    {
        HipsY = Mathf.Lerp(a.HipsY, b.HipsY, t),
        Torso = Mathf.Lerp(a.Torso, b.Torso, t),
        Head = Mathf.Lerp(a.Head, b.Head, t),
        LShoulder = Mathf.Lerp(a.LShoulder, b.LShoulder, t),
        RShoulder = Mathf.Lerp(a.RShoulder, b.RShoulder, t),
        LShoulderOut = Mathf.Lerp(a.LShoulderOut, b.LShoulderOut, t),
        RShoulderOut = Mathf.Lerp(a.RShoulderOut, b.RShoulderOut, t),
        LElbow = Mathf.Lerp(a.LElbow, b.LElbow, t),
        RElbow = Mathf.Lerp(a.RElbow, b.RElbow, t),
        LHip = Mathf.Lerp(a.LHip, b.LHip, t),
        RHip = Mathf.Lerp(a.RHip, b.RHip, t),
        LKnee = Mathf.Lerp(a.LKnee, b.LKnee, t),
        RKnee = Mathf.Lerp(a.RKnee, b.RKnee, t),
    };

    /// <summary>This pose's legs and torso with the arms of <paramref name="arms"/>.</summary>
    public readonly Pose WithArms(in Pose arms) => this with
    {
        LShoulder = arms.LShoulder, RShoulder = arms.RShoulder,
        LShoulderOut = arms.LShoulderOut, RShoulderOut = arms.RShoulderOut,
        LElbow = arms.LElbow, RElbow = arms.RElbow,
    };

    public static readonly Pose Stand = new()
    {
        HipsY = 0.96f, LShoulderOut = 6, RShoulderOut = 6, LElbow = 10, RElbow = 10,
    };

    /// <summary>Right knee on the ground, hands forward (gunner at the sight, ammo bearer).</summary>
    public static readonly Pose Kneel = new()
    {
        HipsY = 0.52f, Torso = -12, Head = 5,
        LShoulder = 40, RShoulder = 45, LShoulderOut = 8, RShoulderOut = 8, LElbow = 55, RElbow = 50,
        LHip = 85, LKnee = -85, RHip = 10, RKnee = -100,
    };

    /// <summary>Squat with hands over the ears: what everyone does when the gun goes off.</summary>
    public static readonly Pose Cover = new()
    {
        HipsY = 0.44f, Torso = -38, Head = -20,
        LShoulder = 150, RShoulder = 150, LShoulderOut = 28, RShoulderOut = 28, LElbow = 125, RElbow = 125,
        LHip = 100, RHip = 95, LKnee = -125, RKnee = -120,
    };

    /// <summary>Bent over the ammo boxes or the material pile.</summary>
    public static readonly Pose PickUp = new()
    {
        HipsY = 0.86f, Torso = -65, Head = -10,
        LShoulder = 35, RShoulder = 35, LShoulderOut = 10, RShoulderOut = 10, LElbow = 5, RElbow = 5,
        LHip = 30, RHip = 22, LKnee = -40, RKnee = -35,
    };

    /// <summary>Round lifted over the head, ready to drop it into the tube.</summary>
    public static readonly Pose LoadUp = new()
    {
        HipsY = 0.96f, Torso = 6, Head = 18,
        LShoulder = 160, RShoulder = 160, LShoulderOut = 10, RShoulderOut = 10, LElbow = 15, RElbow = 15,
        LHip = 8, RHip = -6,
    };

    /// <summary>Shell, bricks or a box held in front of the chest.</summary>
    public static readonly Pose HoldChest = new()
    {
        HipsY = 0.96f, Torso = -4,
        LShoulder = 45, RShoulder = 45, LShoulderOut = 12, RShoulderOut = 12, LElbow = 80, RElbow = 80,
    };

    /// <summary>Standing guard: right hand on the rifle sling.</summary>
    public static readonly Pose Guard = new()
    {
        HipsY = 0.96f, LShoulderOut = 6, LElbow = 10, RShoulder = 15, RShoulderOut = 4, RElbow = 95,
    };

    /// <summary>Hands on the hips: a builder with nothing to do.</summary>
    public static readonly Pose HandsOnHips = new()
    {
        HipsY = 0.96f, Head = 4,
        LShoulder = -12, RShoulder = -12, LShoulderOut = 42, RShoulderOut = 42, LElbow = 105, RElbow = 105, LHip = 4, RHip = -4,
    };

    /// <summary>Walk cycle with swinging arms; <paramref name="phase"/> in radians.</summary>
    public static Pose Walk(float phase)
    {
        float s = Mathf.Sin(phase);
        return new Pose
        {
            HipsY = 0.96f - 0.025f * Mathf.Abs(Mathf.Cos(phase)),
            Torso = -3,
            LShoulder = -20 * s, LShoulderOut = 6, LElbow = 15 + 10 * Mathf.Max(0, -s),
            RShoulder = 20 * s, RShoulderOut = 6, RElbow = 15 + 10 * Mathf.Max(0, s),
            LHip = 24 * s, RHip = -24 * s,
            LKnee = -40 * Mathf.Max(0, Mathf.Sin(phase + 1.4f)),
            RKnee = -40 * Mathf.Max(0, Mathf.Sin(phase + 1.4f + Mathf.Pi)),
        };
    }

    /// <summary>Walking guard with a slung rifle.</summary>
    public static Pose Patrol(float phase) => Walk(phase) with { RShoulder = 15, RShoulderOut = 4, RElbow = 95 };

    /// <summary>Hammer blows: standing, right arm swings, left hand steadies the work.</summary>
    public static Pose Hammer(float phase, bool kneel)
    {
        // Slow lift, fast strike
        float c = phase % Mathf.Tau / Mathf.Tau;
        float lift = c < 0.7f ? c / 0.7f : 1 - (c - 0.7f) / 0.3f;
        lift = Mathf.SmoothStep(0, 1, lift);
        var legs = kneel ? Kneel : Stand with { Torso = -14, Head = -6, LHip = 10, RHip = -8, LKnee = -6 };
        return legs with
        {
            Torso = legs.Torso - 4 * lift,
            LShoulder = 55, LShoulderOut = 4, LElbow = 50,
            RShoulder = 50 + 85 * lift, RShoulderOut = 8, RElbow = 30 + 70 * lift,
        };
    }
}

public enum Outfit { Gunner, Sentry, Builder }

/// <summary>
/// A low-poly person made of jointed parts: soldiers of the gun crew, sentries and builders.
/// Feet at the origin, faces −Z. Part meshes are shared between figures of the same outfit and team.
/// </summary>
public partial class Soldier : Node3D
{
    private Node3D _hips = null!, _torso = null!, _head = null!;
    private Node3D _lShoulder = null!, _rShoulder = null!, _lElbow = null!, _rElbow = null!;
    private Node3D _lHip = null!, _rHip = null!, _lKnee = null!, _rKnee = null!;
    private Node3D? _round, _hammer, _bricks, _plank;
    private Pose _current = Pose.Stand;
    private float _breath;

    public Outfit Outfit { get; private set; }
    public Pose Target = Pose.Stand;
    /// <summary>How fast the pose follows <see cref="Target"/>, 1/s.</summary>
    public float Speed = 7f;

    private static readonly Dictionary<(Outfit, Color), Dictionary<string, ArrayMesh>> Parts = new();

    public bool HoldingRound { get => _round?.Visible ?? false; set { if (_round != null) _round.Visible = value; } }
    public bool HoldingHammer { get => _hammer?.Visible ?? false; set { if (_hammer != null) _hammer.Visible = value; } }
    public bool CarryingBricks { get => _bricks?.Visible ?? false; set { if (_bricks != null) _bricks.Visible = value; } }
    public bool CarryingPlank { get => _plank?.Visible ?? false; set { if (_plank != null) _plank.Visible = value; } }

    public static Soldier Create(Color team, Outfit outfit, float breathSeed = 0)
    {
        var p = MeshesFor(outfit, team);
        var s = new Soldier { Name = outfit.ToString(), Outfit = outfit, _breath = breathSeed };
        MeshInstance3D M(string key) => new() { Mesh = p[key] };

        s._hips = new Node3D { Name = "Hips", Position = new Vector3(0, Pose.Stand.HipsY, 0) };
        s.AddChild(s._hips);
        s._hips.AddChild(M("pelvis"));

        s._torso = new Node3D { Name = "Torso" };
        s._hips.AddChild(s._torso);
        s._torso.AddChild(M("torso"));

        s._head = new Node3D { Name = "Head", Position = new Vector3(0, 0.58f, 0) };
        s._torso.AddChild(s._head);
        s._head.AddChild(M("head"));

        (s._lShoulder, s._lElbow) = Arm(s._torso, -1, M("upper_arm_l"), M("forearm_l"));
        (s._rShoulder, s._rElbow) = Arm(s._torso, 1, M("upper_arm_r"), M("forearm_r"));
        (s._lHip, s._lKnee) = Leg(s._hips, -1, M("thigh_l"), M("shin"));
        (s._rHip, s._rKnee) = Leg(s._hips, 1, M("thigh_r"), M("shin"));

        Node3D Prop(string key, Node3D parent, Vector3 at)
        {
            var m = M(key);
            m.Position = at;
            m.Visible = false;
            parent.AddChild(m);
            return m;
        }
        switch (outfit)
        {
            case Outfit.Gunner:
                s._round = Prop("round", s._rElbow, new Vector3(0.1f, -0.33f, -0.05f));
                break;
            case Outfit.Sentry:
                s._torso.AddChild(M("rifle"));
                break;
            case Outfit.Builder:
                s._hammer = Prop("hammer", s._rElbow, new Vector3(0, -0.31f, 0));
                s._bricks = Prop("bricks", s._torso, new Vector3(0, 0.27f, -0.3f));
                s._plank = Prop("plank", s._torso, new Vector3(0.17f, 0.6f, 0.0f));
                break;
        }
        s.Apply(s._current);
        return s;
    }

    private static (Node3D shoulder, Node3D elbow) Arm(Node3D torso, int side, Node3D upper, Node3D fore)
    {
        var shoulder = new Node3D { Position = new Vector3(side * 0.235f, 0.49f, 0) };
        torso.AddChild(shoulder);
        shoulder.AddChild(upper);
        var elbow = new Node3D { Position = new Vector3(0, -0.29f, 0) };
        shoulder.AddChild(elbow);
        elbow.AddChild(fore);
        return (shoulder, elbow);
    }

    private static (Node3D hip, Node3D knee) Leg(Node3D hips, int side, Node3D thigh, Node3D shin)
    {
        var hip = new Node3D { Position = new Vector3(side * 0.095f, -0.02f, 0) };
        hips.AddChild(hip);
        hip.AddChild(thigh);
        var knee = new Node3D { Position = new Vector3(0, -0.44f, 0) };
        hip.AddChild(knee);
        knee.AddChild(shin);
        return (hip, knee);
    }

    /// <summary>Turns the figure to face a point on the same level (parent space).</summary>
    public void Face(Vector3 point)
    {
        var d = point - Position;
        if (d.X * d.X + d.Z * d.Z > 1e-4f) Rotation = new Vector3(0, Mathf.Atan2(-d.X, -d.Z), 0);
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        float dt = (float)delta;
        _breath += dt;
        _current = Pose.Lerp(_current, Target, 1 - Mathf.Exp(-Speed * dt));
        Apply(_current);
    }

    /// <summary>Sets the pose immediately (walk cycles drive this every frame).</summary>
    public void Snap(in Pose p)
    {
        _current = p;
        Target = p;
        Apply(p);
    }

    private void Apply(in Pose p)
    {
        float breathe = Mathf.Sin(_breath * 1.7f) * 1.2f;
        _hips.Position = new Vector3(0, p.HipsY, 0);
        _torso.RotationDegrees = new Vector3(p.Torso + breathe, 0, 0);
        _head.RotationDegrees = new Vector3(p.Head - breathe, 0, 0);
        _lShoulder.RotationDegrees = new Vector3(p.LShoulder, 0, -p.LShoulderOut);
        _rShoulder.RotationDegrees = new Vector3(p.RShoulder, 0, p.RShoulderOut);
        _lElbow.RotationDegrees = new Vector3(p.LElbow, 0, 0);
        _rElbow.RotationDegrees = new Vector3(p.RElbow, 0, 0);
        _lHip.RotationDegrees = new Vector3(p.LHip, 0, 0);
        _rHip.RotationDegrees = new Vector3(p.RHip, 0, 0);
        _lKnee.RotationDegrees = new Vector3(p.LKnee, 0, 0);
        _rKnee.RotationDegrees = new Vector3(p.RKnee, 0, 0);
    }

    // ─────────────────────────── Meshes ───────────────────────────

    private static Vector4 R(float y, float rx, float rz, float dz = 0) => new(y, rx, rz, dz);
    private const int Seg = 14;

    private static Dictionary<string, ArrayMesh> MeshesFor(Outfit outfit, Color team)
    {
        if (Parts.TryGetValue((outfit, team), out var cached)) return cached;
        var mats = Materials.WithCloth(team);
        var d = new Dictionary<string, ArrayMesh>();
        bool builder = outfit == Outfit.Builder;
        string cloth = builder ? "workwear" : "uniform";
        string glove = builder ? "leather" : "glove";

        // Pelvis: trousers, belt, pouches
        var b = new MeshBuilder();
        b.Loft(cloth, Vector3.Zero, new[] { R(-0.13f, 0.15f, 0.1f), R(-0.04f, 0.165f, 0.11f), R(0.06f, 0.16f, 0.11f), R(0.13f, 0.155f, 0.105f) }, Seg);
        if (builder)
        {
            // Tool belt: leather, hammer loop, tape measure, nail pouches
            b.Loft("leather", Vector3.Zero, new[] { R(0.03f, 0.172f, 0.122f), R(0.1f, 0.172f, 0.122f) }, Seg);
            b.Box("leather", new Vector3(-0.16f, -0.02f, -0.06f), new Vector3(0.06f, 0.16f, 0.12f));
            b.Box("leather", new Vector3(0.16f, -0.02f, -0.06f), new Vector3(0.06f, 0.14f, 0.12f));
            b.Box("hardhat", new Vector3(0.12f, 0.03f, 0.1f), new Vector3(0.04f, 0.07f, 0.07f));
            b.Torus("metal_dark", new Vector3(-0.15f, 0.04f, 0.09f), 0.03f, 0.008f, 10, 4);
        }
        else
        {
            b.Loft("gear", Vector3.Zero, new[] { R(0.05f, 0.172f, 0.122f), R(0.11f, 0.172f, 0.122f) }, Seg);
            b.Box("metal", new Vector3(0, 0.08f, -0.124f), new Vector3(0.05f, 0.04f, 0.012f));
            b.Box("gear2", new Vector3(0.14f, 0.03f, -0.1f), new Vector3(0.07f, 0.1f, 0.05f));
            b.Box("gear2", new Vector3(-0.14f, 0.03f, -0.1f), new Vector3(0.07f, 0.1f, 0.05f));
            b.Cylinder("gear2", new Vector3(0.12f, -0.06f, 0.1f), 0.04f, 0.04f, 0.14f, 10, capBottom: true); // canteen
            b.Box("gear2", new Vector3(-0.1f, 0.0f, 0.12f), new Vector3(0.1f, 0.12f, 0.05f)); // dump pouch
        }
        d["pelvis"] = b.Build(mats);

        // Torso
        b = new MeshBuilder();
        b.Loft(cloth, Vector3.Zero, new[]
        {
            R(0.0f, 0.155f, 0.105f), R(0.12f, 0.165f, 0.115f), R(0.28f, 0.19f, 0.125f), R(0.42f, 0.205f, 0.13f),
            R(0.5f, 0.2f, 0.12f), R(0.55f, 0.15f, 0.1f), R(0.58f, 0.07f, 0.065f),
        }, Seg);
        b.Cylinder("skin", new Vector3(0, 0.55f, 0), 0.05f, 0.046f, 0.07f, 10);
        if (builder)
        {
            // Hi-vis vest with reflective stripes
            b.Loft("hivis", Vector3.Zero, new[] { R(0.1f, 0.172f, 0.123f), R(0.28f, 0.197f, 0.133f), R(0.42f, 0.212f, 0.137f), R(0.49f, 0.205f, 0.127f) }, Seg, capTop: false, capBottom: false);
            foreach (float y in new[] { 0.17f, 0.33f })
                b.Loft("reflect", Vector3.Zero, new[] { R(y, 0.188f, 0.132f), R(y + 0.035f, 0.193f, 0.134f) }, Seg, false, false);
            foreach (int side in new[] { -1, 1 })
                b.Box("hivis", new Vector3(side * 0.12f, 0.51f, 0), new Vector3(0.08f, 0.025f, 0.25f));
            b.Box(cloth, new Vector3(0, 0.56f, 0.02f), new Vector3(0.22f, 0.06f, 0.16f)); // collar
            b.Box("dark", new Vector3(0.09f, 0.4f, -0.135f), new Vector3(0.07f, 0.07f, 0.01f)); // chest pocket
            b.Tube("metal", new Vector3(0.11f, 0.42f, -0.14f), new Vector3(0.11f, 0.48f, -0.14f), 0.006f, 0.006f, 5); // pencil
        }
        else
        {
            // Plate carrier: front and back plates, cummerbund, straps, magazine pouches
            b.Box("gear", new Vector3(0, 0.33f, -0.125f), new Vector3(0.34f, 0.34f, 0.05f));
            b.Box("gear", new Vector3(0, 0.34f, 0.12f), new Vector3(0.34f, 0.36f, 0.05f));
            b.Loft("gear", Vector3.Zero, new[] { R(0.16f, 0.205f, 0.14f), R(0.3f, 0.21f, 0.145f) }, Seg, false, false);
            foreach (int side in new[] { -1, 1 })
                b.Box("gear", new Vector3(side * 0.11f, 0.52f, 0), new Vector3(0.065f, 0.03f, 0.27f));
            for (int k = -1; k <= 1; k++)
            {
                b.Box("gear2", new Vector3(k * 0.1f, 0.22f, -0.165f), new Vector3(0.08f, 0.12f, 0.04f));
                b.Box("gear", new Vector3(k * 0.1f, 0.285f, -0.168f), new Vector3(0.085f, 0.02f, 0.046f));
            }
            b.Box("gear2", new Vector3(0, 0.42f, -0.16f), new Vector3(0.2f, 0.08f, 0.03f)); // admin pouch
            b.Box("cloth", new Vector3(-0.08f, 0.43f, -0.176f), new Vector3(0.06f, 0.04f, 0.004f)); // team patch
            b.Box("gear2", new Vector3(0, 0.34f, 0.16f), new Vector3(0.26f, 0.3f, 0.06f)); // hydration pack
            b.Box("gear2", new Vector3(-0.2f, 0.32f, -0.02f), new Vector3(0.05f, 0.14f, 0.07f)); // radio
            b.Tube("metal_dark", new Vector3(-0.2f, 0.39f, -0.02f), new Vector3(-0.21f, 0.75f, 0.02f), 0.005f, 0.003f, 4); // antenna
            b.Loft(cloth, Vector3.Zero, new[] { R(0.53f, 0.1f, 0.085f), R(0.585f, 0.085f, 0.075f) }, Seg, false, false); // collar
        }
        d["torso"] = b.Build(mats);

        d["head"] = BuildHead(outfit, mats);

        for (int side = -1; side <= 1; side += 2)
        {
            string sfx = side < 0 ? "_l" : "_r";
            b = new MeshBuilder();
            b.Sphere(cloth, new Vector3(0, -0.01f, 0), new Vector3(0.075f, 0.075f, 0.072f), 6, 10);
            b.Loft(cloth, Vector3.Zero, new[] { R(-0.3f, 0.047f, 0.047f), R(-0.2f, 0.054f, 0.052f), R(-0.08f, 0.066f, 0.062f), R(0.0f, 0.072f, 0.068f) }, Seg, false, true);
            if (side < 0) b.Loft("cloth", Vector3.Zero, new[] { R(-0.17f, 0.062f, 0.06f), R(-0.12f, 0.066f, 0.063f) }, Seg, false, false); // armband
            if (builder && side > 0) b.Loft("reflect", Vector3.Zero, new[] { R(-0.2f, 0.057f, 0.055f), R(-0.17f, 0.06f, 0.058f) }, Seg, false, false);
            if (!builder) b.Box("cloth", new Vector3(side * 0.068f, -0.08f, 0), new Vector3(0.008f, 0.06f, 0.05f)); // shoulder flag
            d["upper_arm" + sfx] = b.Build(mats);

            b = new MeshBuilder();
            b.Loft(cloth, Vector3.Zero, new[] { R(-0.24f, 0.042f, 0.038f), R(-0.15f, 0.048f, 0.044f), R(-0.03f, 0.05f, 0.048f), R(0.02f, 0.048f, 0.046f) }, Seg);
            b.Loft(builder ? "leather" : "gear", Vector3.Zero, new[] { R(-0.25f, 0.045f, 0.041f), R(-0.22f, 0.046f, 0.042f) }, Seg, false, false); // cuff / glove top
            // Gloved hand: palm, curled fingers, thumb towards the body
            b.Box(glove, new Vector3(0, -0.29f, -0.005f), new Vector3(0.035f, 0.085f, 0.07f));
            b.Box(glove, new Vector3(0, -0.345f, -0.012f), new Vector3(0.032f, 0.04f, 0.064f));
            b.Tube(glove, new Vector3(-side * 0.015f, -0.27f, -0.03f), new Vector3(-side * 0.025f, -0.31f, -0.055f), 0.012f, 0.01f, 6);
            if (builder) b.Box("hivis", new Vector3(0, -0.245f, 0), new Vector3(0.09f, 0.012f, 0.085f)); // glove cuff
            d["forearm" + sfx] = b.Build(mats);

            b = new MeshBuilder();
            b.Loft(cloth, Vector3.Zero, new[] { R(-0.45f, 0.066f, 0.066f), R(-0.3f, 0.078f, 0.078f), R(-0.12f, 0.088f, 0.09f), R(0.0f, 0.09f, 0.095f), R(0.04f, 0.075f, 0.08f) }, Seg);
            b.Box(builder ? "leather" : "gear2", new Vector3(side * 0.088f, -0.22f, -0.005f), new Vector3(0.04f, 0.13f, 0.12f)); // cargo pocket
            b.Box(cloth, new Vector3(side * 0.09f, -0.15f, -0.005f), new Vector3(0.045f, 0.02f, 0.125f)); // pocket flap
            if (builder && side > 0) b.Tube("metal", new Vector3(0.09f, -0.2f, 0.03f), new Vector3(0.09f, -0.05f, 0.03f), 0.012f, 0.008f, 5); // folding rule
            d["thigh" + sfx] = b.Build(mats);
        }

        // Shin, knee pad, boot with sole, toe and laces
        b = new MeshBuilder();
        b.Loft(cloth, Vector3.Zero, new[] { R(-0.33f, 0.05f, 0.05f), R(-0.2f, 0.058f, 0.063f), R(-0.05f, 0.064f, 0.068f), R(0.02f, 0.066f, 0.068f) }, Seg);
        b.Sphere(builder ? "gear" : "gear2", new Vector3(0, -0.02f, -0.06f), new Vector3(0.058f, 0.07f, 0.03f), 5, 8);
        string boot = builder ? "leather" : "boot";
        b.Loft(boot, Vector3.Zero, new[]
        {
            R(-0.5f, 0.058f, 0.124f, -0.045f), R(-0.465f, 0.062f, 0.13f, -0.045f), R(-0.43f, 0.06f, 0.11f, -0.03f),
            R(-0.38f, 0.056f, 0.07f, -0.005f), R(-0.3f, 0.058f, 0.06f),
        }, Seg);
        b.Loft("rubber", Vector3.Zero, new[] { R(-0.51f, 0.062f, 0.132f, -0.045f), R(-0.49f, 0.063f, 0.133f, -0.045f) }, Seg);
        if (builder) b.Sphere("metal_tan", new Vector3(0, -0.47f, -0.15f), new Vector3(0.05f, 0.035f, 0.035f), 4, 8); // steel toe cap
        for (int k = 0; k < 4; k++)
            b.Box("dark", new Vector3(0, -0.36f - k * 0.025f, -0.063f - k * 0.012f), new Vector3(0.05f, 0.006f, 0.008f));
        d["shin"] = b.Build(mats);

        BuildProps(outfit, mats, d);
        Parts[(outfit, team)] = d;
        return d;
    }

    private static ArrayMesh BuildHead(Outfit outfit, IReadOnlyDictionary<string, Material> mats)
    {
        var b = new MeshBuilder();
        // Skull and face
        b.Loft("skin", Vector3.Zero, new[]
        {
            R(0.03f, 0.048f, 0.055f, -0.008f), R(0.07f, 0.075f, 0.085f, -0.006f), R(0.12f, 0.09f, 0.103f),
            R(0.17f, 0.094f, 0.104f, 0.004f), R(0.22f, 0.08f, 0.09f, 0.008f), R(0.25f, 0.05f, 0.055f, 0.01f), R(0.262f, 0, 0, 0.01f),
        }, Seg);
        b.Box("skin", new Vector3(0, 0.07f, -0.07f), new Vector3(0.07f, 0.045f, 0.035f)); // chin
        b.Box("skin", new Vector3(0, 0.135f, -0.105f), new Vector3(0.022f, 0.045f, 0.03f)); // nose
        b.Box("skin", new Vector3(0, 0.112f, -0.11f), new Vector3(0.03f, 0.012f, 0.02f)); // nostrils
        foreach (int side in new[] { -1, 1 })
        {
            b.Sphere("dark", new Vector3(side * 0.033f, 0.155f, -0.093f), new Vector3(0.013f, 0.009f, 0.008f), 3, 6); // eye
            b.Box("hair", new Vector3(side * 0.034f, 0.173f, -0.099f), new Vector3(0.032f, 0.008f, 0.012f)); // brow
            b.Sphere("skin", new Vector3(side * 0.094f, 0.14f, 0.005f), new Vector3(0.012f, 0.026f, 0.018f), 3, 6); // ear
        }
        b.Box("hair", new Vector3(0, 0.09f, -0.095f), new Vector3(0.05f, 0.008f, 0.01f)); // mouth shadow
        b.Sphere("hair", new Vector3(0, 0.168f, 0.026f), new Vector3(0.098f, 0.088f, 0.1f), 6, 12); // short haircut, shows at the back

        if (outfit == Outfit.Builder)
        {
            // Hard hat: dome, ridge, peak and harness band
            b.Loft("hardhat", Vector3.Zero, new[]
            {
                R(0.165f, 0.118f, 0.128f), R(0.2f, 0.118f, 0.128f), R(0.24f, 0.104f, 0.115f), R(0.275f, 0.07f, 0.078f), R(0.295f, 0.025f, 0.028f), R(0.298f, 0, 0),
            }, Seg, capBottom: false);
            b.Loft("hardhat", Vector3.Zero, new[] { R(0.158f, 0.13f, 0.142f, -0.012f), R(0.168f, 0.13f, 0.142f, -0.012f) }, Seg);
            b.Box("hardhat", new Vector3(0, 0.285f, 0), new Vector3(0.03f, 0.035f, 0.21f));
            b.Box("hardhat", new Vector3(0, 0.168f, -0.15f), new Vector3(0.16f, 0.012f, 0.05f)); // peak
            b.Loft("cloth", Vector3.Zero, new[] { R(0.172f, 0.12f, 0.13f), R(0.185f, 0.121f, 0.131f) }, Seg, false, false); // team stripe
            b.Box("hair", new Vector3(0, 0.103f, -0.108f), new Vector3(0.05f, 0.012f, 0.012f)); // moustache
        }
        else
        {
            // Combat helmet with cover, team band, goggles and chin strap
            b.Loft("helmet", Vector3.Zero, new[]
            {
                R(0.168f, 0.122f, 0.132f, 0.005f), R(0.2f, 0.12f, 0.13f), R(0.24f, 0.103f, 0.112f),
                R(0.272f, 0.068f, 0.074f), R(0.292f, 0.025f, 0.028f), R(0.295f, 0, 0),
            }, Seg, capBottom: false);
            b.Loft("cloth", Vector3.Zero, new[] { R(0.185f, 0.123f, 0.133f), R(0.2f, 0.122f, 0.132f) }, Seg, false, false);
            b.Loft("gear", Vector3.Zero, new[] { R(0.215f, 0.116f, 0.126f), R(0.232f, 0.111f, 0.12f) }, Seg, false, false); // goggle strap
            foreach (int side in new[] { -1, 1 })
            {
                var c = new Vector3(side * 0.04f, 0.225f, -0.118f);
                b.Tube("metal_dark", c, c + new Vector3(0, 0.004f, -0.02f), 0.024f, 0.022f, 10);
                b.Disk("steel", c + new Vector3(0, 0.004f, -0.0205f), 0.019f, 10, true);
                b.Tube("gear", new Vector3(side * 0.112f, 0.15f, 0.01f), new Vector3(side * 0.05f, 0.05f, -0.06f), 0.006f, 0.006f, 4); // chin strap
            }
            b.Box("metal_dark", new Vector3(0, 0.255f, -0.1f), new Vector3(0.05f, 0.03f, 0.02f)); // NVG mount
            b.Box("gear2", new Vector3(0, 0.22f, 0.12f), new Vector3(0.06f, 0.05f, 0.03f)); // counterweight
        }
        return b.Build(mats);
    }

    private static void BuildProps(Outfit outfit, IReadOnlyDictionary<string, Material> mats, Dictionary<string, ArrayMesh> d)
    {
        var b = new MeshBuilder();
        switch (outfit)
        {
            case Outfit.Gunner:
                // Mortar round held in the right hand
                b.Tube("metal_tan", new Vector3(0, 0, 0.12f), new Vector3(0, 0, -0.2f), 0.045f, 0.045f, 12);
                b.Tube("brass", new Vector3(0, 0, -0.2f), new Vector3(0, 0, -0.32f), 0.045f, 0.012f, 12);
                b.Tube("metal_dark", new Vector3(0, 0, 0.12f), new Vector3(0, 0, 0.26f), 0.025f, 0.025f, 8);
                // Tail fins
                b.Box("metal_dark", new Vector3(0, 0, 0.22f), new Vector3(0.1f, 0.006f, 0.08f));
                b.Box("metal_dark", new Vector3(0, 0, 0.22f), new Vector3(0.006f, 0.1f, 0.08f));
                d["round"] = b.Build(mats);
                break;
            case Outfit.Sentry:
            {
                // Rifle slung diagonally across the back: stock, receiver, magazine, barrel, sling
                var from = new Vector3(-0.2f, 0.06f, 0.2f);
                var to = new Vector3(0.22f, 0.8f, 0.2f);
                var dir = (to - from).Normalized();
                var side = dir.Cross(Vector3.Back).Normalized();
                b.Tube("wood_dark", from, from.Lerp(to, 0.28f), 0.032f, 0.022f, 8);
                b.Tube("metal_dark", from.Lerp(to, 0.28f), from.Lerp(to, 0.55f), 0.03f, 0.028f, 8);
                b.Tube("metal_dark", from.Lerp(to, 0.38f), from.Lerp(to, 0.38f) + side * 0.12f, 0.018f, 0.016f, 6); // magazine
                b.Tube("wood_dark", from.Lerp(to, 0.55f), from.Lerp(to, 0.75f), 0.025f, 0.022f, 8); // handguard
                b.Tube("metal_dark", from.Lerp(to, 0.55f), to, 0.011f, 0.011f, 6);
                b.Box("metal_dark", from.Lerp(to, 0.42f) - side * 0.03f, new Vector3(0.025f, 0.025f, 0.025f)); // sight
                b.Tube("gear", new Vector3(-0.17f, 0.55f, -0.12f), new Vector3(0.17f, 0.12f, -0.13f), 0.008f, 0.008f, 4); // sling across the chest
                d["rifle"] = b.Build(mats);
                break;
            }
            case Outfit.Builder:
                // Claw hammer, grip in the hand, head forward
                b.Tube("wood", new Vector3(0, 0, 0.05f), new Vector3(0, 0, -0.3f), 0.016f, 0.014f, 8);
                b.Box("rubber", new Vector3(0, 0, 0.0f), new Vector3(0.036f, 0.036f, 0.1f));
                b.Box("steel", new Vector3(0, 0.02f, -0.31f), new Vector3(0.035f, 0.12f, 0.035f));
                b.Tube("steel", new Vector3(0, -0.04f, -0.31f), new Vector3(0, -0.08f, -0.28f), 0.012f, 0.006f, 5);
                d["hammer"] = b.Build(mats);

                b = new MeshBuilder();
                for (int k = 0; k < 3; k++)
                    b.Box("brick", new Vector3(0, k * 0.075f, 0), new Vector3(0.24f, 0.07f, 0.12f));
                d["bricks"] = b.Build(mats);

                b = new MeshBuilder();
                b.Box("wood", new Vector3(0, 0, 0), new Vector3(0.18f, 0.04f, 2.4f));
                d["plank"] = b.Build(mats);
                break;
        }
    }
}
