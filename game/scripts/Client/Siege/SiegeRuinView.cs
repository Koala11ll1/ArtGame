using System;
using System.Collections.Generic;
using System.Linq;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;

namespace NightArtillery.Client.Siege;

/// <summary>
/// How a castle comes apart: stairs and round towers drawn part by part, roofs, spires, lamps and banners that go with
/// what carried them, pieces that fly and the rubble they leave.
/// </summary>
public partial class SiegeMapView
{
    // ───────────── Parts of stairs and towers ─────────────

    private void DrawShell(MeshBuilder b, PartOf p, float built = 1)
    {
        switch (p.Kind)
        {
            case ShapeKind.Flight: Stair(b, _p.Flights[p.Shape], p.Sub); break;
            case ShapeKind.Round: Tower(b, _p.Rounds[p.Shape], p.Sub, built); break;
            default: Tread(b, _p.Spirals[p.Shape], p.Sub); break;
        }
    }

    private static void Stair(MeshBuilder b, Flight f, int part)
    {
        if (f.Ladder) { Ladder(b, f); return; }
        bool x = f.Up is Climb.East or Climb.West, back = f.Up is Climb.West or Climb.North;
        double run = x ? f.X1 - f.X0 : f.Z1 - f.Z0;
        int n = (int)Math.Round((f.Y1 - f.Y0) / 0.23), parts = ArenaWorld.PartsOf(f);
        for (int i = n * part / parts; i < n * (part + 1) / parts; i++)
        {
            // Step 0 is at the foot
            double a = run * i / n, c = run * (i + 1) / n;
            if (back) (a, c) = (run - c, run - a);
            double x0 = f.X0, x1 = f.X1, z0 = f.Z0, z1 = f.Z1;
            if (x) (x0, x1) = (f.X0 + a, f.X0 + c);
            else (z0, z1) = (f.Z0 + a, f.Z0 + c);
            double top = f.HeightAt((x0 + x1) / 2, (z0 + z1) / 2);
            b.Masonry("paving", V(x0, f.Filled ? f.Y0 : Math.Max(f.Y0, top - Flight.Thickness), z0), V(x1, top, z1));
        }
    }

    private static void Tread(MeshBuilder b, Spiral s, int part)
    {
        const int steps = 3;
        bool landing = part == s.Turns * ArenaWorld.PartsPerTurn;
        double turn = Math.Tau / ArenaWorld.PartsPerTurn, from = s.Angle0 + turn * part;
        int n = landing ? 4 : steps;
        double step = landing ? Math.Tau * Spiral.Landing / n : turn / n;
        for (int i = 0; i < n; i++)
        {
            double a0 = from + step * i, a1 = a0 + step, y = landing ? s.Top : s.Y0 + s.Pitch * (part + (i + 0.5) / steps) / ArenaWorld.PartsPerTurn;
            Vector3 P(double a, double r) => V(s.X + Math.Cos(a) * r, y, s.Z + Math.Sin(a) * r);
            Vector3 i0 = P(a0, s.Inner), i1 = P(a1, s.Inner), o0 = P(a0, s.Outer), o1 = P(a1, s.Outer), d = Vector3.Down * (float)Spiral.Thickness;
            float w = (float)(s.Outer - s.Inner), l = (float)((a1 - a0) * s.Outer);
            b.Quad("paving", i0, i1, o1, o0, new(0, 0), new(0, l / 2), new(w, l), new(w, 0));
            b.Quad("stone_dark", o0 + d, o1 + d, i1 + d, i0 + d, new(w, 9), new(w, 9 + l), new(0, 9 + l), new(0, 9));
            b.Quad("stone_dark", i0 + d, i0, o0, o0 + d, new(0, 9), new(0, 9.35f), new(w, 9.35f), new(w, 9));
            b.Quad("stone_dark", o1 + d, o1, i1, i1 + d, new(0, 9), new(0, 9.35f), new(w, 9.35f), new(w, 9));
        }
    }

