using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace SoundSetup;

public static class AudioDevices
{
    // Every method here runs on AudioThread only. MMDevice objects never leave this class:
    // the window gets AudioDevice records (ID and name), and each user re-opens the device by ID on the audio thread.

    public sealed record DeviceLists(List<AudioDevice> Mics, List<AudioDevice> Outputs, string? DefaultMicId);

    /// <summary>Lists microphones and outputs as plain data. Call through AudioThread.</summary>
    public static DeviceLists List()
    {
        AudioThread.EnsureOn();
        using var en = new MMDeviceEnumerator();
        var mics = Describe(en, DataFlow.Capture);
        var outs = Describe(en, DataFlow.Render);
        string? def = null;
        try
        {
            using var d = en.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
            def = d.ID;
        }
        catch { }
        return new DeviceLists(mics, outs, def);
    }

    static List<AudioDevice> Describe(MMDeviceEnumerator en, DataFlow flow)
    {
        AudioThread.EnsureOn();
        var list = new List<AudioDevice>();
        foreach (var d in en.EnumerateAudioEndPoints(flow, DeviceState.Active))
        {
            try { list.Add(new AudioDevice(d.ID, d.FriendlyName)); }
            catch { }
            finally { d.Dispose(); }
        }
        return list;
    }

    /// <summary>The microphone's own format as Windows reports it, for error messages.</summary>
    public static string DescribeFormat(MMDevice d)
    {
        try
        {
            var f = d.AudioClient.MixFormat;
            string enc = f.Encoding == WaveFormatEncoding.Extensible && f is WaveFormatExtensible fx ? fx.SubFormat == NAudio.Dmo.AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT ? "float" : "PCM" : f.Encoding.ToString();
            return $"{f.SampleRate} Hz, {f.BitsPerSample}-bit {enc}, {f.Channels} channel(s)";
        }
        catch (Exception e) { return "could not be read (" + e.Message + ")"; }
    }

    /// <summary>Error text that names the real error code and the microphone's format, and points at the own mic filter when it is installed.</summary>
    public static string Explain(Exception ex, MMDevice mic)
    {
        string code = ex is System.Runtime.InteropServices.COMException ce ? $" (Windows error 0x{(uint)ce.HResult:X8})" : "";
        string name = ""; try { name = mic.FriendlyName; } catch { }
        string filter = "";
        try { if (OwnApo.InstalledEndpoint() != null) filter = " SoundSetup's own mic filter is installed. If this started after installing it, press Alt+Y to remove it, or turn off audio enhancements for this microphone in the Windows Sound settings, then restart the computer."; } catch { }
        return $"The microphone could not be started: {ex.Message}{code}. Microphone: {name}. Its Windows format: {DescribeFormat(mic)}.{filter}";
    }

    /// <summary>Opens a device by its ID on the audio thread. The caller disposes it on the same thread.</summary>
    public static MMDevice Open(string id)
    {
        AudioThread.EnsureOn();
        using var en = new MMDeviceEnumerator();
        try { return en.GetDevice(id); }
        catch (Exception ex) { throw new InvalidOperationException("This device is not connected now. Choose it again, or plug it in. (" + ex.Message + ")", ex); }
    }

    /// <summary>Turns captured bytes into interleaved float samples, whatever the device format is.</summary>
    public static int ToFloats(byte[] buf, int bytes, WaveFormat f, float[] dest)
    {
        int n = 0;
        if (f.Encoding == WaveFormatEncoding.IeeeFloat ||
            (f is WaveFormatExtensible fx && fx.SubFormat == NAudio.Dmo.AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT))
        {
            n = bytes / 4;
            Buffer.BlockCopy(buf, 0, dest, 0, n * 4);
            return n;
        }
        switch (f.BitsPerSample)
        {
            case 16:
                n = bytes / 2;
                for (int i = 0; i < n; i++) dest[i] = BitConverter.ToInt16(buf, i * 2) / 32768f;
                break;
            case 24:
                n = bytes / 3;
                for (int i = 0; i < n; i++)
                {
                    int v = (buf[i * 3] << 8) | (buf[i * 3 + 1] << 16) | (buf[i * 3 + 2] << 24);
                    dest[i] = (v >> 8) / 8388608f;
                }
                break;
            case 32:
                n = bytes / 4;
                for (int i = 0; i < n; i++) dest[i] = BitConverter.ToInt32(buf, i * 4) / 2147483648f;
                break;
        }
        return n;
    }
}

/// <summary>The mono settings the cable uses. Replaced as a whole, so the audio callback never sees half a change.</summary>
public sealed record MixConfig(bool MonoOn, MonoMode Mode, BestParams Best, float Gain, EnhanceParams? Enhance = null, VoiceParams? Voice = null);

/// <summary>Virtual cable method: captures the stereo mic and plays mono (or the untouched stereo when mono is off) into a virtual cable.</summary>
public sealed class CableBridge : IDisposable
{
    // Everything below is created, used and disposed on AudioThread only.
    WasapiCapture? capture;
    WasapiOut? output;
    MMDevice? micDevice, cableDevice;
    volatile bool running;
    BufferedWaveProvider? buffer;
    float[] floats = new float[1];
    byte[] outBytes = new byte[1];
    byte[] dropBytes = new byte[1];
    readonly MonoProcessor processor = new();
    readonly MicChain chain = new();
    bool voiceReported;
    MixConfig? applied;

