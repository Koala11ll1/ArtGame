using System.Collections.Generic;
using Godot;

namespace NightArtillery.Client;

public enum GraphicsQuality { Low, Medium, High }

/// <summary>
/// Graphics presets for weak and strong PCs. A preset switches the costly effects (anti-aliasing, render scale, shadows,
/// ambient occlusion) and, when picked in settings, also sets the fog and tree density, which stay adjustable after.
/// </summary>
public static class Graphics
{
    // Rebuilt lobby castles and newly spawned effects inherit the active preset.
    internal static GraphicsQuality Current { get; private set; } = GraphicsQuality.Medium;

    /// <summary>Fog and tree density a preset suggests when the player picks it.</summary>
    public static (bool Fog, float Trees) Suggested(GraphicsQuality q) => q switch
    {
        GraphicsQuality.Low => (false, 0.5f),
        GraphicsQuality.Medium => (false, 0.8f),
        _ => (true, 1f),
    };

    /// <summary>Applies the preset to the window's viewport and to every environment and directional light under root.</summary>
    public static void Apply(Node root, GraphicsQuality q)
    {
        Current = q;
        var vp = root.GetTree()?.Root;
        if (vp != null)
        {
            vp.Msaa3D = q switch { GraphicsQuality.Low => Viewport.Msaa.Disabled, GraphicsQuality.Medium => Viewport.Msaa.Msaa2X, _ => Viewport.Msaa.Msaa4X };
            vp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa;
            // Low renders the 3D world at 75% and lets FSR scale it up; the interface stays sharp
            vp.Scaling3DMode = q == GraphicsQuality.Low ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
            vp.Scaling3DScale = q == GraphicsQuality.Low ? 0.75f : 1f;
        }
        if (DisplayServer.GetName() != "headless")
            RenderingServer.DirectionalShadowAtlasSetSize(q switch { GraphicsQuality.Low => 2048, GraphicsQuality.Medium => 4096, _ => 8192 }, true);
        foreach (var light in All<OmniLight3D>(root))
            if (light is Models.FireLight fire) fire.SetQuality(q);
        foreach (var mesh in All<MeshInstance3D>(root))
            if (mesh is Models.Hearth hearth) hearth.SetQuality(q);
        foreach (var n in All<WorldEnvironment>(root))
            if (n.Environment is { } env)
            {
                env.SsaoEnabled = q == GraphicsQuality.High;
                env.SsilEnabled = q == GraphicsQuality.High;
                env.SsilRadius = 3f;
                env.SsilIntensity = .7f;
                env.SsrEnabled = q == GraphicsQuality.High;
                env.SsrMaxSteps = 32;
            }
        foreach (var l in All<DirectionalLight3D>(root))
        {
            if (!l.ShadowEnabled) continue;
            l.DirectionalShadowMode = q == GraphicsQuality.High
                ? DirectionalLight3D.ShadowMode.Parallel4Splits : DirectionalLight3D.ShadowMode.Parallel2Splits;
            l.DirectionalShadowMaxDistance = q switch { GraphicsQuality.Low => 450f, GraphicsQuality.Medium => 700f, _ => 900f };
        }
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
