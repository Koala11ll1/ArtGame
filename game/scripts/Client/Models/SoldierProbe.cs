using Godot;
using System.Linq;

namespace NightArtillery.Client.Models;

public partial class Soldier
{
    // Squad bind-space envelopes, transformed independently as the head and legs turn.
    internal System.Func<(float gap, float depth)> Probe()
    {
        if (!_model.IsEqualApprox(GlobalTransform.AffineInverse()*_skel!.GlobalTransform))
            throw new System.Exception("Rig space mismatch");
        var parts = _weapon.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>()
            .Select(m => (mesh: m, points: m.Mesh.GetFaces().Distinct().ToArray())).ToArray();
        if (parts.Length < 3) throw new System.Exception("Incomplete weapon");
        float Gap(ArmChain arm, Vector3 target) =>
            (_skel!.GlobalTransform * (_skel.GetBoneGlobalPose(arm.Hand) * PalmOffset)).DistanceTo(ToGlobal(target));
        return () =>
        {
            float gap = Armed && !Crate && _contacts is { } h
                ? Mathf.Max(Gap(_left, h.Left), Gap(_right, h.Right)) : 0;
            float depth = 0;
            void Box(Transform3D frame, Vector3 center, Vector3 extent)
            {
                var local = frame.AffineInverse() * _weapon.Transform;
                foreach (var (mesh, points) in parts)
                {
                    var xform = local * mesh.Transform;
                    foreach (var point in points)
                    {
                        var d = extent - (xform * point - center).Abs();
                        float deep = Mathf.Min(d.X, Mathf.Min(d.Y, d.Z));
                        depth = Mathf.Max(depth, deep);
                    }
                }
            }
            var spine = Frame(Joint.Torso);
            Box(spine, new(0,.19f,0), new(.275f,.31f,.35f));
            if (_packDepth > .5f) Box(spine, new(0,.34f,.374f), new(.29f,.253f,_packDepth-.485f));
            Box(Frame(Joint.Head), new(0,.196f,0), new(.3f,.23f,.31f));
            foreach (var arm in new[] {_left, _right})
            {
                var upper = _model * _skel!.GetBoneGlobalPose(arm.Upper);
                Box(upper, new(0,.15f,0), new(.109f,.14f,.11f));
            }
            foreach (var leg in new[] {Joint.ThighL, Joint.ThighR})
            {
                var bone = _bones[(int)leg];
                var thigh = _model * _skel!.GetBoneGlobalPose(bone.Index) * new Transform3D(new Basis(bone.Rest.Inverse()), Vector3.Zero);
                Box(thigh, new(0,-.17f,0), new(.128f,.205f,.126f));
            }
            return (gap, depth);
        };
    }
}
