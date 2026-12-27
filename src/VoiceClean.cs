namespace SoundSetup;

/// <summary>Voice clean-up presets (1.3.0). Off means the clean-up is off and the sound is not touched.</summary>
public enum VoicePreset { Off = 0, Light = 1, Voice = 2, StrongNoise = 3, Custom = 4 }

/// <summary>
/// Microphone clean-up that runs before the equalizer and compressor, in SoundSetup's own sound path (Virtual cable, Test, Compare).
/// Order: high-pass, de-click, noise reduction, noise gate, then the equalizer, S-boost and compressor, then a final limiter.
/// Equalizer APO's plugin does not have these stages.
/// </summary>
public sealed record VoiceParams(
    VoicePreset Preset, int HighPassHz, double NoiseReductionDb, bool GateOn, double GateDb, double GateRangeDb, bool DeClick, bool Limiter)
{
    public bool On => Preset != VoicePreset.Off;

    public static readonly VoiceParams Off = new(VoicePreset.Off, 0, 0, false, -50, 15, false, false);
    public static readonly int[] HighPassChoices = { 0, 50, 60, 80, 100, 120, 150 };

    /// <summary>The values of a preset. Starting points chosen by ear-less reasoning, not measured on a real voice: try them and report.</summary>
    /// <remarks>1.7.3.23 (Telegram 107765486: the bass went away and the voice sounded congested): the high-pass used to start at
    /// 80 Hz with a fourth-order slope, which takes about 6 dB out at 80 Hz and 24 dB at 40 Hz, so a male voice lost the fundamental
    /// that carries its weight. It now starts at 50 Hz (about 1 dB down at 80 Hz, 3 dB at 60 Hz) and the noise cut is gentler
    /// (6 dB instead of 10), which also removes most of the hollow, blocked-up sound the spectral cut made. The old numbers are
    /// still in Customize voice clean-up (80 Hz, 10 dB), so the old sound is two clicks away.</remarks>
    public static VoiceParams Of(VoicePreset p) => p switch
    {
        VoicePreset.Light => new(p, 50, 4, false, -50, 15, true, true),
        VoicePreset.Voice => new(p, 50, 6, true, -52, 15, true, true),
        VoicePreset.StrongNoise => new(p, 80, 12, true, -44, 25, true, true),
        _ => Off,
    };

    /// <summary>The numbers the presets carried up to 1.7.3.22, so an upgrade can tell "still on the preset" from "set by hand".</summary>
    public static VoiceParams? Previous(VoicePreset p) => p switch
    {
        VoicePreset.Light => new(p, 70, 6, false, -50, 15, true, true),
        VoicePreset.Voice => new(p, 80, 10, true, -52, 15, true, true),
        VoicePreset.StrongNoise => new(p, 100, 16, true, -44, 25, true, true),
        _ => null,
    };

    public VoiceParams WithPreset(VoicePreset p) => p == VoicePreset.Custom ? this with { Preset = p } : Of(p);

    /// <summary>
    /// 1.7.3.51, his rule: the neural stage runs only while the voice clean-up is Off. Any clean-up that is on means no
    /// neural stage, whatever its dB says, so two suppressors can never work on one signal. The window refuses the tick
    /// and says why, and it never touches the preset: 1.7.3.50 turned the preset into Custom to force the clean-up on,
    /// which is the bug he reported.
    /// </summary>
    public static bool NeuralAllowed(VoiceParams v) => !v.On;

    /// <summary>
    /// 1.7.3.52: the flag as it may actually be stored, for a wanted value and a clean-up. Every path that can set it
    /// goes through this one function (the tick box, the preset list, the Customize window's callback), so the window and
    /// the filter cannot disagree: with any clean-up that is on, the answer is false.
    /// </summary>
    public static bool NeuralFor(VoiceParams v, bool wanted) => wanted && NeuralAllowed(v);

    /// <summary>The wet/dry mix, as a percentage of the original signal mixed back under the model's output. 0 is the
    /// model alone (the default, so nothing changes until he moves it); 100 is the original signal.</summary>
    public static int NeuralMixClamped(int pct) => Math.Clamp(pct, 0, 100);

    /// <summary>
    /// 1.7.3.50: the noise reduction amount the window shows. While the neural stage is on the filter forces the spectral
    /// reducer to 0 dB, so the window shows 0 rather than a number that is not running. The saved amount is untouched and
    /// comes back when the box is unticked.
    /// </summary>
    public static double NoiseReductionShown(VoiceParams v, bool neural) => neural ? 0 : v.NoiseReductionDb;

    public VoiceParams Clamped() => this with
    {
        HighPassHz = Math.Clamp(HighPassHz, 0, 300),
        NoiseReductionDb = Math.Clamp(NoiseReductionDb, 0, 20),
        GateDb = Math.Clamp(GateDb, -70, -25),
        GateRangeDb = Math.Clamp(GateRangeDb, 3, 40),
    };

    public static string Name(VoicePreset p) => p switch
    {
        VoicePreset.Off => "Off (sound is not touched)",
        VoicePreset.Light => "Light (small noise cut)",
        VoicePreset.Voice => "Voice (try this first)",
        VoicePreset.StrongNoise => "Strong noise (fan, hiss, noisy room)",
        _ => "Custom (your own values)",
    };
}

