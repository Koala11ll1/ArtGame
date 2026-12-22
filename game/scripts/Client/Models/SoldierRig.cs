using System.Collections.Generic;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>
/// The skinned figures of assets/characters/squad: gun crews and sentries are the player's chosen one, builders
/// engineers. They are posed by turning bones with the same <see cref="Pose"/> angles as the procedural figure.
/// </summary>
public partial class Soldier
{
    /// <summary>False falls back to the procedural parts.</summary>
    public static bool UseRig = true;

    /// <summary>Bone index plus the rest rotations needed to turn a joint angle into a bone pose.</summary>
    private readonly record struct RigBone(int Index, Quaternion ParentInv, Quaternion Rest);

    private enum Joint { Hips, Torso, Head, UpperArmL, ForearmL, UpperArmR, ForearmR, ThighL, ShinL, ThighR, ShinR, FootL, FootR }

    private static readonly string[] Bones =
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

    private bool BuildRig(Color team, Outfit outfit, FigureLook look, PlayerLook picked)
    {
        if (!UseRig) return false;
        string squad = outfit == Outfit.Builder ? "Engineer" : picked.Character.ToString();
        if (!Squad.TryGetValue(squad, out var scene))
            Squad[squad] = scene = GD.Load<PackedScene>($"res://assets/characters/squad/{squad}.glb");
        var root = scene.Instantiate<Node3D>();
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
        root.Scale = Vector3.One * (_scale = SquadScale);

        Quaternion Rest(int i)
        {
            if (i < 0) return facing;
            float down = ArmDown(skel, skel.GetBoneName(i));
            return facing * new Quaternion(Vector3.Back, Mathf.DegToRad(down)) * skel.GetBoneGlobalRest(i).Basis.GetRotationQuaternion();
        }

        _bones = new RigBone[Bones.Length];
        for (int j = 0; j < Bones.Length; j++)
        {
            int i = skel.FindBone(Bones[j]);
            _bones[j] = new RigBone(i, Rest(skel.GetBoneParent(i)).Inverse(), Rest(i));
        }
        _hipsLift = skel.GetBoneGlobalRest(_bones[(int)Joint.Hips].Index).Origin.Y * _scale - 0.96f;
        _torsoLift = skel.GetBoneGlobalRest(_bones[(int)Joint.Torso].Index).Origin.Y * _scale - 0.96f;

        var mats = look.Materials(team);

        if (outfit != Outfit.Builder) Dress(root, picked, look, mats);

        // Team colour: a band round the left upper arm
        RigBoneMesh(Joint.UpperArmL, new CylinderMesh { TopRadius = 0.105f, BottomRadius = 0.1f, Height = 0.07f, RadialSegments = 12, Rings = 1 },
            new Vector3(0, -0.13f, 0)).MaterialOverride = mats["cloth"];

        Equip(picked, root.Transform);
        switch (outfit)
        {
            case Outfit.Gunner:
                _round = RigProp(team, outfit, look, "round", Joint.ForearmR, new Vector3(0.1f, -0.33f, -0.05f));
                break;
            case Outfit.Builder:
                _hammer = RigProp(team, outfit, look, "hammer", Joint.ForearmR, new Vector3(0, -0.31f, 0));
                _bricks = RigProp(team, outfit, look, "bricks", Joint.Torso, new Vector3(0, 0.27f - _torsoLift, -0.3f));
                _plank = RigProp(team, outfit, look, "plank", Joint.Torso, new Vector3(0.17f, 0.6f - _torsoLift, 0.0f));
                break;
        }
        return true;
    }

