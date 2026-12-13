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

    public static readonly Pose Stand = new()
    {
        HipsY = 0.97f, LShoulderOut = 6, RShoulderOut = 6, LElbow = 10, RElbow = 10,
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

    /// <summary>Bent over the ammo boxes.</summary>
    public static readonly Pose PickUp = new()
    {
        HipsY = 0.86f, Torso = -65, Head = -10,
        LShoulder = 35, RShoulder = 35, LShoulderOut = 10, RShoulderOut = 10, LElbow = 5, RElbow = 5,
        LHip = 30, RHip = 22, LKnee = -40, RKnee = -35,
    };

    /// <summary>Round lifted over the head, ready to drop it into the tube.</summary>
    public static readonly Pose LoadUp = new()
    {
        HipsY = 0.97f, Torso = 6, Head = 18,
        LShoulder = 160, RShoulder = 160, LShoulderOut = 10, RShoulderOut = 10, LElbow = 15, RElbow = 15,
        LHip = 8, RHip = -6,
    };

    /// <summary>Shell held against the chest.</summary>
    public static readonly Pose HoldChest = new()
    {
        HipsY = 0.97f, Torso = -4,
        LShoulder = 45, RShoulder = 45, LShoulderOut = 12, RShoulderOut = 12, LElbow = 80, RElbow = 80,
    };

    /// <summary>Walking with a rifle slung on the right shoulder; <paramref name="phase"/> in radians.</summary>
    public static Pose Walk(float phase)
    {
        float s = Mathf.Sin(phase);
        return new Pose
        {
            HipsY = 0.97f - 0.025f * Mathf.Abs(Mathf.Cos(phase)),
            Torso = -3, Head = 0,
            LShoulder = -20 * s, LShoulderOut = 6, LElbow = 15 + 10 * Mathf.Max(0, -s),
            RShoulder = 15, RShoulderOut = 4, RElbow = 95,
            LHip = 24 * s, RHip = -24 * s,
            LKnee = -40 * Mathf.Max(0, Mathf.Sin(phase + 1.4f)),
            RKnee = -40 * Mathf.Max(0, Mathf.Sin(phase + 1.4f + Mathf.Pi)),
        };
    }

    /// <summary>Standing guard: right hand on the rifle sling.</summary>
    public static readonly Pose Guard = new()
    {
        HipsY = 0.97f, LShoulderOut = 6, LElbow = 10, RShoulder = 15, RShoulderOut = 4, RElbow = 95,
    };
}

/// <summary>
/// A low-poly soldier made of jointed parts. Feet at the origin, faces −Z.
/// Part meshes are shared between all soldiers of the same team color.
/// </summary>
public partial class Soldier : Node3D
{
    private Node3D _hips = null!, _torso = null!, _head = null!;
    private Node3D _lShoulder = null!, _rShoulder = null!, _lElbow = null!, _rElbow = null!;
    private Node3D _lHip = null!, _rHip = null!, _lKnee = null!, _rKnee = null!;
    private Node3D _round = null!;
    private Pose _current = Pose.Stand;
    private float _breath;

    public Pose Target = Pose.Stand;
    /// <summary>How fast the pose follows <see cref="Target"/>, 1/s.</summary>
    public float Speed = 7f;

    private static readonly Dictionary<Color, Dictionary<string, ArrayMesh>> Parts = new();

    public bool HoldingRound
    {
        get => _round.Visible;
        set => _round.Visible = value;
    }

