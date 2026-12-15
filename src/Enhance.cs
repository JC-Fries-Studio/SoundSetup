namespace SoundSetup;

/// <summary>Equalizer presets, in plain words. Natural means the equalizer is off.
/// 1.7.3.27 adds Deep voice, Noisy room and Quiet talker at the end, so the saved numbers of the older ones do not move.</summary>
public enum EqPreset { Natural = 0, ClearVoice = 1, Warm = 2, ReduceBoom = 3, LessHarsh = 4, RadioVoice = 5, Custom = 6, Voice = 7, DeepVoice = 8, NoisyRoom = 9, QuietTalker = 10 }

/// <summary>Compressor presets. Off means the compressor is off.</summary>
public enum CompPreset { Off = 0, Gentle = 1, Medium = 2, Strong = 3, Custom = 4 }

/// <summary>S-boost presets (1.2.3). Off means the s-boost is off. Normal is what 1.2.2 always did.</summary>
public enum SBoostPreset { Off = 0, Light = 1, Normal = 2, Strong = 3, WeakMic = 4, TinnyMic = 5, Custom = 6 }

/// <summary>
/// Everything about the equalizer and the compressor that comes after the mono step. Replaced as a whole.
/// The same values drive Equalizer APO (through the registry) and the app's own sound path (Virtual cable and Test).
/// </summary>
public sealed record EnhanceParams(
    EqPreset Eq, int LowCutHz, double BassDb, double LowMidDb, double PresenceDb, double TrebleDb, double PreampDb,
    CompPreset Comp, double ThresholdDb, double Ratio, double AttackMs, double ReleaseMs, double MakeupDb,
    SBoostPreset SBoost = SBoostPreset.Off, double SBoostDb = 6, int SBoostFreqHz = 6000, double SBoostSensDb = -18, double SBoostReleaseMs = 35)
{
    public bool SBoostOn => SBoost != SBoostPreset.Off;
    /// <summary>Anything at all changes the sound: equalizer, compressor or s-boost.</summary>
    public bool AnyEffect => AnyOn || SBoostOn;

    public bool EqOn => Eq != EqPreset.Natural;
    public bool CompOn => Comp != CompPreset.Off;
    /// <summary>The dynamics stage (compressor, safety limiter) runs when either is on.</summary>
    public bool AnyOn => EqOn || CompOn;

    public static readonly EnhanceParams Off = new(EqPreset.Natural, 0, 0, 0, 0, 0, 0, CompPreset.Off, -22, 3, 10, 150, 4);

    // Where each band sits. Equalizer APO and the app use the same numbers.
    public const double BassHz = 120, LowMidHz = 300, PresenceHz = 3500, TrebleHz = 8000;
    public const double ShelfQ = 0.7071, PeakQ = 1.0;

    public static readonly int[] LowCutChoices = { 0, 60, 80, 100, 120, 150, 200 };

    /// <summary>The equalizer values of a preset: low cut, bass, low-mid, presence, treble, preamp.
    /// 1.7.3.27: no preset brings a low cut any more. The voice clean-up's high-pass is the only low cut in the chain,
    /// so a preset cannot quietly take the bottom out of a voice twice. The low cut below stays his to set in
    /// Customize, and a preset leaves it exactly as he set it.</summary>
    public static (int lowCut, double bass, double lowMid, double presence, double treble, double preamp) EqValues(EqPreset p) => p switch
    {
        EqPreset.ClearVoice => (0, 0, -2, 3, 1.5, -1),
        EqPreset.Warm => (0, 4, 1, -1, -3, -1),
        EqPreset.ReduceBoom => (0, -3, -2, 0, 0, 0),
        EqPreset.LessHarsh => (0, 0, 0, -3, -4, 0),
        EqPreset.RadioVoice => (0, 5, -4, 5, 1, -1),
        EqPreset.Voice => (0, 0, -3, 4, 2, 0), // 1.7.0.4 (named Voice since 1.7.0.5): for a thin laptop-array mic: highs lifted, 300 Hz cut. The limiter (-1 dBFS) runs whenever the equalizer is on.
        EqPreset.DeepVoice => (0, 6, -1, 1.5, 1, -1),   // 1.7.3.27: weight at 120 Hz, a little less box, top left open. No low cut, on purpose.
        EqPreset.NoisyRoom => (0, -2, -2, 3, 1, 0),     // 1.7.3.27: rumble trimmed with the bass shelf, words lifted so they sit above the noise.
        EqPreset.QuietTalker => (0, 2, 0, 4, 1, 0),     // 1.7.3.27: presence up for a soft voice; the compressor does the rest.
        _ => (0, 0, 0, 0, 0, 0),
    };

    /// <summary>
    /// 1.7.3.27: the low cut each preset used to bring, together with the bands it came with. Only used once, to move a
    /// saved setting that still carries a preset's low cut off it. Null means the bands were set by hand, so nothing moves.
    /// </summary>
    public static int? OldPresetLowCutFor(double bass, double lowMid, double presence, double treble, double preamp)
    {
        (int lowCut, double bass, double lowMid, double presence, double treble, double preamp)[] old =
        {
            (80, 0, -2, 2.5, 1.5, -1),   // Clear voice
            (60, 3, 1, -1, -2, -3),      // Warm, fuller voice
            (120, -3, -2, 0, 0, 0),      // Reduce boom and low rumble
            (80, 0, 0, -3, -4, 0),       // Less harsh, softer highs
            (100, 2, -3, 4, 1, -4),      // Radio voice
            (80, 0, -3, 4, 2, 0),        // Voice
        };
        foreach (var o in old)
            if (o.bass == bass && o.lowMid == lowMid && o.presence == presence && o.treble == treble && o.preamp == preamp)
                return o.lowCut;
        return null;
    }

    /// <summary>1.7.3.27: what each preset is for, in one sentence. The window shows it and the Read me prints it next to the measured response.</summary>
    public static string EqPurpose(EqPreset p) => p switch
    {
        EqPreset.Natural => "The equalizer is off and your voice is left alone.",
        EqPreset.ClearVoice => "Words come through more clearly: a little less mud at 300 Hz, more presence at 3500 Hz.",
        EqPreset.Warm => "A fuller, softer voice: more weight at the bottom and less top, for a thin or bright microphone.",
        EqPreset.ReduceBoom => "Takes the boom out of a voice that fills the room, and leaves the top alone.",
        EqPreset.LessHarsh => "Softens sharp S sounds and a hard top end.",
        EqPreset.RadioVoice => "A broadcast sound: weight at the bottom, the mud scooped out, strong presence.",
        EqPreset.Voice => "For a thin laptop or headset microphone: more presence and top, less mud.",
        EqPreset.DeepVoice => "For a voice that sounds small or thin: more weight at 120 Hz, a little less box, and the top left open. It brings no low cut, so the bottom of your voice stays.",
        EqPreset.NoisyRoom => "For a room with a fan, a computer or traffic: the rumble is trimmed and the words are lifted so they sit above the noise. The steady hiss itself is taken out by the noise cut in voice clean-up.",
        EqPreset.QuietTalker => "For a soft or distant voice: more presence, and the compressor is set strong so quiet speech comes up and stays even.",
        _ => "Your own values.",
    };

    /// <summary>1.7.3.27: the compressor a preset needs to do its job. Null means the preset leaves the compressor as it is.</summary>
    public static CompPreset? CompanionComp(EqPreset p) => p switch
    {
        EqPreset.NoisyRoom => CompPreset.Gentle,
        EqPreset.QuietTalker => CompPreset.Strong,
        _ => null,
    };

    /// <summary>The compressor values of a preset: threshold, ratio, attack, release, makeup.</summary>
    public static (double threshold, double ratio, double attack, double release, double makeup) CompValues(CompPreset p) => p switch
    {
        CompPreset.Gentle => (-18, 2, 15, 200, 2),
        CompPreset.Strong => (-28, 5, 5, 120, 7),
        _ => (-22, 3, 10, 150, 4), // Medium
    };

    /// <summary>The s-boost values of a preset: boost dB, band Hz, sensitivity dB, release ms.
    /// Normal is the 1.2.2 default. The others are starting points, not measured on a real voice.</summary>
    public static (double boost, int freq, double sens, double release) SBoostValues(SBoostPreset p) => p switch
    {
        SBoostPreset.Light => (3, 6000, -16, 40),
        SBoostPreset.Strong => (9, 6000, -19, 30),
        SBoostPreset.WeakMic => (8, 6000, -22, 40),   // catches a very quiet S, lets go a bit slower
        SBoostPreset.TinnyMic => (4, 5000, -17, 30),  // a thin, bright mic: lower band, small lift
        _ => (6, 6000, -18, 35), // Normal
    };

    public EnhanceParams WithSBoostPreset(SBoostPreset p)
    {
        if (p == SBoostPreset.Off || p == SBoostPreset.Custom) return this with { SBoost = p };
        var v = SBoostValues(p);
        return this with { SBoost = p, SBoostDb = v.boost, SBoostFreqHz = v.freq, SBoostSensDb = v.sens, SBoostReleaseMs = v.release };
    }

    public EnhanceParams WithEqPreset(EqPreset p)
    {
        if (p == EqPreset.Custom) return this with { Eq = p };
        var v = EqValues(p);
        // 1.7.3.27: the low cut is his own setting, so a preset leaves it exactly where he put it.
        return this with { Eq = p, BassDb = v.bass, LowMidDb = v.lowMid, PresenceDb = v.presence, TrebleDb = v.treble, PreampDb = v.preamp };
    }

    /// <summary>1.7.3.27: a preset as a whole sound: the equalizer, and the compressor when the preset needs one.</summary>
    public EnhanceParams WithSoundPreset(EqPreset p)
    {
        var e = WithEqPreset(p);
        return CompanionComp(p) is CompPreset c ? e.WithCompPreset(c) : e;
    }

    public EnhanceParams WithCompPreset(CompPreset p)
    {
        if (p == CompPreset.Off || p == CompPreset.Custom) return this with { Comp = p };
        var v = CompValues(p);
        return this with { Comp = p, ThresholdDb = v.threshold, Ratio = v.ratio, AttackMs = v.attack, ReleaseMs = v.release, MakeupDb = v.makeup };
    }

    /// <summary>Keeps every value in its allowed range.</summary>
    public EnhanceParams Clamped() => this with
    {
        LowCutHz = Math.Clamp(LowCutHz, 0, 300),
        BassDb = Math.Clamp(BassDb, -12, 12), LowMidDb = Math.Clamp(LowMidDb, -12, 12),
        PresenceDb = Math.Clamp(PresenceDb, -12, 12), TrebleDb = Math.Clamp(TrebleDb, -12, 12),
        PreampDb = Math.Clamp(PreampDb, -12, 12),
        ThresholdDb = Math.Clamp(ThresholdDb, -60, 0), Ratio = Math.Clamp(Ratio, 1, 20),
        AttackMs = Math.Clamp(AttackMs, 0.1, 200), ReleaseMs = Math.Clamp(ReleaseMs, 10, 2000),
        MakeupDb = Math.Clamp(MakeupDb, 0, 24),
        SBoostDb = Math.Clamp(SBoostDb, 0, 12), SBoostFreqHz = Math.Clamp(SBoostFreqHz, 3000, 10000),
        SBoostSensDb = Math.Clamp(SBoostSensDb, -22, -2), SBoostReleaseMs = Math.Clamp(Math.Round(SBoostReleaseMs), 5, 100),
    };

    public static string EqName(EqPreset p) => p switch
    {
        EqPreset.Natural => "Natural (equalizer off)",
        EqPreset.ClearVoice => "Clear voice (try this first)",
        EqPreset.Warm => "Warm, fuller voice",
        EqPreset.ReduceBoom => "Reduce boom and low rumble",
        EqPreset.LessHarsh => "Less harsh, softer highs",
        EqPreset.RadioVoice => "Radio voice",
        EqPreset.Voice => "Voice: clearer thin voice, EXPERIMENTAL (less 300 Hz, more highs, peaks held under -1 dB)",
        EqPreset.DeepVoice => "Deep voice (more weight, no low cut)",
        EqPreset.NoisyRoom => "Noisy room (words up, rumble down)",
        EqPreset.QuietTalker => "Quiet talker (soft voice brought up)",
        _ => "Custom (your own values)",
    };

    public static string CompName(CompPreset p) => p switch
    {
        CompPreset.Off => "Off",
        CompPreset.Gentle => "Gentle",
        CompPreset.Medium => "Medium (try this first)",
        CompPreset.Strong => "Strong",
        _ => "Custom (your own values)",
    };

    public static string SBoostName(SBoostPreset p) => p switch
    {
        SBoostPreset.Off => "Off",
        SBoostPreset.Light => "Light",
        SBoostPreset.Normal => "Normal (try this first)",
        SBoostPreset.Strong => "Strong",
        SBoostPreset.WeakMic => "Weak mic, quiet S",
        SBoostPreset.TinnyMic => "Tinny, thin mic",
        _ => "Custom (your own values)",
    };
}

