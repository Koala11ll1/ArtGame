using System.Collections.Generic;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>
/// Ready ammunition on the weapon platform and the carrier travelling to the depot.
/// </summary>
public partial class AmmoView : Node3D
{
    private const float StrideRadians = Mathf.Tau / 1.6f;
    private Color _team;
    private PlayerLook _look;
    private WeaponId _weapon = (WeaponId)(-1);

    private int _shown = -1;
    private MeshInstance3D _crate = null!, _box = null!, _lid = null!;
    private MeshInstance3D[] _shells = [];
    private Soldier? _carrier;
    private MeshInstance3D? _load;
    private float _step;

    /// <summary>Signed penetration of a body sphere into the crate bounds.</summary>
    internal float CrateDepth(Vector3 world, float radius)
    {
        var box = _box.GetAabb();
        var point = _box.ToLocal(world);
        var closest = point.Clamp(box.Position,box.End);
        return radius - (world-_box.ToGlobal(closest)).Length();
    }

    public Vector3 At => _crate.Position;

    public static AmmoView Create(Color team, PlayerLook look)
    {
        var v = new AmmoView { Name = "Ammo", _team = team, _look = look };
        v._crate = new MeshInstance3D { Name = "Crate" };
        v.AddChild(v._crate);
        v._box = PropModels.Place(v._crate, "ammo_box", Vector3.Zero);
        v._lid = PropModels.Place(v._crate, "ammo_lid", Vector3.Zero);
        return v;
    }

    // A raised ready rack keeps the exposed round at the near edge.
    internal static Vector3 Station(WeaponRig rig)
    {
        if (rig.Weapon == WeaponId.Howitzer152) return new(0,.32f,3.96f);
        if (rig.Weapon == WeaponId.RocketLauncher) return new(0,1.52f,4.14f);
        var muzzle = rig.Pivot.Position * rig.Scale.X + rig.Pivot.Basis * rig.MuzzleLocal * rig.Scale.X;
        return new(1.82f, WeaponRig.Platform(muzzle.Y)+.39f,WeaponRig.MuzzleStepZ(muzzle.Z)-.88f);
    }

    private static int Rows(WeaponId id) => id switch
    {
        WeaponId.Howitzer152 => 2,
        WeaponId.RocketLauncher => 3,
        _ => 2
    };

    internal static float FeedHeight(WeaponId id) =>
        .1f + CrewView.RoundSize(id).Radius*(1+2.15f*(Rows(id)-1));

    private Node3D? _stand;
    private float _gap, _lastFeed;
    private int _columns;

    /// <param name="rounds">Shots left, the loaded one included.</param>
    /// <param name="taken">Rounds the loader has already carried off for the next shot.</param>
    /// <param name="trip">0..1 of a man's way to the depot and back; null when nobody is out.</param>
    public void Tick(WeaponRig rig, int rounds, int taken, float? trip, float dt, float feed = 1)
    {
        var w = rig.Weapon;
        if (w != _weapon) Build(w);
        _weapon = w;
        var station = Station(rig);
        _crate.Rotation = w == WeaponId.RocketLauncher ? Vector3.Zero : rig.Yaw.Rotation;
        _crate.Position = _crate.Basis * station;
        float height = station.Y - (w == WeaponId.RocketLauncher ? 1.29f : 0);
        _stand!.Scale = new(1,height,1);
        _stand.Position = new(_box.Position.X,-height,0);

        int visible = Mathf.Clamp(rounds * CrewView.RoundsPerShot(w) - taken, 0, _shells.Length);
        // A serpentine feed advances one slot after the loader clears the rack.
        if (visible != _shown || feed != _lastFeed)
        {
            _shown = visible;
            _lastFeed = feed;
            Vector3 Slot(int index)
            {
                int row = index / _columns, col = index % _columns;
                if ((row & 1) != 0) col = _columns-1-col;
                float sign = w == WeaponId.RocketLauncher ? 1 : -1;
                return new(sign*col*_gap,FeedHeight(w)-row*_gap,0);
            }
            for (int i = 0; i < _shells.Length; i++)
            {
                _shells[i].Visible = i < visible;
                if (i >= visible) continue;
                int slot = visible-1-i;
                _shells[i].Position = Slot(slot+1).Lerp(Slot(slot),feed);
            }
        }
        Carry(rig, trip, dt);
    }

    private void Build(WeaponId w)
    {
        foreach (var s in _shells) s.QueueFree();
        _shown = -1;
        var (r, length) = CrewView.RoundSize(w);
        int count = Balance.Weapon(w).Rounds * CrewView.RoundsPerShot(w);
        int rows = Rows(w);
        int perRow = _columns = count / rows;
        float gap = _gap = r * 2.15f, width = perRow * gap + 0.1f, height = rows * gap * 0.75f, depth = length + 0.14f;
        _stand?.QueueFree();
        _stand = new Node3D();
        _stand.AddChild(PropModels.Crate(new(width,1,depth), Vector3.Zero));
        _crate.AddChild(_stand);
        _box.Position = new((w == WeaponId.RocketLauncher ? 1 : -1)*(perRow-1)*gap/2,0,0);
        _box.Scale = PropModels.Fit("ammo_box", new Vector3(width + 0.06f, height + 0.06f, depth));
        // The lid lies behind it
        _lid.Scale = PropModels.Fit("ammo_lid", new Vector3(width, 0.05f, 0.3f));
        _lid.Position = new Vector3(_box.Position.X, 0.06f, -depth / 2 - 0.22f);

        _shells = new MeshInstance3D[count];
        for (int i = 0; i < count; i++)
        {
            _shells[i] = new MeshInstance3D
            {
                Mesh = CrewView.RoundMesh(w),
            };
            _crate.AddChild(_shells[i]);
        }
    }

    private void Carry(WeaponRig rig, float? trip, float dt, float feed = 1)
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
        var path = Path(new Vector3(At.X,0,At.Z));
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
        _carrier.Crate = _load!.Visible = back;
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
        var crate = PropModels.Crate(DepotModel.CrateSize * 0.75f, new Vector3(0, 0.85f, -0.48f));
        crate.Visible = false;
        return crate;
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
