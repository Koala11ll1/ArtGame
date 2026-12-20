using System.Collections.Generic;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>Joint angles of a <see cref="Soldier"/>, degrees. Positive limb angles swing forward (−Z).</summary>
public struct Pose
{
    public float HipsY, Torso, Head;
    public float LShoulder, RShoulder, LShoulderOut, RShoulderOut, LElbow, RElbow;
    public float LHip, RHip, LKnee, RKnee;
    /// <summary>Chest turned left of the hips (the head stays), head turned further, hips shifted right (metres).</summary>
    public float Twist, Look, Sway;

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
        Twist = Mathf.Lerp(a.Twist, b.Twist, t),
        Look = Mathf.Lerp(a.Look, b.Look, t),
        Sway = Mathf.Lerp(a.Sway, b.Sway, t),
    };

    /// <summary>This pose's legs and torso with the arms of <paramref name="arms"/>.</summary>
    public readonly Pose WithArms(in Pose arms) => this with
    {
        LShoulder = arms.LShoulder, RShoulder = arms.RShoulder,
        LShoulderOut = arms.LShoulderOut, RShoulderOut = arms.RShoulderOut,
        LElbow = arms.LElbow, RElbow = arms.RElbow,
    };

    /// <summary>
    /// This pose with the hands put on the given points (figure space, feet at the origin); a point out of reach
    /// is reached for. Two-bone arms: shoulder, elbow, middle of the palm.
    /// </summary>
    public readonly Pose Reach(Vector3 left, Vector3 right)
    {
        var l = Arm(left, -1);
        var r = Arm(right, 1);
        return this with { LShoulder = l.X, LShoulderOut = -l.Y, LElbow = l.Z, RShoulder = r.X, RShoulderOut = r.Y, RElbow = r.Z };
    }

    /// <summary>Shoulder swing, shoulder spread and elbow bend in degrees.</summary>
    private readonly Vector3 Arm(Vector3 hand, int side)
    {
        const float upper = 0.29f, fore = 0.32f;
        var t = new Basis(Vector3.Right, -Mathf.DegToRad(Torso)) * (hand - new Vector3(0, HipsY, 0)) - new Vector3(side * 0.235f, 0.49f, 0);
        float d = Mathf.Clamp(t.Length(), 0.15f, upper + fore - 0.01f);
        t = t.Normalized() * d;
        float bend = Mathf.Acos(Mathf.Clamp((d * d - upper * upper - fore * fore) / (2 * upper * fore), -1, 1));
        float down = upper + fore * Mathf.Cos(bend);
        float spread = Mathf.Asin(Mathf.Clamp(t.X / Mathf.Max(down, 0.01f), -0.9f, 0.9f));
        float swing = Mathf.Atan2(t.Z, t.Y) - Mathf.Atan2(-fore * Mathf.Sin(bend), -down * Mathf.Cos(spread));
        return new Vector3(Mathf.RadToDeg(Mathf.Wrap(swing, -Mathf.Pi / 2, Mathf.Pi * 1.5f)), Mathf.RadToDeg(spread), Mathf.RadToDeg(bend));
    }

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

    /// <summary>Squatting to the ammo boxes or the material pile: the legs lift, not the back.</summary>
    public static readonly Pose PickUp = new()
    {
        HipsY = 0.64f, Torso = -40, Head = -6,
        LShoulder = 40, RShoulder = 40, LShoulderOut = 10, RShoulderOut = 10, LElbow = 8, RElbow = 8,
        LHip = 72, RHip = 58, LKnee = -100, RKnee = -90,
    };

    /// <summary>Bent over a low breech.</summary>
    public static readonly Pose Stoop = new()
    {
        HipsY = 0.86f, Torso = -42, Head = -6,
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

    /// <summary>
    /// Walk cycle; <paramref name="phase"/> in radians. The leg bends as it swings through and gives a little as it
    /// takes the weight, the hips ride highest over a straight leg and shift onto it, the chest turns against them.
    /// </summary>
    public static Pose Walk(float phase)
    {
        float s = Mathf.Sin(phase), c = Mathf.Cos(phase); // c > 0: the left leg swings forward
        float Knee(float lead, float leg) => -4 - 56 * Mathf.Pow(Mathf.Max(0, lead), 2) - 14 * Mathf.Max(0, -lead) * Mathf.Max(0, leg);
        return new Pose
        {
            HipsY = 0.955f - 0.04f * s * s,
            Sway = 0.022f * c, Twist = 7 * s,
            Torso = -4 - 2 * s * s,
            LShoulder = -22 * s, LShoulderOut = 6, LElbow = 16 + 22 * Mathf.Max(0, -s),
            RShoulder = 22 * s, RShoulderOut = 6, RElbow = 16 + 22 * Mathf.Max(0, s),
            LHip = 4 + 25 * s, RHip = 4 - 25 * s,
            LKnee = Knee(c, s), RKnee = Knee(-c, -s),
        };
    }

    /// <summary>Running: leaning into it, elbows bent, heels coming high.</summary>
    public static Pose Run(float phase)
    {
        float s = Mathf.Sin(phase), c = Mathf.Cos(phase);
        float Knee(float lead) => -22 - 82 * Mathf.Pow(Mathf.Max(0, lead), 2);
        return new Pose
        {
            HipsY = 0.9f + 0.06f * s * s,
            Sway = 0.012f * c, Twist = 11 * s,
            Torso = -16, Head = 8,
            LShoulder = -42 * s + 8, LShoulderOut = 8, LElbow = 88,
            RShoulder = 42 * s + 8, RShoulderOut = 8, RElbow = 88,
            LHip = 14 + 38 * s, RHip = 14 - 38 * s,
            LKnee = Knee(c), RKnee = Knee(-c),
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
            Torso = legs.Torso - 4 * lift, Twist = 5 - 14 * lift, // the hammer shoulder winds back
            LShoulder = 55, LShoulderOut = 4, LElbow = 50,
            RShoulder = 50 + 85 * lift, RShoulderOut = 8, RElbow = 30 + 70 * lift,
        };
    }
}