    private static void Tower(MeshBuilder b, RoundWall r, int part, float built)
    {
        int sectors = ArenaWorld.SectorsOf(r), rows = ArenaWorld.RowsOf(r), s = part % sectors, k = part / sectors;
        double y0 = r.Y0 + (r.Y1 - r.Y0) * k / rows, y1 = y0 + (r.Y1 - r.Y0) / rows * built;
        double from = ArenaWorld.StartOf(r) + Math.Tau * s / sectors, to = from + Math.Tau / sectors;
        if (r.DoorSills.Length == 0 || s != 0)
        {
            Arc(b, r, from, from, to, to, y0, y1, sectors > 1);
            return;
        }
        // The doorways are in the middle of the first sector; their jambs are parallel
        double inner = Math.Asin(RoundWall.DoorHalf / r.Inner), outer = Math.Asin(RoundWall.DoorHalf / r.Outer);
        Arc(b, r, from, from, r.DoorAngle - inner, r.DoorAngle - outer, y0, y1, true);
        Arc(b, r, r.DoorAngle + inner, r.DoorAngle + outer, to, to, y0, y1, true);
        double low = y0;
        foreach (double sill in r.DoorSills.Append(double.MaxValue))
        {
            double high = Math.Min(sill, y1);
            if (high > low + 0.01) Arc(b, r, r.DoorAngle - inner, r.DoorAngle - outer, r.DoorAngle + inner, r.DoorAngle + outer, low, high, false);
            low = Math.Max(low, Math.Min(y1, sill + RoundWall.DoorHeight));
        }
    }

    /// <summary>A piece of a round wall between two directions, which may differ on its inner and its outer face.</summary>
    private static void Arc(MeshBuilder b, RoundWall r, double fromIn, double fromOut, double toIn, double toOut, double y0, double y1, bool ends)
    {
        int n = Math.Max(1, (int)Math.Ceiling((toOut - fromOut) / 0.23));
        Vector3 P(double a, double rad, double y) => V(r.X + Math.Cos(a) * rad, y, r.Z + Math.Sin(a) * rad);
        float v0 = (float)y0 + 2, v1 = (float)y1 + 2, wide = (float)(r.Outer - r.Inner);
        for (int i = 0; i < n; i++)
        {
            double o0 = fromOut + (toOut - fromOut) * i / n, o1 = fromOut + (toOut - fromOut) * (i + 1) / n, i0 = fromIn + (toIn - fromIn) * i / n, i1 = fromIn + (toIn - fromIn) * (i + 1) / n;
            float u0 = (float)(o0 * r.Outer), u1 = (float)(o1 * r.Outer);
            b.Quad("stone", P(o1, r.Outer, y0), P(o0, r.Outer, y0), P(o0, r.Outer, y1), P(o1, r.Outer, y1), new(u1, v0), new(u0, v0), new(u0, v1), new(u1, v1));
            if (r.Inner > 0) b.Quad("stone", P(i0, r.Inner, y0), P(i1, r.Inner, y0), P(i1, r.Inner, y1), P(i0, r.Inner, y1), new(u0, v0), new(u1, v0), new(u1, v1), new(u0, v1));
            b.Quad("stone_dark", P(i0, r.Inner, y1), P(i1, r.Inner, y1), P(o1, r.Outer, y1), P(o0, r.Outer, y1), new(u0, 9), new(u1, 9), new(u1, 9 + wide), new(u0, 9 + wide));
            b.Quad("stone_dark", P(o0, r.Outer, y0), P(o1, r.Outer, y0), P(i1, r.Inner, y0), P(i0, r.Inner, y0), new(u0, 9 + wide), new(u1, 9 + wide), new(u1, 9), new(u0, 9));
        }
        if (!ends) return;
        float h = (float)(y1 - y0);
        b.Quad("stone_dark", P(toOut, r.Outer, y0), P(toIn, r.Inner, y0), P(toIn, r.Inner, y1), P(toOut, r.Outer, y1), new(0, 9), new(wide, 9), new(wide, 9 + h), new(0, 9 + h));
        b.Quad("stone_dark", P(fromIn, r.Inner, y0), P(fromOut, r.Outer, y0), P(fromOut, r.Outer, y1), P(fromIn, r.Inner, y1), new(0, 9), new(wide, 9), new(wide, 9 + h), new(0, 9 + h));
    }