    public volatile MixConfig Config = new(true, MonoMode.BestQuality, BestParams.Untested, 1f, EnhanceParams.Off);
    public bool Running => running;
    /// <summary>Raised once (on the audio thread) when the voice clean-up failed and switched itself off. Plain sound goes on.</summary>
    public Action? VoiceProblem;
    /// <summary>
    /// 1.7.3.30: raised when the microphone or the cable device stops under us (unplugged, taken by another program, the
    /// device removed). Until now the bridge went silent and the window still said Running; the app now hears this, says
    /// what happened and tries again.
    /// </summary>
    public Action<string>? Stopped;

    void StoppedOn(string what, Exception? ex)
    {
        if (!running) return;
        running = false;
        string text = what == "recording"
            ? "The microphone stopped: it was unplugged, or another program took it. SoundSetup stopped the cable and will try again."
            : "The cable stopped playing: its device was removed or taken. SoundSetup stopped the cable and will try again.";
        if (ex != null) text += " (" + ex.GetType().Name + ")";
        try { Stopped?.Invoke(text); } catch { }
    }
    /// <summary>Delay added by SoundSetup's own processing, in milliseconds (not counting the capture and playback buffers).</summary>
    public double ProcessingDelayMs { get; private set; }
    public bool VoiceFailed => chain.Failed;
    public int ClicksRepaired => chain.Repaired;
    /// <summary>Plain words about the formats, for the Status box.</summary>
    public string FormatInfo { get; private set; } = "";

    /// <summary>Starts the cable on the audio thread. Takes device IDs, never COM objects.</summary>
    public Task StartAsync(string micId, string cableId) => AudioThread.Run(() => Start(micId, cableId));

    /// <summary>Stops the cable on the audio thread.</summary>
    public Task StopAsync() => AudioThread.Run(Stop);

    void Start(string micId, string cableId)
    {
        AudioThread.EnsureOn();
        Stop();
        try
        {
            micDevice = AudioDevices.Open(micId);
            cableDevice = AudioDevices.Open(cableId);
            StartOn(micDevice, cableDevice);
            running = true;
        }
        catch
        {
            Stop();
            throw;
        }
    }

    void StartOn(MMDevice mic, MMDevice cable)
    {
        try { StartOnCore(mic, cable); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException || ex is ArgumentException || ex is InvalidOperationException)
        { throw new InvalidOperationException(AudioDevices.Explain(ex, mic), ex); }
    }

