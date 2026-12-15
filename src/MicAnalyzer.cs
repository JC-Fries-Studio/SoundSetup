namespace SoundSetup;

/// <summary>What the Test decided.</summary>
public enum BestKind
{
    NoSound,
    AlreadyMono,
    LeftOnly,
    RightOnly,
    AlignedMix,
}

public sealed class Analysis
{
    public int Channels, SampleRate;
    public double LeftDb, RightDb;               // loud (speech) level of each channel, dBFS
    public double LeftNoiseDb, RightNoiseDb;     // quiet (background) level of each channel, dBFS
    public double LeftSnr => LeftDb - LeftNoiseDb;
    public double RightSnr => RightDb - RightNoiseDb;
    public double SpeechSeconds;
    public double Correlation;                   // at zero delay
    public double AlignedCorrelation;            // at the best delay (negative = out of phase)
    public int LagSamples;                       // right is later than left by this many samples (negative: earlier)
    public double DelayUs => SampleRate > 0 ? LagSamples * 1_000_000.0 / SampleRate : 0;
    public double PlainMixWorstDb, PlainMixAvgDb;     // how much Mix both loses against a clean sum, worst band and average 1-8 kHz
    public double AlignedMixWorstDb, AlignedMixAvgDb;
    public BestKind Kind;
    public BestParams Best = BestParams.Untested;
    public bool PlainMixMuddy => PlainMixWorstDb < -3 || PlainMixAvgDb < -1;
}

/// <summary>
/// Pure analysis of a stereo recording: level and background noise of each side, how similar the sides are,
/// how far apart in time they are, and how much each way of mixing loses to cancelling frequencies.
/// Then it picks the clearest mono.
/// </summary>
public static class MicAnalyzer
{
    const double FrameSec = 0.02;

