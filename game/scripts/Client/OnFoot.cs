using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;

namespace NightArtillery.Client;

/// <summary>
/// Where a person can stand inside the castle, in base-local metres (origin = base centre on the ground).
/// Matches <see cref="CastleModel"/>: the paved yard, the stairs up the west wall, the four wall walks
/// behind their battlements and the corner towers joining them. Cosmetic only: walking has no game rules.
/// </summary>
public static class CastleWalk
{
    /// <summary>Highest step a person climbs; anything higher blocks, any drop is fine.</summary>
    public const float MaxStep = 1.2f;
    private const float Walk = CastleModel.WallH;
    /// <summary>The breaches of the castle the player walks in: a person can climb over the stones there.</summary>
    public static CastleRuins? Ruins;
    private static readonly float YardEdge = CastleModel.Half - CastleModel.WallT / 2 - 0.35f;
    private static readonly float WalkInner = CastleModel.Half - CastleModel.WallT / 2 + 0.55f;
    private static readonly float WalkOuter = CastleModel.Half + CastleModel.WallT / 2 - 0.75f;
    private static readonly float WallRun = CastleModel.Half - CastleModel.TowerR + 0.6f;

    // Stairs: 8 steps along +z against the west wall (BuildYard).
    private const float StairX0 = -CastleModel.Half + 1.2f, StairX1 = -CastleModel.Half + 3.2f;
    private const float StairZ0 = 3.55f, StairDepth = 0.9f;
    private const int StairSteps = 8;
    private const float LandingZ0 = StairZ0 + (StairSteps - 1) * StairDepth - 0.45f, LandingZ1 = StairZ0 + StairSteps * StairDepth;

    /// <summary>Floor height at a point, or null where a person cannot stand (buildings, battlements, outside).</summary>
    /// <param name="from">Height the person comes from: the depot lies under the yard.</param>
    public static float? Floor(float x, float z, float from = 0)
    {
        bool below = from < -0.5f;
        if (DepotModel.OnStairs(x, z) && DepotModel.StairY(x) is var stair && (below || stair >= -MaxStep)) return stair;
        if (below) return DepotModel.InRoom(x, z) ? DepotModel.Floor : null;

        float ax = Mathf.Abs(x), az = Mathf.Abs(z);

        // Corner towers: a doorway on each side links the wall walks through the tower floor.
        var corner = new Vector2(Mathf.Sign(x) * CastleModel.Half, Mathf.Sign(z) * CastleModel.Half);
        if (new Vector2(x, z).DistanceTo(corner) < CastleModel.TowerR - 0.4f)
            return Ruins != null && Ruins.TopAt(x, z) < Walk - 0.7f ? (float)Ruins.TopAt(x, z) : Walk;

        // Stairs and the gap in the parapet at their top.
        if (x >= StairX0 && x <= StairX1 && z >= StairZ0 && z <= LandingZ1)
            return 1 + 0.95f * Mathf.Min(StairSteps - 1, Mathf.FloorToInt((z - StairZ0) / StairDepth));
        if (Ruins != null && Mathf.Max(ax, az) is var square && square > YardEdge && square <= WalkOuter && Mathf.Min(ax, az) <= WallRun)
        {
            var wall = ax > az ? x < 0 ? CastlePart.West : CastlePart.East : z < 0 ? CastlePart.North : CastlePart.South;
            float top = (float)Ruins.WallTop(wall, ax > az ? z : x);
            if (top < Walk - 0.7f) return top;
        }
        if (x < StairX0 && x > -WalkInner - 0.01f && z >= LandingZ0 && z <= LandingZ1)
            return Walk;

        // Wall walks between the inner parapet and the battlements; the gatehouse cuts the south one.
        bool onWestEast = ax >= WalkInner && ax <= WalkOuter && az <= WallRun;
        bool onNorthSouth = az >= WalkInner && az <= WalkOuter && ax <= WallRun && !(z > 0 && ax < 6.6f);
        if (onWestEast || onNorthSouth) return Walk;

        if (ax > YardEdge || az > YardEdge) return null;
        return Blocked(x, z) ? null : 0;
    }

