using System.Collections.Generic;
using System.Linq;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>
/// The four curtain walls (castle space), laid column by column so a hit takes them down where it landed:
/// battlements, parapet, galleries and the masonry itself go, rubble piles up on both sides.
/// </summary>
public partial class WallView : Node3D
{
    private const float H = CastleModel.WallH, Half = CastleModel.Half, T = CastleModel.WallT / 2;
    private const float Run = Half - CastleModel.TowerR + 0.6f;
    private const int Columns = 60;
    private const float Width = Run * 2 / Columns;
    /// <summary>Broken tops are cut at half a course of stone.</summary>
    private const float Step = 0.31f;
    private const int Whole = 1000;
    /// <summary>The wall's thickness is three leaves that break at different heights.</summary>
    private static readonly float[] Leaves = { -T, -0.4f, 0.45f, T };

    private CastleRuins _ruins = null!;
    private IReadOnlyDictionary<string, Material> _mats = null!;
    private readonly MeshInstance3D[] _walls = new MeshInstance3D[4];
    private readonly int[]?[] _tops = new int[4][];
    private readonly Node3D?[,] _sconces = new Node3D?[4, 2];
    private int _version = -1;
    private float _wait;
    private bool _galleries;

    public static WallView Create(CastleRuins ruins, Color team, PlayerLook look)
    {
        var v = new WallView { Name = "Walls", _ruins = ruins, _mats = Materials.ForCastle(team, look) };
        for (int i = 0; i < 4; i++) v.AddChild(v._walls[i] = new MeshInstance3D { Name = ((CastlePart)i).ToString() });
        v.Refresh();
        return v;
    }

    public static Vector3 Outward(CastlePart s) => s switch
    {
        CastlePart.North => Vector3.Forward, CastlePart.South => Vector3.Back, CastlePart.West => Vector3.Left, _ => Vector3.Right,
    };
    public static Vector3 Along(CastlePart s) => s is CastlePart.North or CastlePart.South ? Vector3.Right : Vector3.Back;

    /// <param name="now">A shell has just landed: no waiting. Repairs show in steps.</param>
    /// <param name="galleries">Fortified: stone footing and timber galleries outside.</param>
    public void Tick(bool galleries, bool now, float dt)
    {
        _wait -= dt;
        if (galleries != _galleries)
        {
            _galleries = galleries;
            System.Array.Clear(_tops);
            _version = -1;
        }
        if (_version != _ruins.Version && (_wait <= 0 || now) && IsVisibleInTree()) Refresh();
    }

    private void Refresh()
    {
        _version = _ruins.Version;
        _wait = 0.5f;
        for (int i = 0; i < 4; i++)
        {
            var side = (CastlePart)i;
            var tops = new int[Columns * 3 + 1];
            tops[^1] = _ruins.All.Count(b => b.Part == side);
            for (int c = 0; c < Columns; c++)
            {
                float top = (float)_ruins.WallTop(side, Mid(c));
                for (int leaf = 0; leaf < 3; leaf++)
                    tops[c * 3 + leaf] = top > H - 0.15f ? Whole
                        : Mathf.Max(1, Mathf.RoundToInt((top + (Noise(i, c, leaf) - 0.5f) * 1.1f - (leaf == 1 ? 0.2f : 0)) / Step));
            }
            if (_tops[i] is { } old && tops.SequenceEqual(old)) continue;
            _tops[i] = tops;
            _walls[i].Mesh = Build(side, tops);
        }
    }

    private static float Mid(int column) => -Run + (column + 0.5f) * Width;
    private static float Noise(int a, int b, int c) => RuinModel.Noise(a, b, c);