    // Accessories are authored in the standing model space, facing -Z after the root turn.
    private void Dress(Node3D root, PlayerLook pick, FigureLook look, IReadOnlyDictionary<string, Material> mats)
    {
        var uniform = (ShaderMaterial)mats["uniform"].Duplicate();
        uniform.SetShaderParameter("pattern", pick.Weave switch { WeaveStyle.Plain => 0, WeaveStyle.Digital => 5, _ => 1 });
        foreach (MeshInstance3D body in root.FindChildren("*", "MeshInstance3D", true, false))
        {
            // Squad GLBs share the first surface (fatigues) and second (dark equipment).
            if (body.Skin == null || body.Mesh.GetSurfaceCount() < 2) continue;
            body.SetSurfaceOverrideMaterial(0, uniform);
            if (pick.Trim != TrimStyle.Standard)
                body.SetSurfaceOverrideMaterial(1, mats[pick.Trim == TrimStyle.Snow ? "eye_white" : "leather"]);
        }

        void Attach(Joint joint, MeshBuilder b)
        {
            var origin = _skel!.GetBoneGlobalRest(_bones[(int)joint].Index).Origin;
            RigBoneMesh(joint, b.Build(mats), new Vector3(origin.X, -origin.Y, origin.Z));
        }

        var head = new MeshBuilder();
        switch (look.Headgear)
        {
            case Headgear.HelmetGoggles:
                head.Box("glove", new(0, 1.8f, -.24f), new(.39f, .13f, .09f), bottom: true);
                foreach (int side in new[] { -1, 1 })
                    head.Box("lens", new(.093f * side, 1.8f, -.29f), new(.145f, .085f, .03f));
                break;
            case Headgear.HelmetHeadset:
                foreach (int side in new[] { -1, 1 })
                    head.Box("glove", new(.245f * side, 1.66f, 0), new(.105f, .24f, .2f), bottom: true);
                head.Tube("metal_dark", new(.27f, 1.62f, 0), new(.12f, 1.55f, -.32f), .015f, .015f, 6);
                head.Box("lens", new(.1f, 1.55f, -.32f), new(.09f, .045f, .045f));
                break;
            case Headgear.Beanie:
                head.Cylinder("beanie", new(0, 1.74f, 0), .35f, .34f, .105f, 12);
                head.Cylinder("beanie", new(0, 1.845f, 0), .33f, .19f, .17f, 12);
                break;
            case Headgear.Boonie:
                head.Cylinder("boonie", new(0, 1.76f, 0), .42f, .32f, .07f, 14);
                head.Cylinder("boonie", new(0, 1.83f, 0), .32f, .26f, .15f, 14);
                break;
        }
        if (look.Glasses)
        {
            head.Box("glove", new(0, 1.66f, -.265f), new(.44f, .115f, .105f), bottom: true);
            foreach (int side in new[] { -1, 1 })
                head.Box("lens", new(.105f * side, 1.66f, -.32f), new(.18f, .085f, .025f));
        }
        if (look.Scarf)
            head.Cylinder("shemagh", new(0, 1.415f, 0), .28f, .31f, .18f, 10);
        Attach(Joint.Head, head);

        var chest = new MeshBuilder();
        if (pick.Pack == PackStyle.Roll)
        {
            chest.Tube("shemagh", new(-.29f, 1.43f, .34f), new(.29f, 1.43f, .34f), .11f, .11f, 10);
            foreach (float x in new[] { -.18f, .18f })
                chest.Tube("leather", new(x, 1.43f, .34f), new(x+.045f, 1.43f, .34f), .115f, .115f, 10);
        }
        if (pick.Pack == PackStyle.Radio)
        {
            chest.Box("gear", new(0, 1.28f, .37f), new(.39f, .47f, .21f), bottom: true);
            chest.Box("lens", new(0, 1.39f, .48f), new(.3f, .12f, .03f));
            chest.Tube("metal_dark", new(.19f, 1.45f, .41f), new(.31f, 1.97f, .41f), .018f, .01f, 6);
        }
        if (pick.Armour == ArmourStyle.Plates)
            for (int i = 0; i < 3; i++)
                chest.Box("metal_dark", new(0, 1.15f + i*.11f, -.255f), new(.39f + .025f*i, .098f, .1f), bottom: true);
        if (pick.Armour == ArmourStyle.Rig)
            for (int i = -1; i <= 1; i++)
            {
                chest.Box("gear", new(i*.15f, 1.2f, -.27f), new(.135f, .23f, .12f), bottom: true);
                chest.Box("leather", new(i*.15f, 1.27f, -.335f), new(.14f, .075f, .03f));
            }
        if (pick.Pack != PackStyle.Standard || pick.Armour != ArmourStyle.Standard) Attach(Joint.Torso, chest);

        var badge = new MeshBuilder();
        badge.Box("cloth", new(0, -.13f, 0), new(.235f, .145f, .26f), bottom: true);
        if (pick.Patch == PatchStyle.Bars)
            foreach (float y in new[] { -.1f, -.16f })
                badge.Box("eye_white", new(0, y, 0), new(.24f, .025f, .265f), bottom: true);
        if (pick.Patch == PatchStyle.Diamond)
            badge.BoxRotated("eye_white", new(0, -.13f, 0), new(.204f, .07f, .204f), Mathf.Pi/4, bottom: true);
        RigBoneMesh(Joint.UpperArmR, badge.Build(mats), Vector3.Zero);
    }

