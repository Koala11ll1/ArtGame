using System.Collections.Generic;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>
/// Procedural mesh construction. Every primitive writes UVs in meters so the masonry,
/// shingle and plank shaders keep a constant scale on any surface.
/// Surfaces are grouped by material key.
/// </summary>
public sealed class MeshBuilder
{
    private sealed class Surface
    {
        public readonly List<Vector3> V = new();
        public readonly List<Vector3> N = new();
        public readonly List<Vector2> UV = new();
        public readonly List<Color> C = new();
        public readonly List<int> I = new();
    }

    private readonly Dictionary<string, Surface> _surfaces = new();
    private readonly List<string> _order = new();

    public Transform3D Xform = Transform3D.Identity;
    public Color VertexColor = Colors.White;

    private Surface S(string mat)
    {
        if (!_surfaces.TryGetValue(mat, out var s))
        {
            s = new Surface();
            _surfaces[mat] = s;
            _order.Add(mat);
        }
        return s;
    }

    private int Vert(Surface s, Vector3 p, Vector3 n, Vector2 uv)
    {
        s.V.Add(Xform * p);
        s.N.Add((Xform.Basis * n).Normalized());
        s.UV.Add(uv);
        s.C.Add(VertexColor);
        return s.V.Count - 1;
    }

    /// <summary>A ready-made model, so it breaks like everything built here; surfaces keep their materials' names.</summary>
    public void Add(Mesh mesh, Transform3D at)
    {
        // Normals go by the inverse transpose: the placing turns, it may also stretch
        var (xform, turn) = (Xform * at, (Xform.Basis * at.Basis).Inverse().Transposed());
        for (int i = 0; i < mesh.GetSurfaceCount(); i++)
        {
            var a = mesh.SurfaceGetArrays(i);
            var s = S(mesh.SurfaceGetMaterial(i).ResourceName);
            int start = s.V.Count;
            var v = (Vector3[])a[(int)Mesh.ArrayType.Vertex];
            var n = (Vector3[])a[(int)Mesh.ArrayType.Normal];
            var uv = (Vector2[])a[(int)Mesh.ArrayType.TexUV];
            var colors = a[(int)Mesh.ArrayType.Color].AsColorArray();
            for (int k = 0; k < v.Length; k++)
            {
                s.V.Add(xform * v[k]);
                s.N.Add((turn * n[k]).Normalized());
                s.UV.Add(uv[k]);
                s.C.Add(colors.Length == 0 ? VertexColor : colors[k] * VertexColor);
            }
            foreach (int k in (int[])a[(int)Mesh.ArrayType.Index]) s.I.Add(start + k);
        }
    }

    /// <summary>Quad a-b-c-d (counter-clockwise when looking at the front face).</summary>
    public void Quad(string mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uva, Vector2 uvb, Vector2 uvc, Vector2 uvd)
    {
        var s = S(mat);
        var n = (b - a).Cross(d - a).Normalized();
        // Godot treats clockwise triangles as front faces: callers pass CCW points, we emit them reversed.
        int ia = Vert(s, a, n, uva), ib = Vert(s, b, n, uvb), ic = Vert(s, c, n, uvc), id = Vert(s, d, n, uvd);
        s.I.AddRange(new[] { ia, ic, ib, ia, id, ic });
    }

    public void Triangle(string mat, Vector3 a, Vector3 b, Vector3 c, Vector2 uva, Vector2 uvb, Vector2 uvc)
    {
        var s = S(mat);
        var n = (b - a).Cross(c - a).Normalized();
        int ia = Vert(s, a, n, uva), ib = Vert(s, b, n, uvb), ic = Vert(s, c, n, uvc);
        s.I.AddRange(new[] { ia, ic, ib });
    }

