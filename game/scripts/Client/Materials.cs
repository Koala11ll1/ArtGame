using System.Linq;
using System.Collections.Generic;
using Godot;

namespace NightArtillery.Client;

/// <summary>Shared materials. Built once, reused by every model so draw calls batch well.</summary>
public static class Materials
{
    private static Dictionary<string, Material>? _all;

    public static IReadOnlyDictionary<string, Material> All => _all ??= Create();

    public static Material Get(string key) => All[key];

    private static ShaderMaterial Shader(string path, params (string name, Variant value)[] p)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>(path) };
        foreach (var (name, value) in p) m.SetShaderParameter(name, value);
        return m;
    }

    private static StandardMaterial3D Std(Color albedo, float roughness = 0.8f, float metallic = 0f)
        => new() { AlbedoColor = albedo, Roughness = roughness, Metallic = metallic };

    private static StandardMaterial3D Emissive(Color c, float energy)
        => new()
        {
            AlbedoColor = c,
            EmissionEnabled = true,
            Emission = c,
            EmissionEnergyMultiplier = energy,
            Roughness = .4f,
        };

    private static Dictionary<string, Material> Create()
    {
        const string sh = "res://assets/shaders/";
        var d = new Dictionary<string, Material>
        {
            ["stone"] = Shader(sh + "stone.gdshader"),
            ["stone_dark"] = Shader(sh + "stone.gdshader",
                ("stone_color", new Color(0.30f, 0.29f, 0.28f)), ("block_size", new Vector2(0.9f, 0.45f))),
            ["paving"] = Shader(sh + "stone.gdshader",
                ("stone_color", new Color(0.41f, 0.38f, 0.35f)), ("block_size", new Vector2(0.75f, 0.75f)),
                ("mortar_width", 0.05f), ("paving", true), ("moss", 0.32f), ("irregular", 0.6f)),
            ["roof"] = Shader(sh + "roof.gdshader"),
            ["roof_slate"] = Shader(sh + "roof.gdshader", ("tile_color", new Color(0.17f, 0.23f, 0.32f))),
            ["wood"] = Shader(sh + "wood.gdshader"),
            ["wood_dark"] = Shader(sh + "wood.gdshader", ("wood_color", new Color(0.15f, 0.10f, 0.06f))),
            ["metal"] = Shader(sh + "painted_metal.gdshader"),
            ["metal_tan"] = Shader(sh + "painted_metal.gdshader", ("paint_color", new Color(0.33f, 0.30f, 0.20f))),
            ["metal_dark"] = Std(new Color(0.14f, 0.16f, 0.18f), 0.34f, 0.72f),
            ["steel"] = Std(new Color(0.52f, 0.55f, 0.58f), 0.23f, 0.88f),
            ["rubber"] = Std(new Color(0.04f, 0.04f, 0.04f), 0.9f),
            ["sandbag"] = Std(new Color(0.36f, 0.31f, 0.21f), 1.0f),
            ["dark"] = Std(new Color(0.01f, 0.01f, 0.01f), 1.0f),
            ["window"] = Emissive(new Color(1.0f, 0.59f, 0.18f), 5.5f),
            ["flame"] = Emissive(new Color(1.0f, 0.55f, 0.15f), 6.0f),
            ["hearth"] = Shader(sh + "hearth.gdshader"),
            ["rocket_tip"] = Std(new Color(0.45f, 0.08f, 0.05f), 0.5f, 0.3f),
            ["brass"] = Std(new Color(0.72f, 0.53f, 0.22f), 0.26f, 0.85f),
            ["uniform"] = Std(new Color(0.20f, 0.22f, 0.14f), 0.95f),
            ["gear"] = Std(new Color(0.13f, 0.14f, 0.09f), 0.9f),
            ["helmet"] = Std(new Color(0.16f, 0.18f, 0.12f), 0.6f, 0.2f),
            ["skin"] = Std(new Color(0.62f, 0.45f, 0.36f), 0.7f),
            ["gear2"] = Std(new Color(0.17f, 0.17f, 0.11f), 0.9f),
            ["boot"] = Std(new Color(0.09f, 0.07f, 0.05f), 0.55f),
            ["glove"] = Std(new Color(0.08f, 0.08f, 0.07f), 0.8f),
            ["hair"] = Std(new Color(0.08f, 0.06f, 0.04f), 0.9f),
            ["workwear"] = Std(new Color(0.16f, 0.2f, 0.28f), 0.95f),
            ["hivis"] = Std(new Color(0.95f, 0.42f, 0.05f), 0.8f),
            ["reflect"] = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.8f, 0.82f, 0.8f), Roughness = 0.25f, Metallic = 0.6f,
                EmissionEnabled = true, Emission = new Color(0.8f, 0.85f, 0.8f), EmissionEnergyMultiplier = 0.25f,
            },
            ["hardhat"] = Std(new Color(0.95f, 0.72f, 0.08f), 0.35f),
            ["leather"] = Std(new Color(0.3f, 0.18f, 0.09f), 0.7f),
            ["brick"] = Std(new Color(0.45f, 0.2f, 0.13f), 0.95f),
            ["concrete"] = Shader(sh + "stone.gdshader",
                ("stone_color", new Color(0.42f, 0.42f, 0.4f)), ("block_size", new Vector2(3.0f, 1.5f)),
                ("mortar_width", 0.01f), ("moss", 0.15f), ("irregular", 0.0f)),
            ["rubble"] = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                AlbedoColor = new Color(0.4f, 0.38f, 0.36f),
                Roughness = 1f,
            },
            ["foliage"] = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                AlbedoColor = Colors.White,
                Roughness = 1.0f,
            },
            ["rock"] = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                AlbedoColor = new Color(0.36f, 0.35f, 0.34f),
                Roughness = 0.95f,
            },
        };
        foreach (var piece in new[] { "castle_tower", "castle_keep", "castle_gate" })
        {
            var mesh = Models.PropModels.Get(piece);
            for (int i = 0; i < mesh.GetSurfaceCount(); i++)
                if (mesh.SurfaceGetMaterial(i) is var m) d[m.ResourceName] = m;
        }
        return d;
    }

    /// <summary>Cloth material in a team color (banners).</summary>
    public static Material Cloth(Color c) => new StandardMaterial3D
    {
        AlbedoColor = c,
        Roughness = 0.9f,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    private static readonly Dictionary<string, Material> CastleMats = new();

    public static Color LampColor(Artillery.Core.LampStyle lamp) => lamp switch
    {
        Artillery.Core.LampStyle.Ice => new(.27f, .69f, 1),
        Artillery.Core.LampStyle.Jade => new(.25f, 1, .58f),
        Artillery.Core.LampStyle.Rose => new(1, .25f, .5f),
        _ => new(1, .58f, .25f),
    };

    /// <summary>Base set for one player's castle: team cloth plus the stone and roof they picked.</summary>
    public static IReadOnlyDictionary<string, Material> ForCastle(Color team, Artillery.Core.PlayerLook look, bool night = false)
    {
        var d = new Dictionary<string, Material>(All)
        {
            ["cloth"] = Cloth(team),
            // The banner pattern must show on a white flag too
            ["cloth2"] = Cloth(team.Luminance > 0.7f ? new Color(0.12f, 0.12f, 0.14f) : new Color(0.92f, 0.9f, 0.85f)),
        };
        const string sh = "res://assets/shaders/";
        if (night)
            d["paving"] = Cached("wet paving", () =>
            {
                var paving = (ShaderMaterial)All["paving"].Duplicate();
                paving.SetShaderParameter("wet", true);
                return paving;
            });
        (Color light, Color dark)? stone = look.Stone switch
        {
            Artillery.Core.StoneStyle.Sandstone => (new Color(0.56f, 0.46f, 0.31f), new Color(0.42f, 0.33f, 0.21f)),
            Artillery.Core.StoneStyle.RedBrick => (new Color(0.42f, 0.19f, 0.13f), new Color(0.30f, 0.14f, 0.10f)),
            Artillery.Core.StoneStyle.Basalt => (new Color(0.17f, 0.18f, 0.20f), new Color(0.11f, 0.115f, 0.13f)),
            _ => null,
        };
        if (stone is { } s)
        {
            // Tint the grey masonry, leaving doors and fittings unchanged.
            var tint = new Color(s.light.R / 0.4f, s.light.G / 0.38f, s.light.B / 0.35f);
            foreach (var key in All.Keys.Where(k => k.StartsWith("castle_") && !k.EndsWith("Door")))
                d[key] = Cached($"{key}|{look.Stone}", () =>
                {
                    var m = (StandardMaterial3D)All[key].Duplicate();
                    m.AlbedoColor = tint;
                    return m;
                });
            bool brick = look.Stone == Artillery.Core.StoneStyle.RedBrick;
            d["stone"] = Cached($"stone|{look.Stone}", () => Shader(sh + "stone.gdshader",
                ("stone_color", s.light), ("block_size", brick ? new Vector2(0.6f, 0.26f) : new Vector2(1.3f, 0.62f))));
            d["stone_dark"] = Cached($"stone_dark|{look.Stone}", () => Shader(sh + "stone.gdshader",
                ("stone_color", s.dark), ("block_size", brick ? new Vector2(0.6f, 0.26f) : new Vector2(0.9f, 0.45f))));
        }
        if (look.Lamp != Artillery.Core.LampStyle.Amber)
            d["window"] = Cached($"window|{look.Lamp}", () => Emissive(LampColor(look.Lamp), 5.5f));
        Color? roof = look.Roof switch
        {
            Artillery.Core.RoofStyle.RedTile => new Color(0.42f, 0.13f, 0.07f),
            Artillery.Core.RoofStyle.Copper => new Color(0.16f, 0.36f, 0.29f),
            Artillery.Core.RoofStyle.Blue => new Color(0.10f, 0.19f, 0.40f),
            _ => null,
        };
        if (roof is { } r)
            d["roof"] = d["roof_slate"] = Cached($"roof|{look.Roof}", () => Shader(sh + "roof.gdshader", ("tile_color", r)));
        return d;

        static Material Cached(string key, System.Func<Material> create) =>
            CastleMats.TryGetValue(key, out var m) ? m : CastleMats[key] = create();
    }

    public static ShaderMaterial Fx(Color color, float intensity)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/fx_additive.gdshader") };
        m.SetShaderParameter("color", color);
        m.SetShaderParameter("intensity", intensity);
        return m;
    }

    public static IReadOnlyDictionary<string, Material> WithCloth(Color team)
    {
        var d = new Dictionary<string, Material>(All) { ["cloth"] = Cloth(team) };
        return d;
    }
}