    public static Analysis Analyze(float[] stereo, int rate, int channels = 2)
    {
        var a = new Analysis { Channels = channels, SampleRate = rate };
        int frames = stereo.Length / 2;
        int skip = Math.Min(frames, rate * 3 / 10); // the first 0.3 s may have the click of the mic opening
        int n = frames - skip;
        var L = new double[Math.Max(0, n)];
        var R = new double[Math.Max(0, n)];
        double ml = 0, mr = 0;
        for (int i = 0; i < n; i++) { L[i] = stereo[(skip + i) * 2]; R[i] = stereo[(skip + i) * 2 + 1]; ml += L[i]; mr += R[i]; }
        if (n > 0) { ml /= n; mr /= n; }
        for (int i = 0; i < n; i++) { L[i] -= ml; R[i] -= mr; }

        int fl = Math.Max(1, (int)(rate * FrameSec));
        int nf = n / fl;
        if (nf < 5)
        {
            a.Kind = BestKind.NoSound; a.LeftDb = a.RightDb = a.LeftNoiseDb = a.RightNoiseDb = -120;
            return a;
        }
        var rl = new double[nf]; var rr = new double[nf];
        for (int f = 0; f < nf; f++)
        {
            double sl = 0, sr = 0;
            for (int i = f * fl; i < (f + 1) * fl; i++) { sl += L[i] * L[i]; sr += R[i] * R[i]; }
            rl[f] = Math.Sqrt(sl / fl); rr[f] = Math.Sqrt(sr / fl);
        }
        double noiseL = Percentile(rl, 0.10), noiseR = Percentile(rr, 0.10);
        double loudL = Percentile(rl, 0.95), loudR = Percentile(rr, 0.95);
        a.LeftDb = Db(loudL); a.RightDb = Db(loudR);
        a.LeftNoiseDb = Db(noiseL); a.RightNoiseDb = Db(noiseR);

        // Frames where someone is talking: clearly above the background on the louder side.
        var active = new List<int>();
        for (int f = 0; f < nf; f++)
        {
            bool l = rl[f] > Math.Max(noiseL * 3.0, 1e-4);
            bool r = rr[f] > Math.Max(noiseR * 3.0, 1e-4);
            if (l || r) active.Add(f);
        }
        a.SpeechSeconds = active.Count * FrameSec;
        if (Math.Max(a.LeftDb, a.RightDb) < -60) { a.Kind = BestKind.NoSound; return a; }
        if (active.Count < 10) for (int f = 0; f < nf; f++) if (!active.Contains(f)) active.Add(f); // too little talking: use everything

        // Similarity at zero delay and at the best delay (up to 1.5 ms, more than any laptop mic array needs).
        int maxLag = Math.Max(1, (int)(rate * 0.0015));
        double el = 0, er = 0;
        foreach (int f in active) for (int i = f * fl; i < (f + 1) * fl; i++) { el += L[i] * L[i]; er += R[i] * R[i]; }
        double norm = Math.Sqrt(el * er);
        double bestC = 0; int bestLag = 0; double c0 = 0;
        for (int k = -maxLag; k <= maxLag; k++)
        {
            double s = 0;
            foreach (int f in active)
            {
                int i0 = f * fl, i1 = (f + 1) * fl;
                for (int i = i0; i < i1; i++)
                {
                    int j = i + k;
                    if ((uint)j < (uint)n) s += L[i] * R[j];
                }
            }
            double c = norm > 0 ? s / norm : 0;
            if (k == 0) c0 = c;
            if (Math.Abs(c) > Math.Abs(bestC) + 1e-9) { bestC = c; bestLag = k; }
        }
        a.Correlation = c0; a.AlignedCorrelation = bestC; a.LagSamples = bestLag;

        // Level match for the mix: bring the weaker side up to the stronger one, at most twice as loud.
        double gl = 1, gr = 1;
        if (loudL > 0 && loudR > 0)
        {
            if (loudL > loudR) gr = Math.Min(2.0, loudL / loudR); else gl = Math.Min(2.0, loudR / loudL);
        }
        double sign = bestC < 0 ? -1 : 1;
        int dlS = bestLag > 0 ? bestLag : 0, drS = bestLag < 0 ? -bestLag : 0;

        (a.PlainMixWorstDb, a.PlainMixAvgDb) = MixLoss(L, R, active, fl, rate, 0.5, 0.5, 0, 0);
        (a.AlignedMixWorstDb, a.AlignedMixAvgDb) = MixLoss(L, R, active, fl, rate, 0.5 * gl, 0.5 * gr * sign, dlS, drS);

        // ----- decision -----
        bool leftBetter = a.LeftSnr > a.RightSnr + 0.5 || (Math.Abs(a.LeftSnr - a.RightSnr) <= 0.5 && a.LeftDb >= a.RightDb);
        BestParams single = leftBetter ? new(1, 0, 0, 0, true) : new(0, 1, 0, 0, true);
        BestKind singleKind = leftBetter ? BestKind.LeftOnly : BestKind.RightOnly;

        if (c0 > 0.98 && Math.Abs(a.LeftDb - a.RightDb) < 1)
        {
            a.Kind = BestKind.AlreadyMono; a.Best = single; return a;
        }
        bool lopsided = Math.Abs(a.LeftDb - a.RightDb) > 6 || Math.Abs(a.LeftSnr - a.RightSnr) > 6;
        bool tooDifferent = Math.Abs(bestC) < 0.5;
        bool alignedClean = a.AlignedMixWorstDb >= -2.0 && a.AlignedMixAvgDb >= -0.75;
        if (!lopsided && !tooDifferent && alignedClean)
        {
            int usL = (int)Math.Round(dlS * 1_000_000.0 / rate), usR = (int)Math.Round(drS * 1_000_000.0 / rate);
            a.Kind = BestKind.AlignedMix;
            a.Best = new BestParams(Math.Round(0.5 * gl, 3), Math.Round(0.5 * gr * sign, 3), usL, usR, true);
        }
        else
        {
            a.Kind = singleKind; a.Best = single;
        }
        return a;
    }