    /// <summary>A floor or a step that took a hit: slabs broken out of its top.</summary>
    private static void Cracked(MeshBuilder b, int index, Block k)
    {
        var rng = new Random(index);
        Vector3 min = k.Min.ToGd(), size = k.Size.ToGd();
        int nx = Math.Max(1, Mathf.RoundToInt(size.X / 0.9f)), nz = Math.Max(1, Mathf.RoundToInt(size.Z / 0.9f));
        string mat = MaterialOf(k.Stuff);
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
                b.Masonry(rng.Next(3) == 0 ? mat == "wood" ? "wood_dark" : "stone_dark" : mat, min + new Vector3(size.X * i / nx, 0, size.Z * j / nz),
                    min + new Vector3(size.X * (i + 1) / nx, size.Y - (float)rng.NextDouble() * 0.12f, size.Z * (j + 1) / nz));
    }

    // ───────────── What the building carries ─────────────

    /// <summary>A roof, a spire, a banner or a lamp: there while most of what bears it stands.</summary>
    private sealed class Ornament
    {
        public required Node3D Node;
        public required int[] By;
        public bool Falls, Gone;
        public float Speed, For;
    }

    private readonly Dictionary<int, List<Ornament>> _ornaments = new();
    private readonly List<Ornament> _falling = new();
    /// <summary>Where new meshes and lights go; not this node while an ornament is being made.</summary>
    private Node3D? _on;
    private Node3D Here => _on ?? this;

    /// <summary>Whatever <paramref name="make"/> draws goes away with the blocks that bear it; with none, it stays for ever.</summary>
    /// <param name="falls">It comes down before the eyes; small things and lights just go out.</param>
    private void Borne(int[] by, bool falls, Action make)
    {
        if (by.Length == 0) { make(); return; }
        var o = new Ornament { Node = new Node3D(), By = by, Falls = falls };
        AddChild(o.Node);
        _on = o.Node;
        make();
        _on = null;
        foreach (int i in by)
        {
            if (!_ornaments.TryGetValue(i, out var list)) _ornaments[i] = list = new();
            list.Add(o);
        }
        // Joined in the middle of a battle
        o.Gone = Lost(o);
        o.Node.Visible = !o.Gone;
    }

    private bool Lost(Ornament o) => o.By.Count(_p.Stands) * 2 < o.By.Length;

    /// <summary>The breakable blocks that reach into a box; none when the ground is there too.</summary>
    private int[] Bearers(Vec3 min, Vec3 max)
    {
        var found = new List<int>();
        for (int i = 0; i < _p.Blocks.Count; i++)
        {
            var b = _p.Blocks[i];
            if (b.Soft || b.Min.X > max.X || b.Max.X < min.X || b.Min.Y > max.Y || b.Max.Y < min.Y || b.Min.Z > max.Z || b.Max.Z < min.Z) continue;
            if (b.Strength <= 0) return [];
            found.Add(i);
        }
        return found.ToArray();
    }

    private int[] Around(Vec3 p, double reach) => Bearers(p - new Vec3(reach, reach, reach), p + new Vec3(reach, reach, reach));