    private ArrayMesh Build(CastlePart side, int[] tops)
    {
        var b = new MeshBuilder();
        var (along, outward) = (Along(side), Outward(side));
        bool south = side == CastlePart.South;
        float Height(int column, int leaf) => tops[column * 3 + leaf] == Whole ? H : Mathf.Min(H - 0.1f, tops[column * 3 + leaf] * Step);
        // From t0 to t1 along the wall, y0 to y1, o0 to o1 outward from the wall's middle
        void Block(string mat, float t0, float t1, float y0, float y1, float o0, float o1)
        {
            var p = along * t0 + outward * (Half + o0) + Vector3.Up * y0;
            var q = along * t1 + outward * (Half + o1) + Vector3.Up * y1;
            b.Masonry(mat, p.Min(q), p.Max(q));
        }
        // Does everything up to this height still stand between t0 and t1?
        bool Stands(float t0, float t1, float height)
        {
            int from = Mathf.Clamp(Mathf.FloorToInt((t0 + Run) / Width), 0, Columns - 1);
            int to = Mathf.Clamp(Mathf.CeilToInt((t1 + Run) / Width) - 1, 0, Columns - 1);
            for (int c = from; c <= to; c++)
                for (int leaf = 0; leaf < 3; leaf++)
                    if (Height(c, leaf) < height) return false;
            return true;
        }
        // A band along the whole wall, left out where the wall behind it is gone
        void Band(string mat, float y0, float y1, float o0, float o1)
        {
            for (int c = 0, start = 0; c <= Columns; c++)
            {
                if (c < Columns && Stands(Mid(c) - 0.1f, Mid(c) + 0.1f, Mathf.Min(y1, H))) continue;
                if (c > start) Block(mat, -Run + start * Width, -Run + c * Width, y0, y1, o0, o1);
                start = c + 1;
            }
        }

        for (int leaf = 0; leaf < 3; leaf++)
            for (int c = 1, start = 0; c <= Columns; c++)
            {
                if (c < Columns && Height(c, leaf) == Height(start, leaf)) continue;
                Block("stone", -Run + start * Width, -Run + c * Width, -2, Height(start, leaf), Leaves[leaf], Leaves[leaf + 1]);
                start = c;
            }

        // Battlements on the outer edge, a low parapet on the inner edge: the guards are covered to the chest
        const float merlon = 1.1f, gap = 0.9f;
        foreach (var (from, to) in south ? new[] { (-Run, -5f), (5f, Run) } : new[] { (-Run, Run) })
        {
            int count = Mathf.FloorToInt((to - from + gap) / (merlon + gap));
            float t = from + (to - from - count * merlon - (count - 1) * gap) / 2;
            for (int k = 0; k < count; k++, t += merlon + gap)
                if (Stands(t, t + merlon, H)) Block("stone", t, t + merlon, H, H + 1.1f, T - 0.7f, T);
        }
        if (!south) Band("stone", H, H + 0.7f, -T, -T + 0.4f);

        // Plinth, string course, corbels, buttresses, arrow slits, putlog holes
        Band("stone_dark", -0.8f, 1.4f, T, T + 0.6f);
        Band("stone_dark", H - 2.72f, H - 2.48f, T, T + 0.2f);
        for (float t = -Run + 0.6f; t < Run - 0.3f; t += 1.4f)
            if (!(south && Mathf.Abs(t) < 7.2f) && Stands(t - 0.22f, t + 0.22f, H - 0.2f))
                Block("stone_dark", t - 0.22f, t + 0.22f, H - 0.7f, H - 0.2f, T, T + 0.32f);
        if (!south)
        {
            foreach (int k in new[] { -9, 9 })
                if (Stands(k - 0.8f, k + 0.8f, 4)) Block("stone_dark", k - 0.8f, k + 0.8f, -1, 4, T, T + 1.1f);
            foreach (float k in new[] { -16.5f, -11f, -5.5f, 5.5f, 11f, 16.5f })
                if (Stands(k - 0.2f, k + 0.2f, 5.4f)) Block("window", k - 0.12f, k + 0.12f, 3.8f, 5.2f, T, T + 0.03f);
        }
        for (int k = 0; k < 14; k++)
        {
            float t = -Run + 2 + Noise((int)side, k, 7) * (Run * 2 - 4), y = 2.5f + (int)(Noise((int)side, k, 8) * 3) * 1.7f;
            if (!(south && Mathf.Abs(t) < 7.5f) && Stands(t - 0.2f, t + 0.2f, y + 0.2f))
                Block("dark", t - 0.11f, t + 0.11f, y - 0.11f, y + 0.11f, T, T + 0.015f);
        }

        // Reuse the fixtures as the supporting wall columns fall and are rebuilt.
        for (int i = 0; i < 2; i++)
        {
            float t = (i == 0 ? -1 : 1) * (south ? 11 : 9);
            ref var mount = ref _sconces[(int)side, i];
            if (mount == null)
            {
                mount = new Node3D();
                AddChild(mount);
                Hearth.Sconce(mount, along * t + outward * (Half + T) + Vector3.Up * 4.35f, outward);
            }
            mount.Visible = Stands(t - .35f, t + .35f, 4.5f);
        }

        // Banners in the team colour hang on the outer face
        foreach (float t in south ? new[] { -13.75f, 13.75f } : new[] { -13.75f, -2.75f, 2.75f, 13.75f })
            if (Stands(t - 0.8f, t + 0.8f, 7f))
            {
                Block("wood_dark", t - 0.8f, t + 0.8f, 6.85f, 6.99f, T + 0.2f, T + 0.34f);
                Block("cloth", t - 0.65f, t + 0.65f, 2.9f, 6.85f, T + 0.24f, T + 0.29f);
                Block("cloth2", t - 0.2f, t + 0.2f, 3.7f, 6.4f, T + 0.29f, T + 0.31f);
            }

        if (_galleries)
        {
            // Battered footing and a covered timber gallery on brackets
            for (float t = -Run + 1.45f; t < Run - 1.5f; t += 1.3f)
            {
                if ((south && Mathf.Abs(t + 0.65f) < 8.5f) || !Stands(t, t + 1.3f, 2.4f)) continue;
                Block("stone_dark", t, t + 1.28f, -0.2f, 2.4f, T, T + 1.4f);
                Block("stone_dark", t, t + 1.28f, 0, 0.8f, T + 1.4f, T + 1.8f);
            }
            for (float t = -Run + 4.15f; t < Run - 4.4f && !south; t += 1.5f)
            {
                if (!Stands(t, t + 1.5f, H)) continue;
                float m = t + 0.75f;
                Block("wood", t, t + 1.5f, H + 0.12f, H + 0.27f, T, T + 1.85f);
                Block("wood_dark", t, t + 1.5f, H + 0.2f, H + 1.8f, T + 1.74f, T + 1.86f);
                Block("wood_dark", m - 0.09f, m + 0.09f, H - 0.9f, H + 0.1f, T + 0.8f, T + 0.98f);
                Block("wood_dark", m - 0.07f, m + 0.07f, H + 0.2f, H + 1.8f, T + 1.66f, T + 1.94f);
                Block("roof", t, t + 1.5f, H + 1.9f, H + 2.0f, T, T + 2.4f);
            }
        }

        foreach (var breach in _ruins.All)
            if (breach.Part == side) RuinModel.Rubble(b, breach);
        return b.Build(_mats);
    }
}