    /// <summary>
    /// How much quieter each band of the mix is than a clean sum of the two sides would be.
    /// 0 dB means nothing cancels. Big negative numbers in some bands are the hollow, muddy sound.
    /// Returns the worst third-octave band from 300 Hz to 8 kHz and the average from 1 to 8 kHz.
    /// </summary>
    public static (double worst, double avg) MixLoss(double[] L, double[] R, List<int> active, int fl, int rate,
        double wl, double wr, int dl, int dr)
    {
        const int N = 1024;
        int n = L.Length;
        var eL = new double[N / 2]; var eR = new double[N / 2]; var eM = new double[N / 2];
        var re = new double[N]; var im = new double[N];
        var win = new double[N];
        for (int i = 0; i < N; i++) win[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (N - 1));
        int blocks = 0;
        // Blocks start at active frames; consecutive starts at least N/2 apart.
        int lastStart = -N;
        int maxD = Math.Max(dl, dr);
        foreach (int f in active)
        {
            int s = f * fl;
            if (s - lastStart < N / 2 || s < maxD || s + N > n) continue;
            lastStart = s; blocks++;
            Spectrum(i => L[s + i - dl], win, re, im, eL, N, 1);
            Spectrum(i => R[s + i - dr], win, re, im, eR, N, 1);
            Spectrum(i => wl * L[s + i - dl] + wr * R[s + i - dr], win, re, im, eM, N, 1);
            if (blocks >= 200) break;
        }
        if (blocks == 0) return (0, 0);
        double worst = 0, sum = 0; int cnt = 0;
        double fc = 315;
        double top = Math.Min(8000, rate * 0.45);
        while (fc <= top)
        {
            double lo = fc / Math.Pow(2, 1.0 / 6), hi = fc * Math.Pow(2, 1.0 / 6);
            int b0 = Math.Max(1, (int)(lo * N / rate)), b1 = Math.Min(N / 2 - 1, (int)Math.Ceiling(hi * N / rate));
            double sl = 0, sr = 0, sm = 0;
            for (int b = b0; b <= b1; b++) { sl += eL[b]; sr += eR[b]; sm += eM[b]; }
            double reference = Math.Pow(Math.Abs(wl) * Math.Sqrt(sl) + Math.Abs(wr) * Math.Sqrt(sr), 2);
            if (reference > 1e-20)
            {
                double d = 10 * Math.Log10(Math.Max(sm, 1e-30) / reference);
                worst = Math.Min(worst, d);
                if (fc >= 1000) { sum += d; cnt++; }
            }
            fc *= Math.Pow(2, 1.0 / 3);
        }
        return (Math.Round(worst, 2), cnt > 0 ? Math.Round(sum / cnt, 2) : 0);
    }

    static void Spectrum(Func<int, double> x, double[] win, double[] re, double[] im, double[] acc, int N, int _)
    {
        for (int i = 0; i < N; i++) { re[i] = x(i) * win[i]; im[i] = 0; }
        Fft(re, im);
        for (int b = 0; b < N / 2; b++) acc[b] += re[b] * re[b] + im[b] * im[b];
    }

    /// <summary>In-place radix-2 FFT. Length must be a power of two.</summary>
    public static void Fft(double[] re, double[] im)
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
            double ang = -2 * Math.PI / len;
            double wr = Math.Cos(ang), wi = Math.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                double cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int p = i + k, q = i + k + len / 2;
                    double tr = re[q] * cr - im[q] * ci, ti = re[q] * ci + im[q] * cr;
                    re[q] = re[p] - tr; im[q] = im[p] - ti;
                    re[p] += tr; im[p] += ti;
                    double nr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = nr;
                }
            }
        }
    }

    static double Percentile(double[] v, double p)
    {
        var s = (double[])v.Clone();
        Array.Sort(s);
        return s[Math.Clamp((int)(p * (s.Length - 1)), 0, s.Length - 1)];
    }

    public static double Db(double rms) => rms <= 1e-9 ? -120 : 20 * Math.Log10(rms);

    /// <summary>Plain words for the Status box: what was measured and which mode sounds clearest.</summary>
    public static string Explain(Analysis a)
    {
        string measured = $"Measured: left {a.LeftDb:0} dB with background {a.LeftNoiseDb:0} dB, right {a.RightDb:0} dB with background {a.RightNoiseDb:0} dB, " +
            $"similarity {a.Correlation:0.00}, time difference {Math.Abs(a.DelayUs):0} microseconds, sample rate {a.SampleRate} Hz.";
        if (a.Channels < 2)
            return "This microphone already sends only one channel, so it is already mono and nothing is lost. " + measured;
        string why = a.PlainMixMuddy
            ? $" Mix both channels loses up to {Math.Abs(a.PlainMixWorstDb):0} dB in some sounds on this microphone, because the two sides reach the mic at slightly different times and partly cancel. That is the muddy sound."
            : "";
        return a.Kind switch
        {
            BestKind.NoSound => "Almost no sound was recorded. Check that the microphone is not muted, and speak during the whole test. " + measured,
            BestKind.AlreadyMono => "Both channels are already the same, so other apps already hear you in mono. " + measured,
            BestKind.LeftOnly => "Clearest: the left channel alone. It is your real microphone, untouched, so it is exactly as clear." + why + " " + measured,
            BestKind.RightOnly => "Clearest: the right channel alone. It is your real microphone, untouched, so it is exactly as clear." + why + " " + measured,
            _ => "Clearest: both channels lined up in time, then added. Nothing cancels, and the background noise is a little lower than one channel alone." + why + " " + measured,
        };
    }
}
