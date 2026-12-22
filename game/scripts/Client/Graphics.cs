using System.Collections.Generic;
using Godot;

namespace NightArtillery.Client;

public enum GraphicsQuality { Low, Medium, High }
public enum AntiAliasing { Off, Fxaa, Smaa, Msaa2, Msaa4, Msaa8 }
public enum ShadowDetail { Off, Low, Medium, High }
public enum VSync { Off, On, Adaptive }

/// <summary>What the picture is made of. Each part can be set by itself; a preset sets them all but the brightness.</summary>
/// <param name="Scale">Size of the 3D picture before it is fitted to the window; the interface stays sharp.</param>
/// <param name="Effects">Fires, torches and sparks.</param>
/// <param name="Ssil">Light thrown back by walls and ground.</param>
/// <param name="Trees">Forest density; changes with the next match.</param>
/// <param name="TreeSight">How far trees and grass are drawn, share of the usual.</param>
public sealed record GraphicsOptions(float Scale, AntiAliasing Smoothing, ShadowDetail Shadows, GraphicsQuality Effects,
    bool Ssao, bool Ssil, bool Ssr, bool Glow, bool Fog, float Trees, float TreeSight, float Brightness)
{
    public static GraphicsOptions Preset(GraphicsQuality q) => q switch
    {
        GraphicsQuality.Low => new(0.75f, AntiAliasing.Fxaa, ShadowDetail.Low, q, false, false, false, true, false, 0.5f, 1, 1),
        GraphicsQuality.Medium => new(1, AntiAliasing.Msaa2, ShadowDetail.Medium, q, false, false, false, true, false, 0.8f, 1, 1),
        _ => new(1, AntiAliasing.Msaa4, ShadowDetail.High, q, true, true, true, true, true, 1, 1, 1),
    };

    /// <summary>The preset this is the same as; null when the player has made an own mix.</summary>
    public GraphicsQuality? Matches
    {
        get
        {
            foreach (var q in System.Enum.GetValues<GraphicsQuality>()) if (Preset(q) with { Brightness = Brightness } == this) return q;
            return null;
        }
    }

    public static GraphicsOptions Load(ConfigFile cfg)
    {
        // Files from before the parts could be set have only the preset, the fog and the trees
        var p = Preset(One("quality", GraphicsQuality.High));
        T One<T>(string key, T def) where T : struct, System.Enum =>
            System.Enum.TryParse<T>((string)cfg.GetValue("graphics", key, def.ToString()), out var v) && System.Enum.IsDefined(v) ? v : def;
        bool Yes(string key, bool def) => (bool)cfg.GetValue("graphics", key, def);
        float Part(string key, float def, float min, float max) => (float)cfg.GetValue("graphics", key, def) is var v && float.IsFinite(v) ? Mathf.Round(Mathf.Clamp(v, min, max) * 100) / 100 : def;
        return new(Part("scale", p.Scale, 0.5f, 1.5f), One("smoothing", p.Smoothing), One("shadows", p.Shadows), One("effects", p.Effects),
            Yes("ssao", p.Ssao), Yes("ssil", p.Ssil), Yes("ssr", p.Ssr), Yes("glow", p.Glow), Yes("volumetric_fog", p.Fog),
            Part("trees", p.Trees, 0, 2), Part("tree_sight", p.TreeSight, 0.4f, 1.5f), Part("brightness", 1, 0.6f, 1.6f));
    }

    public void Save(ConfigFile cfg)
    {
        void Set(string key, Variant v) => cfg.SetValue("graphics", key, v);
        Set("quality", Matches?.ToString() ?? "Custom");
        Set("scale", Scale);
        Set("smoothing", Smoothing.ToString());
        Set("shadows", Shadows.ToString());
        Set("effects", Effects.ToString());
        Set("ssao", Ssao);
        Set("ssil", Ssil);
        Set("ssr", Ssr);
        Set("glow", Glow);
        Set("volumetric_fog", Fog);
        Set("trees", Trees);
        Set("tree_sight", TreeSight);
        Set("brightness", Brightness);
    }
}

/// <summary>Puts the graphics options to work, in a running game too.</summary>
public static class Graphics
{
    /// <summary>Plants that are drawn up to a distance; the usual distance is kept with each (see <see cref="Usual"/>).</summary>
    public const string PlantGroup = "plants";

    // Rebuilt lobby castles and newly spawned effects inherit the active options.
    private static GraphicsOptions _now = GraphicsOptions.Preset(GraphicsQuality.Medium);
    internal static GraphicsQuality Effects => _now.Effects;
    private static int _atlas;