/// <summary>
/// 1.7.3.27: one of his own presets. A name and the whole equalizer, compressor and S-boost setting, saved with the
/// settings file, so it is in the list again after an update. Stored flat, not as an EnhanceParams, so an older
/// settings file still reads and a newer one does not break on a field it does not know.
/// </summary>
public sealed class SavedPreset
{
    public string Name { get; set; } = "";
    public EqPreset Eq { get; set; } = EqPreset.Custom;
    public int LowCutHz { get; set; }
    public double BassDb { get; set; }
    public double LowMidDb { get; set; }
    public double PresenceDb { get; set; }
    public double TrebleDb { get; set; }
    public double PreampDb { get; set; }
    public CompPreset Comp { get; set; } = CompPreset.Off;
    public double CompThresholdDb { get; set; } = -22;
    public double CompRatio { get; set; } = 3;
    public double CompAttackMs { get; set; } = 10;
    public double CompReleaseMs { get; set; } = 150;
    public double CompMakeupDb { get; set; } = 4;
    public SBoostPreset SBoost { get; set; } = SBoostPreset.Off;
    public double SBoostDb { get; set; } = 6;
    public int SBoostFreqHz { get; set; } = 6000;
    public double SBoostSensDb { get; set; } = -18;
    public double SBoostReleaseMs { get; set; } = 35;