    /// <summary>What lies right under a rectangle, or a little lower.</summary>
    private int[] Below(double x0, double z0, double x1, double z1, double y)
    {
        double ix = Math.Min(0.6, (x1 - x0) / 4), iz = Math.Min(0.6, (z1 - z0) / 4);
        foreach (double deep in new[] { 0.3, 1.5, 4.5 })
            if (Bearers(new(x0 + ix, y - deep, z0 + iz), new(x1 - ix, y - 0.02, z1 - iz)) is { Length: > 0 } by) return by;
        return [];
    }

    /// <summary>The ceiling over a point, for what hangs from it.</summary>
    private int[] Above(Vec3 p) => _p.Ray(p, new(0, 1, 0), 20) is { Block: >= 0 } hit && _p.Blocks[hit.Block].Strength > 0 ? [hit.Block] : [];

    private void Loosen(int block)
    {
        if (!_ornaments.TryGetValue(block, out var list)) return;
        foreach (var o in list)
        {
            bool gone = Lost(o);
            if (gone == o.Gone) continue;
            (o.Gone, o.Speed, o.For) = (gone, 0, 0);
            _falling.Remove(o);
            if (gone && o.Falls) { _falling.Add(o); continue; }
            (o.Node.Visible, o.Node.Position, o.Node.Rotation) = (!gone, Vector3.Zero, Vector3.Zero);
        }
    }

    // ───────────── Pieces and dust ─────────────

    private const int Pieces = 110, PiecesAFrame = 36;
    private readonly (MeshInstance3D Mesh, Vector3 Speed, Vector3 Spin, float Floor, float Left)[] _pieces = new (MeshInstance3D, Vector3, Vector3, float, float)[Pieces];
    private int _piece, _thrown, _fell;
    private Vector3 _fellAt;
    /// <summary>Told once a frame where parts of the castle came down, and how many.</summary>
    public Action<Vector3, int>? Crumbled;
    /// <summary>Told where dust rises.</summary>
    public Action<Vector3>? Dust;

    private void Shatter(int block)
    {
        var k = _p.Blocks[block];
        if (!k.Frame && !k.Repairable) return;
        _fell++;
        _fellAt += k.Middle.ToGd();
        if (_fell % 4 == 1) Dust?.Invoke(k.Middle.ToGd());
        if (GetViewport()?.GetCamera3D() is { } cam && cam.GlobalPosition.DistanceTo(ToGlobal(k.Middle.ToGd())) > 90) return;
        Vector3 size = k.Size.ToGd();
        string mat = k.Stuff is Stuff.Planks or Stuff.Gate or Stuff.Palisade or Stuff.Trunk or Stuff.Beam ? "wood_dark" : Plastered(k) ? "plaster" : "stone";
        for (int i = 0; i < 3 && _thrown < PiecesAFrame; i++, _thrown++)
        {
            ref var p = ref _pieces[_piece++ % Pieces];
            if (p.Mesh == null) AddChild(p.Mesh = new MeshInstance3D { Mesh = new BoxMesh(), VisibilityRangeEnd = 110 });
            var at = k.Min.ToGd() + size * new Vector3(GD.Randf(), GD.Randf(), GD.Randf());
            p.Mesh.MaterialOverride = Mats[mat];
            p.Mesh.Scale = new Vector3(Mathf.Clamp(size.X * 0.4f, 0.2f, 1.3f), Mathf.Clamp(size.Y * 0.4f, 0.2f, 0.9f), Mathf.Clamp(size.Z * 0.4f, 0.2f, 1.3f)) * (0.6f + GD.Randf() * 0.5f);
            p.Mesh.Position = at;
            p.Mesh.Visible = true;
            p.Speed = new Vector3(GD.Randf() - 0.5f, GD.Randf() * 0.5f, GD.Randf() - 0.5f) * 5;
            p.Spin = new Vector3(GD.Randf() - 0.5f, GD.Randf() - 0.5f, GD.Randf() - 0.5f) * 6;
            p.Floor = (float)_p.FloorAt(at.X, at.Z, at.Y);
            p.Left = 5 + GD.Randf() * 3;
        }
    }

