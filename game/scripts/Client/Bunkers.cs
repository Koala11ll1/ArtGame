using System;
using System.Collections.Generic;
using System.Linq;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;

namespace NightArtillery.Client;

/// <summary>
/// Old bunkers dug into earth hills, the same for everyone in a match (placed from the map seed). Scenery only. They
/// keep clear of the public circles, so they say nothing about where a castle stands in one. The model is a scan of a
/// front: its back and sides are open, so a mound of the same ground closes them and the door looks down the slope.
/// </summary>
public static class Bunkers
{
    private const int Count = 14;
    private const float Size = 0.8f;
    /// <summary>Trees and rocks stay this far from a bunker's middle: the model and its mound.</summary>
    public const float Clearing = 36;

    public static List<(Vector3 At, float Yaw)> Positions(GameMap map)
    {
        var found = new List<(Vector3, float)>();
        var rng = new Rng(Rng.Hash(map.Seed, 0xB0B));
        double lim = Balance.MapHalf - 80;
        var half = PropModels.Get("bunker").GetAabb().Size * (Size / 2);
        for (int tries = 0; tries < 6000 && found.Count < Count; tries++)
        {
            double x = rng.Range(-lim, lim), z = rng.Range(-lim, lim);
            bool clear = true;
            foreach (var s in map.Spots)
                clear &= new Vec2(x - s.CircleCenter.X, z - s.CircleCenter.Z).Length > Balance.SpotBlendRadius + 40;
            foreach (var (other, _) in found) clear &= new Vector2((float)x - other.X, (float)z - other.Z).Length() > 320;
            if (!clear) continue;
            // The door faces downhill
            var h = map.Terrain;
            float yaw = Mathf.Atan2((float)(h.HeightAt(x - 25, z) - h.HeightAt(x + 25, z)), (float)(h.HeightAt(x, z - 25) - h.HeightAt(x, z + 25)));
            // The floor lies on the highest ground under it, so no grass comes through; nearly level ground only
            var turn = new Basis(Vector3.Up, yaw);
            double low = double.MaxValue, high = double.MinValue;
            for (int i = -2; i <= 2; i++)
                for (int j = -2; j <= 2; j++)
                {
                    var p = turn * new Vector3(half.X * i / 2, 0, half.Z * j / 2);
                    double g = h.HeightAt(x + p.X, z + p.Z);
                    (low, high) = (Math.Min(low, g), Math.Max(high, g));
                }
            if (high - low > 2 || low > 215) continue;
            found.Add((new Vector3((float)x, (float)high + 0.1f, (float)z), yaw));
        }
        return found;
    }