    /// <summary>The values as the rest of the app passes them around.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public EnhanceParams Values
    {
        get => new EnhanceParams(Eq, LowCutHz, BassDb, LowMidDb, PresenceDb, TrebleDb, PreampDb,
            Comp, CompThresholdDb, CompRatio, CompAttackMs, CompReleaseMs, CompMakeupDb,
            SBoost, SBoostDb, SBoostFreqHz, SBoostSensDb, SBoostReleaseMs).Clamped();
        set
        {
            var e = value.Clamped();
            Eq = e.Eq; LowCutHz = e.LowCutHz; BassDb = e.BassDb; LowMidDb = e.LowMidDb;
            PresenceDb = e.PresenceDb; TrebleDb = e.TrebleDb; PreampDb = e.PreampDb;
            Comp = e.Comp; CompThresholdDb = e.ThresholdDb; CompRatio = e.Ratio; CompAttackMs = e.AttackMs;
            CompReleaseMs = e.ReleaseMs; CompMakeupDb = e.MakeupDb;
            SBoost = e.SBoost; SBoostDb = e.SBoostDb; SBoostFreqHz = e.SBoostFreqHz;
            SBoostSensDb = e.SBoostSensDb; SBoostReleaseMs = e.SBoostReleaseMs;
        }
    }

