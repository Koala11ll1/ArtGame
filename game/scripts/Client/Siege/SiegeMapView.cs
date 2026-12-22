using System;
using System.Collections.Generic;
using System.Linq;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;

namespace NightArtillery.Client.Siege;

/// <summary>
/// A map of the siege drawn from the same solids people walk in (<see cref="SiegeMap"/>). Blocks are gathered into meshes of
/// about a room each; when one falls or is rebuilt, only its mesh is made again.
/// </summary>
public partial class SiegeMapView : Node3D
{
    private const double ChunkSize = 18, InsideSight = 75;
    private SiegeMap _p = null!;
    private readonly Dictionary<(int, int, int, bool), (MeshInstance3D Mesh, List<int> Blocks)> _chunks = new();
    private readonly HashSet<(int, int, int, bool)> _stale = new();
    private readonly Queue<(int, int, int, bool)> _todo = new();
    private static readonly Dictionary<SiegeMapId, Dictionary<string, Material>> Sets = new();
    private Dictionary<string, Material> Mats => Sets.TryGetValue(_p.Id, out var set) ? set : Sets[_p.Id] = CreateSet(_p.Id);

    /// <summary>What each place is built of: the same shaders in other colours.</summary>
    private static Dictionary<string, Material> CreateSet(SiegeMapId id)
    {
        var d = Common();
        void Stone(string key, Color color, float moss)
        {
            var m = (ShaderMaterial)d[key].Duplicate();
            m.SetShaderParameter("stone_color", color);
            m.SetShaderParameter("moss", moss);
            d[key] = m;
        }
        switch (id)
        {
            case SiegeMapId.Monastery:
                Stone("stone", new Color(0.5f, 0.46f, 0.39f), 0.25f);
                Stone("stone_dark", new Color(0.36f, 0.33f, 0.29f), 0.25f);
                d["roof_slate"] = d["roof"];
                break;
            case SiegeMapId.Kasbah:
                Stone("stone", new Color(0.62f, 0.47f, 0.3f), 0);
                Stone("stone_dark", new Color(0.47f, 0.34f, 0.21f), 0);
                Stone("paving", new Color(0.55f, 0.43f, 0.29f), 0);
                d["plaster"] = Plaster(new Color(0.6f, 0.43f, 0.27f), new Color(0.8f, 0.62f, 0.42f));
                d["roof_slate"] = new StandardMaterial3D { AlbedoColor = new Color(0.1f, 0.36f, 0.4f), Roughness = 0.35f, Metallic = 0.1f };
                break;
            case SiegeMapId.Stronghold:
                Stone("stone", new Color(0.36f, 0.37f, 0.39f), 0.1f);
                Stone("stone_dark", new Color(0.23f, 0.24f, 0.26f), 0.1f);
                break;
            case SiegeMapId.Town:
                d["roof_slate"] = d["roof"];
                break;
        }
        return d;
    }

