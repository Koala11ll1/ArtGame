using System.Collections.Generic;
using System.Linq;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>
/// Infantry in the field: every squad the local player may see, as men on foot or as a truck. Looks only; where they are
/// comes from <see cref="MatchState.VisibleSquads"/>. The figures are the castle's sentries until the infantry gets its own.
/// </summary>
public partial class SquadView : Node3D
{
    private const float ShownWithin = 900;
    private const float StrideRadians = Mathf.Tau / 2.6f; // one full running cycle per 2.6 m

    private sealed class Man
    {
        public required Soldier Body;
        public Vector3 At;
        public float Phase;
        public bool Fell;
    }

    private sealed class Group
    {
        public required Node3D Root, Truck;
        public required Label3D? Tag;
        public required Man[] Men;
        public Vector3 TruckAt;
        public string Text = "";
    }

    private MatchState _match = null!;
    private int _me;
    private readonly Dictionary<int, Group> _groups = new();

    public static SquadView Create(MatchState match, int me) => new() { Name = "Squads", _match = match, _me = me };

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var seen = _match.VisibleSquads(_me).ToDictionary(q => q.Id);
        foreach (int id in _groups.Keys.Where(id => !seen.ContainsKey(id)).ToList())
        {
            // The fallen lie a little longer than the squad exists
            var root = _groups[id].Root;
            foreach (var m in _groups[id].Men) if (!m.Fell) m.Body.Visible = false;
            _groups[id].Truck.Visible = false;
            if (_groups[id].Tag is { } tag) tag.Visible = false;
            GetTree().CreateTimer(10).Timeout += () => { if (IsInstanceValid(root)) root.QueueFree(); };
            _groups.Remove(id);
        }
        foreach (var q in seen.Values)
        {
            if (!_groups.TryGetValue(q.Id, out var g)) _groups[q.Id] = g = Add(q);
            Show(q, g, dt);
        }
    }

    private Group Add(Squad q)
    {
        var owner = _match.Player(q.OwnerId);
        var colour = Battlefield.ColorOf(_match, owner);
        var root = new Node3D { Name = $"Squad_{q.Id}" };
        AddChild(root);
        var men = q.Men.Select((m, i) =>
        {
            var body = Soldier.Create(colour, Outfit.Sentry, q.Id * 3.7f + i * 1.9f, owner.Look);
            root.AddChild(body);
            // Whoever was dead before we saw the squad is not shown falling
            if (!m.Alive) body.Visible = false;
            return new Man { Body = body, At = Ground(m.Position), Phase = i * 1.3f, Fell = !m.Alive };
        }).ToArray();
        var truck = Truck(colour);
        root.AddChild(truck);
        Label3D? tag = null;
        if (_match.AreAllies(_me, q.OwnerId)) root.AddChild(tag = BaseView.NameTag("", colour, Vector3.Zero));
        return new Group { Root = root, Truck = truck, Tag = tag, Men = men, TruckAt = Ground(q.Position) };
    }

    private void Show(Squad q, Group g, float dt)
    {
        float follow = 1 - Mathf.Exp(-10 * dt); // snapshots come 10 times a second
        var middle = Ground(q.Position);
        bool near = GetViewport().GetCamera3D() is { } cam && cam.GlobalPosition.DistanceTo(middle) < ShownWithin;

        g.Truck.Visible = near && q.InTruck;
        var before = g.TruckAt;
        g.TruckAt = Ground(q.Position, g.TruckAt, follow);
        if (g.Truck.Visible && g.TruckAt.DistanceSquaredTo(before) > 1e-4f)
        {
            g.Truck.Position = g.TruckAt;
            var ahead = g.TruckAt + (g.TruckAt - before).Normalized() * 5;
            g.Truck.LookAtFromPosition(g.TruckAt, ahead with { Y = Height(ahead.X, ahead.Z) }, Vector3.Up);
        }

        // Under the walls they look at the castle: their target's, or mine when they are not on my side
        var target = q.SpotIndex >= 0 ? _match.EnemyAt(q.OwnerId, q.SpotIndex) : _match.Player(_me);
        for (int i = 0; i < g.Men.Length; i++)
        {
            var (m, view) = (q.Men[i], g.Men[i]);
            if (!m.Alive)
            {
                if (!view.Fell) Fall(view);
                continue;
            }
            var old = view.At;
            view.At = Ground(m.Position, view.At, follow);
            view.Body.Visible = near && !q.InTruck;
            if (!view.Body.Visible) continue;
            view.Body.Position = view.At;
            var step = (view.At - old) with { Y = 0 };
            float speed = step.Length() / Mathf.Max(dt, 1e-4f);
            if (speed > 0.6f)
            {
                view.Phase += step.Length() * StrideRadians;
                view.Body.Face(view.At + step);
                view.Body.Snap(Pose.Run(view.Phase));
            }
            else
            {
                if (q.State == SquadState.Assaulting && target != null) view.Body.Face(_match.SpotOf(target).Position.ToGd());
                view.Body.Target = q.State == SquadState.Assaulting && i % 2 == 0 ? Pose.Kneel : Pose.Guard;
            }
        }

        if (g.Tag == null) return;
        string text = $"{T(q.Def.Key)} {q.MenLeft}/{q.Men.Count}";
        if (text != g.Text) g.Tag.Text = g.Text = text;
        g.Tag.Position = g.TruckAt + Vector3.Up * 5;
    }

    private static void Fall(Man man)
    {
        man.Fell = true;
        var body = man.Body;
        if (!body.Visible) return;
        var fall = body.CreateTween();
        fall.TweenProperty(body, "rotation:x", -Mathf.Pi / 2, 0.5f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        fall.Parallel().TweenProperty(body, "position:y", body.Position.Y + 0.25f, 0.5f);
        fall.TweenInterval(8);
        fall.TweenCallback(Callable.From(() => body.Visible = false));
    }

    public void OnEvent(GameEvent e)
    {
        switch (e)
        {
            case SquadVolley v when _groups.TryGetValue(v.SquadId, out var g):
                foreach (var man in g.Men.Where(m => !m.Fell && m.Body.Visible))
                    if (GD.Randf() < 0.6f) Tracer(man.At + Vector3.Up * 1.4f, WallPoint(v.TargetId, man.At), GD.Randf() * 0.7f);
                break;
            case SquadHurt { ByGuards: true } h when _groups.TryGetValue(h.SquadId, out var g):
                Tracer(WallPoint(h.AttackerId, g.TruckAt) + Vector3.Up * 2, g.TruckAt + Vector3.Up, 0);
                break;
        }
    }

    /// <summary>Somewhere on the castle's wall on the side of this point.</summary>
    private Vector3 WallPoint(int playerId, Vector3 from)
    {
        var castle = _match.SpotOf(_match.Player(playerId)).Position.ToGd();
        var dir = ((from - castle) with { Y = 0 }).Normalized();
        return castle + dir * (float)Balance.WallHalf + new Vector3(GD.Randf() * 8 - 4, 3 + GD.Randf() * 4, GD.Randf() * 8 - 4);
    }

    private static readonly BoxMesh TracerMesh = new() { Size = new Vector3(0.06f, 0.06f, 5) };
    private static ShaderMaterial? _tracerMaterial;

    private void Tracer(Vector3 from, Vector3 to, float delay)
    {
        if (from.DistanceTo(to) < 6) return;
        var line = new MeshInstance3D
        {
            Mesh = TracerMesh, MaterialOverride = _tracerMaterial ??= Materials.Fx(new Color(1f, 0.75f, 0.35f), 5f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false,
        };
        AddChild(line);
        line.LookAtFromPosition(from, to, Vector3.Up);
        var t = line.CreateTween();
        t.TweenInterval(delay + 0.001f);
        t.TweenCallback(Callable.From(() =>
        {
            line.Visible = true;
            Audio.Sfx.At(this, Audio.SoundBank.Rifle, from, unitSize: 22, db: -6, pitchJitter: 0.12f, maxDistance: 1500);
        }));
        t.TweenProperty(line, "position", to, from.DistanceTo(to) / 400f);
        t.TweenCallback(Callable.From(line.QueueFree));
    }

    private float Height(double x, double z) => (float)_match.Map.Terrain.HeightAt(x, z);
    private Vector3 Ground(Vec2 p) => new((float)p.X, Height(p.X, p.Z), (float)p.Z);

    /// <summary>A step from <paramref name="old"/> towards the point, on the ground.</summary>
    private Vector3 Ground(Vec2 p, Vector3 old, float share)
    {
        float x = Mathf.Lerp(old.X, (float)p.X, share), z = Mathf.Lerp(old.Z, (float)p.Z, share);
        return new Vector3(x, Height(x, z), z);
    }

    /// <summary>Lorry with a canvas top, front to −Z. Placeholder made of boxes.</summary>
    private static Node3D Truck(Color team)
    {
        var truck = new Node3D { Name = "Truck", Visible = false };
        var paint = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.19f, 0.12f), Roughness = 0.8f };
        var canvas = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.27f, 0.2f).Lerp(team, 0.12f), Roughness = 1f };
        var rubber = new StandardMaterial3D { AlbedoColor = new Color(0.04f, 0.04f, 0.04f), Roughness = 0.95f };
        void Box(Vector3 size, Vector3 at, Material m) => truck.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = m });
        Box(new(2.2f, 0.3f, 6.4f), new(0, 0.95f, 0), paint);
        Box(new(2.2f, 1.5f, 1.5f), new(0, 1.8f, -1.6f), paint); // cab
        Box(new(1.8f, 0.8f, 1.2f), new(0, 1.45f, -2.9f), paint); // bonnet
        Box(new(2.4f, 1.8f, 3.8f), new(0, 2.0f, 1.3f), canvas);
        foreach (float z in new[] { -2.5f, 1.1f, 2.3f })
            foreach (float x in new[] { -1.05f, 1.05f })
                truck.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 0.35f, RadialSegments = 14 },
                    Position = new Vector3(x, 0.5f, z), Rotation = new Vector3(0, 0, Mathf.Pi / 2), MaterialOverride = rubber,
                });
        return truck;
    }
}
