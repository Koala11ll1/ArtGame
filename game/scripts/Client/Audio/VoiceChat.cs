using System;
using System.Collections.Generic;
using System.Linq;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Audio;

public enum VoiceMode { Push, Open, Off }

/// <summary>
/// Voice chat of the player's group in a networked siege: microphone → packets, packets → loudspeakers. Who hears whom
/// is the server's business (<see cref="ServerSession"/>). The microphone is only open while there is someone in the
/// group to talk to, or for the test in the settings; nothing is recorded.
/// </summary>
public partial class VoiceChat : Node
{
    public const Key TalkKey = Key.V;
    private const float OpenLevel = 0.025f, OpenFor = 0.5f;

    private sealed class Speaker
    {
        public readonly VoiceQueue Queue = new();
        public AudioStreamPlayer Player = null!;
        public float SpokeAgo = 10;
        public int Packets;
    }

    public static VoiceChat? Instance { get; private set; }

    private Settings _s = null!;
    private ClientSession? _client;
    private readonly Dictionary<int, Speaker> _speakers = new();
    private VoiceSender _sender = new();
    private bool _micOn, _micFailed, _sending;
    private float _open;
    /// <summary>People not listened to until the game is closed.</summary>
    private readonly HashSet<string> _muted = new();
    /// <summary>The keyboard is busy with something else (the chat).</summary>
    public Func<bool> Typing = () => false;
    /// <summary>Settings: the player hears themselves.</summary>
    public bool Testing { get; set; }
    /// <summary>Dev (network tests): a tone in place of a microphone.</summary>
    public bool Tone;
    private double _toneAt, _logIn;

    public static VoiceChat Create(Settings s) => Instance = new VoiceChat { Name = "Voice", _s = s, ProcessMode = ProcessModeEnum.Always };

    /// <summary>What was said goes out now.</summary>
    public bool Talking => _sending && !Testing;
    /// <summary>There is no microphone, or the system does not let the game use it.</summary>
    public bool MicFailed => _micFailed;
    public bool Off => _s.VoiceMode == VoiceMode.Off;
    public bool PushToTalk => _s.VoiceMode == VoiceMode.Push;
    public float Level => _micOn ? _sender.Level : 0;
    public bool Speaks(int fighter) => _speakers.TryGetValue(fighter, out var s) && s.SpokeAgo < 0.25f;
    public bool IsMuted(string name) => _muted.Contains(name);
    public void Mute(string name, bool on) { if (on) _muted.Add(name); else _muted.Remove(name); }

    /// <summary>The other people in this player's group.</summary>
    public IEnumerable<Fighter> Mates => _client?.Siege is { } m ? m.Fighters.Where(f => f.Id != m.You && !f.IsBot && f.SameGroup(m.Fighters[m.You])) : [];

    public void Join(ClientSession client)
    {
        Leave();
        _client = client;
        client.Heard += OnHeard;
    }

    public void Leave()
    {
        if (_client != null) _client.Heard -= OnHeard;
        _client = null;
        foreach (var s in _speakers.Values) s.Player.QueueFree();
        _speakers.Clear();
    }

    private void OnHeard(VoiceMsg v)
    {
        if (_client?.Siege is not { } m || _s.VoiceMode == VoiceMode.Off || IsMuted(m.Fighters[v.From].Name)) return;
        Play(v.From, v);
    }

    private void Play(int who, VoiceMsg v)
    {
        if (Voice.Decode(v.Sound) is not { } sound) return;
        if (!_speakers.TryGetValue(who, out var s))
        {
            _speakers[who] = s = new Speaker { Player = new AudioStreamPlayer { Stream = new AudioStreamGenerator { MixRate = Voice.Rate, BufferLength = 0.06f }, Bus = Sfx.BusVoice } };
            AddChild(s.Player);
            s.Player.Play();
        }
        s.Queue.Put(v.Number, sound);
        s.Packets++;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Listen(dt);
        foreach (var s in _speakers.Values)
        {
            s.SpokeAgo += dt;
            if (s.Player.GetStreamPlayback() is not AudioStreamGeneratorPlayback to || to.GetFramesAvailable() is not (> 0 and var n)) continue;
            var sound = new float[n];
            if (s.Queue.Read(sound)) s.SpokeAgo = 0;
            to.PushBuffer(Array.ConvertAll(sound, v => new Vector2(v, v)));
        }
        if (Tone && (_logIn -= delta) <= 0)
        {
            _logIn = 5;
            GD.Print($"Voice: group [{string.Join(", ", Mates.Select(f => f.Name))}], heard {(_speakers.Count == 0 ? "nobody" : string.Join(", ", _speakers.Select(x => $"{(_client?.Siege is { } m && x.Key >= 0 ? m.Fighters[x.Key].Name : "myself")} ×{x.Value.Packets}{(Speaks(x.Key) ? " (now)" : "")}")))}");
        }
    }

    /// <summary>The microphone: open it when it is needed, and send what is meant for the group.</summary>
    private void Listen(float dt)
    {
        bool want = !Tone && (Testing || (_s.VoiceMode != VoiceMode.Off && Mates.Any()));
        if (want != _micOn && !(want && _micFailed))
        {
            var err = AudioServer.SetInputDeviceActive(want);
            _micFailed = want && err != Error.Ok;
            _micOn = want && !_micFailed;
            if (_micFailed) GD.Print($"Microphone: {err}");
        }
        if (!want) _micFailed = false; // another try next time
        var heard = Array.Empty<float>();
        double rate = Voice.Rate;
        if (Tone && _client != null)
        {
            heard = new float[(int)(dt * rate)];
            for (int i = 0; i < heard.Length; i++) heard[i] = 0.2f * Mathf.Sin((float)(_toneAt += Math.Tau * 330 / rate));
        }
        else if (_micOn && AudioServer.GetInputFramesAvailable() is > 0 and var n)
        {
            rate = AudioServer.GetInputMixRate();
            heard = Array.ConvertAll(AudioServer.GetInputFrames(n), v => (v.X + v.Y) / 2);
        }
        if (heard.Length > 0) foreach (float v in heard) if (Math.Abs(v) * _s.MicGain > OpenLevel) { _open = OpenFor; break; }
        _open -= dt;
        bool talk = Tone || Testing || (_micOn && _s.VoiceMode switch
        {
            VoiceMode.Open => _open > 0,
            VoiceMode.Push => !Typing() && GetWindow().HasFocus() && Input.IsPhysicalKeyPressed(TalkKey),
            _ => false,
        });
        if (talk && heard.Length > 0) foreach (var p in _sender.Push(heard, rate, _s.MicGain)) Send(p);
        else if (_sending && !talk && _sender.Finish() is { } rest) Send(rest);
        _sending = talk;
    }

    private void Send(VoiceMsg p)
    {
        if (Testing) Play(-1, p);
        else _client?.Send(p);
    }

    public void StopTest()
    {
        Testing = false;
        if (_speakers.Remove(-1, out var me)) me.Player.QueueFree();
    }

    public override void _ExitTree()
    {
        Leave();
        if (_micOn) AudioServer.SetInputDeviceActive(false);
    }
}