/// <summary>Small radix-2 FFT, in place. Length must be a power of two.</summary>
static class Fft
{
    public static void Run(double[] re, double[] im, bool inverse)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = 2 * Math.PI / len * (inverse ? 1 : -1);
            double wr = Math.Cos(ang), wi = Math.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                double cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int a = i + k, b = i + k + len / 2;
                    double tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                    re[b] = re[a] - tr; im[b] = im[a] - ti;
                    re[a] += tr; im[a] += ti;
                    double ncr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = ncr;
                }
            }
        }
        if (inverse) for (int i = 0; i < n; i++) { re[i] /= n; im[i] /= n; }
    }
}

/// <summary>
/// Gentle noise reduction: spectral subtraction in 512-sample frames (50 percent overlap), with the noise level of each
/// frequency tracked from the quietest parts. The most it can turn anything down is the chosen amount, so speech is never cut hard.
/// With the amount at 0 it only delays the sound by <see cref="Latency"/> samples and returns it unchanged.
/// </summary>
public sealed class NoiseReducer
{
    const int N = 512, H = 256, Bins = N / 2 + 1;
    // 1.7.3.32: the estimate is seeded from the first frame, and the first frame of a stream is as likely to be speech
    // as noise, so for the first GraceS seconds the sound passes at unity while the estimate is learned. Without it a
    // stream that started mid-sentence had its first 0.4 s pulled down to the floor.
    const double GraceS = 0.4;
    double rate = 48000;
    public const int FrameLatency = N - 1;
    public int Latency => N - 1;

    readonly double[] win = new double[N], re = new double[N], im = new double[N];
    readonly double[] inRing = new double[N], ola = new double[2 * N];
    readonly double[] smooth = new double[Bins], noise = new double[Bins], gain = new double[Bins], target = new double[Bins];
    long n;            // samples seen
    bool init;
    double floorGain = 1, over = 1.6, rise = 1.0012;

    public NoiseReducer()
    {
        for (int i = 0; i < N; i++) win[i] = Math.Sin(Math.PI * i / N); // sqrt of the periodic Hann window
        Array.Fill(gain, 1.0);
    }

    public void Configure(double reductionDb, double rate)
    {
        this.rate = Math.Max(rate, 8000);
        floorGain = Math.Pow(10, -Math.Clamp(reductionDb, 0, 20) / 20.0);
        rise = Math.Pow(10, 0.1 / (Math.Max(rate, 8000) / H)); // the noise estimate may climb 1 dB per second
        over = 1.2 + Math.Min(1.0, reductionDb / 16.0) * 2.6; // deeper reduction also subtracts a little more
    }

