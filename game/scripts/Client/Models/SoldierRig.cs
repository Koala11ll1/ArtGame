using System.Collections.Generic;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>
/// The skinned figure: "Soldier" by doctortex (CC BY 4.0, see CREDITS.md) on a Mixamo skeleton, prepared by
/// tools/soldier/convert.gd. Gun crews and sentries wear the player's camouflage, builders overalls with an orange
/// helmet and vest. It is posed by turning bones with the same <see cref="Pose"/> angles as the procedural figure.
/// </summary>
public partial class Soldier
{
    private static PackedScene? _figure;
    private static PackedScene Figure => _figure ??= GD.Load<PackedScene>("res://assets/characters/soldier.glb");

    /// <summary>False falls back to the procedural parts.</summary>
    public static bool UseRig = true;

    /// <summary>Bone index plus the rest rotations needed to turn a joint angle into a bone pose.</summary>
    private readonly record struct RigBone(int Index, Quaternion ParentInv, Quaternion Rest);

    private enum Joint { Hips, Torso, Head, UpperArmL, ForearmL, UpperArmR, ForearmR, ThighL, ShinL, ThighR, ShinR, FootL, FootR }

    private static readonly string[] JointBones =
    {
        "Hips", "Spine", "Head", "LeftArm", "LeftForeArm", "RightArm", "RightForeArm",
        "LeftUpLeg", "LeftLeg", "RightUpLeg", "RightLeg", "LeftFoot", "RightFoot",
    };

    // The squad figures (see assets/characters/squad) name the same joints differently
    private static readonly string[] SquadBones =
    {
        "Hips", "Spine", "Head", "UpperArm.L", "Forearm.L", "UpperArm.R", "Forearm.R",
        "Thigh.L", "Shin.L", "Thigh.R", "Shin.R", "Foot.L", "Foot.R",
    };
    private const float SquadScale = 0.95f; // 1.92 m tall as drawn
    private static readonly Dictionary<string, PackedScene> Squad = new();
    private float _scale = 1;

    private Skeleton3D? _skel;
    private RigBone[] _bones = System.Array.Empty<RigBone>();
    // How much higher the model's hips and waist are than the joints the poses were made for
    private float _hipsLift, _torsoLift;