    /// <summary>Axis-aligned box (in the current transform) centered at <paramref name="c"/>.</summary>
    public void Box(string mat, Vector3 c, Vector3 size, bool bottom = false)
    {
        var h = size / 2;
        Vector3 P(float x, float y, float z) => c + new Vector3(x * h.X, y * h.Y, z * h.Z);
        float sx = size.X, sy = size.Y, sz = size.Z;
        // +Z
        Quad(mat, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), new(0, 0), new(sx, 0), new(sx, sy), new(0, sy));
        // -Z
        Quad(mat, P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), new(0, 0), new(sx, 0), new(sx, sy), new(0, sy));
        // +X
        Quad(mat, P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), new(0, 0), new(sz, 0), new(sz, sy), new(0, sy));
        // -X
        Quad(mat, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), new(0, 0), new(sz, 0), new(sz, sy), new(0, sy));
        // +Y
        Quad(mat, P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), P(-1, 1, -1), new(0, 0), new(sx, 0), new(sx, sz), new(0, sz));
        if (bottom)
            Quad(mat, P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), new(0, 0), new(sx, 0), new(sx, sz), new(0, sz));
    }

    /// <summary>Box between two corners whose texture runs on from one box to the next; y = −2 is the foot of a wall.</summary>
    public void Masonry(string mat, Vector3 min, Vector3 max)
    {
        Vector3 P(int x, int y, int z) => new(x == 0 ? min.X : max.X, y == 0 ? min.Y : max.Y, z == 0 ? min.Z : max.Z);
        void Side(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool x, float sign)
        {
            Vector2 Uv(Vector3 p) => new((x ? p.X : p.Z) * sign, p.Y + 2);
            Quad(mat, a, b, c, d, Uv(a), Uv(b), Uv(c), Uv(d));
        }
        Side(P(0, 0, 1), P(1, 0, 1), P(1, 1, 1), P(0, 1, 1), true, 1);
        Side(P(1, 0, 0), P(0, 0, 0), P(0, 1, 0), P(1, 1, 0), true, -1);
        Side(P(1, 0, 1), P(1, 0, 0), P(1, 1, 0), P(1, 1, 1), false, -1);
        Side(P(0, 0, 0), P(0, 0, 1), P(0, 1, 1), P(0, 1, 0), false, 1);
        // Top and bottom: well above the mossy foot of the texture
        void Flat(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector2 Uv(Vector3 p) => new(p.X, 60 - p.Z);
            Quad(mat, a, b, c, d, Uv(a), Uv(b), Uv(c), Uv(d));
        }
        Flat(P(0, 1, 1), P(1, 1, 1), P(1, 1, 0), P(0, 1, 0));
        Flat(P(0, 0, 0), P(1, 0, 0), P(1, 0, 1), P(0, 0, 1));
    }

    /// <summary>Box rotated about Y by <paramref name="yaw"/> radians.</summary>
    public void BoxRotated(string mat, Vector3 c, Vector3 size, float yaw, bool bottom = false)
    {
        var saved = Xform;
        Xform = Xform * new Transform3D(new Basis(Vector3.Up, yaw), c);
        Box(mat, Vector3.Zero, size, bottom);
        Xform = saved;
    }

    /// <summary>Frustum/cylinder along +Y from <paramref name="baseCenter"/>. UV.x = arc length, UV.y = height.</summary>
    public void Cylinder(string mat, Vector3 baseCenter, float rBottom, float rTop, float height, int segments,
        bool capTop = true, bool capBottom = false, bool smooth = true, float angleOffset = 0)
    {
        var s = S(mat);
        float circ = Mathf.Tau * Mathf.Max(rBottom, rTop);
        float slant = (rBottom - rTop) / height;
        for (int i = 0; i < segments; i++)
        {
            float a0 = angleOffset + Mathf.Tau * i / segments, a1 = angleOffset + Mathf.Tau * (i + 1) / segments;
            var d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0));
            var d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
            var p0 = baseCenter + d0 * rBottom;
            var p1 = baseCenter + d1 * rBottom;
            var p2 = baseCenter + d1 * rTop + Vector3.Up * height;
            var p3 = baseCenter + d0 * rTop + Vector3.Up * height;
            float u0 = circ * i / segments, u1 = circ * (i + 1) / segments;
            Vector3 n0, n1;
            if (smooth)
            {
                n0 = (d0 + Vector3.Up * slant).Normalized();
                n1 = (d1 + Vector3.Up * slant).Normalized();
            }
            else
            {
                var dm = (d0 + d1).Normalized();
                n0 = n1 = (dm + Vector3.Up * slant).Normalized();
            }
            int i0 = Vert(s, p0, n0, new(u0, 0)), i1 = Vert(s, p1, n1, new(u1, 0));
            int i2 = Vert(s, p2, n1, new(u1, height)), i3 = Vert(s, p3, n0, new(u0, height));
            s.I.AddRange(new[] { i0, i1, i2, i0, i2, i3 });
        }
        if (capTop && rTop > 0.001f) Disk(mat, baseCenter + Vector3.Up * height, rTop, segments, true, angleOffset);
        if (capBottom && rBottom > 0.001f) Disk(mat, baseCenter, rBottom, segments, false, angleOffset);
    }

    public void Disk(string mat, Vector3 center, float r, int segments, bool up, float angleOffset = 0)
    {
        var s = S(mat);
        var n = up ? Vector3.Up : Vector3.Down;
        int c = Vert(s, center, n, Vector2.Zero);
        for (int i = 0; i < segments; i++)
        {
            float a0 = angleOffset + Mathf.Tau * i / segments, a1 = angleOffset + Mathf.Tau * (i + 1) / segments;
            var p0 = center + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * r;
            var p1 = center + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * r;
            int i0 = Vert(s, p0, n, new(p0.X - center.X, p0.Z - center.Z));
            int i1 = Vert(s, p1, n, new(p1.X - center.X, p1.Z - center.Z));
            if (up) s.I.AddRange(new[] { c, i0, i1 });
            else s.I.AddRange(new[] { c, i1, i0 });
        }
    }

    /// <summary>Cylinder between two arbitrary points (barrels, legs, tubes).</summary>
    public void Tube(string mat, Vector3 from, Vector3 to, float r0, float r1, int segments, bool caps = true)
    {
        var dir = to - from;
        float len = dir.Length();
        if (len < 1e-4f) return;
        var y = dir / len;
        var x = Mathf.Abs(y.Dot(Vector3.Up)) > 0.95f ? Vector3.Right : y.Cross(Vector3.Up).Normalized();
        var z = x.Cross(y).Normalized();
        var saved = Xform;
        Xform = Xform * new Transform3D(new Basis(x, y, z), from);
        Cylinder(mat, Vector3.Zero, r0, r1, len, segments, caps, caps);
        Xform = saved;
    }

    /// <summary>
    /// Smooth body made of horizontal elliptical rings, bottom to top: (Y, RadiusX, RadiusZ, OffsetZ).
    /// Good for limbs, torsos, helmets and boots. A ring with zero radii closes the shape to a point.
    /// </summary>
    public void Loft(string mat, Vector3 origin, IReadOnlyList<Vector4> rings, int segments, bool capTop = true, bool capBottom = true)
    {
        var s = S(mat);
        int n = rings.Count;
        var pos = new Vector3[n, segments];
        for (int r = 0; r < n; r++)
            for (int i = 0; i < segments; i++)
            {
                float a = Mathf.Tau * i / segments;
                var g = rings[r];
                pos[r, i] = origin + new Vector3(Mathf.Cos(a) * g.Y, g.X, Mathf.Sin(a) * g.Z + g.W);
            }
        var idx = new int[n, segments + 1];
        for (int r = 0; r < n; r++)
        {
            int rd = Mathf.Max(r - 1, 0), ru = Mathf.Min(r + 1, n - 1);
            for (int i = 0; i <= segments; i++)
            {
                int k = i % segments;
                var du = pos[r, (k + 1) % segments] - pos[r, (k - 1 + segments) % segments];
                var dv = pos[ru, k] - pos[rd, k];
                var nrm = dv.Cross(du);
                if (nrm.LengthSquared() < 1e-12f) nrm = r == n - 1 ? Vector3.Up : Vector3.Down;
                float u = (float)i / segments * Mathf.Tau * Mathf.Max(rings[r].Y, rings[r].Z);
                idx[r, i] = Vert(s, pos[r, k], nrm.Normalized(), new Vector2(u, rings[r].X));
            }
        }
        for (int r = 0; r < n - 1; r++)
            for (int i = 0; i < segments; i++)
                s.I.AddRange(new[] { idx[r, i], idx[r, i + 1], idx[r + 1, i + 1], idx[r, i], idx[r + 1, i + 1], idx[r + 1, i] });

        void Cap(int r, bool up)
        {
            var g = rings[r];
            if (g.Y < 1e-4f && g.Z < 1e-4f) return;
            var nn = up ? Vector3.Up : Vector3.Down;
            int c = Vert(s, origin + new Vector3(0, g.X, g.W), nn, Vector2.Zero);
            var ids = new int[segments];
            for (int i = 0; i < segments; i++)
            {
                var p = pos[r, i];
                ids[i] = Vert(s, p, nn, new Vector2(p.X - origin.X, p.Z - origin.Z));
            }
            for (int i = 0; i < segments; i++)
            {
                int i0 = ids[i], i1 = ids[(i + 1) % segments];
                if (up) s.I.AddRange(new[] { c, i0, i1 });
                else s.I.AddRange(new[] { c, i1, i0 });
            }
        }
        if (capTop) Cap(n - 1, true);
        if (capBottom) Cap(0, false);
    }

    public void Sphere(string mat, Vector3 c, Vector3 radii, int rings = 8, int segments = 12)
    {
        var s = S(mat);
        int start = s.V.Count;
        for (int r = 0; r <= rings; r++)
        {
            float v = (float)r / rings;
            float phi = Mathf.Pi * v;
            for (int i = 0; i <= segments; i++)
            {
                float u = (float)i / segments;
                float th = Mathf.Tau * u;
                var n = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                var p = c + new Vector3(n.X * radii.X, n.Y * radii.Y, n.Z * radii.Z);
                var nn = new Vector3(n.X / radii.X, n.Y / radii.Y, n.Z / radii.Z).Normalized();
                Vert(s, p, nn, new(u * Mathf.Tau * radii.X, v * Mathf.Pi * radii.Y));
            }
        }
        for (int r = 0; r < rings; r++)
            for (int i = 0; i < segments; i++)
            {
                int a = start + r * (segments + 1) + i, b = a + segments + 1;
                s.I.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
            }
    }

    /// <summary>Torus in the XZ plane (wheels when rotated, rings).</summary>
    public void Torus(string mat, Vector3 c, float major, float minor, int seg = 24, int side = 8)
    {
        var s = S(mat);
        int start = s.V.Count;
        for (int i = 0; i <= seg; i++)
        {
            float a = Mathf.Tau * i / seg;
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            for (int j = 0; j <= side; j++)
            {
                float b = Mathf.Tau * j / side;
                var n = dir * Mathf.Cos(b) + Vector3.Up * Mathf.Sin(b);
                Vert(s, c + dir * major + n * minor, n, new(a * major, b * minor));
            }
        }
        for (int i = 0; i < seg; i++)
            for (int j = 0; j < side; j++)
            {
                int a = start + i * (side + 1) + j, b = a + side + 1;
                s.I.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
            }
    }

    /// <summary>Four-sided pyramid roof with overhang, UV running up the slope.</summary>
    public void PyramidRoof(string mat, Vector3 baseCenter, float halfX, float halfZ, float height)
    {
        var apex = baseCenter + Vector3.Up * height;
        Vector3[] c =
        {
            baseCenter + new Vector3(-halfX, 0, halfZ), baseCenter + new Vector3(halfX, 0, halfZ),
            baseCenter + new Vector3(halfX, 0, -halfZ), baseCenter + new Vector3(-halfX, 0, -halfZ),
        };
        for (int i = 0; i < 4; i++)
        {
            var a = c[i];
            var b = c[(i + 1) % 4];
            float w = a.DistanceTo(b);
            float sl = ((a + b) / 2).DistanceTo(apex);
            Triangle(mat, a, b, apex, new(0, 0), new(w, 0), new(w / 2, sl));
        }
    }

    /// <summary>Crenellated parapet (merlons) along a segment.</summary>
    public void Merlons(string mat, Vector3 from, Vector3 to, float y, float thickness, float merlonW = 1.1f, float gapW = 0.9f, float h = 1.1f)
    {
        var dir = to - from;
        float len = dir.Length();
        var d = dir / len;
        float yaw = Mathf.Atan2(d.X, d.Z) + Mathf.Pi / 2;
        int count = Mathf.Max(1, Mathf.FloorToInt((len + gapW) / (merlonW + gapW)));
        float used = count * merlonW + (count - 1) * gapW;
        float start = (len - used) / 2 + merlonW / 2;
        for (int i = 0; i < count; i++)
        {
            var p = from + d * (start + i * (merlonW + gapW));
            BoxRotated(mat, new Vector3(p.X, y + h / 2, p.Z), new Vector3(merlonW, h, thickness), yaw);
        }
    }

    private readonly record struct Corner(Vector3 P, Vector3 N, Vector2 UV, Color C);

    /// <summary>
    /// A copy without the pieces that are gone. Big stone and roof faces get an inner side, so a broken building
    /// shows thick walls and a hollow inside.
    /// </summary>
    /// <param name="clear">Nothing is gone inside this box (with a metre to spare).</param>
    public MeshBuilder Cut(System.Func<Vector3, Vector3, bool> clear, System.Func<Vector3, bool> gone)
    {
        // Every edge longer than this is halved, so neighbours always meet at the same points
        const float piece = 0.7f, thick = 0.45f, bigFace = 1.5f;
        var r = new MeshBuilder();
        foreach (var key in _order)
        {
            var s = _surfaces[key];
            bool model = key.StartsWith("castle_");
            string? inner = key switch { "stone" or "concrete" => "stone_dark", "roof" or "roof_slate" => "wood_dark", _ => model ? "stone_dark" : null };
            var kept = new List<(Corner a, Corner b, Corner c)>();
            var lost = new HashSet<(Vector3, Vector3)>();
            Corner At(int i) => new(s.V[s.I[i]], s.N[s.I[i]], s.UV[s.I[i]], s.C[s.I[i]]);
            void Split(Corner a, Corner b, Corner c, bool big)
            {
                if (clear(a.P.Min(b.P).Min(c.P), a.P.Max(b.P).Max(c.P)))
                {
                    r.Face(key, a, b, c);
                    if (big) Back(a, b, c);
                    return;
                }
                float ab = a.P.DistanceSquaredTo(b.P), bc = b.P.DistanceSquaredTo(c.P), ca = c.P.DistanceSquaredTo(a.P);
                float longest = Mathf.Max(ab, Mathf.Max(bc, ca));
                if (longest > piece * piece)
                {
                    if (ab < longest)
                    {
                        if (bc == longest) (a, b, c) = (b, c, a);
                        else (a, b, c) = (c, a, b);
                    }
                    var m = new Corner((a.P + b.P) / 2, ((a.N + b.N) / 2).Normalized(), (a.UV + b.UV) / 2, a.C);
                    Split(a, m, c, big);
                    Split(m, b, c, big);
                }
                else if (gone((a.P + b.P + c.P) / 3))
                {
                    if (big) foreach (var (p, q) in new[] { (a.P, b.P), (b.P, c.P), (c.P, a.P) }) { lost.Add((p, q)); lost.Add((q, p)); }
                }
                else
                {
                    r.Face(key, a, b, c);
                    if (!big) return;
                    Back(a, b, c);
                    kept.Add((a, b, c));
                }
            }
            void Back(Corner a, Corner b, Corner c) => r.Face(inner!, Masonry(Inside(c)), Masonry(Inside(b)), Masonry(Inside(a)));
            // A model's own UVs pick a spot on its picture: the stone inside wants metres
            Corner Masonry(Corner a) => model ? a with { UV = new Vector2(a.P.X + a.P.Z, a.P.Y) } : a;
            Corner Inside(Corner a) => a with { P = a.P - a.N * thick, N = -a.N };

            for (int i = 0; i < s.I.Count; i += 3)
            {
                var (a, b, c) = (At(i), At(i + 1), At(i + 2));
                Split(a, b, c, inner != null && (b.P - a.P).Cross(c.P - a.P).Length() / 2 > (model ? 0.3f : bigFace));
            }
            foreach (var (a, b, c) in kept)
                foreach (var (p, q) in new[] { (a, b), (b, c), (c, a) })
                    if (lost.Contains((p.P, q.P)))
                    {
                        // The broken edge, as thick as the wall. Faces are stored clockwise, so this one looks at the gap.
                        float w = p.P.DistanceTo(q.P);
                        r.Quad(inner!, p.P, q.P, Inside(q).P, Inside(p).P, new(0, 4), new(w, 4), new(w, 4 + thick), new(0, 4 + thick));
                    }
        }
        return r;
    }

    private void Face(string mat, Corner a, Corner b, Corner c)
    {
        var s = S(mat);
        for (int i = 0; i < 3; i++)
        {
            var v = i == 0 ? a : i == 1 ? b : c;
            s.I.Add(s.V.Count);
            s.V.Add(v.P);
            s.N.Add(v.N);
            s.UV.Add(v.UV);
            s.C.Add(v.C);
        }
    }

    public ArrayMesh Build(IReadOnlyDictionary<string, Material> materials)
    {
        var mesh = new ArrayMesh();
        foreach (var key in _order)
        {
            var s = _surfaces[key];
            if (s.I.Count == 0) continue;
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = s.V.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = s.N.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = s.UV.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = s.C.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = s.I.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            int idx = mesh.GetSurfaceCount() - 1;
            if (materials.TryGetValue(key, out var m)) mesh.SurfaceSetMaterial(idx, m);
        }
        return mesh;
    }
}
