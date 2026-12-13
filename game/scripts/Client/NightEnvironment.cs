using Godot;

namespace NightArtillery.Client;

/// <summary>Moonlit night: procedural sky, moon light with shadows, fog, glow.</summary>
public partial class NightEnvironment : Node3D
{
    public DirectionalLight3D Moon { get; private set; } = null!;
    public WorldEnvironment World { get; private set; } = null!;

    public static NightEnvironment Create(bool volumetricFog)
    {
        var n = new NightEnvironment { Name = "Night" };
        n.Build(volumetricFog);
        return n;
    }

    private void Build(bool volumetricFog)
    {
        var skyMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/sky.gdshader") };
        var sky = new Sky { SkyMaterial = skyMat, RadianceSize = Sky.RadianceSizeEnum.Size256 };

        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = sky,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.20f, 0.26f, 0.42f),
            AmbientLightEnergy = 0.55f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            TonemapExposure = 1.35f,
            TonemapWhite = 6f,

            GlowEnabled = true,
            GlowIntensity = 0.9f,
            GlowStrength = 1.1f,
            GlowBloom = 0.04f,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive,
            GlowHdrThreshold = 1.1f,

            FogEnabled = true,
            FogMode = Godot.Environment.FogModeEnum.Exponential,
            FogLightColor = new Color(0.045f, 0.06f, 0.10f),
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
            AdjustmentSaturation = 0.9f,
            AdjustmentContrast = 1.08f,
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
            LightColor = new Color(0.62f, 0.72f, 1.0f),
            LightEnergy = 0.9f,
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