    public static Node3D Create(GameMap map, Material ground)
    {
        var root = new Node3D { Name = "Bunkers" };
        var mesh = PropModels.Get("bunker");
        var scan = (Vector3[])mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex];
        var all = Positions(map);
        foreach (var (at, yaw) in all)
        {
            PropModels.Place(root, "bunker", at, yaw, Size);
            var xform = new Transform3D(new Basis(Vector3.Up, yaw).Scaled(Vector3.One * Size), at);
            root.AddChild(new MeshInstance3D { Mesh = Mound(map, ground, scan, mesh.GetAabb(), xform) });
        }
        GD.Print($"Bunkers: {all.Count}");
        return root;
    }

    /// <summary>Earth from the rim of the scan's sides and back down to the ground, and under its front edge.</summary>
    private static ArrayMesh Mound(GameMap map, Material ground, Vector3[] scan, Aabb box, Transform3D xform)
    {
        const int steps = 12;
        const float strip = 2.5f;
        var (min, max) = (box.Position, box.End);
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Vector3 Sunk(Vector3 p, float depth) => new(p.X, (float)map.Terrain.HeightAt(p.X, p.Z) - depth, p.Z);
        void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 facing)
        {
            if ((c - a).Cross(b - a).Dot(facing) < 0) (b, c) = (c, b);
            foreach (var v in new[] { a, b, c })
            {
                st.SetColor(new Color(0, 0, 0));
                st.AddVertex(v);
            }
        }

        // The rim, from the front left corner round the back to the front right one
        var rim = new List<(Vector3 Edge, Vector3 Out)>();
        foreach (var (from, to, outward) in new[]
        {
            (new Vector3(min.X, 0, max.Z), new Vector3(min.X, 0, min.Z), Vector3.Left),
            (new Vector3(min.X, 0, min.Z), new Vector3(max.X, 0, min.Z), Vector3.Forward),
            (new Vector3(max.X, 0, min.Z), new Vector3(max.X, 0, max.Z), Vector3.Right),
        })
            for (int i = 0; i <= steps; i++)
            {
                var p = from.Lerp(to, (float)i / steps);
                // How high the scan reaches just inside this stretch of its edge
                p.Y = scan.Where(v => Math.Abs((v - p).Dot(outward)) < strip && Math.Abs((v - p).Dot(outward.Cross(Vector3.Up))) < strip)
                          .Select(v => v.Y).DefaultIfEmpty(0).Max();
                // A corner belongs to two edges and leans out between them
                var lean = outward;
                if (i == 0 && rim.Count > 0)
                {
                    lean = (rim[^1].Out + outward).Normalized();
                    rim[^1] = (rim[^1].Edge, lean);
                }
                rim.Add((p, lean));
            }

        var columns = rim.Select(r =>
        {
            var edge = xform * r.Edge;
            var dir = (xform.Basis * r.Out).Normalized();
            float height = Math.Max(0, edge.Y - (float)map.Terrain.HeightAt(edge.X, edge.Z));
            var foot = Sunk(edge + dir * (height * 1.3f + 3), 1);
            var shoulder = edge + dir * (height * 0.55f + 1);
            shoulder.Y = Mathf.Lerp((float)map.Terrain.HeightAt(shoulder.X, shoulder.Z), edge.Y, 0.65f);
            // The first point dips under the scan, so no slit shows between them
            var tuck = edge - dir * 1.5f + Vector3.Down * 2;
            return (Out: dir, Points: new[] { tuck, edge, shoulder, foot });
        }).ToArray();

        for (int i = 0; i + 1 < columns.Length; i++)
            for (int k = 0; k < 3; k++)
            {
                // The dipping strip faces in under the scan, the rest faces out
                var facing = Vector3.Up + columns[i].Out * (k == 0 ? -1 : 1);
                var (a, b) = (columns[i].Points[k], columns[i + 1].Points[k]);
                var (c, d) = (columns[i].Points[k + 1], columns[i + 1].Points[k + 1]);
                Tri(a, c, b, facing);
                Tri(b, c, d, facing);
            }

        // In front the earth runs out in a gentle slope from under the scan's front edge
        var front = (xform.Basis * Vector3.Back).Normalized();
        var apron = front + Vector3.Up;
        Vector3 Toe(Vector3 p) => Sunk(p + front * (Math.Max(0, p.Y - (float)map.Terrain.HeightAt(p.X, p.Z)) * 2 + 1), 1);
        var lip = new Vector3[steps * 2 + 1];
        for (int i = 0; i < lip.Length; i++)
        {
            float x = Mathf.Lerp(min.X, max.X, i / (steps * 2f));
            float y = scan.Where(v => v.Z > max.Z - strip && Math.Abs(v.X - x) < strip / 2).Select(v => v.Y).DefaultIfEmpty(0).Min();
            lip[i] = xform * new Vector3(x, y + 0.1f, max.Z - 0.3f);
        }
        // Its ends rise to the top of the sides' mound, so no upright wall is left at the corners
        (lip[0], lip[^1]) = (columns[0].Points[1], columns[^1].Points[1]);
        for (int i = 0; i + 1 < lip.Length; i++)
        {
            Tri(lip[i], lip[i + 1], Toe(lip[i]), apron);
            Tri(lip[i + 1], Toe(lip[i + 1]), Toe(lip[i]), apron);
        }
        foreach (var column in new[] { columns[0], columns[^1] })
        {
            var (toe, facing) = (Toe(column.Points[1]), column.Out + Vector3.Up);
            Tri(column.Points[1], column.Points[2], toe, facing);
            Tri(column.Points[2], column.Points[3], toe, facing);
        }

        st.Index();
        st.GenerateNormals();
        st.SetMaterial(ground);
        return st.Commit();
    }
}
