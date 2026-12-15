namespace SoundSetup;

/// <summary>
/// What the Test found to be the clearest way to make one channel out of two.
/// Weights are the factors for the left and right channel (a negative weight inverts that channel).
/// The delays line the two channels up in time before they are added, so no frequencies cancel.
/// </summary>
public sealed record BestParams(double WeightLeft, double WeightRight, int DelayLeftUs, int DelayRightUs, bool Tested)
{
    /// <summary>Used until the Test has run: the same as Mix both channels.</summary>
    public static readonly BestParams Untested = new(0.5, 0.5, 0, 0, false);
}

/// <summary>Pure math for turning a left and right sample into one mono sample. Shared by the cable mode, the test and the Equalizer APO config.</summary>
public static class MonoMixer
{
    /// <summary>Simple per-sample mix for the modes without delay. Best quality needs a MonoProcessor because of its delay.</summary>
    public static float Mix(float left, float right, MonoMode mode, float gain)
    {
        var (l, r) = Factors(mode, BestParams.Untested);
        return SoftClip((float)(l * left + r * right) * gain);
    }

    /// <summary>Returns the factors (for left, for right).</summary>
    public static (double l, double r) Factors(MonoMode mode) => Factors(mode, BestParams.Untested);

    public static (double l, double r) Factors(MonoMode mode, BestParams best) => mode switch
    {
        MonoMode.LeftOnly => (1.0, 0.0),
        MonoMode.RightOnly => (0.0, 1.0),
        MonoMode.MixInvertRight => (0.5, -0.5),
        MonoMode.BestQuality => (best.WeightLeft, best.WeightRight),
        _ => (0.5, 0.5),
    };

    /// <summary>
    /// Leaves normal levels untouched and rounds off only peaks above 0.9, so a high Volume does not crackle
    /// the way a hard cut at 1.0 does. The result never goes past 1.0.
    /// </summary>
    public static float SoftClip(float v)
    {
        const float knee = 0.9f;
        float a = Math.Abs(v);
        if (a <= knee) return v;
        float over = (a - knee) / (1f - knee);
        float shaped = knee + (1f - knee) * MathF.Tanh(over);
        return v < 0 ? -shaped : shaped;
    }
}

/// <summary>
/// Turns a stream of stereo frames into mono with the chosen mode, including the time alignment of Best quality.
/// Not thread safe: one processor per audio stream.
/// </summary>
public sealed class MonoProcessor
{
    float wl = 0.5f, wr = 0.5f, gain = 1f;
    float[] lineL = new float[1], lineR = new float[1];
    int dl, dr, pos;

    public int DelayLeftSamples => dl;
    public int DelayRightSamples => dr;

    public void Configure(MonoMode mode, BestParams best, float gain, int sampleRate)
    {
        var (l, r) = MonoMixer.Factors(mode, best);
        wl = (float)l; wr = (float)r; this.gain = gain;
        int newDl = 0, newDr = 0;
        if (mode == MonoMode.BestQuality)
        {
            newDl = UsToSamples(best.DelayLeftUs, sampleRate);
            newDr = UsToSamples(best.DelayRightUs, sampleRate);
        }
        if (newDl != dl || newDr != dr || lineL.Length < Math.Max(newDl, newDr) + 1)
        {
            dl = newDl; dr = newDr;
            int n = Math.Max(dl, dr) + 1;
            lineL = new float[n]; lineR = new float[n]; pos = 0;
        }
    }

    public static int UsToSamples(int us, int rate) => Math.Max(0, (int)Math.Round(us * (double)rate / 1_000_000.0));

    /// <summary>The mono mix alone, with no volume. The cable path applies the volume after the voice clean-up, where the filter applies it (1.7.3.41).</summary>
    public float Mix(float left, float right)
    {
        int n = lineL.Length;
        lineL[pos] = left; lineR[pos] = right;
        float l = lineL[(pos - dl + n) % n];
        float r = lineR[(pos - dr + n) % n];
        pos = (pos + 1) % n;
        return wl * l + wr * r;
    }

    public float Process(float left, float right) => MonoMixer.SoftClip(Mix(left, right) * gain);

    /// <summary>Makes a stereo buffer (both sides the mono sound) from interleaved stereo input.</summary>
    public static float[] Render(float[] stereo, MonoMode mode, BestParams best, float gain, int rate)
    {
        var p = new MonoProcessor();
        p.Configure(mode, best, gain, rate);
        var o = new float[stereo.Length];
        for (int i = 0; i + 1 < stereo.Length; i += 2)
            o[i] = o[i + 1] = p.Process(stereo[i], stereo[i + 1]);
        return o;
    }
}
