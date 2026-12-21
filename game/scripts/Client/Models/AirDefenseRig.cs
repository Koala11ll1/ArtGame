using Godot;

namespace NightArtillery.Client.Models;

public partial class AirDefenseRig : Node3D
{
    public const float BurstDelay = .16f;
    private const float TurnTime = .09f;
    public int Level { get; private set; }
    public Node3D Turret { get; private set; } = null!;
    public Node3D Barrels { get; private set; } = null!;

    public static AirDefenseRig Create(int level)
    {
        var rig = new AirDefenseRig
        {
            Level = level,
            Position = new Vector3(CastleModel.Half, CastleModel.DefenseHeight, CastleModel.Half),
        };
        var model = GD.Load<PackedScene>($"res://assets/props/garrison/ad_{level}.glb").Instantiate<Node3D>();
        rig.AddChild(model);
        foreach (MeshInstance3D part in model.FindChildren("*", nameof(MeshInstance3D), true, false))
            for (int i = 0; i < part.Mesh.GetSurfaceCount(); i++)
                if (part.Mesh.SurfaceGetMaterial(i)?.ResourceName is { } slot &&
                    slot is "steel" or "metal_dark" or "brass" or "metal" or "metal_tan")
                    part.SetSurfaceOverrideMaterial(i, Materials.Get(slot));
        rig.Turret = model.GetNode<Node3D>("Turret");
        rig.Barrels = model.GetNode<Node3D>("Barrels");
        rig.Barrels.Owner = null;
        rig.Barrels.Reparent(rig.Turret, false);
        rig.Barrels.Position = Vector3.Up * (1.2f + .34f * level);
        rig.Barrels.Rotation = Vector3.Right * .55f;
        rig.Turret.Rotation = Vector3.Up * -.85f;
        return rig;
    }

    public void Fire(Vector3 point)
    {
        var dir = (point - Barrels.GlobalPosition).Normalized();
        float yaw = Turret.Rotation.Y;
        var turn = CreateTween();
        turn.TweenProperty(Turret, "rotation:y", yaw + Mathf.AngleDifference(yaw, Mathf.Atan2(-dir.X, -dir.Z)), TurnTime);
        turn.Parallel().TweenProperty(Barrels, "rotation:x", Mathf.Asin(dir.Y), TurnTime);
        turn.TweenCallback(Callable.From(() =>
        {
            var tracer = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(.105f, .105f, 4) },
                MaterialOverride = Materials.Fx(new Color(1, .72f, .25f), 5),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(tracer);
            tracer.GlobalPosition = Barrels.GlobalPosition + dir * 4;
            tracer.LookAt(point, Mathf.Abs(dir.Y) > .999f ? Vector3.Right : Vector3.Up);
            var shot = tracer.CreateTween();
            shot.TweenProperty(tracer, "global_position", point, BurstDelay - TurnTime);
            shot.TweenCallback(Callable.From(tracer.QueueFree));
        }));
    }
}
