using Artillery.Core;
using Godot;
using System.Collections.Generic;

namespace NightArtillery.Client.Models;

public partial class Soldier
{
    internal static readonly string[] Arms = { "Alder", "Kite", "Badger", "Finch", "Dusk" };
    private static readonly Dictionary<string, PackedScene> Armoury = new();
    internal bool Armed, Crate;
    /// <summary>The siege gives its fighters their own rifle: no second one on the back.</summary>
    internal bool OwnRifle;
    internal float? EarCover;
    internal (Vector3 Left, Vector3 Right)? WorkHands;
    private Node3D _weapon = null!, _mag = null!, _bolt = null!;
    private MeshInstance3D _harness = null!;
    private bool _pistol;
    private float _packDepth;
    private Vector3 _gunScale;
    private const float SlingOffset = .067f;
    private Transform3D _model, _stowed;
    private ArmChain _left, _right;
    private readonly record struct ArmChain(int Upper, int Fore, int Hand, float Length, Vector3 Palm);
    private static readonly Basis Facing = new(Vector3.Up, Mathf.Pi);
    // Hand joint is at the cuff. Palm centre from the shared squad glove mesh in hand space.
    private static readonly Vector3 PalmOffset = new(0, .083f, -.012f);

    private void Equip(PlayerLook look, Transform3D model)
    {
        Armed = Outfit == Outfit.Sentry;
        _model = model;
        _packDepth = Outfit == Outfit.Builder ? .46f : look.Pack switch
        {
            PackStyle.Radio => .61f, PackStyle.Roll => .56f, _ => .46f
        };
        _left = Chain(Joint.UpperArmL, Joint.ForearmL, "Hand.L");
        _right = Chain(Joint.UpperArmR, Joint.ForearmR, "Hand.R");
        int id = Outfit == Outfit.Builder ? 0 : ((int)look.Character + (int)(_breath * 10)) % Arms.Length;
        SetWeapon(id);
    }

    private ArmChain Chain(Joint upper, Joint fore, string name)
    {
        int u = _bones[(int)upper].Index, f = _bones[(int)fore].Index, h = _skel!.FindBone(name);
        return new(u, f, h, _skel.GetBoneRest(f).Origin.Length(), _skel.GetBoneRest(h) * PalmOffset);
    }

