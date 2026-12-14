using System.Collections.Generic;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>
/// The open ammunition crate at the gun (castle space). It lies where it was put down and does not turn with the
/// gun; its rounds run out. Also shows the man on his way to the depot and back.
/// </summary>
public partial class AmmoView : Node3D
{
    /// <summary>Close to the middle and low: the howitzer's trail legs pass over it.</summary>
    private const float Radius = 3.0f;
    private const float StrideRadians = Mathf.Tau / 1.6f;
    private Color _team;
    private PlayerLook _look;
    private WeaponId _weapon = (WeaponId)(-1);
    private Vector3 _base = Vector3.Inf;
    private int _rounds, _shown = -1;
    private MeshInstance3D _crate = null!;
    private MeshInstance3D[] _shells = [];
    private Soldier? _carrier;
    private MeshInstance3D? _load;
    private float _step;

    /// <summary>The open crate's centre on the ground.</summary>
    public Vector3 At => _crate.Position;

    public static AmmoView Create(Color team, PlayerLook look)
    {
        var v = new AmmoView { Name = "Ammo", _team = team, _look = look };
        v._crate = new MeshInstance3D { Name = "Crate" };
        v.AddChild(v._crate);
        return v;
    }

    /// <summary>A step behind the loader when the gun points at this azimuth.</summary>
    private static Vector3 SpotFor(WeaponId w, float azimuth) => w == WeaponId.RocketLauncher
        ? new Vector3(-Radius, 0, 1.2f) // the trailer never turns
        : new Vector3(-Mathf.Sin(Mathf.DegToRad(55)), 0, Mathf.Cos(Mathf.DegToRad(55))).Rotated(Vector3.Up, -azimuth) * Radius;

    /// <param name="rounds">Shots left, the loaded one included.</param>
    /// <param name="taken">Rounds the loader has already carried off for the next shot.</param>
    /// <param name="trip">0..1 of a man's way to the depot and back; null when nobody is out.</param>
    public void Tick(WeaponRig rig, int rounds, int taken, float? trip, float dt)
    {
        var w = rig.Weapon;
        bool moved = !_base.IsEqualApprox(GlobalPosition);
        if (moved || w != _weapon || rounds > _rounds + 1) // a new crate; one more is only the server's correction
        {
            // A fresh base is laid out facing the middle of the map, like its gun; later crates go where the gun points now
            _crate.Position = SpotFor(w, moved ? Mathf.Atan2(-GlobalPosition.X, GlobalPosition.Z) : -rig.Yaw.Rotation.Y);
            _crate.Rotation = new Vector3(0, Mathf.Atan2(_crate.Position.X, _crate.Position.Z), 0);
            if (w != _weapon) Build(w);
            (_base, _weapon) = (GlobalPosition, w);
        }
        _rounds = rounds;
        int visible = Mathf.Clamp(rounds * CrewView.RoundsPerShot(w) - taken, 0, _shells.Length);
        if (visible != _shown)
        {
            _shown = visible;
            for (int i = 0; i < _shells.Length; i++) _shells[i].Visible = i < visible;
        }
        Carry(rig, trip, dt);
    }

    private void Build(WeaponId w)
    {
        foreach (var s in _shells) s.QueueFree();
        _shown = -1;
        var (r, length) = CrewView.RoundSize(w);
        int count = Balance.Weapon(w).Rounds * CrewView.RoundsPerShot(w);
        int rows = w switch { WeaponId.Howitzer152 => 1, WeaponId.RocketLauncher => 3, _ => 2 };
        int perRow = count / rows;
        float gap = r * 2.15f, width = perRow * gap + 0.1f, height = rows * gap * 0.75f, depth = length + 0.14f, y = 0.06f + height / 2;
        var b = new MeshBuilder();
        b.Box("wood", new Vector3(0, 0.08f, 0), new Vector3(width, 0.04f, depth));
        foreach (int side in new[] { -1, 1 })
        {
            b.Box("wood", new Vector3(0, y, side * depth / 2), new Vector3(width + 0.06f, height, 0.04f), bottom: true);
            b.Box("wood", new Vector3(side * width / 2, y, 0), new Vector3(0.04f, height, depth), bottom: true);
            b.Box("wood_dark", new Vector3(side * width * 0.36f, y, side * (depth / 2 + 0.03f)), new Vector3(0.08f, height, 0.04f), bottom: true);
        }
        // The lid lies behind it
        b.Box("wood_dark", new Vector3(0, 0.09f, depth / 2 + 0.22f), new Vector3(width, 0.04f, 0.3f), bottom: true);
        _crate.Mesh = b.Build(Materials.All);

        _shells = new MeshInstance3D[count];
        for (int i = 0; i < count; i++)
        {
            _shells[i] = new MeshInstance3D
            {
                Mesh = CrewView.RoundMesh(w),
                Position = new Vector3((i % perRow - (perRow - 1) / 2f) * gap, 0.1f + r + i / perRow * gap * 0.95f, 0),
            };
            _crate.AddChild(_shells[i]);
        }
    }