    public static Soldier Create(Color team, bool rifle, float breathSeed = 0)
    {
        var p = MeshesFor(team);
        var s = new Soldier { Name = "Soldier", _breath = breathSeed };
        MeshInstance3D M(string key) => new() { Mesh = p[key] };

        s._hips = new Node3D { Name = "Hips", Position = new Vector3(0, Pose.Stand.HipsY, 0) };
        s.AddChild(s._hips);
        s._hips.AddChild(M("pelvis"));

        s._torso = new Node3D { Name = "Torso" };
        s._hips.AddChild(s._torso);
        s._torso.AddChild(M("torso"));
        if (rifle) s._torso.AddChild(M("rifle"));

        s._head = new Node3D { Name = "Head", Position = new Vector3(0, 0.6f, 0) };
        s._torso.AddChild(s._head);
        s._head.AddChild(M("head"));

        (s._lShoulder, s._lElbow) = Arm(s._torso, -1, M("upper_arm_l"), M("forearm"));
        (s._rShoulder, s._rElbow) = Arm(s._torso, 1, M("upper_arm_r"), M("forearm"));

        s._round = M("round");
        s._round.Position = new Vector3(0.12f, -0.33f, -0.05f);
        s._round.Visible = false;
        s._rElbow.AddChild(s._round);

        (s._lHip, s._lKnee) = Leg(s._hips, -1, M("thigh"), M("shin"));
        (s._rHip, s._rKnee) = Leg(s._hips, 1, M("thigh"), M("shin"));
        s.Apply(s._current);
        return s;
    }

    private static (Node3D shoulder, Node3D elbow) Arm(Node3D torso, int side, Node3D upper, Node3D fore)
    {
        var shoulder = new Node3D { Position = new Vector3(side * 0.25f, 0.5f, 0) };
        torso.AddChild(shoulder);
        shoulder.AddChild(upper);
        var elbow = new Node3D { Position = new Vector3(0, -0.29f, 0) };
        shoulder.AddChild(elbow);
        elbow.AddChild(fore);
        return (shoulder, elbow);
    }

    private static (Node3D hip, Node3D knee) Leg(Node3D hips, int side, Node3D thigh, Node3D shin)
    {
        var hip = new Node3D { Position = new Vector3(side * 0.1f, 0, 0) };
        hips.AddChild(hip);
        hip.AddChild(thigh);
        var knee = new Node3D { Position = new Vector3(0, -0.45f, 0) };
        hip.AddChild(knee);
        knee.AddChild(shin);
        return (hip, knee);
    }