    void StartOnCore(MMDevice mic, MMDevice cable)
    {
        AudioThread.EnsureOn();
        capture = new WasapiCapture(mic, true, 20);
        var inFmt = capture.WaveFormat;
        int cableRate = inFmt.SampleRate;
        try { cableRate = cable.AudioClient.MixFormat.SampleRate; } catch { }
        // The mono math runs in 32-bit float at the microphone's own sample rate. Only when the cable runs at a
        // different rate is the sound converted, with a high quality resampler, not the Windows default one.
        buffer = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(inFmt.SampleRate, 2))
        {
            BufferDuration = TimeSpan.FromMilliseconds(500),
            DiscardOnBufferOverflow = true,
        };
        ISampleProvider src = buffer.ToSampleProvider();
        if (cableRate != inFmt.SampleRate) src = new WdlResamplingSampleProvider(src, cableRate);
        FormatInfo = cableRate == inFmt.SampleRate
            ? $"Microphone and cable both run at {inFmt.SampleRate} Hz, in 32-bit float, so nothing is converted."
            : $"The microphone runs at {inFmt.SampleRate} Hz and the cable at {cableRate} Hz, so SoundSetup converts it with a high quality resampler. For no conversion at all, set CABLE Input and CABLE Output to {inFmt.SampleRate} Hz in the Windows Sound settings.";
        applied = null;
        voiceReported = false;
        int rate = inFmt.SampleRate;
        capture.RecordingStopped += (s, e) => StoppedOn("recording", e.Exception);
        capture.DataAvailable += (s, e) =>
        {
            /* 1.7.3.51: he hears the microphone cut in and out while another program is loading (Chrome), which is the
               capture thread being starved, not the filter: the sound path here is managed code on this callback, so a
               busy machine or a garbage collection can make it miss the 20 ms period. Two free measures: this thread
               runs at the highest priority Windows gives a normal thread, and the garbage collector stays in the low
               latency mode while the cable runs (see StartOnCore), so a collection does not stop the world under it. */
            if (Thread.CurrentThread.Priority != ThreadPriority.Highest) Thread.CurrentThread.Priority = ThreadPriority.Highest;
            int ch = inFmt.Channels;
            int maxSamples = e.BytesRecorded / Math.Max(1, inFmt.BitsPerSample / 8);
            if (floats.Length < maxSamples) floats = new float[maxSamples];
            int n = AudioDevices.ToFloats(e.Buffer, e.BytesRecorded, inFmt, floats);
            int frames = n / ch;
            int need = frames * 2 * 4;
            if (outBytes.Length < need) outBytes = new byte[need];
            var cfg = Config;
            if (!ReferenceEquals(cfg, applied)) { processor.Configure(cfg.Mode, cfg.Best, cfg.Gain, rate); chain.Configure(cfg.Voice ?? VoiceParams.Off, cfg.Enhance ?? EnhanceParams.Off, rate, cfg.Gain); ProcessingDelayMs = chain.Latency * 1000.0 / rate; applied = cfg; }
            bool mono = cfg.MonoOn;
            for (int i = 0; i < frames; i++)
            {
                float l = floats[i * ch];
                float r = ch > 1 ? floats[i * ch + 1] : l;
                float a, b;
                // The equalizer and compressor work on the mono sound, so they run only when mono is on (as in Equalizer APO).
                // 1.7.3.41: the mix, the voice clean-up, then the app's volume, then the chain: the same order as the
                // filter (apo/mm_apo_glue.h). The volume used to sit inside the mix, before the clean-up.
                if (mono) { a = b = chain.ProcessCable(processor.Mix(l, r), cfg.Gain); }
                else { a = l; b = r; }
                BitConverter.TryWriteBytes(new Span<byte>(outBytes, i * 8, 4), a);
                BitConverter.TryWriteBytes(new Span<byte>(outBytes, i * 8 + 4, 4), b);
            }
            // Keep the delay short. If the cable falls behind, drop only the extra part, not everything,
            // so there is no long gap in your voice.
            var buf = buffer;
            if (buf == null) return;
            if (buf.BufferedDuration > TimeSpan.FromMilliseconds(200))
            {
                int keep = buf.WaveFormat.AverageBytesPerSecond * 60 / 1000;
                keep -= keep % buf.WaveFormat.BlockAlign;
                int drop = buf.BufferedBytes - keep;
                if (drop > 0)
                {
                    if (dropBytes.Length < drop) dropBytes = new byte[drop];
                    buf.Read(dropBytes, 0, drop);
                }
            }
            if (chain.Failed && !voiceReported) { voiceReported = true; try { VoiceProblem?.Invoke(); } catch { } }
            buf.AddSamples(outBytes, 0, need);
        };
        output = new WasapiOut(cable, AudioClientShareMode.Shared, true, 30);
        output.PlaybackStopped += (s, e) => StoppedOn("playback", e.Exception);
        output.Init(new SampleToWaveProvider(src));
        /* 1.7.3.51: no blocking gen2 collection while the cable runs. SustainedLowLatency still collects, but without
           the stop-the-world pauses that can outlast a 20 ms capture period. */
        try { System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency; } catch { }
        capture.StartRecording();
        output.Play();
    }

    void Stop()
    {
        AudioThread.EnsureOn();
        running = false;
        try { capture?.StopRecording(); } catch { }
        try { output?.Stop(); } catch { }
        capture?.Dispose(); capture = null;
        output?.Dispose(); output = null;
        try { System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.Interactive; } catch { }
        buffer = null;
        micDevice?.Dispose(); micDevice = null;
        cableDevice?.Dispose(); cableDevice = null;
    }

    /// <summary>Stops the cable when the app closes, waiting at most 2 seconds.</summary>
    public void Dispose() => AudioThread.Invoke(Stop, TimeSpan.FromSeconds(2));
}

/// <summary>A recording from the microphone, as plain data: interleaved stereo float samples at the mic's own rate.</summary>
public sealed class Recording
{
    public int Channels;
    public int SampleRate;
    public float[] Stereo = Array.Empty<float>();
}

public static class MicTester
{
    /// <summary>Records from the microphone (as other apps hear it) for the given time, in 32-bit float at the mic's own rate.</summary>
    public static Task<Recording> RecordAsync(string micId, double seconds) => AudioThread.Run(() => Record(micId, seconds));

    static Recording Record(string micId, double seconds)
    {
        try { return RecordCore(micId, seconds); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException || ex is ArgumentException)
        {
            string text;
            AudioThread.EnsureOn();
            try { using var m = AudioDevices.Open(micId); text = AudioDevices.Explain(ex, m); } catch { text = ex.Message; }
            throw new InvalidOperationException(text, ex);
        }
    }

    static Recording RecordCore(string micId, double seconds)
    {
        AudioThread.EnsureOn();
        using var mic = AudioDevices.Open(micId);
        using var cap = new WasapiCapture(mic, true, 20);
        var fmt = cap.WaveFormat;
        var all = new List<float>((int)(fmt.SampleRate * fmt.Channels * seconds) + 4096);
        var tmp = new float[1];
        cap.DataAvailable += (s, e) =>
        {
            int max = e.BytesRecorded / Math.Max(1, fmt.BitsPerSample / 8);
            if (tmp.Length < max) tmp = new float[max];
            int n = AudioDevices.ToFloats(e.Buffer, e.BytesRecorded, fmt, tmp);
            lock (all) for (int i = 0; i < n; i++) all.Add(tmp[i]);
        };
        cap.StartRecording();
        Thread.Sleep((int)(seconds * 1000));
        cap.StopRecording();
        Thread.Sleep(100);

        float[] data; lock (all) data = all.ToArray();
        int ch = fmt.Channels;
        int frames = data.Length / ch;
        var stereo = new float[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            float l = data[i * ch];
            float r = ch > 1 ? data[i * ch + 1] : l;
            stereo[i * 2] = l; stereo[i * 2 + 1] = r;
        }
        return new Recording { Channels = ch, SampleRate = fmt.SampleRate, Stereo = stereo };
    }