    private void Carry(WeaponRig rig, float? trip, float dt)
    {
        if (trip is not { } t)
        {
            if (_carrier != null) _carrier.Visible = false;
            return;
        }
        if (_carrier == null)
        {
            _carrier = Soldier.Create(_team, Outfit.Gunner, 1.9f, _look);
            _carrier.Visible = false;
            AddChild(_carrier);
            _carrier.AddChild(_load = CrateMesh());
        }
        // There by 46%, a moment at the stacks, back with the crate; he puts it down where the gun points now
        const float oneWay = 0.46f;
        bool back = t > 0.5f;
        var path = Path(back ? SpotFor(rig.Weapon, -rig.Yaw.Rotation.Y) : At);
        float total = 0;
        for (int i = 1; i < path.Count; i++) total += path[i].DistanceTo(path[i - 1]);
        float way = total * Mathf.Min(1, (back ? 1 - t : t) / oneWay);
        var at = path[^1];
        for (int i = 1; i < path.Count; i++)
        {
            float leg = path[i].DistanceTo(path[i - 1]);
            if (way <= leg) { at = path[i - 1].Lerp(path[i], way / Mathf.Max(leg, 1e-4f)); break; }
            way -= leg;
        }

        bool appears = !_carrier.Visible;
        _carrier.Visible = true;
        var move = at - _carrier.Position;
        _carrier.Position = at;
        _load!.Visible = back;
        move.Y = 0;
        if (!appears && move.LengthSquared() > 1e-8f)
        {
            _carrier.Rotation = new Vector3(0, Mathf.LerpAngle(_carrier.Rotation.Y, Mathf.Atan2(-move.X, -move.Z), 1 - Mathf.Exp(-12 * dt)), 0);
            _step += move.Length() * StrideRadians;
            _carrier.Snap(back ? Pose.Walk(_step).WithArms(HoldCrate) : Pose.Walk(_step));
        }
        else _carrier.Target = back ? HoldCrate : t > 0.4f ? Pose.PickUp : Pose.Stand;
    }

    public static readonly Pose HoldCrate = Pose.Stand.Reach(new Vector3(-0.3f, 1.0f, -0.35f), new Vector3(0.3f, 1.0f, -0.35f));

    /// <summary>A closed crate held in front of the chest (soldier space), for <see cref="HoldCrate"/>.</summary>
    public static MeshInstance3D CrateMesh()
    {
        var b = new MeshBuilder();
        DepotModel.Crate(b, Vector3.Zero);
        return new MeshInstance3D { Mesh = b.Build(Materials.All), Position = new Vector3(0, 0.85f, -0.48f), Scale = Vector3.One * 0.75f, Visible = false };
    }

    /// <summary>From the crate around the gun to the gap in the sandbags, across the yard and down.</summary>
    private static List<Vector3> Path(Vector3 from)
    {
        const float ring = 4.2f;
        var path = new List<Vector3> { from };
        float a = Mathf.Atan2(from.X, from.Z); // 0 = south, where the gap is
        int n = Mathf.CeilToInt(Mathf.Abs(a) / 0.35f);
        for (int i = n; i >= 0; i--)
        {
            float k = n == 0 ? 0 : a * i / n;
            path.Add(new Vector3(Mathf.Sin(k), 0, Mathf.Cos(k)) * ring);
        }
        path.Add(new Vector3(0, 0, 7.5f));
        path.Add(new Vector3(DepotModel.StairX0 - 0.7f, 0, DepotModel.MidZ));
        path.Add(new Vector3(DepotModel.StairX0, 0, DepotModel.MidZ));
        path.Add(new Vector3(DepotModel.StairX1, DepotModel.Floor, DepotModel.MidZ));
        path.Add(DepotModel.Pick);
        return path;
    }
}