    /// <summary>How far to turn an arm of the rest pose so that it hangs 8° out from the body.</summary>
    private static float ArmDown(Skeleton3D skel, string bone)
    {
        if (!bone.StartsWith("UpperArm") && !bone.StartsWith("Forearm")) return 0;
        string side = bone[^2..];
        var d = skel.GetBoneGlobalRest(skel.FindBone("Forearm" + side)).Origin - skel.GetBoneGlobalRest(skel.FindBone("UpperArm" + side)).Origin;
        return (side == ".L" ? 8 : -8) - Mathf.RadToDeg(Mathf.Atan2(d.X, -d.Y));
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
        PoseWeapon(p);
        if (_plants is { } feet)
        {
            Plant(Joint.ThighL,Joint.ShinL,Joint.FootL,feet.Left);
            Plant(Joint.ThighR,Joint.ShinR,Joint.FootR,feet.Right);
        }
    }

    private readonly record struct Footprint(Vector3 Point, float Yaw);
    private (Footprint Left,Footprint Right)? _plants;
    internal int Support { get; private set; }
    internal Vector3 Ankle(bool left) => GlobalTransform * Frame(left ? Joint.FootL : Joint.FootR).Origin;
    internal Vector3 Toe(bool left) => GlobalTransform * (Frame(left ? Joint.FootL : Joint.FootR)*new Vector3(0,0,-.17f));
    internal Vector3 Chest => GlobalTransform * (Frame(Joint.Torso)*new Vector3(0,.26f,0));
    internal Vector3 HelmetCenter => GlobalTransform * (Frame(Joint.Head)*new Vector3(0,.22f,0));
    internal Vector3 Palm(bool left) => _skel!.GlobalTransform *
        (_skel.GetBoneGlobalPose(left ? _left.Hand : _right.Hand) * PalmOffset);

    internal void AdvanceCrew(Pose pose,float dt)
    {
        _breath += dt;
        Snap(pose);
    }

    internal void PlantSteps(int k,float f,int steps,Vector3 start,Vector3 end,float from,float to,float detour)
    {
        if (_skel == null) return;
        Support = k%2 == 0 ? 1 : -1;
        Footprint Foot(int side)
        {
            var rest = _model * _skel.GetBoneGlobalRest(_bones[(int)(side<0 ? Joint.FootL : Joint.FootR)].Index).Origin;
            Footprint Mark(float index)
            {
                float t = Mathf.Clamp(index/steps,0,1);
                float yaw = Mathf.LerpAngle(from,to,t);
                var track = start.Lerp(end,t)+Vector3.Left*(detour*Mathf.Sin(t*Mathf.Pi));
                return new(track+rest.Rotated(Vector3.Up,yaw),yaw);
            }
            float Contact(int step) => step == 0 ? 0 : step == steps-1 ? steps : step+.5f;
            if (side == Support) return Mark(Contact(k));
            var a = Mark(k==0 ? 0 : Contact(k-1));
            var b = Mark(k==steps-1 ? steps : Contact(k+1));
            float swing = Mathf.SmoothStep(0,1,f);
            return new(a.Point.Lerp(b.Point,swing)+Vector3.Up*(.125f*Mathf.Sin(f*Mathf.Pi)),
                Mathf.LerpAngle(a.Yaw,b.Yaw,swing));
        }
        _plants = (Foot(-1),Foot(1));
    }

    // Two-link leg IK in skeleton coordinates, preserving the bind orientation of the sole.
    private void Plant(Joint thigh,Joint shin,Joint foot,Footprint goal)
    {
        var sk = _skel!;
        int hip = _bones[(int)thigh].Index, knee = _bones[(int)shin].Index, ankle = _bones[(int)foot].Index;
        var origin = sk.GetBoneGlobalPose(hip).Origin;
        var target = (Transform*_model).AffineInverse()*goal.Point-origin;
        float a = sk.GetBoneRest(knee).Origin.Length(), b = sk.GetBoneRest(ankle).Origin.Length();
        float length = Mathf.Clamp(target.Length(),.05f,a+b-.00001f);
        var dir = target.Normalized();
        float along = (a*a-b*b+length*length)/(2*length);
        var bend = dir*along+Vector3.Back.Slide(dir).Normalized()*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
        void Set(int bone,Quaternion q)
        {
            var parent = sk.GetBoneGlobalPose(sk.GetBoneParent(bone)).Basis.GetRotationQuaternion();
            sk.SetBonePoseRotation(bone,(parent.Inverse()*q*sk.GetBoneGlobalRest(bone).Basis.GetRotationQuaternion()).Normalized());
        }
        Vector3 Rest(int i) => sk.GetBoneGlobalRest(i).Origin;
        Set(hip,new Quaternion((Rest(knee)-Rest(hip)).Normalized(),bend.Normalized()));
        Set(knee,new Quaternion((Rest(ankle)-Rest(knee)).Normalized(),(dir*length-bend).Normalized()));
        Set(ankle,new Quaternion(Vector3.Up,goal.Yaw-Rotation.Y));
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
}