    public void Reset()
    {
        Array.Clear(inRing); Array.Clear(ola); Array.Clear(smooth); Array.Clear(noise);
        Array.Fill(gain, 1.0); n = 0; init = false;
    }

    public float Process(float x)
    {
        inRing[n % N] = x;
        n++;
        if (n % H == 0 && n >= N) Frame();
        long e = n - N; // the sample that is complete now
        double y = 0;
        if (e >= 0) { int k = (int)(e % (2 * N)); y = ola[k]; ola[k] = 0; }
        return (float)y;
    }

    void Frame()
    {
        for (int i = 0; i < N; i++)
        {
            long idx = n - N + i;
            re[i] = inRing[idx % N] * win[i]; im[i] = 0;
        }
        Fft.Run(re, im, false);
        bool active = floorGain < 0.9999;
        if (active)
        {
            for (int k = 0; k < Bins; k++)
            {
                double p = re[k] * re[k] + im[k] * im[k];
                if (!init) { smooth[k] = p; noise[k] = p; }
                else
                {
                    smooth[k] += 0.2 * (p - smooth[k]);
                    if (smooth[k] < noise[k]) noise[k] = smooth[k]; else noise[k] *= rise;
                }
                double pg = 0.35 * p + 0.65 * smooth[k]; // mostly smoothed, so single loud bins do not flicker
                double g = 1.0 - over * noise[k] / (pg + 1e-18);
                target[k] = Math.Clamp(g, floorGain, 1.0);
            }
            bool first = !init;
            init = true;
            // 1.7.3.32: the startup grace: nothing is reduced until the estimate has GraceS seconds to learn from.
            if (first || n < (long)(GraceS * rate)) Array.Fill(gain, 1.0);
            else for (int k = 0; k < Bins; k++)
            {
                double t = (target[Math.Max(0, k - 1)] + 2 * target[k] + target[Math.Min(Bins - 1, k + 1)]) * 0.25; // smooth across frequency
                gain[k] = t >= gain[k] ? t : gain[k] + 0.4 * (t - gain[k]);                                      // open fast, close slowly
            }
        }
        else Array.Fill(gain, 1.0);
        for (int k = 0; k < Bins; k++) { re[k] *= gain[k]; im[k] *= gain[k]; if (k > 0 && k < N / 2) { re[N - k] = re[k]; im[N - k] = -im[k]; } }
        im[0] = 0; im[N / 2] = 0;
        Fft.Run(re, im, true);
        for (int i = 0; i < N; i++)
        {
            long idx = n - N + i;
            ola[(int)(idx % (2 * N))] += re[i] * win[i];
        }
    }
}

/// <summary>
/// Removes short clicks (mouth clicks, small pops): a sudden jump that lasts only a few samples and then goes back is
/// replaced by a straight line. Steady sound, speech and S sounds are left alone. Delays the sound by 16 samples.
/// </summary>
public sealed class DeClicker
{
    const int Len = 24, Lookahead = 16, MaxClick = 12;
    readonly float[] buf = new float[Len];
    long n;
    double avgD = 0.002;
    int skipUntil = -1;
    public int Latency => Lookahead;
    public int Repaired { get; private set; }

    float At(long i) => buf[(int)(((i % Len) + Len) % Len)];

    public void Reset() { Array.Clear(buf); n = 0; avgD = 0.002; skipUntil = -1; Repaired = 0; }

