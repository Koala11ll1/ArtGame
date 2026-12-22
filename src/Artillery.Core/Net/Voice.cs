namespace Artillery.Core;

/// <summary>
/// Speech for the voice chat: 16 kHz, one channel, four bits a sample (IMA ADPCM), 60 ms in a packet, about 8 KB/s.
/// Every packet can be played without the ones before it, so a lost one costs only itself.
/// </summary>
public static class Voice
{
    public const int Rate = 16000, FrameSamples = 960, FrameBytes = 3 + FrameSamples / 2;
    /// <summary>Packets a person who never stops talking sends in a second.</summary>
    public const double FramesPerSecond = (double)Rate / FrameSamples;

    private static readonly int[] StepUp = { -1, -1, -1, -1, 2, 4, 6, 8 };
    private static readonly int[] StepSizes = Enumerable.Range(0, 89).Select(i => (int)Math.Round(7 * Math.Pow(1.1, i))).ToArray();

    /// <param name="samples"><see cref="FrameSamples"/> of them, −1 to 1.</param>
    /// <param name="index">How coarse the steps were at the end of the last packet; carried on so that a packet does not start too fine.</param>
    public static byte[] Encode(ReadOnlySpan<float> samples, ref int index)
    {
        if (samples.Length != FrameSamples) throw new ArgumentException("Wrong frame length");
        var data = new byte[FrameBytes];
        int value = Whole(samples[0]);
        index = Math.Clamp(index, 0, StepSizes.Length - 1);
        (data[0], data[1], data[2]) = ((byte)value, (byte)(value >> 8), (byte)index);
        for (int i = 0; i < FrameSamples; i++)
        {
            int size = StepSizes[index], off = Whole(samples[i]) - value, code = 0;
            if (off < 0) (code, off) = (8, -off);
            code |= Math.Min(7, off * 4 / size);
            Next(code, ref value, ref index);
            data[3 + i / 2] |= (byte)(i % 2 == 0 ? code : code << 4);
        }
        return data;
    }

    /// <summary>Null when it is no packet of ours.</summary>
    public static float[]? Decode(byte[] data)
    {
        if (data.Length != FrameBytes || data[2] >= StepSizes.Length) return null;
        int value = (short)(data[0] | data[1] << 8), index = data[2];
        var samples = new float[FrameSamples];
        for (int i = 0; i < FrameSamples; i++)
        {
            Next(data[3 + i / 2] >> (i % 2 * 4) & 15, ref value, ref index);
            samples[i] = value / 32768f;
        }
        return samples;
    }

    private static void Next(int code, ref int value, ref int index)
    {
        int step = StepSizes[index] * (2 * (code & 7) + 1) / 8;
        value = Math.Clamp(value + ((code & 8) != 0 ? -step : step), short.MinValue, short.MaxValue);
        index = Math.Clamp(index + StepUp[code & 7], 0, StepSizes.Length - 1);
    }

    private static int Whole(float v) => float.IsFinite(v) ? (int)Math.Clamp(v * 32767, short.MinValue, short.MaxValue) : 0;
}

/// <summary>Makes packets of what the microphone hears, whatever its rate.</summary>
public sealed class VoiceSender
{
    private readonly float[] _frame = new float[Voice.FrameSamples];
    private int _filled, _index;
    private double _sum, _weight;
    private ushort _seq;

    /// <summary>How loud the last sound was, 0–1.</summary>
    public float Level { get; private set; }

    /// <param name="rate">Samples per second of <paramref name="heard"/>.</param>
    public List<VoiceMsg> Push(ReadOnlySpan<float> heard, double rate, float gain = 1)
    {
        var ready = new List<VoiceMsg>();
        double part = Voice.Rate / rate; // how much of an outgoing sample each incoming one covers
        float peak = 0;
        foreach (float h in heard)
        {
            float v = Math.Clamp(h * gain, -1, 1);
            peak = Math.Max(peak, Math.Abs(v));
            double left = part;
            while (_weight + left >= 1 - 1e-9)
            {
                double take = Math.Max(0, 1 - _weight);
                Add((float)(_sum + v * take));
                (_sum, _weight, left) = (0, 0, Math.Max(0, left - take));
            }
            (_sum, _weight) = (_sum + v * left, _weight + left);
        }
        if (heard.Length > 0) Level = peak;
        return ready;

        void Add(float v)
        {
            _frame[_filled++] = v;
            if (_filled == _frame.Length) ready.Add(Pack());
        }
    }

    /// <summary>The key was let go: what is left of the last word.</summary>
    public VoiceMsg? Finish()
    {
        (_sum, _weight, Level) = (0, 0, 0);
        if (_filled == 0) return null;
        Array.Clear(_frame, _filled, _frame.Length - _filled);
        return Pack();
    }

    private VoiceMsg Pack()
    {
        _filled = 0;
        return new VoiceMsg(-1, _seq++, Voice.Encode(_frame, ref _index));
    }
}

/// <summary>One speaker as this client hears them: evens out packets that come in bunches, late or not at all.</summary>
public sealed class VoiceQueue
{
    private const int Start = 2 * Voice.FrameSamples, Most = 6 * Voice.FrameSamples;
    private readonly Queue<float> _samples = new();
    private float[] _last = Array.Empty<float>();
    private int _next = -1, _waited;
    private bool _playing;

    public int Queued => _samples.Count;

    public void Put(ushort seq, float[] sound)
    {
        int ahead = _next < 0 ? 0 : (short)(seq - (ushort)_next);
        if (ahead is < 0 and > -50) return; // too late, its place has been filled
        // Up to three lost ones: the last sound once more, fainter
        if (_playing && ahead is > 0 and <= 3)
            for (int i = 0; i < ahead; i++)
                foreach (float v in _last) _samples.Enqueue(v * (i == 0 ? 0.5f : 0));
        foreach (float v in sound) _samples.Enqueue(v);
        (_last, _next) = (sound, (ushort)(seq + 1));
        // Rather skip a piece than stay behind for good
        if (_samples.Count > Most) while (_samples.Count > Start) _samples.Dequeue();
    }

    /// <summary>The next sounds to play; silence where there are none.</summary>
    /// <returns>Whether anything of it is speech.</returns>
    public bool Read(Span<float> into)
    {
        if (!_playing && _samples.Count > 0)
        {
            _waited += into.Length;
            _playing = _samples.Count >= Start || _waited > Start;
        }
        if (!_playing)
        {
            into.Clear();
            return false;
        }
        _waited = 0;
        int n = Math.Min(into.Length, _samples.Count);
        for (int i = 0; i < n; i++) into[i] = _samples.Dequeue();
        into[n..].Clear();
        if (_samples.Count == 0) _playing = false;
        return n > 0;
    }
}