    /// <summary>Plays back stereo samples on the default speakers and waits until done.</summary>
    public static Task PlayAsync(float[] stereo, int rate) => AudioThread.Run(() => Play(stereo, rate));

    static void Play(float[] stereo, int rate)
    {
        AudioThread.EnsureOn();
        var prov = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(rate, 2))
        {
            BufferLength = stereo.Length * 4 + 4096,
            ReadFully = false,
        };
        var bytes = new byte[stereo.Length * 4];
        Buffer.BlockCopy(stereo, 0, bytes, 0, bytes.Length);
        prov.AddSamples(bytes, 0, bytes.Length);
        using var en = new MMDeviceEnumerator();
        using var speakers = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        int outRate = rate;
        try { outRate = speakers.AudioClient.MixFormat.SampleRate; } catch { }
        ISampleProvider src = prov.ToSampleProvider();
        if (outRate != rate) src = new WdlResamplingSampleProvider(src, outRate);
        using var outp = new WasapiOut(speakers, AudioClientShareMode.Shared, true, 50);
        outp.Init(new SampleToWaveProvider(src));
        outp.Play();
        while (outp.PlaybackState == PlaybackState.Playing) Thread.Sleep(50);
    }

    /// <summary>True when both channels of a short recording are the same, so the mono setting really works.</summary>
    public static bool IsMono(Recording r)
    {
        if (r.Channels < 2) return true;
        double sl = 0, sr = 0, sd = 0;
        for (int i = 0; i + 1 < r.Stereo.Length; i += 2)
        {
            double l = r.Stereo[i], rr = r.Stereo[i + 1];
            sl += l * l; sr += rr * rr; sd += (l - rr) * (l - rr);
        }
        double e = Math.Max(sl, sr);
        if (e < 1e-8) return true; // silence: nothing to tell
        return sd / e < 0.01;
    }
}

public static class Tones
{
    /// <summary>A short beep without blocking the screen reader: high for on, low for off.</summary>
    public static void Beep(bool on)
    {
        AudioThread.Post(() =>
        {
            try
            {
                AudioThread.EnsureOn();
                var sine = new SignalGenerator(44100, 2) { Frequency = on ? 1200 : 500, Gain = 0.2, Type = SignalGeneratorType.Sin };
                using var outp = new WasapiOut(AudioClientShareMode.Shared, true, 50);
                outp.Init(sine.Take(TimeSpan.FromMilliseconds(on ? 90 : 160)));
                outp.Play();
                while (outp.PlaybackState == PlaybackState.Playing) Thread.Sleep(20);
            }
            catch { }
        });
    }
}



/// <summary>
/// 1.7.1.0: mutes and unmutes a microphone with Windows' own mute switch (the same one as Sound settings).
/// 1.7.3.21: the microphone is the one chosen in SoundSetup, by its endpoint ID, not the Windows default, so his Windows
/// default recording device can stay a different microphone and is left untouched. Same Core Audio call, aimed at the
/// endpoint he uses. When the app has no microphone of its own the Windows default is used, as before; when the chosen
/// microphone is unplugged or gone nothing is muted and the window says so, because muting a device he is not using
/// would be a surprise. Runs on the audio thread only.
/// </summary>
public static class MicMute
{
    public sealed record Outcome(MuteChoice.Target Target, bool? Muted, string? DeviceName);

    /// <summary>Flips the mute of the microphone chosen in SoundSetup. Null Muted means nothing was changed.</summary>
    public static Outcome ToggleSelected(string? appEndpointId)
    {
        AudioThread.EnsureOn();
        using var en = new MMDeviceEnumerator();
        string? name = null;
        bool haveId = !string.IsNullOrWhiteSpace(appEndpointId);
        MMDevice? app = null;
        if (haveId)
        {
            try { app = en.GetDevice(appEndpointId!); } catch { app = null; }
            try { if (app != null) name = app.FriendlyName; } catch { }
        }
        var target = MuteChoice.Choose(haveId, app != null);
        if (target == MuteChoice.Target.MissingAppDevice)
        {
            app?.Dispose();
            return new Outcome(target, null, name);
        }
        if (target == MuteChoice.Target.AppDevice)
        {
            bool now = !app!.AudioEndpointVolume.Mute;
            app.AudioEndpointVolume.Mute = now;
            app.Dispose();
            return new Outcome(target, now, name);
        }
        // No microphone of its own yet: the Windows default, as every version before 1.7.3.21 did.
        app?.Dispose();
        MMDevice? main = null, comm = null;
        try { main = en.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console); } catch { }
        try { comm = en.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications); } catch { }
        if (main == null && comm == null) return new Outcome(target, null, null);
        var first = main ?? comm!;
        bool state = !first.AudioEndpointVolume.Mute;
        first.AudioEndpointVolume.Mute = state;
        if (main != null && comm != null && main.ID != comm.ID)
        {
            try { comm.AudioEndpointVolume.Mute = state; } catch { }
        }
        try { name = first.FriendlyName; } catch { }
        main?.Dispose();
        comm?.Dispose();
        return new Outcome(target, state, name);
    }
}

