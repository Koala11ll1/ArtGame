using Artillery.Core;
using Godot;

namespace NightArtillery.Client;

/// <summary>
/// Sky and light for the map style: moonlit night (procedural sky, moon light with shadows, fog, glow) or day
/// (sun, clouds, haze). The biome tints the air: dusty in the desert, crisp in the mountains.
/// </summary>
public partial class NightEnvironment : Node3D
{
    /// <summary>The main directional light: the moon at night, the sun by day.</summary>
    public DirectionalLight3D Moon { get; private set; } = null!;
    public WorldEnvironment World { get; private set; } = null!;
    public bool IsDay { get; private set; }

    public static NightEnvironment Create(bool volumetricFog, MapStyle style = default)
    {
        var n = new NightEnvironment { Name = style.Time == DayTime.Day ? "Day" : "Night", IsDay = style.Time == DayTime.Day };
        if (n.IsDay) n.BuildDay(volumetricFog, style.Biome);
        else n.Build(volumetricFog, style.Biome);
        return n;
    }

    private void BuildDay(bool volumetricFog, Biome biome)
    {
        var skyMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/sky_day.gdshader") };
        var (zenith, horizon, haze, sunColor, clouds) = biome switch
        {
            Biome.Desert => (new Color(0.12f, 0.32f, 0.68f), new Color(0.8f, 0.72f, 0.58f), new Color(0.78f, 0.68f, 0.52f), new Color(1f, 0.93f, 0.8f), 0.18f),
            Biome.Mountains => (new Color(0.1f, 0.26f, 0.6f), new Color(0.6f, 0.72f, 0.86f), new Color(0.62f, 0.72f, 0.84f), new Color(1f, 0.97f, 0.92f), 0.5f),
            _ => (new Color(0.16f, 0.34f, 0.66f), new Color(0.64f, 0.73f, 0.82f), new Color(0.6f, 0.68f, 0.76f), new Color(1f, 0.95f, 0.85f), 0.42f),
        };
        skyMat.SetShaderParameter("zenith_color", zenith * new Color(.52f, .9f, 1.18f));
        skyMat.SetShaderParameter("horizon_color", horizon);
        skyMat.SetShaderParameter("cloud_cover", clouds);
        skyMat.SetShaderParameter("sun_color", sunColor);
        var sky = new Sky { SkyMaterial = skyMat, RadianceSize = Sky.RadianceSizeEnum.Size256 };

        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = sky,
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightSkyContribution = .45f,
            AmbientLightColor = new Color(.55f, .71f, .98f),
            AmbientLightEnergy = .92f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            TonemapExposure = 1.0f,
            TonemapWhite = 8f,

            GlowEnabled = true,
            GlowIntensity = .72f,
            GlowStrength = 0.9f,
            GlowBloom = 0.02f,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive,
            GlowHdrThreshold = 1.25f,

            FogEnabled = true,
            FogMode = Godot.Environment.FogModeEnum.Exponential,
            FogLightColor = haze,
            FogLightEnergy = 1.0f,
            FogDensity = biome == Biome.Desert ? 0.00032f : 0.00016f,
            FogSkyAffect = 0.0f,
            FogHeight = 60f,
            FogHeightDensity = 0.0008f,
            FogAerialPerspective = 0.5f,
            FogSunScatter = 0.15f,

            SsaoEnabled = true,
            SsaoRadius = 2.5f,
            SsaoIntensity = 1.4f,

            AdjustmentEnabled = true,
            AdjustmentSaturation = biome == Biome.Desert ? 1.2f : 1.36f,
            AdjustmentContrast = 1.09f,
        };
        env.VolumetricFogEnabled = volumetricFog;
        env.VolumetricFogDensity = 0.0003f;
        env.VolumetricFogAlbedo = haze;
        env.VolumetricFogLength = 200f;
        env.VolumetricFogAmbientInject = 0.1f;
        env.VolumetricFogAnisotropy = 0.5f;

        World = new WorldEnvironment { Environment = env };
        AddChild(World);

        Moon = new DirectionalLight3D
        {
            Name = "Sun",
            LightColor = sunColor * new Color(1f, .94f, .86f),
            LightEnergy = biome == Biome.Desert ? 2.05f : 2.45f,
            LightSpecular = 1.25f,
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowMaxDistance = 900f,
            ShadowBlur = 1.0f,
            LightAngularDistance = 0.5f,
        };
        // Afternoon sun from the south-west, raking across the stonework
        Moon.RotationDegrees = new Vector3(-37, -140, 0);
        AddChild(Moon);
    }

    private void Build(bool volumetricFog, Biome biome)
    {
        var skyMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/sky.gdshader") };
        skyMat.SetShaderParameter("aurora", biome == Biome.Mountains);
        if (biome == Biome.Desert)
        {
            // Warmer, dustier horizon over the sand
            skyMat.SetShaderParameter("horizon_color", new Color(0.06f, 0.055f, 0.07f));
        }
        var sky = new Sky { SkyMaterial = skyMat, RadianceSize = Sky.RadianceSizeEnum.Size256 };

        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = sky,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = biome == Biome.Desert ? new Color(0.43f, 0.44f, 0.59f) : new Color(0.36f, 0.47f, 0.69f),
            AmbientLightEnergy = .86f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            TonemapExposure = 1.35f,
            TonemapWhite = 6f,

            GlowEnabled = true,
            GlowIntensity = 1.24f,
            GlowStrength = 1.1f,
            GlowBloom = 0.018f,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive,
            GlowHdrThreshold = .76f,

            FogEnabled = true,
            FogMode = Godot.Environment.FogModeEnum.Exponential,
            FogLightColor = biome == Biome.Desert ? new Color(0.06f, 0.06f, 0.09f) : new Color(0.105f, 0.17f, 0.29f),
            FogLightEnergy = 1.0f,
            FogDensity = 0.00042f,
            FogSkyAffect = 0.1f,
            FogHeight = 38f,
            FogHeightDensity = 0.0012f,
            FogAerialPerspective = 0.25f,
            FogSunScatter = 0.08f,

            SsaoEnabled = true,
            SsaoRadius = 2.5f,
            SsaoIntensity = 1.6f,

            AdjustmentEnabled = true,
            AdjustmentSaturation = 1.14f,
            AdjustmentContrast = 1.01f,
        };
        // Fog parameters are always set so the settings menu can switch it on and off live.
        {
            env.VolumetricFogEnabled = volumetricFog;
            env.VolumetricFogDensity = 0.0012f;
            env.VolumetricFogAlbedo = new Color(0.45f, 0.5f, 0.62f);
            env.VolumetricFogLength = 180f;
            env.VolumetricFogAmbientInject = 0.04f;
            env.VolumetricFogAnisotropy = 0.4f;
        }

        World = new WorldEnvironment { Environment = env };
        AddChild(World);

        Moon = new DirectionalLight3D
        {
            Name = "Moon",
            LightColor = new Color(0.52f, 0.74f, 1.0f),
            LightEnergy = 1.36f,
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowMaxDistance = 900f,
            ShadowBlur = 1.5f,
            LightAngularDistance = 0.6f,
        };
        // Moon low in the north-east sky
        Moon.RotationDegrees = new Vector3(-28, 145, 0);
        AddChild(Moon);
    }
}