    private static bool Blocked(float x, float z)
    {
        if (x * x + z * z < 6.2f * 6.2f) return true; // sandbag ring around the weapon
        if (InBox(x, z, -10.5f, -10.5f, 5.9f, 5.9f) || InBox(x, z, -10.5f, -17f, 2.2f, 1.4f)) return true; // keep and its back
        if (InBox(x, z, 0, CastleModel.Half - 1, 6.8f, 2.5f)) return true; // the gatehouse stands into the yard
        if (InBox(x, z, 11f, -11.5f, 4.3f, 3.6f)) return true; // hall
        if (InBox(x, z, -12f, -1f, 1.4f, 2.3f)) return true; // hay cart
        if (InBox(x, z, -12f, 12.5f, 2.6f, 3.2f)) return true; // barrels
        if (InBox(x, z, 13.6f, 11.6f, 3.2f, 4.2f)) return true; // crates
        if (InBox(x, z, (DepotModel.StairX0 + DepotModel.StairX1) / 2 + 0.3f, DepotModel.MidZ, 2.5f, 1.6f)) return true; // depot stairs and their parapet
        if (CastleModel.GarrisonBlocks(x, z, Ruins)) return true;
        foreach (var (cx, cz, hx, hz) in CastleModel.Props)
            if (InBox(x, z, cx, cz, hx, hz)) return true;
        foreach (var b in Braziers)
            if (new Vector2(x, z).DistanceSquaredTo(b) < 0.8f * 0.8f) return true;
        return false;
    }

    private static readonly Vector2[] Braziers = { new(-10, 9), new(10, 9), new(-4, -6.5f), new(13, 1), new(-18, 12), new(17.5f, -7.5f) };

    private static bool InBox(float x, float z, float cx, float cz, float hx, float hz) =>
        Mathf.Abs(x - cx) < hx && Mathf.Abs(z - cz) < hz;

    /// <summary>Moves from a point by a step, sliding along whatever blocks it.</summary>
    public static (Vector2 pos, float floor) Move(Vector2 from, float floor, Vector2 step)
    {
        foreach (var s in new[] { step, new Vector2(step.X, 0), new Vector2(0, step.Y) })
        {
            if (s.LengthSquared() < 1e-8f) continue;
            var to = from + s;
            if (Floor(to.X, to.Y, floor) is { } f && f - floor <= MaxStep) return (to, f);
        }
        return (from, floor);
    }

    /// <summary>
    /// Which solid the camera point (castle space) is in: 0 open air, otherwise an id for the ground, wall ring, a tower
    /// or a building. The on-foot camera stops in front of any solid the head is not itself inside.
    /// </summary>
    public static int SolidAt(Vector3 p)
    {
        const float Clear = 0.3f; // keep the lens off the stone
        if (p.Y < 0.15f) return 1;
        float ax = Mathf.Abs(p.X), az = Mathf.Abs(p.Z);
        var corner = new Vector2(Mathf.Sign(p.X) * CastleModel.Half, Mathf.Sign(p.Z) * CastleModel.Half);
        if (new Vector2(p.X, p.Z).DistanceTo(corner) < CastleModel.TowerR + Clear)
        {
            float top = Ruins != null && Ruins.TopAt(p.X, p.Z) is var t && t < CastleModel.TowerH ? (float)t : CastleModel.TowerH + 2;
            return p.Y < top ? 10 + (p.X < 0 ? 0 : 1) + (p.Z < 0 ? 0 : 2) : 0;
        }
        float ring = Mathf.Max(ax, az);
        if (ring > CastleModel.Half - CastleModel.WallT / 2 - Clear && ring < CastleModel.Half + CastleModel.WallT / 2 + Clear)
        {
            var wall = ax > az ? p.X < 0 ? CastlePart.West : CastlePart.East : p.Z < 0 ? CastlePart.North : CastlePart.South;
            float top = Ruins != null ? (float)Ruins.WallTop(wall, ax > az ? p.Z : p.X) : Walk;
            // A standing wall has a parapet above the walk; the camera may hang over a broken one
            if (top >= Walk - 0.7f) top = Walk + 1.3f;
            if (p.Y < top) return 2;
        }
        bool In(float cx, float cz, float hx, float hz, float h) =>
            Mathf.Abs(p.X - cx) < hx + Clear && Mathf.Abs(p.Z - cz) < hz + Clear && p.Y < h;
        if (In(-10.5f, -10.5f, 5.9f, 5.9f, 17f)) return 3; // keep
        if (In(0, CastleModel.Half - 1, 6.8f, 2.5f, 12f)) return 4; // gatehouse
        if (In(11f, -11.5f, 4.3f, 3.6f, 6.5f)) return 5; // hall
        return 0;
    }