    /// <summary>The longest name the list takes, so a name always fits in the window and in the settings file.</summary>
    public const int MaxNameLength = 40;

    /// <summary>A name with the spaces tidied and the length held to MaxNameLength. Empty stays empty.</summary>
    public static string CleanName(string? name)
    {
        var s = (name ?? "").Trim();
        while (s.Contains("  ")) s = s.Replace("  ", " ");
        return s.Length > MaxNameLength ? s[..MaxNameLength].TrimEnd() : s;
    }
}

/// <summary>
/// The s-boost: lifts only the "s" band, and only while an "s" is heard. The same math as plugin/mm_sibilance.h
/// (double precision, one channel), so the Test and the Virtual cable sound like Equalizer APO.
/// </summary>
public sealed class Sibilance
{
    struct Biq { public double b0, b1, b2, a1, a2, z1, z2; }
    const double EnvMs = 4.0, AttackMs = 2.0, GlideMs = 20.0, GateDb = -52.0, LowHz = 2000.0;

    Biq detBp, detLp, boostBp;
    double eH, eL, ind, g, gWant, cEnv, cAtt, cRel, cGlide, rate;
    bool has;
    int freq; double sens;
    double _detGain = 1.0;
    public double LastDb { get; private set; }

    static double Coef(double ms, double rate) => 1.0 - Math.Exp(-1.0 / (Math.Max(ms, 0.01) * 0.001 * rate));

    static Biq BandPass(double fc, double q, double rate)
    {
        if (fc > rate * 0.45) fc = rate * 0.45;
        double w0 = 2.0 * Math.PI * fc / rate, cw = Math.Cos(w0), sw = Math.Sin(w0), alpha = sw / (2.0 * q), a0 = 1.0 + alpha;
        return new Biq { b0 = alpha / a0, b1 = 0, b2 = -alpha / a0, a1 = -2.0 * cw / a0, a2 = (1.0 - alpha) / a0 };
    }

    static Biq LowPass(double fc, double rate)
    {
        if (fc > rate * 0.45) fc = rate * 0.45;
        double w0 = 2.0 * Math.PI * fc / rate, cw = Math.Cos(w0), sw = Math.Sin(w0), alpha = sw / (2.0 * 0.7071), a0 = 1.0 + alpha;
        double b0 = (1.0 - cw) / 2.0 / a0;
        return new Biq { b0 = b0, b1 = (1.0 - cw) / a0, b2 = b0, a1 = -2.0 * cw / a0, a2 = (1.0 - alpha) / a0 };
    }

    static double Run(ref Biq f, double x)
    {
        double y = f.b0 * x + f.z1;
        f.z1 = f.b1 * x - f.a1 * y + f.z2;
        f.z2 = f.b2 * x - f.a2 * y;
        return y;
    }

