using System.Collections.Generic;
using System.Threading.Tasks;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>
/// A building (towers, gatehouse, keep, hall, fortifications) that shells can take apart: everything above the
/// broken line of <see cref="CastleRuins"/> is cut off the mesh, the hollow inside gets walls, the fallen stones pile up.
/// </summary>
public partial class RuinModel : Node3D
{
    private MeshBuilder _whole = null!;
    private IReadOnlyDictionary<string, Material> _mats = null!;
    private MeshInstance3D _mesh = null!;
    private ArrayMesh _intact = null!;
    private bool _rubble;
    private readonly List<(Node3D node, Vector3 at)> _props = new();
    private int _version, _shape;
    private bool _hurry;
    private float _wait;
    /// <summary>Cutting takes up to a few hundred ms, so it runs beside the game; the blast hides the delay.</summary>
    private Task<ArrayMesh>? _job;

    /// <param name="rubble">This model also shows the fallen stones (one model per castle does).</param>
    public static RuinModel Create(string name, MeshBuilder whole, IReadOnlyDictionary<string, Material> mats, bool rubble)
    {
        var m = new RuinModel { Name = name, _whole = whole, _mats = mats, _rubble = rubble, _intact = whole.Build(mats) };
        m.AddChild(m._mesh = new MeshInstance3D { Name = "Mesh", Mesh = m._intact });
        return m;
    }

    /// <summary>Something fixed to the building at this point: it goes when the stone under it does.</summary>
    public Node3D Prop(Vector3 at)
    {
        var node = new Node3D();
        AddChild(node);
        _props.Add((node, at));
        return node;
    }

    /// <param name="now">A shell has just landed: no waiting. Repairs show in steps.</param>
    public void Tick(CastleRuins ruins, bool now, float dt)
    {
        _wait -= dt;
        _hurry |= now;
        if (_job != null)
        {
            if (!_job.IsCompleted) return;
            _mesh.Mesh = _job.Result;
            _job = null;
        }
        if (_version == ruins.Version || (_wait > 0 && !_hurry) || !IsVisibleInTree()) return;
        _version = ruins.Version;
        _hurry = false;
        var shape = new System.HashCode();
        bool broken = false;
        foreach (var b in ruins.All)
        {
            if (CastleRuins.IsWall(b.Part)) continue;
            broken = true;
            shape.Add((b.Part, b.X, b.Z, (int)(b.Damage / 6)));
        }
        int hash = broken ? shape.ToHashCode() : 0;
        if (hash == _shape) return;
        _shape = hash;
        _wait = 2;
        foreach (var (node, at) in _props) node.Visible = at.Y < ruins.TopAt(at.X, at.Z);
        if (!broken)
        {
            _mesh.Mesh = _intact;
            return;
        }
        var still = ruins.Copy();
        _job = Task.Run(() => Broken(still));
    }

    /// <summary>The engine must not shut down under a mesh that is still being built: that crashes the game on the way out.</summary>
    public override void _ExitTree()
    {
        if (_job != null) Task.WaitAny(_job);
    }

    private ArrayMesh Broken(CastleRuins ruins)
    {
        var cut = _whole.Cut((min, max) => Clear(ruins, min, max), p => Gone(ruins, p));
        if (_rubble)
            foreach (var b in ruins.All)
                if (!CastleRuins.IsWall(b.Part)) Rubble(cut, b);
        return cut.Build(_mats);
    }

    private static bool Clear(CastleRuins ruins, Vector3 min, Vector3 max)
    {
        foreach (var b in ruins.All)
        {
            if (CastleRuins.IsWall(b.Part)) continue;
            double x = Mathf.Clamp(b.X, min.X, max.X) - b.X, z = Mathf.Clamp(b.Z, min.Z, max.Z) - b.Z, r = b.Radius + 2.2;
            if (x * x + z * z < r * r && max.Y > ruins.TopAt(b.X, b.Z) - 1) return false;
        }
        return true;
    }

    /// <summary>The broken edge is stepped and uneven, but nothing is left hanging over a gap.</summary>
    private static bool Gone(CastleRuins ruins, Vector3 p)
    {
        int stone = Mathf.FloorToInt(p.X / 0.9f) * 73 + Mathf.FloorToInt(p.Z / 0.9f) * 8209 + 5_000_000;
        var (px, pz) = (p.X, p.Z);
        return p.Y > ruins.TopAt(px + Noise(stone, 1, 0) * 0.2f - 0.1f, pz + Noise(stone, 2, 0) * 0.2f - 0.1f) + Noise(stone, 3, 0) * 1.4f - 0.7f;
    }

    internal static float Noise(int a, int b, int c) => Rng.Hash((ulong)(a * 7919L + b), (ulong)(c + 31)) % 1000 / 1000f;

    /// <summary>What fell down: a heap, highest in the middle of the breach. Along a wall it lies on both sides.</summary>
    internal static void Rubble(MeshBuilder b, CastleRuins.Breach breach)
    {
        bool wall = CastleRuins.IsWall(breach.Part);
        int count = Mathf.Clamp((int)(breach.Damage * 0.6), 4, 130);
        float heap = Mathf.Min(1.7f, (float)breach.Damage / 70f), reach = 1.8f + heap * 1.3f, radius = (float)breach.Radius;
        int seed = (int)breach.Part * 4000 + 2000 + Mathf.RoundToInt(breach.X * 4) * 31 + Mathf.RoundToInt(breach.Z * 4);
        var centre = new Vector3((float)breach.X, 0, (float)breach.Z);
        for (int k = 0; k < count; k++)
        {
            float a = Noise(seed, k, 1) * 2 - 1, d = Mathf.Pow(Noise(seed, k, 2), 1.4f), s = 0.22f + Noise(seed, k, 3) * 0.42f;
            Vector3 at;
            if (wall)
            {
                float o = (Noise(seed, k, 4) < 0.5f ? -1 : 1) * (CastleModel.WallT / 2 - 0.1f + d * reach);
                at = WallView.Along(breach.Part) * a * radius * 1.15f + WallView.Outward(breach.Part) * o;
            }
            else
            {
                float o = d * (radius + reach);
                at = new Vector3(Mathf.Cos(a * Mathf.Pi) * o, 0, Mathf.Sin(a * Mathf.Pi) * o);
                a = 0;
            }
            if ((centre + at).Length() < 6) continue; // the gun's pit
            at.Y = heap * (1 - d) * (1 - a * a) * Noise(seed, k, 5) + s * 0.3f;
            float g = 0.7f + Noise(seed, k, 6) * 0.4f;
            b.VertexColor = new Color(g, g * 0.97f, g * 0.93f);
            if (k % 3 != 0) b.Sphere("rubble", centre + at, new Vector3(s, s * 0.7f, s * 0.9f), 3, 5);
            else b.BoxRotated("stone", centre + at, new Vector3(0.45f + s, 0.35f, 0.5f), Noise(seed, k, 9) * 3f, bottom: true);
        }
        b.VertexColor = Colors.White;
    }
}
