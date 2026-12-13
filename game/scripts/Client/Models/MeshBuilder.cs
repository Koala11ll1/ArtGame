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