    /// <summary>detGain is the linear gain in front of this stage (the equalizer's preamp), divided out of the detector
    /// only, so the preamp cannot turn the hiss gate on. The boost itself runs on the real signal.</summary>
    public void Configure(bool on, double boostDb, int freqHz, double sensDb, double releaseMs, double sampleRate, double detGain = 1.0)
    {
        if (!(detGain > 0)) detGain = 1.0;
        detGain = Math.Clamp(detGain, 0.01, 100.0);
        _detGain = detGain;
        if (sampleRate <= 1000.0) sampleRate = 48000.0;
        boostDb = Math.Clamp(boostDb, 0, 12);
        freqHz = Math.Clamp(freqHz, 3000, 10000);
        sensDb = Math.Clamp(sensDb, -22, -2);
        releaseMs = Math.Clamp(releaseMs, 5, 100);
        if (!has || rate != sampleRate || freq != freqHz)
        {
            detBp = BandPass(freqHz, 0.8, sampleRate);
            detLp = LowPass(LowHz, sampleRate);
            boostBp = BandPass(freqHz, 1.0, sampleRate);
            eH = 0; eL = 0; ind = 0;
        }
        cEnv = Coef(EnvMs, sampleRate); cAtt = Coef(AttackMs, sampleRate); cRel = Coef(releaseMs, sampleRate); cGlide = Coef(GlideMs, sampleRate);
        gWant = on ? Math.Pow(10.0, boostDb / 20.0) - 1.0 : 0.0;
        sens = sensDb; freq = freqHz; rate = sampleRate; has = true;
    }

    public float Process(float x)
    {
        double xd = x * _detGain;   // the detector hears the sound as it was before the preamp
        double h = Run(ref detBp, xd), l = Run(ref detLp, xd);
        eH += cEnv * (h * h - eH);
        eL += cEnv * (l * l - eL);
        if (eH < 1e-25) eH = 0; if (eL < 1e-25) eL = 0;
        double rdb = 10.0 * Math.Log10((eH + 1e-12) / (eL + 1e-12));
        double gate = Math.Pow(10.0, GateDb / 20.0);
        double target = Math.Sqrt(eH) > gate ? Math.Clamp((rdb - (sens - 3.0)) / 6.0, 0.0, 1.0) : 0.0;
        ind += (target > ind ? cAtt : cRel) * (target - ind);
        if (Math.Abs(ind) < 1e-12) ind = 0;
        double ss = ind * ind * (3.0 - 2.0 * ind);
        g += cGlide * (gWant - g);
        if (Math.Abs(g) < 1e-12) g = 0;
        float y = (float)(x + g * ss * Run(ref boostBp, x));
        LastDb = 20.0 * Math.Log10(1.0 + g * ss);
        return y;
    }
}

/// <summary>One biquad filter (Robert Bristow-Johnson's cookbook, the same kind Equalizer APO uses). Double precision.</summary>
public sealed class Biquad
{
    double b0 = 1, b1, b2, a1, a2, z1, z2;

    public static Biquad HighPass(double fc, double q, double rate) => Make(0, fc, 0, q, rate);
    public static Biquad LowShelf(double fc, double gainDb, double q, double rate) => Make(1, fc, gainDb, q, rate);
    public static Biquad Peak(double fc, double gainDb, double q, double rate) => Make(2, fc, gainDb, q, rate);
    public static Biquad HighShelf(double fc, double gainDb, double q, double rate) => Make(3, fc, gainDb, q, rate);

    static Biquad Make(int kind, double fc, double gainDb, double q, double rate)
    {
        fc = Math.Min(fc, rate * 0.45);
        double w0 = 2 * Math.PI * fc / rate, cw = Math.Cos(w0), sw = Math.Sin(w0);
        double alpha = sw / (2 * q), A = Math.Pow(10, gainDb / 40);
        double b0, b1, b2, a0, a1, a2;
        switch (kind)
        {
            case 0: // high-pass
                b0 = (1 + cw) / 2; b1 = -(1 + cw); b2 = (1 + cw) / 2; a0 = 1 + alpha; a1 = -2 * cw; a2 = 1 - alpha; break;
            case 1: // low shelf
                {
                    double s = 2 * Math.Sqrt(A) * alpha;
                    b0 = A * ((A + 1) - (A - 1) * cw + s); b1 = 2 * A * ((A - 1) - (A + 1) * cw); b2 = A * ((A + 1) - (A - 1) * cw - s);
                    a0 = (A + 1) + (A - 1) * cw + s; a1 = -2 * ((A - 1) + (A + 1) * cw); a2 = (A + 1) + (A - 1) * cw - s; break;
                }
            case 2: // peak
                b0 = 1 + alpha * A; b1 = -2 * cw; b2 = 1 - alpha * A; a0 = 1 + alpha / A; a1 = -2 * cw; a2 = 1 - alpha / A; break;
            default: // high shelf
                {
                    double s = 2 * Math.Sqrt(A) * alpha;
                    b0 = A * ((A + 1) + (A - 1) * cw + s); b1 = -2 * A * ((A - 1) + (A + 1) * cw); b2 = A * ((A + 1) + (A - 1) * cw - s);
                    a0 = (A + 1) - (A - 1) * cw + s; a1 = 2 * ((A - 1) - (A + 1) * cw); a2 = (A + 1) - (A - 1) * cw - s; break;
                }
        }
        return new Biquad { b0 = b0 / a0, b1 = b1 / a0, b2 = b2 / a0, a1 = a1 / a0, a2 = a2 / a0 };
    }