    /// <summary>Where the player appears on leaving the gun: just south of the sandbags.</summary>
    public static readonly Vector2 Start = new(0, 7.4f);
}

/// <summary>The player as a person walking around their own castle, with a third-person camera.</summary>
public partial class OnFootWalker : Node3D
{
    private const float WalkSpeed = 3.2f, RunSpeed = 6.5f;
    private Soldier _man = null!;
    private MeshInstance3D _crate = null!;
    /// <summary>He has a crate from the depot in his hands.</summary>
    public bool Carrying;
    public bool AtDepot => _floor <= DepotModel.Floor && _pos.X > 8.5f;
    public bool AtGun => _floor > -0.5f && _floor < 1 && _pos.Length() < 8.5f;
    private Vector2 _pos = CastleWalk.Start;
    private float _floor, _shownFloor, _phase;
    public float Yaw;
    public float Pitch = -0.25f;
    public float Distance = 4.6f;
    public System.Func<Vector3> BaseOrigin = null!;
    public System.Func<bool> InputBlocked = () => false;

    public static OnFootWalker Create(Color team, Artillery.Core.PlayerLook look)
    {
        var w = new OnFootWalker { Name = "OnFoot", Visible = false };
        w._man = Soldier.Create(team, Outfit.Gunner, 0.37f, look);
        w._man.Armed = true;
        w.AddChild(w._man);
        w._man.AddChild(w._crate = AmmoView.CrateMesh());
        return w;
    }

    public void AddNameTag(string nick, Color team) => _man.AddChild(BaseView.NameTag(nick, team, new Vector3(0, 2.15f, 0)));

    /// <summary>For the others: where he stands relative to the castle, and where he faces.</summary>
    public (float X, float Z, float Floor, float Facing) Stance => (_pos.X, _pos.Y, _shownFloor, _man.Rotation.Y);

    public bool Active => Visible;

    public void Enter(float facing)
    {
        _pos = CastleWalk.Start;
        _floor = _shownFloor = 0;
        Yaw = facing;
        Visible = true;
        Place();
    }

    public void Leave() => Visible = false;

    /// <summary>Dev (screenshots): put the man somewhere directly.</summary>
    public void Teleport(Vector2 pos, float yaw, bool underground = false)
    {
        _pos = pos;
        _floor = _shownFloor = CastleWalk.Floor(pos.X, pos.Y, underground ? DepotModel.Floor : 0) ?? 0;
        Yaw = yaw;
        Place();
    }

    public void Look(Vector2 mouse, float sens)
    {
        Yaw += mouse.X * 0.0035f * sens;
        Pitch = Mathf.Clamp(Pitch - mouse.Y * 0.003f * sens, -1.1f, 0.45f);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        float dt = (float)delta;
        var input = Vector2.Zero;
        if (!InputBlocked())
        {
            if (Input.IsKeyPressed(Key.W)) input.Y -= 1;
            if (Input.IsKeyPressed(Key.S)) input.Y += 1;
            if (Input.IsKeyPressed(Key.A)) input.X -= 1;
            if (Input.IsKeyPressed(Key.D)) input.X += 1;
        }
        _man.Crate = _crate.Visible = Carrying;
        bool run = Input.IsKeyPressed(Key.Shift);
        if (input.LengthSquared() > 0)
        {
            // Camera-relative: forward is where the camera looks (azimuth convention: 0 = −Z, clockwise).
            var fwd = new Vector2(Mathf.Sin(Yaw), -Mathf.Cos(Yaw));
            var right = new Vector2(Mathf.Cos(Yaw), Mathf.Sin(Yaw));
            var dir = (fwd * -input.Y + right * input.X).Normalized();
            float speed = run ? RunSpeed : WalkSpeed;
            // Small sub-steps so fast frames cannot skip through a thin wall.
            var step = dir * speed * dt;
            int n = Mathf.Max(1, Mathf.CeilToInt(step.Length() / 0.25f));
            for (int i = 0; i < n; i++) (_pos, _floor) = CastleWalk.Move(_pos, _floor, step / n);
            _man.Rotation = new Vector3(0, Mathf.Atan2(-dir.X, -dir.Y), 0);
            float before = _phase;
            _phase += dt * speed * Mathf.Tau / (run ? 2.6f : 1.9f);
            if (Mathf.Floor(_phase / Mathf.Pi) != Mathf.Floor(before / Mathf.Pi)) // a boot comes down twice a stride
                Audio.Sfx.At(this, Audio.SoundBank.Step, _man.GlobalPosition, unitSize: 4, db: run ? -10 : -14, pitchJitter: 0.15f, maxDistance: 60);
            var gait = run ? Pose.Run(_phase) : Pose.Walk(_phase);
            _man.Snap(Carrying ? gait.WithArms(AmmoView.HoldCrate) : gait);
        }
        else
        {
            _man.Target = Carrying ? AmmoView.HoldCrate : Pose.Stand;
        }
        // The wall underfoot may just have been shot away
        if (CastleWalk.Floor(_pos.X, _pos.Y, _floor) is { } ground && ground < _floor) _floor = ground;
        // Climb smoothly, fall quickly.
        _shownFloor = _floor > _shownFloor
            ? Mathf.MoveToward(_shownFloor, _floor, dt * 6f)
            : Mathf.MoveToward(_shownFloor, _floor, dt * 14f);
        Place();
    }