    private bool BuildRig(Color team, Outfit outfit, FigureLook look, CharacterStyle character)
    {
        if (!UseRig) return false;
        string? squad = outfit == Outfit.Builder ? "Engineer" : character == CharacterStyle.Classic ? null : character.ToString();
        PackedScene? scene = null;
        if (squad != null && !Squad.TryGetValue(squad, out scene))
            Squad[squad] = scene = GD.Load<PackedScene>($"res://assets/characters/squad/{squad}.glb");
        var root = (scene ?? Figure).Instantiate<Node3D>();
        if (root.FindChild("Skeleton3D", true, false) is not Skeleton3D skel)
        {
            root.Free();
            return false;
        }
        AddChild(root);
        _skel = skel;
        // The model looks towards +Z and stands in a T-pose: turn him round and let the arms hang
        var facing = new Quaternion(Vector3.Up, Mathf.Pi);
        root.Quaternion = facing;
        if (squad != null) root.Scale = Vector3.One * (_scale = SquadScale);

        Quaternion Rest(int i)
        {
            if (i < 0) return facing;
            string name = skel.GetBoneName(i);
            float down = squad != null ? ArmDown(skel, name)
                : name.EndsWith("LeftArm") || name.EndsWith("LeftForeArm") ? -82
                : name.EndsWith("RightArm") || name.EndsWith("RightForeArm") ? 82 : 0;
            return facing * new Quaternion(Vector3.Back, Mathf.DegToRad(down)) * skel.GetBoneGlobalRest(i).Basis.GetRotationQuaternion();
        }

        _bones = new RigBone[JointBones.Length];
        for (int j = 0; j < JointBones.Length; j++)
        {
            int i = skel.FindBone(squad != null ? SquadBones[j] : "mixamorig_" + JointBones[j]);
            _bones[j] = new RigBone(i, Rest(skel.GetBoneParent(i)).Inverse(), Rest(i));
        }
        _hipsLift = skel.GetBoneGlobalRest(_bones[(int)Joint.Hips].Index).Origin.Y * _scale - 0.96f;
        _torsoLift = skel.GetBoneGlobalRest(_bones[(int)Joint.Torso].Index).Origin.Y * _scale - 0.96f;

        bool builder = outfit == Outfit.Builder;
        var mats = look.Materials(team);
        foreach (var child in squad != null ? new Godot.Collections.Array<Node>() : skel.GetChildren()) // squad figures come painted
        {
            if (child is not MeshInstance3D mi) continue;
            string piece = mi.Name;
            if (piece == "Gloves" && !look.Gloves
                || piece == "Eyewear" && !(look.Glasses || !builder && look.Headgear == Headgear.HelmetGoggles))
            {
                mi.Free();
                continue;
            }
            // The model keeps its own textures; the uniform takes the player's camouflage or the builder's colours
            if (piece is "Tops" or "Bottoms")
            {
                var cloth = ForRig(mats[ClothOf(outfit)]);
                mi.SetSurfaceOverrideMaterial(0, piece == "Tops" && builder ? Vest(cloth) : cloth);
            }
            else if (piece == "Hats" && builder)
                mi.SetSurfaceOverrideMaterial(0, OrangeHelmet(mi.Mesh.SurfaceGetMaterial(0)));
        }

        // Team colour: a band round the left upper arm
        RigBoneMesh(Joint.UpperArmL, new CylinderMesh { TopRadius = squad != null ? 0.105f : 0.078f, BottomRadius = squad != null ? 0.1f : 0.074f, Height = 0.07f, RadialSegments = 12, Rings = 1 },
            new Vector3(0, -0.13f, 0)).MaterialOverride = mats["cloth"];

        switch (outfit)
        {
            case Outfit.Gunner:
                _round = RigProp(team, outfit, look, "round", Joint.ForearmR, new Vector3(0.1f, -0.33f, -0.05f));
                break;
            case Outfit.Sentry:
                RigProp(team, outfit, look, "rifle", Joint.Torso, Vector3.Down * _torsoLift).Visible = true;
                break;
            case Outfit.Builder:
                _hammer = RigProp(team, outfit, look, "hammer", Joint.ForearmR, new Vector3(0, -0.31f, 0));
                _bricks = RigProp(team, outfit, look, "bricks", Joint.Torso, new Vector3(0, 0.27f - _torsoLift, -0.3f));
                _plank = RigProp(team, outfit, look, "plank", Joint.Torso, new Vector3(0.17f, 0.6f - _torsoLift, 0.0f));
                break;
        }
        return true;
    }

    /// <summary>How far to turn an arm of the rest pose so that it hangs 8° out from the body.</summary>
    private static float ArmDown(Skeleton3D skel, string bone)
    {
        if (!bone.StartsWith("UpperArm") && !bone.StartsWith("Forearm")) return 0;
        string side = bone[^2..];
        var d = skel.GetBoneGlobalRest(skel.FindBone("Forearm" + side)).Origin - skel.GetBoneGlobalRest(skel.FindBone("UpperArm" + side)).Origin;
        return (side == ".L" ? 8 : -8) - Mathf.RadToDeg(Mathf.Atan2(d.X, -d.Y));
    }

    private static Material? _orange, _vest;

    /// <summary>The builders' jacket with the orange vest on it.</summary>
    private static Material Vest(Material jacket)
    {
        if (_vest != null) return _vest;
        var m = (ShaderMaterial)jacket.Duplicate();
        m.SetShaderParameter("vest", true);
        return _vest = m;
    }