    /// <summary>Turns the soldier to face a point on the same level (parent space).</summary>
    public void Face(Vector3 point)
    {
        var d = point - Position;
        if (d.LengthSquared() > 1e-4f) Rotation = new Vector3(0, Mathf.Atan2(-d.X, -d.Z), 0);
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

    private static Dictionary<string, ArrayMesh> MeshesFor(Color team)
    {
        if (Parts.TryGetValue(team, out var cached)) return cached;
        var mats = Materials.WithCloth(team);
        var d = new Dictionary<string, ArrayMesh>();

        var b = new MeshBuilder();
        b.Box("uniform", new Vector3(0, 0.02f, 0), new Vector3(0.34f, 0.2f, 0.22f));
        b.Box("gear", new Vector3(0, 0.1f, 0), new Vector3(0.38f, 0.07f, 0.25f)); // belt
        b.Box("gear", new Vector3(0.15f, 0.06f, -0.13f), new Vector3(0.09f, 0.1f, 0.05f)); // pouch
        b.Box("gear", new Vector3(-0.15f, 0.06f, -0.13f), new Vector3(0.09f, 0.1f, 0.05f));
        d["pelvis"] = b.Build(mats);

        b = new MeshBuilder();
        b.Box("uniform", new Vector3(0, 0.33f, 0), new Vector3(0.42f, 0.5f, 0.23f));
        b.Box("gear", new Vector3(0, 0.32f, -0.02f), new Vector3(0.44f, 0.36f, 0.27f)); // vest
        b.Box("gear", new Vector3(0, 0.34f, 0.16f), new Vector3(0.3f, 0.32f, 0.1f)); // pack
        b.Cylinder("skin", new Vector3(0, 0.56f, 0), 0.055f, 0.05f, 0.07f, 8); // neck
        b.Box("uniform", new Vector3(0, 0.56f, 0), new Vector3(0.2f, 0.05f, 0.16f)); // collar
        d["torso"] = b.Build(mats);

        b = new MeshBuilder();
        b.Sphere("skin", new Vector3(0, 0.12f, -0.005f), new Vector3(0.095f, 0.115f, 0.105f), 6, 10);
        b.Box("dark", new Vector3(0, 0.135f, -0.1f), new Vector3(0.1f, 0.018f, 0.01f)); // eyes shadow
        b.Sphere("helmet", new Vector3(0, 0.19f, 0.005f), new Vector3(0.14f, 0.095f, 0.15f), 6, 12);
        b.Cylinder("helmet", new Vector3(0, 0.155f, 0.005f), 0.165f, 0.155f, 0.02f, 12); // brim
        b.Tube("cloth", new Vector3(0, 0.17f, 0.005f), new Vector3(0, 0.205f, 0.005f), 0.145f, 0.135f, 12, caps: false); // team band
        d["head"] = b.Build(mats);

        for (int side = -1; side <= 1; side += 2)
        {
            b = new MeshBuilder();
            b.Sphere("uniform", Vector3.Zero, new Vector3(0.075f, 0.075f, 0.075f), 5, 8);
            b.Tube("uniform", Vector3.Zero, new Vector3(0, -0.3f, 0), 0.06f, 0.05f, 8);
            if (side < 0) b.Tube("cloth", new Vector3(0, -0.07f, 0), new Vector3(0, -0.14f, 0), 0.066f, 0.064f, 8);
            d[side < 0 ? "upper_arm_l" : "upper_arm_r"] = b.Build(mats);
        }

        b = new MeshBuilder();
        b.Tube("uniform", Vector3.Zero, new Vector3(0, -0.25f, 0), 0.05f, 0.042f, 8);
        b.Sphere("skin", new Vector3(0, -0.3f, -0.01f), new Vector3(0.045f, 0.06f, 0.035f), 4, 6);
        d["forearm"] = b.Build(mats);

        b = new MeshBuilder();
        b.Tube("uniform", Vector3.Zero, new Vector3(0, -0.45f, 0), 0.085f, 0.065f, 8);
        b.Box("gear", new Vector3(0.08f, -0.2f, 0), new Vector3(0.05f, 0.12f, 0.12f)); // leg pocket
        d["thigh"] = b.Build(mats);

        b = new MeshBuilder();
        b.Tube("uniform", Vector3.Zero, new Vector3(0, -0.36f, 0), 0.065f, 0.055f, 8);
        b.Box("rubber", new Vector3(0, -0.43f, -0.04f), new Vector3(0.12f, 0.12f, 0.27f), bottom: true);
        d["shin"] = b.Build(mats);

        // Mortar round held in the right hand
        b = new MeshBuilder();
        b.Tube("metal_tan", new Vector3(0, 0, 0.12f), new Vector3(0, 0, -0.2f), 0.045f, 0.045f, 10);
        b.Tube("brass", new Vector3(0, 0, -0.2f), new Vector3(0, 0, -0.32f), 0.045f, 0.012f, 10);
        b.Tube("metal_dark", new Vector3(0, 0, 0.12f), new Vector3(0, 0, 0.26f), 0.025f, 0.025f, 6);
        d["round"] = b.Build(mats);

        // Rifle slung diagonally across the back
        b = new MeshBuilder();
        var from = new Vector3(-0.2f, 0.05f, 0.2f);
        var to = new Vector3(0.22f, 0.78f, 0.2f);
        b.Tube("wood_dark", from, from.Lerp(to, 0.35f), 0.03f, 0.024f, 6);
        b.Tube("metal_dark", from.Lerp(to, 0.35f), from.Lerp(to, 0.7f), 0.026f, 0.022f, 6);
        b.Tube("metal_dark", from.Lerp(to, 0.7f), to, 0.012f, 0.012f, 6);
        d["rifle"] = b.Build(mats);

        Parts[team] = d;
        return d;
    }
}