    /// <summary>Takes over another filter's memory, for a smooth change of settings.</summary>
    public void CopyStateFrom(Biquad o) { z1 = o.z1; z2 = o.z2; }

    public double Process(double x)
    {
        double y = b0 * x + z1;
        z1 = b1 * x - a1 * y + z2;
        z2 = b2 * x - a2 * y;
        return y;
    }

    /// <summary>The gain of this filter at one frequency, in dB. For tests.</summary>
    public double ResponseDb(double f, double rate)
    {
        var w = 2 * Math.PI * f / rate;
        var z1c = System.Numerics.Complex.FromPolarCoordinates(1, -w);
        var z2c = z1c * z1c;
        var h = (b0 + b1 * z1c + b2 * z2c) / (1 + a1 * z1c + a2 * z2c);
        return 20 * Math.Log10(h.Magnitude);
    }
}

/// <summary>
/// Compressor, output gain and safety limiter. The same math as plugin/mm_dynamics.h, which Equalizer APO runs,
/// in single precision so both give the same samples. 1.1.1: loudness over 10 ms (not every sample), smooth gain,
/// a 1.5 ms lookahead limiter instead of clipping, and no makeup gain in pauses. The sound comes out 1.5 ms later.
/// </summary>
public sealed class Dynamics
{
    const float KneeDb = 6f, Ceiling = 0.891251f, RmsMs = 10f, LookaheadMs = 1.5f, LimitReleaseMs = 120f;
    const float MinAttackMs = 3f, MinReleaseMs = 40f, GuardDb = 30f, GuardWidthDb = 10f;
    const int MaxLookahead = 1024;

    bool compOn, limitOn;
    float threshold, ratio, makeup, cRms, aAtt, aRel, aLim, outLin;
    int la, win, pos;
    float ms, gainDb, hold = 1f;
    float[] buf = new float[MaxLookahead];
    float[] hist = new float[MaxLookahead];
    double sum;
    readonly float[] dqVal = new float[MaxLookahead];
    readonly int[] dqAge = new int[MaxLookahead];
    int dqHead, dqCount, age;

    public float ReductionDb { get; private set; }
    public float LimiterDb { get; private set; }
    /// <summary>How many samples later the sound comes out.</summary>
    public int Latency => la;

    static float DbToLin(float db) => MathF.Exp(db * 0.115129255f);
    static float Coef(float ms, float rate) => MathF.Exp(-1f / (Math.Max(ms, 0.01f) * 0.001f * rate));

    public void Reset()
    {
        pos = 0; ms = 0; gainDb = 0; hold = 1; ReductionDb = 0; LimiterDb = 0;
        dqHead = 0; dqCount = 0; age = 0;
        sum = win > 0 ? win : 1;
        Array.Fill(hist, 1f); Array.Fill(dqVal, 1f); Array.Clear(dqAge); Array.Clear(buf);
    }

    public void Configure(bool comp, float thresholdDb, float ratio, float attackMs, float releaseMs, float makeupDb, float outputDb, float rate, bool limit = true)
    {
        compOn = comp; limitOn = limit; threshold = thresholdDb; this.ratio = Math.Max(1f, ratio); makeup = makeupDb;
        attackMs = Math.Max(attackMs, MinAttackMs); releaseMs = Math.Max(releaseMs, MinReleaseMs);
        if (rate <= 1000f) rate = 48000f;
        cRms = 1f - MathF.Exp(-1f / (RmsMs * 0.001f * rate));
        aAtt = Coef(attackMs, rate); aRel = Coef(releaseMs, rate); aLim = Coef(LimitReleaseMs, rate);
        outLin = DbToLin(outputDb);
        int l = (int)(rate * LookaheadMs * 0.001f + 0.5f);
        l = Math.Clamp(l, 1, MaxLookahead - 1);
        if (l != la) { la = l; win = l + 1; Reset(); }
    }

