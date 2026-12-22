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
    private bool Plastered(Block k) => k.Stuff == Stuff.Stone && k.Repairable && _p.Id != SiegeMapId.Stronghold && (_p is not Palace || k.Min.Y >= Palace.Main) && k.Min.Y < _p.MendTop - 0.1
        && Math.Abs(Math.Min(k.Size.X, k.Size.Z) - Palace.InnerWall) < 0.01;

    public static SiegeMapView Create(SiegeMap p)
    {
        var v = new SiegeMapView { Name = "Castle", _p = p };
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
        foreach (var key in v._chunks.Keys) v.Make(key);
        v.Stairs();
        v.Towers();
        if (p is Palace)
        {
            v.Roofs();
            v.Comforts();
            v.Lights();
        }
        else v.Dress();
        v.Dangers();
        v.Flag();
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
        if (_hanging.TryGetValue(block, out var h)) Fall(h, fell);
    }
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
            !(b.Repairable || b.Stuff is Stuff.Stone or Stuff.DarkStone or Stuff.Paving or Stuff.Planks or Stuff.Glass or Stuff.Palisade or Stuff.Hedge or Stuff.Chimney or Stuff.Sandbags or Stuff.Merlon or Stuff.Trunk or Stuff.Beam or Stuff.Powder or Stuff.Awning or Stuff.Load));

    public override void _Process(double delta)
    {
        Move((float)delta);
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
            else if (block.Repairable && _p.StrengthOf(i) < block.Strength * 0.75) Battered(b, i, block);
            else Draw(b, i, block);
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
                Part("stone_dark", 0, 0, 0, size.X, 0.35f, size.X);
                b.Cylinder("stone_dark", new Vector3(mid.X, min.Y + 0.35f, mid.Z), r * 0.92f, r * 0.76f, 0.3f, 16);
                b.Cylinder("stone", new Vector3(mid.X, min.Y + 0.6f, mid.Z), r * 0.76f, r * 0.7f, size.Y - 1.3f, 16, capTop: false);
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

    /// <summary>Rubble where a wall stood, and the new masonry growing out of it.</summary>
    private void Remains(MeshBuilder b, int index, Block k)
    {
        if (!k.Repairable) return;
        var rng = new Random(index);
        Vector3 min = k.Min.ToGd(), size = k.Size.ToGd();
        double floor = Math.Round(k.Min.Y / SiegeMap.Storey) * SiegeMap.Storey;
        string mat = k.Stuff == Stuff.Gate ? "wood_dark" : "stone_dark";
        if (Math.Abs(k.Min.Y - floor) < 0.1)
            for (int i = 0; i < 9; i++)
            {
                // Low enough to step over, as the rules see an open floor here
                var s = new Vector3(0.25f + (float)rng.NextDouble() * 0.45f, 0.1f + (float)rng.NextDouble() * 0.2f, 0.2f + (float)rng.NextDouble() * 0.35f);
                float spread = 0.7f;
                b.BoxRotated(mat, min + new Vector3((float)rng.NextDouble() * (size.X + spread * 2) - spread, s.Y / 2, (float)rng.NextDouble() * (size.Z + spread * 2) - spread), s, (float)rng.NextDouble() * 3, true);
            }
        double built = _p.StrengthOf(index) / (k.Strength / 2);
        if (built > 0.05) b.Masonry(k.Stuff == Stuff.Gate ? "wood" : "stone", min, min + new Vector3(size.X, size.Y * (float)built, size.Z));
    }

    // ───────────── What never falls ─────────────

    private void Mesh(MeshBuilder b, bool inside = false) => AddChild(new MeshInstance3D
    {
        Mesh = b.Build(Mats), VisibilityRangeEnd = inside ? (float)InsideSight : 0,
        CastShadow = inside ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On,
    });

    private void Stairs()
    {
        foreach (var f in _p.Flights)
        {
            var b = new MeshBuilder();
            if (f.Ladder) { Ladder(b, f); Mesh(b); continue; }
            bool x = f.Up is Climb.East or Climb.West;
            double run = x ? f.X1 - f.X0 : f.Z1 - f.Z0;
            int n = (int)Math.Round((f.Y1 - f.Y0) / 0.23);
            for (int i = 0; i < n; i++)
            {
                double a = run * i / n, c = run * (i + 1) / n;
                double x0 = f.X0, x1 = f.X1, z0 = f.Z0, z1 = f.Z1;
                if (x) (x0, x1) = (f.X0 + a, f.X0 + c);
                else (z0, z1) = (f.Z0 + a, f.Z0 + c);
                double top = f.HeightAt((x0 + x1) / 2, (z0 + z1) / 2);
                b.Masonry("paving", V(x0, f.Filled ? f.Y0 : Math.Max(f.Y0, top - Flight.Thickness), z0), V(x1, top, z1));
            }
            Mesh(b);
        }
        foreach (var s in _p.Spirals)
        {
            const int steps = 20;
            for (int turn = 0; turn <= s.Turns; turn++)
            {
                var b = new MeshBuilder();
                for (int i = 0; i < steps; i++)
                {
                    bool landing = turn == s.Turns;
                    if (landing && (i + 0.5) / steps > Spiral.Landing) break;
                    double a0 = s.Angle0 + Math.Tau * i / steps, a1 = s.Angle0 + Math.Tau * (i + 1) / steps;
                    double y = landing ? s.Top : s.Y0 + s.Pitch * (turn + (i + 0.5) / steps), low = y - Spiral.Thickness;
                    Vector3 P(double a, double r, double h) => V(s.X + Math.Cos(a) * r, h, s.Z + Math.Sin(a) * r);
                    Vector3 i0 = P(a0, s.Inner, y), i1 = P(a1, s.Inner, y), o0 = P(a0, s.Outer, y), o1 = P(a1, s.Outer, y), d = Vector3.Down * (float)Spiral.Thickness;
                    float w = (float)(s.Outer - s.Inner), l = (float)((a1 - a0) * s.Outer);
                    b.Quad("paving", i0, i1, o1, o0, new(0, 0), new(0, l / 2), new(w, l), new(w, 0));
                    b.Quad("stone_dark", o0 + d, o1 + d, i1 + d, i0 + d, new(w, 9), new(w, 9 + l), new(0, 9 + l), new(0, 9));
                    b.Quad("stone_dark", i0 + d, i0, o0, o0 + d, new(0, 9), new(0, 9.35f), new(w, 9.35f), new(w, 9));
                    b.Quad("stone_dark", o1 + d, o1, i1, i1 + d, new(0, 9), new(0, 9.35f), new(w, 9.35f), new(w, 9));
                }
                Mesh(b, inside: true);
            }
        }
    }

    /// <summary>Round walls, with their doorways cut out.</summary>
    private void Towers()
    {
        foreach (var r in _p.Rounds)
        {
            var b = new MeshBuilder();
            if (r.Inner <= 0)
            {
                b.Cylinder("stone", V(r.X, r.Y0, r.Z), (float)r.Outer, (float)r.Outer, (float)(r.Y1 - r.Y0), r.Outer > 1.5 ? 20 : 12);
                Mesh(b);
                continue;
            }
            bool doors = r.DoorSills.Length > 0;
            Vector3 P(double a, double rad, double y) => V(r.X + Math.Cos(a) * rad, y, r.Z + Math.Sin(a) * rad);
            void Face(double a0, double a1, double rad, bool outside, double y0, double y1)
            {
                float u0 = (float)(a0 * rad), u1 = (float)(a1 * rad), v0 = (float)y0 + 2, v1 = (float)y1 + 2;
                if (outside) b.Quad("stone", P(a1, rad, y0), P(a0, rad, y0), P(a0, rad, y1), P(a1, rad, y1), new(u1, v0), new(u0, v0), new(u0, v1), new(u1, v1));
                else b.Quad("stone", P(a0, rad, y0), P(a1, rad, y0), P(a1, rad, y1), P(a0, rad, y1), new(u0, v0), new(u1, v0), new(u1, v1), new(u0, v1));
            }
            const int around = 28;
            foreach (var (rad, outside) in new[] { (r.Outer, true), (r.Inner, false) })
            {
                double half = doors ? Math.Asin(RoundWall.DoorHalf / rad) : 0, from = r.DoorAngle + half, span = Math.Tau - 2 * half;
                for (int i = 0; i < around; i++) Face(from + span * i / around, from + span * (i + 1) / around, rad, outside, r.Y0, r.Y1);
                if (!doors) continue;
                double low = r.Y0;
                foreach (double sill in r.DoorSills.Append(r.Y1))
                {
                    if (sill > low) Face(r.DoorAngle - half, r.DoorAngle + half, rad, outside, low, sill);
                    low = sill + RoundWall.DoorHeight;
                }
            }
            double inner = doors ? Math.Asin(RoundWall.DoorHalf / r.Inner) : 0, outer = doors ? Math.Asin(RoundWall.DoorHalf / r.Outer) : 0;
            foreach (double sill in r.DoorSills)
            {
                double top = sill + RoundWall.DoorHeight;
                Vector3 l0 = P(r.DoorAngle - inner, r.Inner, sill), l1 = P(r.DoorAngle - outer, r.Outer, sill), h = Vector3.Up * (float)RoundWall.DoorHeight;
                Vector3 r0 = P(r.DoorAngle + inner, r.Inner, sill), r1 = P(r.DoorAngle + outer, r.Outer, sill);
                b.Quad("stone_dark", l1, l0, l0 + h, l1 + h, new(0, 9), new(1.2f, 9), new(1.2f, 12), new(0, 12));
                b.Quad("stone_dark", r0, r1, r1 + h, r0 + h, new(0, 9), new(1.2f, 9), new(1.2f, 12), new(0, 12));
                b.Quad("stone_dark", l0 + h, r0 + h, r1 + h, l1 + h, new(0, 9), new(2.6f, 9), new(2.6f, 10.2f), new(0, 10.2f));
                if (sill > 0) b.Quad("paving", l1, r1, r0, l0, new(0, 9), new(2.6f, 9), new(2.6f, 10.2f), new(0, 10.2f));
            }
            // The rim of a low wall (the well)
            for (int i = 0; i < around; i++)
            {
                double a0 = Math.Tau * i / around, a1 = Math.Tau * (i + 1) / around;
                b.Quad("stone_dark", P(a0, r.Inner, r.Y1), P(a1, r.Inner, r.Y1), P(a1, r.Outer, r.Y1), P(a0, r.Outer, r.Y1), new(0, 9), new(0, 10), new(1, 10), new(1, 9));
            }
            Mesh(b);
        }
    }

    /// <summary>What the map itself says about its roofs, spires, cloth and lamps.</summary>
    private void Dress()
    {
        var b = new MeshBuilder();
        foreach (var g in _p.Gables) Pitched(b, g);
        Mesh(b);
        b = new MeshBuilder();
        foreach (var c in _p.Crowns) Topped(b, c);
        Mesh(b);

        var rugs = new MeshBuilder();
        foreach (var c in _p.Cloths)
        {
            var (x0, z0, x1, z1) = c.Over;
            rugs.Box(c.Blue ? "cloth" : "carpet", V((x0 + x1) / 2, c.Y + 0.03, (z0 + z1) / 2), V(x1 - x0, 0.024, z1 - z0));
        }
        Mesh(rugs, inside: true);

        foreach (var k in _p.Blocks)
            if (k.Stuff == Stuff.Hearth) HearthFire(k);
        b = new MeshBuilder();
        foreach (var l in _p.Lamps)
        {
            if (l.Kind == LampKind.Campfire) { Hearth.Camp(this, l.At.ToGd()); continue; }
            Light(l.At, (float)l.Range, (float)l.Energy);
        }
        Mesh(b, inside: true);
    }

    private static void Pitched(MeshBuilder b, Gable g)
    {
        var (x0, z0, x1, z1) = g.Over;
        // Along the ridge and across it
        double r0 = g.RidgeAlongX ? x0 : z0, r1 = g.RidgeAlongX ? x1 : z1, c0 = g.RidgeAlongX ? z0 : x0, c1 = g.RidgeAlongX ? z1 : x1, mid = (c0 + c1) / 2;
        const double over = 0.5;
        r0 -= over; r1 += over; c0 -= over; c1 += over;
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
        foreach (var (at, first, second) in new[] { (r1 - over, c1 - over, c0 + over), (r0 + over, c0 + over, c1 - over) })
        {
            Vector3 p = P(at, g.Eave - 0.05, first), q = P(at, g.Eave - 0.05, second), t = P(at, top - 0.2, mid);
            if (!g.RidgeAlongX) (p, q) = (q, p);
            b.Triangle("stone", p, q, t, new(0, 9), new(w, 9), new(w / 2, 9 + (float)g.Height));
            double outwards = at > (r0 + r1) / 2 ? 0.04 : -0.04;
            if (g.Height > 3.5) b.Box("window", P(at + outwards, g.Eave + g.Height * 0.32, mid), g.RidgeAlongX ? new Vector3(0.1f, 1.3f, 0.8f) : new Vector3(0.8f, 1.3f, 0.1f), true);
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
        AddChild(new FireLight { Position = at.ToGd(), OmniRange = range, LightEnergy = energy * 1.7f, LightColor = new Color(1f, 0.62f, 0.32f), Accent = accent });

    private void HearthFire(Block k)
    {
        var side = (k.Size.X >= k.Size.Z ? Vector3.Back : Vector3.Right) * Open(k);
        var foot = V(k.Middle.X, k.Min.Y + 0.15, k.Middle.Z) + side * 0.25f;
        Hearth.Add(this, foot, 1.1f);
        var glow = foot + side * 1.6f + Vector3.Up * 1.1f;
        Light(new Vec3(glow.X, glow.Y, glow.Z), 11, 5);
    }

    private void Roofs()
    {
        // Corner towers: a corbelled crown, battlements and a spire
        var b = new MeshBuilder();
        foreach (double sx in new[] { -1.0, 1 })
            foreach (double sz in new[] { -1.0, 1 })
            {
                var top = V(sx * Palace.TowerX, Palace.TowerTop, sz * Palace.TowerZ);
                float r = (float)Palace.TowerOuter;
                b.Cylinder("stone_dark", top + Vector3.Down * 1.4f, r, r + 0.7f, 1.4f, 28);
                for (int i = 0; i < 16; i++)
                {
                    float a = Mathf.Tau * i / 16;
                    b.BoxRotated("stone", top + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (r + 0.4f) + Vector3.Up * 0.65f, new Vector3(1.3f, 1.3f, 0.55f), Mathf.Pi / 2 - a, true);
                }
                b.Cylinder("stone", top, r - 0.6f, r - 0.6f, 1.6f, 24, capTop: false);
                b.Cylinder("roof_slate", top + Vector3.Up * 1.4f, r + 0.3f, 0, 13, 24, capTop: false, capBottom: true);
                b.Cylinder("brass", top + Vector3.Up * 14.2f, 0.09f, 0.03f, 1.8f, 6);
                // Lit slits up the stairs, away from the doors
                for (int i = 0; i < 5; i++)
                {
                    float a = (float)(sx > 0 ? 0 : Math.PI) + (i - 2) * 0.55f, y = 2.6f + i * 3.6f;
                    b.BoxRotated("window", V(sx * Palace.TowerX, y, sz * Palace.TowerZ) + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (r - 0.02f), new Vector3(0.28f, 1.5f, 0.12f), Mathf.Pi / 2 - a, true);
                }
            }
        // Turrets at the gate
        foreach (double x in new[] { -8.6, 8.6 })
        {
            var top = V(x, Palace.Roof + 3.5, 27);
            b.Cylinder("stone_dark", top + Vector3.Down * 0.9f, 2.2f, 2.7f, 0.9f, 20);
            b.Cylinder("roof_slate", top, 2.8f, 0, 7, 20, capTop: false, capBottom: true);
            b.Cylinder("brass", top + Vector3.Up * 6.8f, 0.06f, 0.02f, 1.2f, 6);
            foreach (double y in new[] { 7.8, 13.2 }) b.Box("window", V(x, y, 29.18), new Vector3(0.3f, 1.4f, 0.12f), true);
        }
        Mesh(b);

        // The ridge over the great hall
        b = new MeshBuilder();
        float eave = (float)Palace.Roof + 2.4f, rx = (float)Palace.RidgeX + 0.7f, z0 = (float)Palace.RidgeNorth - 0.6f, z1 = (float)Palace.RidgeSouth + 0.6f, h = 10.5f;
        float slope = Mathf.Sqrt(rx * rx + h * h);
        Vector3 a0 = new(-rx, eave, z0), a1 = new(-rx, eave, z1), c0 = new(rx, eave, z0), c1 = new(rx, eave, z1), t0 = new(0, eave + h, z0), t1 = new(0, eave + h, z1);
        b.Quad("roof_slate", a0, a1, t1, t0, new(0, 0), new(z1 - z0, 0), new(z1 - z0, slope), new(0, slope));
        b.Quad("roof_slate", c1, c0, t0, t1, new(0, 0), new(z1 - z0, 0), new(z1 - z0, slope), new(0, slope));
        b.Triangle("stone", a1, c1, t1, new(0, 9), new(rx * 2, 9), new(rx, 9 + h));
        b.Triangle("stone", c0, a0, t0, new(0, 9), new(rx * 2, 9), new(rx, 9 + h));
        b.Quad("stone_dark", a1, a0, c0, c1, new(0, 9), new(0, 20), new(20, 20), new(20, 9));
        foreach (float z in new[] { z0 - 0.05f, z1 + 0.05f }) b.BoxRotated("window", new Vector3(0, eave + 4, z), new Vector3(2.2f, 2.2f, 0.12f), 0, true);
        // Dormers
        foreach (int side in new[] { -1, 1 })
            foreach (float z in new[] { -15f, -6, 3 })
            {
                var at = new Vector3(side * rx * 0.68f, eave + 2.2f, z);
                b.Box("stone", at + new Vector3(0, 0.6f, 0), new Vector3(2.6f, 2.6f, 2), true);
                b.Box("window", at + new Vector3(side * 1.32f, 0.7f, 0), new Vector3(0.06f, 1.3f, 0.9f), true);
                b.PyramidRoof("roof_slate", at + Vector3.Up * 1.9f, 1.6f, 1.3f, 1.8f);
            }
        Mesh(b);
    }

    /// <summary>Carpets, banners and chandeliers; they hang only on things that never fall.</summary>
    private void Comforts()
    {
        var b = new MeshBuilder();
        void Rug(double x0, double z0, double x1, double z1, double floor, string mat = "carpet")
        {
            b.Box(mat, V((x0 + x1) / 2, floor + 0.012, (z0 + z1) / 2), V(x1 - x0, 0.024, z1 - z0));
        }
        Rug(-1.6, -20.6, 1.6, 9.4, Palace.Main);
        Rug(-1.6, 10.6, 1.6, 25.2, Palace.Main);
        Rug(-3, -25.2, 3, -21.8, Palace.Main + 0.7);
        Rug(-31, 4.5, -23, 10.5, Palace.Upper);
        Rug(-30, -16.5, -22, -11.5, Palace.Upper);
        Rug(-27.2, 10.6, -24.8, 22.2, Palace.Main);
        Rug(22.5, -23, 29.5, 1.5, Palace.Upper, "cloth");
        // Banners on the pillars of the great hall, facing the carpet
        foreach (double x in new[] { -11.0, 11 })
            foreach (double z in new[] { -19.5, -14.8, -10.2, -4.8, -0.2, 4.5 })
            {
                float side = x < 0 ? 1 : -1;
                b.Box("cloth", V(x + side * 0.52, Palace.Upper + 1.9, z), new Vector3(0.05f, 3.2f, 0.75f), true);
                b.Box("brass", V(x + side * 0.55, Palace.Upper + 3.5, z), new Vector3(0.08f, 0.08f, 0.95f), true);
            }
        foreach (double z in new[] { -17.5, -3.5 }) Chandelier(b, 26, Palace.Roof - 0.5, z, 1.6f, 1.2f);
        Chandelier(b, 28, Palace.Upper - 0.5, -1.2, 1.5f, 1);
        Chandelier(b, -26, Palace.Upper - 0.5, -19, 1.3f, 1);
        Mesh(b, inside: true);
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
        void Lamp(double x, double y, double z, float range, float energy, bool accent = false) => Light(new Vec3(x, y, z), range, energy, accent);
        void Torch(double x, double y, double z, double ox, double oz)
        {
            var dir = V(ox, 0, oz);
            var b = new MeshBuilder();
            var at = V(x, y, z);
            b.Tube("metal_dark", at, at + dir * 0.35f + Vector3.Up * 0.25f, 0.035f, 0.035f, 5);
            b.Cylinder("metal_dark", at + dir * 0.35f + Vector3.Up * 0.2f, 0.07f, 0.13f, 0.2f, 8);
            Mesh(b, inside: true);
            Hearth.Add(this, at + dir * 0.35f + Vector3.Up * 0.36f, 0.4f);
            Lamp(x + ox * 0.9, y + 0.6, z + oz * 0.9, 10, 2.6f);
        }
        // Fires in the hearths
        foreach (var k in _p.Blocks)
        {
            if (k.Stuff == Stuff.Hearth) HearthFire(k);
        }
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
