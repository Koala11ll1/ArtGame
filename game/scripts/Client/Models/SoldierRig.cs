using System.Collections.Generic;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>
/// The skinned figure made in Blender (tools/blender/figure.py): one rigged body with every hat, vest and pouch as a
/// separate mesh. Each figure keeps only the pieces its outfit and look need, gets the same materials as the procedural
/// figure and is posed by turning bones with the same <see cref="Pose"/> angles.
/// </summary>
public partial class Soldier
{
    private const string FigurePath = "res://assets/characters/figure.glb";
    private static PackedScene? _figure;
    private static bool _figureLoaded;

    /// <summary>Use the Blender figure when it is present; false falls back to the procedural parts.</summary>
    public static bool UseRig = true;

    private static PackedScene? Figure
    {
        get
        {
            if (!_figureLoaded)
            {
                _figureLoaded = true;
                _figure = ResourceLoader.Exists(FigurePath) ? GD.Load<PackedScene>(FigurePath) : null;
                if (_figure == null) GD.PushWarning($"{FigurePath} not found, using procedural figures");
            }
            return _figure;
        }
    }

    /// <summary>Bone index plus the rest rotations needed to turn a joint angle into a bone pose.</summary>
    private readonly record struct RigBone(int Index, Quaternion ParentInv, Quaternion Rest);

    private enum Joint { Hips, Torso, Head, UpperArmL, ForearmL, UpperArmR, ForearmR, ThighL, ShinL, ThighR, ShinR }

    private static readonly string[] JointBones =
        { "hips", "torso", "head", "upper_arm_l", "forearm_l", "upper_arm_r", "forearm_r", "thigh_l", "shin_l", "thigh_r", "shin_r" };

    private Skeleton3D? _skel;
    private RigBone[] _bones = System.Array.Empty<RigBone>();

    private bool BuildRig(Color team, Outfit outfit, FigureLook look)
    {
        if (!UseRig || Figure is not { } scene) return false;
        var root = scene.Instantiate<Node3D>();
        if (root.FindChild("Skeleton3D", true, false) is not Skeleton3D skel)
        {
            root.Free();
            return false;
        }
        AddChild(root);
        _skel = skel;

        _bones = new RigBone[JointBones.Length];
        for (int j = 0; j < JointBones.Length; j++)
        {
            int i = skel.FindBone(JointBones[j]);
            int parent = skel.GetBoneParent(i);
            var rest = skel.GetBoneGlobalRest(i).Basis.GetRotationQuaternion();
            var parentRest = parent >= 0 ? skel.GetBoneGlobalRest(parent).Basis.GetRotationQuaternion() : Quaternion.Identity;
            _bones[j] = new RigBone(i, parentRest.Inverse(), rest);
        }

        var shown = Pieces(outfit, look);
        var mats = look.Materials(team);
        foreach (var child in skel.GetChildren())
        {
            if (child is not MeshInstance3D mi) continue;
            if (!shown.Contains(mi.Name))
            {
                mi.Free();
                continue;
            }
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                string slot = Slot(mi.Mesh.SurfaceGetMaterial(s)?.ResourceName ?? "", outfit, look);
                if (mats.TryGetValue(slot, out var m) || mats.TryGetValue("gear", out m))
                    mi.SetSurfaceOverrideMaterial(s, ForRig(m));
            }
        }