/// <summary>
/// 1.7.3.5: the Windows side of the volume keys. Everything here runs on AudioThread, never on the window thread,
/// because Core Audio objects cannot cross threads.
///
/// Main output: the default playback device's own volume (IAudioEndpointVolume, through NAudio's AudioEndpointVolume),
/// the same object the microphone mute already uses on the capture side.
/// One app: that process's audio session (IAudioSessionManager2, then ISimpleAudioVolume on the session), found by the
/// process id of the window in front.
///
/// None of this touches SoundSetup's own sound: it changes other programs' volumes and the device volume only.
/// </summary>
public static class Volume
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    // 1.7.3.34: the package family name of a packaged (Store) app, which is how its audio session has to be matched.
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern int GetPackageFamilyName(IntPtr hProcess, ref uint length, [Out] char[]? name);
    // 1.7.3.57: looking a UWP host window through to the app inside it.
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr hWnd, EnumChildProc cb, IntPtr l);
    delegate bool EnumChildProc(IntPtr hWnd, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int max);
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr hWnd);

    /// <summary>
    /// The process of the window in front: its id, its image name as Windows reports it ("chrome"), and a short name for
    /// speaking ("Chrome"). Null when there is no window.
    /// </summary>
    public static (int Pid, string Image, string Name, string Package)? Foreground()
    {
        IntPtr h = GetForegroundWindow();
        if (h == IntPtr.Zero) return null;
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        if (pid == 0) return null;
        var (image, package) = ProcInfo((int)pid);
        /* 1.7.3.57: a packaged (UWP) app's window belongs to ApplicationFrameHost.exe, and the host carries no package,
           so the package match never got a value and the keys said "ApplicationFrameHost is not playing any audio" for
           Unigram. The app behind the host owns the content window inside it: look the host through, and take the app's
           own image name and package family from there. Only for a known host, so an ordinary desktop app's own child
           windows can never be mistaken for the app in front. */
        LastHostNote = "";
        bool host = package.Length == 0 && IsUwpHost(image);
        int appPid = 0;
        string behindImage = "", behindPackage = "", title = "";
        if (host)
        {
            var (found, seen, kids) = HostedAppPid(h, (int)pid);
            appPid = found;
            if (appPid > 0) (behindImage, behindPackage) = ProcInfo(appPid);
            /* 1.7.3.58: the note carries the window's own pid as well as the app's, how many direct child windows were
               seen and their pids, so a wrong pick can be read from the log instead of guessed at. */
            LastHostNote = $"window pid {pid} ('{image}') looked through: {seen} direct child window(s) [{kids}], " +
                           $"picked pid {appPid} ('{behindImage}', package '{behindPackage}')";
            /* the title is read ONLY here, for a host with nothing behind it: reading it for every window put the
               contents of the screen into speech, which is the 1.7.3.57 fault */
            if (appPid == 0) title = WindowTitle(h);
        }
        var app = VolumeKeys.Identify(image, package, behindImage, behindPackage, title, host);
        int outPid = appPid > 0 ? appPid : (int)pid;
        string outImage = appPid > 0 && behindImage.Length > 0 ? behindImage : image;
        return (outPid, outImage, app.Name, app.Package);
    }

    /// <summary>1.7.3.57: the processes that host another app's window. ApplicationFrameHost is the one a UWP app runs
    /// in; WWAHost is the older packaged-web-app host. Only these are looked through, so no desktop app's child windows
    /// are ever mistaken for the app in front.</summary>
    static bool IsUwpHost(string image)
    {
        string n = (image ?? "").Trim().ToLowerInvariant();
        return n == "applicationframehost" || n == "applicationframehost.exe" || n == "wwahost" || n == "wwahost.exe";
    }

    /// <summary>1.7.3.57: the process of the app whose content window sits inside a host window, or 0 when there is none.
    /// A packaged app is preferred over any other child process, because that is the app the user sees.</summary>
    static (int Pid, int Seen, string Kids) HostedAppPid(IntPtr host, int hostPid)
    {
        int first = 0, packaged = 0, seen = 0;
        var kids = new System.Text.StringBuilder();
        try
        {
            EnumChildWindows(host, (w, l) =>
            {
                /* 1.7.3.58: DIRECT children only. EnumChildWindows walks every descendant, so a packaged helper deeper in
                   the tree could be picked over the app's own frame child. A direct child of the frame is the app. */
                if (GetParent(w) != host) return true;
                uint p;
                GetWindowThreadProcessId(w, out p);
                int id = (int)p;
                if (id <= 0) return true;
                seen++;
                if (kids.Length < 200) { if (kids.Length > 0) kids.Append(','); kids.Append(id); }
                if (id == hostPid) return true;
                if (first == 0) first = id;
                if (packaged == 0 && ProcInfo(id).Package.Length > 0) packaged = id;
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return (packaged != 0 ? packaged : first, seen, kids.ToString());
    }

    /// <summary>1.7.3.57: the title of the window in front, used only as the name of last resort for an app whose
    /// process and package are both unknown.</summary>
    static string WindowTitle(IntPtr h)
    {
        try
        {
            var buf = new System.Text.StringBuilder(512);
            int n = GetWindowText(h, buf, buf.Capacity);
            return n > 0 ? buf.ToString(0, n) : "";
        }
        catch { return ""; }
    }

    /// <summary>1.7.3.57: what the last Foreground() found when it looked a UWP host through, for the health log.</summary>
    public static string LastHostNote { get; private set; } = "";

    /// <summary>
    /// 1.7.3.34: the package family name of a process, or "" when it is an ordinary desktop program. A packaged app's
    /// audio session carries this name in its instance identifier and reports process id 0, so this is the only thing
    /// that can tell Unigram's session from Windows' own system sounds.
    /// </summary>
    // 1.7.3.38: the window in front is asked for its image name and package on every press, and opening a process handle
    // and reading its package family name costs a millisecond or two each time. A press that repeats while the key is
    // held would pay that on every step, so the answer is kept for a moment.
    static readonly object ProcGate = new();
    // 1.7.3.41: Resolved is when the entry was actually read from the process, and it alone decides whether the identity
    // is young enough to trust without a second look. At is when the entry was last used, so a process that keeps being
    // pressed does not fall out of the cache and get read again; before this the two were the same field, so an entry was
    // thrown away every 30 s even while it was in use.
    static readonly Dictionary<int, (string Image, string Package, long At, long Start, long Resolved)> ProcCache = new();

    /// <summary>1.7.3.38: the image name and package family name of a process, kept for a few seconds.</summary>
    static (string Image, string Package) ProcInfo(int processId)
    {
        if (processId <= 0) return ("", "");
        long now = Environment.TickCount64;
        lock (ProcGate)
        {
            if (ProcCache.TryGetValue(processId, out var hit) && now - hit.At <= ProcTtlMs)
            {
                /* 1.7.3.40: a process id is reused. A brand-new entry is trusted; an older one is checked against the
                   process's own start time, so an app that inherited a cached id is resolved again instead of being
                   matched by the old app's image name (which both the spoken name and the session match use). */
                if (VolumeKeys.CacheTrusted(now, hit.Resolved, ProcFreshMs, SameProcessStart(processId, hit.Start)))
                {
                    ProcCache[processId] = (hit.Image, hit.Package, now, hit.Start, hit.Resolved);
                    return (hit.Image, hit.Package);
                }
            }
        }
        string image = "", package = "";
        long start = 0;
        try { using var p = Process.GetProcessById(processId); image = p.ProcessName; start = p.StartTime.ToUniversalTime().Ticks; } catch { }
        package = PackageOf(processId);
        lock (ProcGate)
        {
            if (ProcCache.Count > 64) ProcCache.Clear();
            ProcCache[processId] = (image, package, now, start, now);
        }
        return (image, package);
    }

    /// <summary>1.7.3.40: is the process behind this id still the one that was cached? One handle, and only for an entry
    /// that is older than a second; a process that is gone, or a different one, answers no.</summary>
    static bool SameProcessStart(int processId, long startTicks)
    {
        if (startTicks == 0) return false;
        try { using var p = Process.GetProcessById(processId); return p.StartTime.ToUniversalTime().Ticks == startTicks; }
        catch { return false; }
    }

    static string PackageOf(int processId)
    {
        if (processId <= 0) return "";
        try
        {
            using var p = Process.GetProcessById(processId);
            IntPtr h = p.Handle;
            if (h == IntPtr.Zero) return "";
            uint len = 0;
            GetPackageFamilyName(h, ref len, null);          // asks for the length, returns ERROR_INSUFFICIENT_BUFFER
            if (len == 0 || len > 4096) return "";
            var buf = new char[len];
            if (GetPackageFamilyName(h, ref len, buf) != 0) return "";
            return new string(buf, 0, (int)Math.Max(0, len - 1));
        }
        catch { return ""; }
    }

    /// <summary>Moves the main output volume by one step and returns the new percent, or null when there is no playback device.</summary>
    public static int? StepMain(int delta)
    {
        VolumeThread.EnsureOn();   // 1.7.3.40: the volume path has its own thread, so a press never waits behind a recording
        MMDevice? dev = null;
        try
        {
            using var en = new MMDeviceEnumerator();
            try { dev = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); } catch { }
            if (dev == null) return null;
            var vol = dev.AudioEndpointVolume;
            int now = (int)Math.Round(vol.MasterVolumeLevelScalar * 100f, MidpointRounding.AwayFromZero);
            int next = VolumeKeys.Next(now, delta);
            vol.MasterVolumeLevelScalar = next / 100f;
            return next;
        }
        catch { return null; }
        finally { dev?.Dispose(); }
    }

    /// <summary>
    /// Moves one app's session volume by one step and returns the new percent, or null when that process has no audio
    /// session (it is not playing anything, so there is nothing to turn up).
    /// </summary>
    /// <summary>
    /// 1.7.3.34: every audio session that exists right now, across every active playback device, with what it takes to
    /// recognise its app: the process id, the image name, the instance identifier (which carries the package family name
    /// of a packaged app) and whether it is playing. Written by StepApp on the audio thread, read by the window and put
    /// in the health log, so a machine that behaves differently can be diagnosed from its own log.
    /// </summary>
    public static string LastSessionDump { get; private set; } = "";

    /// <summary>1.7.3.38: how long the last app-volume press took, in milliseconds, measured end to end inside StepApp.</summary>
    public static double LastSessionTookMs { get; private set; }

    // 1.7.3.38: the press must feel immediate. 1.7.3.34 walked every active output device on every press: a new device
    // enumerator, every device's friendly name (a property-store read), every device's session manager, and a process
    // lookup for every session's process. On a machine with a headset, a monitor over HDMI and a virtual cable that is
    // several tens of milliseconds before the sound moves. Now the device list and the names are kept, and the walk stops
    // at the first device that has the app.
    const long DevTtlMs = 10000;
    const long ProcTtlMs = 30000;
    const long ProcFreshMs = 1000;   // 1.7.3.40: younger than this, a cached identity is trusted without a second look
    static readonly object DevGate = new();
    static List<MMDevice>? DevCache;
    static List<string>? DevNames;
    static string DevDefaultId = "";
    static long DevAt;
    static MMDeviceEnumerator? DevEnum;

    public static int? StepApp(int processId, string processImage, int delta, string packageFamily = "")
    {
        VolumeThread.EnsureOn();   // 1.7.3.40: its own thread, so a live recording cannot hold a key press up
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var dump = new System.Text.StringBuilder();
        /* 1.7.3.58: this is the APP the keys settled on, which is the app's pid when a UWP host was looked through, so it
           must not be called "window pid": the window's own pid and the look-through are in Volume.LastHostNote, which the
           health line puts in front of this. */
        dump.Append($"volume key: app pid {processId}, image '{processImage}', package '{packageFamily}', step {delta:+#;-#;0}");
        int walked = 0, seen = 0;
        try
        {
            // 1.7.3.38: one device list, kept for a few seconds and rebuilt when the default output device changes or when
            // a press finds nothing. Building it is the expensive part (a property-store read per device for its name).
            List<MMDevice> devices; List<string> names, ids; string defaultId;
            lock (DevGate)
            {
                DevEnum ??= new MMDeviceEnumerator();
                defaultId = "";
                try { using var dflt = DevEnum.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); defaultId = dflt?.ID ?? ""; } catch { }
                if (DevCache == null || DevNames == null || !VolumeKeys.CacheUsable(Environment.TickCount64, DevAt, defaultId, DevDefaultId, DevTtlMs))
                {
                    /* 1.7.3.39: the devices being replaced are released here. This cache is only ever touched on the audio
                       thread, so nothing else can be using them; before this every rebuild leaked a COM reference per
                       endpoint, and the enumerator keeps every endpoint it ever handed out alive. */
                    if (DevCache != null) foreach (var old in DevCache) { try { old.Dispose(); } catch { } }
                    var all = DevEnum.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
                    var devs = new List<MMDevice>(all.Count); var nms = new List<string>(all.Count);
                    for (int d = 0; d < all.Count; d++)
                    {
                        MMDevice dev = all[d];
                        devs.Add(dev);
                        string ep; try { ep = dev.FriendlyName; } catch { ep = "an output device"; }
                        nms.Add(ep);
                    }
                    DevCache = devs; DevNames = nms; DevDefaultId = defaultId; DevAt = Environment.TickCount64;
                }
                devices = DevCache; names = DevNames;
                ids = new List<string>(devices.Count);
                for (int i = 0; i < devices.Count; i++) { string id = ""; try { id = devices[i].ID; } catch { } ids.Add(id); }
            }

            int? level = null;
            // The default output device first: that is where an app almost always plays, so the walk usually ends there.
            foreach (int d in VolumeKeys.DeviceOrder(ids, defaultId))
            {
                MMDevice dev = devices[d];
                string ep = d < names.Count ? names[d] : "an output device";
                bool isDefault = ids[d].Length > 0 && string.Equals(ids[d], defaultId, StringComparison.OrdinalIgnoreCase);
                walked++;
                NAudio.CoreAudioApi.SessionCollection sessions;
                try { sessions = dev.AudioSessionManager.Sessions; } catch { continue; }
                var here = new List<(NAudio.CoreAudioApi.AudioSessionControl Control, VolumeKeys.Session Info)>();
                for (int i = 0; i < sessions.Count; i++)
                {
                    NAudio.CoreAudioApi.AudioSessionControl s;
                    try { s = sessions[i]; } catch { continue; }
                    int pid;
                    try { pid = (int)s.GetProcessID; } catch { pid = -1; }
                    var (image, _) = ProcInfo(pid);   // 1.7.3.38: cached, so no process handle is opened per session per press
                    string inst = "";
                    try { inst = s.GetSessionInstanceIdentifier ?? ""; } catch { }
                    bool active;
                    try { active = s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive; } catch { active = false; }
                    here.Add((s, new VolumeKeys.Session(pid, image, active, inst)));
                }
                seen += here.Count;
                dump.Append($" | [{ep}{(isDefault ? ", default" : "")}: ");
                if (here.Count == 0) dump.Append("no sessions");
                foreach (var h in here)
                    dump.Append($"[pid {h.Info.ProcessId}; '{h.Info.Name}'; '{h.Info.Instance}'; {(h.Info.Active ? "playing" : "silent")}] ");
                dump.Append("]");

                var picks = VolumeKeys.PickSessions(processId, processImage, here.ConvertAll(h => h.Info), packageFamily);
                bool turned = false;
                foreach (int i in picks)
                {
                    try
                    {
                        var simple = here[i].Control.SimpleAudioVolume;
                        int now = (int)Math.Round(simple.Volume * 100f, MidpointRounding.AwayFromZero);
                        int next = VolumeKeys.Next(now, delta);
                        simple.Volume = next / 100f;
                        if (level == null) level = next;
                        turned = true;
                        dump.Append($"| changed {ep} {now}% to {next}% ");
                    }
                    catch { dump.Append($"| {ep} could not be set "); }
                }
                if (VolumeKeys.StopAfterDevice(turned, isDefault)) break;
            }

            if (level == null) dump.Append("| changed: nothing (no session belongs to this app)");
            dump.Append($"| took {watch.Elapsed.TotalMilliseconds:0.0} ms over {walked} of {devices.Count} devices, {seen} sessions");
            return level;
        }
        catch { return null; }
        finally
        {
            watch.Stop();
            if (!dump.ToString().Contains("took ")) dump.Append($"| took {watch.Elapsed.TotalMilliseconds:0.0} ms, stopped early");
            LastSessionTookMs = watch.Elapsed.TotalMilliseconds;
            LastSessionDump = dump.ToString();
        }
    }
}