    internal void SetWeapon(int id)
    {
        _weapon?.Free();
        string key = Arms[id];
        if (!Armoury.TryGetValue(key, out var scene))
            Armoury[key] = scene = GD.Load<PackedScene>($"res://assets/weapons/{key}.glb");
        _weapon = scene.Instantiate<Node3D>();
        AddChild(_weapon);
        _pistol = id >= 3;
        _gunScale = _pistol ? new(1.48f,1.32f,1.37f) : new(1.4f,1.22f,1.2f);
        _stowed = _pistol
            ? new(new Basis(Vector3.Right, -1.48f), new(.407f, -.125f, -.062f))
            : new(new Basis(Vector3.Back, -.52f) * new Basis(Vector3.Right, Mathf.Pi/2) * new Basis(Vector3.Back, Mathf.Pi/2),
                new(-.106f, .166f, _packDepth + SlingOffset));
        _harness?.Free();
        var belt = new MeshBuilder();
        if (_pistol)
        {
            belt.Box("gear", new(.311f,-.076f,0), new(.19f,.088f,.10f));
            belt.Box("gear", new(.478f,-.33f,-.19f), new(.03f,.32f,.18f));
            belt.Box("gear", new(.349f,-.213f,-.113f), new(.028f,.31f,.197f));
            foreach (float z in new[] { -.285f, -.092f })
                belt.Box("gear", new(.415f,-.33f,z), new(.13f,.32f,.019f));
            belt.Box("gear", new(.416f,-.49f,-.19f), new(.15f,.024f,.21f));
            belt.Box("gear2", new(.42f,-.235f,-.19f), new(.16f,.055f,.225f));
            belt.Box("steel", new(.504f,-.235f,-.19f), new(.012f,.038f,.05f));
        }
        else
        {
            belt.Tube("gear", new(-.2f,.043f,.26f), new(-.2f,.043f,_packDepth + SlingOffset), .022f,.022f,6);
            belt.Tube("gear", new(.061f,.54f,.23f), new(.061f,.54f,_packDepth + SlingOffset), .023f,.023f,6);
        }
        _harness = new MeshInstance3D { Mesh = belt.Build(Materials.All), VisibilityRangeEnd = 40,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_harness);
        _mag = _weapon.GetNode<Node3D>("Magazine");
        _bolt = _weapon.GetNode<Node3D>("Bolt");
        foreach (MeshInstance3D mesh in _weapon.FindChildren("*", "MeshInstance3D", true, false))
        {
            mesh.VisibilityRangeEnd = 65;
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
    }

    internal void Sample(Pose pose, float time)
    {
        _breath = time;
        Snap(pose);
    }

    private Transform3D Frame(Joint j) =>
        _model * _skel!.GetBoneGlobalPose(_bones[(int)j].Index) * new Transform3D(Facing, Vector3.Zero);

    private void PoseWeapon(in Pose p)
    {
        if (OwnRifle)
        {
            _weapon.Visible = _harness.Visible = false;
            return;
        }
        var spine = Frame(Joint.Torso);
        bool cover = p.LShoulder > 100 && p.LElbow > 95;
        bool ready = Armed && !Crate && !cover;
        _harness.Transform = spine;
        _harness.Visible = _pistol || !ready;
        if (!ready)
        {
            _weapon.Transform = spine * _stowed.ScaledLocal(_gunScale);
            _mag.Position = _bolt.Position = Vector3.Zero;
            _contacts = WorkHands;
            if (EarCover is float weight)
            {
                var head = Frame(Joint.Head);
                var (l,r) = WorkHands ?? (new Vector3(-.31f,.85f,-.2f),new Vector3(.31f,.85f,-.2f));
                _contacts = (l.Lerp(head*new Vector3(-.282f,.21f,0),weight),
                    r.Lerp(head*new Vector3(.282f,.21f,0),weight));
            }
            else if (cover)
            {
                var head = Frame(Joint.Head);
                _contacts = (head * new Vector3(-.282f,.21f,0), head * new Vector3(.282f,.21f,0));
            }
            else if (Crate) _contacts = (new(-.346f, 1, -.435f), new(.346f, 1, -.435f));
            PlaceHands();
            return;
        }
        float t = _breath % 23;
        float Step(float a, float b) => Mathf.SmoothStep(0, 1, Mathf.Clamp((t-a)/(b-a), 0, 1));
        float inspect = Step(6, 6.7f) - Step(7.5f, 8);
        float reload = Step(13, 13.4f) - Step(15.3f, 15.8f);
        float draw = _pistol ? 1 - Step(18, 18.8f) + Step(21, 21.8f) : 1;
        float bob = .00135f * (p.LHip - p.RHip) * (1-reload);
        var rotation = new Basis(Vector3.Up, _pistol ? .42f : 1.37f)
            * new Basis(Vector3.Right, -.18f + .38f * inspect + .59f * reload + bob)
            * new Basis(Vector3.Back, .27f * inspect + -.21f * reload);
        var grip = _pistol ? new Vector3(.105f, .22f, -.518f) : new Vector3(.153f, .20f + bob*.2f, -.522f);
        grip.X -= .045f * reload;
        float outMag = Step(13.45f, 13.93f) - Step(14.15f, 14.56f);
        if (_pistol) grip.Z += .024f * outMag - .086f * (Step(14.55f,14.85f) - Step(15.21f,15.65f));
        grip.Y += .065f * inspect + .112f * reload;
        if (_pistol)
        {
            float swing = Mathf.SmoothStep(.32f, 1, draw);
            rotation = _stowed.Basis.Slerp(rotation, swing);
            var lifted = _stowed.Origin + Vector3.Up * (.29f * Mathf.SmoothStep(0, .4f, draw));
            grip = lifted.Lerp(grip, swing);
            grip.X += .075f * Mathf.Sin(swing * Mathf.Pi);
            grip.Z -= .22f * Mathf.Sin(swing * Mathf.Pi);
        }
        _weapon.Transform = spine * new Transform3D(rotation, grip).ScaledLocal(_gunScale);
        float rack = Step(14.86f, 15.08f) - Step(15.08f, 15.2f);
        _mag.Position = new Vector3(.04f*outMag, _pistol ? -.152f : -.215f, 0) * outMag;
        _bolt.Position = Vector3.Back * rack * (_pistol ? .091f : .125f);
        var support = _pistol ? new Vector3(-.099f, -.025f, -.043f) : new Vector3(0, .058f, -.296f);
        var mag = _mag.Position + new Vector3(-.055f, -.065f, _pistol ? 0 : -.154f);
        var bolt = _bolt.Position + new Vector3(-.081f, .133f, -.094f);
        support = support.Lerp(mag, Step(13, 13.45f) - Step(14.56f, 14.85f))
            .Lerp(bolt, Step(14.56f, 14.85f) - Step(15.21f, 15.65f));
        var left = (spine * new Vector3(-.37f, -.14f, -.15f)).Lerp(_weapon.Transform * support, Mathf.SmoothStep(.53f, 1, draw));
        _contacts = (left, _weapon.Position);
        PlaceHands();
    }

    private void PlaceHands()
    {
        if (_contacts is { } hands)
        {
            ReachPalm(_left, hands.Left, -1);
            ReachPalm(_right, hands.Right, 1);
        }
    }

    private (Vector3 Left, Vector3 Right)? _contacts;

    // Solve the triangle in skeleton space. The elbow pole points down and away from the ribs.
    private void ReachPalm(ArmChain arm, Vector3 target, int side)
    {
        var sk = _skel!;
        var shoulder = sk.GetBoneGlobalPose(arm.Upper).Origin;
        var delta = _model.AffineInverse() * target - shoulder;
        float a = arm.Length, b = arm.Palm.Length();
        float d = Mathf.Clamp(delta.Length(), .09f, a+b-.0001f);
        float along = (a*a - b*b + d*d) / (2*d);
        var axis = delta.Normalized();
        var pole = new Vector3(-side*.65f, -1, -.25f).Slide(axis).Normalized();
        var elbow = axis * along + pole * Mathf.Sqrt(Mathf.Max(0, a*a-along*along));
        void Aim(int index, Vector3 local, Vector3 direction)
        {
            var rest = sk.GetBoneGlobalRest(index).Basis.GetRotationQuaternion();
            var parent = sk.GetBoneGlobalPose(sk.GetBoneParent(index)).Basis.GetRotationQuaternion();
            var turn = new Quaternion(rest * local.Normalized(), direction.Normalized());
            sk.SetBonePoseRotation(index, (parent.Inverse() * turn * rest).Normalized());
        }
        Aim(arm.Upper, Vector3.Up, elbow);
        Aim(arm.Fore, arm.Palm, axis*d-elbow);
    }
}