    private static Dictionary<string, Material> Common() => new(Materials.All)
    {
        ["glass"] = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.75f, 0.5f, 0.22f, 0.34f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.15f,
            EmissionEnabled = true, Emission = new Color(1f, 0.55f, 0.2f), EmissionEnergyMultiplier = 0.35f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        },
        ["plaster"] = Plaster(new Color(0.66f, 0.6f, 0.5f), new Color(0.9f, 0.84f, 0.73f)),
        ["hedge"] = new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.11f, 0.045f), Roughness = 1 },
        ["carpet"] = Materials.Cloth(new Color(0.42f, 0.05f, 0.05f)),
        ["linen"] = Materials.Cloth(new Color(0.75f, 0.7f, 0.6f)),
        ["cloth"] = Materials.Cloth(new Color(0.1f, 0.2f, 0.5f)),
        ["danger"] = new StandardMaterial3D { AlbedoColor = new Color(0.75f, 0.07f, 0.03f), Roughness = 0.6f, EmissionEnabled = true, Emission = new Color(0.7f, 0.05f, 0.02f), EmissionEnergyMultiplier = 0.35f },
        ["books"] = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.8f },
    };

    private static StandardMaterial3D Plaster(Color low, Color high)
    {
        // Lime wash, uneven and a little dirty
        var noise = new NoiseTexture2D { Width = 256, Height = 256, Seamless = true, Noise = new FastNoiseLite { Frequency = 0.02f, FractalOctaves = 5 } };
        var ramp = new Gradient();
        ramp.SetColor(0, low);
        ramp.SetColor(1, high);
        noise.ColorRamp = ramp;
        return new StandardMaterial3D { AlbedoTexture = noise, AlbedoColor = new Color(0.8f, 0.8f, 0.8f), Uv1Scale = Vector3.One * 0.3f, Roughness = 0.95f };
    }

    /// <summary>Thin walls (partitions and plain houses) are plastered; the outer walls, cellars and the stronghold are bare stone.</summary>
    private bool Plastered(Block k) => k.Stuff == Stuff.Stone && k.Repairable && !k.Frame && _p.Id != SiegeMapId.Stronghold && (_p is not Palace || k.Min.Y >= Palace.Main) && k.Min.Y < _p.MendTop - 0.1
        && Math.Abs(Math.Min(k.Size.X, k.Size.Z) - Palace.InnerWall) < 0.01;

    public static SiegeMapView Create(SiegeMap p)
    {
        var v = new SiegeMapView { Name = "Castle", _p = p };
        foreach (var c in p.Cloths) v._rugs.Add((c.Over, c.Y, c.Blue ? "cloth" : "carpet"));
        if (p is Palace) v._rugs.AddRange(PalaceRugs);
        foreach (var k in p.Blocks) if (k.Stuff == Stuff.Column) v._columns.Add((k.Middle.X, k.Middle.Z, Math.Round(k.Min.Y, 2)));
        for (int i = 0; i < p.Blocks.Count; i++)
        {
            var key = KeyOf(p.Blocks[i]);
            if (!v._chunks.TryGetValue(key, out var c))
            {
                v._chunks[key] = c = (new MeshInstance3D(), new List<int>());
                if (key.Item4) (c.Mesh.VisibilityRangeEnd, c.Mesh.CastShadow) = ((float)InsideSight, GeometryInstance3D.ShadowCastingSetting.Off);
                v.AddChild(c.Mesh);
            }
            c.Blocks.Add(i);
        }
        if (p is Palace)
        {
            v.Roofs();
            v.Comforts();
            v.Lights();
        }
        else v.Dress();
        v.Dangers();
        v.Flag();
        foreach (var key in v._chunks.Keys) v.Make(key);
        v.ThroneFell();
        p.Changed += v.OnChanged;
        p.Worn += v.OnWorn;
        return v;
    }

    public override void _ExitTree()
    {
        _p.Changed -= OnChanged;
        _p.Worn -= OnWorn;
    }

    private void OnChanged(int block, bool fell)
    {
        Stale(block);
        if (_hanging.TryGetValue(block, out var h)) Fall(h, fell, _p.FloorAt(h.Block.Middle.X, h.Block.Middle.Z, h.Block.Min.Y));
        Loosen(block);
        var b = _p.Blocks[block];
        if (fell) Shatter(block);
        // What lay on this floor lies lower now, or is under it again
        if (b.Frame && b.Max.Y > 1)
            foreach (int i in _ruins)
                if (_p.Blocks[i] is var r && r.Min.Y > b.Min.Y && r.Middle.X > b.Min.X - 1 && r.Middle.X < b.Max.X + 1 && r.Middle.Z > b.Min.Z - 1 && r.Middle.Z < b.Max.Z + 1) Stale(i);
        if (b.Frame || b.Repairable) { if (fell) _ruins.Add(block); else _ruins.Remove(block); }
        ThroneFell();
    }
    /// <summary>Parts of the building that are down.</summary>
    private readonly HashSet<int> _ruins = new();
    /// <summary>Carpets, drawn with the floor they lie on.</summary>
    private readonly List<(Rect Over, double Y, string Mat)> _rugs = new();
    /// <summary>Feet of the drums a pillar is made of.</summary>
    private readonly HashSet<(double, double, double)> _columns = new();
    private readonly Dictionary<int, int> _wear = new();

    /// <summary>A new mesh only when the block looks different, not on every tick of rebuilding.</summary>
    private void OnWorn(int block)
    {
        int look = (int)(_p.StrengthOf(block) / _p.Blocks[block].Strength * 8);
        if (_wear.GetValueOrDefault(block, -1) == look) return;
        _wear[block] = look;
        Stale(block);
    }

    private void Stale(int block)
    {
        var key = KeyOf(_p.Blocks[block]);
        if (_stale.Add(key)) _todo.Enqueue(key);
    }

    /// <summary>Furniture goes apart from the walls: nobody sees it from the camp, and it throws no moon shadow.</summary>
    private static (int, int, int, bool) KeyOf(Block b) =>
        ((int)Math.Floor(b.Middle.X / ChunkSize), (int)Math.Floor((b.Middle.Y + 0.3) / SiegeMap.Storey), (int)Math.Floor(b.Middle.Z / ChunkSize),
            b.Stuff == Stuff.Tread || !(b.Repairable || b.Stuff is Stuff.Stone or Stuff.DarkStone or Stuff.Paving or Stuff.Planks or Stuff.Glass or Stuff.Palisade or Stuff.Hedge or Stuff.Chimney or Stuff.Sandbags or Stuff.Merlon or Stuff.Trunk or Stuff.Beam or Stuff.Powder or Stuff.Awning or Stuff.Load));

    public override void _Process(double delta)
    {
        Move((float)delta);
        Tumble((float)delta);
        // A few a frame: a ball tears open several at once
        for (int i = 0; i < 3 && _todo.TryDequeue(out var key); i++)
        {
            _stale.Remove(key);
            Make(key);
        }
    }

    private void Make((int, int, int, bool) key)
    {
        var (mesh, blocks) = _chunks[key];
        var b = new MeshBuilder();
        foreach (int i in blocks)
        {
            var block = _p.Blocks[i];
            if (!_p.Stands(i)) Remains(b, i, block);
            else if (_p.ShapeOf(i) is { } part) DrawShell(b, part);
            else if (block is { Repairable: true, Stuff: Stuff.Paving or Stuff.Planks or Stuff.Steps } && _p.StrengthOf(i) < block.Strength * 0.75) Cracked(b, i, block);
            else if (block.Repairable && block.Stuff != Stuff.Column && _p.StrengthOf(i) < block.Strength * 0.75) Battered(b, i, block);
            else Draw(b, i, block);
            if (block.Size.Y < 1 && _p.Stands(i)) Rugs(b, block);
        }
        mesh.Mesh = b.Build(Mats);
    }

    // ───────────── Blocks ─────────────

    private static string MaterialOf(Stuff s) => s switch
    {
        Stuff.DarkStone or Stuff.Hearth or Stuff.Tomb or Stuff.Chimney or Stuff.Column => "stone_dark",
        Stuff.Paving => "paving",
        Stuff.Planks or Stuff.Gate => "wood",
        _ => "stone",
    };

    private static Vector3 V(double x, double y, double z) => new((float)x, (float)y, (float)z);

    private void Draw(MeshBuilder b, int index, Block k)
    {
        Vector3 min = k.Min.ToGd(), max = k.Max.ToGd(), mid = k.Middle.ToGd(), size = k.Size.ToGd();
        bool alongX = size.X >= size.Z;
        Vector3 along = alongX ? Vector3.Right : Vector3.Back, across = alongX ? Vector3.Back : Vector3.Right;
        float length = Mathf.Max(size.X, size.Z), depth = Mathf.Min(size.X, size.Z);
        // A part of the piece: offset from the middle of its foot, and size (along, up, across)
        void Part(string mat, float a, float y, float c, float la, float h, float lc) =>
            b.Box(mat, new Vector3(mid.X, min.Y + y + h / 2, mid.Z) + along * a + across * c, alongX ? new Vector3(la, h, lc) : new Vector3(lc, h, la), true);
        var rng = new Random(index);
        switch (k.Stuff)
        {
            case Stuff.Glass:
                b.Box("glass", mid, size, true);
                for (float a = -length / 2; a <= length / 2 + 0.01f; a += length / 2) Part("metal_dark", a, 0, 0, 0.07f, size.Y, 0.16f);
                for (float y = 0.75f; y < size.Y; y += 0.75f) Part("metal_dark", 0, y, 0, length, 0.05f, 0.16f);
                break;
            case Stuff.Gate:
                b.Box("wood", mid, size, true);
                foreach (float y in new[] { 0.35f, size.Y / 2, size.Y - 0.55f }) Part("metal_dark", 0, y, 0, length, 0.22f, depth + 0.08f);
                for (float a = -length / 2 + 0.3f; a < length / 2; a += 0.55f) Part("wood_dark", a, 0, 0, 0.06f, size.Y, depth + 0.04f);
                break;
            case Stuff.Palisade:
                for (float a = -length / 2 + 0.18f; a < length / 2; a += 0.36f)
                {
                    var foot = new Vector3(mid.X, min.Y, mid.Z) + along * a;
                    float h = size.Y + (float)rng.NextDouble() * 0.35f;
                    b.Cylinder("wood_dark", foot, 0.2f, 0.18f, h, 6, capTop: false);
                    b.Cylinder("wood", foot + Vector3.Up * h, 0.18f, 0, 0.45f, 6, capTop: false);
                }
                break;
            case Stuff.Sandbags:
                for (int row = 0; row < 4; row++)
                    for (float a = -length / 2 + 0.35f + (row % 2) * 0.3f; a < length / 2 - 0.1f; a += 0.68f)
                        for (int d = -1; d <= 1; d += 2)
                            b.Sphere("sandbag", new Vector3(mid.X, min.Y + 0.15f + row * 0.29f, mid.Z) + along * a + across * (d * depth * 0.24f),
                                alongX ? new Vector3(0.38f, 0.19f, 0.27f) : new Vector3(0.27f, 0.19f, 0.38f), 5, 8);
                break;
            case Stuff.Rail:
                Part("stone_dark", 0, 0, 0, length, 0.12f, 0.28f);
                Part("stone_dark", 0, 0.88f, 0, length, 0.14f, 0.32f);
                for (float a = -length / 2 + 0.22f; a < length / 2; a += 0.42f)
                    b.Cylinder("stone", new Vector3(mid.X, min.Y + 0.12f, mid.Z) + along * a, 0.09f, 0.06f, 0.76f, 6, capTop: false);
                break;
            case Stuff.Column:
            {
                float r = size.X / 2;
                // One drum of it: the lowest has the foot, the highest the head
                bool foot = !_columns.Any(c => c.Item1 == k.Middle.X && c.Item2 == k.Middle.Z && c.Item3 < k.Min.Y - 0.1 && k.Min.Y - c.Item3 < 4.6), head = !_columns.Contains((k.Middle.X, k.Middle.Z, Math.Round(k.Max.Y, 2)));
                float low = foot ? 0.6f : 0, high = head ? 0.7f : 0;
                if (foot)
                {
                    Part("stone_dark", 0, 0, 0, size.X, 0.35f, size.X);
                    b.Cylinder("stone_dark", new Vector3(mid.X, min.Y + 0.35f, mid.Z), r * 0.92f, r * 0.76f, 0.3f, 16);
                }
                b.Cylinder("stone", new Vector3(mid.X, min.Y + low, mid.Z), r * 0.74f, r * 0.72f, size.Y - low - high, 16, capTop: !head, capBottom: !foot);
                if (!head) break;
                b.Cylinder("stone_dark", new Vector3(mid.X, max.Y - 0.72f, mid.Z), r * 0.72f, r * 1.25f, 0.42f, 16);
                b.Box("stone_dark", new Vector3(mid.X, max.Y - 0.15f, mid.Z), new Vector3(size.X * 1.3f, 0.3f, size.X * 1.3f), true);
                break;
            }
            case Stuff.Table or Stuff.Counter:
            {
                if (k.Stuff == Stuff.Counter) Part("stone_dark", 0, 0, 0, length - 0.1f, size.Y - 0.1f, depth - 0.1f);
                Part("wood", 0, size.Y - 0.1f, 0, length, 0.1f, depth);
                for (float a = -length / 2 + 0.25f; a <= length / 2; a += Mathf.Max(1, (length - 0.5f) / Mathf.Ceil(length / 3.5f)))
                    for (int c = -1; c <= 1; c += 2) Part("wood_dark", a, 0, c * (depth / 2 - 0.15f), 0.13f, size.Y - 0.1f, 0.13f);
                for (float a = -length / 2 + 0.5f; a < length / 2 - 0.3f; a += 1.1f + (float)rng.NextDouble())
                {
                    var at = new Vector3(mid.X, max.Y, mid.Z) + along * a + across * ((float)rng.NextDouble() - 0.5f) * depth * 0.6f;
                    if (rng.Next(3) == 0) b.Cylinder("brass", at, 0.05f, 0.09f, 0.2f, 8);
                    else b.Cylinder("steel", at, 0.13f, 0.17f, 0.03f, 10);
                }
                break;
            }
            case Stuff.Bench:
                Part("wood", 0, 0.42f, 0, length, 0.08f, Mathf.Min(depth, 0.55f));
                if (size.Y > 0.7f) Part("wood_dark", 0, 0.42f, -depth / 2 + 0.05f, length, size.Y - 0.42f, 0.08f);
                foreach (float a in new[] { -length / 2 + 0.2f, 0, length / 2 - 0.2f }) Part("wood_dark", a, 0, 0, 0.1f, 0.42f, Mathf.Min(depth, 0.5f));
                break;
            case Stuff.Shelf:
            {
                for (float a = -length / 2; a <= length / 2 + 0.01f; a += length / Mathf.Max(1, Mathf.Round(length / 1.6f))) Part("wood_dark", Mathf.Clamp(a, -length / 2 + 0.04f, length / 2 - 0.04f), 0, 0, 0.08f, size.Y, depth);
                Part("wood_dark", 0, 0, 0, length, size.Y, 0.06f);
                int shelves = (int)(size.Y / 0.5f);
                for (int s = 0; s <= shelves; s++) Part("wood", 0, s * (size.Y - 0.06f) / shelves, 0, length, 0.06f, depth);
                for (int s = 0; s < shelves; s++)
                    foreach (int side in new[] { -1, 1 })
                        for (float a = -length / 2 + 0.15f; a < length / 2 - 0.15f;)
                        {
                            float w = 0.12f + (float)rng.NextDouble() * 0.3f;
                            b.VertexColor = Color.FromHsv((float)rng.NextDouble() * 0.12f + (rng.Next(3) == 0 ? 0.5f : 0), 0.6f, 0.1f + (float)rng.NextDouble() * 0.2f);
                            if (rng.Next(6) != 0) Part("books", a + w / 2, s * (size.Y - 0.06f) / shelves + 0.06f, side * depth * 0.24f, w - 0.02f, 0.26f + (float)rng.NextDouble() * 0.12f, depth * 0.32f);
                            b.VertexColor = Colors.White;
                            a += w;
                        }
                break;
            }
            case Stuff.Bed:
                Part("wood_dark", 0, 0.1f, 0, length, 0.3f, depth);
                Part("linen", 0.05f, 0.4f, 0, length - 0.15f, 0.22f, depth - 0.12f);
                Part("carpet", -0.25f, 0.45f, 0, length - 0.9f, 0.2f, depth - 0.04f);
                foreach (int e in new[] { -1, 1 }) Part("wood", e * (length / 2 - 0.05f), 0, 0, 0.1f, e > 0 ? size.Y + 0.5f : size.Y, depth);
                if (length > 4) // the king's has a canopy
                {
                    foreach (int e in new[] { -1, 1 })
                        foreach (int c in new[] { -1, 1 }) Part("wood_dark", e * (length / 2 - 0.1f), 0, c * (depth / 2 - 0.1f), 0.14f, 2.9f, 0.14f);
                    Part("carpet", 0, 2.8f, 0, length, 0.25f, depth);
                }
                break;
            case Stuff.Barrel:
            {
                float r = size.X / 2 * 0.96f;
                var foot = new Vector3(mid.X, min.Y, mid.Z);
                b.Cylinder("wood", foot, r * 0.82f, r, size.Y / 2, 14, capTop: false);
                b.Cylinder("wood", foot + Vector3.Up * size.Y / 2, r, r * 0.82f, size.Y / 2, 14);
                foreach (float t in new[] { 0.08f, 0.3f, 0.66f, 0.88f }) b.Cylinder("metal_dark", foot + Vector3.Up * size.Y * t, r * (t is > 0.2f and < 0.8f ? 0.97f : 0.88f), r * (t is > 0.2f and < 0.8f ? 0.97f : 0.88f), 0.07f, 14, capTop: false);
                break;
            }
            case Stuff.Crate:
                for (int s = 0, n = Math.Max(1, Mathf.RoundToInt(size.Y / 1.4f)); s < n; s++)
                {
                    float h = size.Y / n, y = s * h;
                    Part("wood", 0, y + 0.03f, 0, length - 0.1f, h - 0.06f, depth - 0.1f);
                    foreach (int e in new[] { -1, 1 })
                    {
                        foreach (int c in new[] { -1, 1 }) Part("wood_dark", e * (length / 2 - 0.07f), y, c * (depth / 2 - 0.07f), 0.14f, h, 0.14f);
                        foreach (float at in new[] { 0, h - 0.13f })
                        {
                            Part("wood_dark", 0, y + at, e * (depth / 2 - 0.04f), length, 0.13f, 0.08f);
                            Part("wood_dark", e * (length / 2 - 0.04f), y + at, 0, 0.08f, 0.13f, depth);
                        }
                    }
                }
                break;
            case Stuff.Hearth:
            {
                // Open towards the middle of the room; the fire is a separate thing
                Part("stone_dark", 0, 0, -depth * 0.3f * Open(k), length, size.Y, depth * 0.4f);
                foreach (int e in new[] { -1, 1 }) Part("stone_dark", e * (length / 2 - 0.3f), 0, 0, 0.6f, size.Y, depth);
                Part("stone", 0, 2.1f, 0, length + 0.2f, 0.35f, depth + 0.15f);
                Part("stone_dark", 0, 2.4f, 0, length, size.Y - 2.4f, depth);
                Part("stone_dark", 0, 0, 0, length, 0.15f, depth);
                break;
            }
            case Stuff.Throne:
                b.Box("wood_dark", new Vector3(mid.X, min.Y + 0.4f, mid.Z), new Vector3(size.X, 0.8f, size.Z), true);
                b.Box("carpet", new Vector3(mid.X, min.Y + 0.85f, mid.Z + 0.1f), new Vector3(size.X - 0.5f, 0.12f, size.Z - 0.3f));
                b.Box("wood_dark", new Vector3(mid.X, min.Y + size.Y / 2, min.Z + 0.12f), new Vector3(size.X, size.Y, 0.24f));
                b.Box("carpet", new Vector3(mid.X, min.Y + 1.75f, min.Z + 0.26f), new Vector3(size.X - 0.5f, 1.5f, 0.06f));
                foreach (int e in new[] { -1, 1 })
                {
                    b.Box("wood_dark", new Vector3(mid.X + e * (size.X / 2 - 0.12f), min.Y + 1.15f, mid.Z), new Vector3(0.24f, 0.14f, size.Z));
                    b.Sphere("brass", new Vector3(mid.X + e * (size.X / 2 - 0.12f), max.Y + 0.1f, min.Z + 0.12f), Vector3.One * 0.16f);
                    b.Sphere("brass", new Vector3(mid.X + e * (size.X / 2 - 0.12f), min.Y + 1.25f, max.Z - 0.1f), Vector3.One * 0.12f);
                }
                break;
            case Stuff.Altar:
                b.Masonry("stone_dark", min, max);
                Part("linen", 0, size.Y, 0, length * 0.6f, 0.03f, depth + 0.1f);
                foreach (int e in new[] { -1, 1 }) b.Cylinder("brass", new Vector3(mid.X + e, max.Y, mid.Z), 0.09f, 0.04f, 0.4f, 8);
                break;
            case Stuff.Tomb:
                Part("stone_dark", 0, 0, 0, length, 0.2f, depth);
                Part("stone", 0, 0.2f, 0, length - 0.2f, size.Y - 0.4f, depth - 0.2f);
                Part("stone_dark", 0, size.Y - 0.2f, 0, length, 0.2f, depth);
                break;
            case Stuff.Anvil:
                Part("wood_dark", 0, 0, 0, 0.6f, 0.6f, 0.5f);
                Part("metal_dark", 0, 0.6f, 0, 0.5f, 0.2f, 0.25f);
                Part("steel", 0, 0.8f, 0, 1.1f, 0.2f, 0.35f);
                break;
            case Stuff.Hedge:
                b.Box("hedge", mid, size);
                for (float a = -length / 2; a <= length / 2; a += 0.45f)
                    b.Sphere("hedge", new Vector3(mid.X, max.Y - 0.12f, mid.Z) + along * a + across * ((float)rng.NextDouble() - 0.5f) * depth * 0.5f, Vector3.One * (0.35f + (float)rng.NextDouble() * 0.25f), 4, 6);
                break;
            case Stuff.Armour:
                Part("stone_dark", 0, 0, 0, size.X, 0.25f, size.Z);
                foreach (int e in new[] { -1, 1 }) b.Cylinder("steel", new Vector3(mid.X + e * 0.13f, min.Y + 0.25f, mid.Z), 0.1f, 0.12f, 0.85f, 8);
                b.Cylinder("steel", new Vector3(mid.X, min.Y + 1.05f, mid.Z), 0.2f, 0.29f, 0.65f, 10);
                foreach (int e in new[] { -1, 1 })
                {
                    b.Sphere("steel", new Vector3(mid.X + e * 0.33f, min.Y + 1.62f, mid.Z), Vector3.One * 0.14f, 5, 8);
                    b.Cylinder("steel", new Vector3(mid.X + e * 0.35f, min.Y + 1.0f, mid.Z), 0.07f, 0.09f, 0.6f, 8);
                }
                b.Cylinder("steel", new Vector3(mid.X, min.Y + 1.72f, mid.Z), 0.13f, 0.15f, 0.2f, 10);
                b.Cylinder("steel", new Vector3(mid.X, min.Y + 1.92f, mid.Z), 0.15f, 0.02f, 0.18f, 10);
                b.Cylinder("wood_dark", new Vector3(mid.X + 0.42f, min.Y + 0.25f, mid.Z + 0.2f), 0.025f, 0.025f, 2.3f, 6);
                b.Cylinder("steel", new Vector3(mid.X + 0.42f, min.Y + 2.5f, mid.Z + 0.2f), 0.06f, 0, 0.35f, 6);
                break;
            case Stuff.Rack:
                foreach (float y in new[] { 0.5f, size.Y - 0.3f }) Part("wood_dark", 0, y, 0, length, 0.12f, 0.3f);
                foreach (int e in new[] { -1, 1 }) Part("wood_dark", e * (length / 2 - 0.08f), 0, 0, 0.16f, size.Y, depth * 0.7f);
                for (float a = -length / 2 + 0.4f; a < length / 2 - 0.2f; a += 0.4f)
                {
                    Part("wood", a, 0.05f, 0.12f, 0.05f, size.Y, 0.05f);
                    Part("steel", a, size.Y, 0.12f, 0.09f, 0.35f, 0.03f);
                }
                break;
            case Stuff.Bars:
                for (float a = -length / 2; a <= length / 2 + 0.01f; a += 0.17f)
                    b.Cylinder("metal_dark", new Vector3(mid.X, min.Y, mid.Z) + along * a, 0.025f, 0.025f, size.Y, 5, capTop: false);
                foreach (float y in new[] { 0.3f, 2.2f, size.Y - 0.3f }) Part("metal_dark", 0, y, 0, length, 0.07f, 0.09f);
                break;
            case Stuff.Trunk:
            {
                var foot = new Vector3(mid.X, min.Y, mid.Z);
                float turn = (float)rng.NextDouble() * 6;
                switch (_p.Id)
                {
                    case SiegeMapId.Kasbah: // a palm
                        b.Cylinder("wood", foot, 0.3f, 0.18f, size.Y, 8, capTop: false);
                        for (int i = 0; i < 9; i++)
                        {
                            float a = turn + Mathf.Tau * i / 9;
                            Vector3 o = new(Mathf.Cos(a), 0, Mathf.Sin(a)), side = new Vector3(-o.Z, 0, o.X) * 0.42f, top = foot + Vector3.Up * size.Y;
                            Vector3 bend = top + o * 1.7f + Vector3.Up * 0.75f, end = top + o * 3.4f + Vector3.Down * 0.5f;
                            foreach (var (l, r) in new[] { (bend - side, bend + side), (bend + side, bend - side) }) // seen from both sides
                            {
                                b.Triangle("hedge", top, l, r, Vector2.Zero, Vector2.Right, Vector2.One);
                                b.Triangle("hedge", end, r, l, Vector2.Zero, Vector2.Right, Vector2.One);
                            }
                        }
                        break;
                    case SiegeMapId.Stronghold: // a fir
                        b.Cylinder("wood_dark", foot, 0.32f, 0.14f, size.Y * 0.7f, 8, capTop: false);
                        for (int i = 0; i < 4; i++) b.Cylinder("hedge", foot + Vector3.Up * size.Y * (0.26f + i * 0.19f), 2.1f - i * 0.45f, 0.1f, size.Y * 0.32f, 9, capTop: false, capBottom: true);
                        break;
                    default:
                        b.Cylinder("wood_dark", foot, 0.34f, 0.22f, size.Y * 0.6f, 8, capTop: false);
                        for (int i = 0; i < 6; i++)
                        {
                            float a = turn + i * 1.05f, r = i == 0 ? 0 : 1.1f;
                            b.Sphere("hedge", foot + new Vector3(Mathf.Cos(a) * r, size.Y * (0.66f + (float)rng.NextDouble() * 0.22f), Mathf.Sin(a) * r), Vector3.One * (1.2f + (float)rng.NextDouble() * 0.5f), 6, 9);
                        }
                        break;
                }
                break;
            }
            case Stuff.Beam:
                b.Box("wood_dark", mid, size, true);
                break;
            case Stuff.Powder:
            {
                // A small barrel with red bands: nobody should take it for ale
                var foot = new Vector3(mid.X, min.Y, mid.Z);
                float r = size.X / 2 * 0.95f, half = size.Y / 2;
                b.Cylinder("wood_dark", foot, r * 0.8f, r, half, 14, capTop: false);
                b.Cylinder("wood_dark", foot + Vector3.Up * half, r, r * 0.8f, half, 14);
                foreach (float t in new[] { 0.06f, 0.88f }) b.Cylinder("metal_dark", foot + Vector3.Up * size.Y * t, r * 0.86f, r * 0.86f, 0.07f, 14, capTop: false);
                b.Cylinder("danger", foot + Vector3.Up * size.Y * 0.36f, r * 1.0f, r * 1.03f, size.Y * 0.14f, 14, capTop: false);
                b.Cylinder("danger", foot + Vector3.Up * size.Y * 0.5f, r * 1.03f, r * 1.0f, size.Y * 0.14f, 14, capTop: false);
                b.Cylinder("linen", foot + Vector3.Up * size.Y, 0.035f, 0.02f, 0.16f, 5);
                break;
            }
            case Stuff.Awning:
            {
                // In stripes, on four poles, sagging a little
                int n = Mathf.Max(2, Mathf.RoundToInt(size.X / 0.8f));
                for (int i = 0; i < n; i++)
                {
                    float w = size.X / n, x = min.X + w * i;
                    string mat = i % 2 == 0 ? "linen" : index % 2 == 0 ? "cloth" : "carpet";
                    b.Box(mat, new Vector3(x + w / 2, mid.Y, mid.Z), new Vector3(w, size.Y * 0.7f, size.Z), true);
                    foreach (float z in new[] { min.Z, max.Z }) b.Box(mat, new Vector3(x + w / 2, min.Y - 0.14f, z), new Vector3(w * 0.96f, 0.3f, 0.03f), true);
                }
                foreach (float x in new[] { min.X + 0.08f, max.X - 0.08f })
                    foreach (float z in new[] { min.Z + 0.08f, max.Z - 0.08f }) b.Cylinder("wood_dark", new Vector3(x, 0, z), 0.05f, 0.05f, min.Y, 6);
                break;
            }
            case Stuff.Chandelier or Stuff.Bell or Stuff.Load:
                break; // these move, see Dangers
            case Stuff.Merlon:
                b.Masonry("stone", min, max);
                b.Box("stone_dark", new Vector3(mid.X, max.Y + 0.06f, mid.Z), new Vector3(size.X + 0.12f, 0.14f, size.Z + 0.12f), true);
                break;
            case Stuff.Stone when Plastered(k):
            {
                double floor = Math.Round(k.Min.Y / SiegeMap.Storey) * SiegeMap.Storey;
                bool foot = k.Min.Y - floor < 0.1 && size.Y > 1.2f && _p.Id != SiegeMapId.Kasbah;
                if (foot)
                {
                    b.Masonry("wood_dark", min - across * 0.03f, new Vector3(max.X, min.Y + 1.05f, max.Z) + across * 0.03f);
                    Part("wood", 0, 1.05f, 0, length, 0.07f, depth + 0.12f);
                }
                b.Masonry("plaster", foot ? min + Vector3.Up * 1.05f : min, max);
                break;
            }
            case Stuff.Paving or Stuff.Planks when k.Min.Y > 1 && size.X > 2 && size.Z > 2:
            {
                // Beams and boards for the room below
                b.Masonry(MaterialOf(k.Stuff), min + Vector3.Up * 0.08f, max);
                b.Box("wood", new Vector3(mid.X, min.Y + 0.05f, mid.Z), new Vector3(size.X, 0.1f, size.Z), true);
                for (float x = Mathf.Ceil(min.X / 2.4f) * 2.4f; x < max.X; x += 2.4f)
                    b.Box("wood_dark", new Vector3(x, min.Y - 0.09f, mid.Z), new Vector3(0.22f, 0.2f, size.Z), true);
                break;
            }
            default:
                b.Masonry(MaterialOf(k.Stuff), min, max);
                break;
        }
    }

    /// <summary>Which way across its length a hearth is open: towards the middle of its room.</summary>
    private int Open(Block k)
    {
        if (_p.RoomAt(k.Middle with { Y = k.Min.Y }) is not { } room) return 1;
        var to = (room.Min + room.Max) * 0.5 - k.Middle;
        return (k.Size.X >= k.Size.Z ? to.Z : to.X) >= 0 ? 1 : -1;
    }

    /// <summary>A panel that took a hit: its stones are shoved about and some are missing.</summary>
    private void Battered(MeshBuilder b, int index, Block k)
    {
        var rng = new Random(index);
        string mat = k.Stuff == Stuff.Gate ? "wood_dark" : Plastered(k) ? "plaster" : "stone";
        Vector3 min = k.Min.ToGd(), size = k.Size.ToGd();
        bool alongX = size.X >= size.Z;
        int nx = Math.Max(1, Mathf.RoundToInt(Mathf.Max(size.X, size.Z) / 0.8f)), ny = Math.Max(1, Mathf.RoundToInt(size.Y / 0.65f));
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < ny; j++)
            {
                Vector3 lo = alongX ? new(size.X * i / nx, size.Y * j / ny, 0) : new(0, size.Y * j / ny, size.Z * i / nx);
                Vector3 hi = alongX ? new(size.X * (i + 1) / nx, size.Y * (j + 1) / ny, size.Z) : new(size.X, size.Y * (j + 1) / ny, size.Z * (i + 1) / nx);
                float thick = alongX ? size.Z : size.X, front = (float)rng.NextDouble() * 0.3f * thick, back = (float)rng.NextDouble() * 0.3f * thick;
                if (alongX) (lo.Z, hi.Z) = (front, size.Z - back);
                else (lo.X, hi.X) = (front, size.X - back);
                b.Masonry(rng.Next(3) == 0 && k.Stuff != Stuff.Gate ? "stone_dark" : mat, min + lo, min + hi);
            }
    }

    private void Rugs(MeshBuilder b, Block k)
    {
        foreach (var (o, y, mat) in _rugs)
        {
            if (Math.Abs(k.Max.Y - y) > 0.05) continue;
            double x0 = Math.Max(o.X0, k.Min.X), x1 = Math.Min(o.X1, k.Max.X), z0 = Math.Max(o.Z0, k.Min.Z), z1 = Math.Min(o.Z1, k.Max.Z);
            if (x1 - x0 > 0.01 && z1 - z0 > 0.01) b.Box(mat, V((x0 + x1) / 2, Math.Max(y, k.Max.Y) + 0.012, (z0 + z1) / 2), V(x1 - x0, 0.024, z1 - z0));
        }
    }

    /// <summary>Rubble under where a part of the building stood, and the new masonry growing in its place.</summary>
    private void Remains(MeshBuilder b, int index, Block k)
    {
        if (!k.Repairable && !k.Frame) return;
        var rng = new Random(index);
        Vector3 min = k.Min.ToGd(), size = k.Size.ToGd();
        bool wood = k.Stuff is Stuff.Gate or Stuff.Planks or Stuff.Palisade or Stuff.Beam or Stuff.Trunk;
        double floor = _p.FloorAt(k.Middle.X, k.Middle.Z, k.Min.Y + 0.15);
        // The foot of a wall leaves a heap, what was higher only a few stones
        int stones = k.Min.Y - floor < 0.2 && !k.Shell ? 9 : 3;
        float spread = stones > 3 ? 0.7f : 0.2f;
        for (int i = 0; i < stones; i++)
        {
            // Low enough to step over, as the rules see an open floor here
            var s = new Vector3(0.25f + (float)rng.NextDouble() * 0.45f, 0.1f + (float)rng.NextDouble() * 0.2f, 0.2f + (float)rng.NextDouble() * 0.35f);
            var at = min + new Vector3((float)rng.NextDouble() * (size.X + spread * 2) - spread, 0, (float)rng.NextDouble() * (size.Z + spread * 2) - spread);
            b.BoxRotated(wood ? "wood_dark" : i % 3 == 0 ? "stone" : "stone_dark", at with { Y = (float)floor + s.Y / 2 }, s, (float)rng.NextDouble() * 3, true);
        }
        double built = k.Repairable ? _p.StrengthOf(index) / (k.Strength / 2) : 0;
        if (built <= 0.05) return;
        if (_p.ShapeOf(index) is { Kind: ShapeKind.Round } part) DrawShell(b, part, (float)built);
        else b.Masonry(wood ? "wood" : "stone", min, min + new Vector3(size.X, size.Y * (float)built, size.Z));
    }

    // ───────────── Roofs, cloth and lights ─────────────

    private void Mesh(MeshBuilder b, bool inside = false) => Here.AddChild(new MeshInstance3D
    {
        Mesh = b.Build(Mats), VisibilityRangeEnd = inside ? (float)InsideSight : 0,
        CastShadow = inside ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On,
    });

    /// <summary>What the map itself says about its roofs, spires, cloth and lamps.</summary>
    private void Dress()
    {
        foreach (var g in _p.Gables)
        {
            // In strips along the ridge, each gone with what is under it
            var (x0, z0, x1, z1) = g.Over;
            double from = g.RidgeAlongX ? x0 : z0, to = g.RidgeAlongX ? x1 : z1;
            int n = Math.Max(1, (int)Math.Round((to - from) / 5));
            for (int i = 0; i < n; i++)
            {
                double a = from + (to - from) * i / n, c = from + (to - from) * (i + 1) / n;
                Borne(g.RidgeAlongX ? Below(a, z0, c, z1, g.Eave) : Below(x0, a, x1, c, g.Eave), true, () => Whole(b => Pitched(b, g, a, c)));
            }
        }
        foreach (var c in _p.Crowns)
            Borne(Below(c.X - c.Radius * 0.7, c.Z - c.Radius * 0.7, c.X + c.Radius * 0.7, c.Z + c.Radius * 0.7, c.Foot), true, () => Whole(b => Topped(b, c)));
        HearthFires();
        foreach (var l in _p.Lamps)
            if (l.Kind == LampKind.Campfire) Borne(Bearers(l.At - new Vec3(0.3, 0.3, 0.3), l.At + new Vec3(0.3, 0, 0.3)), false, () => Hearth.Camp(Here, l.At.ToGd()));
            else Borne(Above(l.At), false, () => Light(l.At, (float)l.Range, (float)l.Energy));
    }

    private void Whole(Action<MeshBuilder> draw, bool inside = false)
    {
        var b = new MeshBuilder();
        draw(b);
        Mesh(b, inside);
    }

    private void HearthFires()
    {
        for (int i = 0; i < _p.Blocks.Count; i++)
            if (_p.Blocks[i] is { Stuff: Stuff.Hearth } k) Borne([i], false, () => HearthFire(k));
    }

    /// <param name="from">This much of it, along the ridge.</param>
    private static void Pitched(MeshBuilder b, Gable g, double from, double to)
    {
        var (x0, z0, x1, z1) = g.Over;
        // Along the ridge and across it
        double r0 = g.RidgeAlongX ? x0 : z0, r1 = g.RidgeAlongX ? x1 : z1, c0 = g.RidgeAlongX ? z0 : x0, c1 = g.RidgeAlongX ? z1 : x1, mid = (c0 + c1) / 2;
        const double over = 0.5;
        bool first = from <= r0 + 0.01, last = to >= r1 - 0.01;
        r0 = first ? r0 - over : from; r1 = last ? r1 + over : to; c0 -= over; c1 += over;
        Vector3 P(double along, double y, double across) => g.RidgeAlongX ? V(along, y, across) : V(across, y, along);
        double low = g.Eave - 0.12, top = g.Eave + g.Height;
        float l = (float)(r1 - r0), slope = (float)Math.Sqrt((c1 - c0) * (c1 - c0) / 4 + g.Height * g.Height), w = (float)(c1 - c0);
        // The winding turns with the direction of the ridge
        void Quad(string mat, Vector3 p, Vector3 q, Vector3 r, Vector3 s, float u, float v)
        {
            if (g.RidgeAlongX) b.Quad(mat, p, q, r, s, new(0, 0), new(u, 0), new(u, v), new(0, v));
            else b.Quad(mat, q, p, s, r, new(u, 0), new(0, 0), new(0, v), new(u, v));
        }
        Quad("roof_slate", P(r0, low, c1), P(r1, low, c1), P(r1, top, mid), P(r0, top, mid), l, slope);
        Quad("roof_slate", P(r1, low, c0), P(r0, low, c0), P(r0, top, mid), P(r1, top, mid), l, slope);
        Quad("wood", P(r1, low, c1), P(r0, low, c1), P(r0, low, c0), P(r1, low, c0), l, w);
        // The gable walls stand back under the eaves
        foreach (var (at, one, two, end) in new[] { (last ? r1 - over : r1, c1 - over, c0 + over, last), (first ? r0 + over : r0, c0 + over, c1 - over, first) })
        {
            Vector3 p = P(at, g.Eave - 0.05, one), q = P(at, g.Eave - 0.05, two), t = P(at, top - 0.2, mid);
            if (!g.RidgeAlongX) (p, q) = (q, p);
            b.Triangle("stone", p, q, t, new(0, 9), new(w, 9), new(w / 2, 9 + (float)g.Height));
            double outwards = at > (r0 + r1) / 2 ? 0.04 : -0.04;
            if (end && g.Height > 3.5) b.Box("window", P(at + outwards, g.Eave + g.Height * 0.32, mid), g.RidgeAlongX ? new Vector3(0.1f, 1.3f, 0.8f) : new Vector3(0.8f, 1.3f, 0.1f), true);
        }
    }

    private static void Topped(MeshBuilder b, Crown c)
    {
        var top = V(c.X, c.Foot, c.Z);
        float r = (float)c.Radius, h = (float)c.Height;
        if (c.Dome)
        {
            b.Cylinder("stone_dark", top + Vector3.Down * 0.5f, r, r + 0.25f, 0.5f, 28);
            const int rings = 9;
            float At(int i) => r * Mathf.Cos(Mathf.Pi / 2 * i / rings);
            float Up(int i) => h * Mathf.Sin(Mathf.Pi / 2 * i / rings);
            for (int i = 0; i < rings; i++) b.Cylinder("roof_slate", top + Vector3.Up * Up(i), At(i), At(i + 1), Up(i + 1) - Up(i), 28, capTop: false);
            b.Cylinder("brass", top + Vector3.Up * (h - 0.1f), 0.08f, 0.03f, 1.4f, 6);
            b.Sphere("brass", top + Vector3.Up * (h + 0.5f), Vector3.One * 0.2f, 6, 8);
            return;
        }
        float lip = Mathf.Min(0.7f, r * 0.2f);
        b.Cylinder("stone_dark", top + Vector3.Down * lip * 2, r, r + lip, lip * 2, 28);
        if (r > 4)
            for (int i = 0; i < 16; i++)
            {
                float a = Mathf.Tau * i / 16;
                b.BoxRotated("stone", top + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (r + 0.4f) + Vector3.Up * 0.65f, new Vector3(1.3f, 1.3f, 0.55f), Mathf.Pi / 2 - a, true);
            }
        b.Cylinder("roof_slate", top + Vector3.Up * (r > 4 ? 1.2f : 0), r + lip * 0.8f, 0, h, 24, capTop: false, capBottom: true);
        b.Cylinder("brass", top + Vector3.Up * (h + (r > 4 ? 1.0f : -0.2f)), 0.07f, 0.03f, 1.5f, 6);
    }

    private void Light(Vec3 at, float range, float energy, bool accent = false) =>
        Here.AddChild(new FireLight { Position = at.ToGd(), OmniRange = range, LightEnergy = energy * 1.7f, LightColor = new Color(1f, 0.62f, 0.32f), Accent = accent });

    private void HearthFire(Block k)
    {
        var side = (k.Size.X >= k.Size.Z ? Vector3.Back : Vector3.Right) * Open(k);
        var foot = V(k.Middle.X, k.Min.Y + 0.15, k.Middle.Z) + side * 0.25f;
        Hearth.Add(Here, foot, 1.1f);
        var glow = foot + side * 1.6f + Vector3.Up * 1.1f;
        Light(new Vec3(glow.X, glow.Y, glow.Z), 11, 5);
    }

    private void Roofs()
    {
        // Corner towers: a corbelled crown, battlements and a spire
        foreach (double sx in new[] { -1.0, 1 })
            foreach (double sz in new[] { -1.0, 1 })
            {
                double x = sx * Palace.TowerX, z = sz * Palace.TowerZ;
                float r = (float)Palace.TowerOuter;
                Borne(Below(x - r * 0.7, z - r * 0.7, x + r * 0.7, z + r * 0.7, Palace.TowerTop), true, () => Whole(b =>
                {
                    var top = V(x, Palace.TowerTop, z);
                    b.Cylinder("stone_dark", top + Vector3.Down * 1.4f, r, r + 0.7f, 1.4f, 28);
                    for (int i = 0; i < 16; i++)
                    {
                        float a = Mathf.Tau * i / 16;
                        b.BoxRotated("stone", top + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (r + 0.4f) + Vector3.Up * 0.65f, new Vector3(1.3f, 1.3f, 0.55f), Mathf.Pi / 2 - a, true);
                    }
                    b.Cylinder("stone", top, r - 0.6f, r - 0.6f, 1.6f, 24, capTop: false);
                    b.Cylinder("roof_slate", top + Vector3.Up * 1.4f, r + 0.3f, 0, 13, 24, capTop: false, capBottom: true);
                    b.Cylinder("brass", top + Vector3.Up * 14.2f, 0.09f, 0.03f, 1.8f, 6);
                }));
                // Lit slits up the stairs, away from the doors
                for (int i = 0; i < 5; i++)
                {
                    float a = (float)(sx > 0 ? 0 : Math.PI) + (i - 2) * 0.55f, y = 2.6f + i * 3.6f;
                    var at = new Vec3(x + Math.Cos(a) * (r - 0.02), y, z + Math.Sin(a) * (r - 0.02));
                    Borne(Around(at, 0.05), false, () => Whole(b => b.BoxRotated("window", at.ToGd(), new Vector3(0.28f, 1.5f, 0.12f), Mathf.Pi / 2 - a, true)));
                }
            }
        // Turrets at the gate
        foreach (double x in new[] { -8.6, 8.6 })
        {
            var top = V(x, Palace.Roof + 3.5, 27);
            Borne(Below(x - 1.5, 25.5, x + 1.5, 28.5, Palace.Roof + 3.5), true, () => Whole(b =>
            {
                b.Cylinder("stone_dark", top + Vector3.Down * 0.9f, 2.2f, 2.7f, 0.9f, 20);
                b.Cylinder("roof_slate", top, 2.8f, 0, 7, 20, capTop: false, capBottom: true);
                b.Cylinder("brass", top + Vector3.Up * 6.8f, 0.06f, 0.02f, 1.2f, 6);
            }));
            foreach (double y in new[] { 7.8, 13.2 }) Borne(Around(new(x, y, 29.1), 0.05), false, () => Whole(b => b.Box("window", V(x, y, 29.18), new Vector3(0.3f, 1.4f, 0.12f), true)));
        }

        // The ridge over the great hall, in strips with a pair of dormers each
        float eave = (float)Palace.Roof + 2.4f, rx = (float)Palace.RidgeX + 0.7f, north = (float)Palace.RidgeNorth - 0.6f, south = (float)Palace.RidgeSouth + 0.6f, h = 10.5f;
        float slope = Mathf.Sqrt(rx * rx + h * h);
        const int strips = 6;
        for (int n = 0; n < strips; n++)
        {
            float z0 = Mathf.Lerp(north, south, n / (float)strips), z1 = Mathf.Lerp(north, south, (n + 1) / (float)strips);
            bool first = n == 0, last = n == strips - 1;
            Borne(Below(-rx, z0, rx, z1, eave), true, () => Whole(b =>
            {
                Vector3 a0 = new(-rx, eave, z0), a1 = new(-rx, eave, z1), c0 = new(rx, eave, z0), c1 = new(rx, eave, z1), t0 = new(0, eave + h, z0), t1 = new(0, eave + h, z1);
                b.Quad("roof_slate", a0, a1, t1, t0, new(z0, 0), new(z1, 0), new(z1, slope), new(z0, slope));
                b.Quad("roof_slate", c1, c0, t0, t1, new(-z1, 0), new(-z0, 0), new(-z0, slope), new(-z1, slope));
                b.Triangle("stone", a1, c1, t1, new(0, 9), new(rx * 2, 9), new(rx, 9 + h));
                b.Triangle("stone", c0, a0, t0, new(0, 9), new(rx * 2, 9), new(rx, 9 + h));
                b.Quad("stone_dark", a1, a0, c0, c1, new(0, 9), new(0, 20), new(20, 20), new(20, 9));
                if (first) b.BoxRotated("window", new Vector3(0, eave + 4, z0 - 0.05f), new Vector3(2.2f, 2.2f, 0.12f), 0, true);
                if (last) b.BoxRotated("window", new Vector3(0, eave + 4, z1 + 0.05f), new Vector3(2.2f, 2.2f, 0.12f), 0, true);
                if (n % 2 != 0) return;
                foreach (int side in new[] { -1, 1 })
                {
                    var at = new Vector3(side * rx * 0.68f, eave + 2.2f, (z0 + z1) / 2);
                    b.Box("stone", at + new Vector3(0, 0.6f, 0), new Vector3(2.6f, 2.6f, 2), true);
                    b.Box("window", at + new Vector3(side * 1.32f, 0.7f, 0), new Vector3(0.06f, 1.3f, 0.9f), true);
                    b.PyramidRoof("roof_slate", at + Vector3.Up * 1.9f, 1.6f, 1.3f, 1.8f);
                }
            }));
        }
    }

    private static readonly (Rect, double, string)[] PalaceRugs =
    [
        (new(-1.6, -20.6, 1.6, 9.4), Palace.Main, "carpet"), (new(-1.6, 10.6, 1.6, 25.2), Palace.Main, "carpet"), (new(-3, -25.2, 3, -21.8), Palace.Main + 0.7, "carpet"),
        (new(-31, 4.5, -23, 10.5), Palace.Upper, "carpet"), (new(-30, -16.5, -22, -11.5), Palace.Upper, "carpet"), (new(-27.2, 10.6, -24.8, 22.2), Palace.Main, "carpet"),
        (new(22.5, -23, 29.5, 1.5), Palace.Upper, "cloth"),
    ];

    /// <summary>Banners and chandeliers.</summary>
    private void Comforts()
    {
        // On the pillars of the great hall, facing the carpet
        foreach (double x in new[] { -11.0, 11 })
            foreach (double z in new[] { -19.5, -14.8, -10.2, -4.8, -0.2, 4.5 })
            {
                float side = x < 0 ? 1 : -1;
                Borne(Around(new(x, Palace.Upper + 3.4, z), 0.1), true, () => Whole(b =>
                {
                    b.Box("cloth", V(x + side * 0.52, Palace.Upper + 1.9, z), new Vector3(0.05f, 3.2f, 0.75f), true);
                    b.Box("brass", V(x + side * 0.55, Palace.Upper + 3.5, z), new Vector3(0.08f, 0.08f, 0.95f), true);
                }, inside: true));
            }
        foreach (var (x, ceiling, z, drop, r) in new[] { (26.0, Palace.Roof - 0.5, -17.5, 1.6f, 1.2f), (26, Palace.Roof - 0.5, -3.5, 1.6f, 1.2f), (28, Palace.Upper - 0.5, -1.2, 1.5f, 1f), (-26, Palace.Upper - 0.5, -19, 1.3f, 1f) })
            Borne(Above(new(x, ceiling - drop, z)), true, () => Whole(b => Chandelier(b, x, ceiling, z, drop, r), inside: true));
    }

    private static void Chandelier(MeshBuilder b, double x, double ceiling, double z, float drop, float r)
    {
        var c = V(x, ceiling - drop, z);
        b.Tube("metal_dark", c, V(x, ceiling, z), 0.025f, 0.025f, 5);
        b.Torus("metal_dark", c, r, 0.06f, 20, 5);
        for (int i = 0; i < 8; i++)
        {
            float a = Mathf.Tau * i / 8;
            var p = c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
            b.Cylinder("linen", p, 0.05f, 0.05f, 0.2f, 6);
            b.Sphere("flame", p + Vector3.Up * 0.28f, new Vector3(0.035f, 0.09f, 0.035f), 4, 6);
            if (i % 2 == 0) b.Tube("metal_dark", c + Vector3.Up * r * 0.8f, p, 0.02f, 0.02f, 4);
        }
    }

    /// <summary>Lamps without shadows and only as many as a weak card can light.</summary>
    private void Lights()
    {
        void Lamp(double x, double y, double z, float range, float energy, bool accent = false) => Borne(Above(new(x, y, z)), false, () => Light(new Vec3(x, y, z), range, energy, accent));
        void Torch(double x, double y, double z, double ox, double oz)
        {
            Vector3 dir = V(ox, 0, oz), at = V(x, y, z);
            Borne(Around(new(x - ox * 0.3, y, z - oz * 0.3), 0.1), false, () =>
            {
                Whole(b =>
                {
                    b.Tube("metal_dark", at, at + dir * 0.35f + Vector3.Up * 0.25f, 0.035f, 0.035f, 5);
                    b.Cylinder("metal_dark", at + dir * 0.35f + Vector3.Up * 0.2f, 0.07f, 0.13f, 0.2f, 8);
                }, inside: true);
                Hearth.Add(Here, at + dir * 0.35f + Vector3.Up * 0.36f, 0.4f);
                Light(new Vec3(x + ox * 0.9, y + 0.6, z + oz * 0.9), 10, 2.6f);
            });
        }
        // Fires in the hearths
        HearthFires();
        Lamp(0, Palace.Roof - 6.5, -16.5, 17, 5);
        Lamp(0, Palace.Roof - 6.5, 0, 17, 5);
        Lamp(0, Palace.Roof - 6.8, 19, 15, 4.5f);
        foreach (double z in new[] { -17.5, -3.5 }) Lamp(26, Palace.Roof - 2.6, z, 13, 3.6f);
        Lamp(28, Palace.Upper - 2.4, -1.2, 11, 3);
        Lamp(-26, Palace.Upper - 2.2, -19, 12, 3.2f);
        Lamp(-26, Palace.Main + 3.6, -11.8, 12, 3.4f);
        Lamp(-33, Palace.Main + 3.2, -16, 9, 2.4f, accent: true);
        Lamp(-26, Palace.Main + 3, 22, 11, 3);
        Lamp(-26, Palace.Main + 3.4, 13.5, 10, 2.4f, accent: true);
        Lamp(20, Palace.Main + 3.4, 13, 10, 2.8f);
        Lamp(-26, Palace.Upper + 3, -10, 12, 3);
        Lamp(26, Palace.Upper + 3, 14, 12, 3);
        Lamp(-26, Palace.Main + 3.4, 2, 12, 3);
        Lamp(24, Palace.Main + 3.4, -18, 12, 3);
        // The cellars: torches on pillars
        Torch(-9 + 0.55, 2.3, -12, 1, 0);
        Torch(9 - 0.55, 2.3, -4, -1, 0);
        Torch(-8 + 0.55, 2.3, 18, 1, 0);
        Torch(8 - 0.55, 2.3, 18, -1, 0);
        Torch(-31 + 0.45, 2.3, -10, 1, 0);
        Torch(-20.5 - 0.3, 2.3, -21.5, -1, 0);
        Torch(31 - 0.45, 2.3, -14, -1, 0);
        Lamp(-26, 3, 15, 13, 2.6f);
        Lamp(26, 3, 12, 13, 2.6f);
        // Tower stairs
        foreach (double sx in new[] { -1.0, 1 })
            foreach (double sz in new[] { -1.0, 1 })
                foreach (double y in new[] { 3.4, 9.0, 14.5 }) Lamp(sx * Palace.TowerX, y, sz * Palace.TowerZ - 3, 8, 2.4f);
        // Outside: braziers by the front steps, fires in the camp
        foreach (double x in new[] { -6.0, 6 }) Hearth.Camp(this, V(x, 0, 41.5));
        foreach (double x in new[] { -30.0, 12 }) Hearth.Camp(this, V(x, 0, 96));
        foreach (double x in new[] { -30.0, 30 }) Hearth.Camp(this, V(x, 0, 50));
    }
}