    public static float GainComputer(float xDb, float t, float r)
    {
        float over = xDb - t, y;
        if (2 * over < -KneeDb) y = xDb;
        else if (2 * over > KneeDb) y = t + over / r;
        else { float k = over + KneeDb * 0.5f; y = xDb + (1f / r - 1f) * k * k / (2f * KneeDb); }
        return y - xDb;
    }

    static float MakeupAt(float xDb, float t, float makeupDb)
    {
        float f = (xDb - (t - GuardDb)) / GuardWidthDb;
        if (f < 0f) f = 0f;
        if (f > 1f) f = 1f;
        return makeupDb * f;
    }

    /// <summary>One mono sample in, the sample from 1.5 ms ago out.</summary>
    public float Process(float x)
    {
        float sq = x * x;
        ms += cRms * (sq - ms);
        if (ms < 1e-20f) ms = 0f;
        if (compOn)
        {
            float xDb = 4.34294482f * MathF.Log(ms + 1e-12f) + 3.0103f;
            float gr = GainComputer(xDb, threshold, ratio);
            float target = gr + MakeupAt(xDb, threshold, makeup);
            float a = target < gainDb ? aAtt : aRel;
            gainDb = target + (gainDb - target) * a;
            if (MathF.Abs(gainDb - target) < 1e-6f) gainDb = target;
            ReductionDb = -gr;
        }
        else
        {
            gainDb *= aRel;
            if (MathF.Abs(gainDb) < 1e-4f) gainDb = 0f;
            ReductionDb = 0f;
        }
        float g = DbToLin(gainDb) * outLin;
        float v = x * g, peak = MathF.Abs(v);
        buf[pos] = v;
        float r = limitOn && peak > Ceiling ? Ceiling / peak : 1f;

        int idx;
        age++;
        if (age > 1000000000)
        {
            for (int k = 0; k < dqCount; k++) { idx = (dqHead + k) % MaxLookahead; dqAge[idx] -= 999000000; }
            age -= 999000000;
        }
        while (dqCount > 0)
        {
            idx = (dqHead + dqCount - 1) % MaxLookahead;
            if (dqVal[idx] >= r) dqCount--; else break;
        }
        idx = (dqHead + dqCount) % MaxLookahead;
        dqVal[idx] = r; dqAge[idx] = age; dqCount++;
        while (dqAge[dqHead] <= age - win) { dqHead = (dqHead + 1) % MaxLookahead; dqCount--; }
        float t = dqVal[dqHead];
        if (t < hold) hold = t;
        else hold = t + (hold - t) * aLim;
        sum += (double)hold - hist[pos];
        hist[pos] = hold;
        if (pos == 0) { double s2 = 0; for (int k = 0; k < win; k++) s2 += hist[k]; sum = s2; }
        float gl = (float)(sum / win);
        if (gl > 1f) gl = 1f;
        LimiterDb = gl < 0.999f ? -8.68588964f * MathF.Log(gl) : 0f;

        idx = pos + 1; if (idx >= win) idx = 0;
        float o = buf[idx] * gl;
        pos = idx;
        return o;
    }
}

/// <summary>The equalizer: the same filters and the same 30 ms fade between settings as plugin/mm_eq.h. Double precision.</summary>
public sealed class Equalizer
{
    const double FadeMs = 30;
    Biquad[] cur = Array.Empty<Biquad>(), old = Array.Empty<Biquad>();
    double pre = 1, oldPre = 1;
    int fade, fadeLen;

    public static (Biquad[] filters, double pre) Design(EnhanceParams e, int rate)
    {
        if (!e.EqOn) return (Array.Empty<Biquad>(), 1);
        var list = new List<Biquad>();
        if (e.LowCutHz > 0) list.Add(Biquad.HighPass(e.LowCutHz, EnhanceParams.ShelfQ, rate));
        list.Add(Biquad.LowShelf(EnhanceParams.BassHz, e.BassDb, EnhanceParams.ShelfQ, rate));
        list.Add(Biquad.Peak(EnhanceParams.LowMidHz, e.LowMidDb, EnhanceParams.PeakQ, rate));
        list.Add(Biquad.Peak(EnhanceParams.PresenceHz, e.PresenceDb, EnhanceParams.PeakQ, rate));
        list.Add(Biquad.HighShelf(EnhanceParams.TrebleHz, e.TrebleDb, EnhanceParams.ShelfQ, rate));
        return (list.ToArray(), Math.Pow(10, e.PreampDb / 20));
    }

    bool hasHp;