        // The model leaves a gap between the sleeve and the hand: a short wrist closes it
        foreach (var j in new[] { Joint.ForearmL, Joint.ForearmR })
        {
            var inv = _bones[(int)j].Rest.Inverse();
            var att = new BoneAttachment3D { BoneIdx = _bones[(int)j].Index };
            skel.AddChild(att);
            att.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.026f, Height = 0.1f, RadialSegments = 10, Rings = 1 },
                MaterialOverride = mats[Slot("hand", outfit, look)],
                Transform = new Transform3D(new Basis(inv), inv * new Vector3(0, -0.235f, 0)),
            });
        }

        switch (outfit)
        {
            case Outfit.Gunner:
                _round = RigProp(team, outfit, look, "round", Joint.ForearmR, new Vector3(0.1f, -0.33f, -0.05f));
                break;
            case Outfit.Sentry:
                RigProp(team, outfit, look, "rifle", Joint.Torso, Vector3.Zero).Visible = true;
                break;
            case Outfit.Builder:
                _hammer = RigProp(team, outfit, look, "hammer", Joint.ForearmR, new Vector3(0, -0.31f, 0));
                _bricks = RigProp(team, outfit, look, "bricks", Joint.Torso, new Vector3(0, 0.27f, -0.3f));
                _plank = RigProp(team, outfit, look, "plank", Joint.Torso, new Vector3(0.17f, 0.6f, 0.0f));
                break;
        }
        return true;
    }

    /// <summary>Hangs a prop on a bone. Offsets are in the procedural joint's frame (no rest rotation).</summary>
    private Node3D RigProp(Color team, Outfit outfit, FigureLook look, string key, Joint joint, Vector3 at)
    {
        var b = _bones[(int)joint];
        var att = new BoneAttachment3D { BoneIdx = b.Index };
        _skel!.AddChild(att);
        var inv = b.Rest.Inverse();
        var m = new MeshInstance3D { Mesh = Part(outfit, team, look, key), Visible = false };
        m.Transform = new Transform3D(new Basis(inv), inv * at);
        att.AddChild(m);
        return m;
    }

    private void ApplyRig(in Pose p, float breathe)
    {
        var sk = _skel!;
        sk.SetBonePosePosition(_bones[(int)Joint.Hips].Index, new Vector3(0, p.HipsY, 0));
        Turn(Joint.Torso, p.Torso + breathe, 0);
        Turn(Joint.Head, p.Head - breathe, 0);
        Turn(Joint.UpperArmL, p.LShoulder, -p.LShoulderOut);
        Turn(Joint.UpperArmR, p.RShoulder, p.RShoulderOut);
        Turn(Joint.ForearmL, p.LElbow, 0);
        Turn(Joint.ForearmR, p.RElbow, 0);
        Turn(Joint.ThighL, p.LHip, 0);
        Turn(Joint.ThighR, p.RHip, 0);
        Turn(Joint.ShinL, p.LKnee, 0);
        Turn(Joint.ShinR, p.RKnee, 0);
    }

    /// <summary>Bone pose = parent rest⁻¹ · joint rotation · own rest, so angles mean the same as on the procedural joints.</summary>
    private void Turn(Joint j, float xDeg, float zDeg)
    {
        var b = _bones[(int)j];
        var e = Quaternion.FromEuler(new Vector3(Mathf.DegToRad(xDeg), 0, Mathf.DegToRad(zDeg)));
        _skel!.SetBonePoseRotation(b.Index, b.ParentInv * e * b.Rest);
    }

    private static readonly string[] Base = { "body", "hand_l", "hand_r", "boot_l", "boot_r", "head_mesh", "hair_short" };

    /// <summary>Names of the figure's meshes this outfit and look wear.</summary>
    private static HashSet<string> Pieces(Outfit outfit, FigureLook look)
    {
        var s = new HashSet<string>(Base);
        void Add(params string[] names) { foreach (var n in names) s.Add(n); }
        if (outfit == Outfit.Builder)
        {
            Add("hg_hardhat", "kit_vest", "kit_toolbelt", "kit_bknee_l", "kit_bknee_r", "kit_reflect_arm");
            if (look.Gloves) Add("kit_glovecuff_l", "kit_glovecuff_r");
        }
        else
        {
            Add("kit_carrier", "kit_belt", "kit_knee_l", "kit_knee_r", "kit_thigh_l", "kit_thigh_r", "kit_armband");
            if (outfit == Outfit.Gunner) Add("kit_elbow_l", "kit_elbow_r");
            switch (look.Headgear)
            {
                case Headgear.HelmetGoggles: Add("hg_helmet", "acc_goggles"); break;
                case Headgear.HelmetHeadset: Add("hg_helmet", "acc_headset"); break;
                case Headgear.Beanie: Add("hg_beanie"); break;
                case Headgear.Boonie: Add("hg_boonie"); break;
            }
        }
        if (look.Glasses) Add("acc_glasses");
        if (look.Scarf) Add("acc_scarf");
        if (look.RolledSleeves) Add("acc_cuff_l", "acc_cuff_r");
        if (look.Facial == 2) Add("fh_moustache");
        if (look.Facial == 3) Add("fh_beard");
        return s;
    }

    /// <summary>Maps a material slot of the Blender figure to a material name of this outfit and look.</summary>
    private static string Slot(string slot, Outfit outfit, FigureLook look) => slot switch
    {
        "uniform" => ClothOf(outfit),
        "forearm" => look.RolledSleeves ? "skin" : ClothOf(outfit),
        "hand" => look.Gloves ? (outfit == Outfit.Builder ? "leather" : "glove") : "skin",
        _ => slot,
    };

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