    /// <summary>What lay on a floor that is gone now falls on.</summary>
    private void Sag()
    {
        foreach (var h in _hanging.Values)
        {
            if (!h.Falling && !h.Lies) continue;
            float half = (float)h.Block.Size.Y / 2, floor = (float)_p.FloorAt(h.Rest.X, h.Rest.Z, h.Floor.Y - half + 0.05) + half;
            if (floor > h.Floor.Y - 0.05f) continue;
            h.Floor.Y = floor;
            if (h.Lies) (h.Falling, h.Lies, h.Speed) = (true, false, 0);
        }
        for (int i = 0; i < Pieces; i++)
        {
            ref var p = ref _pieces[i];
            if (p.Mesh is not { Visible: true }) continue;
            var at = p.Mesh.Position;
            float floor = (float)_p.FloorAt(at.X, at.Z, p.Floor + 0.05);
            if (floor > p.Floor - 0.05f) continue;
            p.Floor = floor;
            if (p.Speed == Vector3.Zero) p.Speed = Vector3.Down * 0.1f;
        }
    }

    private void Tumble(float dt)
    {
        if (_fell > 0)
        {
            Crumbled?.Invoke(_fellAt / _fell, _fell);
            Sag();
        }
        (_fell, _thrown, _fellAt) = (0, 0, Vector3.Zero);
        for (int i = 0; i < Pieces; i++)
        {
            ref var p = ref _pieces[i];
            if (p.Mesh is not { Visible: true }) continue;
            if ((p.Left -= dt) < 0) { p.Mesh.Visible = false; continue; }
            float low = p.Floor + p.Mesh.Scale.Y * 0.4f;
            if (p.Speed == Vector3.Zero)
            {
                // Sinks into the rubble at the end
                if (p.Left < 1) p.Mesh.Position += Vector3.Down * dt;
                continue;
            }
            p.Speed += Vector3.Down * (float)Balance.BodyGravity * dt;
            var at = p.Mesh.Position + p.Speed * dt;
            p.Mesh.Rotation += p.Spin * dt;
            if (at.Y < low)
            {
                at.Y = low;
                p.Speed = p.Speed.Y < -4 ? new Vector3(p.Speed.X * 0.5f, -p.Speed.Y * 0.2f, p.Speed.Z * 0.5f) : Vector3.Zero;
                p.Spin *= 0.4f;
            }
            p.Mesh.Position = at;
        }
        for (int i = _falling.Count - 1; i >= 0; i--)
        {
            var o = _falling[i];
            o.Speed += (float)Balance.BodyGravity * 0.7f * dt;
            o.Node.Position += Vector3.Down * o.Speed * dt;
            if ((o.For += dt) < 1.3f) continue;
            o.Node.Visible = false;
            _falling.RemoveAt(i);
        }
    }

    // ───────────── The throne ─────────────

    private Node3D? _fallenThrone;

    /// <summary>When its floor is gone the throne lies where it is taken now.</summary>
    private void ThroneFell()
    {
        var now = _p.ThroneNow;
        bool lies = now.Y < _p.Throne.Y - 1;
        if (!lies && _fallenThrone == null) return;
        if (_fallenThrone == null)
        {
            int own = Enumerable.Range(0, _p.Blocks.Count).First(i => _p.Blocks[i].Stuff == Stuff.Throne);
            var k = _p.Blocks[own];
            var b = new MeshBuilder();
            Draw(b, own, k with { Min = new(-k.Size.X / 2, 0, -k.Size.Z / 2), Max = new(k.Size.X / 2, k.Size.Y, k.Size.Z / 2) });
            AddChild(_fallenThrone = new MeshInstance3D { Mesh = b.Build(Mats), Rotation = new Vector3(0.1f, 0.5f, 0.22f) });
        }
        _fallenThrone.Visible = lies;
        _fallenThrone.Position = now.ToGd() + Vector3.Up * 0.05f;
    }
}