    /// <summary>New settings. smooth = false starts clean; true fades from the old filters over 30 ms.</summary>
    public void Set(EnhanceParams e, int rate, bool smooth)
    {
        var (f, p) = Design(e, rate);
        bool hp = e.EqOn && e.LowCutHz > 0;
        if (smooth)
        {
            // The old filters keep running and fade out; the new ones start from their state when they line up (as in mm_eq.h).
            if (f.Length == cur.Length && hp == hasHp)
                for (int k = 0; k < f.Length; k++) f[k].CopyStateFrom(cur[k]);
            old = cur; oldPre = pre;
            fadeLen = Math.Max(1, (int)(rate * FadeMs * 0.001)); fade = fadeLen;
        }
        else fade = 0;
        cur = f; pre = p; hasHp = hp;
    }

    static double Run(Biquad[] fs, double p, double x)
    {
        double v = x * p;
        foreach (var f in fs) v = f.Process(v);
        return v;
    }

    /// <summary>The preamp the equalizer is applying now, linear. The s-boost divides it out of its detector.</summary>
    public double Pre => pre;

    public double Process(double x)
    {
        if (fade > 0)
        {
            double f = 1.0 - (double)fade / fadeLen;
            double yn = Run(cur, pre, x), yo = Run(old, oldPre, x);
            fade--;
            return yo + (yn - yo) * f;
        }
        return Run(cur, pre, x);
    }
}

/// <summary>Equalizer then compressor and limiter, on the mono sound. Not thread safe: one per audio stream.
/// The same chain as plugin/mm_chain.h: equalizer, s-boost, compressor and limiter. When all of them are off, the sound only passes
/// through the 1.5 ms delay, untouched, so turning them on later does not jump.</summary>
public sealed class Enhancer
{
    readonly Equalizer eq = new();
    readonly Sibilance sib = new();
    readonly Dynamics dyn = new();
    EnhanceParams p = EnhanceParams.Off;
    bool first = true;
    int lastRate;

    public EnhanceParams Params => p;
    public float ReductionDb => dyn.ReductionDb;
    public int Latency => dyn.Latency;

    /// <param name="volume">1.7.3.41: the app's own volume, linear, divided out of the S-boost detector with the preamp.
    /// The filter does the same (plugin/mm_chain.h): the volume is applied after the equalizer, so without this a 400
    /// percent volume lifted a -60 dBFS hiss to -48 dBFS at the detector, above its -52 dBFS gate, and the boost
    /// switched on for room noise.</param>
    public void Configure(EnhanceParams e, int rate, float volume = 1f)
    {
        e = e.Clamped();
        bool fresh = first || rate != lastRate;
        bool eqChanged = fresh || e.EqOn != p.EqOn || e.LowCutHz != p.LowCutHz || e.BassDb != p.BassDb || e.LowMidDb != p.LowMidDb
            || e.PresenceDb != p.PresenceDb || e.TrebleDb != p.TrebleDb || e.PreampDb != p.PreampDb;
        if (eqChanged) eq.Set(e, rate, !fresh);
        double vol = volume > 0f ? volume : 1.0;
        sib.Configure(e.SBoostOn, e.SBoostDb, e.SBoostFreqHz, e.SBoostSensDb, e.SBoostReleaseMs, rate, 1.0 / (eq.Pre * vol));
        // 1.7.3.32: the S-boost belongs in the limiter rule, as it does in the filter (plugin/mm_chain.h): a 12 dB boost
        // on the s band took the sound to 3.18 with everything else off. AnyEffect is AnyOn plus the S-boost.
        dyn.Configure(e.CompOn, (float)e.ThresholdDb, (float)e.Ratio, (float)e.AttackMs, (float)e.ReleaseMs, (float)e.MakeupDb, 0f, rate, e.AnyEffect);
        if (fresh) dyn.Reset();
        first = false; lastRate = rate;
        p = e;
    }

    public float SBoostNowDb => (float)sib.LastDb;

    public float Process(float x) => dyn.Process(sib.Process((float)eq.Process(x)));

    /// <summary>Runs a stereo buffer whose two sides are the same mono sound, as the Test makes it.
    /// The 1.5 ms delay is taken out, so the result lines up with the input.</summary>
    public static float[] Render(float[] monoStereo, EnhanceParams e, int rate)
    {
        var en = new Enhancer();
        en.Configure(e, rate);
        int frames = monoStereo.Length / 2, la = en.Latency;
        var o = new float[monoStereo.Length];
        for (int i = 0; i < frames + la; i++)
        {
            float y = en.Process(i < frames ? monoStereo[2 * i] : 0f);
            int j = i - la;
            if (j >= 0) o[2 * j] = o[2 * j + 1] = y;
        }
        return o;
    }
}