    private void Place()
    {
        var origin = BaseOrigin();
        _man.GlobalPosition = origin + new Vector3(_pos.X, _shownFloor + 0.06f, _pos.Y);
    }

    /// <summary>Third-person camera pose: behind and above the man, looking past him.</summary>
    public (Vector3 from, Vector3 lookAt) CameraPose()
    {
        var head = _man.GlobalPosition + Vector3.Up * 1.6f;
        var look = new Vector3(Mathf.Sin(Yaw) * Mathf.Cos(Pitch), Mathf.Sin(Pitch), -Mathf.Cos(Yaw) * Mathf.Cos(Pitch));
        var from = head - look * Distance + Vector3.Up * 0.5f;
        var origin = BaseOrigin();
        if (_floor < -0.5f)
        {
            // Under the yard the camera must not leave through a wall
            for (float k = 0.05f; k <= 1; k += 0.05f)
                if (!DepotModel.Open(head.Lerp(from, k) - origin)) { from = head.Lerp(from, k - 0.05f); break; }
        }
        else
        {
            // Above ground it stops in front of walls, towers and buildings instead of looking through them
            int inside = CastleWalk.SolidAt(head - origin);
            for (float k = 0.05f; k <= 1; k += 0.05f)
                if (CastleWalk.SolidAt(head.Lerp(from, k) - origin) is var solid && solid != 0 && solid != inside)
                {
                    from = head.Lerp(from, Mathf.Max(0.1f, k - 0.05f));
                    break;
                }
        }
        return (from, head + look * 6);
    }
}

/// <summary>Someone else on foot, as their messages tell it: glides to the last known place, walking while it moves.</summary>
public partial class RemoteWalker : Node3D
{
    private Soldier _man = null!;
    private MeshInstance3D _crate = null!;
    private Vector3 _to;
    private float _facing, _phase;
    public int PlayerId { get; private set; }
    /// <summary>Seconds since the last message: a walker sends ten a second.</summary>
    public double Silent { get; private set; }

    public static RemoteWalker Create(string nick, int playerId, Color team, Artillery.Core.PlayerLook look)
    {
        var w = new RemoteWalker { PlayerId = playerId };
        w._man = Soldier.Create(team, Outfit.Gunner, 0.37f, look);
        w._man.Armed = true;
        w.AddChild(w._man);
        w._man.AddChild(w._crate = AmmoView.CrateMesh());
        w._man.AddChild(BaseView.NameTag(nick, team, new Vector3(0, 2.15f, 0)));
        return w;
    }

    public void Hear(Vector3 at, float facing, bool carrying)
    {
        bool first = _to == default;
        (_to, _facing, _crate.Visible, Silent) = (at, facing, carrying, 0);
        _man.Crate = carrying;
        if (first) _man.Position = at;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Silent += delta;
        var gap = _to - _man.Position;
        _man.Rotation = new Vector3(0, Mathf.LerpAngle(_man.Rotation.Y, _facing, Mathf.Min(1, dt * 12)), 0);
        if (new Vector2(gap.X, gap.Z).Length() > 0.05f)
        {
            _phase += dt * 3.2f * Mathf.Tau / 1.9f;
            var gait = Pose.Walk(_phase);
            _man.Snap(_crate.Visible ? gait.WithArms(AmmoView.HoldCrate) : gait);
        }
        else _man.Target = _crate.Visible ? AmmoView.HoldCrate : Pose.Stand;
        _man.Position = _man.Position.Lerp(_to, Mathf.Min(1, dt * 12));
    }
}