    public float Process(float x)
    {
        buf[(int)(n % Len)] = x;
        n++;
        // Test the sample k that is MaxClick behind the newest one, so the sounds after it are already known.
        long k = n - 1 - MaxClick;
        if (k >= 2)
        {
            double d = Math.Abs(At(k) - At(k - 1));
            avgD += (n < 4800 ? 0.01 : 0.0005) * (d - avgD);
            if (n >= 4800 && k > skipUntil && d > Math.Max(10 * avgD, 0.04))
            {
                double calm = Math.Max(Math.Abs(At(k - 1) - At(k - 2)), 0);
                double jump = At(k) - At(k - 1);
                if (calm < 0.5 * Math.Abs(jump))
                {
                    // Find where the sound comes back near the old level, and stays there for two samples.
                    for (int j = 1; j <= MaxClick - 2; j++)
                    {
                        double a = At(k - 1);
                        double back = Math.Abs(At(k + j) - a);
                        double back2 = Math.Abs(At(k + j + 1) - At(k + j));
                        if (back < 0.35 * Math.Abs(jump) && back2 < 0.35 * Math.Abs(jump) && Math.Abs(At(k + j + 1) - a) < 0.5 * Math.Abs(jump) + 0.01)
                        {
                            double b = At(k + j);
                            for (int m = 0; m < j; m++) buf[(int)((k + m) % Len)] = (float)(a + (b - a) * (m + 1) / (j + 1));
                            Repaired++;
                            skipUntil = (int)Math.Min(int.MaxValue, k + j + 2);
                            break;
                        }
                    }
                }
            }
        }
        long o = n - 1 - Lookahead;
        return o >= 0 ? At(o) : 0f;
    }
}

/// <summary>Noise gate: turns sound below the threshold down by the range (not to silence), with a 5 ms lookahead so the start of a word is not cut.</summary>
public sealed class NoiseGate
{
    float[] line = new float[1];
    int la = 1, pos;
    double env, gain = 1;
    double openLin, closeLin, rangeLin, cEnvRel, cOpen, cClose;
    int holdSamples, holdLeft;
    bool open;
    bool on;
    public int Latency => la;

    public void Configure(bool on, double thresholdDb, double rangeDb, double rate)
    {
        this.on = on;
        if (rate <= 1000) rate = 48000;
        openLin = Math.Pow(10, thresholdDb / 20);
        closeLin = Math.Pow(10, (thresholdDb - 4) / 20);
        rangeLin = Math.Pow(10, -Math.Abs(rangeDb) / 20);
        cEnvRel = Math.Exp(-1.0 / (0.020 * rate));
        cOpen = 1 - Math.Exp(-1.0 / (0.004 * rate));
        cClose = 1 - Math.Exp(-1.0 / (0.120 * rate));
        holdSamples = (int)(0.150 * rate);
        int l = Math.Max(1, (int)(0.005 * rate));
        if (l != la || line.Length != l + 1) { la = l; line = new float[la + 1]; pos = 0; }
    }

    public float Process(float x)
    {
        double a = Math.Abs(x);
        env = a > env ? a : env * cEnvRel;
        if (on)
        {
            if (env >= openLin) { open = true; holdLeft = holdSamples; }
            else if (open && env < closeLin) { if (holdLeft > 0) holdLeft--; else open = false; }
            else if (open && holdLeft > 0 && env < openLin) holdLeft--;
        }
        else open = true;
        double want = open ? 1.0 : rangeLin;
        gain += (want > gain ? cOpen : cClose) * (want - gain);
        line[pos] = x;
        int rd = pos - la; if (rd < 0) rd += line.Length;
        pos++; if (pos >= line.Length) pos = 0;
        return (float)(line[rd] * gain);
    }
}

/// <summary>
/// The whole microphone path after the mono step: voice clean-up, then equalizer, S-boost and compressor, then a final limiter.
/// If a value ever turns invalid (NaN), the clean-up is switched off for the rest of the run and plain sound continues
/// (<see cref="Failed"/> becomes true). Not thread safe: one per audio stream.
/// </summary>
public sealed class MicChain
{
    readonly Biquad[] hp = { Biquad.HighPass(80, 0.7071, 48000), Biquad.HighPass(80, 0.7071, 48000) };
    readonly DeClicker click = new();
    readonly NoiseReducer nr = new();
    readonly NoiseGate gate = new();
    readonly Enhancer enh = new();
    readonly Dynamics lim = new();
    VoiceParams v = VoiceParams.Off;
    int rate = 48000, lastHp = -1, lastRate;
    bool first = true;
    double mix; // 0 = untouched sound, 1 = fully cleaned; moves slowly so switching is not heard as a click
    double mixStep = 0.001;