    /// <summary>The model's helmet painted: its own surface relief, no camouflage.</summary>
    private static Material OrangeHelmet(Material source)
    {
        if (_orange != null) return _orange;
        var m = (StandardMaterial3D)source.Duplicate();
        m.AlbedoTexture = null;
        m.AlbedoColor = new Color(1.0f, 0.42f, 0.02f);
        m.Roughness = 0.45f;
        return _orange = m;
    }

    /// <summary>Hangs a prop on a bone. Offsets are in the procedural joint's frame (no rest rotation).</summary>
    private Node3D RigProp(Color team, Outfit outfit, FigureLook look, string key, Joint joint, Vector3 at)
    {
        var m = RigBoneMesh(joint, Part(outfit, team, look, key), at);
        m.Visible = false;
        return m;
    }

    private MeshInstance3D RigBoneMesh(Joint joint, Mesh mesh, Vector3 at)
    {
        var b = _bones[(int)joint];
        var att = new BoneAttachment3D { BoneIdx = b.Index };
        _skel!.AddChild(att);
        var inv = b.Rest.Inverse();
        var m = new MeshInstance3D { Mesh = mesh, Transform = new Transform3D(new Basis(inv), inv * at) };
        att.AddChild(m);
        return m;
    }

    private void ApplyRig(in Pose p, float breathe)
    {
        _skel!.SetBonePosePosition(_bones[(int)Joint.Hips].Index, new Vector3(-p.Sway, p.HipsY + _hipsLift, 0) / _scale); // skeleton faces back
        Turn(Joint.Torso, p.Torso + breathe, 0, p.Twist);
        Turn(Joint.Head, p.Head - breathe, 0, p.Look - p.Twist);
        Turn(Joint.UpperArmL, p.LShoulder, -p.LShoulderOut);
        Turn(Joint.UpperArmR, p.RShoulder, p.RShoulderOut);
        Turn(Joint.ForearmL, p.LElbow, 0);
        Turn(Joint.ForearmR, p.RElbow, 0);
        Turn(Joint.ThighL, p.LHip, 0);
        Turn(Joint.ThighR, p.RHip, 0);
        Turn(Joint.ShinL, p.LKnee, 0);
        Turn(Joint.ShinR, p.RKnee, 0);
        Turn(Joint.FootL, Flat(p.LHip + p.LKnee), 0);
        Turn(Joint.FootR, Flat(p.RHip + p.RKnee), 0);
    }

    /// <summary>Ankle angle that keeps the sole on the ground; a shin lying flat (kneeling) leaves the foot as it is.</summary>
    private static float Flat(float shin) => -shin * Mathf.Clamp((80 - Mathf.Abs(shin)) / 35, 0, 1);

    /// <summary>Bone pose = parent rest⁻¹ · joint rotation · own rest, so angles mean the same as on the procedural joints.</summary>
    private void Turn(Joint j, float xDeg, float zDeg, float yDeg = 0)
    {
        var b = _bones[(int)j];
        var e = Quaternion.FromEuler(new Vector3(Mathf.DegToRad(xDeg), Mathf.DegToRad(yDeg), Mathf.DegToRad(zDeg)));
        _skel!.SetBonePoseRotation(b.Index, b.ParentInv * e * b.Rest);
    }

    private static readonly Dictionary<Material, Material> RigMats = new();

    /// <summary>Figure shaders read their pattern position from UVs on skinned meshes.</summary>
    private static Material ForRig(Material m)
    {
        if (m is not ShaderMaterial sm || sm.Shader is not { } sh
            || !(sh.ResourcePath.EndsWith("fabric.gdshader") || sh.ResourcePath.EndsWith("skin.gdshader"))) return m;
        if (RigMats.TryGetValue(m, out var r)) return r;
        var d = (ShaderMaterial)sm.Duplicate();
        d.SetShaderParameter("use_uv_pos", true);
        RigMats[m] = d;
        return d;
    }
}