public enum Outfit { Gunner, Sentry, Builder }

/// <summary>
/// A person: soldiers of the gun crew, sentries and builders. Uses the rigged figure (SoldierRig.cs), else jointed parts.
/// Feet at the origin, faces −Z. Part meshes are shared between figures of the same outfit and team.
/// </summary>
public partial class Soldier : Node3D
{
    private Node3D _hips = null!, _torso = null!, _head = null!;
    private Node3D _lShoulder = null!, _rShoulder = null!, _lElbow = null!, _rElbow = null!;
    private Node3D _lHip = null!, _rHip = null!, _lKnee = null!, _rKnee = null!;
    private Node3D? _round, _hammer, _bricks, _plank;
    private Pose _current = Pose.Stand, _lead = Pose.Stand;
    private float _breath;

    public Outfit Outfit { get; private set; }
    public Pose Target = Pose.Stand;
    /// <summary>How fast the pose follows <see cref="Target"/>, 1/s.</summary>
    public float Speed = 7f;

    private static readonly Dictionary<string, ArrayMesh> Parts = new();

    /// <summary>Skin, hair, headgear and kit of this figure.</summary>
    public FigureLook Look { get; private set; }

    public bool HoldingRound { get => _round?.Visible ?? false; set { if (_round != null) _round.Visible = value; } }
    public bool HoldingHammer { get => _hammer?.Visible ?? false; set { if (_hammer != null) _hammer.Visible = value; } }
    public bool CarryingBricks { get => _bricks?.Visible ?? false; set { if (_bricks != null) _bricks.Visible = value; } }
    public bool CarryingPlank { get => _plank?.Visible ?? false; set { if (_plank != null) _plank.Visible = value; } }

    public static Soldier Create(Color team, Outfit outfit, float breathSeed = 0, Artillery.Core.PlayerLook picked = default)
    {
        var look = FigureLook.For(outfit, breathSeed, picked);
        var s = new Soldier { Name = outfit.ToString(), Outfit = outfit, _breath = breathSeed, Look = look };
        if (s.BuildRig(team, outfit, look, picked.Character))
        {
            s.Apply(s._current);
            return s;
        }
        MeshInstance3D M(string key) => new() { Mesh = Part(outfit, team, look, key) };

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
        float k = 1 - Mathf.Exp(-Speed * 1.8f * dt);
        _lead = Pose.Lerp(_lead, Target, k); // two steps in a row: every move gathers speed and settles
        _current = Pose.Lerp(_current, _lead, k);
        Apply(_current);
    }

    /// <summary>Sets the pose immediately (walk cycles drive this every frame).</summary>
    public void Snap(in Pose p)
    {
        _current = _lead = p;
        Target = p;
        Apply(p);
    }