    public bool Failed { get; private set; }
    public int Repaired => click.Repaired;
    public EnhanceParams Enhance => enh.Params;
    public float SBoostNowDb => enh.SBoostNowDb;
    public float ReductionDb => enh.ReductionDb;
    /// <summary>Samples of delay the voice clean-up adds while it is on (the equalizer path adds its own 1.5 ms).</summary>
    // 1.7.3.32: the de-click stage's lookahead only counts while de-click is on; with it off that stage passes the
    // sample straight through, so this used to be 16 samples too long.
    public int VoiceLatency => nr.Latency + (v.DeClick ? click.Latency : 0) + gate.Latency;
    /// <summary>The limiter stays in the path even when the clean-up is off, so switching it on or off never moves the sound in time (it adds 1.5 ms).</summary>
    public int Latency => enh.Latency + lim.Latency + (v.On ? VoiceLatency : 0);

    public void Configure(VoiceParams voice, EnhanceParams e, int sampleRate, float volume = 1f)
    {
        voice = voice.Clamped();
        bool fresh = first || sampleRate != lastRate;
        rate = sampleRate;
        // 1.7.3.41: the volume goes to the S-boost detector so it hears the sound before the app's volume, as the
        // filter's detector does (plugin/mm_chain.h).
        enh.Configure(e, sampleRate, volume);
        if (voice.HighPassHz != lastHp || fresh)
        {
            if (voice.HighPassHz > 0)
                for (int i = 0; i < hp.Length; i++) { var nb = Biquad.HighPass(voice.HighPassHz, 0.7071, sampleRate); nb.CopyStateFrom(hp[i]); hp[i] = nb; }
            lastHp = voice.HighPassHz;
        }
        nr.Configure(voice.NoiseReductionDb, sampleRate);
        gate.Configure(voice.GateOn, voice.GateDb, voice.GateRangeDb, sampleRate);
        // 1.7.3.30: the limiter is on when the row is ticked OR the chain needs it (an equalizer or compressor boost can
        // clip), which is the same rule the filter now uses. The row can add it, never take it away.
        // 1.7.3.31: the S-boost belongs in this rule too: at 12 dB with everything else off it took the sound to 3.18,
        // and even the default 6 dB on an ordinary "s" reached 1.15.
        lim.Configure(false, 0, 1, 10, 100, 0, 0, sampleRate, voice.Limiter || e.EqOn || e.CompOn || e.SBoostOn);
        if (fresh) { click.Reset(); nr.Reset(); lim.Reset(); }
        if (voice.On && !v.On) { click.Reset(); nr.Reset(); }
        mixStep = 1.0 / Math.Max(1.0, (VoiceLatency + 0.010 * sampleRate));
        v = voice; first = false; lastRate = sampleRate;
    }

    /// <summary>The voice clean-up alone (high-pass, de-click, noise reduction, gate), with its fade. The rest of the chain is ProcessRest.</summary>
    // 1.7.3.41: split so the cable path can put the app's volume between the two, in the same place the filter does
    // (apo/mm_apo_glue.h): mono mix, voice clean-up, volume, then the equalizer, S-boost and limiter. On the cable the
    // volume used to be inside the mono mix, before the clean-up, so it changed what the gate and the noise reducer saw.
    public float ProcessVoice(float x)
    {
        if (!float.IsFinite(x)) x = 0f;
        try
        {
            float u = x;
            if (!Failed && (v.On || mix > 0))
            {
                double h = x;
                if (v.HighPassHz > 0) foreach (var f in hp) h = f.Process(h);
                float c = v.DeClick ? click.Process((float)h) : (float)h;
                float r = nr.Process(c);
                float g = gate.Process(r);
                mix += Math.Clamp((v.On ? 1.0 : 0.0) - mix, -mixStep, mixStep);
                // While switching, fade between the plain sound (not delayed) and the cleaned sound.
                u = mix >= 1.0 ? g : (float)((1 - mix) * x + mix * g);
            }
            return u;
        }
        catch
        {
            Failed = true;
            mix = 0;
            return x;
        }
    }