    /// <summary>Applies the options to the window's viewport and to every environment, light and plant under root.</summary>
    public static void Apply(Node root, GraphicsOptions o)
    {
        _now = o;
        var vp = root.GetTree()?.Root;
        if (vp != null)
        {
            vp.Msaa3D = o.Smoothing switch
            {
                AntiAliasing.Msaa2 => Viewport.Msaa.Msaa2X, AntiAliasing.Msaa4 => Viewport.Msaa.Msaa4X, AntiAliasing.Msaa8 => Viewport.Msaa.Msaa8X, _ => Viewport.Msaa.Disabled,
            };
            // The multisampling leaves the edges inside textures and shaders, so the cheap filter goes on top
            vp.ScreenSpaceAA = o.Smoothing switch
            {
                AntiAliasing.Off => Viewport.ScreenSpaceAAEnum.Disabled, AntiAliasing.Smaa => Viewport.ScreenSpaceAAEnum.Smaa, _ => Viewport.ScreenSpaceAAEnum.Fxaa,
            };
            // A smaller picture is scaled up by FSR
            vp.Scaling3DMode = o.Scale < 1 ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
            vp.Scaling3DScale = o.Scale;
        }
        int atlas = o.Shadows switch { ShadowDetail.High => 8192, ShadowDetail.Medium => 4096, _ => 2048 };
        if (atlas != _atlas && DisplayServer.GetName() != "headless") RenderingServer.DirectionalShadowAtlasSetSize(_atlas = atlas, true);
        foreach (var light in All<OmniLight3D>(root))
            if (light is Models.FireLight fire) fire.SetQuality(o.Effects);
        foreach (var mesh in All<MeshInstance3D>(root))
            if (mesh is Models.Hearth hearth) hearth.SetQuality(o.Effects);
        foreach (var n in All<WorldEnvironment>(root))
            if (n.Environment is { } env)
            {
                env.SsaoEnabled = o.Ssao;
                env.SsilEnabled = o.Ssil;
                env.SsilRadius = 3f;
                env.SsilIntensity = .7f;
                env.SsrEnabled = o.Ssr;
                env.SsrMaxSteps = 32;
                env.GlowEnabled = o.Glow;
                env.VolumetricFogEnabled = o.Fog;
                env.TonemapExposure = Usual(env, env.TonemapExposure) * o.Brightness;
            }
        foreach (var l in All<DirectionalLight3D>(root))
        {
            // Only the sun and the moon ever cast shadows
            if (Usual(l, l.ShadowEnabled ? 1 : 0) == 0) continue;
            l.ShadowEnabled = o.Shadows != ShadowDetail.Off;
            l.DirectionalShadowMode = o.Shadows == ShadowDetail.High
                ? DirectionalLight3D.ShadowMode.Parallel4Splits : DirectionalLight3D.ShadowMode.Parallel2Splits;
            l.DirectionalShadowMaxDistance = o.Shadows switch { ShadowDetail.High => 900f, ShadowDetail.Medium => 700f, _ => 450f };
        }
        foreach (var n in root.GetTree()?.GetNodesInGroup(PlantGroup) ?? [])
            if (n is GeometryInstance3D plants) plants.VisibilityRangeEnd = Usual(plants, plants.VisibilityRangeEnd) * o.TreeSight;
    }

    /// <summary>What the scene itself wanted, noted the first time the options touch it.</summary>
    private static float Usual(GodotObject o, float now)
    {
        if (!o.HasMeta("usual")) o.SetMeta("usual", now);
        return (float)o.GetMeta("usual");
    }

    /// <summary>How fast pictures come. Does nothing without a real window.</summary>
    public static void ApplyPace(VSync sync, int limit)
    {
        if (DisplayServer.GetName() == "headless") return;
        DisplayServer.WindowSetVsyncMode(sync switch { VSync.Off => DisplayServer.VSyncMode.Disabled, VSync.Adaptive => DisplayServer.VSyncMode.Adaptive, _ => DisplayServer.VSyncMode.Enabled });
        Engine.MaxFps = limit;
    }

    private static IEnumerable<T> All<T>(Node root) where T : Node
    {
        foreach (var n in root.FindChildren("*", typeof(T).Name, true, false))
            if (n is T t) yield return t;
    }
}

/// <summary>Frames per second and frame time in the corner, when the setting is on.</summary>
public partial class FpsCounter : Label
{
    private System.Func<bool> _shown = () => true;
    private double _acc;
    private int _frames;

    public static FpsCounter Create(System.Func<bool> shown)
    {
        var l = new FpsCounter { _shown = shown, Name = "Fps", MouseFilter = MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", 15);
        l.AddThemeColorOverride("font_color", new Color(0.75f, 0.95f, 0.75f));
        l.AddThemeColorOverride("font_outline_color", Colors.Black);
        l.AddThemeConstantOverride("outline_size", 4);
        l.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        l.Position = new Vector2(-140, 4);
        l.HorizontalAlignment = HorizontalAlignment.Right;
        l.CustomMinimumSize = new Vector2(130, 0);
        return l;
    }

    public override void _Process(double delta)
    {
        Visible = _shown();
        if (!Visible) return;
        _acc += delta;
        _frames++;
        if (_acc < 0.5) return;
        Text = $"{_frames / _acc:0} FPS  {_acc * 1000 / _frames:0.0} ms";
        (_acc, _frames) = (0, 0);
    }
}