/// <summary>
/// 1.7.3.13: says when the Windows default output or default microphone changes, the way the volume keys say their
/// result. Windows reports it through IMMNotificationClient on the default device enumerator.
///
/// The enumerator lives on the audio thread and is kept alive for the whole run; the callback arrives on a Windows
/// thread-pool thread, so it only reads a name (through AudioThread.Invoke) and raises an event. The speaking itself
/// happens in the window, on the same path as the volume cues, so it behaves the same with the window minimised.
///
/// Two things keep it quiet when it should be: a suppression window the app opens while it changes devices itself
/// (installing or removing the microphone filter restarts the audio service, which makes Windows re-pick defaults),
/// and a gate that says one change once, because Windows sends it for each role.
/// </summary>
public static class DeviceWatch
{
    /// <summary>Raised on a background thread: true for the default output, false for the default microphone, with the friendly name.</summary>
    public static event Action<bool, string>? DefaultChanged;

    static readonly object gate = new();
    static readonly DeviceCueGate cue = new();
    static MMDeviceEnumerator? enumerator;
    static Watcher? watcher;
    static long suppressUntilTicks;

    /// <summary>Starts watching. Safe to call more than once.</summary>
    public static void Start()
    {
        try
        {
            /* 1.7.3.59: bounded, like every other window-thread wait on the audio thread (review item R7). */
            AudioThread.Invoke(() =>
            {
                AudioThread.EnsureOn();
                lock (gate)
                {
                    if (enumerator != null) return true;
                    enumerator = new MMDeviceEnumerator();
                    watcher = new Watcher();
                    enumerator.RegisterEndpointNotificationCallback(watcher);
                }
                return true;
            });
        }
        catch { }
    }