    /// <summary>The equalizer, S-boost and limiter, on whatever the clean-up and the volume left.</summary>
    public float ProcessRest(float x)
    {
        if (!float.IsFinite(x)) x = 0f;
        try
        {
            float y = lim.Process(enh.Process(x));
            if (!float.IsFinite(y)) throw new InvalidOperationException("not finite");
            return y;
        }
        catch
        {
            Failed = true;
            mix = 0;
            return x;
        }
    }

    /// <summary>One sample of the cable path: the mono mix, the clean-up, the app's volume, then the chain.</summary>
    // 1.7.3.41: the cable and the filter now apply the volume in the same place, which is what makes the two paths agree
    // at any volume. The soft knee is skipped at unity exactly as the filter skips it (gain != 1.0f there).
    public float ProcessCable(float mix, float gain)
    {
        if (!(gain > 0f)) gain = 1f;
        float v = ProcessVoice(mix);
        if (gain != 1f) v = MonoMixer.SoftClip(v * gain);
        return ProcessRest(v);
    }

    public float Process(float x)
    {
        if (!float.IsFinite(x)) x = 0f;
        return ProcessRest(ProcessVoice(x));
    }

    /// <summary>For tests against the C version (plugin/mm_voice.h): only high-pass, de-click, noise reduction and gate, fully on, one sample at a time.</summary>
    /// <summary>1.7.3.31: the same render, but one array per stage, in the order the chain runs them. The Linux voice
    /// test uses it to find which stage the C and the C# disagree on, instead of only seeing the end of the chain.</summary>
    public static float[][] RenderStageDumps(float[] mono, VoiceParams voice, int rate)
    {
        var ch = new MicChain();
        ch.Configure(voice, EnhanceParams.Off, rate);
        int n = mono.Length;
        var hp = new float[n]; var dc = new float[n]; var nr = new float[n]; var gt = new float[n];
        for (int i = 0; i < n; i++)
        {
            double h = mono[i];
            if (voice.HighPassHz > 0) foreach (var f in ch.hp) h = f.Process(h);
            hp[i] = (float)h;
            float c = voice.DeClick ? ch.click.Process((float)h) : (float)h;
            dc[i] = c;
            float r = ch.nr.Process(c);
            nr[i] = r;
            gt[i] = ch.gate.Process(r);
        }
        return new[] { hp, dc, nr, gt };
    }

    public static float[] RenderStages(float[] mono, VoiceParams voice, int rate)
    {
        var ch = new MicChain();
        ch.Configure(voice, EnhanceParams.Off, rate);
        var o = new float[mono.Length];
        for (int i = 0; i < mono.Length; i++)
        {
            double h = mono[i];
            if (voice.HighPassHz > 0) foreach (var f in ch.hp) h = f.Process(h);
            float c = voice.DeClick ? ch.click.Process((float)h) : (float)h;
            o[i] = ch.gate.Process(ch.nr.Process(c));
        }
        return o;
    }

    /// <summary>Offline: runs a stereo buffer whose sides are the same mono sound. The delay is taken out so the result lines up.</summary>
    public static float[] Render(float[] monoStereo, VoiceParams voice, EnhanceParams e, int rate)
    {
        var ch = new MicChain();
        ch.Configure(voice, e, rate);
        ch.mix = voice.On ? 1.0 : 0.0; // start fully on: the first sound is already cleaned
        int frames = monoStereo.Length / 2, la = ch.Latency;
        var o = new float[monoStereo.Length];
        for (int i = 0; i < frames + la; i++)
        {
            float y = ch.Process(i < frames ? monoStereo[2 * i] : 0f);
            int j = i - la;
            if (j >= 0) o[2 * j] = o[2 * j + 1] = y;
        }
        return o;
    }
}
