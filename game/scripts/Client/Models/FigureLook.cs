using System.Collections.Generic;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>Headgear of a soldier figure.</summary>
public enum Headgear { HelmetGoggles, HelmetHeadset, Beanie, Boonie }

/// <summary>
/// What makes one figure differ from the next: skin, hair, facial hair, headgear, glasses, scarf, gloves, sleeves.
/// Picked from a seed, so the same figure always looks the same. A small number of looks per outfit keeps mesh count low.
/// </summary>
public readonly record struct FigureLook(
    int Index, int Skin, int HairColor, int Facial, Headgear Headgear, bool Glasses, bool Scarf, bool Gloves, bool RolledSleeves, int HatColor, CamoStyle Camo = CamoStyle.Woodland)
{
    public const int LooksPerOutfit = 12;

    public static readonly Color[] SkinTones =
    {
        new(0.80f, 0.62f, 0.52f), new(0.70f, 0.52f, 0.41f), new(0.58f, 0.41f, 0.30f), new(0.44f, 0.30f, 0.21f),
    };
    public static readonly Color[] HairColors =
    {
        new(0.05f, 0.04f, 0.03f), new(0.16f, 0.10f, 0.06f), new(0.30f, 0.22f, 0.12f), new(0.34f, 0.15f, 0.07f),
    };
    public static readonly Color[] HatColors =
    {
        new(0.95f, 0.72f, 0.08f), new(0.92f, 0.92f, 0.88f), new(0.95f, 0.42f, 0.08f), new(0.15f, 0.35f, 0.75f),
    };

    public static FigureLook For(Outfit outfit, float seed, PlayerLook picked)
    {
        var look = For(outfit, seed);
        if (outfit == Outfit.Builder) return look; // hard hats and overalls for everyone
        return look with
        {
            Camo = picked.Camo,
            Headgear = picked.Hat == HatStyle.Mixed ? look.Headgear : (Headgear)((int)picked.Hat - 1),
            Glasses = picked.Kit == KitStyle.Mixed ? look.Glasses : picked.Kit is KitStyle.Glasses or KitStyle.Both,
            Scarf = picked.Kit == KitStyle.Mixed ? look.Scarf : picked.Kit is KitStyle.Scarf or KitStyle.Both,
        };
    }

    private static FigureLook For(Outfit outfit, float seed)
    {
        uint h = (uint)(seed * 7919f + 0.5f) * 2654435761u ^ (uint)outfit * 40503u;
        int index = (int)(h % LooksPerOutfit);
        var rng = new System.Random(index * 97 + (int)outfit * 13 + 5);
        int Pick(params int[] weights)
        {
            int total = 0;
            foreach (var w in weights) total += w;
            int r = rng.Next(total);
            for (int i = 0; i < weights.Length; i++) { if (r < weights[i]) return i; r -= weights[i]; }
            return 0;
        }
        bool Chance(int pct) => rng.Next(100) < pct;

        int skin = Pick(30, 35, 22, 13);
        int hair = Pick(35, 35, 18, 12);
        int facial = Pick(30, 35, 20, 15);
        var headgear = outfit switch
        {
            Outfit.Gunner => (Headgear)Pick(35, 30, 20, 15),
            Outfit.Sentry => (Headgear)Pick(55, 45),
            _ => Headgear.HelmetGoggles, // builders wear a hard hat, see HatColor
        };
        return new FigureLook(index, skin, hair, facial, headgear,
            Glasses: outfit != Outfit.Builder && headgear != Headgear.HelmetGoggles && Chance(45) || outfit == Outfit.Builder && Chance(25),
            Scarf: outfit != Outfit.Builder && Chance(40),
            Gloves: outfit switch { Outfit.Gunner => Chance(65), _ => true },
            RolledSleeves: outfit switch { Outfit.Builder => Chance(45), Outfit.Gunner => Chance(25), _ => false },
            HatColor: Pick(45, 25, 20, 10));
    }

    // ─────────────────────────── Materials ───────────────────────────

    private static readonly Dictionary<string, IReadOnlyDictionary<string, Material>> MatCache = new();

    /// <summary>Base material set plus figure materials for this team and look. Shared between figures with the same key.</summary>
    public IReadOnlyDictionary<string, Material> Materials(Color team)
    {
        string key = $"{team.ToHtml()}|{Skin}|{HairColor}|{Facial}|{HatColor}|{Camo}";
        if (MatCache.TryGetValue(key, out var m)) return m;
        var d = new Dictionary<string, Material>(Client.Materials.WithCloth(team));
        foreach (var (k, v) in Common) d[k] = v;
        if (Camo != CamoStyle.Woodland) foreach (var (k, v) in CamoMats(Camo)) d[k] = v;
        var tone = SkinTones[Skin];
        var hairC = HairColors[HairColor];
        d["skin"] = SkinMat(tone, hairC, 0, false);
        d["face"] = SkinMat(tone, hairC, Facial switch { 1 => 0.7f, 3 => 0.95f, 0 => 0.12f, _ => 0.35f }, true);
        d["lips"] = Std(new Color(tone.R * 0.82f, tone.G * 0.62f, tone.B * 0.6f), 0.45f);
        d["hair"] = Fabric(0, hairC, rough: 0.85f, rim: 0.2f);
        d["hardhat"] = new StandardMaterial3D { AlbedoColor = HatColors[HatColor], Roughness = 0.3f, RimEnabled = true, Rim = 0.4f, RimTint = 0.4f };
        MatCache[key] = d;
        return d;
    }

    private static readonly Dictionary<CamoStyle, Dictionary<string, Material>> CamoCache = new();

    /// <summary>Uniform and headgear cloth in the player's pattern.</summary>
    private static Dictionary<string, Material> CamoMats(CamoStyle camo)
    {
        if (CamoCache.TryGetValue(camo, out var m)) return m;
        var (a, b, c, d) = camo switch
        {
            CamoStyle.Desert => (new Color(0.52f, 0.43f, 0.29f), new Color(0.40f, 0.30f, 0.18f), new Color(0.62f, 0.54f, 0.39f), new Color(0.27f, 0.20f, 0.13f)),
            CamoStyle.Winter => (new Color(0.74f, 0.76f, 0.78f), new Color(0.50f, 0.54f, 0.58f), new Color(0.86f, 0.87f, 0.88f), new Color(0.28f, 0.31f, 0.34f)),
            _ => (new Color(0.10f, 0.11f, 0.14f), new Color(0.06f, 0.07f, 0.10f), new Color(0.16f, 0.17f, 0.21f), new Color(0.03f, 0.03f, 0.05f)),
        };
        return CamoCache[camo] = new()
        {
            ["uniform"] = Fabric(1, a, b, c, d, scale: 12),
            ["helmet"] = Fabric(1, a, b, c, d, scale: 14, rough: 0.8f),
            ["boonie"] = Fabric(1, a, b, c, d, scale: 16),
            ["beanie"] = Fabric(3, b, rough: 0.95f, rim: 0.3f),
        };
    }

    private static Dictionary<string, Material>? _common;

    private static Dictionary<string, Material> Common => _common ??= new()
    {
        // Woodland-style camo for uniforms, lighter than real kit so it reads under moonlight
        ["uniform"] = Fabric(1, new Color(0.31f, 0.31f, 0.21f), new Color(0.21f, 0.25f, 0.14f), new Color(0.38f, 0.32f, 0.22f), new Color(0.13f, 0.13f, 0.09f), scale: 12),
        ["helmet"] = Fabric(1, new Color(0.30f, 0.30f, 0.20f), new Color(0.19f, 0.24f, 0.12f), new Color(0.40f, 0.33f, 0.22f), new Color(0.10f, 0.10f, 0.07f),
            scale: 14, rough: 0.8f),
        ["boonie"] = Fabric(1, new Color(0.33f, 0.33f, 0.22f), new Color(0.20f, 0.26f, 0.13f), new Color(0.44f, 0.36f, 0.24f), new Color(0.11f, 0.11f, 0.08f), scale: 16),
        ["gear"] = Fabric(2, new Color(0.30f, 0.28f, 0.19f), rough: 0.88f),
        ["gear2"] = Fabric(0, new Color(0.24f, 0.25f, 0.16f), rough: 0.88f),
        ["beanie"] = Fabric(3, new Color(0.12f, 0.13f, 0.1f), rough: 0.95f, rim: 0.3f),
        ["shemagh"] = Fabric(4, new Color(0.48f, 0.44f, 0.33f), new Color(0.16f, 0.15f, 0.12f), rough: 0.95f, rim: 0.3f),
        ["workwear"] = Fabric(0, new Color(0.17f, 0.23f, 0.34f), rough: 0.92f),
        ["hivis"] = Fabric(0, new Color(1.0f, 0.45f, 0.05f), rough: 0.8f, rim: 0.6f),
        ["glove"] = Std(new Color(0.12f, 0.11f, 0.09f), 0.75f),
        ["boot"] = Std(new Color(0.24f, 0.18f, 0.11f), 0.6f),
        ["leather"] = Std(new Color(0.36f, 0.22f, 0.11f), 0.65f),
        ["eye_white"] = Std(new Color(0.85f, 0.84f, 0.8f), 0.25f),
        ["iris"] = Std(new Color(0.05f, 0.04f, 0.03f), 0.1f),
        ["lens"] = new StandardMaterial3D { AlbedoColor = new Color(0.02f, 0.02f, 0.03f), Metallic = 0.7f, Roughness = 0.08f, RimEnabled = true, Rim = 0.6f },
        ["tourniquet"] = Std(new Color(0.45f, 0.06f, 0.05f), 0.7f),
    };

    private static StandardMaterial3D Std(Color c, float rough) =>
        new() { AlbedoColor = c, Roughness = rough, RimEnabled = true, Rim = 0.35f, RimTint = 0.3f };

    private static ShaderMaterial Fabric(int pattern, Color c0, Color? c1 = null, Color? c2 = null, Color? c3 = null,
        float scale = 9f, float rough = 0.92f, float rim = 0.45f)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/fabric.gdshader") };
        m.SetShaderParameter("pattern", pattern);
        m.SetShaderParameter("c0", c0);
        if (c1 is { } a) m.SetShaderParameter("c1", a);
        if (c2 is { } b) m.SetShaderParameter("c2", b);
        if (c3 is { } c) m.SetShaderParameter("c3", c);
        m.SetShaderParameter("scale", scale);
        m.SetShaderParameter("rough", rough);
        m.SetShaderParameter("rim", rim);
        return m;
    }

    private static ShaderMaterial SkinMat(Color tone, Color hair, float stubble, bool head)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/skin.gdshader") };
        m.SetShaderParameter("tone", tone);
        m.SetShaderParameter("stubble_color", hair);
        m.SetShaderParameter("stubble", stubble);
        m.SetShaderParameter("is_head", head);
        return m;
    }
}