    private void Apply(in Pose p)
    {
        float breathe = Mathf.Sin(_breath * 1.7f) * 1.2f;
        // Nobody stands like a post: the weight drifts from foot to foot and the head looks about
        var alive = p;
        alive.Sway += Mathf.Sin(_breath * 0.55f) * 0.012f;
        alive.Twist += Mathf.Sin(_breath * 0.43f) * 2.5f;
        alive.Look += Mathf.Sin(_breath * 0.31f) * Mathf.Sin(_breath * 0.17f) * 18;
        if (_skel != null)
        {
            ApplyRig(alive, breathe);
            return;
        }
        _hips.Position = new Vector3(alive.Sway, p.HipsY, 0);
        _torso.RotationDegrees = new Vector3(p.Torso + breathe, alive.Twist, 0);
        _head.RotationDegrees = new Vector3(p.Head - breathe, alive.Look - alive.Twist, 0);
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

    /// <summary>One body part, cached by exactly the look features it shows.</summary>
    private static ArrayMesh Part(Outfit outfit, Color team, FigureLook look, string part)
    {
        bool sleeves = part.StartsWith("forearm");
        string variant = part switch
        {
            "head" => $"{look.Skin}|{look.HairColor}|{look.Facial}|{look.Headgear}|{look.Glasses}|{look.HatColor}",
            "torso" => $"{look.Skin}|{look.Scarf}",
            _ when sleeves => $"{look.Skin}|{look.Gloves}|{look.RolledSleeves}",
            _ => "",
        };
        // Skin-coloured parts also depend on the material set
        string key = $"{outfit}|{team.ToHtml()}|{part}|{look.Camo}|{variant}|{(variant.Length > 0 ? look.Skin.ToString() : "")}";
        if (Parts.TryGetValue(key, out var mesh)) return mesh;
        var mats = look.Materials(team);
        mesh = part switch
        {
            "pelvis" => Pelvis(outfit, mats),
            "torso" => Torso(outfit, look, mats),
            "head" => BuildHead(outfit, look, mats),
            "upper_arm_l" => UpperArm(outfit, -1, mats),
            "upper_arm_r" => UpperArm(outfit, 1, mats),
            "forearm_l" => Forearm(outfit, look, -1, mats),
            "forearm_r" => Forearm(outfit, look, 1, mats),
            "thigh_l" => Thigh(outfit, -1, mats),
            "thigh_r" => Thigh(outfit, 1, mats),
            "shin" => Shin(outfit, mats),
            _ => Prop(outfit, part, mats),
        };
        Parts[key] = mesh;
        return mesh;
    }

    private static string ClothOf(Outfit o) => o == Outfit.Builder ? "workwear" : "uniform";

    private static ArrayMesh Pelvis(Outfit outfit, IReadOnlyDictionary<string, Material> mats)
    {
        bool builder = outfit == Outfit.Builder;
        var b = new MeshBuilder();
        b.Loft(ClothOf(outfit), Vector3.Zero, new[] { R(-0.13f, 0.15f, 0.1f), R(-0.04f, 0.165f, 0.11f), R(0.06f, 0.16f, 0.11f), R(0.13f, 0.155f, 0.105f) }, Seg);
        if (builder)
        {
            // Tool belt: leather, pouches with nails and a tape measure, hammer loop
            b.Loft("leather", Vector3.Zero, new[] { R(0.03f, 0.172f, 0.122f), R(0.1f, 0.172f, 0.122f) }, Seg);
            foreach (int side in new[] { -1, 1 })
            {
                b.Loft("leather", new Vector3(side * 0.165f, 0, -0.05f), new[] { R(-0.1f, 0.03f, 0.06f), R(0.05f, 0.034f, 0.066f), R(0.06f, 0.036f, 0.068f) }, 10, true, false);
                for (int k = 0; k < 4; k++)
                    b.Tube("steel", new Vector3(side * (0.16f + 0.01f * (k % 2)), 0.04f, -0.07f + k * 0.018f), new Vector3(side * (0.165f + 0.01f * (k % 2)), 0.1f, -0.068f + k * 0.018f), 0.003f, 0.003f, 4);
            }
            b.Cylinder("hardhat", new Vector3(0.12f, -0.005f, 0.1f), 0.035f, 0.035f, 0.07f, 12, capBottom: true);
            b.Torus("metal_dark", new Vector3(-0.15f, 0.04f, 0.09f), 0.03f, 0.008f, 10, 4);
        }
        else
        {
            b.Loft("gear", Vector3.Zero, new[] { R(0.04f, 0.174f, 0.124f), R(0.115f, 0.174f, 0.124f) }, Seg);
            b.Box("metal", new Vector3(0, 0.078f, -0.126f), new Vector3(0.05f, 0.042f, 0.012f)); // buckle
            foreach (int side in new[] { -1, 1 })
            {
                // Rounded magazine pouches with flaps
                b.Loft("gear2", new Vector3(side * 0.13f, 0, -0.105f), new[] { R(-0.03f, 0.03f, 0.024f), R(0.07f, 0.032f, 0.026f), R(0.08f, 0.032f, 0.026f) }, 10, true, true);
                b.Box("gear", new Vector3(side * 0.13f, 0.085f, -0.105f), new Vector3(0.068f, 0.014f, 0.056f));
            }
            b.Cylinder("gear2", new Vector3(0.12f, -0.06f, 0.1f), 0.04f, 0.04f, 0.14f, 12, capBottom: true); // canteen
            b.Cylinder("metal_dark", new Vector3(0.12f, 0.08f, 0.1f), 0.018f, 0.018f, 0.02f, 8); // cap
            b.Loft("gear2", new Vector3(-0.1f, 0, 0.12f), new[] { R(-0.06f, 0.05f, 0.025f), R(0.05f, 0.055f, 0.03f), R(0.07f, 0.045f, 0.022f) }, 10); // dump pouch
            b.Box("tourniquet", new Vector3(-0.17f, 0.02f, 0.0f), new Vector3(0.03f, 0.09f, 0.035f)); // IFAK tab
        }
        return b.Build(mats);
    }

    private static ArrayMesh Torso(Outfit outfit, FigureLook look, IReadOnlyDictionary<string, Material> mats)
    {
        bool builder = outfit == Outfit.Builder;
        string cloth = ClothOf(outfit);
        var b = new MeshBuilder();
        b.Loft(cloth, Vector3.Zero, new[]
        {
            R(0.0f, 0.155f, 0.105f), R(0.12f, 0.165f, 0.115f), R(0.28f, 0.19f, 0.125f), R(0.42f, 0.205f, 0.13f),
            R(0.5f, 0.2f, 0.12f), R(0.55f, 0.15f, 0.1f), R(0.58f, 0.07f, 0.065f),
        }, Seg);
        b.Loft("skin", Vector3.Zero, new[] { R(0.54f, 0.052f, 0.05f, 0.005f), R(0.6f, 0.048f, 0.046f), R(0.64f, 0.046f, 0.045f) }, 10, false, false); // neck
        if (builder)
        {
            // Hi-vis vest with reflective stripes, zip and pockets
            b.Loft("hivis", Vector3.Zero, new[] { R(0.1f, 0.172f, 0.123f), R(0.28f, 0.197f, 0.133f), R(0.42f, 0.212f, 0.137f), R(0.49f, 0.205f, 0.127f) }, Seg, capTop: false, capBottom: false);
            foreach (float y in new[] { 0.17f, 0.33f })
                b.Loft("reflect", Vector3.Zero, new[] { R(y, 0.193f, 0.134f), R(y + 0.035f, 0.199f, 0.137f) }, Seg, false, false);
            foreach (int side in new[] { -1, 1 })
            {
                b.Box("hivis", new Vector3(side * 0.12f, 0.51f, 0), new Vector3(0.08f, 0.025f, 0.25f));
                b.Box("reflect", new Vector3(side * 0.12f, 0.52f, -0.06f), new Vector3(0.03f, 0.01f, 0.12f)); // shoulder stripe
                b.Box("hivis", new Vector3(side * 0.1f, 0.1f, -0.14f), new Vector3(0.09f, 0.08f, 0.012f)); // pocket
            }
            b.Box("metal_dark", new Vector3(0, 0.3f, -0.139f), new Vector3(0.008f, 0.38f, 0.006f)); // zip
            b.Box(cloth, new Vector3(0, 0.56f, 0.02f), new Vector3(0.22f, 0.05f, 0.16f)); // collar
            b.Box("dark", new Vector3(0.09f, 0.4f, -0.14f), new Vector3(0.07f, 0.07f, 0.01f)); // chest pocket
            b.Tube("metal", new Vector3(0.11f, 0.42f, -0.145f), new Vector3(0.11f, 0.48f, -0.145f), 0.006f, 0.006f, 5); // pencil
            b.Box("cloth", new Vector3(-0.09f, 0.42f, -0.143f), new Vector3(0.07f, 0.04f, 0.004f)); // team badge
        }
        else
        {
            // Plate carrier: shaped plates, cummerbund, shoulder pads, pouches, tourniquet, radio
            b.Loft("gear", new Vector3(0, 0, -0.12f), new[] { R(0.15f, 0.17f, 0.03f), R(0.38f, 0.17f, 0.034f), R(0.47f, 0.13f, 0.03f), R(0.5f, 0.09f, 0.025f) }, 10);
            b.Loft("gear", new Vector3(0, 0, 0.12f), new[] { R(0.15f, 0.17f, 0.03f), R(0.48f, 0.17f, 0.034f), R(0.52f, 0.12f, 0.028f) }, 10);
            b.Loft("gear", Vector3.Zero, new[] { R(0.16f, 0.208f, 0.142f), R(0.3f, 0.213f, 0.147f) }, Seg, false, false);
            foreach (int side in new[] { -1, 1 })
            {
                b.Loft("gear", new Vector3(side * 0.11f, 0.5f, 0), new[] { R(0, 0.04f, 0.13f), R(0.035f, 0.035f, 0.12f) }, 8); // shoulder pad
                b.Box("metal_dark", new Vector3(side * 0.16f, 0.4f, -0.152f), new Vector3(0.02f, 0.03f, 0.01f)); // buckle
            }
            for (int k = -1; k <= 1; k++)
            {
                // Triple mag pouch with bungee tops
                b.Loft("gear2", new Vector3(k * 0.1f, 0, -0.17f), new[] { R(0.15f, 0.038f, 0.022f), R(0.27f, 0.04f, 0.024f), R(0.285f, 0.04f, 0.024f) }, 10);
                b.Box("dark", new Vector3(k * 0.1f, 0.292f, -0.17f), new Vector3(0.07f, 0.01f, 0.04f));
            }
            b.Box("gear2", new Vector3(0, 0.39f, -0.162f), new Vector3(0.2f, 0.08f, 0.03f)); // admin pouch
            b.Box("cloth", new Vector3(-0.07f, 0.41f, -0.179f), new Vector3(0.07f, 0.045f, 0.004f)); // team patch
            b.Box("gear2", new Vector3(0.06f, 0.42f, -0.178f), new Vector3(0.08f, 0.02f, 0.004f)); // name tape
            b.Tube("dark", new Vector3(0.14f, 0.44f, -0.16f), new Vector3(0.14f, 0.3f, -0.17f), 0.016f, 0.016f, 8); // tourniquet
            b.Box("tourniquet", new Vector3(0.14f, 0.45f, -0.162f), new Vector3(0.03f, 0.02f, 0.012f)); // red pull tab
            b.Loft("gear2", new Vector3(0, 0, 0.17f), new[] { R(0.16f, 0.12f, 0.04f), R(0.44f, 0.13f, 0.05f), R(0.48f, 0.1f, 0.035f) }, 10); // hydration pack
            b.Box("gear2", new Vector3(-0.2f, 0.32f, -0.02f), new Vector3(0.05f, 0.14f, 0.07f)); // radio
            b.Tube("metal_dark", new Vector3(-0.2f, 0.39f, -0.02f), new Vector3(-0.21f, 0.75f, 0.02f), 0.005f, 0.003f, 4); // antenna
            b.Tube("dark", new Vector3(-0.2f, 0.36f, -0.05f), new Vector3(-0.09f, 0.5f, -0.12f), 0.006f, 0.006f, 4); // PTT cable
            b.Loft(cloth, Vector3.Zero, new[] { R(0.53f, 0.1f, 0.085f), R(0.585f, 0.085f, 0.075f) }, Seg, false, false); // collar
            if (look.Scarf)
            {
                // Shemagh wound round the neck, the knot hanging in front
                b.Loft("shemagh", Vector3.Zero, new[] { R(0.53f, 0.1f, 0.09f), R(0.56f, 0.11f, 0.1f, -0.01f), R(0.6f, 0.09f, 0.085f, -0.005f), R(0.63f, 0.07f, 0.068f) }, Seg, false, false);
                b.Sphere("shemagh", new Vector3(0.02f, 0.52f, -0.1f), new Vector3(0.05f, 0.04f, 0.03f), 5, 8);
                b.Loft("shemagh", new Vector3(0.02f, 0, -0.105f), new[] { R(0.38f, 0.035f, 0.012f), R(0.5f, 0.045f, 0.018f) }, 8);
            }
        }
        return b.Build(mats);
    }

    private static ArrayMesh UpperArm(Outfit outfit, int side, IReadOnlyDictionary<string, Material> mats)
    {
        bool builder = outfit == Outfit.Builder;
        string cloth = ClothOf(outfit);
        var b = new MeshBuilder();
        b.Sphere(cloth, new Vector3(0, -0.01f, 0), new Vector3(0.075f, 0.075f, 0.072f), 6, 10);
        b.Loft(cloth, Vector3.Zero, new[] { R(-0.3f, 0.047f, 0.047f), R(-0.2f, 0.054f, 0.052f), R(-0.08f, 0.066f, 0.062f), R(0.0f, 0.072f, 0.068f) }, Seg, false, true);
        if (side < 0) b.Loft("cloth", Vector3.Zero, new[] { R(-0.17f, 0.062f, 0.06f), R(-0.12f, 0.066f, 0.063f) }, Seg, false, false); // armband
        if (builder && side > 0) b.Loft("reflect", Vector3.Zero, new[] { R(-0.2f, 0.057f, 0.055f), R(-0.17f, 0.06f, 0.058f) }, Seg, false, false);
        if (!builder)
        {
            b.Box("cloth", new Vector3(side * 0.07f, -0.07f, 0), new Vector3(0.008f, 0.05f, 0.07f)); // flag patch
            b.Box("gear2", new Vector3(side * 0.06f, -0.15f, 0.0f), new Vector3(0.012f, 0.07f, 0.06f)); // sleeve pocket
        }
        return b.Build(mats);
    }

    private static ArrayMesh Forearm(Outfit outfit, FigureLook look, int side, IReadOnlyDictionary<string, Material> mats)
    {
        bool builder = outfit == Outfit.Builder;
        string cloth = ClothOf(outfit);
        var b = new MeshBuilder();
        if (look.RolledSleeves)
        {
            b.Loft("skin", Vector3.Zero, new[] { R(-0.24f, 0.034f, 0.03f), R(-0.15f, 0.042f, 0.038f), R(-0.06f, 0.045f, 0.042f) }, Seg, false, false);
            b.Loft(cloth, Vector3.Zero, new[] { R(-0.08f, 0.054f, 0.05f), R(-0.04f, 0.06f, 0.056f), R(0.02f, 0.052f, 0.05f) }, Seg); // rolled cuff
        }
        else
        {
            b.Loft(cloth, Vector3.Zero, new[] { R(-0.24f, 0.042f, 0.038f), R(-0.15f, 0.048f, 0.044f), R(-0.03f, 0.05f, 0.048f), R(0.02f, 0.048f, 0.046f) }, Seg);
            b.Loft(cloth, Vector3.Zero, new[] { R(-0.25f, 0.046f, 0.042f), R(-0.22f, 0.047f, 0.043f) }, Seg, false, false); // cuff
        }
        if (outfit == Outfit.Gunner)
            b.Sphere("gear2", new Vector3(0, -0.02f, 0.042f), new Vector3(0.045f, 0.055f, 0.025f), 5, 8); // elbow pad
        if (outfit == Outfit.Builder) b.Box("metal_dark", new Vector3(-side * 0.04f, -0.2f, 0), new Vector3(0.012f, 0.04f, 0.035f)); // wristwatch
        string hand = look.Gloves ? (builder ? "leather" : "glove") : "skin";
        Hand(b, hand, side);
        if (builder && look.Gloves) b.Loft("hivis", Vector3.Zero, new[] { R(-0.26f, 0.048f, 0.044f), R(-0.24f, 0.05f, 0.046f) }, Seg, false, false); // glove cuff
        return b.Build(mats);
    }

    /// <summary>A hand with a palm, four curled fingers and a thumb; the palm faces the body (−side on X).</summary>
    private static void Hand(MeshBuilder b, string mat, int side)
    {
        b.Loft(mat, new Vector3(0, 0, -0.004f), new[] { R(-0.33f, 0.018f, 0.036f), R(-0.29f, 0.021f, 0.04f), R(-0.25f, 0.019f, 0.032f) }, 10); // palm
        for (int f = 0; f < 4; f++)
        {
            float z = -0.028f + f * 0.0185f;
            float len = f is 1 or 2 ? 1f : 0.85f;
            var k0 = new Vector3(0, -0.325f, z);
            var k1 = k0 + new Vector3(-side * 0.008f, -0.036f * len, 0);
            var k2 = k1 + new Vector3(-side * 0.022f, -0.018f * len, 0);
            b.Tube(mat, k0, k1, 0.0095f, 0.0088f, 6);
            b.Tube(mat, k1, k2, 0.0088f, 0.007f, 6);
            b.Sphere(mat, k1, new Vector3(0.009f, 0.009f, 0.009f), 3, 6);
        }
        var t0 = new Vector3(-side * 0.012f, -0.27f, -0.032f);
        var t1 = t0 + new Vector3(-side * 0.012f, -0.03f, -0.014f);
        b.Tube(mat, t0, t1, 0.011f, 0.009f, 6);
        b.Tube(mat, t1, t1 + new Vector3(-side * 0.012f, -0.024f, 0.004f), 0.009f, 0.007f, 6);
    }

    private static ArrayMesh Thigh(Outfit outfit, int side, IReadOnlyDictionary<string, Material> mats)
    {
        bool builder = outfit == Outfit.Builder;
        string cloth = ClothOf(outfit);
        var b = new MeshBuilder();
        b.Loft(cloth, Vector3.Zero, new[] { R(-0.45f, 0.066f, 0.066f), R(-0.3f, 0.078f, 0.078f), R(-0.12f, 0.088f, 0.09f), R(0.0f, 0.09f, 0.095f), R(0.04f, 0.075f, 0.08f) }, Seg);
        b.Loft(builder ? "leather" : cloth, new Vector3(side * 0.08f, 0, -0.005f), new[] { R(-0.29f, 0.022f, 0.055f), R(-0.16f, 0.025f, 0.06f), R(-0.15f, 0.02f, 0.055f) }, 8); // cargo pocket
        b.Box(builder ? "leather" : "gear2", new Vector3(side * 0.104f, -0.16f, -0.005f), new Vector3(0.012f, 0.025f, 0.115f)); // flap
        if (builder && side > 0) b.Tube("metal", new Vector3(0.1f, -0.2f, 0.03f), new Vector3(0.1f, -0.05f, 0.03f), 0.012f, 0.008f, 5); // folding rule
        if (!builder && side < 0)
        {
            // Leg holster panel
            b.Box("gear", new Vector3(-0.095f, -0.16f, -0.01f), new Vector3(0.02f, 0.16f, 0.1f));
            b.Box("gear", new Vector3(0, -0.06f, 0), new Vector3(0.2f, 0.02f, 0.2f) * new Vector3(0.95f, 1, 0.95f));
        }
        return b.Build(mats);
    }

    private static ArrayMesh Shin(Outfit outfit, IReadOnlyDictionary<string, Material> mats)
    {
        bool builder = outfit == Outfit.Builder;
        var b = new MeshBuilder();
        b.Loft(ClothOf(outfit), Vector3.Zero, new[] { R(-0.33f, 0.05f, 0.05f), R(-0.2f, 0.058f, 0.063f), R(-0.05f, 0.064f, 0.068f), R(0.02f, 0.066f, 0.068f) }, Seg);
        // Knee pad with a strap
        b.Sphere(builder ? "leather" : "gear2", new Vector3(0, -0.02f, -0.06f), new Vector3(0.058f, 0.07f, 0.03f), 6, 10);
        b.Loft("gear", Vector3.Zero, new[] { R(-0.06f, 0.067f, 0.07f), R(-0.045f, 0.068f, 0.071f) }, Seg, false, false);
        string boot = builder ? "leather" : "boot";
        b.Loft(boot, Vector3.Zero, new[]
        {
            R(-0.5f, 0.058f, 0.124f, -0.045f), R(-0.465f, 0.062f, 0.13f, -0.045f), R(-0.43f, 0.06f, 0.11f, -0.03f),
            R(-0.38f, 0.056f, 0.07f, -0.005f), R(-0.3f, 0.058f, 0.06f), R(-0.27f, 0.06f, 0.062f),
        }, Seg);
        b.Loft("rubber", Vector3.Zero, new[] { R(-0.51f, 0.062f, 0.132f, -0.045f), R(-0.49f, 0.063f, 0.133f, -0.045f) }, Seg);
        b.Box("rubber", new Vector3(0, -0.495f, 0.02f), new Vector3(0.1f, 0.02f, 0.05f)); // heel
        if (builder) b.Sphere("metal_tan", new Vector3(0, -0.47f, -0.15f), new Vector3(0.05f, 0.035f, 0.035f), 4, 8); // steel toe cap
        for (int k = 0; k < 5; k++)
            b.Box("dark", new Vector3(0, -0.33f - k * 0.022f, -0.062f - k * 0.011f), new Vector3(0.05f, 0.006f, 0.008f)); // laces
        return b.Build(mats);
    }

    private static ArrayMesh BuildHead(Outfit outfit, FigureLook look, IReadOnlyDictionary<string, Material> mats)
    {
        var b = new MeshBuilder();
        // Skull and face (face material carries tone, rosy cheeks and stubble)
        b.Loft("face", Vector3.Zero, new[]
        {
            R(0.03f, 0.048f, 0.055f, -0.008f), R(0.07f, 0.073f, 0.083f, -0.008f), R(0.12f, 0.09f, 0.102f), R(0.17f, 0.094f, 0.104f, 0.004f),
            R(0.22f, 0.08f, 0.09f, 0.008f), R(0.25f, 0.05f, 0.055f, 0.01f), R(0.262f, 0, 0, 0.01f),
        }, Seg);
        b.Sphere("face", new Vector3(0, 0.068f, -0.062f), new Vector3(0.038f, 0.03f, 0.025f), 5, 8); // chin
        foreach (int side in new[] { -1, 1 })
        {
            b.Sphere("face", new Vector3(side * 0.05f, 0.13f, -0.07f), new Vector3(0.022f, 0.013f, 0.013f), 4, 8); // cheekbone
            // Eye: white, iris, lids
            var e = new Vector3(side * 0.033f, 0.152f, -0.09f);
            b.Sphere("eye_white", e, new Vector3(0.014f, 0.009f, 0.008f), 4, 8);
            b.Sphere("iris", e + new Vector3(0, 0, -0.0065f), new Vector3(0.0055f, 0.0055f, 0.003f), 3, 6);
            b.Loft("face", e + new Vector3(0, 0.003f, 0.0f), new[] { R(0, 0.016f, 0.011f), R(0.006f, 0.014f, 0.01f) }, 10, false, true); // upper lid
            b.Box("hair", new Vector3(side * 0.035f, 0.172f, -0.1f), new Vector3(0.034f, 0.008f, 0.012f)); // brow
            b.Sphere("face", new Vector3(side * 0.094f, 0.14f, 0.005f), new Vector3(0.012f, 0.026f, 0.018f), 3, 6); // ear
            b.Sphere("face", new Vector3(side * 0.011f, 0.116f, -0.11f), new Vector3(0.009f, 0.007f, 0.008f), 3, 6); // nostril wing
        }
        b.Tube("face", new Vector3(0, 0.168f, -0.098f), new Vector3(0, 0.12f, -0.118f), 0.011f, 0.017f, 8); // nose bridge
        b.Sphere("face", new Vector3(0, 0.118f, -0.116f), new Vector3(0.013f, 0.011f, 0.011f), 4, 8); // nose tip
        b.Box("lips", new Vector3(0, 0.097f, -0.1f), new Vector3(0.04f, 0.008f, 0.012f)); // upper lip
        b.Box("lips", new Vector3(0, 0.088f, -0.097f), new Vector3(0.036f, 0.009f, 0.013f)); // lower lip
        b.Box("dark", new Vector3(0, 0.0925f, -0.104f), new Vector3(0.036f, 0.002f, 0.004f)); // mouth line
        b.Sphere("hair", new Vector3(0, 0.168f, 0.026f), new Vector3(0.098f, 0.088f, 0.1f), 6, 12); // short haircut
        foreach (int side in new[] { -1, 1 })
            b.Box("hair", new Vector3(side * 0.09f, 0.165f, -0.02f), new Vector3(0.012f, 0.04f, 0.03f)); // sideburn

        switch (look.Facial)
        {
            case 2:
                b.Loft("hair", new Vector3(0, 0, -0.106f), new[] { R(0.1f, 0.03f, 0.01f), R(0.106f, 0.028f, 0.009f) }, 8); // moustache
                break;
            case 3:
                // Short beard: dense stubble from the skin shader, a moustache and a chin tuft
                b.Loft("hair", new Vector3(0, 0, -0.106f), new[] { R(0.098f, 0.032f, 0.01f), R(0.106f, 0.03f, 0.009f) }, 8);
                b.Sphere("hair", new Vector3(0, 0.066f, -0.078f), new Vector3(0.026f, 0.022f, 0.014f), 4, 8);
                break;
        }

        if (outfit == Outfit.Builder)
        {
            // Hard hat: dome, ridges, peak, team stripe
            b.Loft("hardhat", Vector3.Zero, new[]
            {
                R(0.165f, 0.118f, 0.128f), R(0.2f, 0.118f, 0.128f), R(0.24f, 0.104f, 0.115f), R(0.275f, 0.07f, 0.078f), R(0.295f, 0.025f, 0.028f), R(0.298f, 0, 0),
            }, Seg, capBottom: false);
            b.Loft("hardhat", Vector3.Zero, new[] { R(0.158f, 0.13f, 0.142f, -0.012f), R(0.168f, 0.13f, 0.142f, -0.012f) }, Seg);
            b.Box("hardhat", new Vector3(0, 0.285f, 0), new Vector3(0.03f, 0.035f, 0.21f));
            foreach (int side in new[] { -1, 1 }) b.Box("hardhat", new Vector3(side * 0.045f, 0.275f, 0), new Vector3(0.012f, 0.025f, 0.2f));
            b.Box("hardhat", new Vector3(0, 0.168f, -0.15f), new Vector3(0.16f, 0.012f, 0.05f)); // peak
            b.Loft("cloth", Vector3.Zero, new[] { R(0.172f, 0.121f, 0.131f), R(0.186f, 0.122f, 0.132f) }, Seg, false, false); // team stripe
            if (look.Facial == 0) b.Loft("hair", new Vector3(0, 0, -0.106f), new[] { R(0.1f, 0.028f, 0.009f), R(0.106f, 0.026f, 0.008f) }, 8);
        }
        else switch (look.Headgear)
        {
            case Headgear.HelmetGoggles:
            case Headgear.HelmetHeadset:
                Helmet(b, look.Headgear == Headgear.HelmetGoggles);
                if (look.Headgear == Headgear.HelmetHeadset) Headset(b);
                break;
            case Headgear.Beanie:
                b.Loft("beanie", Vector3.Zero, new[]
                {
                    R(0.15f, 0.104f, 0.114f, 0.005f), R(0.2f, 0.103f, 0.112f, 0.006f), R(0.24f, 0.09f, 0.098f, 0.008f), R(0.272f, 0.06f, 0.065f, 0.01f), R(0.285f, 0, 0, 0.01f),
                }, Seg, capBottom: false);
                b.Loft("beanie", Vector3.Zero, new[] { R(0.145f, 0.107f, 0.117f, 0.005f), R(0.19f, 0.108f, 0.118f, 0.005f) }, Seg, false, false); // fold
                Headset(b);
                break;
            case Headgear.Boonie:
                b.Loft("boonie", Vector3.Zero, new[]
                {
                    R(0.17f, 0.104f, 0.114f, 0.004f), R(0.23f, 0.1f, 0.11f, 0.006f), R(0.265f, 0.085f, 0.094f, 0.008f), R(0.27f, 0, 0, 0.008f),
                }, Seg, capBottom: false);
                // Brim, double sided, slightly drooping
                var brimUp = new[] { R(0.16f, 0.175f, 0.185f, 0.004f), R(0.178f, 0.105f, 0.115f, 0.004f) };
                var brimDown = new[] { R(0.176f, 0.105f, 0.115f, 0.004f), R(0.158f, 0.175f, 0.185f, 0.004f) };
                b.Loft("boonie", Vector3.Zero, brimUp, Seg, false, false);
                b.Loft("boonie", Vector3.Zero, brimDown, Seg, false, false);
                b.Loft("cloth", Vector3.Zero, new[] { R(0.18f, 0.104f, 0.114f, 0.004f), R(0.198f, 0.103f, 0.113f, 0.005f) }, Seg, false, false); // team band
                break;
        }

        if (look.Glasses)
        {
            // Ballistic glasses: two dark lenses on a thin frame
            foreach (int side in new[] { -1, 1 })
                b.Loft("lens", new Vector3(side * 0.034f, 0, -0.106f), new[] { R(0.14f, 0.024f, 0.006f), R(0.163f, 0.026f, 0.007f) }, 10);
            b.Box("metal_dark", new Vector3(0, 0.162f, -0.108f), new Vector3(0.12f, 0.006f, 0.008f));
            foreach (int side in new[] { -1, 1 })
                b.Tube("metal_dark", new Vector3(side * 0.06f, 0.16f, -0.105f), new Vector3(side * 0.095f, 0.155f, -0.01f), 0.003f, 0.003f, 4);
        }
        return b.Build(mats);
    }

    /// <summary>Combat helmet with a camo cover, team band, rails, shroud and either goggles or bare front.</summary>
    private static void Helmet(MeshBuilder b, bool goggles)
    {
        b.Loft("helmet", Vector3.Zero, new[]
        {
            R(0.168f, 0.124f, 0.134f, 0.005f), R(0.2f, 0.122f, 0.132f), R(0.24f, 0.105f, 0.114f),
            R(0.272f, 0.07f, 0.076f), R(0.292f, 0.026f, 0.029f), R(0.296f, 0, 0),
        }, Seg, capBottom: false);
        b.Loft("helmet", Vector3.Zero, new[] { R(0.163f, 0.128f, 0.138f, 0.005f), R(0.172f, 0.128f, 0.138f, 0.005f) }, Seg, false, false); // rim
        b.Loft("cloth", Vector3.Zero, new[] { R(0.185f, 0.125f, 0.135f), R(0.2f, 0.124f, 0.134f) }, Seg, false, false); // team band
        foreach (int side in new[] { -1, 1 })
        {
            b.Box("metal_dark", new Vector3(side * 0.121f, 0.21f, 0.005f), new Vector3(0.012f, 0.018f, 0.13f)); // rail
            b.Tube("gear", new Vector3(side * 0.114f, 0.15f, 0.01f), new Vector3(side * 0.05f, 0.05f, -0.06f), 0.006f, 0.006f, 4); // chin strap
        }
        b.Box("metal_dark", new Vector3(0, 0.255f, -0.104f), new Vector3(0.05f, 0.03f, 0.02f)); // NVG shroud
        b.Box("gear", new Vector3(0, 0.24f, 0.11f), new Vector3(0.07f, 0.05f, 0.03f)); // counterweight
        b.Box("cloth", new Vector3(0, 0.275f, 0.06f), new Vector3(0.04f, 0.004f, 0.03f)); // IR patch in team colour
        if (!goggles) return;
        b.Loft("gear", Vector3.Zero, new[] { R(0.215f, 0.118f, 0.128f), R(0.232f, 0.113f, 0.122f) }, Seg, false, false); // goggle strap
        foreach (int side in new[] { -1, 1 })
        {
            var c = new Vector3(side * 0.04f, 0.225f, -0.12f);
            b.Tube("metal_dark", c, c + new Vector3(0, 0.004f, -0.02f), 0.024f, 0.022f, 10);
            b.Disk("lens", c + new Vector3(0, 0.004f, -0.0205f), 0.019f, 10, true);
        }
    }

    /// <summary>Hearing protection: two cups and a band, plus a boom mic on the left.</summary>
    private static void Headset(MeshBuilder b)
    {
        foreach (int side in new[] { -1, 1 })
        {
            b.Tube("gear2", new Vector3(side * 0.095f, 0.14f, 0.005f), new Vector3(side * 0.125f, 0.14f, 0.005f), 0.042f, 0.038f, 12);
            b.Tube("dark", new Vector3(side * 0.125f, 0.14f, 0.005f), new Vector3(side * 0.13f, 0.14f, 0.005f), 0.03f, 0.026f, 12);
        }
        b.Tube("dark", new Vector3(-0.115f, 0.12f, -0.02f), new Vector3(-0.07f, 0.095f, -0.095f), 0.004f, 0.004f, 4);
        b.Sphere("dark", new Vector3(-0.065f, 0.094f, -0.1f), new Vector3(0.01f, 0.01f, 0.012f), 3, 6);
    }

    private static ArrayMesh Prop(Outfit outfit, string part, IReadOnlyDictionary<string, Material> mats)
    {
        var b = new MeshBuilder();
        switch (part)
        {
            case "round":
                // Mortar round held in the right hand
                b.Tube("metal_tan", new Vector3(0, 0, 0.12f), new Vector3(0, 0, -0.2f), 0.045f, 0.045f, 12);
                b.Tube("brass", new Vector3(0, 0, -0.2f), new Vector3(0, 0, -0.32f), 0.045f, 0.012f, 12);
                b.Tube("metal_dark", new Vector3(0, 0, 0.12f), new Vector3(0, 0, 0.26f), 0.025f, 0.025f, 8);
                b.Box("metal_dark", new Vector3(0, 0, 0.22f), new Vector3(0.1f, 0.006f, 0.08f));
                b.Box("metal_dark", new Vector3(0, 0, 0.22f), new Vector3(0.006f, 0.1f, 0.08f));
                break;
            case "rifle":
            {
                // Rifle slung diagonally across the back: stock, receiver, magazine, barrel, sling
                var from = new Vector3(-0.2f, 0.06f, 0.2f);
                var to = new Vector3(0.22f, 0.8f, 0.2f);
                var dir = (to - from).Normalized();
                var side = dir.Cross(Vector3.Back).Normalized();
                b.Tube("wood_dark", from, from.Lerp(to, 0.28f), 0.032f, 0.022f, 8);
                b.Tube("metal_dark", from.Lerp(to, 0.28f), from.Lerp(to, 0.55f), 0.03f, 0.028f, 8);
                b.Tube("metal_dark", from.Lerp(to, 0.38f), from.Lerp(to, 0.38f) + side * 0.12f + dir * 0.03f, 0.018f, 0.016f, 6); // curved mag
                b.Tube("wood_dark", from.Lerp(to, 0.55f), from.Lerp(to, 0.75f), 0.025f, 0.022f, 8); // handguard
                b.Tube("metal_dark", from.Lerp(to, 0.55f), to, 0.011f, 0.011f, 6);
                b.Tube("metal_dark", to, to + dir * 0.04f, 0.016f, 0.016f, 6); // muzzle brake
                b.Box("metal_dark", from.Lerp(to, 0.42f) - side * 0.03f, new Vector3(0.025f, 0.025f, 0.025f)); // sight
                b.Tube("gear", new Vector3(-0.17f, 0.55f, -0.12f), new Vector3(0.17f, 0.12f, -0.13f), 0.008f, 0.008f, 4); // sling across the chest
                break;
            }
            case "hammer":
                b.Tube("wood", new Vector3(0, 0, 0.05f), new Vector3(0, 0, -0.3f), 0.016f, 0.014f, 8);
                b.Box("rubber", new Vector3(0, 0, 0.0f), new Vector3(0.036f, 0.036f, 0.1f));
                b.Box("steel", new Vector3(0, 0.02f, -0.31f), new Vector3(0.035f, 0.12f, 0.035f));
                b.Tube("steel", new Vector3(0, -0.04f, -0.31f), new Vector3(0, -0.08f, -0.28f), 0.012f, 0.006f, 5);
                break;
            case "bricks":
                for (int k = 0; k < 3; k++)
                    b.Box("brick", new Vector3(0, k * 0.075f, 0), new Vector3(0.24f, 0.07f, 0.12f));
                break;
            case "plank":
                b.Box("wood", new Vector3(0, 0, 0), new Vector3(0.18f, 0.04f, 2.4f));
                break;
        }
        return b.Build(mats);
    }
}