    /// <summary>Do not speak for this long: the app itself is changing devices (filter install or removal, cable restart).</summary>
    public static void Suppress(TimeSpan span)
    {
        long until = DateTime.UtcNow.Add(span).Ticks;
        long now = Volatile.Read(ref suppressUntilTicks);
        if (until > now) Volatile.Write(ref suppressUntilTicks, until);
    }

    public static bool Suppressed => DateTime.UtcNow.Ticks < Volatile.Read(ref suppressUntilTicks);

    /// <summary>The friendly name of an endpoint, or "" when it is gone. Call through AudioThread.</summary>
    static string NameOf(string deviceId)
    {
        AudioThread.EnsureOn();
        if (string.IsNullOrEmpty(deviceId)) return "";
        try
        {
            using var en = new MMDeviceEnumerator();
            using var d = en.GetDevice(deviceId);
            return d == null ? "" : d.FriendlyName;
        }
        catch { return ""; }
    }

    sealed class Watcher : NAudio.CoreAudioApi.Interfaces.IMMNotificationClient
    {
        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
        {
            try
            {
                if (flow is not (DataFlow.Render or DataFlow.Capture)) return;
                if (Suppressed) return;
                bool playback = flow == DataFlow.Render;
                string key = (playback ? "out:" : "mic:") + defaultDeviceId;
                if (!cue.ShouldSay(key, DateTime.UtcNow)) return;
                string name = "";
                try { name = AudioThread.Invoke(() => NameOf(defaultDeviceId)); } catch { }
                if (!DeviceCue.WorthSaying(name)) return;
                DefaultChanged?.Invoke(playback, name.Trim());
            }
            catch { }
        }

        public void OnDeviceStateChanged(string deviceId, DeviceState newState) { }
        public void OnDeviceAdded(string deviceId) { }
        public void OnDeviceRemoved(string deviceId) { }
        public void OnPropertyValueChanged(string deviceId, PropertyKey propertyKey) { }
    }
}
