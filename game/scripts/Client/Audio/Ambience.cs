using Godot;

namespace NightArtillery.Client.Audio;

/// <summary>Night ambience: wind (louder when the match wind is strong) and crickets.</summary>
public partial class Ambience : Node
{
    private AudioStreamPlayer _wind = null!, _crickets = null!;
    /// <summary>0..1, how hard the wind blows.</summary>
    public float Strength = 0.4f;
    private float _current = 0.4f;

    public override void _Ready()
    {
        _wind = new AudioStreamPlayer { Stream = SoundBank.Get(SoundBank.Wind), Bus = Sfx.BusAmbient, VolumeDb = -14, Autoplay = true };
        _crickets = new AudioStreamPlayer { Stream = SoundBank.Get(SoundBank.Crickets), Bus = Sfx.BusAmbient, VolumeDb = -24, Autoplay = true };
        AddChild(_wind);
        AddChild(_crickets);
    }

    public override void _Process(double delta)
    {
        _current = Mathf.Lerp(_current, Strength, 1 - Mathf.Exp(-(float)delta * 0.5f));
        _wind.VolumeDb = Mathf.Lerp(-20f, -8f, _current);
        _wind.PitchScale = Mathf.Lerp(0.85f, 1.2f, _current);
        // Crickets go quiet when the wind picks up
        _crickets.VolumeDb = Mathf.Lerp(-22f, -32f, _current);
    }
}
