using SoundSetup;

int fail = 0;
void Check(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (!ok) fail++; }
bool Near(float a, float b) => Math.Abs(a - b) < 1e-5;

Check(Near(MonoMixer.Mix(0.4f, 0.2f, MonoMode.MixBoth, 1f), 0.3f), "mix both averages");
Check(Near(MonoMixer.Mix(0.4f, 0.2f, MonoMode.LeftOnly, 1f), 0.4f), "left only");
Check(Near(MonoMixer.Mix(0.4f, 0.2f, MonoMode.RightOnly, 1f), 0.2f), "right only");
// Out of phase mic: right is the inverted left. Plain mix cancels, the fix restores it.
Check(Near(MonoMixer.Mix(0.4f, -0.4f, MonoMode.MixBoth, 1f), 0f), "plain mix cancels out-of-phase");
Check(Near(MonoMixer.Mix(0.4f, -0.4f, MonoMode.MixInvertRight, 1f), 0.4f), "invert fix restores out-of-phase");
Check(Near(MonoMixer.Mix(0.4f, 0.4f, MonoMode.MixBoth, 2f), 0.8f), "gain doubles");
Check(Near(MonoMixer.Mix(0.9f, 0.9f, MonoMode.MixBoth, 4f), 1f), "clips at 1");

Check(ApoSetup.EndpointGuid("{0.0.1.00000000}.{AB12CD34-0000-1111-2222-333344445555}") == "ab12cd34-0000-1111-2222-333344445555", "endpoint guid parsed");

string cfg = ApoSetup.BuildConfig("ab12cd34-0000-1111-2222-333344445555", @"C:\Program Files\EqualizerAPO\VSTPlugins\MicTune\MicTuneDynamics-1.2.2.dll");
Console.WriteLine("----- MicTune.txt -----");
Console.Write(cfg);
Console.WriteLine("-----------------------");
int ifs = cfg.Split('\n').Count(l => l.TrimStart().StartsWith("If:"));
int ends = cfg.Split('\n').Count(l => l.TrimStart().StartsWith("EndIf:"));
Check(ifs == ends, $"If/EndIf balanced ({ifs}/{ends})");
Check(cfg.Contains("HKEY_LOCAL_MACHINE\\\\SOFTWARE\\\\JCFriesStudio\\\\MicTune"), "registry key escaped");
Check(cfg.Contains("Copy: 1=`-0.5*mmGain`*1") == false && cfg.Contains("`0.5*mmGain`*1+`-0.5*mmGain`*2"), "invert line");
Check(cfg.TrimEnd().EndsWith("Stage: pre-mix"), "stage set back to playback at end");
Check(cfg.Contains("Delay: `mmDL` ms") && cfg.Contains("Delay: `mmDR` ms") && cfg.Contains("Copy: 1=`mmWL`*1+`mmWR`*2 2=`mmWL`*1+`mmWR`*2"), "best quality: delay then weighted copy");
Check(!cfg.Contains("GraphicEQ") && !cfg.Contains("example.txt"), "no Equalizer APO example EQ in the mic config");
{
    var lines = cfg.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).ToList();
    int copy = lines.FindIndex(l => l.StartsWith("Copy: 1=`mmWL`"));
    int vst = lines.FindIndex(l => l.StartsWith("VSTPlugin: Library"));
    int stage = lines.FindLastIndex(l => l == "Stage: pre-mix");
    Check(copy >= 0 && vst > copy && stage > vst, "order: mono step, then the SoundSetup plugin (equalizer, compressor), inside the capture stage");
    Check(!cfg.Contains("Filter:") && !cfg.Contains("Preamp:") && !cfg.Contains("EqBass") && !cfg.Contains("CompOn"), "1.1.1: no equalizer lines and no equalizer or compressor values in the config (no reloads)");
    Check(cfg.Contains("VSTPlugin: Library \"C:\\Program Files\\EqualizerAPO\\VSTPlugins\\MicTune\\MicTuneDynamics-1.2.2.dll\""), "plugin line, path quoted");
    Check(!lines.Any(l => l.StartsWith("If: mmEq") || l.StartsWith("If: mmDyn")), "plugin always loaded; it switches itself off");
    string noPlugin = ApoSetup.BuildConfig("ab12cd34-0000-1111-2222-333344445555");
    Check(!noPlugin.Contains("VSTPlugin") && noPlugin.Contains("plugin was not found"), "without the plugin file: says so in the config");
    Check(ApoSetup.ConfigVersionOf(cfg) == 4 && ApoSetup.ConfigVersionOf("# MicTune config version 3\n") == 3 && ApoSetup.ConfigVersionOf("# MicTune config version 2\n") == 2 && ApoSetup.ConfigVersionOf("Copy: 1=1") == 1, "config versions read");
}
Check(cfg.Contains(ApoSetup.ConfigVersionTag), "config has version tag");

// ----- config.txt: SoundSetup first, Equalizer APO example lines no longer on the mic -----
{
    string def = "Preamp: -6 dB\r\nInclude: example.txt\r\n" + ApoSetup.IncludeLine + "\r\n";
    Check(!ApoSetup.MainConfigIsClean(def), "1.0.1 config (include at the end) is not clean");
    string fixedCfg = ApoSetup.PatchMainConfig(def);
    Console.WriteLine("----- config.txt -----"); Console.Write(fixedCfg); Console.WriteLine("----------------------");
    var ls = fixedCfg.Replace("\r\n", "\n").Split('\n').Where(l => l.Trim().Length > 0).ToList();
    Check(ApoSetup.MainConfigIsClean(fixedCfg), "patched config is clean");
    Check(ls.Count(l => l.Trim().Equals(ApoSetup.IncludeLine, StringComparison.OrdinalIgnoreCase)) == 1, "include appears once");
    int stage = ls.FindIndex(l => l.Trim() == "Stage: pre-mix"), pre = ls.FindIndex(l => l.StartsWith("Preamp"));
    Check(stage >= 0 && pre > stage, "Preamp -6 dB now after Stage: pre-mix (speakers only)");
    Check(ApoSetup.PatchMainConfig(fixedCfg) == fixedCfg, "patching twice changes nothing");
    string stripped = ApoSetup.StripSoundSetup(fixedCfg);
    Check(!stripped.Contains("SoundSetup") && !stripped.Contains(ApoSetup.IncludeLine) && stripped.Contains("Preamp: -6 dB") && stripped.Contains("Include: example.txt"), "remove keeps the user's own lines");
    Check(ApoSetup.MainConfigIsClean(ApoSetup.PatchMainConfig("")), "empty config gets the block");
    Check(ApoSetup.DecodeWeight(ApoSetup.EncodeWeight(-0.5)) == -0.5 && ApoSetup.DecodeWeight(ApoSetup.EncodeWeight(0.731)) == 0.731 && ApoSetup.EncodeWeight(-1) > 0, "weights stored as positive DWORDs");
}

// ----- Soft clip -----
{
    bool ok = true;
    for (float v = -5f; v <= 5f; v += 0.01f) { float o = MonoMixer.SoftClip(v); if (Math.Abs(o) > 1f || (Math.Abs(v) <= 0.9f && o != v)) ok = false; }
    Check(ok, "soft clip: untouched up to 0.9, never past 1");
    bool mono = true; float prev = -2;
    for (float v = -3f; v <= 3f; v += 0.001f) { float o = MonoMixer.SoftClip(v); if (o < prev) mono = false; prev = o; }
    Check(mono, "soft clip never folds back");
}

// ----- Analyzer with made-up microphones -----
{
    const int rate = 48000;
    var rnd = new Random(1);
    // Speech-like sound: noise shaped a little, in syllables of 150 ms with gaps.
    float[] Voice(int n)
    {
        var v = new float[n]; double lp = 0;
        for (int i = 0; i < n; i++)
        {
            double w = rnd.NextDouble() * 2 - 1; lp = 0.6 * lp + 0.4 * w;
            double env = ((i / (rate * 0.15)) % 2) < 1 ? 1 : 0.02;
            v[i] = (float)(0.2 * lp * env);
        }
        return v;
    }
    float[] Stereo(float[] l, float[] r, double noiseL = 0.001, double noiseR = 0.001)
    {
        var s2 = new float[l.Length * 2];
        for (int i = 0; i < l.Length; i++)
        {
            s2[2 * i] = l[i] + (float)((rnd.NextDouble() * 2 - 1) * noiseL);
            s2[2 * i + 1] = r[i] + (float)((rnd.NextDouble() * 2 - 1) * noiseR);
        }
        return s2;
    }
    float[] Shift(float[] v, int d, float g = 1f) { var o = new float[v.Length]; for (int i = d; i < v.Length; i++) o[i] = v[i - d] * g; return o; }
    int N = rate * 5;
    var voice = Voice(N);

    // 1. Laptop array: right capsule hears you 7 samples (about 146 microseconds) later.
    var a1 = MicAnalyzer.Analyze(Stereo(voice, Shift(voice, 7)), rate);
    Console.WriteLine($"  array: lag {a1.LagSamples}, plain worst {a1.PlainMixWorstDb} avg {a1.PlainMixAvgDb}, aligned worst {a1.AlignedMixWorstDb} avg {a1.AlignedMixAvgDb}, kind {a1.Kind}");
    Check(a1.LagSamples == 7, "finds the 7 sample delay between capsules");
    Check(a1.PlainMixMuddy, "plain mix of the array is found muddy (frequencies cancel)");
    Check(a1.Kind == BestKind.AlignedMix && a1.Best.DelayLeftUs == 146 && a1.Best.DelayRightUs == 0, "picks the time-aligned mix, delaying the left by 146 us");
    var mono1 = MonoProcessor.Render(Stereo(voice, Shift(voice, 7), 0, 0), MonoMode.BestQuality, a1.Best, 1f, rate);
    var plain1 = MonoProcessor.Render(Stereo(voice, Shift(voice, 7), 0, 0), MonoMode.MixBoth, a1.Best, 1f, rate);
    double Corr(float[] m, float[] reference, int lag)
    {
        double s = 0, e1 = 0, e2 = 0;
        for (int i = rate; i < N - 100; i++) { double x = m[2 * i], y = reference[i - lag]; s += x * y; e1 += x * x; e2 += y * y; }
        return s / Math.Sqrt(e1 * e2);
    }
    double cBest = Corr(mono1, voice, 7), cPlain = Corr(plain1, voice, 0);
    Console.WriteLine($"  likeness to the real voice: best {cBest:0.0000}, plain mix {cPlain:0.0000}");
    Check(cBest > 0.999, "aligned mono is the real voice, unchanged");
    Check(cBest > cPlain, "aligned mono is closer to the real voice than plain mix");

    // 2. One side much weaker (or nearly dead): use the good side alone.
    var a2 = MicAnalyzer.Analyze(Stereo(voice, Shift(voice, 3, 0.1f)), rate);
    Check(a2.Kind == BestKind.LeftOnly && a2.Best.WeightLeft == 1 && a2.Best.WeightRight == 0, $"weak right side: left only ({a2.Kind})");
    var a3 = MicAnalyzer.Analyze(Stereo(Shift(voice, 0, 0.0f), voice, 0.0005, 0.001), rate);
    Check(a3.Kind == BestKind.RightOnly, $"silent left: right only ({a3.Kind})");

    // 3. Out of phase: aligned mix with the right inverted, no cancelling.
    var a4 = MicAnalyzer.Analyze(Stereo(voice, Shift(voice, 0, -1f)), rate);
    Check(a4.Kind == BestKind.AlignedMix && a4.Best.WeightRight < 0 && a4.AlignedCorrelation < -0.9, $"out of phase: inverts right ({a4.Kind}, {a4.Best})");

    // 4. Same on both sides: already mono.
    var both = Stereo(voice, voice, 0, 0);
    var a5 = MicAnalyzer.Analyze(both, rate);
    Check(a5.Kind == BestKind.AlreadyMono, $"identical sides: already mono ({a5.Kind})");

    // 5. Silence.
    var a6 = MicAnalyzer.Analyze(new float[N * 2], rate);
    Check(a6.Kind == BestKind.NoSound, "silence: no sound");
    Check(MicAnalyzer.Explain(a6).Contains("Almost no sound"), "silence explained");

    // 6. Two unrelated sides (two separate mics): one channel, never a mix that blurs both.
    var a7 = MicAnalyzer.Analyze(Stereo(voice, Voice(N)), rate);
    Check(a7.Kind == BestKind.LeftOnly || a7.Kind == BestKind.RightOnly, $"unrelated sides: one channel ({a7.Kind})");

    // 7. Level matching never makes the mix too loud.
    var a8 = MicAnalyzer.Analyze(Stereo(voice, Shift(voice, 2, 0.7f)), rate);
    Check(Math.Abs(a8.Best.WeightLeft) + Math.Abs(a8.Best.WeightRight) <= 1.5 + 1e-9, $"mix weights stay sensible ({a8.Best})");
    Check(MicAnalyzer.Explain(a1).Contains("lined up in time") && MicAnalyzer.Explain(a2).Contains("left channel alone"), "explanations name the mode");

    // 8. 44.1 kHz microphone works too.
    var v44 = Voice(44100 * 5);
    var a9 = MicAnalyzer.Analyze(Stereo(v44, Shift(v44, 5)), 44100);
    Check(a9.LagSamples == 5 && a9.Kind == BestKind.AlignedMix, $"44.1 kHz: lag {a9.LagSamples}, {a9.Kind}");
}

// ----- MonoProcessor -----
{
    var p = new MonoProcessor();
    p.Configure(MonoMode.BestQuality, new BestParams(0.5, 0.5, 0, 125, true), 1f, 48000);
    Check(p.DelayLeftSamples == 0 && p.DelayRightSamples == 6, "125 us at 48 kHz is 6 samples");
    // impulse on right at 0, on left at 6: after delaying the right by 6 they meet.
    float outAt6 = 0;
    for (int i = 0; i < 20; i++) { float o = p.Process(i == 6 ? 1f : 0f, i == 0 ? 1f : 0f); if (i == 6) outAt6 = o; }
    Check(Near(outAt6, 0.9f + 0.1f * MathF.Tanh(1f)) || outAt6 > 0.9f, "delayed channels add up at the same moment");
    p.Configure(MonoMode.LeftOnly, BestParams.Untested, 1f, 48000);
    Check(Near(p.Process(0.3f, 0.7f), 0.3f), "left only through processor, no delay");
    Check(Near(MonoMixer.Mix(0.4f, 0.2f, MonoMode.BestQuality, 1f), 0.3f), "best quality before the test = mix both");
}

// ----- Settings upgrade -----
{
    var old = System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"Mode\":0,\"GainPercent\":100}")!;
    Check(old.Upgrade() && old.Mode == MonoMode.BestQuality && old.SettingsVersion == Settings.CurrentVersion, "1.0.1 Mix both moves to Best quality");
    Check(!old.Upgrade(), "upgrade runs once");
    var left = System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"Mode\":1}")!;
    Check(!left.Upgrade() && left.Mode == MonoMode.LeftOnly, "a mode the user picked stays");
    var fresh = new Settings();
    Check(fresh.Mode == MonoMode.BestQuality && !fresh.Best.Tested, "new install: Best quality, untested");
    fresh.DeviceId = "dev";
    fresh.SetBest(new BestParams(0.5, -0.6, 21, 0, true), "dev");
    var back = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(fresh))!;
    Check(back.Best == new BestParams(0.5, -0.6, 21, 0, true) && back.BestForDeviceId == "dev", "test result saved in settings");
}

// ----- Core Audio threading (the 1.0.0 Test error: IMMDevice E_NOINTERFACE) -----
{
    int t1 = AudioThread.Invoke(() => Environment.CurrentManagedThreadId);
    int t2 = await AudioThread.Run(() => Environment.CurrentManagedThreadId);
    int t3 = await Task.Run(() => AudioThread.Invoke(() => Environment.CurrentManagedThreadId));
    Check(t1 == t2 && t2 == t3 && t1 != Environment.CurrentManagedThreadId, "all audio work runs on one dedicated thread");
    Check(AudioThread.Invoke(() => AudioThread.IsCurrent), "IsCurrent true on the audio thread");
    bool threw = false; try { AudioThread.EnsureOn(); } catch (InvalidOperationException) { threw = true; }
    Check(threw, "EnsureOn refuses other threads");
    bool ok = true; try { AudioThread.Invoke(AudioThread.EnsureOn); } catch { ok = false; }
    Check(ok, "EnsureOn allows the audio thread");
    string? msg = null;
    try { await AudioThread.Run(() => { throw new Exception("boom"); }); } catch (Exception ex) { msg = ex.Message; }
    Check(msg == "boom", "errors from the audio thread reach the caller (shown in Status)");
    Check(AudioThread.Invoke(() => 7) == 7, "audio thread still works after an error");
    Check(AudioThread.Invoke(() => AudioThread.Invoke(() => 3)) == 3, "nested call does not deadlock");
}

// ----- Code check: no Core Audio object outside the audio thread -----
{
    string src = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../src"));
    if (!Directory.Exists(src)) src = Path.GetFullPath("../src");
    var coreAudio = new System.Text.RegularExpressions.Regex(@"\b(MMDevice|MMDeviceEnumerator|WasapiCapture|WasapiOut|AudioClient|NAudio\.CoreAudioApi)\b");
    var allowed = new[] { "Audio.cs", "AudioThread.cs" };
    var outside = new List<string>();
    foreach (var f in Directory.GetFiles(src, "*.cs"))
    {
        if (allowed.Contains(Path.GetFileName(f))) continue;
        var lines = File.ReadAllLines(f);
        for (int i = 0; i < lines.Length; i++)
            if (coreAudio.IsMatch(lines[i]) && !lines[i].TrimStart().StartsWith("//")) outside.Add($"{Path.GetFileName(f)}:{i + 1}: {lines[i].Trim()}");
    }
    foreach (var o in outside) Console.WriteLine("  outside audio thread: " + o);
    Check(outside.Count == 0, "no Core Audio types outside Audio.cs");

    var audio = File.ReadAllLines(Path.Combine(src, "Audio.cs"));
    var sig = new System.Text.RegularExpressions.Regex(@"^    (public |private |static |internal )*[\w<>\?\[\], ]+ \w+\(.*\)\s*(=>.*)?$");
    // 1.7.3.41 (LOW 13): this used to see only objects being made, so a Core Audio call made through a property, such as
    // session.SimpleAudioVolume or device.AudioEndpointVolume, was invisible to it. Those members exist on nothing but
    // Core Audio objects, so they are part of the same rule now.
    var make = new System.Text.RegularExpressions.Regex(@"new (MMDeviceEnumerator|WasapiCapture|WasapiOut)\(|AudioDevices\.Open\(|\.(AudioEndpointVolume|AudioSessionManager|SimpleAudioVolume|AudioSessionControl)\b|\.ActiveSessionCount\b");
    var bad = new List<string>();
    for (int i = 0; i < audio.Length; i++)
    {
        if (!make.IsMatch(audio[i])) continue;
        int j = i; while (j >= 0 && !sig.IsMatch(audio[j])) j--;
        bool guarded = false;
        // 1.7.3.40: the volume path has its own Core Audio thread, so either guard counts; the function must name one.
        for (int k = Math.Max(0, j); k < i; k++) if (audio[k].Contains("AudioThread.EnsureOn()") || audio[k].Contains("VolumeThread.EnsureOn()")) guarded = true;
        if (!guarded) bad.Add($"Audio.cs:{i + 1}: {audio[i].Trim()}");
    }
    foreach (var b in bad) Console.WriteLine("  not guarded: " + b);
    Check(bad.Count == 0, "every Core Audio object is made after its own thread's EnsureOn() (AudioThread, or VolumeThread for the volume path)");
    Check(!audio.Any(l => l.Contains("Task.Run(") || l.Contains("ThreadPool.")), "Audio.cs never hands Core Audio work to the thread pool");
    var form = File.ReadAllText(Path.Combine(src, "MainForm.cs"));
    Check(!form.Contains("Task.Run("), "the window never runs audio work on the thread pool");
    var proj = File.ReadAllText(Path.Combine(src, "MicTune.csproj"));
    Check(proj.Contains("<PublishTrimmed>false</PublishTrimmed>") && proj.Contains("<BuiltInComInteropSupport>true</BuiltInComInteropSupport>") && !proj.Contains("<PublishAot>true"), "publish keeps COM interop (no trimming, no AOT)");
    Check(proj.Contains("<Version>1.7.3.59</Version>") && proj.Contains("<FileVersion>1.7.3.59</FileVersion>"), "version 1.7.3.59");
    Check(proj.Contains("<SelfContained>true</SelfContained>") && proj.Contains("<PublishTrimmed>false</PublishTrimmed>") && proj.Contains("<PublishAot>false</PublishAot>"), "1.6.2: self-contained, never trimmed or AOT");
    { var nsi = File.ReadAllText(Path.Combine(src, "..", "installer", "MicTune.nsi")); Check(!nsi.Contains("CheckDotnet") && !nsi.Contains("DOTNET_URL"), "Setup does not ask for .NET"); Check(!nsi.Contains("SecStartup") && !nsi.Contains("WriteRegStr HKCU \"${RUNKEY}\"") && nsi.Contains("RemoveStartupEntries") && nsi.Contains("EnumRegKey $R1 HKU"), "1.7.1.0: Setup has no startup page and never writes a Run entry; the uninstaller removes it"); 
      int rse = nsi.IndexOf("!macro RSE un"); string rseBody = nsi.Substring(rse, nsi.IndexOf("!macroend", rse) - rse);
      int unIf = rseBody.IndexOf("!if \"${un}\" == \"un.\"");
      Check(unIf > 0 && rseBody.IndexOf("\"SoundSetup\"") > unIf && rseBody.IndexOf("\"MonoMic\"") < unIf, "1.7.1.0: Setup and updates delete only the old Mono Mic startup entry; the SoundSetup entry is deleted only by the uninstaller");
      Check(nsi.Contains("nvdaControllerClient.dll") && nsi.Contains("NVDA-CONTROLLER-CLIENT-LICENSE.txt"), "1.7.1.0: Setup carries the NVDA controller client and its license"); }
    var hk = File.ReadAllText(Path.Combine(src, "GlobalHotkey.cs")); var spk = File.ReadAllText(Path.Combine(src, "ScreenReaderSpeech.cs")); var mm = File.ReadAllText(Path.Combine(src, "Audio.cs")); var stp = File.ReadAllText(Path.Combine(src, "Startup.cs"));
    Check(form.Contains("Startup.Sync(settings.StartWithWindows)") && form.Contains("chkStart") && form.Contains("StartMuteHotkey") && !form.Contains("RemoveStartupEntries"), "1.7.1.0: the app keeps the optional start-with-Windows entry in line with the setting at every start");
    Check(hk.Contains("RegisterHotKey") && hk.Contains("WM_HOTKEY") && hk.Contains("MOD_NOREPEAT") && !form.Contains("RegisterHotKey") && form.Contains("ProcessCmdKey") && form.Contains("Keys.Control | Keys.Alt | Keys.M"), "1.7.1.0: the mute hotkey is system-wide (RegisterHotKey), Ctrl+Alt+M mono toggle still works only inside the window");
    Check(mm.Contains("Role.Console") && mm.Contains("AudioEndpointVolume.Mute") && mm.Contains("AudioThread.EnsureOn()") && mm.Contains("!first.AudioEndpointVolume.Mute") && !mm.Contains("static bool muted"), "1.7.1.0: mute flips Windows' endpoint mute of the default microphone, reads the real state each time, on the audio thread");
    { int n = spk.IndexOf("TryNvda(job.Text)"), j = spk.IndexOf("TryJaws(job.Text)"), sp = spk.IndexOf("TrySapi(job.Text, job.Voice)"); Check(n > 0 && j > n && sp > j && spk.Contains("nvdaController_testIfRunning") && spk.Contains("nvdaController_speakText") && spk.Contains("FreedomSci.JawsApi") && spk.Contains("SAPI.SpVoice") && spk.Contains("Way.None"), "1.7.1.0: the cue goes to NVDA, then JAWS, then SAPI, then (None) the beep"); }
    Check(form.Contains("Tones.Beep(beepOn)") && form.Contains("way == ScreenReaderSpeech.Way.None") && form.Contains("\"Mic muted\"") && form.Contains("\"Mic on\"") && form.Contains("txtStatus.Text = text"), "1.7.1.0: spoken Mic muted / Mic on, beep only when nothing spoke, no second spoken copy from Status");
    Check(Hotkeys.DefaultMods == (Hotkeys.Ctrl | Hotkeys.Alt) && Hotkeys.DefaultKey == 0x79 && Hotkeys.Describe(Hotkeys.DefaultMods, Hotkeys.DefaultKey) == "Ctrl+Alt+F10" && new Settings().MuteHotkeyKey == 0x79 && new Settings().MuteHotkeyMods == 3, "1.7.1.0: default mute hotkey is Ctrl+Alt+F10");
    Check(Hotkeys.IsValid(6, 'M') && !Hotkeys.IsValid(3, 0x1B) && Hotkeys.KeyChoices.Length == 71 && Hotkeys.KeyChoices.Select(k => k.Vk).Distinct().Count() == 71, "1.7.1.0: hotkey choices are valid, with no duplicate keys");
    Check(Startup.BuildCommand(@"C:\Program Files\SoundSetup\SoundSetup.exe") == "\"C:\\Program Files\\SoundSetup\\SoundSetup.exe\" --tray --autostart" && Startup.BuildCommand("\"C:\\a b\\M.exe\"") == "\"C:\\a b\\M.exe\" --tray --autostart", "1.7.1.0: the Run entry is the full path in quotes plus --tray --autostart");
    { var ab = Startup.EnabledApprovedBytes(); Check(ab.Length == 12 && ab[0] == 2 && ab.Skip(1).All(x => x == 0), "1.7.1.0: Windows' startup switch is written as enabled (02 then zeros)"); }
    Check(new Settings().StartWithWindows && new Settings().SpeakViaScreenReader && new Settings().SapiVoice == null && System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"GainPercent\":150}")!.StartWithWindows, "1.7.1.0: defaults: start with Windows on, speak through the screen reader on, default voice; old settings files get them");
    { var prog = File.ReadAllText(Path.Combine(src, "Program.cs")); Check(prog.Contains("--autostart") && prog.Contains("Environment.CurrentDirectory"), "1.7.1.0: an autostart sets SoundSetup's own folder as the working folder"); }
    Check(File.Exists(Path.Combine(src, "..", "publish", "nvdaControllerClient.dll")) && File.ReadAllText(Path.Combine(src, "..", "publish", "NVDA-CONTROLLER-CLIENT-LICENSE.txt")).Contains("GNU LESSER GENERAL PUBLIC LICENSE") && File.ReadAllText(Path.Combine(src, "..", "publish", "NOTICE.txt")).Contains("NVDA controller client"), "1.7.1.0: the NVDA DLL, its LGPL license and the notice are in the tree");
    Check(File.ReadAllText(Path.Combine(src, "..", "build-release.sh")).Contains("nvdaControllerClient.dll"), "1.7.1.0: the build copies the NVDA DLL into Setup and the portable zip");
    { string root2 = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
      string host = File.ReadAllText(Path.Combine(root2, "apo", "MicTuneVstHost.c")), apo2 = File.ReadAllText(Path.Combine(root2, "apo", "MicTuneAPO.cpp")), mf = File.ReadAllText(Path.Combine(root2, "src", "MainForm.cs")), pg = File.ReadAllText(Path.Combine(root2, "src", "Program.cs")), ns = File.ReadAllText(Path.Combine(root2, "installer", "MicTune.nsi"));
      Check(host.Contains("static void SettleMarker(void)") && host.Contains("ConfirmCrash();") && host.Contains("g_prior = CrashCount(file)") && host.Contains("SettleMarker();   /* 1.7.2.0: it opened") && host.Contains("GetTickCount64"), "1.7.2.0: crash counter is settled once the plugin is ready, a real crash is counted by the crash filter, a counter older than the last restart is ignored");
      Check(host.IndexOf("MarkLoadStart(file);") > host.IndexOf("LoadLibraryExW(path") && host.Contains("if (g_prior >= 2)"), "1.7.2.0: the suspect-load marker starts after the slow LoadLibrary, two real crashes still block");
      Check(!host.Contains("LoudMax") && !apo2.Contains("LoudMax") && !host.Contains("loudmax") , "1.7.2.0: the VST host and filter treat every plugin file the same way (nothing is specific to LoudMax)");
      Check(mf.IndexOf("StartMuteHotkey();") < mf.IndexOf("if (!startInTray) EnsureReady();") && mf.Contains("void EnsureReady()") && mf.Contains("Startup.ElapsedMs()"), "1.7.2.0: the mute hotkey is registered before the devices are listed; a hidden start lists them later; timing lines go to start.log");
      Check(pg.Contains("Startup.Log(\"process started") && pg.Contains("autostart: SoundSetup already running, this copy exits") && pg.Contains("autostart ignored: Start with Windows is off"), "1.7.2.0: first log line at the start of Main; a second autostart copy leaves quietly; autostart obeys the setting");
      Check(ns.Contains("schtasks /Create") && ns.Contains("<LogonTrigger>") && ns.Contains("LeastPrivilege") && ns.Contains("--tray --autostart") && ns.Contains("schtasks /Delete") && ns.IndexOf("schtasks /Delete", ns.IndexOf("Section \"Uninstall\"")) > 0, "1.7.2.0: Setup creates an at-log-on task with limited rights (hidden, tray), and the uninstaller deletes it");
    }
    Check(form.Contains("SavedMicMissing") && form.Contains("ScheduleOwnMicRetry") && form.Contains("SyncOwnFilterToSettings"), "1.6.2: at start the own filter writes nothing until the saved microphone is listed");
    Check(form.Contains("DoOwnInstallAll") && form.Contains("Alt+&S") && form.Contains("string.Join(\",\", todo)") && form.Contains("EndpointHasEqualizerApo(g)"), "1.6.2: install on all microphones: one run, skips Equalizer APO microphones");
    Check(form.Contains("OwnApo.WriteEnhance(settings.Enhance, ActiveProfileGuid())") && form.Contains("OwnApo.WriteParams(settings.Voice, ActiveProfileGuid())"), "1.6.2: equalizer/compressor/S-boost and voice clean-up changes are written to the active microphone profile, so they are live");
    Check(proj.Contains("<Company>JC Fries Studio</Company>") && proj.Contains("JC Fries Studio</Copyright>") && proj.Contains("<Product>SoundSetup</Product>"), "file properties name JC Fries Studio");
    { string about = AboutInfo.Text("1.7.3.23");
      Check(about.StartsWith("SoundSetup 1.7.3.23") && about.Contains("Made by JC Fries Studio") && about.Contains("Not for sale") && about.Contains("NAudio 2.2.1") && about.Contains("NVDA controller client") && about.Contains(".NET") && about.Contains(AboutInfo.IssuesUrl) && !about.Contains("@"), "1.7.3.6: the About text itself reads right: name and version, made by JC Fries Studio, the licence line, the credits, the issues page, and no mail address"); }
    { string aboutSrc = File.ReadAllText(Path.Combine(src, "AboutInfo.cs")) + File.ReadAllText(Path.Combine(src, "Feedback.cs"));
      Check(!aboutSrc.Contains("ContactEmail") && !aboutSrc.Contains("mailto") && !aboutSrc.Contains("@gmail") && aboutSrc.Contains("OpenContact() => Open(IssuesUrl)") && aboutSrc.Contains("public const string Endpoint"), "1.7.3.6: no email address or placeholder anywhere; Contact developer opens the issues page; the feedback endpoint is the one constant"); }
    { string fb = File.ReadAllText(Path.Combine(src, "FeedbackForm.cs"));
      Check(fb.Contains("Shown += (s, e) => txtMessage.Focus()") && fb.Contains("AccessibleName = \"Your message\"") && fb.Contains("btnSend.Text = \"&Send\"") && fb.Contains("Feedback.SendAsync(txtMessage.Text, version)") && fb.Contains("speak(line, ok)") && fb.Contains("btnSend.Enabled = false") && fb.Contains("lblStatus.Text = Feedback.SendingText"), "1.7.3.6: the feedback window focuses the message box when it opens, sends in the background, blocks a second send and reads the outcome out");
      Check(Feedback.TextFor(Feedback.Result.Sent) == "Sent. Thank you." && Feedback.TextFor(Feedback.Result.Failed) == "It was not sent. Check your internet connection and try again." && Feedback.TextFor(Feedback.Result.Empty) == "Type a message first." && Feedback.TextFor(Feedback.Result.NotSetUp) == "Feedback is not set up in this build.", "1.7.3.6: the four feedback outcomes say exactly what they should, in English only");
      var empty = Feedback.SendAsync("   ", "1.7.3.14").GetAwaiter().GetResult();
      Check(empty == Feedback.Result.Empty, "1.7.3.6: a blank message is never sent");
      string body = Feedback.Body("hello", "1.7.3.14");
      Check(body.Contains("\"app\":\"SoundSetup\"") && body.Contains("\"version\":\"1.7.3.14\"") && body.Contains("\"message\":\"hello\"") && Feedback.AppName == "SoundSetup", "1.7.3.6: the post says which app it came from (app, version, message, and nothing else)");
      Check(Feedback.Endpoint == "https://formspree.io/f/mwlblkbl", "1.7.3.6: the feedback form endpoint is set and is the https Formspree form"); }
    { string about = File.ReadAllText(Path.Combine(src, "AboutInfo.cs")) + File.ReadAllText(Path.Combine(src, "AboutForm.cs"));
      Check(form.Contains("new AboutForm(ver, OpenFeedback)") && about.Contains("Made by ") && about.Contains("&Contact developer") && about.Contains("Send &feedback or make a request") && about.Contains("Close(); openFeedback();") && about.Contains("NAudio") && about.Contains("NVDA controller client") && about.Contains(".NET"), "1.7.3.6: the About window shows the version, Made by JC Fries Studio, the licence, the credits, and its feedback button opens the feedback window"); }
    // Every accelerator key in the main window is used once.
    var keys = System.Text.RegularExpressions.Regex.Matches(form, "(Text = |AddRow\\(table, )\"[^\"]*?&([A-Za-z0-9])").Select(m => char.ToUpper(m.Groups[2].Value[0])).ToList();
    var dup = keys.GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
    Console.WriteLine("  main window keys: " + string.Join(" ", keys));
    Check(dup.Count == 0 && keys.Contains('Q') && keys.Contains('P') && keys.Contains('E') && keys.Contains('N') && keys.Contains('B') && keys.Contains('F'), "main window shortcuts unique, new ones Q P E N B F");
    var ef = File.ReadAllText(Path.Combine(src, "EnhanceForm.cs"));
    var ekeys = System.Text.RegularExpressions.Regex.Matches(ef, "(Text = |Row\\(t, )\"[^\"]*?&([A-Za-z0-9])").Select(m => char.ToUpper(m.Groups[2].Value[0])).ToList();
    Console.WriteLine("  equalizer window keys: " + string.Join(" ", ekeys));
    Check(ekeys.Count == 23 && ekeys.Distinct().Count() == ekeys.Count, "equalizer window shortcuts unique (23, the two preset buttons added)");
    var audioText = File.ReadAllText(Path.Combine(src, "Audio.cs"));
    Check(!audioText.Contains("CreateIeeeFloatWaveFormat(48000") && !audioText.Contains("WaveFormat(44100") && !audioText.Contains("16,"), "test and cable keep the mic's own rate, no 16-bit");
    Check(audioText.Contains("WdlResamplingSampleProvider"), "rate changes use the high quality resampler");
}
// ----- Equalizer and compressor -----
{
    const int R = 48000;
    var eqOn = EnhanceParams.Off.WithEqPreset(EqPreset.Custom) with { LowCutHz = 0, BassDb = 6, LowMidDb = -4, PresenceDb = 5, TrebleDb = -3, PreampDb = 0 };
    Check(Math.Abs(Biquad.LowShelf(120, 6, 0.7071, R).ResponseDb(20, R) - 6) < 0.3, "bass shelf +6 dB at 20 Hz");
    Check(Math.Abs(Biquad.Peak(300, -4, 1, R).ResponseDb(300, R) + 4) < 0.01, "low-mid -4 dB at 300 Hz");
    Check(Math.Abs(Biquad.Peak(3500, 5, 1, R).ResponseDb(3500, R) - 5) < 0.01, "presence +5 dB at 3500 Hz");
    Check(Math.Abs(Biquad.HighShelf(8000, -3, 0.7071, R).ResponseDb(20000, R) + 3) < 0.3, "treble shelf -3 dB at 20 kHz");
    Check(Biquad.HighPass(120, 0.7071, R).ResponseDb(30, R) < -20 && Math.Abs(Biquad.HighPass(120, 0.7071, R).ResponseDb(1000, R)) < 0.2, "low cut 120 Hz: -20 dB at 30 Hz, flat at 1 kHz");

    float[] Sine(double f, double amp, double secs) { int n = (int)(R * secs); var a = new float[n * 2]; for (int i = 0; i < n; i++) a[2 * i] = a[2 * i + 1] = (float)(amp * Math.Sin(2 * Math.PI * f * i / R)); return a; }
    double RmsDb(float[] a, int fromFrame) { double s2 = 0; int c = 0; for (int i = fromFrame * 2; i < a.Length; i += 2) { s2 += a[i] * a[i]; c++; } return 10 * Math.Log10(s2 / c + 1e-20); }
    double Peak(float[] a) => a.Max(x => Math.Abs((double)x));

    var tone = Sine(3500, 0.1, 1);
    var outPres = Enhancer.Render(tone, eqOn, R);
    Check(Math.Abs(RmsDb(outPres, R / 2) - RmsDb(tone, R / 2) - 5) < 0.5, "Enhancer: 3500 Hz tone comes out about 5 dB louder");
    Check(Enhancer.Render(tone, EnhanceParams.Off, R).SequenceEqual(tone), "everything off: sound passes untouched");

    // Natural preset is off, presets fill values
    var clear = EnhanceParams.Off.WithEqPreset(EqPreset.ClearVoice);
    Check(clear.EqOn && clear.LowCutHz == 0 && clear.PresenceDb == 3 && clear.BassDb == 0 && !EnhanceParams.Off.WithEqPreset(EqPreset.Natural).EqOn, "1.7.3.27: Clear voice on, no low cut, Natural off");
    Check(EnhanceParams.Off.WithCompPreset(CompPreset.Medium).Ratio == 3 && EnhanceParams.Off.WithCompPreset(CompPreset.Strong).Ratio == 5, "compressor presets");

    // Compressor: loud steady tone turned down by about (in - thr)(1 - 1/ratio)
    var comp = EnhanceParams.Off.WithCompPreset(CompPreset.Custom) with { ThresholdDb = -30, Ratio = 4, AttackMs = 5, ReleaseMs = 100, MakeupDb = 0 };
    var loud = Sine(1000, 0.5, 1.5); // peak -6 dBFS
    var compOut = Enhancer.Render(loud, comp, R);
    double drop = 20 * Math.Log10(0.5) - 20 * Math.Log10(compOut.Skip(R * 2).Max(x => Math.Abs((double)x)));
    Console.WriteLine($"  compressor: {drop:0.0} dB turned down (expected about 18)");
    Check(Math.Abs(drop - 18) < 1.5, "compressor -30 dB 4:1 turns a -6 dB tone down about 18 dB");
    var quiet = Sine(1000, 0.005, 1); // -46 dBFS, far below threshold
    Check(Math.Abs(RmsDb(Enhancer.Render(quiet, comp, R), R / 2) - RmsDb(quiet, R / 2)) < 0.1, "compressor leaves quiet sound alone");
    Check(Math.Abs(Dynamics.GainComputer(-10, -20, 2) + 5) < 1e-4 && Dynamics.GainComputer(-40, -20, 2) == 0, "compressor curve");

    // No clipping: big boost on a loud tone never goes over -1 dBFS
    var hot = EnhanceParams.Off.WithEqPreset(EqPreset.Custom) with { BassDb = 12, LowMidDb = 12, PresenceDb = 12, TrebleDb = 12, PreampDb = 12 };
    hot = hot.WithCompPreset(CompPreset.Custom) with { MakeupDb = 24, ThresholdDb = 0, Ratio = 1 };
    double pk = new[] { 100.0, 300, 3500, 9000 }.Max(f => Peak(Enhancer.Render(Sine(f, 0.9, 0.5), hot, R)));
    Console.WriteLine($"  loudest sample with everything at maximum: {20 * Math.Log10(pk):0.00} dBFS");
    Check(pk <= 0.8913, "safety limiter: never louder than -1 dBFS");

    // ----- S-boost (1.2.3) -----
    {
        var sbOff = EnhanceParams.Off;
        var sbOn = EnhanceParams.Off.WithSBoostPreset(SBoostPreset.Normal);
        // a quiet voice body at 200 Hz with a 6 kHz "s" burst in the second half of every 0.5 s
        float[] Voice(bool s6k) { var o = new float[R * 2 * 2]; for (int i = 0; i < R * 2; i++) { double t = i / (double)R; double v = 0.2 * Math.Sin(2 * Math.PI * 200 * t); if (s6k && (i / (R / 4)) % 2 == 1) v += 0.03 * Math.Sin(2 * Math.PI * 6000 * t); o[2 * i] = o[2 * i + 1] = (float)v; } return o; }
        var withS = Voice(true); var noS = Voice(false);
        double Band(float[] x, int from, int to) { double sum = 0; for (int i = from; i < to; i++) sum += x[2 * i] * x[2 * i]; return 10 * Math.Log10(sum / (to - from) + 1e-20); }
        var oOn = Enhancer.Render(withS, sbOn, R); var oOff = Enhancer.Render(withS, sbOff, R);
        // second burst: frames R/4*3 .. R/4*4 of the first second, measured late in the burst
        int b0 = 3 * R / 4 - 0, b1 = R;
        double Tone6k(float[] x, int from, int to) { double re = 0, im = 0; for (int i = from; i < to; i++) { double w = 2 * Math.PI * 6000 * i / R; re += x[2 * i] * Math.Cos(w); im += x[2 * i] * Math.Sin(w); } return 20 * Math.Log10(Math.Sqrt(re * re + im * im) / (to - from) * 2 + 1e-12); }
        double gainS = Tone6k(oOn, b0 + R / 10, b1) - Tone6k(oOff, b0 + R / 10, b1);
        Console.WriteLine($"  s-boost Normal: the 6 kHz part of an S goes up {gainS:0.0} dB");
        Check(gainS > 2.0 && gainS < 6.5, "s-boost lifts an S burst");
        var oNo = Enhancer.Render(noS, sbOn, R);
        Check(Math.Abs(Band(oNo, R / 2, R * 2) - Band(noS, R / 2, R * 2)) < 0.1, "s-boost leaves a voice without S alone");
        Check(Enhancer.Render(withS, EnhanceParams.Off.WithSBoostPreset(SBoostPreset.Off), R).SequenceEqual(withS), "s-boost Off: sound passes untouched");
        var vv = ApoSetup.EnhanceValues(sbOn).ToDictionary(v => v.name, v => v.value);
        Check(vv["SBoostOn"] == 1 && vv["SBoost"] == 100060 && vv["SBoostFreq"] == 6000 && vv["SBoostSens"] == 99820 && vv["SBoostRelease"] == 35, "s-boost registry values encoded (Normal: 100060, 6000, 99820, 35)");
        var vo = ApoSetup.EnhanceValues(sbOff).ToDictionary(v => v.name, v => v.value);
        Check(vo["SBoostOn"] == 0, "s-boost Off writes SBoostOn 0");
        foreach (SBoostPreset sp in Enum.GetValues<SBoostPreset>())
        {
            var pp = EnhanceParams.Off.WithSBoostPreset(sp);
            Check(pp == pp.Clamped() && (sp == SBoostPreset.Off || sp == SBoostPreset.Custom || (pp.SBoostOn && pp.SBoostDb >= 0 && pp.SBoostDb <= 12)), "s-boost preset " + sp + " is inside the allowed ranges");
        }
        Check(EnhanceParams.Off.WithSBoostPreset(SBoostPreset.Normal) is { SBoostDb: 6, SBoostFreqHz: 6000, SBoostSensDb: -18, SBoostReleaseMs: 35 }, "Normal is the 1.2.2 default");
        Check((sbOn with { SBoostDb = 99, SBoostFreqHz = 1, SBoostSensDb = 5, SBoostReleaseMs = 1 }).Clamped() is { SBoostDb: 12, SBoostFreqHz: 3000, SBoostSensDb: -2, SBoostReleaseMs: 5 }, "s-boost values clamped");
        var back2 = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(new Settings { Enhance = EnhanceParams.Off.WithSBoostPreset(SBoostPreset.TinnyMic) }))!;
        Check(back2.SBoostPreset == SBoostPreset.TinnyMic && back2.Enhance.SBoostFreqHz == 5000, "settings file keeps s-boost");
        var from122 = System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"Enabled\":true,\"SettingsVersion\":3}")!;
        Check(from122.Enhance.SBoost == SBoostPreset.Normal && from122.Enhance.SBoostDb == 6, "settings from 1.2.2 (no s-boost fields): Normal, same as before");
    }

    // Settings round trip and clamping
    var st = new Settings();
    st.Enhance = clear.WithCompPreset(CompPreset.Gentle).WithSBoostPreset(SBoostPreset.WeakMic);
    Check(st.Enhance == clear.WithCompPreset(CompPreset.Gentle).WithSBoostPreset(SBoostPreset.WeakMic).Clamped() && st.EqPreset == EqPreset.ClearVoice && st.CompPreset == CompPreset.Gentle, "settings keep equalizer and compressor");
    var json = System.Text.Json.JsonSerializer.Serialize(st);
    var back = System.Text.Json.JsonSerializer.Deserialize<Settings>(json)!;
    Check(back.Enhance == st.Enhance, "settings file keeps equalizer and compressor");
    var old102 = System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"Enabled\":true,\"Mode\":4,\"GainPercent\":120,\"SettingsVersion\":2}")!;
    old102.Upgrade();
    Check(old102.Enabled && old102.GainPercent == 120 && old102.Enhance == EnhanceParams.Off.WithSBoostPreset(SBoostPreset.Normal).Clamped() && old102.SettingsVersion == Settings.CurrentVersion && old102.FirstRunOf110, "1.0.2 settings kept, equalizer and compressor start off, s-boost Normal as in 1.2.2");
    Check((st.Enhance with { BassDb = 50, Ratio = 0 }).Clamped() is var cl && cl.BassDb == 12 && cl.Ratio == 1, "values clamped");

    // Registry values: tenths with offset
    var vals = ApoSetup.EnhanceValues(clear.WithCompPreset(CompPreset.Medium)).ToDictionary(v => v.name, v => v.value);
    Check(vals["EqOn"] == 1 && vals["CompOn"] == 1 && vals["EqPresence"] == 100030 && vals["EqPreamp"] == 99990 && vals["CompThreshold"] == 99780 && vals["CompRatio"] == 100030 && vals["EqLowCut"] == 0, "1.7.3.27: registry values encoded, and the preset writes no low cut");
    var eqOnly = ApoSetup.EnhanceValues(clear).ToDictionary(v => v.name, v => v.value);
    Check(eqOnly["CompOn"] == 0 && eqOnly["Stages"] == 7, "equalizer only: compressor off, and the stage mask is written as 7");
    Check(ApoSetup.EnhanceValues(EnhanceParams.Off).All(v => v.name.EndsWith("On") ? v.value == 0 : true), "everything off: all switches 0");
    Check(ApoSetup.DecodeTenths(ApoSetup.EncodeTenths(-22.5)) == -22.5, "tenths round trip");

    // 1.1.1: no crackle. A clean 440 Hz tone at several levels, every compressor preset, with and without the equalizer:
    // the harmonics the processing adds (distortion) stay tiny. In 1.1.0 the per-sample compressor made several percent.
    double Thd(float[] a, double f0)
    {
        int n = R; int from = a.Length / 2 - n; // last second
        double Mag(double f) { double re = 0, im = 0; for (int i = 0; i < n; i++) { double w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n); double v = a[2 * (from + i)] * w; double ph = 2 * Math.PI * f * i / R; re += v * Math.Cos(ph); im -= v * Math.Sin(ph); } return Math.Sqrt(re * re + im * im); }
        double fund = Mag(f0), h = 0; for (int k = 2; k <= 8; k++) { double m = Mag(k * f0); h += m * m; }
        return 100 * Math.Sqrt(h) / fund;
    }
    double worst = 0; string worstName = "";
    foreach (var cp in new[] { CompPreset.Gentle, CompPreset.Medium, CompPreset.Strong })
        foreach (var ep in new[] { EqPreset.Natural, EqPreset.ClearVoice })
            foreach (var amp in new[] { 0.05, 0.3, 0.9 })
            {
                var e = EnhanceParams.Off.WithEqPreset(ep).WithCompPreset(cp);
                double d = Thd(Enhancer.Render(Sine(440, amp, 2), e, R), 440);
                if (d > worst) { worst = d; worstName = $"{cp} {ep} level {amp}"; }
            }
    Console.WriteLine($"  most distortion over all compressor presets: {worst:0.000}% ({worstName})");
    Check(worst < 0.5, "no crackle: every compressor preset adds less than 0.5% distortion to a clean tone");

    // Equalizer is audible: Clear voice changes the sound of a voice-like mix of tones by more than 1.5 dB somewhere.
    {
        var lowTone = Sine(150, 0.1, 1); var presTone = Sine(3500, 0.1, 1);
        var cv = EnhanceParams.Off.WithEqPreset(EqPreset.ClearVoice);
        double dLow = RmsDb(Enhancer.Render(lowTone, cv, R), R / 2) - RmsDb(lowTone, R / 2);
        double dPres = RmsDb(Enhancer.Render(presTone, cv, R), R / 2) - RmsDb(presTone, R / 2);
        Console.WriteLine($"  Clear voice: 150 Hz {dLow:+0.0;-0.0} dB, 3500 Hz {dPres:+0.0;-0.0} dB");
        Check(dPres - dLow > 1.5 && dPres - dLow < 6, "Clear voice: clearly heard, but subtle (presence 1.5 to 6 dB above the low end)");
        var nat = Enhancer.Render(presTone, EnhanceParams.Off.WithEqPreset(EqPreset.Natural), R);
        Check(nat.SequenceEqual(presTone), "Natural: the sound passes completely untouched");
    }

    // Changing settings while sound runs: no jump bigger than the tone itself makes (no click).
    {
        var en = new Enhancer();
        var a = EnhanceParams.Off.WithEqPreset(EqPreset.Natural);
        var b = EnhanceParams.Off.WithEqPreset(EqPreset.RadioVoice).WithCompPreset(CompPreset.Strong);
        en.Configure(a, R);
        double maxStep = 0, toneStep = 2 * Math.PI * 1000 / R * 0.3 * 1.6;
        float prev = 0;
        for (int i = 0; i < R; i++)
        {
            if (i == R / 4) en.Configure(b, R);
            if (i == R / 2) en.Configure(a, R);
            if (i == 3 * R / 4) en.Configure(b with { BassDb = -6, PresenceDb = 6 }, R);
            float y = en.Process((float)(0.3 * Math.Sin(2 * Math.PI * 1000 * i / R)));
            if (i > 200) maxStep = Math.Max(maxStep, Math.Abs(y - prev));
            prev = y;
        }
        Console.WriteLine($"  biggest sample-to-sample step while switching presets: {maxStep:0.0000} (a 1 kHz tone alone: up to {toneStep:0.0000})");
        Check(maxStep <= toneStep, "switching presets while you talk: no click");
    }

    // The C plugin (mm_chain.h: what Equalizer APO runs) and the C# code (what the Test and the Virtual cable run) give the same samples.
    var refExe = Path.Combine(FindUp("plugin"), "dyn_reference");
    if (File.Exists(refExe))
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string Args(EnhanceParams e) => string.Join(" ", new object[] { e.EqOn ? 1 : 0, e.LowCutHz, e.BassDb, e.LowMidDb, e.PresenceDb, e.TrebleDb, e.PreampDb,
            e.CompOn ? 1 : 0, e.ThresholdDb, e.Ratio, e.AttackMs, e.ReleaseMs, e.MakeupDb, 0 }.Select(o => Convert.ToString(o, inv)));
        string SArgs(EnhanceParams e) => string.Join(" ", new object[] { e.SBoostOn ? 1 : 0, e.SBoostDb, e.SBoostFreqHz, e.SBoostSensDb, e.SBoostReleaseMs }.Select(o => Convert.ToString(o, inv)));
        var input = Sine(1000, 0.6, 1).Select((x, i) => (i / 2) % 24000 < 12000 ? x * 0.05f : x).ToArray();
        for (int i = 0; i < input.Length; i += 2) { float v = input[i] + 0.2f * (float)Math.Sin(2 * Math.PI * 180 * (i / 2) / R); if ((i / 2 / 6000) % 2 == 1) v += 0.04f * (float)Math.Sin(2 * Math.PI * 6000 * (i / 2) / R); input[i] = input[i + 1] = v; }
        var cases = new (string name, EnhanceParams a, EnhanceParams? b)[] {
            ("Medium only", EnhanceParams.Off.WithCompPreset(CompPreset.Medium), null),
            ("Clear voice + Medium", EnhanceParams.Off.WithEqPreset(EqPreset.ClearVoice).WithCompPreset(CompPreset.Medium), null),
            ("Radio voice + Strong", EnhanceParams.Off.WithEqPreset(EqPreset.RadioVoice).WithCompPreset(CompPreset.Strong), null),
            ("Warm, no compressor", EnhanceParams.Off.WithEqPreset(EqPreset.Warm), null),
            ("S-boost Normal only", EnhanceParams.Off.WithSBoostPreset(SBoostPreset.Normal), null),
            ("Clear voice + Medium + S-boost Weak mic", EnhanceParams.Off.WithEqPreset(EqPreset.ClearVoice).WithCompPreset(CompPreset.Medium).WithSBoostPreset(SBoostPreset.WeakMic), null),
            ("S-boost Tinny to Strong switch", EnhanceParams.Off.WithSBoostPreset(SBoostPreset.TinnyMic), EnhanceParams.Off.WithSBoostPreset(SBoostPreset.Strong)),
            ("switch Natural to Clear voice + Gentle", EnhanceParams.Off, EnhanceParams.Off.WithEqPreset(EqPreset.ClearVoice).WithCompPreset(CompPreset.Gentle)),
        };
        foreach (var (name, ea, eb) in cases)
        {
            int sw = 20000;
            string cargs = "48000 " + Args(ea.Clamped()) + (eb != null ? $" {sw} " + Args(eb.Clamped()) : "")
                + " " + SArgs(ea.Clamped()) + (eb != null ? " " + SArgs(eb.Clamped()) : "");
            var psi = new System.Diagnostics.ProcessStartInfo(refExe, cargs) { RedirectStandardInput = true, RedirectStandardOutput = true };
            var proc = System.Diagnostics.Process.Start(psi)!;
            var bytes = new byte[input.Length * 4]; Buffer.BlockCopy(input, 0, bytes, 0, bytes.Length);
            var readTask = Task.Run(() => { var ms = new MemoryStream(); proc.StandardOutput.BaseStream.CopyTo(ms); return ms.ToArray(); });
            proc.StandardInput.BaseStream.Write(bytes); proc.StandardInput.Close();
            var outBytes = readTask.Result; proc.WaitForExit();
            var cOut = new float[outBytes.Length / 4]; Buffer.BlockCopy(outBytes, 0, cOut, 0, outBytes.Length);
            var en = new Enhancer(); en.Configure(ea, R);
            double maxDiff = 0;
            for (int i = 0; i < input.Length / 2 && 2 * i < cOut.Length; i++)
            {
                if (eb != null && i == sw) en.Configure(eb, R);
                float y = en.Process(input[2 * i]);
                maxDiff = Math.Max(maxDiff, Math.Abs(y - cOut[2 * i]));
            }
            Console.WriteLine($"  C plugin vs C#, {name}: largest difference {maxDiff:E2}");
            Check(cOut.Length == input.Length && maxDiff < 1e-4, $"C plugin and the app's Test give the same sound ({name})");
        }
    }
    else Check(false, "plugin/dyn_reference built for the comparison test");

    // The plugin never touches the registry on the sound thread: the registry is only read in read_settings, called from the helper thread.
    {
        string pc = File.ReadAllText(Path.Combine(FindUp("plugin"), "MicTuneDynamics.c"));
        int procStart = pc.IndexOf("static void run(");
        string procBody = pc.Substring(procStart, pc.IndexOf("\n}\n", procStart) - procStart);
        int ts = pc.IndexOf("static void take_settings(");
        string take = pc.Substring(ts, pc.IndexOf("\n}\n", ts) - ts);
        Check(procStart > 0 && !procBody.Contains("Reg") && !procBody.Contains("read_settings") && !take.Contains("Reg"), "plugin sound thread never reads the registry");
        Check(pc.Contains("RegNotifyChangeKeyValue") && pc.Contains("CreateThread"), "plugin watches its settings on its own helper thread");
    }
}

string FindUp(string name) { var d = new DirectoryInfo(AppContext.BaseDirectory); while (d != null && !Directory.Exists(Path.Combine(d.FullName, name))) d = d.Parent; return d == null ? name : Path.Combine(d.FullName, name); }


// ----- 1.2.0: renamed from Mono Mic -----
{
    string monoMicCfg = "# Mono Mic start (keep these lines first)\r\nInclude: MonoMic.txt\r\n# Lines below this block are for speakers only, so they never change the microphone.\r\nStage: pre-mix\r\n# Mono Mic end\r\nPreamp: -6 dB\r\nInclude: example.txt\r\n";
    string moved = ApoSetup.MigrateMainConfigText(monoMicCfg);
    Check(!moved.Contains("MonoMic") && !moved.Contains("Mono Mic") && moved.StartsWith(ApoSetup.BlockStart) && moved.Contains(ApoSetup.IncludeLine), "rename: config.txt gets the SoundSetup block, the Mono Mic block is gone");
    Check(moved.Split('\n').Count(l => l.Trim().StartsWith("Include: M")) == 1, "rename: only one microphone include, so no double processing");
    Check(moved.Contains("Preamp: -6 dB") && moved.Contains("Include: example.txt"), "rename: the user's own lines stay");
    Check(ApoSetup.MainConfigIsClean(moved), "rename: moved config.txt counts as clean");
    string both = ApoSetup.PatchMainConfig("") + "Include: MonoMic.txt\r\n";
    Check(!ApoSetup.MainConfigIsClean(both), "a leftover Include: MonoMic.txt is not clean (would process twice)");
    Check(!ApoSetup.StripSoundSetup(both).Contains("Include:"), "remove also takes away an old Mono Mic include");
    string oldOnly = "Include: MonoMic.txt\r\nPreamp: -3 dB\r\n";
    Check(ApoSetup.StripSoundSetup(oldOnly).Trim() == "Preamp: -3 dB", "1.0.0-style Mono Mic line removed");
    Check(ApoSetup.ConfigVersionOf("# Mono Mic config version 4\n") == 4, "a Mono Mic config version is still read");

    string tmp = Path.Combine(Path.GetTempPath(), "mictune-test-" + Guid.NewGuid().ToString("N"));
    string oldDir = Path.Combine(tmp, "MonoMic"), newDir = Path.Combine(tmp, "SoundSetup");
    Directory.CreateDirectory(oldDir);
    File.WriteAllText(Path.Combine(oldDir, "settings.json"), "{\"GainPercent\":180,\"HotkeyEnabled\":true}");
    Check(Settings.MigrateFromMonoMic(newDir, oldDir) && File.ReadAllText(Path.Combine(newDir, "settings.json")).Contains("180"), "settings copied from %APPDATA%\\MonoMic");
    File.WriteAllText(Path.Combine(oldDir, "settings.json"), "{\"GainPercent\":90}");
    Check(!Settings.MigrateFromMonoMic(newDir, oldDir) && File.ReadAllText(Path.Combine(newDir, "settings.json")).Contains("180"), "settings copied only once, SoundSetup's own are never overwritten");
    Check(File.Exists(Path.Combine(oldDir, "settings.json")), "the old Mono Mic settings file is left in place");
    Check(!Settings.MigrateFromMonoMic(Path.Combine(tmp, "x"), Path.Combine(tmp, "none")), "no Mono Mic settings: nothing to copy");
    Directory.Delete(tmp, true);

    string src = string.Join("\n", Directory.GetFiles(FindUp("src"), "*.cs").Select(File.ReadAllText));
    string nsi = File.ReadAllText(Path.Combine(FindUp("installer"), "MicTune.nsi"));
    Check(src.Contains("Made by ") && src.Contains("https://github.com/JC-Fries-Studio/MicTune/issues") && !src.Contains("ContactEmail") && !src.Contains("mailto:"), "1.7.3.6: the About text names JC Fries Studio, links the issues page, and no mail address or mailto link appears anywhere in the app");
    { string all = src + string.Join("\n", Directory.GetFiles(FindUp("apo"), "*.cpp").Select(File.ReadAllText)) + File.ReadAllText(Path.Combine(FindUp("src"), "..", "NOTICE.txt")) + File.ReadAllText(Path.Combine(FindUp("src"), "..", "publish", "LICENSES.txt"));
      Check(!all.Contains("John Carlo") && !all.Contains("Rayo"), "1.7.3.0: no person's name in the app, the filter, the notice or the licences (the maker is JC Fries Studio)"); }
    Check(nsi.Contains("JCFriesStudio.MonoMic") && nsi.Contains("--migrate-monomic") && nsi.Contains("DeleteRegValue HKCU \"${RUNKEY}\" \"MonoMic\""), "installer removes Mono Mic, its startup entry, and moves its setup");

    // 1.7.3.9: the product is SoundSetup. These checks hold the rename together: what changed, what must not, and the
    // migration that brings his settings across.
    {
        Check(AboutInfo.AppName == "SoundSetup" && AboutInfo.Text("1.7.3.9").StartsWith("SoundSetup 1.7.3.9") && !AboutInfo.Text("1.7.3.9").Replace("MicTuneAPO.dll", "").Replace(AboutInfo.IssuesUrl, "").Contains("MicTune"), "1.7.3.9: the app calls itself SoundSetup everywhere it speaks, and never MicTune");
        Check(Settings.Folder.EndsWith("SoundSetup") && Settings.RenamedFromFolder.EndsWith("MicTune") && Settings.LegacyFolder.EndsWith("MonoMic"), "1.7.3.9: settings live in %APPDATA%\\SoundSetup, copied from MicTune, with Mono Mic as the older fallback");
        Check(Startup.ValueName == "SoundSetup" && Startup.OldValueName == "MicTune" && Startup.BuildCommand(@"C:\Program Files\SoundSetup\SoundSetup.exe").StartsWith("\"C:\\Program Files\\SoundSetup\\SoundSetup.exe\" --tray"), "1.7.3.9: the start-with-Windows entry is named SoundSetup, and the old MicTune value name is known so it can be removed");
        string proj2 = File.ReadAllText(Path.Combine(FindUp("src"), "MicTune.csproj"));
        Check(proj2.Contains("<AssemblyName>SoundSetup</AssemblyName>") && proj2.Contains("<RootNamespace>SoundSetup</RootNamespace>") && proj2.Contains("<Product>SoundSetup</Product>"), "1.7.3.9: the program is built as SoundSetup.exe, in the SoundSetup namespace, with SoundSetup as its product name");
        Check(nsi.Contains("!define APPNAME \"SoundSetup\"") && nsi.Contains("!define EXE \"SoundSetup.exe\"") && nsi.Contains("!define RENAMEDFROM \"MicTune\""), "1.7.3.9: Setup installs SoundSetup.exe and knows the old name");
        // What must not change: the registered filter, its state, and the entry that makes an update an update.
        Check(nsi.Contains("JCFriesStudio.MicTune") && !nsi.Contains("JCFriesStudio.SoundSetup") && nsi.Contains("!define UNINSTKEY \"Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\JCFriesStudio.MicTune\""), "1.7.3.9: the uninstall entry keeps its old identity, so an update replaces this install instead of adding a second app");
        Check(OwnApo.DllFileName == "MicTuneAPO.dll" && ApoSetup.RegPath == @"SOFTWARE\JCFriesStudio\MicTune" && nsi.Contains("MicTuneAPO.dll"), "1.7.3.9: the registered microphone filter and its settings keep their old names on purpose, so an existing install keeps working");
        Check(nsi.Contains("Delete \"$INSTDIR\\${RENAMEDFROM}.exe\"") && nsi.Contains("DeleteRegValue HKCU \"${RUNKEY}\" \"${RENAMEDFROM}\"") && nsi.Contains("schtasks /Delete /TN \"${RENAMEDTASK}\" /F"), "1.7.3.9: Setup removes the old program, its start-with-Windows entry and its logon task, so the old name leaves nothing behind");
        Check(src.Contains("RemoveName(OldValueName)"), "1.7.3.9: the app clears the old Run value itself as well, in case Setup never ran");
        Check(File.Exists(Path.Combine(FindUp("src"), "..", "releases", "RELEASE-NOTES-1.7.3.9.md")), "1.7.3.9: the release notes exist");

    // 1.7.3.10: the About screen and the Read me describe the app as it is now, not just renamed.
    {
        string about = AboutInfo.Text("1.7.3.10");
        Check(about.Contains("Volume keys that work from any program") && about.Contains("Windows+F3") && about.Contains("Ctrl+Windows+F3") && about.Contains("Hold one to keep going") && about.Contains("Keyboard shortcuts window, Alt+0"), "1.7.3.10: the About screen names the volume keys for the app in front and the main output, holding a key, and the Keyboard shortcuts window");
        Check(about.Contains("Made by JC Fries Studio") && about.Contains("The SoundSetup License") && about.Contains("NAudio 2.2.1") && about.Contains("NVDA controller client") && about.Contains(".NET") && about.Contains("MicTuneAPO.dll is SoundSetup's own code") && about.Contains(AboutInfo.IssuesUrl), "1.7.3.10: the About screen still has the maker, the licence line, the credits and the issues page, with the filter named honestly");
        string readme = File.ReadAllText(Path.Combine(FindUp("src"), "..", "publish", "README.txt"));
        Check(readme.Contains("VOLUME KEYS (FROM ANY PROGRAM)") && readme.Contains("Windows+F3 louder and Windows+F2 quieter") && readme.Contains("Ctrl+Windows+F3 louder") && readme.Contains("after 250 ms it steps every 40 ms") && readme.Contains("A single tap is still exactly one percent"), "1.7.3.10: the Read me documents the volume keys and the hold-to-repeat timing as they are now");
        Check(readme.Contains("Alt+0 Keyboard shortcuts") && readme.Contains("Alt+W Start SoundSetup with Windows") && readme.Contains("Alt+J Install own mic filter") && readme.Contains("Alt+S Install own mic filter on all plugged-in microphones") && readme.Contains("Alt+Y Remove own mic filter") && readme.Contains("Alt+4 Mute or unmute the microphone now") && !readme.Contains("Mute hotkey: key list"), "1.7.3.10: the shortcut list matches the app, including Alt+0, the mute keys and Alt+J, Alt+S and Alt+Y");
        Check(!readme.Contains("SoundSetup does not start with Windows") && readme.Contains("SoundSetup can start with Windows, hidden in the notification area") && readme.Contains("untick \"Start SoundSetup with Windows, hidden in the tray\" (Alt+W)"), "1.7.3.10: the Read me says SoundSetup does start with Windows, on by default, which is what the app and Setup do");
        Check(!readme.Contains("Set up Equalizer APO for this microphone") && !readme.Contains("Remove Equalizer APO setup\" (Alt+R)") && readme.Contains("Remove own mic filter and restore the microphone\" (Alt+Y)"), "1.7.3.10: the stale Equalizer APO shortcut wording is gone");
        Check(readme.Contains("INSTALLING OVER MONO MIC OR MICTUNE") && readme.Contains("Since 1.7.3.15 the program lives in C:\\Program Files\\SoundSetup") && readme.Contains("reads the old folder from the uninstall entry") && readme.Contains("You keep one app") && readme.Contains("keeps that folder and does not move it"), "1.7.3.10: the Read me explains the rename and what Setup does to the old MicTune install, including the move to the new folder");
        Check(readme.Contains("C:\\ProgramData\\SoundSetup") && readme.Contains("C:\\ProgramData\\MicTune"), "1.7.3.30: the Read me names both log folders: the app's health log in ProgramData\\SoundSetup and the filter's own log in ProgramData\\MicTune");
        string keys = File.ReadAllText(Path.Combine(FindUp("src"), "..", "docs", "SHORTCUT-KEYS.txt"));
        Check(keys.Contains("SoundSetup 1.7.3.59 - shortcut keys") && keys.Contains("Alt+0        Keyboard shortcuts") && keys.Contains("Win+F3       Louder") && keys.Contains("Ctrl+Win+F3  Louder") && keys.Contains("Ctrl+Alt+F10 Mute or unmute the microphone chosen in SoundSetup") && keys.Contains("a function key (F1 to F24) on its own"), "1.7.3.10: the shortcut keys list is current: the volume keys, the mute key, the Keyboard shortcuts window and the recording rule");
        string diag = File.ReadAllText(Path.Combine(FindUp("src"), "..", "publish", "diagnose.ps1"));
        /* 1.7.3.31: the app moved its own health log to ProgramData\SoundSetup in 1.7.3.30, so diagnose has to read two
           folders now: the filter's and the VST host's logs are still in MicTune, and the app's health log is in
           SoundSetup. The old form of this check said "never SoundSetup", which was right only while the app wrote its
           log into MicTune. */
        Check(diag.Contains("ProgramData\\MicTune\\apo-load.log") && diag.Contains("ProgramData\\MicTune\\vst-host.log") && diag.Contains("ProgramData\\SoundSetup\\app-health.log"),
              "1.7.3.10: diagnose.ps1 looks in the folder the filter and the VST host really write to, and in the app's own health log folder");

    // 1.7.3.11: Setup closes a running copy before it writes anything, and never leaves him with NSIS's raw
    // Abort/Retry/Ignore box for a locked file.
    {
        string closeFn = nsi.Substring(nsi.IndexOf("Function CloseSoundSetup"), nsi.IndexOf("!macro CheckOneWritable") - nsi.IndexOf("Function CloseSoundSetup"));
        Check(closeFn.Contains("taskkill /IM ${EXE}'") && closeFn.Contains("taskkill /IM ${EXE} /F'") && closeFn.Contains("taskkill /IM ${RENAMEDFROM}.exe'") && closeFn.Contains("taskkill /IM ${RENAMEDFROM}.exe /F'"), "1.7.3.11: Setup asks the running copy to close and only then forces it, for the new name and the old MicTune name alike");
        Check(closeFn.IndexOf("taskkill /IM ${EXE}'") < closeFn.IndexOf("taskkill /IM ${EXE} /F'") && closeFn.Contains("Sleep 1500"), "1.7.3.11: the polite close comes first, then a wait, then the forced one");
        Check(closeFn.Contains("taskkill /IM MicTuneVstHost.exe /F") && closeFn.Contains("taskkill /IM ${OLDEXE} /F"), "1.7.3.11: the VST host and Mono Mic are closed too, because each can hold a file open");
        int callClose = nsi.IndexOf("Call CloseSoundSetup"), callCheck = nsi.IndexOf("Call CheckFilesWritable"), firstCopy = nsi.IndexOf("File \"${SRCDIR}\\${EXE}\"");
        Check(callClose > 0 && callCheck > callClose && firstCopy > callCheck, "1.7.3.11: the close and the writability check both run before the first file is copied");
        int chkAt = nsi.IndexOf("!macro CheckOneWritable"), chkEnd = nsi.IndexOf("FunctionEnd", nsi.IndexOf("Function CheckFilesWritable"));
        string checkFn = nsi.Substring(chkAt, chkEnd - chkAt);
        Check(checkFn.Contains("nvdaControllerClient.dll") && checkFn.Contains("$INSTDIR\\${EXE}") && checkFn.Contains("Uninstall SoundSetup.exe") && checkFn.Contains("FileOpen") && checkFn.Contains("Abort"), "1.7.3.11: the files a running SoundSetup holds are tested for writability first, and a locked one stops Setup");
        Check(checkFn.Contains("MessageBox MB_OK|MB_ICONSTOP") && checkFn.Contains("Close SoundSetup from the notification area") && checkFn.Contains("Nothing has been changed yet"), "1.7.3.11: a locked file is named, with what to close, instead of NSIS's own Abort/Retry/Ignore box");
        Check(nsi.Contains("SetOverwrite try") && nsi.Contains("MessageBox MB_OK|MB_ICONSTOP \"Setup could not write SoundSetup.exe"), "1.7.3.11: even the program file copy fails with a plain sentence, not the raw NSIS error");
        Check(nsi.Contains("leave Open SoundSetup now ticked to start it again") && nsi.Contains("DetailPrint \"Closed a running copy"), "1.7.3.11: the last page says a running copy was closed and offers to start it again, and the install log records whether one was closed");
        string unsec2 = nsi.Substring(nsi.IndexOf("Section \"Uninstall\""));
        Check(unsec2.Contains("taskkill /IM ${EXE} /F") && unsec2.Contains("taskkill /IM ${RENAMEDFROM}.exe /F") && unsec2.Contains("taskkill /IM MicTuneVstHost.exe /F"), "1.7.3.11: the uninstaller closes both names and the VST host as well");

    // 1.7.3.12: one place to set a key, and a button that reaches it from the main window.
    {
        string form5 = File.ReadAllText(Path.Combine(FindUp("src"), "MainForm.cs"));
        Check(!form5.Contains("cmbMuteMods") && !form5.Contains("cmbMuteKey") && !form5.Contains("MuteHotkeyChanged"), "1.7.3.12: the main window no longer has its own mute hotkey lists, so a key is set in one place only");
        Check(form5.Contains("btnHotkeys.Text = \"Keyboard shortcuts (Alt+0)\"") && form5.Contains("btnHotkeys.AccessibleName = \"Keyboard shortcuts\"") && form5.Contains("btnHotkeys.AccessibleDescription") && form5.Contains("btnHotkeys.Click += (s, e) => OpenHotkeys()"), "1.7.3.12: the main window has a Keyboard shortcuts button, named and described for a screen reader, with its key in the text");
        Check(form5.Contains("buttons.Controls.Add(btnHotkeys)") && form5.IndexOf("buttons.Controls.Add(btnHide)") < form5.IndexOf("buttons.Controls.Add(btnHotkeys)") && form5.IndexOf("buttons.Controls.Add(btnHotkeys)") < form5.IndexOf("buttons.Controls.Add(btnAbout)"), "1.7.3.12: the button sits with Hide to tray, Exit and About");
        Check(HotkeyActions.All.Any(a => a.Action == HotkeyAction.MuteMic) && form5.Contains("TryApplyHotkey(HotkeyAction.MuteMic") == false && form5.Contains("HotkeyAction.MuteMic => (MuteHotkeyMods, MuteHotkeyKey)") == false, "1.7.3.12: the mute key is still one of the actions the Keyboard shortcuts window sets");
        Check(new Settings().MuteHotkeyMods == (Hotkeys.Ctrl | Hotkeys.Alt) && new Settings().MuteHotkeyKey == 0x79 && HotkeyActions.Current(HotkeyAction.MuteMic, new Settings().Hotkey) == (Hotkeys.Ctrl | Hotkeys.Alt, 0x79), "1.7.3.12: the saved mute key is read straight from the settings, so a value he already has is not lost by removing the old lists");
        string readme2 = File.ReadAllText(Path.Combine(FindUp("src"), "..", "publish", "README.txt"));
        Check(readme2.Contains("The key itself is changed in the Keyboard shortcuts window") && readme2.Contains("That window is the only place a key is set") && !readme2.Contains("Mute hotkey: modifier keys list"), "1.7.3.12: the Read me says the Keyboard shortcuts window is the only place a key is set");
        string keys2 = File.ReadAllText(Path.Combine(FindUp("src"), "..", "docs", "SHORTCUT-KEYS.txt"));
        Check(!keys2.Contains("Mute hotkey: modifier keys list") && !keys2.Contains("Mute hotkey: key list") && keys2.Contains("the only place keys are set since 1.7.3.12"), "1.7.3.12: the shortcut keys list drops the old mute lists and says where the key is set now");

    // 1.7.3.14: the default device cue. The wording and the "say it once" rule are plain data; the Windows part is
    // checked in the source.
    {
        Check(DeviceCue.Text(true, "Speakers, Realtek") == "Default output: Speakers, Realtek" && DeviceCue.Text(false, "USB Microphone") == "Default microphone: USB Microphone" && DeviceCue.Text(true, "  Mic  ") == "Default output: Mic", "1.7.3.14: the cue says which device changed, in the two wordings he asked for");
        Check(!DeviceCue.WorthSaying("") && !DeviceCue.WorthSaying("   ") && DeviceCue.WorthSaying("Speakers"), "1.7.3.14: a change with no name is never spoken");
        var cue = new DeviceCueGate();
        var t0 = new DateTime(2026, 12, 12, 9, 0, 0, DateTimeKind.Utc);
        Check(cue.ShouldSay("out:abc", t0), "1.7.3.14: the first change is said");
        Check(!cue.ShouldSay("out:abc", t0.AddMilliseconds(200)) && !cue.ShouldSay("out:abc", t0.AddMilliseconds(1900)), "1.7.3.14: the same device inside two seconds is not said again, because Windows reports one change for several roles");
        Check(cue.ShouldSay("out:abc", t0.AddMilliseconds(2100)), "1.7.3.14: the same device after two seconds is a real change and is said");
        Check(cue.ShouldSay("mic:abc", t0.AddMilliseconds(2200)), "1.7.3.14: a microphone change right after an output change is said, because they are different devices");
        Check(!cue.ShouldSay("", t0.AddMilliseconds(5000)), "1.7.3.14: an empty device id is never said");
        Check(new Settings().SayDeviceChanges, "1.7.3.14: saying the default device change is on by default");
        string audio = File.ReadAllText(Path.Combine(FindUp("src"), "Audio.cs"));
        Check(audio.Contains("IMMNotificationClient") && audio.Contains("OnDefaultDeviceChanged") && audio.Contains("RegisterEndpointNotificationCallback") && audio.Contains("DeviceState newState"), "1.7.3.14: the watch uses IMMNotificationClient on the default device enumerator, with OnDefaultDeviceChanged");
        Check(audio.Contains("flow is not (DataFlow.Render or DataFlow.Capture)") && audio.Contains("bool playback = flow == DataFlow.Render"), "1.7.3.14: both the default output and the default microphone are covered, and the cue knows which one it was");
        Check(audio.Contains("public static void Suppress(TimeSpan span)") && audio.Contains("if (Suppressed) return;") && audio.Contains("cue.ShouldSay(key, DateTime.UtcNow)"), "1.7.3.14: a suppression window and the once-per-change gate are both in the watch, so the app's own changes are never spoken and one change is said once");
        Check(audio.Contains("AudioThread.Invoke(() => NameOf(defaultDeviceId))"), "1.7.3.14: the friendly name is read on the audio thread, not on the callback thread");
        string form6 = File.ReadAllText(Path.Combine(FindUp("src"), "MainForm.cs"));
        Check(form6.Contains("DeviceWatch.DefaultChanged += OnDefaultDeviceChanged") && form6.Contains("SpeakCue(DeviceCue.Text(playback, name), beepOn: false)"), "1.7.3.14: the window speaks the cue through the same path as the volume cues, so it behaves the same minimised");
        Check(form6.Contains("if (!settings.SayDeviceChanges) return;") && form6.Contains("chkSayDevice.Text = \"Say when the Windows default device changes\"") && form6.Contains("chkSayDevice.AccessibleName"), "1.7.3.14: the setting is honoured and there is a labelled checkbox for it");
        Check(form6.Contains("DeviceWatch.Suppress(TimeSpan.FromSeconds(30))") && form6.Contains("DeviceWatch.Suppress(TimeSpan.FromSeconds(10))"), "1.7.3.14: the filter install and the cable restart open the suppression window, so the app's own changes are not announced");
    }
    }
    }
    }
        // The migration itself, on a throwaway folder pair.
        string tmp2 = Path.Combine(Path.GetTempPath(), "ss-migrate-" + Guid.NewGuid().ToString("N"));
        try
        {
            string oldF = Path.Combine(tmp2, "MicTune"), newF = Path.Combine(tmp2, "SoundSetup");
            Directory.CreateDirectory(oldF);
            File.WriteAllText(Path.Combine(oldF, "settings.json"), "{\"MuteHotkeyKey\":123}");
            Check(Settings.MigrateFrom(oldF, newF) && File.Exists(Path.Combine(newF, "settings.json")), "1.7.3.9: a MicTune settings file is copied to the SoundSetup folder on the first start");
            Check(File.ReadAllText(Path.Combine(newF, "settings.json")).Contains("123"), "1.7.3.9: the migrated file is the one that was there, not a fresh default");
            File.WriteAllText(Path.Combine(newF, "settings.json"), "{\"MuteHotkeyKey\":999}");
            Check(!Settings.MigrateFrom(oldF, newF) && File.ReadAllText(Path.Combine(newF, "settings.json")).Contains("999"), "1.7.3.9: the migration runs once and never overwrites settings the new name already saved");
            Check(!Settings.MigrateFrom(Path.Combine(tmp2, "nope"), Path.Combine(tmp2, "fresh")), "1.7.3.9: with no old settings file nothing is created");
        }
        finally { try { Directory.Delete(tmp2, true); } catch { } }
        // The updater reads a release whose asset carries either name, so the rename can be completed later.
        const string P2 = "https://github.com/JC-Fries-Studio/MicTune/releases/download/v1.4.0/";
        string json2 = "{\"tag_name\":\"v1.4.0\",\"draft\":false,\"prerelease\":false,\"html_url\":\"https://github.com/JC-Fries-Studio/MicTune/releases/tag/v1.4.0\",\"body\":\"x\"," +
            "\"assets\":[{\"name\":\"SoundSetup-1.4.0-Setup.exe\",\"size\":1,\"browser_download_url\":\"" + P2 + "SoundSetup-1.4.0-Setup.exe\"}," +
            "{\"name\":\"SoundSetup-1.4.0-Setup.exe.sha256\",\"size\":1,\"browser_download_url\":\"" + P2 + "SoundSetup-1.4.0-Setup.exe.sha256\"}]}";
        var rel2 = Updater.ParseRelease(json2);
        Check(rel2 != null && rel2.Setup?.Name == "SoundSetup-1.4.0-Setup.exe" && rel2.Checksum?.Name == "SoundSetup-1.4.0-Setup.exe.sha256", "1.7.3.9: the updater also reads a release whose Setup carries the new name");
    }

    // 1.7.3.7: the desktop shortcut. Two defects he found: the box was never pre-ticked on an update, and he sometimes
    // ended up with two shortcuts. Both live in the installer script, so they are checked here by reading it.
    {
        string onInit = nsi.Substring(nsi.IndexOf("Function .onInit"), nsi.IndexOf("Function CloseSoundSetup") - nsi.IndexOf("Function .onInit"));
        Check(onInit.Contains("${FileExists} \"$DESKTOP\\${APPNAME}.lnk\"") && onInit.Contains("SectionSetFlags ${SEC_DESKTOP} ${SF_SELECTED}") && onInit.Contains("SetShellVarContext current") && onInit.Contains("SetShellVarContext all") && onInit.Split(new[] { "SectionSetFlags ${SEC_DESKTOP} ${SF_SELECTED}" }, StringSplitOptions.None).Length - 1 == 3 && onInit.Contains("${RENAMEDFROM}.lnk"), "1.7.3.9: the desktop shortcut box starts ticked when a shortcut is already on the desktop under either name, in either desktop folder, and unticked when there is none");
        int secMainAt = nsi.IndexOf("Section \"SoundSetup (required)\" SecMain"), secDeskAt = nsi.IndexOf("Section /o \"Desktop shortcut\" SecDesktop");
        Check(secMainAt > 0 && secDeskAt > secMainAt && nsi.Contains("!define SEC_MAIN 0") && nsi.Contains("!define SEC_DESKTOP 1"), "1.7.3.7: the section numbers used in .onInit match the order the sections are declared in, so the pre-ticked box is the desktop section");
        Check(nsi.Split(new[] { "CreateShortcut \"$DESKTOP\\${APPNAME}.lnk\"" }, StringSplitOptions.None).Length - 1 == 1, "1.7.3.7: the installer writes the desktop shortcut in exactly one place");
        Check(nsi.Split(new[] { "CreateShortcut \"$SMPROGRAMS\\${APPNAME}\\" }, StringSplitOptions.None).Length - 1 == 3, "1.7.3.7: the Start menu gets exactly one group of three shortcuts, never a second copy");
        string deskSec = nsi.Substring(secDeskAt, nsi.IndexOf("SectionEnd", secDeskAt) - secDeskAt);
        Check(deskSec.Contains("!insertmacro ClearDesktopShortcut") && deskSec.IndexOf("!insertmacro ClearDesktopShortcut") < deskSec.IndexOf("CreateShortcut") && deskSec.Contains("SetShellVarContext all"), "1.7.3.7: the desktop section clears both desktop folders before writing its one shortcut");
        string mainSec = nsi.Substring(secMainAt, nsi.IndexOf("SectionEnd", secMainAt) - secMainAt);
        Check(mainSec.Contains("!insertmacro ClearStartMenu") && mainSec.IndexOf("!insertmacro ClearStartMenu") < mainSec.IndexOf("CreateDirectory \"$SMPROGRAMS\\${APPNAME}\"") && mainSec.IndexOf("CreateDirectory \"$SMPROGRAMS\\${APPNAME}\"") < mainSec.IndexOf("CreateShortcut \"$SMPROGRAMS"), "1.7.3.7: the Start menu group is cleared in both places before it is written, so no stale group survives an update");
        string clearDesk = nsi.Substring(nsi.IndexOf("!macro ClearDesktopShortcut"), nsi.IndexOf("!macroend", nsi.IndexOf("!macro ClearDesktopShortcut")) - nsi.IndexOf("!macro ClearDesktopShortcut"));
        Check(clearDesk.Contains("SetShellVarContext current") && clearDesk.Contains("SetShellVarContext all") && clearDesk.Split(new[] { "Delete \"$DESKTOP\\${APPNAME}.lnk\"" }, StringSplitOptions.None).Length - 1 == 2, "1.7.3.7: the desktop shortcut is removed from both the signed-in user's desktop and the all-users desktop, which are two different folders that Windows both shows");
        string clearMenu = nsi.Substring(nsi.IndexOf("!macro ClearStartMenu"), nsi.IndexOf("!macroend", nsi.IndexOf("!macro ClearStartMenu")) - nsi.IndexOf("!macro ClearStartMenu"));
        Check(clearMenu.Contains("SetShellVarContext current") && clearMenu.Contains("SetShellVarContext all") && clearMenu.Split(new[] { "Read me first.lnk\"" }, StringSplitOptions.None).Length - 1 == 4 && clearMenu.Contains("RMDir \"$SMPROGRAMS\\${APPNAME}\"") && clearMenu.Contains("Delete \"$SMPROGRAMS\\${APPNAME}.lnk\"") && clearMenu.Contains("$SMPROGRAMS\\${RENAMEDFROM}"), "1.7.3.9: the Start menu is cleared the same way in both places, for the new name and the old one, including a loose shortcut and the old group folder");
        string success = nsi.Substring(nsi.IndexOf("Function .onInstSuccess"), nsi.IndexOf("FunctionEnd", nsi.IndexOf("Function .onInstSuccess")) - nsi.IndexOf("Function .onInstSuccess"));
        Check(success.Contains("${IfNot} ${SectionIsSelected} ${SecDesktop}") && success.Contains("!insertmacro ClearDesktopShortcut"), "1.7.3.7: unticking the box leaves no desktop shortcut anywhere, not just in one folder");
        string unsec = nsi.Substring(nsi.IndexOf("Section \"Uninstall\""));
        Check(unsec.Contains("!insertmacro ClearStartMenu") && unsec.Contains("!insertmacro ClearDesktopShortcut"), "1.7.3.7: the uninstaller clears both shortcut places too, so nothing is left behind for the next install to double up");
    }
    }

// ----- 1.2.0: auto-update from GitHub Releases -----
{
    Check(Updater.LatestApiUrl == "https://api.github.com/repos/JC-Fries-Studio/SoundSetup/releases/latest", "update check URL");
    Check(Updater.ParseTag("v1.2.0") == new Version(1, 2, 0) && Updater.ParseTag("1.3") == new Version(1, 3, 0) && Updater.ParseTag("V2.0.1.4") == new Version(2, 0, 1, 4), "version tags read");
    Check(Updater.ParseTag("latest") == null && Updater.ParseTag("v1.2.0-beta") == null && Updater.ParseTag("") == null, "non-version tags refused");
    Check(Updater.IsNewer(new Version(1, 2, 1), new Version(1, 2, 0)) && Updater.IsNewer(new Version(1, 10, 0), new Version(1, 9, 9)), "newer versions found (1.10 after 1.9)");
    Check(!Updater.IsNewer(new Version(1, 2, 0), new Version(1, 2, 0, 0)) && !Updater.IsNewer(new Version(1, 1, 1), new Version(1, 2, 0)), "same or older is not offered");

    { var mf2 = File.ReadAllText(Path.Combine(FindUp("src"), "MainForm.cs"));
      Check(mf2.Contains("DateTime.UtcNow - last.Value >= TimeSpan.FromHours(23)") && !mf2.Contains("firstOfThisRun") && !mf2.Contains("autoCheckedThisRun"), "1.7.2.1: the at-open update check respects the 23-hour throttle like the hourly one; no first-of-this-run bypass");
      Check(mf2.Contains("CheckForUpdates(manual: true)"), "1.7.2.1: manual check (Alt+O) stays immediate"); }
    { string glue = File.ReadAllText(Path.Combine(FindUp("apo"), "mm_apo_glue.h"));
      string dyn = File.ReadAllText(Path.Combine(FindUp("plugin"), "MicTuneDynamics.c"));
      string apo3 = File.ReadAllText(Path.Combine(FindUp("apo"), "MicTuneAPO.cpp"));
      Check(glue.Contains("v > 1000.0f || v < -1000.0f") && glue.Contains("buf[i] = 0.0f"), "1.7.2.2: the own filter cleans garbage samples (NaN, huge spikes) to silence before they reach the filters");
      Check(dyn.Contains("v > 1000.0f || v < -1000.0f") && dyn.Contains("out[c][i] = 0.0f") && dyn.Contains("mm_chain_process(&p->chain, out, out,"), "1.7.2.2: the Equalizer APO plugin cleans garbage into the output buffers and never writes the host's input buffers");
      var reset = apo3.IndexOf("STDMETHOD(Reset)()"); var resetEnd = apo3.IndexOf("STDMETHOD(GetLatency)", reset);
      Check(reset > 0 && resetEnd > reset && apo3.Substring(reset, resetEnd - reset).Contains("memset(&m_chain"), "1.7.2.2: APO Reset restarts the filters' state"); }

    const string P = "https://github.com/JC-Fries-Studio/MicTune/releases/download/v1.3.0/";
    string json = "{\"tag_name\":\"v1.3.0\",\"draft\":false,\"prerelease\":false,\"html_url\":\"https://github.com/JC-Fries-Studio/MicTune/releases/tag/v1.3.0\"," +
        "\"body\":\"## What's new\\r\\n* **Faster** start\\r\\n* See [the docs](https://x.y) and `Alt+O`\"," +
        "\"assets\":[{\"name\":\"MicTune-1.3.0-Portable.zip\",\"size\":10,\"browser_download_url\":\"" + P + "MicTune-1.3.0-Portable.zip\"}," +
        "{\"name\":\"MicTune-1.3.0-Setup.exe\",\"size\":1234,\"browser_download_url\":\"" + P + "MicTune-1.3.0-Setup.exe\"}," +
        "{\"name\":\"MicTune-1.3.0-Setup.exe.sha256\",\"size\":90,\"browser_download_url\":\"" + P + "MicTune-1.3.0-Setup.exe.sha256\"}]}";
    var rel = Updater.ParseRelease(json);
    Check(rel != null && rel.Version == new Version(1, 3, 0) && rel.Setup?.Name == "MicTune-1.3.0-Setup.exe" && rel.Checksum?.Name == "MicTune-1.3.0-Setup.exe.sha256", "release read: version, Setup and checksum assets");
    Check(rel != null && rel.Notes == "What's new\n- Faster start\n- See the docs and Alt+O", "release notes cleaned for screen readers: " + rel?.Notes.Replace("\n", " | "));
    Check(Updater.ParseRelease(json.Replace("\"draft\":false", "\"draft\":true")) == null && Updater.ParseRelease(json.Replace("\"prerelease\":false", "\"prerelease\":true")) == null, "drafts and pre-releases ignored");
    var noSum = Updater.ParseRelease(json.Replace("Setup.exe.sha256", "Setup.exe.txt"));
    Check(noSum != null && noSum.Setup != null && noSum.Checksum == null, "release without a checksum file: no checksum found");
    var other = Updater.ParseRelease(json.Replace("JC-Fries-Studio/MicTune/releases/download", "someone-else/SoundSetup/releases/download"));
    Check(other != null && other.Setup == null, "files from another repository are never used");
    bool refused = false;
    try { Updater.DownloadAndVerifyAsync(noSum!, null).GetAwaiter().GetResult(); } catch (UpdateException ex) { refused = ex.Message.Contains("no checksum file"); }
    Check(refused, "no checksum file: update refused before anything is downloaded");
    var sumsList = Updater.PickChecksum(new[] { new ReleaseAsset("SHA256SUMS.txt", P + "SHA256SUMS.txt", 200) }, "MicTune-1.3.0-Setup.exe");
    Check(sumsList?.Name == "SHA256SUMS.txt", "a SHA256SUMS.txt is accepted too");

    string h = new string('a', 32) + new string('B', 32);
    Check(Updater.ParseChecksum(h + "  MicTune-1.3.0-Setup.exe\n", "MicTune-1.3.0-Setup.exe") == h.ToLowerInvariant(), "checksum: sha256sum format");
    Check(Updater.ParseChecksum(h + " *MicTune-1.3.0-Setup.exe", "MicTune-1.3.0-Setup.exe") == h.ToLowerInvariant(), "checksum: binary-mode format");
    Check(Updater.ParseChecksum(h, "MicTune-1.3.0-Setup.exe") == h.ToLowerInvariant(), "checksum: bare hash");
    Check(Updater.ParseChecksum("SHA256   " + h.ToUpperInvariant() + "   C:\\x\\MicTune-1.3.0-Setup.exe", "MicTune-1.3.0-Setup.exe") == h.ToLowerInvariant(), "checksum: PowerShell Get-FileHash line");
    string two = new string('1', 64) + "  MicTune-1.3.0-Portable.zip\n" + new string('2', 64) + "  MicTune-1.3.0-Setup.exe\n";
    Check(Updater.ParseChecksum(two, "MicTune-1.3.0-Setup.exe") == new string('2', 64), "checksum list: the Setup's own line is used");
    Check(Updater.ParseChecksum(new string('1', 64) + "  a.zip\n" + new string('2', 64) + "  b.zip\n", "MicTune-1.3.0-Setup.exe") == null && Updater.ParseChecksum("not a hash", "x") == null, "checksum missing for the Setup: refused");
    string f = Path.GetTempFileName(); File.WriteAllText(f, "abc");
    Check(Updater.Sha256Of(f) == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", "SHA-256 of a file");
    File.Delete(f);
}


// ---------------- Voice clean-up (1.3.0) ----------------
{
    const int R = 48000;
    var rng = new Random(7);
    double Rms(float[] a, int from, int to) { double s2 = 0; for (int i = from; i < to; i++) s2 += a[i] * (double)a[i]; return Math.Sqrt(s2 / Math.Max(1, to - from)); }
    double Db(double x) => 20 * Math.Log10(x + 1e-12);
    float[] Noise(int n, double amp) { var o = new float[n]; for (int i = 0; i < n; i++) o[i] = (float)(amp * (rng.NextDouble() * 2 - 1) * 1.7320508); return o; }
    float[] Sine(int n, double hz, double amp) { var o = new float[n]; for (int i = 0; i < n; i++) o[i] = (float)(amp * Math.Sin(2 * Math.PI * hz * i / R)); return o; }
    float[] Add(float[] a, float[] b) { var o = new float[a.Length]; for (int i = 0; i < a.Length; i++) o[i] = a[i] + b[i]; return o; }
    float[] Stereo(float[] m) { var o = new float[m.Length * 2]; for (int i = 0; i < m.Length; i++) o[2 * i] = o[2 * i + 1] = m[i]; return o; }
    float[] Mono(float[] st) { var o = new float[st.Length / 2]; for (int i = 0; i < o.Length; i++) o[i] = st[2 * i]; return o; }

    // Presets
    Check(!VoiceParams.Of(VoicePreset.Off).On && VoiceParams.Of(VoicePreset.Voice).On && VoiceParams.Of(VoicePreset.Voice).GateOn, "voice presets: Off is off, Voice is on with the gate");
    Check(VoiceParams.Of(VoicePreset.Voice).HighPassHz == 50 && Math.Abs(VoiceParams.Of(VoicePreset.Voice).NoiseReductionDb - 6) < 0.001
        && VoiceParams.Of(VoicePreset.Light).HighPassHz == 50 && VoiceParams.Of(VoicePreset.StrongNoise).HighPassHz == 80
        && Array.IndexOf(VoiceParams.HighPassChoices, 50) >= 0 && Array.IndexOf(VoiceParams.HighPassChoices, 80) >= 0,
        "1.7.3.23: voice presets keep the low end (50 Hz high-pass, 6 dB noise cut) and 80 Hz is still a choice");
    var wasVoice = System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"SettingsVersion\":3,\"VoicePreset\":2,\"VoiceHighPassHz\":80,\"VoiceNoiseDb\":10}")!;
    wasVoice.Upgrade();
    Check(wasVoice.VoiceHighPassHz == 50 && Math.Abs(wasVoice.VoiceNoiseDb - 6) < 0.001 && wasVoice.VoiceLowEndFix && wasVoice.SettingsVersion == Settings.CurrentVersion,
        "1.7.3.23: a saved Voice preset that was never touched moves to the gentler numbers and says so once");
    var wasMine = System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"SettingsVersion\":3,\"VoicePreset\":4,\"VoiceHighPassHz\":90,\"VoiceNoiseDb\":8}")!;
    wasMine.Upgrade();
    Check(wasMine.VoiceHighPassHz == 90 && Math.Abs(wasMine.VoiceNoiseDb - 8) < 0.001 && !wasMine.VoiceLowEndFix, "1.7.3.23: voice values set by hand are left alone");
    {
        /* 1.7.3.51, his rule: the neural stage runs only while the voice clean-up is Off. Fails if the rule is removed
           (the two would be allowed together) or if it goes back to rewriting a preset. */
        Check(!VoiceParams.NeuralFor(VoiceParams.Of(VoicePreset.Voice), true) &&
              !VoiceParams.NeuralFor(new VoiceParams(VoicePreset.Custom, 80, 12, true, -40, 25, true, true), true) &&
              VoiceParams.NeuralFor(VoiceParams.Off, true) && !VoiceParams.NeuralFor(VoiceParams.Off, false),
            "the flag as it is stored is false for any clean-up that is on (a preset with 12 dB too), and true only for Off");
        Check(!VoiceParams.NeuralAllowed(VoiceParams.Of(VoicePreset.Voice)) &&
              !VoiceParams.NeuralAllowed(VoiceParams.Of(VoicePreset.Light)) &&
              !VoiceParams.NeuralAllowed(VoiceParams.Of(VoicePreset.StrongNoise)) &&
              !VoiceParams.NeuralAllowed(new VoiceParams(VoicePreset.Custom, 80, 10, true, -40, 25, true, true)) &&
              VoiceParams.NeuralAllowed(VoiceParams.Off),
            "the neural stage is allowed only while the voice clean-up is Off, on every preset and on Custom");
        Check(VoiceParams.NeuralMixClamped(-5) == 0 && VoiceParams.NeuralMixClamped(35) == 35 && VoiceParams.NeuralMixClamped(180) == 100,
            "the wet/dry mix is clamped to 0 to 100, and 0 is the model alone");
        /* 1.7.3.51: a microphone's profile carries the preset names now. A profile from an older build has none, and
           then the old on/off rule applies; a name that is not a real preset is treated the same way. */
        Check(ProfileMap.Voice(2, 1) == VoicePreset.Voice && ProfileMap.Voice(3, 1) == VoicePreset.StrongNoise &&
              ProfileMap.Voice(0, 0) == VoicePreset.Off && ProfileMap.Voice(4, 1) == VoicePreset.Custom &&
              ProfileMap.Voice(null, 1) == VoicePreset.Custom && ProfileMap.Voice(null, 0) == VoicePreset.Off &&
              ProfileMap.Voice(99, 1) == VoicePreset.Custom,
            "the voice preset comes back from the profile by name, and an old profile still reads on as Custom and off as Off");
        Check(ProfileMap.Eq(1, 1) == EqPreset.ClearVoice && ProfileMap.Eq(2, 1) == EqPreset.Warm && ProfileMap.Eq(null, 0) == EqPreset.Natural &&
              ProfileMap.Eq(null, 1) == EqPreset.Custom &&
              ProfileMap.Comp(2, 1) == CompPreset.Medium && ProfileMap.Comp(null, 0) == CompPreset.Off &&
              ProfileMap.SBoost(2, 1) == SBoostPreset.Normal && ProfileMap.SBoost(null, 0) == SBoostPreset.Off,
            "the equalizer, compressor and S-boost presets come back by name too, with the old rule for an old profile");
        Check(ProfileMap.LoadProfile(false, true) && !ProfileMap.LoadProfile(true, true) && !ProfileMap.LoadProfile(false, false) &&
              !ProfileMap.LoadProfile(true, false),
            "a microphone's profile is loaded only when the app's settings belong to a different microphone and that microphone has one, so no save can make the load unreachable");
    }
    var vc = new VoiceParams(VoicePreset.Custom, 999, 99, true, -999, 999, true, true).Clamped();
    Check(vc.HighPassHz == 300 && vc.NoiseReductionDb == 20 && vc.GateDb == -70 && vc.GateRangeDb == 40, "voice values are clamped");
    var st0 = new Settings();
    Check(st0.VoicePreset == VoicePreset.Voice && st0.Voice.Preset == VoicePreset.Voice, "default voice preset is Voice");
    st0.Voice = VoiceParams.Of(VoicePreset.StrongNoise);
    var back = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(st0))!;
    Check(back.Voice == VoiceParams.Of(VoicePreset.StrongNoise), "voice settings survive save and load");
    var oldFile = System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"Mode\":4,\"GainPercent\":100}")!;
    Check(oldFile.VoicePreset == VoicePreset.Voice, "settings from 1.2.3 (no voice values) load with Voice");

    // FFT round trip
    {
        var re = new double[512]; var im = new double[512]; var orig = new double[512];
        for (int i = 0; i < 512; i++) orig[i] = re[i] = rng.NextDouble() - 0.5;
        Fft.Run(re, im, false); Fft.Run(re, im, true);
        double md = 0; for (int i = 0; i < 512; i++) md = Math.Max(md, Math.Abs(re[i] - orig[i]));
        Check(md < 1e-12, "FFT forward and back gives the same numbers");
    }

    // Noise reducer at 0 dB is a pure delay
    {
        var nr = new NoiseReducer(); nr.Configure(0, R);
        var x = Noise(6000, 0.1);
        var y = new float[x.Length];
        for (int i = 0; i < x.Length; i++) y[i] = nr.Process(x[i]);
        int d = nr.Latency; double md = 0;
        for (int i = 2000; i < x.Length; i++) md = Math.Max(md, Math.Abs(y[i] - x[i - d]));
        Check(md < 1e-5, $"noise reduction at 0 dB only delays the sound by {d} samples (max difference {md:0.0e0})");
    }
    // Noise reducer lowers steady hiss and keeps a tone
    {
        int n = R * 4;
        var hiss = Noise(n, 0.003);                 // about -50 dBFS
        var tone = Sine(n, 1000, 0.1);               // -20 dBFS
        var nr = new NoiseReducer(); nr.Configure(12, R);
        var yh = new float[n];
        for (int i = 0; i < n; i++) yh[i] = nr.Process(hiss[i]);
        double before = Db(Rms(hiss, R * 2, n)), after = Db(Rms(yh, R * 2, n));
        Check(before - after >= 8, $"noise reduction 12 dB lowers steady hiss by at least 8 dB (hiss {before:0.0} dB to {after:0.0} dB)");
        // speech-like: a tone that comes and goes (steady tones would be learned as noise, as any noise reducer does)
        var bursts = new float[n]; for (int i = 0; i < n; i++) bursts[i] = ((i / (R / 4)) % 2 == 1) ? tone[i] : 0f;
        var nr2 = new NoiseReducer(); nr2.Configure(12, R);
        var mix = Add(hiss, bursts); var ym = new float[n];
        for (int i = 0; i < n; i++) ym[i] = nr2.Process(mix[i]);
        double sb = 0, sa = 0; int cnt = 0;
        for (int seg = 5; seg < 15; seg += 2) { int f0 = seg * (R / 4) + 2000, f1 = (seg + 1) * (R / 4) - 2000; sb += Rms(bursts, f0, f1); sa += Rms(ym, f0 + nr2.Latency, f1 + nr2.Latency); cnt++; }
        double tb = Db(sb / cnt), ta = Db(sa / cnt);
        Check(Math.Abs(ta - tb) < 1.5, $"noise reduction keeps a speech-like tone burst within 1.5 dB ({tb:0.0} to {ta:0.0} dB)");
        // Never turns anything down by more than the chosen amount: a quiet start with a tone should not vanish
        Check(after > before - 14, "noise reduction never goes much past the chosen amount");
    }
    // Gate
    {
        int n = R * 3;
        var g = new NoiseGate(); g.Configure(true, -45, 20, R);
        var quiet = Noise(n, 0.001); // -60 dBFS
        var o = new float[n]; for (int i = 0; i < n; i++) o[i] = g.Process(quiet[i]);
        double dq = Db(Rms(quiet, R, n)) - Db(Rms(o, R, n));
        Check(dq > 15, $"noise gate turns quiet noise down by about its range ({dq:0.0} dB)");
        var g2 = new NoiseGate(); g2.Configure(true, -45, 20, R);
        var loud = Sine(n, 300, 0.2); var o2 = new float[n]; for (int i = 0; i < n; i++) o2[i] = g2.Process(loud[i]);
        Check(Math.Abs(Db(Rms(loud, R, n)) - Db(Rms(o2, R, n))) < 0.2, "noise gate leaves speech-level sound untouched");
        // the start of a word is not cut: silence, then a tone
        var g3 = new NoiseGate(); g3.Configure(true, -45, 25, R);
        var sig = new float[R]; var t = Sine(R / 2, 500, 0.1); for (int i = 0; i < t.Length; i++) sig[R / 2 + i] = t[i];
        var o3 = new float[R]; for (int i = 0; i < R; i++) o3[i] = g3.Process(sig[i]);
        int la = g3.Latency;
        double early = Rms(o3, R / 2 + la + 200, R / 2 + la + 1200), src = Rms(sig, R / 2 + 200, R / 2 + 1200);
        Check(Math.Abs(Db(early) - Db(src)) < 1.0, "noise gate: the start of a word comes through at full level (lookahead)");
        // off = a pure delay
        var g4 = new NoiseGate(); g4.Configure(false, -45, 20, R);
        var o4 = new float[n]; for (int i = 0; i < n; i++) o4[i] = g4.Process(quiet[i]);
        double md = 0; for (int i = 1000; i < n; i++) md = Math.Max(md, Math.Abs(o4[i] - quiet[i - g4.Latency]));
        Check(md < 1e-6, "noise gate off is a pure delay");
    }
    // De-click
    {
        int n = R;
        var voice = Sine(n, 220, 0.2);
        var clicked = (float[])voice.Clone();
        int at = 20000; clicked[at] += 0.5f; clicked[at + 1] += 0.4f; clicked[at + 2] += 0.3f;
        var dc = new DeClicker(); var o = new float[n]; for (int i = 0; i < n; i++) o[i] = dc.Process(clicked[i]);
        int L = dc.Latency;
        double worst = 0, worstClean = 0;
        for (int i = at - 2; i < at + 6; i++) worst = Math.Max(worst, Math.Abs(o[i + L] - voice[i]));
        var dc2 = new DeClicker(); var o2 = new float[n]; for (int i = 0; i < n; i++) o2[i] = dc2.Process(voice[i]);
        for (int i = 2000; i < n - L; i++) worstClean = Math.Max(worstClean, Math.Abs(o2[i + L] - voice[i]));
        Check(worst < 0.08, $"de-click: a 3 sample click is mostly removed (largest error {worst:0.000}, click was 0.5)");
        Check(worstClean < 1e-6 && dc2.Repaired == 0, "de-click: a clean tone is not changed");
        var hissy = Noise(n, 0.05); var dc3 = new DeClicker(); var o3 = new float[n]; for (int i = 0; i < n; i++) o3[i] = dc3.Process(hissy[i]);
        double dmax = 0; for (int i = 2000; i < n - L; i++) dmax = Math.Max(dmax, Math.Abs(o3[i + L] - hissy[i]));
        Check(dc3.Repaired <= 3, $"de-click: steady noise is almost never touched ({dc3.Repaired} changes in 1 s)");
        // S burst onset
        var s2 = new float[R]; var sn = Noise(4000, 0.2); for (int i = 0; i < 4000; i++) s2[10000 + i] = sn[i];
        var dc4 = new DeClicker(); var o4 = new float[R]; for (int i = 0; i < R; i++) o4[i] = dc4.Process(s2[i]);
        Check(Math.Abs(Db(Rms(o4, 10000 + L, 14000)) - Db(Rms(s2, 10000, 14000 - L))) < 1.0, "de-click: the start of an S burst keeps its level");
    }
    // Whole chain
    {
        int n = R * 3;
        var tone = Sine(n, 800, 0.1);
        var input = Stereo(tone);
        var off = MicChain.Render(input, VoiceParams.Off, EnhanceParams.Off, R);
        var plain = Enhancer.Render(input, EnhanceParams.Off, R);
        double md = 0; for (int i = 2000; i < off.Length; i++) md = Math.Max(md, Math.Abs(off[i] - plain[i]));
        Check(md < 1e-6, "voice clean-up Off gives the 1.2.3 sound (Render lines both up)");
        var loud = Stereo(Sine(n, 300, 1.8f)); // far past full scale
        var lim = MicChain.Render(loud, VoiceParams.Of(VoicePreset.Voice), EnhanceParams.Off, R);
        float peak = 0; for (int i = 4000; i < lim.Length; i++) peak = Math.Max(peak, Math.Abs(lim[i]));
        Check(peak <= 0.9f, $"limiter: sound far past full scale stays below -0.9 dB (peak {peak:0.000})");
        var talk = new float[n]; var tn = Sine(n, 1000, 0.1); for (int i = 0; i < n; i++) talk[i] = ((i / (R / 4)) % 2 == 1) ? tn[i] : 0f;
        var res = Mono(MicChain.Render(Stereo(Add(Noise(n, 0.002), talk)), VoiceParams.Of(VoicePreset.Voice), EnhanceParams.Off, R));
        double s1 = 0, s2x = 0; int c2 = 0;
        for (int seg = 5; seg < 11; seg += 2) { int f0 = seg * (R / 4) + 3000, f1 = (seg + 1) * (R / 4) - 3000; s1 += Rms(talk, f0, f1); s2x += Rms(res, f0, f1); c2++; }
        Check(Math.Abs(Db(s2x / c2) - Db(s1 / c2)) < 2.0, $"Voice preset keeps speech-level tone bursts within 2 dB ({Db(s1 / c2):0.0} to {Db(s2x / c2):0.0} dB)");
        // the sound lines up with the input after the delay is taken out (cross-correlation peak at zero)
        var ref1 = Sine(n, 500, 0.2);
        var outv = Mono(MicChain.Render(Stereo(ref1), VoiceParams.Of(VoicePreset.Light), EnhanceParams.Off, R));
        double best = -1; int bestLag = 0;
        for (int lag = -40; lag <= 40; lag++) { double c = 0; for (int i = 20000; i < 30000; i++) c += ref1[i] * outv[i + lag]; if (c > best) { best = c; bestLag = lag; } }
        Check(Math.Abs(bestLag) <= 10, $"Render lines the cleaned sound up with the input (lag {bestLag} samples, the rest is the high-pass filter's phase)");
        // switching on and off does not make a jump
        var chn = new MicChain(); chn.Configure(VoiceParams.Off, EnhanceParams.Off, R);
        var tone2 = Sine(n, 400, 0.2); double maxStep = 0; float last = 0;
        for (int i = 0; i < n; i++)
        {
            if (i == R) chn.Configure(VoiceParams.Of(VoicePreset.Voice), EnhanceParams.Off, R);
            if (i == R * 2) chn.Configure(VoiceParams.Off, EnhanceParams.Off, R);
            float y = chn.Process(tone2[i]);
            if (i > 3000) maxStep = Math.Max(maxStep, Math.Abs(y - last));
            last = y;
        }
        Check(maxStep < 0.06, $"switching voice clean-up on and off while sound plays: no big jump (largest step {maxStep:0.000}, a 400 Hz tone at 0.2 steps up to 0.010)");
        // an invalid sound value (NaN) from a device is treated as silence, and the chain keeps working
        var bad = new MicChain(); bad.Configure(VoiceParams.Of(VoicePreset.Voice), EnhanceParams.Off, R);
        for (int i = 0; i < 3000; i++) bad.Process(0.01f);
        float yb = bad.Process(float.NaN);
        bool ok = float.IsFinite(yb);
        for (int i = 0; i < 2000; i++) ok &= float.IsFinite(bad.Process(0.05f));
        Check(ok && !bad.Failed, "a NaN from the device is treated as silence and the clean-up goes on");
    }
}


// OwnApo (1.4.0) pure logic
Check(OwnApo.MentionsEqualizerApo("{eacd2258-fcac-4ff4-b36d-419e924a6d79}"), "OwnApo: Equalizer APO pre-mix GUID is recognised (lower case)");
Check(OwnApo.MentionsEqualizerApo("{EC1CC9CE-FAED-4822-828A-82A81A6F018F}"), "OwnApo: Equalizer APO post-mix GUID is recognised");
Check(!OwnApo.MentionsEqualizerApo(OwnApo.ClsidText), "OwnApo: our own CLSID is not mistaken for Equalizer APO");
Check(OwnApo.HasEqualizerApo(new[] { "x", "{eacd2258-fcac-4ff4-b36d-419e924a6d79}" }) && !OwnApo.HasEqualizerApo(new[] { "x", "y" }), "OwnApo: HasEqualizerApo over a value list");
{
    string bat = OwnApo.RecoveryBatText(new[] { ("abc-123", true) }, null);
    string bat1 = OwnApo.RecoveryBatText(new[] { ("abc-123", true) }, 1);
    Check(bat.Contains("reg import \"%HERE%backup-FxProperties-abc-123.reg\"") && bat.Contains("net start audiosrv"), "OwnApo: recovery.bat restores backup and restarts audio");
    Check(bat.Contains("/v DisableProtectedAudioDG /f") && !bat.Contains("REG_DWORD /d"), "OwnApo: recovery.bat deletes DisableProtectedAudioDG when it was absent before");
    Check(bat1.Contains("/v DisableProtectedAudioDG /t REG_DWORD /d 1 /f") && !bat1.Contains("/v DisableProtectedAudioDG /f"), "OwnApo: recovery.bat puts back the earlier value (1)");
    Check(bat.Contains("/v OwnApoEndpoint /f") && bat.Contains("/v OwnApoPriorAudioDg /f"), "OwnApo: recovery.bat clears the install marker");
    Check(bat.IndexOf("/v OwnApoEndpoint /f") > bat.IndexOf("echo FAILED: some steps did not work"), "OwnApo: marker is cleared only after the failure check");
    Check(bat.Contains("FAILED") && bat.Contains("exit /b 1") && bat.Contains("backup-FxProperties-abc-123.reg\" (echo FAILED") && bat.Contains("exit /b 0"), "OwnApo: recovery.bat fails visibly and never claims success after a failed step");
    Check(bat.IndexOf("if not exist") < bat.IndexOf("reg delete \"HKLM\\" + OwnApo.FxPropertiesKeyPath("abc-123")), "OwnApo: recovery.bat checks the backup exists before deleting anything");
    Check(OwnApo.PriorAudioDgText(null) == "absent" && OwnApo.PriorAudioDgText(0) == "0" && OwnApo.PriorAudioDgText(1) == "1", "OwnApo: prior DisableProtectedAudioDG state text");
    Check(!bat.Contains("EACD2258", StringComparison.OrdinalIgnoreCase), "OwnApo: recovery.bat never mentions Equalizer APO's GUID");
    Check(OwnApo.FxPropertiesKeyPath("ab12cd34-0000-1111-2222-333344445555").EndsWith("\\Capture\\{ab12cd34-0000-1111-2222-333344445555}\\FxProperties"), "OwnApo: endpoint registry key has braces (the 1.4.0 bug: without them reg export failed)");
    Check(OwnApo.FxPropertiesKeyPath("{AB12}") == OwnApo.FxPropertiesKeyPath("AB12") && OwnApo.Braced(" {x} ") == "{x}", "OwnApo: braces are not doubled");
    string batNoFx = OwnApo.RecoveryBatText(new[] { ("abc-123", false) }, null);
    Check(!batNoFx.Contains("reg import") && !batNoFx.Contains("if not exist") && batNoFx.Contains("FxProperties\" /f"), "OwnApo: recovery.bat for a microphone that had no FxProperties key removes the key and needs no backup");
    Check(bat.Contains("own-key.ps1") && bat.Contains("-Sub \"" + OwnApo.EndpointKeyPath("abc-123") + "\"") && bat.Contains("reg.exe said") && bat.Contains("type ") && bat.Contains("Microphone key: HKLM\\" + OwnApo.EndpointKeyPath("abc-123")), "OwnApo: recovery.bat takes ownership first and prints reg.exe's own message on failure");
    string ps = OwnApo.OwnKeyPs1Text;
    Check(ps.Contains("SeTakeOwnershipPrivilege") && ps.Contains("BuiltinAdministratorsSid") && ps.Contains("$code = @\"") && ps.Contains("\n\"@"), "OwnApo: own-key.ps1 takes ownership and has a closed here-string");
    Check(bat.IndexOf("own-key.ps1") < bat.IndexOf("call :restore") && bat.IndexOf("call :restore") < bat.IndexOf("OwnApoEndpoint") && bat.IndexOf("\r\n:restore\r\n") > bat.IndexOf("exit /b 0") && bat.Contains("reg import \"%HERE%backup"), "OwnApo: recovery order: ownership, restore, then clear the marker");
    {
        string bat2 = OwnApo.RecoveryBatText(new[] { ("abc-123", true), ("def-456", false) }, null);
        Check(bat2.Contains(OwnApo.EndpointKeyPath("abc-123")) && bat2.Contains(OwnApo.EndpointKeyPath("def-456")) && bat2.Contains("backup-FxProperties-abc-123.reg") && bat2.Contains("OwnApoHadFx-abc-123") && bat2.Contains("OwnApoHadFx-def-456"), "OwnApo: recovery.bat covers every installed microphone (1.5.8)");
        Check(OwnApo.BackupName("abc-123") == "backup-FxProperties-abc-123.reg" && OwnApo.HadFxValueName("{ABC-123}") == "OwnApoHadFx-abc-123", "OwnApo: per-microphone backup and flag names (1.5.8)");
        Check(OwnApo.ProfilePath("{ABC-123}") == OwnApo.ParamsPath + "\\Devices\\abc-123" && OwnApo.ActiveEndpointValue == "ActiveEndpoint", "OwnApo: per-microphone profile key and the active-microphone value (1.5.8)");
        Check(OwnApo.SplitGuids(" {AAA-1} , bbb-2 ").Length == 2 && OwnApo.SplitGuids(" {AAA-1} , bbb-2 ")[0] == "aaa-1" && OwnApo.SplitGuids(null).Length == 0, "OwnApo: comma-separated install marker to guid list");
        Check(OwnApo.SplitGuids(string.Join(",", new[] { "aaa-1", "bbb-2" })).SequenceEqual(new[] { "aaa-1", "bbb-2" }), "OwnApo: guid list round trip");
    }
    string nsi2 = File.ReadAllText(Path.Combine(FindUp("installer"), "MicTune.nsi"));
    // 1.7.3.14: the microphone filter is held by the Windows audio service, so Setup renames it aside and writes the
    // new one in its place. Telling the user to close SoundSetup cannot fix that, so the macro must not do it.
    {
        int mAt = nsi2.IndexOf("!macro ReplaceInUse NAME"), mEnd = nsi2.IndexOf("!macroend", mAt);
        Check(mAt > 0 && mEnd > mAt, "1.7.3.14: Setup has one place that replaces a file the Windows audio service keeps loaded");
        string mac = nsi2.Substring(mAt, mEnd - mAt);
        int stageAt = mac.IndexOf("File \"/oname=${NAME}.new\"");
        int sameAt = mac.IndexOf("fc /b");
        int probeAt = mac.IndexOf("FileOpen $R0 \"$INSTDIR\\${NAME}\" a");
        int bootAt = mac.IndexOf("Rename /REBOOTOK \"$INSTDIR\\${NAME}.new\" \"$INSTDIR\\${NAME}\"");
        Check(stageAt > 0 && sameAt > stageAt && probeAt > sameAt && bootAt > probeAt, "1.7.3.14: Setup stages the new file, compares it with the installed one, and only then decides");
        Check(mac.Contains("SetRebootFlag true") && mac.Contains("StrCpy $R5 \"1\""), "1.7.3.14: a changed file that is in use sets the reboot flag");
        Check(mac.IndexOf("SetRebootFlag true") > bootAt, "1.7.3.14: the reboot flag is set only on the path that stages a file for the next start");
        Check(!mac.Contains(".old") && !mac.Contains("Rename \"$INSTDIR\\${NAME}\" \""), "1.7.3.14: the loaded file is never renamed aside, because he wants a restart when the filter changes");
        Check(mac.Contains("${If} $0 == \"0\"") && mac.Contains("DetailPrint \"${NAME}: already up to date, nothing to do\""), "1.7.3.14: an unchanged file is left alone and asks for no restart");
        Check(mac.Contains("Delete \"$INSTDIR\\${NAME}\"") && mac.Contains("Rename \"$INSTDIR\\${NAME}.new\" \"$INSTDIR\\${NAME}\"") && mac.Contains("DetailPrint \"${NAME}: replaced\""), "1.7.3.14: a changed file nobody has loaded is replaced straight away, with no restart");
        Check(mac.Contains("${IfNot} ${FileExists} \"$INSTDIR\\${NAME}\"") && mac.Contains("DetailPrint \"${NAME}: installed\""), "1.7.3.14: a first install just copies");
        Check(mac.Contains("StrCpy $R6 \"$R6${NAME}$\\r$\\n\"") && !mac.Contains("Close SoundSetup") && !mac.Contains("notification area"), "1.7.3.14: this path records a file it cannot write and never tells the user to close the app");
        Check(nsi2.Contains("!define MUI_FINISHPAGE_TEXT_REBOOT \"A restart finishes the update.") && nsi2.Contains("!define MUI_FINISHPAGE_TEXT_REBOOTNOW \"Restart now\"") && nsi2.Contains("!define MUI_FINISHPAGE_TEXT_REBOOTLATER"), "1.7.3.14: the last page says plainly that a restart finishes the update, and offers Restart now");
        /* 1.7.3.59: the filter has its own macro now, because it is the one file Windows audio holds: it tries a service
           restart before asking for a restart of the computer. The VST files keep the staged path. */
        int apoAt = nsi2.IndexOf("!insertmacro ReplaceApoDll");
        int vstAt = nsi2.IndexOf("!insertmacro ReplaceInUse MicTuneVstHost.exe");
        int testAt = nsi2.IndexOf("!insertmacro ReplaceInUse MicTuneTestVst.dll");
        Check(apoAt > 0 && vstAt > apoAt && testAt > vstAt, "1.7.3.59: the filter goes through its own replacement path (service restart first), and both VST files keep the staged path");
        Check(nsi2.Contains("!macro ReplaceApoDll") && nsi2.Contains("net stop audiosrv") && nsi2.Contains("net start audiosrv") && nsi2.Contains("Rename /REBOOTOK \"$INSTDIR\\MicTuneAPO.dll.new\""),
            "1.7.3.59: the filter path stops the audio service, waits for the file to be free, and falls back to the next-start rename when it cannot");
        Check(!nsi2.Contains("File \"${SRCDIR}\\MicTuneVstHost.exe\"") && !nsi2.Contains("File \"${SRCDIR}\\MicTuneTestVst.dll\""), "1.7.3.14: the VST files are not copied with a plain File any more");
        string checkFn2 = nsi2.Substring(nsi2.IndexOf("Function CheckFilesWritable"), nsi2.IndexOf("FunctionEnd", nsi2.IndexOf("Function CheckFilesWritable")) - nsi2.IndexOf("Function CheckFilesWritable"));
        Check(!checkFn2.Contains("MicTuneAPO.dll") && !checkFn2.Contains("MicTuneVstHost.exe") && !checkFn2.Contains("MicTuneTestVst.dll"), "1.7.3.14: the up-front writability check leaves the audio service's files to the staged path, so it cannot stop Setup over them");
        Check(checkFn2.Contains("${EXE}") && checkFn2.Contains("nvdaControllerClient.dll") && checkFn2.Contains("Close SoundSetup from the notification area"), "1.7.3.14: the check still stops for the program itself, and that message still says to close SoundSetup");
        Check(nsi2.Contains("Delete /REBOOTOK \"$INSTDIR\\MicTuneAPO.dll.new\"") && nsi2.Contains("Delete /REBOOTOK \"$INSTDIR\\MicTuneVstHost.exe.new\"") && nsi2.Contains("Delete /REBOOTOK \"$INSTDIR\\MicTuneTestVst.dll.new\""), "1.7.3.14: the uninstaller removes any staged copies at restart");
    }

    // 1.7.3.15: the program folder itself moves to C:\Program Files\SoundSetup, and an old MicTune install comes with it.
    {
        string onInit15 = nsi2.Substring(nsi2.IndexOf("Function .onInit"), nsi2.IndexOf("Function CloseSoundSetup") - nsi2.IndexOf("Function .onInit"));
        Check(nsi2.Contains("InstallDir \"$PROGRAMFILES64\\${APPNAME}\"") && nsi2.Contains("!define APPNAME \"SoundSetup\""), "1.7.3.15: a fresh install goes to C:\\Program Files\\SoundSetup");
        Check(onInit15.Contains("ReadRegStr $0 HKLM \"${UNINSTKEY}\" \"InstallLocation\"") && onInit15.Contains("${GetFileName} \"$0\" $1") && onInit15.Contains("${If} $1 == \"${RENAMEDFROM}\"") && onInit15.Contains("StrCpy $MigrateFrom $0") && onInit15.Contains("StrCpy $INSTDIR \"$PROGRAMFILES64\\${APPNAME}\""), "1.7.3.15: an update reads the old folder from the uninstall entry and moves to the new one");
        Check(onInit15.Contains("${Else}") && onInit15.Contains("StrCpy $INSTDIR $0") && !onInit15.Contains("StrCpy $MigrateFrom $0\r\n      StrCpy $MigrateFrom"), "1.7.3.15: a folder he chose himself, with another name, is left where it is");
        Check(nsi2.Contains("!define UNINSTKEY \"Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\JCFriesStudio.MicTune\"") && !nsi2.Contains("JCFriesStudio.SoundSetup"), "1.7.3.15: the same uninstall key and identity, so Windows sees one app and one entry, upgraded");
        string migFn = nsi2.Substring(nsi2.IndexOf("Function MigrateOldFolder"), nsi2.IndexOf("FunctionEnd", nsi2.IndexOf("Function MigrateOldFolder")) - nsi2.IndexOf("Function MigrateOldFolder"));
        Check(migFn.Contains("${If} $MigrateFrom == \"\"") && migFn.Contains("Return"), "1.7.3.15: nothing is done when there was no old folder to move");
        int oldExeAt = migFn.IndexOf("Delete \"$MigrateFrom\\${EXE}\""), oldUnAt = migFn.IndexOf("Delete \"$MigrateFrom\\Uninstall SoundSetup.exe\"");
        Check(oldExeAt > 0 && oldUnAt > oldExeAt, "1.7.3.15: the old program and its uninstaller go at once, so nothing in the old folder can still be started");
        Check(migFn.Contains("Delete /REBOOTOK \"$MigrateFrom\\MicTuneAPO.dll\"") && migFn.Contains("Delete /REBOOTOK \"$MigrateFrom\\MicTuneVstHost.exe\"") && migFn.Contains("Delete /REBOOTOK \"$MigrateFrom\\MicTuneTestVst.dll\""), "1.7.3.15: the files Windows audio can hold are deleted at the next restart");
        Check(migFn.Contains("RMDir /REBOOTOK \"$MigrateFrom\"") && migFn.Contains("IfFileExists \"$MigrateFrom\\*.*\"") && migFn.Contains("SetRebootFlag true") && migFn.Contains("StrCpy $R5 \"1\""), "1.7.3.15: what is left of the old folder, and the folder itself, are removed at the next restart, and the restart is asked for");
        Check(migFn.Contains("DeleteRegValue HKCU \"${RUNKEY}\" \"${APPNAME}\"") && migFn.Contains("DeleteRegValue HKCU \"${RUNKEY}\" \"${RENAMEDFROM}\""), "1.7.3.15: the start-with-Windows values that pointed at the old folder are removed; SoundSetup writes its own again from the new one");
        string mainSec15 = nsi2.Substring(nsi2.IndexOf("Section \"SoundSetup (required)\" SecMain"));
        int repointAt = mainSec15.IndexOf("--ownapo-repoint"), callMigrateAt = mainSec15.IndexOf("Call MigrateOldFolder");
        Check(repointAt > 0 && callMigrateAt > repointAt, "1.7.3.15: the filter's registration is pointed at the new folder before the old folder is cleared away");
        Check(nsi2.Contains("!define MUI_FINISHPAGE_TEXT_REBOOT") && nsi2.Substring(nsi2.IndexOf("!define MUI_FINISHPAGE_TEXT_REBOOT"), 300).Contains("clears away what is left of the old folder"), "1.7.3.15: the last page says plainly that the restart clears away the old folder");
        string taskFn = nsi2.Substring(nsi2.IndexOf("Function CreateLogonTask"), nsi2.IndexOf("FunctionEnd", nsi2.IndexOf("Function CreateLogonTask")) - nsi2.IndexOf("Function CreateLogonTask"));
        Check(taskFn.Contains("<Command>$INSTDIR\\${EXE}</Command>") && taskFn.Contains("<WorkingDirectory>$INSTDIR</WorkingDirectory>"), "1.7.3.15: the logon task starts the program from the new folder");
        Check(nsi2.Contains("CreateShortcut \"$SMPROGRAMS\\${APPNAME}\\${APPNAME}.lnk\" \"$INSTDIR\\${EXE}\"") && nsi2.Contains("CreateShortcut \"$DESKTOP\\${APPNAME}.lnk\""), "1.7.3.15: the shortcuts point at the new folder");
        string srcRoot15 = Path.Combine(FindUp("src"), "..");
        string ownApo15 = File.ReadAllText(Path.Combine(srcRoot15, "src", "OwnApo.cs")), prog15 = File.ReadAllText(Path.Combine(srcRoot15, "src", "Program.cs"));
        Check(prog15.Contains("--ownapo-repoint") && prog15.Contains("OwnApo.ElevatedRepoint(args[1])"), "1.7.3.15: the app has a command that moves the filter's registration to its own folder");
        Check(ownApo15.Contains("public static int ElevatedRepoint(string errFile)") && ownApo15.Contains("CLSID") && ownApo15.Contains("InprocServer32") && ownApo15.Contains("if (key == null) return 0;") && ownApo15.Contains("if (string.Equals(was, dll, StringComparison.OrdinalIgnoreCase)) return 0;"), "1.7.3.15: it only rewrites a registration that exists and names another copy of the filter");
    }

    // 1.7.3.16: a machine that never had SoundSetup must not be told its files are in use.
    {
        int cwAt = nsi2.IndexOf("!macro CheckOneWritable WHAT"), cwEnd = nsi2.IndexOf("!macroend", cwAt);
        string probe16 = nsi2.Substring(cwAt, cwEnd - cwAt);
        Check(probe16.Contains("${If} ${FileExists} \"${WHAT}\"") && probe16.IndexOf("${If} ${FileExists}") < probe16.IndexOf("FileOpen $R8"), "1.7.3.16: a file that does not exist yet is skipped, not reported as in use");
        string main16 = nsi2.Substring(nsi2.IndexOf("Section \"SoundSetup (required)\" SecMain"));
        int mkAt = main16.IndexOf("CreateDirectory \"$INSTDIR\""), chk16 = main16.IndexOf("Call CheckFilesWritable"), copy16 = main16.IndexOf("File \"${SRCDIR}\\${EXE}\"");
        Check(mkAt > 0 && chk16 > mkAt && copy16 > chk16, "1.7.3.16: the install folder is created before anything is checked inside it, and the check still runs before the first file is written");
        int firstCopy = main16.IndexOf("File \"${SRCDIR}\\${EXE}\""), retryCopy = main16.IndexOf("File \"${SRCDIR}\\${EXE}\"", firstCopy + 1);
        Check(retryCopy > firstCopy && main16.Substring(firstCopy, retryCopy - firstCopy).Contains("Sleep 1500"), "1.7.3.16: the program copy waits and tries once more before stopping, so a scanner holding the new file does not end the install");
        Check(main16.Contains("or antivirus software scanning the new file") && main16.Contains("antivirus exclusions"), "1.7.3.16: if it still cannot be written, the message names antivirus as a possible holder");
        Check(!probe16.Contains("SetOverwrite"), "1.7.3.16: the probe only checks, it changes nothing");
    }

    // 1.7.3.17: the false "in use" stop. A file that is not there is never a lock, and only a real sharing or lock
    // violation counts as one; anything else is said out loud and the install carries on.
    {
        int pAt = nsi2.IndexOf("!macro CheckOneWritable WHAT"), pEnd = nsi2.IndexOf("!macroend", pAt);
        string probe17 = nsi2.Substring(pAt, pEnd - pAt);
        // 1. a first install: no folder, no files. Nothing is probed, so nothing can be listed.
        Check(probe17.Contains("${If} ${FileExists} \"${WHAT}\"") && probe17.IndexOf("${If} ${FileExists}") < probe17.IndexOf("FileOpen $R8"), "1.7.3.17: a file that does not exist is not probed at all, so a first install lists nothing");
        // 2. a folder that exists but is empty: same guard, no file to open, nothing listed.
        int list7 = probe17.IndexOf("StrCpy $R7"), guardEnd = probe17.LastIndexOf("${EndIf}");
        Check(list7 > probe17.IndexOf("${If} ${FileExists}") && list7 < guardEnd, "1.7.3.17: only a file that exists can ever reach the in-use list, so an empty folder lists nothing");
        // 3. one genuinely locked file among free ones: 32 and 33 are the only codes that count.
        /* 1.7.3.59 (review item 16): the error code is no longer read at all. NSIS's own error handling runs between
           FileOpen and GetLastError, so a locked file could be reported as "Windows error 0" and the raw Abort/Retry/Ignore
           box came back. Any failure to open now counts as "in use" and the file is named, which is the safe direction. */
        Check(!probe17.Contains("kernel32::GetLastError()"), "1.7.3.59: the writability probe no longer reads an error code that NSIS may already have clobbered");
        Check(probe17.Contains("${If} ${Errors}") && probe17.Contains("StrCpy $R7 \"$R7${WHAT}$\\r$\\n\""), "1.7.3.59: any failure to open counts as in use and the file is named");
        string chkFn17 = nsi2.Substring(nsi2.IndexOf("Function CheckFilesWritable"), nsi2.IndexOf("FunctionEnd", nsi2.IndexOf("Function CheckFilesWritable")) - nsi2.IndexOf("Function CheckFilesWritable"));
        Check(chkFn17.Contains("StrCpy $R7 \"\"") && chkFn17.Contains("StrCpy $R6 \"\""), "1.7.3.17: both lists start empty, so nothing carries over from an earlier run");
        int noteAt = chkFn17.IndexOf("Setup could not check whether these files are free to replace"), abortAt = chkFn17.IndexOf("Abort"), stopAt = chkFn17.IndexOf("because another program has them open");
        Check(noteAt > 0 && stopAt > noteAt && abortAt > stopAt, "1.7.3.17: the could-not-check note comes first and never stops Setup; only the real in-use list does");
        Check(!chkFn17.Contains("Close SoundSetup from the notification area") || stopAt > 0, "1.7.3.17: the close-SoundSetup advice only appears with a file that is really held open");
        // and every copy reports its own failure, so NSIS's own Abort/Retry/Ignore box cannot appear
        int cnAt = nsi2.IndexOf("!macro CopyOrNote NAME"), cnEnd = nsi2.IndexOf("!macroend", cnAt);
        string copyNote = nsi2.Substring(cnAt, cnEnd - cnAt);
        Check(cnAt > 0 && copyNote.Contains("File \"${SRCDIR}\\${NAME}\"") && copyNote.Contains("StrCpy $R6 \"$R6${NAME}$\\r$\\n\""), "1.7.3.17: a plain copy records its own failure instead of letting NSIS show its box");
        foreach (string doc in new[] { "nvdaControllerClient.dll", "README.txt", "LICENSES.txt", "NOTICE.txt", "COPYING.txt", "diagnose.bat", "diagnose.ps1" })
            Check(nsi2.Contains("!insertmacro CopyOrNote " + doc) && !nsi2.Contains("File \"${SRCDIR}\\" + doc + "\""), "1.7.3.17: " + doc + " goes through the copy that notes its failure");
        string main17 = nsi2.Substring(nsi2.IndexOf("Section \"SoundSetup (required)\" SecMain"));
        Check(main17.Contains("StrCpy $R6 \"\"") && main17.Contains("Setup could not write these files") && main17.Contains("antivirus exclusions"), "1.7.3.17: whatever could not be written is named once at the end, with what to do about it");
    }

    // 1.7.3.18: the app must start silently at sign-in. The filter status line was spoken at every logon, because a
    // hidden window sends every Status cue to the voice.
    {
        string mf18 = File.ReadAllText(Path.Combine(FindUp("src"), "MainForm.cs"));
        int srAt = mf18.IndexOf("void StartupReport(string text)");
        int srEnd = mf18.IndexOf("void Status(string text)", srAt);
        Check(srAt > 0 && srEnd > srAt, "1.7.3.18: there is one place for the words after a start");
        string sr = mf18.Substring(srAt, srEnd - srAt);
        Check(sr.Contains("txtStatus.Text = text") && sr.Contains("Startup.Log(\"status at start: ") && !sr.Contains("Speak") && !sr.Contains("Beep") && !sr.Contains("Notify.For"), "1.7.3.18: the startup report writes the box and the log, and never speaks or beeps");
        Check(sr.Contains("pendingStartReport = text") && sr.Contains("if (!Notify.WindowUsable(Visible, WindowState == FormWindowState.Minimized))"), "1.7.3.19: a hidden start keeps the words instead of saying them");
        Check(mf18.Contains("void AnnounceInBox(string text)") && mf18.Contains("RaiseAutomationNotification(") , "1.7.3.19: the words reach a screen reader through the box's notification, never the Windows voice");
        int shownAt = mf18.IndexOf("protected override void OnShown(EventArgs e)");
        string shown19 = mf18.Substring(shownAt, mf18.IndexOf("bool backgroundStarted", shownAt) - shownAt);
        Check(shown19.Contains("if (pendingStartReport != null)") && shown19.Contains("AnnounceInBox(text)") && shown19.Contains("pendingStartReport = null;"), "1.7.3.19: the kept words are said once when he opens the window himself");
        Check(mf18.Contains("StartupReport(notePrefix + StartNote() + (upgradedMode") && mf18.Contains("StartupReport(notePrefix + StartNote() + \"Your saved microphone is not connected yet"), "1.7.3.18: the filter status line and the missing-microphone note are startup reports, not cues");
        /* 1.7.3.59 (review item N6): the installer's audio-service note is said at the start, before anything else. */
        Check(mf18.Contains("OwnApo.TakeServiceDownNote()") && mf18.IndexOf("OwnApo.TakeServiceDownNote()") < mf18.IndexOf("if (SavedMicMissing())") && mf18.Contains("notePrefix"),
            "1.7.3.59: the installer's service-down note is read before the microphone branch and said first, so an unplugged microphone cannot swallow it");
        Check(mf18.Contains("StartupReport(\"Your saved microphone is connected now.") && mf18.Contains("StartupReport(\"Your saved microphone did not appear."), "1.7.3.18: the saved-microphone retry reports are silent too");
        Check(!mf18.Contains("Status(StartNote()") && !mf18.Contains("Status(\"Your saved microphone"), "1.7.3.18: nothing on the start path goes through the speaking Status any more");
        Check(mf18.Contains("void ReportOrStartup(bool startup, string text)") && mf18.Contains("if (startup) StartupReport(text); else Status(text);"), "1.7.3.18: a message that can come from either side picks the silent way only at a start");
        Check(mf18.Contains("ReportOrStartup(startup, \"Choose a microphone.\")") && mf18.Contains("ReportOrStartup(startup, \"No virtual cable found.") && mf18.Contains("ReportOrStartup(startup, \"Could not start: "), "1.7.3.18: the virtual cable messages are silent when they come from a start");
        Check(mf18.Contains("RestartBridge(bool startup = false)") && mf18.Contains("{ RestartBridge(startup: true); ScheduleBridgeRetry(); }") && mf18.Contains("RestartBridge(startup: true);\r\n") || mf18.Contains("RestartBridge(startup: true);\n"), "1.7.3.18: the start and its retry call the bridge with startup: true");
        int stAt = mf18.IndexOf("void Status(string text)"), stEnd = mf18.IndexOf("/// <summary>", stAt);
        string status18 = mf18.Substring(stAt, stEnd - stAt);
        Check(status18.Contains("Notify.For(") && status18.Contains("plan.Speak") && status18.Contains("plan.UiaNotification"), "1.7.3.18: the speaking Status is unchanged, so a cue he asks for still speaks");
        Check(mf18.Contains("ScreenReaderSpeech.Speak(text, settings.SpeakViaScreenReader") && mf18.Contains("void SpeakCue(string text, bool beepOn)"), "1.7.3.18: the mute, volume and device cues still go through SpeakCue");
        Check(mf18.Contains("OnDefaultDeviceChanged") && mf18.Contains("settings.SayDeviceChanges"), "1.7.3.18: the default device change cue is untouched");
    }

    // 1.7.3.20: the Setup file carries the app's name, and an install from before the rename can still update once.
    {
        string P3 = Updater.DownloadPrefix;
        var both = new[]
        {
            new ReleaseAsset("MicTune-1.7.3.20-Setup.exe", P3 + "v1.7.3.20/MicTune-1.7.3.20-Setup.exe", 10),
            new ReleaseAsset("MicTune-1.7.3.20-Setup.exe.sha256", P3 + "v1.7.3.20/MicTune-1.7.3.20-Setup.exe.sha256", 1),
            new ReleaseAsset("SoundSetup-1.7.3.20-Setup.exe", P3 + "v1.7.3.20/SoundSetup-1.7.3.20-Setup.exe", 10),
            new ReleaseAsset("SoundSetup-1.7.3.20-Setup.exe.sha256", P3 + "v1.7.3.20/SoundSetup-1.7.3.20-Setup.exe.sha256", 1),
        };
        Check(Updater.PickSetup(both)?.Name == "SoundSetup-1.7.3.20-Setup.exe", "1.7.3.20: a release carrying both names gives the SoundSetup Setup, whichever order they are listed in");
        Check(Updater.PickSetup(both.Reverse())?.Name == "SoundSetup-1.7.3.20-Setup.exe", "1.7.3.20: the same, with the assets the other way round");
        var oldOnly = both.Where(a => a.Name.StartsWith("MicTune-")).ToArray();
        Check(Updater.PickSetup(oldOnly)?.Name == "MicTune-1.7.3.20-Setup.exe", "1.7.3.20: a release that still has only the old MicTune name is still usable, so an older install updates once");
        var chosen = Updater.PickSetup(both);
        Check(chosen != null && Updater.PickChecksum(both, chosen.Name)?.Name == chosen.Name + ".sha256", "1.7.3.20: the checksum file follows the Setup that was picked");
        Check(Updater.PickSetup(new List<ReleaseAsset> { new ReleaseAsset("SoundSetup-1.7.3.20-Portable.zip", P3 + "v1.7.3.20/SoundSetup-1.7.3.20-Portable.zip", 10) }) == null, "1.7.3.20: a portable zip is never mistaken for the Setup");
        string brs20 = File.ReadAllText(Path.Combine(FindUp("installer"), "..", "build-release.sh"));
        Check(brs20.Contains("-DOUTFILE=\"$OUT/SoundSetup-$V-Setup.exe\"") && brs20.Contains("sha256sum \"SoundSetup-$V-Setup.exe\" > \"SoundSetup-$V-Setup.exe.sha256\"") && !brs20.Contains("MicTune-$V-Setup"), "1.7.3.20: the build writes SoundSetup-<version>-Setup.exe and its checksum, and nothing under the old name");
        Check(nsi2.Contains("!define OUTFILE \"SoundSetup-${VERSION}-Setup.exe\""), "1.7.3.20: the installer's own default output name is the SoundSetup one");
        string readme20 = File.ReadAllText(Path.Combine(FindUp("installer"), "..", "publish", "README.txt"));
        Check(readme20.Contains("Run SoundSetup-1.7.3.59-Setup.exe.") && !readme20.Contains("MicTune-1.7.3.46-Setup.exe"), "1.7.3.20: the Read me tells him to run the SoundSetup Setup");
    }

    // 1.7.3.21: the mute hotkey mutes the microphone chosen in the app, not the Windows default recording device.
    {
        Check(MuteChoice.Choose(hasAppDeviceId: true, appDeviceExists: true) == MuteChoice.Target.AppDevice, "1.7.3.21: a chosen microphone that is connected is the one that gets muted");
        Check(MuteChoice.Choose(hasAppDeviceId: false, appDeviceExists: false) == MuteChoice.Target.WindowsDefault, "1.7.3.21: with no microphone chosen at all the Windows default is used, as every version before this did");
        Check(MuteChoice.Choose(hasAppDeviceId: true, appDeviceExists: false) == MuteChoice.Target.MissingAppDevice, "1.7.3.21: a chosen microphone that is unplugged or gone mutes nothing, and never falls back to the Windows default");
        Check(MuteChoice.MissingCue(null).StartsWith("The microphone chosen in SoundSetup is not connected") && MuteChoice.MissingCue("USB Mic").Contains("(USB Mic)"), "1.7.3.21: the missing-microphone cue names the device when it is known");
        string audio21 = File.ReadAllText(Path.Combine(FindUp("src"), "Audio.cs"));
        int ts = audio21.IndexOf("public static Outcome ToggleSelected(string? appEndpointId)");
        int te = audio21.IndexOf("/// <summary>\n/// 1.7.3.5:", ts);
        string toggle = audio21.Substring(ts, te - ts);
        Check(toggle.Contains("en.GetDevice(appEndpointId!)") && toggle.Contains("app.AudioEndpointVolume.Mute = now") && toggle.IndexOf("en.GetDevice") < toggle.IndexOf("GetDefaultAudioEndpoint"), "1.7.3.21: the chosen endpoint is opened by its ID and muted, before any default endpoint is considered");
        Check(toggle.Contains("Target.MissingAppDevice") && toggle.IndexOf("MissingAppDevice") < toggle.IndexOf("GetDefaultAudioEndpoint"), "1.7.3.21: a missing chosen microphone returns before the default endpoint code runs");
        string form21 = File.ReadAllText(Path.Combine(FindUp("src"), "MainForm.cs"));
        Check(form21.Contains("string? id = SelectedMic?.Id ?? settings.DeviceId;") && form21.Contains("MicMute.ToggleSelected(id)"), "1.7.3.21: the window hands the mute the microphone it shows in its own list, and the saved choice when the list is not filled yet");
        Check(form21.Contains("MuteChoice.Target.MissingAppDevice") && form21.Contains("MuteChoice.MissingCue(outcome.DeviceName)"), "1.7.3.21: a missing microphone is said in the window instead of muting something else");
        Check(!form21.Contains("MicMute.Toggle("), "1.7.3.21: the old role-default mute is no longer called from the window");
        Check(form21.Contains("text = micMuted ? \"Mic muted\" : \"Mic on\";") && form21.Contains("trayMute.Checked = micMuted;") && form21.Contains("SpeakCue(text, beepOn);"), "1.7.3.21: the cue, the tray tick and the status line are unchanged");
    }

    // 1.7.3.22: the filter is built from source again, says which build it is, and has a mains hum notch.
    {
        var st22 = new Settings();
        Check(!st22.HumOn && st22.HumBaseHz == 60, "1.7.3.22: the hum notch starts off, at 60 Hz, so a fresh install sounds exactly as before");
        string own22 = File.ReadAllText(Path.Combine(FindUp("src"), "OwnApo.cs"));
        Check(own22.Contains("public static bool WriteHum(bool on, int baseHz, string? profileGuid = null)") && own22.Contains("k.SetValue(\"HumOn\", on ? 1 : 0, RegistryValueKind.DWord)") && own22.Contains("k.SetValue(\"HumBase\", b, RegistryValueKind.DWord)"), "1.7.3.22: the app writes HumOn and HumBase, in the same names the filter reads");
        Check(own22.Contains("bool ok = WriteToKey(ParamsPath, W);") && own22.Contains("if (profileGuid != null) ok &= WriteToKey(ProfilePath(profileGuid), W);"), "1.7.3.22: the hum setting goes to the microphone's own profile and to the global fallback, like the other parameters");
        Check(own22.Contains("public static string LoadedFilterVersion()") && own22.Contains("k?.GetValue(\"FilterVersion\") as string"), "1.7.3.22: the app can read which filter build Windows loaded");
        string mf22 = File.ReadAllText(Path.Combine(FindUp("src"), "MainForm.cs"));
        Check(mf22.Contains("AddRow(table, \"&Remove mains hum:\", cmbHum, ref tab)") && mf22.Contains("cmbHum.AccessibleName = \"Remove mains hum\"") && mf22.Contains("cmbHum.AccessibleDescription = \"Takes the mains hum"), "1.7.3.22: the hum control has its own row, with a name and a description a screen reader reads");
        Check(mf22.Contains("cmbHum.Items.Add(\"Off\")") && mf22.Contains("cmbHum.Items.Add(\"On, 60 Hz\")") && mf22.Contains("cmbHum.Items.Add(\"On, 50 Hz\")"), "1.7.3.22: the values are Off, On 60 Hz and On 50 Hz, spoken as they are written");
        Check(mf22.Contains("settings.HumOn = cmbHum.SelectedIndex > 0;") && mf22.Contains("settings.HumBaseHz = cmbHum.SelectedIndex == 2 ? 50 : 60;") && mf22.Contains("settings.Save();") && mf22.Contains("ApplyHum();"), "1.7.3.22: choosing a value saves it and pushes it to the filter straight away");
        Check(mf22.Contains("cmbHum.SelectedIndex = settings.HumOn ? (settings.HumBaseHz == 50 ? 2 : 1) : 0;"), "1.7.3.22: the window shows the saved choice again at the next start");
        Check(mf22.Contains("OwnApo.WriteHum(settings.HumOn, settings.HumBaseHz, pg);"), "1.7.3.22: the hum setting is written with every other parameter when the app syncs the filter");
        Check(mf22.Contains("OwnApo.LoadedFilterVersion()"), "1.7.3.22: the health log records which filter build is running");
        string cpp22 = File.ReadAllText(Path.Combine(FindUp("apo"), "MicTuneAPO.cpp"));
        Check(cpp22.Contains("m.hum.on = ReadDwordFrom(key, L\"HumOn\", 0) == 1;") && cpp22.Contains("DWORD b = ReadDwordFrom(key, L\"HumBase\", 60); m.hum.base_hz = b == 50 ? 50 : 60;"), "1.7.3.22: the filter reads the hum setting, and anything but 50 means 60");
        Check(cpp22.Contains("s->chainOn = m.eq.on || m.dyn.comp_on || m.sib.on || m.hum.on;"), "1.7.3.22: the chain runs when only the hum notch is on");
        Check(cpp22.Contains("#define MT_FILTER_VERSION MM_BUILD_VERSION_W") && cpp22.Contains("LiveSetStr(L\"FilterVersion\", MT_FILTER_VERSION);"), "1.7.3.22: the filter writes its own build number when it starts");
        string chain22 = File.ReadAllText(Path.Combine(FindUp("plugin"), "mm_chain.h"));
        Check(chain22.Contains("#include \"mm_humcancel.h\"") && chain22.IndexOf("mm_chain_hum_sample(c, x, nc);") < chain22.IndexOf("mm_eq_sample(&c->eq, x, nc);"), "1.7.3.22: the hum stage runs before the equalizer, as he asked (1.7.3.25: the stage is the canceler)");
        string hum22 = File.ReadAllText(Path.Combine(FindUp("plugin"), "mm_hum.h"));
        Check(hum22.Contains("#define MM_HUM_CUTS 6") && hum22.Contains("#define MM_HUM_Q_BASE 20.0") && hum22.Contains("#define MM_HUM_Q_HARM 25.0") && hum22.Contains("#define MM_HUM_DEPTH_DB (-30.0)") && hum22.Contains("#define MM_HUM_HARM_DB (-18.0)"), "1.7.3.24: six cuts, 30 dB deep on the fundamental at Q 20, 18 dB on the harmonics at Q 25");
        Check(!hum22.Contains("malloc") && !hum22.Contains("new ") && !hum22.Contains("free("), "1.7.3.22: the notch allocates nothing, so it is safe on the audio thread");
        string brs22 = File.ReadAllText(Path.Combine(FindUp("installer"), "..", "build-release.sh"));
        Check(brs22.Contains("tests-linux/hum_test") && brs22.Contains("HUM CANCELER TEST FAILED"), "1.7.3.22: the build runs the hum test and stops if it fails");
        Check(brs22.Contains("rm -f apo/*.lib apo/*.pdb"), "1.7.3.22: the filter build's compiler leftovers are removed before packaging");
        string diag22 = File.ReadAllText(Path.Combine(FindUp("installer"), "..", "publish", "diagnose.ps1"));
        Check(diag22.Contains("FilterVersion"), "1.7.3.22: the diagnose output names the filter build that is loaded");
    }

    // 1.7.3.23: the repository was renamed, and the updater must find the release under the new name and still accept
    // one published under the old name.
    {
        Check(Updater.Repo == "SoundSetup" && Updater.LatestApiUrl == "https://api.github.com/repos/JC-Fries-Studio/SoundSetup/releases/latest", "1.7.3.23: the updater asks for releases in the SoundSetup repository");
        Check(Updater.DownloadPrefix == "https://github.com/JC-Fries-Studio/SoundSetup/releases/download/", "1.7.3.23: downloads come from the SoundSetup release path");
        string P4 = Updater.DownloadPrefix;
        string Q4 = "https://github.com/JC-Fries-Studio/MicTune/releases/download/";
        var newRepo = new List<ReleaseAsset>
        {
            new ReleaseAsset("SoundSetup-1.7.3.21-Setup.exe", P4 + "v1.7.3.21/SoundSetup-1.7.3.21-Setup.exe", 10),
            new ReleaseAsset("SoundSetup-1.7.3.21-Setup.exe.sha256", P4 + "v1.7.3.21/SoundSetup-1.7.3.21-Setup.exe.sha256", 1),
            new ReleaseAsset("SoundSetup-1.7.3.21-portable.zip", P4 + "v1.7.3.21/SoundSetup-1.7.3.21-portable.zip", 10),
        };
        Check(Updater.PickSetup(newRepo)?.Name == "SoundSetup-1.7.3.21-Setup.exe", "1.7.3.23: a release under the new repository name is found, which is the case the updater refused");
        Check(Updater.PickChecksum(newRepo, "SoundSetup-1.7.3.21-Setup.exe")?.Name == "SoundSetup-1.7.3.21-Setup.exe.sha256", "1.7.3.23: and its checksum file with it");
        var oldRepo = new List<ReleaseAsset> { new ReleaseAsset("SoundSetup-1.7.3.20-Setup.exe", Q4 + "v1.7.3.20/SoundSetup-1.7.3.20-Setup.exe", 10) };
        Check(Updater.PickSetup(oldRepo)?.Name == "SoundSetup-1.7.3.20-Setup.exe", "1.7.3.23: a release still published under the old MicTune path is accepted too");
        var foreign = new List<ReleaseAsset> { new ReleaseAsset("SoundSetup-1.7.3.21-Setup.exe", "https://example.invalid/SoundSetup-1.7.3.21-Setup.exe", 10) };
        Check(Updater.PickSetup(foreign) == null, "1.7.3.23: a Setup from anywhere but this repository's releases is still refused");
        Check(Updater.PickSetup(newRepo)?.Name == "SoundSetup-1.7.3.21-Setup.exe" && Updater.ParseRelease("{\"tag_name\":\"v1.7.3.21\",\"assets\":[]}")?.Version == new Version(1,7,3,21), "1.7.3.23: the tag is still read the same way, so the release version is unchanged");
    }
    Check(!nsi2.Contains("EAPO_URL") && !nsi2.Contains("--apo-refresh") && nsi2.Contains("Delete /REBOOTOK \"$INSTDIR\\MicTuneAPO.dll\""), "Installer: no Equalizer APO download prompt or refresh; uninstall deletes the filter file at restart if locked");
    Check(nsi2.Contains("--ownapo-refresh-recovery"), "Installer: refreshes recovery.bat of an installed own filter");
    string ownSrc = File.ReadAllText(Path.Combine(FindUp("src"), "OwnApo.cs"));
    Check(ownSrc.Contains("static void DeleteFx") && ownSrc.Contains("Step(\"delete the filter settings of microphone \"") && ownSrc.Contains("delete after taking ownership") && ownSrc.Contains("ElevatedRefreshRecovery"), "OwnApo: Remove names the failing step, retries after ownership, then reg.exe");
    Check(bat.Contains("schtasks /create /tn MicTuneRecovery") && bat.Contains("/ru SYSTEM") && bat.Contains("recovery.bat\\\" /system") && bat.Contains("RESULT=OK") && bat.Contains("schtasks /delete /tn MicTuneRecovery"), "OwnApo: recovery.bat falls back to a one-time SYSTEM task, waits for RESULT, and deletes the task");
    Check(bat.IndexOf("step 1") < bat.IndexOf("step 2") && bat.IndexOf("step 2") < bat.IndexOf("OwnApoEndpoint /f") && bat.Contains(":system") && bat.Contains("-ShowOnly"), "OwnApo: recovery order: administrator first, SYSTEM second, marker last; owner and permissions printed");
    Check(ps.Contains("-ShowOnly") == false && ps.Contains("$ShowOnly") && ps.Contains("Get-Acl") && ps.Contains("take ownership of") && ps.Contains("NOT enabled") && ps.Contains("FxProperties"), "OwnApo: own-key.ps1 prints each ownership step and its Windows error");
    { string apoSrc = File.ReadAllText(Path.Combine(FindUp("apo"), "MicTuneAPO.cpp"));
      Check(apoSrc.Contains("u32MaxInstances = 0xFFFFFFFF") && ownSrc.Contains("\"MaxInstances\", unchecked((int)0xFFFFFFFF)"), "APO: unlimited instances in both the DLL and the registry (a limit of 1 may have made the mic silent)"); }
    { string apoSrc2 = File.ReadAllText(Path.Combine(FindUp("apo"), "MicTuneAPO.cpp"));
      Check(apoSrc2.Contains("m_fallbacks++") && apoSrc2.Contains("LiveBlocks") && apoSrc2.Contains("LiveStages") && apoSrc2.Contains("L\"Stages\", 7") && apoSrc2.Contains("LiveLockChannels"), "APO: silent-output fallback, stage switch (Stages) and live diagnostics are present"); }
    { string apoSrc3 = File.ReadAllText(Path.Combine(FindUp("apo"), "MicTuneAPO.cpp"));
      Check(apoSrc3.Contains("apo-load.log") && apoSrc3.Contains("DLL loaded (DllMain attach)") && apoSrc3.Contains("DllGetClassObject called") && apoSrc3.Contains("LockForProcess;") && apoSrc3.Contains("first block seen") && apoSrc3.Contains("Initialize ok") && apoSrc3.Contains("Factory CreateInstance result") && apoSrc3.Contains("APO QueryInterface") && apoSrc3.Contains("Factory LockServer") && apoSrc3.Contains("GetRegistrationProperties called") && apoSrc3.Contains("Initialize called") && apoSrc3.Contains("u32MinorVersion = 4"), "APO: file log at load, class object, initialize, lock and first block");
      Check(apoSrc3.Contains("QueryInner") && apoSrc3.Contains("struct InnerUnknown") && apoSrc3.Contains("m_outer->QueryInterface") && apoSrc3.Contains("new (std::nothrow) MicTuneAPO(pOuter)") && !apoSrc3.Contains("return CLASS_E_NOAGGREGATION"), "APO: supports COM aggregation (Windows creates the filter with an outer IUnknown; the 1.5.5 log showed the refusal)");
      Check(apoSrc3.Contains("if (i == 0) AddRefInner(); else m_outer->AddRef();"), "APO: aggregation counts interface pointers on the outer object (1.5.5 crashed audiodg by counting the inner)");
      Check(apoSrc3.Contains("struct Snap") && apoSrc3.Contains("LoadSnap") && apoSrc3.Contains("ApplyFields"), "APO: one Snap value holds all settings, loaded at once");
      Check(apoSrc3.Contains("TakeNewSettings") && apoSrc3.Contains("m_stageSeq") && apoSrc3.Contains("CreateThread") && apoSrc3.Contains("settings changed, live reload"), "APO: worker thread live-reloads settings (1.5.6); APOProcess only takes the published snapshot");
      Check(apoSrc3.Contains("L\"Demo\", 0") && apoSrc3.Contains("m_demo"), "APO: Demo registry switch (1 = much quieter, 2 = silence) to prove the app hears the filter");
      Check(apoSrc3.Contains("mono mix active") && apoSrc3.Contains("nothing to mix") && apoSrc3.Contains("LiveMono"), "APO: mono clarity log and LiveMono (1.5.7): active on 2+ channels, explains a 1-channel stream");
      Check(apoSrc3.Contains("MT_PKEY_AudioEndpointGUID") && apoSrc3.Contains("0x1da5d803") && apoSrc3.Contains("pAPOEndpointProperties") && apoSrc3.Contains("endpoint id read"), "APO: reads its own microphone id from the endpoint property store (1.5.8, like Equalizer APO)");
      Check(apoSrc3.Contains("ActiveEndpoint") && apoSrc3.Contains("endpointOff") && apoSrc3.Contains("this microphone is not the active one") && apoSrc3.Contains("act as active"), "APO: active-microphone switch with act-as-active fallback (1.5.8)");
      Check(apoSrc3.Contains("Devices") && apoSrc3.Contains("profileUsed") && apoSrc3.Contains("per-microphone settings profile in use"), "APO: per-microphone settings profile key (1.5.8)");
      { int b0 = apoSrc3.IndexOf("void TakeNewSettings()"); int b1 = apoSrc3.IndexOf("// The object's own reference count"); string tk = apoSrc3.Substring(b0, b1 - b0);
        Check(!tk.Contains("ApoLog") && !tk.Contains("RegOpenKey") && !tk.Contains("RegGetValue") && !tk.Contains("CreateFile"), "APO: TakeNewSettings does no file or registry I/O (it runs on the sound path)"); }
      Check(apoSrc3.Contains("static HRESULT NegotiateFormat") && apoSrc3.Contains("class MtMediaType") && apoSrc3.Contains("return S_FALSE") && apoSrc3.Contains("IsFloat32(want)") && apoSrc3.Contains("other.fFramesPerSecond == want.fFramesPerSecond"), "APO: format check like the SDK base class (float32 only, in/out must match, S_FALSE with a suggestion)");
      Check(apoSrc3.Contains("g_logLines) > 400") && apoSrc3.Contains("MtCrashLogger") && apoSrc3.Contains("AddVectoredExceptionHandler"), "APO: log capped at 400 lines, crash recorder present");
      { int a0 = apoSrc3.IndexOf("STDMETHOD_(void, APOProcess)"); int a1 = apoSrc3.IndexOf("STDMETHOD_(UINT32, CalcInputFrames)"); string rt = apoSrc3.Substring(a0, a1 - a0);
        Check(!rt.Contains("ApoLog") && !rt.Contains("LiveSet") && !rt.Contains("RegSetKeyValue") && !rt.Contains("CreateFile"), "APO: no file or registry I/O in APOProcess (the sound path)"); }
      Check(ownSrc.Contains("CommonApplicationData") && ownSrc.Contains("\"MicTune\"") && ownSrc.Contains("FileSystemRights.Modify"), "OwnApo: Install makes C:\\ProgramData\\MicTune writable for the audio service, the folder the filter and the VST host use");
      string pub = FindUp("publish");
      string dps = File.ReadAllText(Path.Combine(pub, "diagnose.ps1")); string dbat = File.ReadAllText(Path.Combine(pub, "diagnose.bat"));
      Check(dbat.Contains("diagnose.ps1") && dbat.Contains("pause") && dbat.Contains("\r\n"), "diagnose.bat: runs diagnose.ps1, stays open, CRLF");
      Check(dps.Contains("OwnApoEndpoint") && dps.Contains("MMDevices") && dps.Contains("InprocServer32") && dps.Contains("DisableProtectedAudioDG") && dps.Contains("apo-load.log") && dps.Contains("icacls") && dps.Contains("Program Files") && dps.Contains("Send me that file") && dps.Contains("Interface questions and answers") && dps.Contains("SoundSetup-diagnose.txt"), "diagnose.ps1: endpoint, microphones, registration, DLL path/ACL, log, final line");
      string[] bad = { "Set-ItemProperty", "New-ItemProperty", "Remove-Item", "reg add", "reg delete", "Set-Acl", "icacls $f.FullName /", "Stop-Service", "Restart-Service", "Set-Content -Path $env", "Out-File" };
      Check(!bad.Any(x => dps.Contains(x) || dbat.Contains(x)), "diagnose: read only (no registry/ACL/service writes)");
      Check(dps.All(ch => ch < 128), "diagnose.ps1: ASCII only");
      {
        /* 1.7.3.44: diagnose.ps1 has to actually parse. There is no PowerShell on the build box, so this reads the file the
           way its tokenizer does for the part that broke it: single-quoted strings, the '' escape inside them, # comments
           and the @' ... '@ here-string. An apostrophe inside a single-quoted string ends the string early, which is what
           1.7.3.43 shipped at line 171 ("a slot's host could not run"): "Unexpected token 's' in expression or statement",
           then a cascade of missing ) and } that hid everything else. It also fails on a line whose quotes do not close. */
        var problems = new List<string>();
        bool inHere = false;
        var dlines = dps.Replace("\r\n", "\n").Split('\n');
        for (int ln = 0; ln < dlines.Length; ln++)
        {
          string ln2 = dlines[ln];
          if (inHere) { if (ln2.TrimEnd().EndsWith("'@")) inHere = false; continue; }
          if (ln2.TrimEnd().EndsWith("@'")) { inHere = true; continue; }
          bool inStr = false;
          for (int i = 0; i < ln2.Length; i++)
          {
            char c = ln2[i];
            if (c == '\'')
            {
              if (inStr && i + 1 < ln2.Length && ln2[i + 1] == '\'') { i++; continue; }
              inStr = !inStr; continue;
            }
            if (c == '#' && !inStr) break;
            if (inStr && char.IsLetter(c) && i + 2 < ln2.Length && ln2[i + 1] == '\'' && char.IsLetter(ln2[i + 2]))
            {
              int from = Math.Max(0, i - 20);
              problems.Add("line " + (ln + 1) + " has an apostrophe inside a single-quoted string: " + ln2.Substring(from, Math.Min(60, ln2.Length - from)));
            }
          }
          if (inStr) problems.Add("line " + (ln + 1) + " has a single-quoted string that does not close");
        }
        Check(problems.Count == 0, "1.7.3.44: every single-quoted string in diagnose.ps1 closes and holds no apostrophe, so the script parses (" + problems.Count + " problem(s)" + (problems.Count > 0 ? ": " + string.Join(" | ", problems.Take(2)) : "") + ")");
      }
    }
    string a = OwnApo.InstallArgs("abc", VoiceParams.Of(VoicePreset.Voice));
    Check(a == "--ownapo-install abc 1 50 60 1 -520 150 1", "OwnApo: install args encode the Voice preset (" + a + ")");
}
Check(OwnApo.ClsidText != "{" + "EACD2258-FCAC-4FF4-B36D-419E924A6D79" + "}", "OwnApo: separate CLSID from Equalizer APO");

// Files for the C version's comparison test (tests-linux/voice_test.c reads them): a speech-like signal with hiss and a click.
if (Environment.GetEnvironmentVariable("MICTUNE_DUMP") is string dumpDir && dumpDir.Length > 0)
{
    const int R = 48000; int n = R * 3;
    uint seed = 12345; double Rnd() { seed = seed * 1664525u + 1013904223u; return (seed >> 8) / (double)(1 << 24) * 2 - 1; }
    var x = new float[n];
    for (int i = 0; i < n; i++)
    {
        double env = ((i / (R / 4)) % 2 == 1) ? 1 : 0;
        x[i] = (float)(0.003 * Rnd() * 1.7320508 + env * 0.15 * (Math.Sin(2 * Math.PI * 200 * i / R) + 0.5 * Math.Sin(2 * Math.PI * 2400 * i / R)) * 0.6 + (i % 9000 < 40 ? 0.0 : 0.0));
    }
    x[R + 7] += 0.5f; x[R + 8] += 0.45f; x[R + 9] += 0.3f;
    var y = MicChain.RenderStages(x, VoiceParams.Of(VoicePreset.Voice), R);
    var yb = new byte[n * 4]; var xb = new byte[n * 4];
    Buffer.BlockCopy(x, 0, xb, 0, xb.Length); Buffer.BlockCopy(y, 0, yb, 0, yb.Length);
    File.WriteAllBytes(Path.Combine(dumpDir, "voice_in.f32"), xb); File.WriteAllBytes(Path.Combine(dumpDir, "voice_cs_out.f32"), yb);
    /* 1.7.3.31: one dump per stage, so a difference can be traced to the stage that makes it */
    var st = MicChain.RenderStageDumps(x, VoiceParams.Of(VoicePreset.Voice), R);
    string[] stName = { "voice_cs_1_hp.f32", "voice_cs_2_declick.f32", "voice_cs_3_nr.f32", "voice_cs_4_gate.f32" };
    for (int k = 0; k < st.Length; k++) { var sb = new byte[n * 4]; Buffer.BlockCopy(st[k], 0, sb, 0, sb.Length); File.WriteAllBytes(Path.Combine(dumpDir, stName[k]), sb); }
    /* 1.7.3.31: the numbers the C# side actually rendered with, so the C side cannot be tested against a different
       preset by accident. It was: the C test was still on the pre-1.7.3.22 numbers (80 Hz, 10 dB) while the app's
       Voice preset had moved to 50 Hz and 6 dB, and that difference alone looked like a 20 sample delay and 1.9 %. */
    var vp = VoiceParams.Of(VoicePreset.Voice);
    File.WriteAllText(Path.Combine(dumpDir, "voice_params.txt"),
        FormattableString.Invariant($"highpass={vp.HighPassHz}\nnoise={vp.NoiseReductionDb}\ngate={(vp.GateOn ? 1 : 0)}\ngate_db={vp.GateDb}\ngate_range={vp.GateRangeDb}\ndeclick={(vp.DeClick ? 1 : 0)}\nrate={R}\n"));
    Console.WriteLine("dumped voice test files to " + dumpDir);
}

// ---- 1.7.0 VST app side ----
{
    string srcDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "src");
    string root = Path.GetFullPath(Path.Combine(srcDir, ".."));
    string nsi7 = File.ReadAllText(Path.Combine(root, "installer", "MicTune.nsi")), mf7 = File.ReadAllText(Path.Combine(srcDir, "MainForm.cs")), apo7 = File.ReadAllText(Path.Combine(root, "apo", "MicTuneAPO.cpp"));
    Check(nsi7.Contains("MicTuneVstHost.exe") && nsi7.Contains("MicTuneTestVst.dll") && !nsi7.Contains("File \"${SRCDIR}\\use-1.6.2-filter.bat\"") && !nsi7.Contains("File \"${SRCDIR}\\fallback"), "1.7.3.0: Setup carries the VST host and the test plugin, and no longer the 1.6.2 fallback");
    Check(mf7.Contains("new VstForm") && mf7.Contains("Alt+&K"), "1.7.0: main window opens the VST window with Alt+K");
    Check(apo7.Contains("ReadApoDword(L\"VstHostOn\", 0) == 1") && apo7.Contains("hostReady"), "1.7.0: VST is off unless VstHostOn is 1, and blocks go to the host only when a plugin is loaded");
    Check(!File.Exists(Path.Combine(root, "apo", "fallback", "MicTuneAPO-1.6.2.dll")) && !File.Exists(Path.Combine(root, "publish", "use-1.6.2-filter.bat")), "1.7.3.0: the 1.6.2 filter file and its swap script are gone (Alt+Y and recovery.bat are the way back)");
}
{
    var vi = Vst.ParseInfo("state=loaded\nfile=loudmax64.dll\nname=LoudMax\nvendor=Someone\nupdated=2026-12-07 06:00:00\ninputs=2\noutputs=2\ndelay=0\nchunks=1\nparams=2\np0=Thresh|-3.0|dB|0.800000\np1=Out|0.0|dB|0.5\nchunk=AAEC\n");
    Check(vi.Loaded && vi.Name == "LoudMax" && vi.Params.Count == 2 && vi.Params[0].Display == "-3.0" && Near((float)vi.Params[1].Value, 0.5f) && vi.ChunkBase64 == "AAEC" && vi.HasChunks, "VST info text is read");
    Check(!Vst.ParseInfo("state=failed: x\n").Loaded && Vst.ParseInfo("garbage\n\np=1\nstate=none").State == "none", "VST info: failed state and garbage lines do not crash");
    Check(Vst.ParseInfo("p0=a|b|c|9.5\n").Params[0].Value == 1.0 && Vst.ParseInfo("p0=a|b|c\n").Params.Count == 0, "VST info: value clamped, short line ignored");
    Check(Vst.ParamsText(new[] { (3, 0.5), (7, 2.0) }) == "3=0.500000;7=1.000000", "VST parameter text is invariant culture and clamped");
    /* 1.7.3.33: the latency readout. The plugin's delay is shown in samples and in milliseconds, from the rate the host
       writes with it, and it is named as the filter's own delay plus the plugin's. */
    {
        var li = Vst.ParseInfo("state=loaded\nname=LoudMax\nrate=48000\ninputs=2\noutputs=2\ndelay=480\nparams=0\n");
        Check(li.Rate == 48000 && li.Delay == 480 && Vst.StateText(li, true, true).Contains("Latency: 480 samples (10.0 ms)"),
            "1.7.3.33: the VST window shows the plugin's latency in samples and milliseconds");
        var li2 = Vst.ParseInfo("state=loaded\nname=X\ndelay=0\nparams=0\n");
        Check(!Vst.StateText(li2, true, true).Contains("Latency:"), "1.7.3.33: a plugin that reports no delay says nothing about latency");
    }
    // 1.7.3.35: the chain of up to four plugins, in a readable order
    {
        bool Eq(int[] a, int[] b) => a.Length == b.Length && a.Zip(b).All(t => t.First == t.Second);
        Check(Eq(Vst.ParseChain("2,1"), new[] { 1, 0 }) && Eq(Vst.ParseChain("3"), new[] { 2 }) && Eq(Vst.ParseChain("4,2,1,3"), new[] { 3, 1, 0, 2 }),
            "1.7.3.35: the chain text reads back in order (\"2,1\" runs slot 2 then slot 1)");
        Check(Vst.ParseChain(null).Length == 0 && Vst.ParseChain("").Length == 0 && Vst.ParseChain("  ").Length == 0,
            "1.7.3.35: nothing chained is an empty chain, not a guess");
        Check(Eq(Vst.ParseChain("2,2,9,0,x"), new[] { 1 }), "1.7.3.35: a slot listed twice runs once, and 9 or 0 cannot be a slot");
        Check(Vst.ChainText(new[] { 1, 0 }) == "2,1" && Vst.ChainText(new[] { 2 }) == "3" && Vst.ChainText(Array.Empty<int>()) == "",
            "1.7.3.35: the chain is written for a person to read, 1 to 4");
        Check(Vst.ChainText(Vst.ParseChain("4,2,1")) == "4,2,1" && Vst.ChainText(Vst.ParseChain("3,3,3")) == "3",
            "1.7.3.35: reading and writing the chain does not change the order, and never repeats a slot");
        string srcDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "src"), root = Path.GetFullPath(Path.Combine(srcDir, ".."));
        string ap35 = File.ReadAllText(Path.Combine(root, "apo", "MicTuneAPO.cpp")), hc35 = File.ReadAllText(Path.Combine(root, "apo", "MicTuneVstHost.c")), v35 = File.ReadAllText(Path.Combine(srcDir, "Vst.cs"));
        Check(ap35.Contains("VstSlotOn%d") && ap35.Contains("L\"VstPlugin\"") && hc35.Contains("RegStrSlot(L\"VstPlugin\""),
            "1.7.3.35: slot 1 still answers to the old unsuffixed VstPlugin/VstSlotOn names");
        Check(ap35.Contains("MicTuneVstHost32.exe") && ap35.Contains("PluginIs32"), "1.7.3.35: a 32-bit plugin gets the 32-bit host, chosen from the plugin's own file header");
        Check(v35.Contains("EnsureChain") && ap35.Contains("VstChain"), "1.7.3.35: a chain that was never written takes over the single plugin as slot 1, and the filter reads VstChain");
        // 1.7.3.36: the crackle fix. The order is published as one word the sound thread reads atomically, and the plugin
        // file is looked up where the host looks for it, so a 32-bit plugin really gets the 32-bit host.
        Check(ap35.Contains("volatile LONG m_vstChainWord") && ap35.Contains("static int ChainDecode") && ap35.Contains("InterlockedCompareExchange(&m_vstChainWord, 0, 0)") && !ap35.Contains("m_vstOrder[k]"),
            "1.7.3.36: the chain's order is one atomic word, so the sound thread can never walk a half-updated order");
        Check(ap35.Contains("static void VstPollDone") && ap35.Contains("WaitForSingleObject(done, 0)") && !ap35.Contains("WaitForSingleObject(v.done, MMVL_WAIT_MS)"),
            "1.7.3.36: the sound thread polls for the answer with a zero timeout inside a budget, so a late slot cannot hold it past the block");
        Check(ap35.Contains("static bool PluginIs32(const wchar_t* name)") && ap35.Contains("ProgramData\\\\MicTune\\\\plugins\\\\%ls"),
            "1.7.3.36: the plugin's own file is opened in C:\\ProgramData\\MicTune\\plugins before its header is read, so a 32-bit plugin gets the 32-bit host");
    }
    // 1.7.3.40: a volume press has its own thread, and a cached process identity is checked before it is trusted.
    {
        Check(VolumeKeys.CacheTrusted(5000, 4000, 1000, false) && VolumeKeys.CacheTrusted(5000, 1000, 1000, true) && !VolumeKeys.CacheTrusted(5000, 1000, 1000, false),
            "1.7.3.40: a fresh cache entry is trusted, an older one only while the process behind that id is still the same one");
        string srcDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "src");
        string au40 = File.ReadAllText(Path.Combine(srcDir, "Audio.cs")), mf40 = File.ReadAllText(Path.Combine(srcDir, "MainForm.cs")), vt40 = File.ReadAllText(Path.Combine(srcDir, "VolumeThread.cs"));
        Check(vt40.Contains("SoundSetup Volume Keys") && vt40.Contains("ApartmentState.MTA") && vt40.Contains("public static void EnsureOn()"),
            "1.7.3.40: the volume path has a thread of its own, MTA like the other Core Audio thread, with the same guard");
        Check(au40.Contains("VolumeThread.EnsureOn();") && au40.Contains("SameProcessStart(processId, hit.Start)"),
            "1.7.3.40: the volume entry points check the volume thread, and a cached identity carries its process start time");
        Check(mf40.Contains("VolumeThread.Invoke(() => Volume.StepApp(") && mf40.Contains("VolumeThread.Invoke(() => Volume.StepMain("),
            "1.7.3.40: the hotkey runs the volume step on the volume thread, so a recording holding the audio thread cannot delay a press");
        Check(au40.Contains("p.StartTime.ToUniversalTime().Ticks"),
            "1.7.3.40: the start time is read from the process and compared, so a reused process id is resolved again");
    }
    // 1.7.3.39: the review's findings, on the side the app tests can reach.
    {
        string srcDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "src"), root = Path.GetFullPath(Path.Combine(srcDir, ".."));
        string ap39 = File.ReadAllText(Path.Combine(root, "apo", "MicTuneAPO.cpp")), lk39 = File.ReadAllText(Path.Combine(root, "apo", "mm_vst_link.h"));
        string gd39 = File.ReadAllText(Path.Combine(root, "apo", "mm_slot_guard.h")), v39 = File.ReadAllText(Path.Combine(srcDir, "Vst.cs")), vf39 = File.ReadAllText(Path.Combine(srcDir, "VstForm.cs"));
        Check(ap39.Contains("mmguard_acquire(&v.ready, &v.busy)") && ap39.Contains("mmguard_close(&v.ready, &v.busy") && gd39.Contains("mmguard_add(busy, 1)"),
            "1.7.3.39: the sound thread counts itself into a slot before it reads the slot, and the worker clears the slot before it waits, so the shared memory cannot be unmapped under it");
        Check(!ap39.Contains("WaitForSingleObject(v.done, MMVL_WAIT_MS)") && ap39.Contains("VstPollDone"), "1.7.3.39: the answer is still polled, never waited on with a timer");
        Check(ap39.Contains("WaitForSingleObject(m_workerDone, waitMs)") && ap39.Contains("if (m_workerDone) SetEvent(m_workerDone)") && ap39.Contains("m_workerStuck = true") && ap39.Contains("StopWaitMs = 20000"),
            "1.7.3.39: teardown waits for the worker to say it is finished, not for a guessed three seconds; 1.7.3.41 checks that wait against a bound the worker can meet and keeps the object instead of freeing it under a worker that did not come back");
        Check(ap39.Contains("int d = m_vst[i].delay; if (d > 0) frames += d;"), "1.7.3.39: the reported latency comes from the worker's cached delay, never from the shared memory");
        Check(lk39.Contains("if (s->reqSeq != s->doneSeq) { c->inFlight++; return -1; }"), "1.7.3.39: a block is never written over one the host is still processing");
        Check(ap39.Contains("mmvl_miss(&v.vc)") && ap39.Contains("InterlockedExchange(&v.resync, 1)"), "1.7.3.39: an in-flight miss is counted, and a slot that missed and came back is reopened clean");
        Check(v39.Contains("if (!SlotOn(slot)) continue;") && v39.Contains("vst-crash-\" + (slot + 1)"),
            "1.7.3.39: the chain latency counts only plugins that are switched on, and both crash-marker names are cleared");
        Check(vf39.Contains("void Say(string text)") && vf39.Contains("RaiseAutomationNotification") && vf39.Contains("pendingSlot == slot") && vf39.Contains("double was = (double)numValue.Value"),
            "1.7.3.39: the VST window speaks from its own window as well, ties its plugin-text announcement to the slot, and Enter no longer speaks twice");
        Check(vf39.Contains("MicTune") && vf39.Contains("plugins so the audio service"), "1.7.3.39: the window names the plugin folder the filter really uses");
    }
    // 1.7.3.38: the volume key must feel immediate. The device list is kept, the walk stops at the first device that has
    // the app, process names are cached, and the health log is no longer written on every press.
    {
        Check(VolumeKeys.CacheUsable(1000, 500, "dev-a", "dev-a", 10000) && !VolumeKeys.CacheUsable(20000, 500, "dev-a", "dev-a", 10000)
              && !VolumeKeys.CacheUsable(1000, 500, "dev-b", "dev-a", 10000) && !VolumeKeys.CacheUsable(1000, 0, "dev-a", "", 10000),
            "1.7.3.38: the cached device list is used only while it is recent and the default output device has not changed");
        Check(VolumeKeys.StopAfterDevice(true, true) && !VolumeKeys.StopAfterDevice(true, false) && !VolumeKeys.StopAfterDevice(false, true),
            "1.7.3.38: the walk stops at the default device once something was turned, and keeps going when the app was found on another device");
        var order = VolumeKeys.DeviceOrder(new[] { "a", "b", "c" }, "c");
        Check(order.Count == 3 && order[0] == 2 && order[1] == 0 && order[2] == 1, "1.7.3.38: the default output device is looked at first, the rest keep their order");
        Check(VolumeKeys.DeviceOrder(new[] { "a", "b" }, "").Count == 2 && VolumeKeys.DeviceOrder(Array.Empty<string>(), "x").Count == 0, "1.7.3.38: no default or no devices is handled");
        Check(VolumeKeys.ShouldNoteVolume(100000, 99000, true, 3, 30000) == false && VolumeKeys.ShouldNoteVolume(100000, 0, true, 3, 30000)
              && VolumeKeys.ShouldNoteVolume(100000, 99000, false, 3, 30000) && VolumeKeys.ShouldNoteVolume(100000, 99000, true, 40, 30000)
              && VolumeKeys.ShouldNoteVolume(140000, 100000, true, 3, 30000),
            "1.7.3.38: the health log is written when a press finds nothing or is slow, and otherwise at most once every 30 s");
        string srcDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "src"), root = Path.GetFullPath(Path.Combine(srcDir, ".."));
        string au38 = File.ReadAllText(Path.Combine(srcDir, "Audio.cs")), mf38 = File.ReadAllText(Path.Combine(srcDir, "MainForm.cs"));
        Check(au38.Contains("DevTtlMs") && au38.Contains("DevCache") && au38.Contains("ProcInfo(pid)") && au38.Contains("StopAfterDevice(turned, isDefault)") && au38.Contains("DeviceOrder(ids, defaultId)"),
            "1.7.3.38: StepApp keeps one device list, caches process names, looks at the default device first and stops when it has turned the app");
        Check(au38.Contains("took {watch.Elapsed.TotalMilliseconds:0.0} ms over {walked} of {devices.Count} devices") && au38.Contains("LastSessionTookMs"),
            "1.7.3.38: every press measures itself, so the next report can quote a real number from his machine");
        Check(mf38.Contains("VolumeKeys.ShouldNoteVolume(Environment.TickCount64, lastVolumeNoteMs"),
            "1.7.3.38: the window no longer writes the survey to disk on every press");
    }
    // 1.7.3.37: the parameter experience. The plugin describes each parameter (VST2 effGetParameterProperties), so the
    // app can step a switch, a stepped control and a continuous one the right way, and say which it is.
    {
        var sw = Vst.ParseInfo("state=loaded\np0=Bypass|On||1.000000|1|0|0\n").Params[0];
        var st = Vst.ParseInfo("state=loaded\np0=Ratio|-6.0|dB|0.500000|8|10|0\n").Params[0];
        var co = Vst.ParseInfo("state=loaded\np0=Gain|-3.0|dB|0.500000|4|0|0\n").Params[0];
        var old = Vst.ParseInfo("state=loaded\np0=Gain|-3.0|dB|0.500000\n").Params[0];
        Check(sw.Kind == VstParamKind.Switch && st.Kind == VstParamKind.Stepped && st.Steps == 10 && co.Kind == VstParamKind.Continuous && old.Kind == VstParamKind.Unknown,
            "1.7.3.37: a switch, a stepped parameter and a continuous one are told apart from the plugin's own description, and an older host's line still reads as continuous");
        Check(Math.Abs(Vst.StepValue(sw, 0.0, +1, false) - 1.0) < 1e-9 && Vst.StepValue(sw, 1.0, -1, false) == 0.0, "1.7.3.37: left and right flip a switch");
        Check(Math.Abs(Vst.StepValue(st, 4.0 / 9.0, +1, false) - (5.0 / 9.0)) < 1e-6 && Math.Abs(Vst.StepValue(st, 4.0 / 9.0, -1, false) - (3.0 / 9.0)) < 1e-6,
            "1.7.3.37: a parameter with 10 steps moves one step, so the plugin always sees a value it can display");
        Check(Vst.StepValue(st, 0.999, +1, false) <= 1.0 && Vst.StepValue(st, 0.001, -1, false) >= 0.0, "1.7.3.37: stepping stops at the ends instead of wrapping");
        Check(Math.Abs(Vst.StepValue(co, 0.5, +1, false) - 0.51) < 1e-9 && Math.Abs(Vst.StepValue(co, 0.5, +1, true) - 0.6) < 1e-9,
            "1.7.3.37: a continuous parameter moves a hundredth, or a tenth with Shift");
        Check(Vst.SpeakParam(co, "-3.0", "dB", 0.5).Contains("Gain") && Vst.SpeakParam(co, "-3.0", "dB", 0.5).Contains("-3.0 dB") && Vst.SpeakParam(co, "-3.0", "dB", 0.5).Contains("continuous"),
            "1.7.3.37: a change is spoken with the parameter's name, the plugin's own value and unit, and that it is continuous");
        Check(Vst.SpeakParam(st, "-6.0", "dB", 4.0 / 9.0).Contains("step 5 of 10") && Vst.SpeakParam(sw, "On", "", 1.0).Contains("switch, on"),
            "1.7.3.37: a stepped parameter says which step it is on, and a switch says on or off");
        string srcDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "src"), root = Path.GetFullPath(Path.Combine(srcDir, ".."));
        string vf37 = File.ReadAllText(Path.Combine(srcDir, "VstForm.cs")), host37 = File.ReadAllText(Path.Combine(root, "apo", "MicTuneVstHost.c")), v2 = File.ReadAllText(Path.Combine(root, "apo", "mm_vst2.h"));
        Check(host37.Contains("mmv2_paramprops") && v2.Contains("MMV2_GETPARAMPROPS = 56"), "1.7.3.37: the host asks the plugin for each parameter's own description");
        Check(vf37.Contains("case Keys.Left:") && vf37.Contains("case Keys.Right:") && vf37.Contains("case Keys.Home:") && vf37.Contains("case Keys.End:") && vf37.Contains("numValue.Focus()") && vf37.Contains("if (e.Control)") && vf37.Contains("Vst.SpeakParam(p, \"\", \"\", next)"),
            "1.7.3.37: in the list, left and right change the value, Home and End go to the ends, and Enter types an exact value");
        {
            // 1.7.3.40: every access key in the VST window is its own, and Alt+P (the compressor in the main window) is
            // not used for the parameter list.
            var keys = System.Text.RegularExpressions.Regex.Matches(vf37, "\"(?:[^\"\n]*?)&([A-Za-z0-9])").Select(m => m.Groups[1].Value.ToUpperInvariant()).ToList();
            var dup = keys.GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Check(dup.Count == 0, "1.7.3.37: no two controls in the VST window share an access key (" + string.Join(",", keys) + ")");
            Check(keys.Contains("R") && !keys.Contains("P") && vf37.Contains("const bool SayPluginValue = true;"),
                "1.7.3.37: the parameter list is Alt+R (Alt+P is the compressor in the main window), and the plugin's own value line can be turned off with one flag");
        }
        Check(vf37.Contains("focusAt") && vf37.Contains("void RestoreFocus()") && vf37.Contains("Shown += (s, e) => { RestoreFocus(); }"),
            "1.7.3.37: the window comes back on the parameter he left, and switching slot brings back that slot's parameter");
    }
    // 1.7.0.2: one changed parameter must not undo the others
    Check(Vst.MergeParamsText("0=0.300000;1=0.800000", new[] { (4, 0.99) }) == "0=0.300000;1=0.800000;4=0.990000", "1.7.0.2: a new parameter is added, earlier saved values stay");
    Check(Vst.MergeParamsText("0=0.300000;1=0.800000;4=0.990000", new[] { (1, 0.1) }) == "0=0.300000;1=0.100000;4=0.990000", "1.7.0.2: editing one parameter changes only that one");
    Check(Vst.MergeParamsText(null, new[] { (2, 0.5) }) == "2=0.500000" && Vst.MergeParamsText("junk;=;x=y", new[] { (0, 2.0) }) == "0=1.000000", "1.7.0.2: nothing saved or bad text is handled");
    Check(Vst.ParseParamsText("0=1.000000;4=0.990000").Count == 2 && Math.Abs(Vst.ParseParamsText("4=0.99")[4] - 0.99) < 1e-9, "1.7.0.2: saved text is read back");
    Check(Vst.KeepSettingsOnImport("LoudMax64.dll", "loudmax64.dll") && !Vst.KeepSettingsOnImport("LoudMax64.dll", "Other.dll") && !Vst.KeepSettingsOnImport(null, "x.dll"), "1.7.0.2: same file name keeps saved values on import");
    Check(Updater.IsNewer(new Version(1, 7, 0, 2), new Version(1, 7, 0, 1)) && Updater.IsNewer(new Version(1, 7, 0, 1), new Version(1, 7, 0)) && Updater.Show(new Version(1, 7, 0, 2)) == "1.7.0.2", "1.7.0.2: the updater sees the fourth number");
    { string srcDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "src"), root = Path.GetFullPath(Path.Combine(srcDir, "..")); string u = File.ReadAllText(Path.Combine(srcDir, "Updater.cs")); Check(u.Contains("Math.Max(0, v.Revision)") && !u.Contains("return new Version(v.Major, v.Minor, Math.Max(0, v.Build));"), "1.7.0.2: this app's version keeps its fourth number"); }
    { string srcDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "src"); string vf = File.ReadAllText(Path.Combine(srcDir, "VstForm.cs")); Check(vf.Contains("Vst.SetSlotParam(slot, p.Index, v)") && !vf.Contains("Vst.SetParams(") && vf.Contains("Keys.Enter") && vf.Contains("Vst.SpeakParam(p, \"\", \"\", v) + \", saved\""), "1.7.0.2 / 1.7.3.40: the value box saves one parameter of one slot, Enter saves and says saved with the plugin's own value"); }
    { string srcDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "src"), root = Path.GetFullPath(Path.Combine(srcDir, "..")); string hc = File.ReadAllText(Path.Combine(root, "apo", "MicTuneVstHost.c")); Check(hc.Contains("plugin reads back") && hc.Contains("saved parameter(s)"), "1.7.0.2: the host logs applied and read-back values"); }
    // 1.7.0.3
    Check(Vst.StateText(Vst.ParseInfo("state=loaded\nname=LoudMax\nupdated=2026-12-07 08:30:37\n"), true, true, false).Contains("not running right now") && Vst.StateText(Vst.ParseInfo("state=loaded\nname=LoudMax\n"), true, true, true).Contains("is loaded in the VST host"), "1.7.0.3: the window says plainly when the host is not running and values are only saved");
    { string srcDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "src"), root = Path.GetFullPath(Path.Combine(srcDir, ".."));
      string vf3 = File.ReadAllText(Path.Combine(srcDir, "VstForm.cs")), lk = File.ReadAllText(Path.Combine(root, "apo", "mm_vst_link.h")), ap = File.ReadAllText(Path.Combine(root, "apo", "MicTuneAPO.cpp")), dg = File.ReadAllText(Path.Combine(root, "publish", "diagnose.ps1"));
      Check(vf3.Contains("Deactivate += ") && vf3.Contains("FormClosing += ") && vf3.Contains("Vst.HostRunning()"), "1.7.0.3: typed number is committed on deactivate and close; status knows if the host runs");
      Check(lk.Contains("MMVL_MAX_MISSES  32u") && lk.Contains("MMVL_WAIT_MIN_MS 1") && lk.Contains("MMVL_WAIT_MAX_MS 3") && ap.Contains("mmchain_budget(QpcFreq(), waitMs)") && ap.Contains("mmvl_budget_ms_set(frames,") && ap.Contains("VstPollDone(v.done, mmchain_deadline(t0, budget, turned, live))") && ap.Contains("WaitForSingleObject(done, 0)") && !ap.Contains("WaitForSingleObject(v.done, MMVL_WAIT_MS)"), "1.7.3.44 / 1.7.3.48: automatic is clamp(period / 3, 1 ms, 3 ms), and a value he sets is the smaller of that and half a block with a 1 ms floor, both proved as properties in chain_logic_test.c; the polled wait of 1.7.2.0/1.7.3.36 is kept (never a timeout that waits for a timer tick), and 32 late blocks before a slot is treated as failed");
      /* 1.7.3.43: the retry ladder moved out of the filter into apo/mm_vst_slot.h when the give-up was added, and the
         "no permanent give-up" this check used to assert is deliberately gone: three host exits in a row now stop the
         slot. The numbers are still the 1.7.3.36 ones, and vst_slot_test drives them. */
      string slot = File.ReadAllText(Path.Combine(root, "apo", "mm_vst_slot.h"));
      Check(slot.Contains("MMSLOT_BACKOFF_MS 3000u") && slot.Contains("MMSLOT_BACKOFF_AFTER 6u") && slot.Contains("MMSLOT_BACKOFF_MAX_MS 30000u") && slot.Contains("if (c->gaveUp) return 0;"),
          "1.7.3.43: the retry ladder is 3 s, and 30 s from the sixth stop in a row, as 1.7.3.36 set it, with a give-up that no time value reopens");
      Check(dg.Contains("CRASH lines of vst-host.log"), "1.7.0.3: diagnose has a separate CRASH block"); }
    // 1.7.0.5: Voice preset preset
    {
        const int Rb = 48000; var bp = EnhanceParams.Off.WithEqPreset(EqPreset.Voice);
        Check(bp.EqOn && bp.LowCutHz == 0 && bp.LowMidDb == -3 && bp.PresenceDb == 4 && bp.TrebleDb == 2 && bp.CompOn == false && EnhanceParams.Off.WithEqPreset(EqPreset.Natural).EqOn == false, "1.7.3.27: Voice preset = no low cut, -3 dB at 300, +4 dB at 3500, +2 dB treble shelf, compressor untouched; Natural is still off");
        float[] Tone(double hz, double amp) { var t = new float[Rb * 2]; for (int i = 0; i < Rb; i++) { float v = (float)(amp * Math.Sin(2 * Math.PI * hz * i / Rb)); t[2 * i] = v; t[2 * i + 1] = v; } return t; }
        double Rms(float[] a2) { double s2 = 0; int c = 0; for (int i = Rb; i < a2.Length; i += 2) { s2 += a2[i] * a2[i]; c++; } return 10 * Math.Log10(s2 / c + 1e-20); }
        double g300 = Rms(Enhancer.Render(Tone(300, 0.1), bp, Rb)) - Rms(Tone(300, 0.1)), g3500 = Rms(Enhancer.Render(Tone(3500, 0.1), bp, Rb)) - Rms(Tone(3500, 0.1)), g50 = Rms(Enhancer.Render(Tone(50, 0.1), bp, Rb)) - Rms(Tone(50, 0.1));
        Console.WriteLine($"  Voice: 50 Hz {g50:+0.0;-0.0}, 300 Hz {g300:+0.0;-0.0}, 3500 Hz {g3500:+0.0;-0.0} dB");
        Check(g300 < -2 && g300 > -4.5 && g3500 > 3 && g3500 < 5 && Math.Abs(g50) < 1.0, "1.7.3.27: Voice preset curve: 300 Hz about -3 dB, 3500 Hz about +4 dB, and no low cut at 50 Hz (the voice clean-up high-pass is the only one)");
        var loud = Enhancer.Render(Tone(3500, 1.0), bp, Rb); float pk = 0; for (int i = Rb; i < loud.Length; i++) pk = Math.Max(pk, Math.Abs(loud[i]));
        Check(pk <= 0.8913f + 0.002f, "1.7.0.5: Voice preset keeps a full-scale 3500 Hz tone under -1 dBFS (peak " + pk.ToString("0.000") + ")");
        Check((EqPreset)7 == EqPreset.Voice && EnhanceParams.EqName(EqPreset.Voice).StartsWith("Voice:") && !EnhanceParams.EqName(EqPreset.Voice).Contains("Boses") && System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"EqPreset\":7}")!.EqPreset == EqPreset.Voice, "1.7.0.5: a saved number 7 (the old Boses) loads as Voice");
        string srcDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "src"), root = Path.GetFullPath(Path.Combine(srcDir, ".."));
        string dg4 = File.ReadAllText(Path.Combine(root, "publish", "diagnose.ps1"));
        Check(dg4.Contains("Windows microphone level") && dg4.Contains("IAudioEndpointVolume") && dg4.Contains("Microphone Boost"), "1.7.0.4: diagnose reads the Windows microphone level and hints about clipping");
    }
    Check(Vst.SafeFileName("loudmax64.dll") == "loudmax64.dll" && Vst.SafeFileName("a b(1).dll") == "a b(1).dll" && Vst.SafeFileName("x.exe") == null && Vst.SafeFileName("..dll") == null && Vst.SafeFileName("a;b.dll") == "a_b.dll", "VST plugin file names");
    var pe = new byte[512]; pe[0] = (byte)'M'; pe[1] = (byte)'Z'; pe[0x3C] = 0x80; pe[0x80] = (byte)'P'; pe[0x81] = (byte)'E'; pe[0x84] = 0x64; pe[0x85] = 0x86; pe[0x80 + 22] = 0x00; pe[0x80 + 23] = 0x20;
    Check(Vst.CheckPlugin64(pe) == null, "64-bit DLL header accepted");
    pe[0x84] = 0x4C; pe[0x85] = 0x01; Check(Vst.CheckPlugin64(pe)!.Contains("32-bit"), "32-bit plugin refused with a clear message");
    pe[0x84] = 0x64; pe[0x85] = 0x86; pe[0x80 + 23] = 0; Check(Vst.CheckPlugin64(pe)!.Contains("program"), "an exe is refused");
    Check(Vst.CheckPlugin64(new byte[] { 1, 2, 3 }) != null && Vst.CheckPlugin64(new byte[100]) != null, "non-PE files refused");
    string pt = Vst.PresetText("loudmax64.dll", vi, vi.Params.Select(p => (p.Index, p.Value)));
    var back = Vst.ParsePreset(pt);
    Check(back != null && back.Value.plugin == "loudmax64.dll" && back.Value.values.Count == 2 && back.Value.chunk == "AAEC" && Near((float)back.Value.values[0].value, 0.8f), "preset text round trip");
    Check(Vst.ParsePreset("hello") == null && Vst.ParsePreset("") == null, "a file that is not a preset is refused");
    Check(Vst.ParsePreset(Vst.PresetHeader + "\np0=NaN\np1=0.4\nchunk=!!!\n")!.Value.values.Count == 1 && Vst.ParsePreset(Vst.PresetHeader + "\nchunk=!!!\n")!.Value.chunk == "", "preset: NaN value and bad chunk text dropped");
    Check(Vst.StateText(vi, true, true).Contains("LoudMax is loaded") && Vst.StateText(vi, false, true).Contains("switch is off") && Vst.StateText(null, true, true).Contains("No report") && Vst.StateText(null, false, false).Contains("missing"), "VST status text");
    Check(Vst.StateText(Vst.ParseInfo("state=blocked: crashed twice\n"), true, true).Contains("crashed twice"), "VST blocked state shown plainly");

    // 1.7.3.6: the volume keys. The percent maths and the session choice are plain data, so they run here without Windows.
    {
        Check(VolumeKeys.Step == 1 && VolumeKeys.Next(70, VolumeKeys.Step) == 71 && VolumeKeys.Next(70, -VolumeKeys.Step) == 69 && VolumeKeys.Next(0, -1) == 0 && VolumeKeys.Next(100, 1) == 100 && VolumeKeys.Next(99, 1) == 100, "1.7.3.6: one press moves one percent, and the level stops at 0 and 100");
        Check(VolumeKeys.Say("Chrome", 70) == "Chrome 70 percent" && VolumeKeys.Say("Main volume", 40) == "Main volume 40 percent", "1.7.3.6: the spoken line names the app and the new percent");
        Check(VolumeKeys.SayNoAudio("Chrome") == "Chrome is not playing any audio" && VolumeKeys.NoOutput == "There is no playback device", "1.7.3.6: an app with no audio, and a machine with no output device, are said plainly");
        Check(VolumeKeys.Name("chrome") == "Chrome" && VolumeKeys.Name("vlc.exe") == "Vlc" && VolumeKeys.Name("") == "The app" && VolumeKeys.Name("  ") == "The app", "1.7.3.6: process names are spoken with a capital letter, and an empty name is still a sentence");
        Check(VolumeKeys.SayBusy(VolumeKeys.AppKeys).Contains("another program uses them") && VolumeKeys.SayBusy(VolumeKeys.AppKeys).Contains("Windows+F3") && VolumeKeys.MainKeys.Contains("Ctrl+Windows"), "1.7.3.6: a key another program holds is named out loud");
        var s = new[] { new VolumeKeys.Session(4, "vlc.exe", false), new VolumeKeys.Session(9, "chrome.exe", true), new VolumeKeys.Session(9, "chrome.exe", false) };
        Check(VolumeKeys.PickSession(9, "chrome.exe", s) == 1 && VolumeKeys.PickSession(4, "vlc.exe", s) == 0 && VolumeKeys.PickSession(7, "notepad.exe", s) == -1 && VolumeKeys.PickSession(0, "", s) == -1, "1.7.3.6: the session lookup picks the app's running session, else its silent one, and never system sounds");
        var only = new[] { new VolumeKeys.Session(9, "chrome.exe", false) };
        Check(VolumeKeys.PickSession(9, "chrome.exe", only) == 0 && VolumeKeys.PickSession(9, "chrome.exe", Array.Empty<VolumeKeys.Session>()) == -1 && VolumeKeys.PickSession(-1, "notepad.exe", s) == -1, "1.7.3.6: a silent session is still used; a process with no session at all is not");

        // 1.7.3.7: a Chromium browser plays through a helper process, so the window's pid and the session's pid differ.
        // The image name is what ties them together; without it Chrome, Brave and Edge were never found.
        var chromeHelper = new[] { new VolumeKeys.Session(200, "chrome.exe", true) };
        Check(VolumeKeys.PickSession(100, "chrome.exe", chromeHelper) == 0, "1.7.3.7: Chrome is found when the window pid differs from the session pid, because the image name matches");
        var brave = new[] { new VolumeKeys.Session(412, "brave.exe", true), new VolumeKeys.Session(413, "brave.exe", false) };
        Check(VolumeKeys.PickSession(900, "brave.exe", brave) == 0, "1.7.3.7: Brave is found the same way, and its running session is the one chosen");
        var chromeTwo = new[] { new VolumeKeys.Session(200, "chrome.exe", false), new VolumeKeys.Session(201, "chrome.exe", true) };
        Check(VolumeKeys.PickSession(100, "chrome.exe", chromeTwo) == 1, "1.7.3.7: with two sessions from the same browser, the one actually running wins over the silent one");
        var chromeAndVlc = new[] { new VolumeKeys.Session(200, "chrome.exe", true), new VolumeKeys.Session(300, "vlc.exe", true) };
        Check(VolumeKeys.PickSession(100, "vlc.exe", chromeAndVlc) == 1 && VolumeKeys.PickSession(100, "chrome.exe", chromeAndVlc) == 0, "1.7.3.7: the name match never crosses apps: the right one is picked from a mixed list");
        var systemSounds = new[] { new VolumeKeys.Session(0, "", true) };
        Check(VolumeKeys.PickSession(0, "", systemSounds) == -1 && VolumeKeys.PickSession(100, "", systemSounds) == -1 && VolumeKeys.PickSession(100, "chrome.exe", systemSounds) == -1, "1.7.3.7: system sounds, which have no image name, are never taken for the app in front");
        var nameCase = new[] { new VolumeKeys.Session(200, "Chrome.EXE", true) };
        Check(VolumeKeys.PickSession(100, "chrome.exe", nameCase) == 0 && VolumeKeys.PickSession(100, "CHROME.EXE", nameCase) == 0, "1.7.3.7: the image-name match ignores case and the .exe suffix");
        Check(VolumeKeys.PickSession(100, "chrome.exe", new[] { new VolumeKeys.Session(200, "chromedriver.exe", true) }) == -1 && VolumeKeys.PickSession(100, "chromedriver.exe", new[] { new VolumeKeys.Session(200, "chrome.exe", true) }) == -1, "1.7.3.7: a different image name that only shares a prefix is not the same app");
        Check(VolumeKeys.PickSession(999, "notepad.exe", chromeHelper) == -1 && VolumeKeys.PickSession(200, "notepad.exe", chromeHelper) == 0, "1.7.3.7: an app with no session of its own is still not playing any audio, and a real pid match still counts on its own");

        // 1.7.3.40: a packaged (Store) app. Windows reports its session with process id 0 and puts the package family
        // name in the instance identifier, which is why the volume keys did nothing in Unigram.
        {
            var unigram = new[] {
                new VolumeKeys.Session(0, "", true, "Unigram.Telegram_8wekyb3d8bbwe!App/0"),
                new VolumeKeys.Session(1234, "chrome.exe", true, "1234|chrome.exe|0"),
                new VolumeKeys.Session(0, "", false, "Microsoft.ZuneMusic_8wekyb3d8bbwe!App/1"),
            };
            Check(VolumeKeys.PackageOf("Unigram.Telegram_8wekyb3d8bbwe!App/0") == "Unigram.Telegram_8wekyb3d8bbwe"
                  && VolumeKeys.PackageOf("1234|chrome.exe|0") == "" && VolumeKeys.PackageOf("") == "" && VolumeKeys.PackageOf(null) == "",
                "1.7.3.40: the package family name is read out of a session instance identifier, and a desktop session has none");
            Check(VolumeKeys.PickSession(0, "", unigram, "Unigram.Telegram_8wekyb3d8bbwe") == 0,
                "1.7.3.40: a packaged app's session is found by its package, even though its process id is 0");
            Check(VolumeKeys.PickSession(0, "", unigram, "unigram.telegram_8WEKYB3D8BBWE") == 0, "1.7.3.40: the package match ignores case");
            Check(VolumeKeys.PickSession(0, "", unigram, "Microsoft.ZuneMusic_8wekyb3d8bbwe") == 2, "1.7.3.40: a different package in the same list is not taken for the app in front");
            Check(VolumeKeys.PickSession(0, "", unigram, "") == -1 && VolumeKeys.PickSession(0, "", unigram) == -1,
                "1.7.3.40: with no package to match, a session with process id 0 is still never taken for the app in front");
            Check(VolumeKeys.PickSession(1234, "chrome.exe", unigram, "") == 1, "1.7.3.40: an ordinary desktop app next to it is still matched on its own pid");
            var two = new[] {
                new VolumeKeys.Session(0, "", true, "Unigram.Telegram_8wekyb3d8bbwe!App/0"),
                new VolumeKeys.Session(0, "", true, "Unigram.Telegram_8wekyb3d8bbwe!App/1"),
                new VolumeKeys.Session(0, "", false, "Unigram.Telegram_8wekyb3d8bbwe!App/2"),
            };
            var picked = VolumeKeys.PickSessions(0, "", two, "Unigram.Telegram_8wekyb3d8bbwe");
            Check(picked.Count == 2 && picked[0] == 0 && picked[1] == 1,
                "1.7.3.40: an app with two playing sessions has both of them turned, and its silent one is left alone");
            var quiet = new[] { new VolumeKeys.Session(0, "", false, "Unigram.Telegram_8wekyb3d8bbwe!App/0"), new VolumeKeys.Session(0, "", false, "Unigram.Telegram_8wekyb3d8bbwe!App/1") };
            Check(VolumeKeys.PickSessions(0, "", quiet, "Unigram.Telegram_8wekyb3d8bbwe").Count == 1, "1.7.3.40: with nothing playing, one session is still turned, as before");

            // 1.7.3.59: a UWP app's window belongs to ApplicationFrameHost, and the host carries no package, so the
            // package match was handed an empty name and the keys said "ApplicationFrameHost is not playing any audio".
            // These checks fail without the host being looked through.
            Check(VolumeKeys.PickSession(0, "ApplicationFrameHost", unigram, "") == -1,
                "1.7.3.59: the old path, stated as the bug: a host window with no package finds nothing, which is the sentence he heard");
            var hosted = VolumeKeys.Identify("ApplicationFrameHost", "", "Unigram", "Unigram.Telegram_8wekyb3d8bbwe", "", true);
            Check(hosted.Name == "Unigram" && hosted.Package == "Unigram.Telegram_8wekyb3d8bbwe",
                "1.7.3.59: a host window is resolved to the app behind it, with that app's package family name");
            Check(VolumeKeys.PickSession(0, hosted.Name, unigram, hosted.Package) == 0,
                "1.7.3.59: with the host looked through, the packaged app's session is found and can be turned");
            /* 1.7.3.59, THE BLOCKING ONE: these are the shapes Foreground really builds, title included, for a window that
               is NOT a host. 1.7.3.59 answered with the window title, so every desktop app would have been announced by
               whatever was on screen. The gate must send all three to the image name. */
            Check(VolumeKeys.Identify("chrome", "", null, null, "Gmail - Inbox (3) - Google Chrome", false) == ("Chrome", ""),
                "1.7.3.59: a desktop app with a window title is still named by its image, never by the title (Chrome)");
            Check(VolumeKeys.Identify("notepad", "", null, null, "Untitled - Notepad", false) == ("Notepad", ""),
                "1.7.3.59: the same for Notepad, whose title carries the document name");
            Check(VolumeKeys.Identify("explorer", "", null, null, "Downloads", false) == ("Explorer", ""),
                "1.7.3.59: the same for Explorer, whose title is a folder name");
            Check(VolumeKeys.Identify("chrome", "", "chrome", "", "Gmail - Inbox (3) - Google Chrome", false) == ("Chrome", ""),
                "1.7.3.59: a non-host window keeps its image name even if a look-through value is passed by mistake");
            Check(VolumeKeys.Name("Telegram.Desktop") == "Telegram.Desktop" && VolumeKeys.Name("Telegram.Desktop.exe") == "Telegram.Desktop",
                "1.7.3.59: a dotted image name is spoken whole, not cut to its first label");
            /* 1.7.3.59: the same defect in the match itself. Normalize used to cut at the first dot, so both of these
               became "microsoft" and a Teams session was taken for a window in front of Photos. */
            var teams = new[] { new VolumeKeys.Session(0, "Microsoft.Teams.exe", true, "Microsoft.Teams_8wekyb3d8bbwe!App/0") };
            Check(VolumeKeys.PickSession(0, "Microsoft.Photos", teams, "Microsoft.Photos_8wekyb3d8bbwe") == -1,
                "1.7.3.59: a window in front of Microsoft.Photos is not matched to a Microsoft.Teams session by name or by package");
            Check(VolumeKeys.PickSession(0, "Microsoft.Teams", teams, "") == 0,
                "1.7.3.59: and the same session is still found for its own app, dotted name and all");

            Check(VolumeKeys.Identify("unigram", "Unigram.Telegram_8wekyb3d8bbwe", null, null, "", false) == ("Unigram", "Unigram.Telegram_8wekyb3d8bbwe"),
                "1.7.3.59: a packaged app whose window belongs to its own process still works");
            Check(VolumeKeys.Identify("ApplicationFrameHost", "", "", "", "Unigram", true) == ("Unigram", ""),
                "1.7.3.59: a HOST window with nothing behind it is named by its title, never ApplicationFrameHost");
            Check(VolumeKeys.Identify("ApplicationFrameHost", "", "someapp", "", "", true) == ("Someapp", ""),
                "1.7.3.59: a desktop app hosted inside a host window is named by its own image");
            var twoApps = new[] {
                new VolumeKeys.Session(0, "", true, "Unigram.Telegram_8wekyb3d8bbwe!App/0"),
                new VolumeKeys.Session(0, "", true, "Microsoft.ZuneMusic_8wekyb3d8bbwe!App/0"),
            };
            var twoPicked = VolumeKeys.PickSessions(0, "Unigram", twoApps, hosted.Package);
            Check(twoPicked.Count == 1 && twoPicked[0] == 0,
                "1.7.3.59: two apps sharing one host are told apart by the package in each session identifier, and the one turned is Unigram's (index 0), not the other app's (index 1)");
            var mixed = new[] { new VolumeKeys.Session(9, "chrome.exe", true, "9|chrome.exe|0"), new VolumeKeys.Session(9, "chrome.exe", false, "9|chrome.exe|1") };
            Check(VolumeKeys.PickSessions(9, "chrome.exe", mixed).Count == 1, "1.7.3.40: a silent helper session of the same app is not moved when one is playing");
        }

        // 1.7.3.59, review findings 1 and 2b: Remove must not say "Removed" when something is still attached. The verdict is
        // plain arithmetic so it can be checked here; the Windows scan that feeds it is OwnApo.AttachedEndpoints.
        {
            var gone = OwnApo.RemoveVerdict(0, false);
            var oneMic = OwnApo.RemoveVerdict(1, false);
            var twoMics = OwnApo.RemoveVerdict(2, false);
            var registrationOnly = OwnApo.RemoveVerdict(0, true);
            var both = OwnApo.RemoveVerdict(1, true);
            Check(gone.Code == 0 && gone.Message.Length == 0,
                "1.7.3.59: nothing attached and no registration left is the only case that reports success");
            Check(oneMic.Code == 2 && oneMic.Message.Contains("STILL ATTACHED") && oneMic.Message.Contains("1 microphone") && oneMic.Message.Contains("recovery"),
                "1.7.3.59: a microphone still attached gives code 2, says so, and points at recovery.bat - the case that used to report Removed");
            Check(twoMics.Code == 2 && twoMics.Message.Contains("2 microphones"),
                "1.7.3.59: two microphones are counted in the message");
            Check(registrationOnly.Code == 2 && registrationOnly.Message.Contains("registration"),
                "1.7.3.59: a leftover registration with no endpoint still fails, because the next install would pick it up");
            Check(both.Code == 2 && both.Message.Contains("1 microphone"),
                "1.7.3.59: an endpoint and a registration together are one failure with the endpoint named");
            Check(OwnApo.ServiceDownText.Contains("did not start") && OwnApo.ServiceDownText.Contains("Restart the computer"),
                "1.7.3.59: the audio service failure has one sentence, and it tells him what to do");
            /* 1.7.3.59, review items N1, N5, N10: the sentences he acts on, as pure text, and the scan that cannot lie. */
            Check(OwnApo.InstallResultText(3, "x").StartsWith("Installed, but") && OwnApo.InstallResultText(3, "x").Contains("did not start"),
                "1.7.3.59: an install that worked but lost the audio service says Installed, not Not installed");
            Check(OwnApo.InstallResultText(1, "boom").StartsWith("Not installed.") && OwnApo.InstallResultText(0, "note") == "note",
                "1.7.3.59: a real install failure still says Not installed, and a plain note is passed through");
            Check(OwnApo.RemoveResultText(2, "x").StartsWith("Not removed."), "1.7.3.59: still attached says Not removed");
            Check(OwnApo.RemoveResultText(3, "x").StartsWith("Removed, but") && OwnApo.RemoveResultText(4, "x").StartsWith("Removed, but"),
                "1.7.3.59: a removal that worked says Removed, for both the service-down and the settings-not-restored case");
            /* 1.7.3.59 (review pass 2, N2): the undo split. A microphone that already had the filter must never be on the
               fresh list, because importing its first-install backup would take a working filter off. */
            var split = OwnApo.AttachKinds(
                new[] { "keep", "add", "readd" },
                new[] { "keep", "readd" },
                g => g != "readd");   // "keep" already has the filter; "readd" is installed but lost it; "add" is new
            Check(split.EnhancementOnly.Count == 1 && split.EnhancementOnly[0] == "keep",
                "1.7.3.59: a microphone that already has the filter is classed as enhancements-only, so a failed install cannot take its filter off");
            Check(split.Fresh.Count == 2 && split.Fresh.Contains("add") && split.Fresh.Contains("readd"),
                "1.7.3.59: a new microphone and one that had lost the filter both get a fresh backup, so both can be undone properly");
            /* 1.7.3.59 (review pass 3, D2): the installer's note is said ONCE, from the file beside the program, and the
               record of having said it lives in the user's own folder. Driven here through the real functions with a real
               file, so it fails if the one-shot logic or the paths are wrong. */
            {
                string note = OwnApo.InstallerNotePath();
                string saidPath = OwnApo.SaidRecordPath();
                try { if (File.Exists(saidPath)) File.Delete(saidPath); } catch { }
                try { File.WriteAllText(note, "the audio service did not start"); } catch { }
                DateTime stamp = File.GetLastWriteTimeUtc(note);
                bool seen = OwnApo.ServiceDownNoteExists();
                string? said = OwnApo.TakeServiceDownNote();
                /* Put the note back with the SAME timestamp, the way a note the app was not allowed to delete stays behind
                   in Program Files. It must not be said a second time, and it must not force the window open again. */
                try { File.WriteAllText(note, "the audio service did not start"); File.SetLastWriteTimeUtc(note, stamp); } catch { }
                bool stillForcesWindow = OwnApo.ServiceDownNoteExists();
                string? again = OwnApo.TakeServiceDownNote();
                Check(seen && said != null && said.Contains("audio service"), "1.7.3.59: a note left by the installer is found and said at the next start");
                Check(again == null && !stillForcesWindow, "1.7.3.59: a note the app cannot delete is still said only once, because the record of having said it is kept");
                /* A NEW note is a new event and is said: the record is keyed to the note it was about. */
                try { File.WriteAllText(note, "the audio service did not start"); File.SetLastWriteTimeUtc(note, stamp.AddSeconds(5)); } catch { }
                Check(OwnApo.TakeServiceDownNote() != null, "1.7.3.59: a later, different note is said again rather than being swallowed by the older record");
                try { File.Delete(note); File.Delete(saidPath); } catch { }
            }
            var unread = OwnApo.RemoveVerdict(0, false, 2);
            Check(unread.Code == 2 && unread.Message.Contains("could not be read"),
                "1.7.3.59: a scan that could not read every microphone never reports success, so it cannot give a false all-clear");
        }

        // 1.7.3.7: hold-to-repeat. The step counts are plain maths, so a single tap is provably one percent.
        Check(VolumeRepeat.DelayMs == 250 && VolumeRepeat.IntervalMs == 40, "1.7.3.9: the repeat waits 250 ms before the second step, then moves every 40 ms, as he asked for a faster hold");
        Check(VolumeRepeat.StepsAt(0) == 1 && VolumeRepeat.StepsAt(249) == 1 && VolumeRepeat.StepsAt(250) == 2 && VolumeRepeat.StepsAt(290) == 3 && VolumeRepeat.StepsAt(289) == 2, "1.7.3.9: a tap inside the delay is exactly one percent, and each interval after that adds one more");
        Check(VolumeRepeat.StepsAt(5000) == 2 + (5000 - 250) / 40 && VolumeRepeat.StepsAt(60000) == 2 + (60000 - 250) / 40, "1.7.3.9: a long hold keeps stepping, one per interval, with no ceiling of its own");
        Check(!VolumeRepeat.Repeats(0) && !VolumeRepeat.Repeats(249) && VolumeRepeat.Repeats(250) && VolumeRepeat.Repeats(5000), "1.7.3.9: a tap is never treated as a hold, so nothing extra is spoken or stepped");
        Check(VolumeRepeat.StepsAt(-50) == 1, "1.7.3.9: a nonsense elapsed time still gives the one step of a tap");
        Check(VolumeKeys.AppMods == Hotkeys.Win && VolumeKeys.MainMods == (Hotkeys.Win | Hotkeys.Ctrl) && VolumeKeys.VkUp == 0x72 && VolumeKeys.VkDown == 0x71, "1.7.3.6: the default keys are Win+F3/F2 and Ctrl+Win+F3/F2");
        string vh = File.ReadAllText(Path.Combine(FindUp("src"), "VolumeHotkeys.cs")), vm = File.ReadAllText(Path.Combine(FindUp("src"), "Audio.cs")), form3 = File.ReadAllText(Path.Combine(FindUp("src"), "MainForm.cs"));
        Check(vh.Contains("RegisterHotKey") && vh.Contains("MOD_NOREPEAT") && vh.Contains("IdAppUp") && vh.Contains("IdMainDown") && vh.Contains("UnregisterHotKey") && vh.Contains("public bool Register(HotkeyAction action, int mods, int vk)"), "1.7.3.6: four separate hotkey registrations, each one changeable and removable on its own");
        // 1.7.3.41 (LOW 13): this used to say "all on the audio thread", which stopped being true in 1.7.3.40: the volume
        // path has its own thread. Both guards are required here, so the sentence and the code agree again.
        Check(vm.Contains("AudioEndpointVolume") && vm.Contains("AudioSessionManager") && vm.Contains("SimpleAudioVolume") && vm.Contains("VolumeThread.EnsureOn()"),
            "1.7.3.6: the main volume is the endpoint volume and the app volume is its session, on the volume path's own thread since 1.7.3.40 (AudioThread.EnsureOn() still guards the recording path)");
        string vr = File.ReadAllText(Path.Combine(FindUp("src"), "VolumeRepeat.cs"));
        Check(vr.Contains("DelayMs = 250") && vr.Contains("IntervalMs = 40") && vr.Contains("public static int StepsAt(int heldMs)"), "1.7.3.7: the repeat schedule is its own plain-data file, so it is tested without Windows");
        Check(vm.Contains("VolumeKeys.PickSessions(processId, processImage") && vm.Contains("public static int? StepApp(int processId, string processImage, int delta, string packageFamily = \"\")"),
            "1.7.3.7 / 1.7.3.40: the audio thread passes the window's image name and its package family name into the session choice, and every matching session is chosen");
        Check(form3.Contains("Volume.StepApp(front.Value.Pid, front.Value.Image, delta, front.Value.Package)") && form3.Contains("VolumeRepeat.DelayMs") && form3.Contains("VolumeRepeat.IntervalMs") && form3.Contains("GetAsyncKeyState") && form3.Contains("RepeatCapMs"), "1.7.3.7: the window starts the repeat on the press, reads the real key state to stop it, and caps a stuck key at five seconds");
        Check(form3.Contains("StartVolumeHotkeys();") && form3.Contains("OnVolumeHotkey") && form3.Contains("TryApplyHotkey") && form3.Contains("OpenHotkeys") && !form3.Contains("Task.Run("), "1.7.3.6: the keys come from the settings, every press is spoken, and the shortcuts window saves through one path");
        Check(form3.Contains("var previous = settings.Hotkey(action);") && form3.Contains("muteHotkey.Register(previous.Mods, previous.Vk)") && form3.Contains("volumeHotkeys.Register(action, previous.Mods, previous.Vk)"), "1.7.3.6: a refused change puts the previous combination back, so no action is left without a key");

        // 1.7.3.6: the five actions, their defaults, and the clash check the Settings window relies on.
        var all = HotkeyActions.All;
        Check(all.Length == 5 && all.Select(a => a.Action).Distinct().Count() == 5 && all.All(a => Hotkeys.IsValid(a.Mods, a.Vk)), "1.7.3.6: five actions, each with a usable default combination");
        Check(all.All(a => !string.IsNullOrWhiteSpace(a.Name)) && all.Select(a => a.Name).Distinct().Count() == 5, "1.7.3.6: every action names itself, and no two share a name");
        var defaults = all.Select(a => (a.Mods, a.Vk)).ToList();
        Check(defaults.Distinct().Count() == 5, "1.7.3.6: no two default combinations are the same, so nothing clashes out of the box");
        Check(HotkeyActions.Get(HotkeyAction.AppVolumeUp).Vk == 0x72 && HotkeyActions.Get(HotkeyAction.AppVolumeDown).Vk == 0x71 && HotkeyActions.Get(HotkeyAction.MainVolumeUp).Mods == (Hotkeys.Win | Hotkeys.Ctrl), "1.7.3.6: app volume is Win+F3/F2, main volume is Ctrl+Win+F3/F2");
        var st = new Settings();
        Check(st.Hotkey(HotkeyAction.MuteMic) == (Hotkeys.Ctrl | Hotkeys.Alt, 0x79) && st.Hotkey(HotkeyAction.AppVolumeUp) == (Hotkeys.Win, 0x72) && st.Hotkey(HotkeyAction.MainVolumeDown) == (Hotkeys.Win | Hotkeys.Ctrl, 0x71), "1.7.3.6: a fresh settings file gives every action its default");
        st.SetHotkey(HotkeyAction.AppVolumeUp, Hotkeys.Win | Hotkeys.Shift, 0x70);
        var round = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(st))!;
        Check(round.Hotkey(HotkeyAction.AppVolumeUp) == (Hotkeys.Win | Hotkeys.Shift, 0x70) && round.Hotkey(HotkeyAction.MainVolumeUp) == (Hotkeys.Win | Hotkeys.Ctrl, 0x72), "1.7.3.6: a changed combination is saved and loads back, and the other actions keep theirs");
        Check(HotkeyActions.Current(HotkeyAction.AppVolumeUp, a => (0, 0)) == (Hotkeys.Win, 0x72) && HotkeyActions.Current(HotkeyAction.AppVolumeUp, a => (Hotkeys.Win | Hotkeys.Shift, 0x70)) == (Hotkeys.Win | Hotkeys.Shift, 0x70), "1.7.3.6: a settings value that is not a usable combination falls back to the default");
        var current = (HotkeyAction a) => round.Hotkey(a);
        Check(HotkeyActions.Conflict(HotkeyAction.AppVolumeUp, Hotkeys.Win | Hotkeys.Ctrl, 0x72, current) == HotkeyAction.MainVolumeUp && HotkeyActions.Conflict(HotkeyAction.AppVolumeUp, Hotkeys.Win | Hotkeys.Alt, 0x71, current) == null, "1.7.3.6: a combination another action holds is found, a free one is not");
        Check(HotkeyActions.Row(HotkeyAction.AppVolumeUp, Hotkeys.Win, 0x72) == "Louder: the app in front: Windows+F3" && HotkeyActions.Changed(HotkeyAction.AppVolumeDown, Hotkeys.Win, 0x70) == "Quieter: the app in front is now Windows+F1", "1.7.3.6: the list row and the spoken line say the action and its keys");
        Check(HotkeyActions.TakenBy(HotkeyAction.AppVolumeUp, Hotkeys.Win | Hotkeys.Ctrl, 0x72, HotkeyAction.MainVolumeUp).Contains("already used by Louder: the main output") && HotkeyActions.TakenByAnotherProgram(HotkeyAction.MuteMic, Hotkeys.Win, 0x72).Contains("used by another program") && HotkeyActions.NotUsable(HotkeyAction.MuteMic, "A combination needs Ctrl, Alt, Shift or Windows").Contains("keeps its keys"), "1.7.3.6: every refusal names the action, the combination and what happens to the old keys");
        Check(Hotkeys.ModifierChoices.Any(m => m.Mods == Hotkeys.Win && m.Name == "Windows") && Hotkeys.IsValid(Hotkeys.Win, 0x72) && Hotkeys.IsValid(Hotkeys.Win | Hotkeys.Ctrl, 0x71), "1.7.3.6: Windows alone is now a modifier choice, so Win+F3 can be saved");

        // 1.7.3.7: a function key may stand alone. It types nothing, so it cannot be stolen from normal typing,
        // and a keyboard-only user may well want a bare F9 or F12. Everything else still needs a modifier.
        Check(Hotkeys.IsFunctionKey(0x70) && Hotkeys.IsFunctionKey(0x7B) && Hotkeys.IsFunctionKey(0x87) && !Hotkeys.IsFunctionKey(0x6F) && !Hotkeys.IsFunctionKey(0x88) && !Hotkeys.IsFunctionKey('A'), "1.7.3.7: F1 to F24 are function keys, F0 and F25 are not, and a letter is not");
        Check(Hotkeys.IsValid(0, 0x78) && Hotkeys.IsValid(0, 0x70) && Hotkeys.IsValid(0, 0x87), "1.7.3.7: a bare function key (F9, F1, F24) is a usable combination");
        Check(!Hotkeys.IsValid(0, 'A') && !Hotkeys.IsValid(0, '0') && !Hotkeys.IsValid(0, 0x20) && !Hotkeys.IsValid(0, 0x09) && !Hotkeys.IsValid(0, 0x0D) && !Hotkeys.IsValid(0, 0x25) && !Hotkeys.IsValid(0, 0xBA), "1.7.3.7: a bare letter, digit, space, Tab, Enter, arrow or punctuation key is still refused");
        Check(Hotkeys.IsValid(Hotkeys.Ctrl | Hotkeys.Alt, 0x78) && Hotkeys.IsValid(Hotkeys.Win, 0x70), "1.7.3.7: a function key with a modifier is still fine, so nothing that worked before is lost");
        Check(Hotkeys.Describe(0, 0x78) == "F9" && Hotkeys.Describe(0, 0x87) == "F24" && Hotkeys.Describe(Hotkeys.Ctrl | Hotkeys.Alt, 0x78) == "Ctrl+Alt+F9" && Hotkeys.Describe(0, 'A') == "A" && Hotkeys.Describe(0, 0x1B) == "(none)", "1.7.3.7: a bare function key is spoken as just its name, with no empty modifier in front");
        Check(Hotkeys.NeedsModifier.Contains("or a function key on its own") && HotkeyActions.NotUsable(HotkeyAction.AppVolumeUp, Hotkeys.NeedsModifier).StartsWith("A combination needs Ctrl, Alt, Shift or Windows, or a function key on its own") && HotkeyActions.NotUsable(HotkeyAction.AppVolumeUp, Hotkeys.NeedsModifier).EndsWith("keeps its keys"), "1.7.3.7: the refusal line now says a function key may stand alone, and still says the old keys stay");
        {
            var saved = new Settings();
            saved.SetHotkey(HotkeyAction.AppVolumeUp, 0, 0x78);
            Check(HotkeyActions.Current(HotkeyAction.AppVolumeUp, saved.Hotkey) == (0, 0x78), "1.7.3.7: a saved bare function key is read back as itself, not replaced by the default");
            Check(HotkeyActions.Row(HotkeyAction.AppVolumeUp, 0, 0x78) == "Louder: the app in front: F9" && HotkeyActions.Changed(HotkeyAction.AppVolumeUp, 0, 0x78) == "Louder: the app in front is now F9", "1.7.3.7: the list row and the spoken line name a bare function key properly");
            Check(HotkeyActions.Conflict(HotkeyAction.AppVolumeUp, 0, 0x78, saved.Hotkey) == null && HotkeyActions.Conflict(HotkeyAction.MuteMic, 0, 0x78, saved.Hotkey) == HotkeyAction.AppVolumeUp, "1.7.3.7: a bare function key can be taken by another action, so the clash check still sees it");
        }
        string hf2 = File.ReadAllText(Path.Combine(FindUp("src"), "HotkeysForm.cs"));
        Check(hf2.Contains("Hotkeys.Check(mods, vk)") && hf2.Contains("Hotkeys.CaptureProblem.NeedsModifier") && hf2.Contains("HotkeyActions.NotSupported(action, mods, vk)"), "1.7.3.7: the recording window asks the rule for the reason, and says the right line for each one");

        // 1.7.3.7: the capture itself. Ctrl with a punctuation key, a letter and a function key all work, and a
        // combination that has a modifier is never refused with the "needs a modifier" line.
        Check(Hotkeys.Check(Hotkeys.Ctrl, 0xBF) == Hotkeys.CaptureProblem.None && Hotkeys.IsValid(Hotkeys.Ctrl, 0xBF), "1.7.3.7: Ctrl with the slash key (VK_OEM_2) is a usable combination, not a refusal");
        Check(Hotkeys.KeyName(0xBF) == "/" && Hotkeys.Describe(Hotkeys.Ctrl, 0xBF) == "Ctrl+/" && Hotkeys.Describe(Hotkeys.Ctrl | Hotkeys.Alt, 0xBD) == "Ctrl+Alt+-", "1.7.3.7: a punctuation key is named and spoken, so Ctrl+slash reads as Ctrl+/");
        Check(new[] { 0xBA, 0xBB, 0xBC, 0xBD, 0xBE, 0xBF, 0xC0, 0xDB, 0xDC, 0xDD, 0xDE }.All(vk => Hotkeys.KeyChoices.Any(k => k.Vk == vk) && Hotkeys.IsValid(Hotkeys.Ctrl, vk)), "1.7.3.7: every punctuation key (VK_OEM_1 to VK_OEM_7) can be used with a modifier");
        Check(Hotkeys.Check(Hotkeys.Ctrl, 'A') == Hotkeys.CaptureProblem.None && Hotkeys.Check(Hotkeys.Alt | Hotkeys.Shift, 'M') == Hotkeys.CaptureProblem.None, "1.7.3.7: Ctrl with a letter, and Alt+Shift with a letter, are usable");
        Check(Hotkeys.Check(Hotkeys.Ctrl, 0x78) == Hotkeys.CaptureProblem.None && Hotkeys.Check(Hotkeys.Win | Hotkeys.Ctrl, 0x72) == Hotkeys.CaptureProblem.None, "1.7.3.7: Ctrl with a function key, and the default Ctrl+Win+F3, are usable");
        Check(Hotkeys.Check(0, 0x78) == Hotkeys.CaptureProblem.None, "1.7.3.7: a bare function key needs no modifier");
        Check(Hotkeys.Check(0, 'A') == Hotkeys.CaptureProblem.NeedsModifier && Hotkeys.Check(0, '7') == Hotkeys.CaptureProblem.NeedsModifier && Hotkeys.Check(0, 0x20) == Hotkeys.CaptureProblem.NeedsModifier && Hotkeys.Check(0, 0xBF) == Hotkeys.CaptureProblem.NeedsModifier && Hotkeys.Check(0, 0x0D) == Hotkeys.CaptureProblem.NeedsModifier && Hotkeys.Check(0, 0x25) == Hotkeys.CaptureProblem.NeedsModifier, "1.7.3.7: a bare letter, digit, space, punctuation, Enter or arrow key is refused as needing a modifier");
        Check(Hotkeys.Check(Hotkeys.Ctrl, 0x14) == Hotkeys.CaptureProblem.NotSupported && Hotkeys.Check(Hotkeys.Ctrl, 0x2C) == Hotkeys.CaptureProblem.NotSupported && Hotkeys.Check(Hotkeys.Win, 0x25) == Hotkeys.CaptureProblem.NotSupported, "1.7.3.7: a key SoundSetup does not offer (Caps Lock, Print Screen, an arrow) is refused as unsupported once a modifier is held");
        Check(Hotkeys.Check(Hotkeys.Ctrl | Hotkeys.Alt | Hotkeys.Shift | Hotkeys.Win, 0x78) == Hotkeys.CaptureProblem.NotSupported, "1.7.3.7: a modifier set SoundSetup does not offer is refused as unsupported");
        Check(Hotkeys.KeyChoices.All(k => Hotkeys.ModifierChoices.All(m => Hotkeys.Check(m.Mods, k.Vk) != Hotkeys.CaptureProblem.NeedsModifier)), "1.7.3.7: no combination that has a modifier is ever refused as needing one");
        Check(HotkeyActions.NotSupported(HotkeyAction.AppVolumeUp, Hotkeys.Ctrl, 0x14).StartsWith("That key is not a combination SoundSetup offers") && HotkeyActions.NotSupported(HotkeyAction.AppVolumeUp, Hotkeys.Ctrl | Hotkeys.Alt | Hotkeys.Shift | Hotkeys.Win, 0x78).Contains("is not a combination SoundSetup offers") && HotkeyActions.NotSupported(HotkeyAction.AppVolumeUp, Hotkeys.Ctrl, 0x14).EndsWith("keeps its keys"), "1.7.3.7: the unsupported-key line names the key when it can and always says the old keys stay");
        Check(hf2.Contains("Application.AddMessageFilter(this)") && hf2.Contains("Application.RemoveMessageFilter(this)") && hf2.Contains("PreFilterMessage") && hf2.Contains("GetAsyncKeyState") && !hf2.Contains("Control.ModifierKeys"), "1.7.3.7: the recorder sees the key before the list does, and reads the modifiers from the keyboard itself");

        // 1.7.3.7: the modifier reading itself. The bug he hit was that no modifier was ever seen, so every
        // combination was refused as needing one. The reading now comes from three sources combined; the maths is
        // plain data, and the tests below cover each modifier alone, every pair, and every combination of all four.
        {
            var singles = new[] { (true, false, false, false, Hotkeys.Ctrl), (false, true, false, false, Hotkeys.Alt),
                                  (false, false, true, false, Hotkeys.Shift), (false, false, false, true, Hotkeys.Win) };
            Check(singles.All(s => Hotkeys.ModsFrom(s.Item1, s.Item2, s.Item3, s.Item4) == s.Item5), "1.7.3.7: each modifier on its own is read as itself (Ctrl, Alt, Shift, Windows)");
            bool everyCombination = true;
            for (int bits = 0; bits < 16; bits++)
            {
                bool c = (bits & 1) != 0, a = (bits & 2) != 0, sh = (bits & 4) != 0, w = (bits & 8) != 0;
                int expect = (c ? Hotkeys.Ctrl : 0) | (a ? Hotkeys.Alt : 0) | (sh ? Hotkeys.Shift : 0) | (w ? Hotkeys.Win : 0);
                if (Hotkeys.ModsFrom(c, a, sh, w) != expect) everyCombination = false;
            }
            Check(everyCombination, "1.7.3.7: all sixteen combinations of Ctrl, Alt, Shift and Windows are read correctly, singles and pairs included");
            Check(Hotkeys.ModsFrom(true, true, true, true) == (Hotkeys.Ctrl | Hotkeys.Alt | Hotkeys.Shift | Hotkeys.Win) && Hotkeys.ModsFrom(false, false, false, false) == 0, "1.7.3.7: all four together, and none at all, are both read correctly");
        }
        Check(new[] { Hotkeys.Ctrl, Hotkeys.Alt, Hotkeys.Shift, Hotkeys.Win }.All(m => Hotkeys.Check(m, 0xBF) == Hotkeys.CaptureProblem.None && Hotkeys.Check(m, 0x78) == Hotkeys.CaptureProblem.None && Hotkeys.Check(m, 'A') == Hotkeys.CaptureProblem.None), "1.7.3.7: each modifier on its own with the slash key, a function key and a letter is a usable combination");
        Check(new[] { Hotkeys.Ctrl, Hotkeys.Alt, Hotkeys.Shift, Hotkeys.Win }.All(m => Hotkeys.ModifierChoices.Any(x => x.Mods == m)), "1.7.3.7: Ctrl, Alt, Shift and Windows are each offered as a modifier on their own, so a held modifier is never refused as missing");
        Check(Hotkeys.Check(Hotkeys.Ctrl | Hotkeys.Alt, 0xBF) == Hotkeys.CaptureProblem.None && Hotkeys.Check(Hotkeys.Ctrl | Hotkeys.Shift, 0xBF) == Hotkeys.CaptureProblem.None && Hotkeys.Check(Hotkeys.Ctrl | Hotkeys.Win, 0xBF) == Hotkeys.CaptureProblem.None, "1.7.3.7: a punctuation key with two modifiers is usable too");
        Check(Hotkeys.Check(Hotkeys.Ctrl | Hotkeys.Alt, 0x78) == Hotkeys.CaptureProblem.None && Hotkeys.Check(Hotkeys.Ctrl | Hotkeys.Alt | Hotkeys.Shift, 0x78) == Hotkeys.CaptureProblem.None, "1.7.3.7: a function key with modifiers is usable, and so is a bare one");
        Check(Hotkeys.IsModifierKey(0x10) && Hotkeys.IsModifierKey(0x11) && Hotkeys.IsModifierKey(0x12) && Hotkeys.IsModifierKey(0x5B) && Hotkeys.IsModifierKey(0x5C) && Hotkeys.IsModifierKey(0xA0) && Hotkeys.IsModifierKey(0xA5) && !Hotkeys.IsModifierKey('A') && !Hotkeys.IsModifierKey(0xBF) && !Hotkeys.IsModifierKey(0x78), "1.7.3.7: the modifier keys are recognised as modifiers, and a letter, a punctuation key and a function key are not");
        Check(hf2.Contains("GetAsyncKeyState") && hf2.Contains("GetKeyState") && hf2.Contains("WM_SYSKEYDOWN") && hf2.Contains("Hotkeys.ModsFrom(") && hf2.Contains("Startup.Log(\"hotkey capture"), "1.7.3.7: the modifiers come from the physical key state, the queue state and the message itself, and every capture is written to the log");

        // 1.7.3.7: a cue with the window minimised or hidden. The status box only notifies while the window is there
        // to be announced, so those cues go through the screen reader instead, and no tray balloon is used at all.
        {
            var shown = Notify.For(true);
            var hidden = Notify.For(false);
            Check(shown.UpdateBox && shown.UiaNotification && !shown.Speak, "1.7.3.7: with the window open a cue goes to the status box and its notification, and is not spoken as well");
            Check(hidden.UpdateBox && !hidden.UiaNotification && hidden.Speak, "1.7.3.7: with the window minimised or in the tray the same cue is spoken instead, because the box cannot notify anyone then");
            Check(!(shown.Speak && shown.UiaNotification) && !(hidden.Speak && hidden.UiaNotification), "1.7.3.7: a cue is never said twice, whichever window state it is in");
            Check(Notify.WindowUsable(true, false) && !Notify.WindowUsable(true, true) && !Notify.WindowUsable(false, false) && !Notify.WindowUsable(false, true), "1.7.3.7: a minimised or hidden window is never treated as able to notify");
            string form4 = File.ReadAllText(Path.Combine(FindUp("src"), "MainForm.cs"));
            Check(form4.Contains("Notify.For(Notify.WindowUsable(Visible, WindowState == FormWindowState.Minimized))") && form4.Contains("void SpeakCue(string text, bool beepOn)") && form4.Contains("RaiseAutomationNotification"), "1.7.3.7: the status line asks the rule and speaks when the window cannot notify");
            string allSrc = string.Join("\n", Directory.GetFiles(FindUp("src"), "*.cs").Select(File.ReadAllText));
            Check(!allSrc.Contains("ShowBalloonTip"), "1.7.3.7: no tray balloon is shown anywhere, on minimise, at start or at any other time");
            Check(form4.Contains("readonly NotifyIcon tray = new()") && form4.Contains("tray.Visible = true") && form4.Contains("tray.Text ="), "1.7.3.7: the tray icon itself stays, with its tooltip, so the app is still reachable from the tray");
        }
        string hf = File.ReadAllText(Path.Combine(FindUp("src"), "HotkeysForm.cs"));
        Check(hf.Contains("AccessibleName = \"Keyboard shortcuts\"") && hf.Contains("ProcessCmdKey") && hf.Contains("StartRecording") && hf.Contains("CancelRecording") && hf.Contains("Recording for ") && hf.Contains("Cancelled. ") && hf.Contains("btnCancel"), "1.7.3.6: the shortcuts window is a screen-reader list with record, announce and cancel");
        Check(!form3.Contains("Win+F4") && !hf.Contains("Win+F4"), "1.7.3.6: no leftover Win+F4 wording in the app or the window");
    }


    // 1.7.3.25: the mains hum is cancelled adaptively instead of notched, and every stage is proved to be reached
    // through the APO's own sample loop.
    {
        var st25 = new Settings();
        Check(!st25.HumOn && st25.HumBaseHz == 60, "1.7.3.25: hum removal still starts off at 60 Hz, so a fresh install is unchanged");
        string hc = File.ReadAllText(Path.Combine(FindUp("plugin"), "mm_humcancel.h"));
        Check(hc.Contains("#define MM_HC_MAX 16") && hc.Contains("#define MM_HC_DRIFT 0.02") && hc.Contains("#define MM_HC_MAX_AMP 4.0"),
              "1.7.3.25: the canceler has 16 harmonics (60 Hz to 960 Hz), a drift clamp and a clamp on each harmonic");
        Check(!hc.Contains("malloc") && !hc.Contains("free(") && !hc.Contains("new "), "1.7.3.25: the canceler allocates nothing, so it is safe on the audio thread");
        Check(hc.Contains("mm_hc_reset") && hc.Contains("if (rebuild)") && hc.Contains("h->dphase > hi"), "1.7.3.25: the canceler has a reset path and keeps the tracked frequency inside its clamp");
        string chain25 = File.ReadAllText(Path.Combine(FindUp("plugin"), "mm_chain.h"));
        Check(chain25.Contains("#define MM_CHAIN_HUM_MODE 2") && chain25.Contains("#if MM_CHAIN_HUM_MODE == 1") && chain25.Contains("#include \"mm_hum.h\""),
              "1.7.3.25: the canceler is the chain's hum stage, and the notch is still reachable behind the switch");
        string glue25 = File.ReadAllText(Path.Combine(FindUp("apo"), "mm_apo_glue.h"));
        Check(glue25.Contains("mm_chain_hum_sample(chain, x, nc);") && glue25.IndexOf("mm_chain_hum_sample(chain, x, nc);") < glue25.IndexOf("mm_eq_sample(&chain->eq, x, nc);"),
              "1.7.3.25: the APO's sample loop calls the hum stage before the equalizer, which it never did before");
        string cpp25 = File.ReadAllText(Path.Combine(FindUp("apo"), "MicTuneAPO.cpp"));
        Check(cpp25.Contains("LiveSet(L\"LiveHumCancelState\"") && cpp25.Contains("LiveSet(L\"LiveHumCancelAttenDbX10\"") && cpp25.Contains("LiveSet(L\"LiveHumCancelF0X100\""),
              "1.7.3.25: the filter reports the canceler's on state, its convergence state, its attenuation and the frequency it locked to");
        Check(cpp25.Contains("memset(&m_chain, 0, sizeof m_chain); mm_chain_set(&m_chain, &m_set, (float)m_rate);") && cpp25.Contains("mm_chain_set(&m_chain, &m_set, (float)m_rate);"),
              "1.7.3.25: a stream reset or a device change starts the canceler over");
        string diag25 = File.ReadAllText(Path.Combine(FindUp("installer"), "..", "publish", "diagnose.ps1"));
        Check(diag25.Contains("LiveHumCancelState") && diag25.Contains("LiveHumCancelAttenDbX10") && diag25.Contains("LiveHumCancelF0X100") && diag25.Contains("Mains hum removal (1.7.3.25)"),
              "1.7.3.25: diagnose reports the canceler: on, locked, how much it is taking out, and the frequency it locked to");
        string ef25 = File.ReadAllText(Path.Combine(FindUp("src"), "EnhanceForm.cs"));
        Check(ef25.Contains("A cut of 12 dB for every octave below this frequency") && ef25.Contains("choose Off to keep the bottom of your voice"),
              "1.7.3.25: the low cut row says what it really does, because an 80 Hz cut is already 6 dB down at 60 Hz");
        string brs25 = File.ReadAllText(Path.Combine(FindUp("installer"), "..", "build-release.sh"));
        Check(brs25.Contains("tests-linux/apo_glue_test") && brs25.Contains("APO GLUE TEST FAILED"), "1.7.3.25: the build runs the APO loop test and stops if it fails");
        string ag25 = File.ReadAllText(Path.Combine(FindUp("tests-linux"), "apo_glue_test.c"));
        Check(ag25.Contains("the APO sample loop really applies the hum stage") && ag25.Contains("the equalizer is reached") && ag25.Contains("the compressor is reached") && ag25.Contains("the s-boost is reached"),
              "1.7.3.25: every stage is measured through the APO's own loop, not just configured");
        string readme25 = File.ReadAllText(Path.Combine(FindUp("installer"), "..", "publish", "README.txt"));
        Check(readme25.Contains("WHAT IS NEW IN 1.7.3.25") && readme25.Contains("never called the hum stage"), "1.7.3.25: the Read me says what changed and why the notch never worked on his microphone");
    }

    // 1.7.3.27: the presets, the low cut route, and his own saved presets.
    {
        var presetRows = File.ReadAllLines(Path.Combine(FindUp("tests-linux"), "presets.txt"))
            .Select(l => { int h = l.IndexOf('#'); return (h >= 0 ? l[..h] : l).Trim(); })
            .Where(l => l.Length > 0)
            .Select(l => l.Split(','))
            .ToList();
        Check(presetRows.Count == Enum.GetValues<EqPreset>().Length - 1, "1.7.3.27: presets.txt has a row for every preset except Custom");
        bool sameTable = true, noCut = true;
        foreach (var r in presetRows)
        {
            var pv = Enum.Parse<EqPreset>(r[0]);
            var v = EnhanceParams.EqValues(pv);
            double Num(int i) => double.Parse(r[i], System.Globalization.CultureInfo.InvariantCulture);
            if (v.lowCut != 0 || (int)Num(1) != 0) noCut = false;
            if (v.bass != Num(2) || v.lowMid != Num(3) || v.presence != Num(4) || v.treble != Num(5) || v.preamp != Num(6))
            { sameTable = false; Console.WriteLine("  preset differs from presets.txt: " + r[0]); }
        }
        Check(noCut, "1.7.3.27: no preset brings a low cut; the voice clean-up's high-pass is the only low cut in the chain");
        Check(sameTable, "1.7.3.27: the presets in src/Enhance.cs are exactly the ones tests-linux/presets.txt measures");

        var keep = EnhanceParams.Off with { LowCutHz = 100 };
        Check(keep.WithEqPreset(EqPreset.Warm).LowCutHz == 100 && keep.WithSoundPreset(EqPreset.QuietTalker).LowCutHz == 100,
            "1.7.3.27: a preset leaves the low cut he set exactly where he put it");

        Check(EnhanceParams.Off.WithSoundPreset(EqPreset.QuietTalker).Comp == CompPreset.Strong
              && EnhanceParams.Off.WithSoundPreset(EqPreset.NoisyRoom).Comp == CompPreset.Gentle
              && EnhanceParams.Off.WithSoundPreset(EqPreset.DeepVoice).Comp == CompPreset.Off,
            "1.7.3.27: Quiet talker brings the strong compressor, Noisy room the gentle one, Deep voice leaves the compressor alone");
        Check(Enum.GetValues<EqPreset>().All(q => EnhanceParams.EqPurpose(q).Length > 10 && EnhanceParams.EqName(q).Length > 3),
            "1.7.3.27: every preset has a name and a sentence saying what it is for");
        Check(EnhanceParams.EqPurpose(EqPreset.DeepVoice).Contains("no low cut") && !EnhanceParams.EqName(EqPreset.Voice).Contains("low cut"),
            "1.7.3.27: the words say there is no low cut in a preset");

        var his = System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"SettingsVersion\":4,\"EqPreset\":4,\"EqLowCutHz\":80,\"EqBassDb\":0,\"EqLowMidDb\":0,\"EqPresenceDb\":-3,\"EqTrebleDb\":-4,\"EqPreampDb\":0}")!;
        his.Upgrade();
        Check(his.EqLowCutHz == 0 && his.LowCutPresetFix && his.SettingsVersion == 5,
            "1.7.3.27: a saved Less harsh loses the 80 Hz cut the preset brought, and the window says so once");
        var handSet = System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"SettingsVersion\":4,\"EqPreset\":6,\"EqLowCutHz\":100,\"EqBassDb\":2,\"EqLowMidDb\":0,\"EqPresenceDb\":-3,\"EqTrebleDb\":-4,\"EqPreampDb\":0}")!;
        handSet.Upgrade();
        Check(handSet.EqLowCutHz == 100 && !handSet.LowCutPresetFix, "1.7.3.27: a low cut he set himself stays exactly where he put it");
        Check(EnhanceParams.OldPresetLowCutFor(0, -2, 2.5, 1.5, -1) == 80 && EnhanceParams.OldPresetLowCutFor(2, 0, 0, 0, 0) == null,
            "1.7.3.27: the move only touches the bands a preset used to bring");

        var st = new Settings();
        st.SavePreset("My desk", EnhanceParams.Off.WithSoundPreset(EqPreset.DeepVoice) with { LowCutHz = 100 });
        st.SavePreset("  My   desk  ", EnhanceParams.Off.WithSoundPreset(EqPreset.QuietTalker));
        Check(st.SavedPresets.Count == 1 && st.SavedPresets[0].Name == "My desk", "1.7.3.27: saving under the same name replaces it, and the name is tidied");
        var json = System.Text.Json.JsonSerializer.Serialize(st);
        var reloaded = System.Text.Json.JsonSerializer.Deserialize<Settings>(json)!;
        Check(reloaded.SavedPresets.Count == 1 && reloaded.SavedPresets[0].Values == st.SavedPresets[0].Values && reloaded.FindPreset("my DESK") != null,
            "1.7.3.27: his preset comes back with every value after a restart, and its name is found whatever the capitals");
        Check(st.DeletePreset("My desk") && st.SavedPresets.Count == 0 && !st.DeletePreset("My desk"), "1.7.3.27: a preset can be deleted, once");
        Check(SavedPreset.CleanName(new string('x', 60)).Length == SavedPreset.MaxNameLength && SavedPreset.CleanName("   ") == "",
            "1.7.3.27: a long name is cut to fit and an empty name is refused");

        string ef27 = File.ReadAllText(Path.Combine(FindUp("src"), "EnhanceForm.cs"));
        Check(ef27.Contains("Save as m&y preset") && ef27.Contains("For&get my preset") && ef27.Contains("box.AccessibleName = \"Preset name\"") && ef27.Contains("\"My preset: \""),
            "1.7.3.27: the window saves a preset under a name he types, lists it, and can delete it, with a label a screen reader reads");
        Check(ef27.Contains("Eq = c == cmbLowCut ? current.Eq : EqPreset.Custom"), "1.7.3.27: moving the low cut no longer turns a preset into Custom");
        string brs27 = File.ReadAllText(Path.Combine(FindUp("installer"), "..", "build-release.sh"));
        Check(brs27.Contains("tests-linux/preset_test") && brs27.Contains("PRESET TEST FAILED") && brs27.Contains("tests-linux/presets.txt"),
            "1.7.3.27: the build measures every preset and stops if one brings a low cut");
        string readme27 = File.ReadAllText(Path.Combine(FindUp("installer"), "..", "publish", "README.txt"));
        Check(readme27.Contains("WHAT IS NEW IN 1.7.3.27") && readme27.Contains("no preset brings a low cut") && readme27.Contains("Deep voice"),
            "1.7.3.27: the Read me says what the presets do, with the measured numbers");
    }

    // 1.7.3.28: the volume keys said everything twice. One press, one line, and no press dropped.
    {
        var said = new List<string>();
        var press = new VolumePress();

        // a tap: the press says the line, and the first repeat tick finds the key already let go
        said.Add(press.Press(HotkeyAction.AppVolumeUp, "Chrome", "Chrome 71 percent", 71));
        string? tapRelease = press.Release();
        if (tapRelease != null) said.Add(tapRelease);
        press.Stop();
        Check(said.Count == 1 && said[0] == "Chrome 71 percent" && press.RepeatSteps == 0,
            "1.7.3.28: a tap says one line, not the same line twice");

        // a hold of one second: the press value, the steps, then the final value once
        said.Clear();
        int v = 70, steps = 1;
        said.Add(press.Press(HotkeyAction.MainVolumeUp, "Main volume", "Main volume 71 percent", ++v));
        for (int held = VolumeRepeat.DelayMs; held <= 1000; held += VolumeRepeat.IntervalMs) { v++; steps++; press.Step(VolumeKeys.Say("Main volume", v), v); }
        string? holdRelease = press.Release();
        if (holdRelease != null) said.Add(holdRelease);
        press.Stop();
        Check(said.Count == 2 && said[1] == "Main volume " + v + " percent" && press.RepeatSteps == 0 && steps == VolumeRepeat.StepsAt(1000),
            "1.7.3.28: a hold says the press value and then the final value, once each, after " + steps + " steps");

        // two presses 100 ms apart: both move the volume and both are said
        said.Clear();
        v = 70;
        said.Add(press.Press(HotkeyAction.AppVolumeUp, "Chrome", "Chrome 71 percent", ++v));
        press.Stop();   // MainForm stops the pending repeat before a new press, instead of dropping it
        said.Add(press.Press(HotkeyAction.AppVolumeUp, "Chrome", "Chrome 72 percent", ++v));
        string? doubleRelease = press.Release();
        if (doubleRelease != null) said.Add(doubleRelease);
        press.Stop();
        Check(said.Count == 2 && v == 72 && said[1] == "Chrome 72 percent",
            "1.7.3.28: two presses 100 ms apart move the volume twice and say two lines");

        // the release names the app that was in front at the press, not whatever is in front later
        press.Press(HotkeyAction.AppVolumeUp, "Chrome", "Chrome 60 percent", 60);
        press.Step(VolumeKeys.Say("Chrome", 65), 65);
        Check(press.Release() == "Chrome 65 percent", "1.7.3.28: the release names the app that was in front at the press");
        press.Stop();
        Check(!press.Active && press.Release() == null && press.Percent == -1, "1.7.3.28: after the repeat stops there is nothing left to say");

        string form28 = File.ReadAllText(Path.Combine(FindUp("src"), "MainForm.cs"));
        Check(!form28.Contains("already moving under a held key") && form28.Contains("repeatPress.Press(action, name, text, percent.Value)")
              && form28.Contains("string? finalText = repeatPress.Release();"),
            "1.7.3.28: the window says one line per press, and a second press replaces the pending one instead of being dropped");
        string readme28 = File.ReadAllText(Path.Combine(FindUp("installer"), "..", "publish", "README.txt"));
        Check(readme28.Contains("WHAT IS NEW IN 1.7.3.28") && readme28.Contains("volume keys said everything twice"),
            "1.7.3.28: the Read me says what was wrong with the volume keys and what changed");
    }

    // 1.7.3.29: the bug pass. Settings that cannot be lost, the limiter switch, and the words that did not match the code.
    {
        // ---- settings durability, in a folder of its own ----
        string dir = Path.Combine(Path.GetTempPath(), "soundsetup-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var was = Settings.FolderOverride;
        try
        {
            Settings.FolderOverride = dir;
            new Settings { GainPercent = 111 }.Save();
            new Settings { GainPercent = 222 }.Save();
            Check(File.Exists(Path.Combine(dir, "settings.bak.json")), "1.7.3.29: a save keeps the previous good settings as settings.bak.json");
            Check(Settings.Load().GainPercent == 222, "1.7.3.29: the newest settings are the ones that load");

            File.WriteAllText(Path.Combine(dir, "settings.json"), "{ this is not json");
            var recovered = Settings.Load();
            Check(recovered.SettingsRecoveredFromBackup && recovered.GainPercent == 111 && File.Exists(Settings.BadPath),
                "1.7.3.29: a settings file that will not read is kept as settings.bad.json and the last good copy is used (the one before the newest file)");

            File.Delete(Path.Combine(dir, "settings.bak.json"));
            File.WriteAllText(Path.Combine(dir, "settings.json"), "not json either");
            var reset = Settings.Load();
            Check(reset.SettingsWereReset && !reset.SettingsRecoveredFromBackup && File.Exists(Settings.BadPath) && reset.GainPercent == 100,
                "1.7.3.29: with no good copy the app starts from defaults, says so, and still keeps the bad file");

            string good = "{ \"GainPercent\": 150 }";
            File.WriteAllText(Path.Combine(dir, "settings.json"), good);
            File.Delete(Settings.BadPath);
            Directory.CreateDirectory(Path.Combine(dir, "settings.tmp"));   // makes the temp write fail, as a full disk would
            new Settings { GainPercent = 333 }.Save();
            Check(File.ReadAllText(Path.Combine(dir, "settings.json")) == good,
                "1.7.3.29: a settings write that fails half way leaves the previous file exactly as it was");
        }
        finally
        {
            Settings.FolderOverride = was;
            try { Directory.Delete(dir, true); } catch { }
        }

        // ---- the limiter switch reaches the filter ----
        string own29 = File.ReadAllText(Path.Combine(FindUp("src"), "OwnApo.cs"));
        string apo29 = File.ReadAllText(Path.Combine(FindUp("apo"), "MicTuneAPO.cpp"));
        string chain29 = File.ReadAllText(Path.Combine(FindUp("plugin"), "mm_chain.h"));
        Check(own29.Contains("k.SetValue(\"LimitOn\"") && apo29.Contains("L\"LimitOn\"") && chain29.Contains("((s->limit_set && s->limit_on) || s->eq.on || s->dyn.comp_on || s->sib.on)"),
            "1.7.3.29: the voice limiter switch is written by the app, read by the filter and obeyed by the dynamics");
        Check(chain29.Contains("int limit_set, limit_on;") && chain29.Contains("1.7.3.30: the switch can add the limiter"),
            "1.7.3.29: a snapshot with no limiter value keeps the old rule, so an older settings file behaves as before");

        // ---- the words match the code ----
        string form29 = File.ReadAllText(Path.Combine(FindUp("src"), "MainForm.cs"));
        Check(form29.Contains("message != null && settings.Method == Method.VirtualCable)"),
            "1.7.3.29: the mono-off note is only said on the cable path, because the filter runs those stages either way");
        Check(form29.Contains("It leaves out mains hum removal") && File.ReadAllText(Path.Combine(FindUp("src"), "EnhanceForm.cs")).Contains("It leaves out mains hum removal"),
            "1.7.3.29: the Compare button says it leaves out mains hum removal");
        Check(form29.Contains("Works with the own mic filter and with the Virtual cable method") && !form29.Contains("does not have this stage"),
            "1.7.3.29: the voice clean-up says it works on both methods");
        string ef29 = File.ReadAllText(Path.Combine(FindUp("src"), "EnhanceForm.cs"));
        Check(ef29.Contains("there whenever voice clean-up is on") && ef29.Contains("cmbEq.AccessibleDescription = purpose.Text"),
            "1.7.3.29: the low cut row is exact, and the preset description can be read again from the list itself");

        // ---- the stage mask and the dead value ----
        string apos29 = File.ReadAllText(Path.Combine(FindUp("src"), "ApoSetup.cs"));
        string diag29 = File.ReadAllText(Path.Combine(FindUp("publish"), "diagnose.ps1"));
        Check(apos29.Contains("(\"Stages\", 7)") && diag29.Contains("Stages the filter is running") && diag29.Contains("-band 7"),
            "1.7.3.29: the filter's stage mask is written with every change and diagnose prints it");
        Check(!apos29.Contains("DynOn") && !apo29.Contains("L\"DynOn\""), "1.7.3.29: the dead DynOn value is gone");

        // ---- the hum meter and the words diagnose uses for it ----
        string hc29 = File.ReadAllText(Path.Combine(FindUp("plugin"), "mm_humcancel.h"));
        Check(hc29.Contains("h->atten_db = 60.0;") && hc29.Contains("no hum heard at all"),
            "1.7.3.29: near-perfect cancellation reports a high figure instead of 0 dB, and no hum at all still reports 0");
        Check(diag29.Contains("'locked on'") && diag29.Contains("A reading of 0 dB is normal"),
            "1.7.3.29: diagnose prints the canceler's state word and says a 0 dB reading is normal at the start of a stream");
    }

    // 1.7.3.30: the eight from the independent review.
    {
        string nsi30 = File.ReadAllText(Path.Combine(FindUp("installer"), "MicTune.nsi"));
        int copy = nsi30.IndexOf("CopyFiles /SILENT \"$MigrateFrom\\recovery\\*.reg\" \"$INSTDIR\\recovery\"");
        int rm = nsi30.IndexOf("RMDir /r \"$MigrateFrom\\recovery\"");
        Check(copy > 0 && rm > copy && nsi30.IndexOf("CreateDirectory \"$INSTDIR\\recovery\"") < copy && nsi30.IndexOf("CreateDirectory \"$INSTDIR\\recovery\"") > 0,
            "1.7.3.30: Setup copies the FxProperties backups into the new folder before the old folder is cleared away");
        /* 1.7.3.59 (review pass 4): this used to assert the literal $COMMONAPPDATA, which is exactly the bug - this NSIS
           (3.06.1) defines no such variable, so those deletes never ran. The requirement is that the uninstaller removes the
           ProgramData logs using a variable that exists, with the context that makes it ProgramData set first. The
           compile-level evidence is the makensis warning count (0 now, 30 before); this check keeps it from drifting back. */
        string nsi30code = string.Join("\n", nsi30.Split('\n').Where(l => !l.TrimStart().StartsWith(";")));
        int unInit = nsi30code.IndexOf("Function un.onInit");
        int delHealth = nsi30code.IndexOf("$APPDATA\\SoundSetup\\app-health.log");
        /* Guard, not a behavioural test (an NSIS label fall-through cannot be run here): the down branch writes the note and
           must jump past the branch that deletes it, or the one path the note exists for explains nothing. */
        int down = nsi30code.IndexOf("micTune_apo_giveup_down:");
        int jump = nsi30code.IndexOf("Goto micTune_apo_giveup_up", down);
        int ok = nsi30code.IndexOf("micTune_apo_giveup_ok:");
        Check(down > 0 && jump > down && ok > jump,
            "1.7.3.59: the note written when the service will not start is not deleted by the branch right after it");
        Check(!nsi30code.Contains("$COMMONAPPDATA") && !nsi30code.Contains("$COMMONPROGRAMDATA")
              && delHealth > unInit && nsi30code.Contains("$APPDATA\\MicTune\\apo-load.log")
              && unInit > 0 && nsi30code.Substring(unInit, delHealth - unInit).Contains("SetShellVarContext all"),
            "1.7.3.30: the uninstaller removes the app's health log and the filter's own log from ProgramData, with a variable this NSIS defines");

        string chain30 = File.ReadAllText(Path.Combine(FindUp("plugin"), "mm_chain.h"));
        string vc30 = File.ReadAllText(Path.Combine(FindUp("src"), "VoiceClean.cs"));
        Check(chain30.Contains("((s->limit_set && s->limit_on) || s->eq.on || s->dyn.comp_on || s->sib.on)") && vc30.Contains("voice.Limiter || e.EqOn || e.CompOn || e.SBoostOn"),
            "1.7.3.30: the limiter row can add the limiter but never take away the one the equalizer or compressor needs, on both paths");

        string glue30 = File.ReadAllText(Path.Combine(FindUp("apo"), "mm_apo_glue.h"));
        string apo30 = File.ReadAllText(Path.Combine(FindUp("apo"), "MicTuneAPO.cpp"));
        string own30 = File.ReadAllText(Path.Combine(FindUp("src"), "OwnApo.cs"));
        string form30 = File.ReadAllText(Path.Combine(FindUp("src"), "MainForm.cs"));
        Check(glue30.Contains("float wl, float wr, float gain,") && apo30.Contains("mma_process(b, frames, ch, m_mono, m_wl, m_wr, m_set.gain,")
              && apo30.Contains("L\"GainPercent\"") && own30.Contains("k.SetValue(\"GainPercent\", gainPercent"),
            "1.7.3.30: the volume the app writes is read by the filter and applied in its sample loop");

        string audio30 = File.ReadAllText(Path.Combine(FindUp("src"), "Audio.cs"));
        Check(audio30.Contains("capture.RecordingStopped += ") && audio30.Contains("output.PlaybackStopped += ")
              && audio30.Contains("public Action<string>? Stopped;") && form30.Contains("bridge.Stopped = text =>"),
            "1.7.3.30: the cable bridge notices a stopped microphone or cable, says so, and the app tries again");

        var st30 = new Settings { BestTested = true, BestWeightLeft = 1, BestWeightRight = 0, BestForDeviceId = "mic-a", DeviceId = "mic-b" };
        var st30b = new Settings { BestTested = true, BestWeightLeft = 1, BestWeightRight = 0, BestForDeviceId = "mic-a", DeviceId = "mic-a" };
        Check(st30.Best.Tested == false && st30b.Best.Tested && st30b.Best.WeightLeft == 1,
            "1.7.3.30: Best quality weights are only used on the microphone they were measured on");

        string vst30 = File.ReadAllText(Path.Combine(FindUp("apo"), "mm_vst_link.h"));
        /* 1.7.3.44: this used to assert the fixed 1 ms constant, which the filter no longer uses, so it would have passed
           with any ceiling. It now asserts the budget's real bounds: the floor is 1 ms and the cap is 3 ms, not the 6 ms
           the chain used before 1.7.3.30. The mapping itself is a property test in chain_logic_test.c. */
        Check(vst30.Contains("#define MMVL_WAIT_MIN_MS 1") && vst30.Contains("#define MMVL_WAIT_MAX_MS 3") && !vst30.Contains("#define MMVL_WAIT_MAX_MS 6"), "1.7.3.44: the block budget is bounded by 1 ms and 3 ms, not the six tenths of a block the chain used before 1.7.3.30");

        string keys30 = File.ReadAllText(Path.Combine(FindUp("docs"), "SHORTCUT-KEYS.txt"));
        string readme30 = File.ReadAllText(Path.Combine(FindUp("publish"), "README.txt"));
        Check(keys30.Contains("the microphone chosen in SoundSetup (not the Windows default one)") && !keys30.Contains("DEFAULT microphone")
              && readme30.Contains("the microphone you chose in SoundSetup (the Microphone row above)")
              && !readme30.Contains("mutes and unmutes your default microphone"),
            "1.7.3.30: the Read me and the shortcut list say the same thing about the mute key");

        Check(form30.Contains("SpecialFolder.CommonApplicationData), \"SoundSetup\"") && form30.Contains("app-health.log"),
            "1.7.3.30: the health log goes to the folder its comment names");

        string ag30 = File.ReadAllText(Path.Combine(FindUp("tests-linux"), "apo_glue_test.c"));
        Check(ag30.Contains("1.7.3.30: the own mic filter applies the volume") && ag30.Contains("1.7.3.30: the Limiter row cannot take away the limiter"),
            "1.7.3.30: the volume and the limiter are measured through the APO loop, not just configured");
    }

    // 1.7.3.31: the four from the verification pass.
    {
        string diag31 = File.ReadAllText(Path.Combine(FindUp("publish"), "diagnose.ps1"));
        Check(diag31.Contains("'C:\\ProgramData\\SoundSetup\\app-health.log'") && !diag31.Contains("ProgramData\\MicTune\\app-health.log"),
            "1.7.3.31: diagnose reads the health log where the app writes it");

        string glue31 = File.ReadAllText(Path.Combine(FindUp("apo"), "mm_apo_glue.h"));
        string mix31 = File.ReadAllText(Path.Combine(FindUp("src"), "MonoMixer.cs"));
        Check(glue31.Contains("mm_softclip(m * gain)") && glue31.Contains("knee = 0.9f") && mix31.Contains("knee = 0.9f"),
            "1.7.3.31: the filter soft-clips the volume with the same knee as the cable path");

        string form31 = File.ReadAllText(Path.Combine(FindUp("src"), "MainForm.cs"));
        Check(form31.Contains("vals.GetValueOrDefault(\"GainPercent\", settings.GainPercent)"),
            "1.7.3.31: the volume in a microphone's profile is read back, so selecting it applies the saved volume");
        Check(form31.Contains("The virtual cable has not started after two minutes of trying") && !form31.Contains("LoadDevices();\n            RestartBridge(startup: true);"),
            "1.7.3.31: the cable retry says so when it gives up, and no longer re-reads the device list");

        string ha31 = File.ReadAllText(Path.Combine(FindUp("src"), "HotkeyActions.cs"));
        Check(ha31.Contains("the microphone chosen in SoundSetup, from any program") && !ha31.Contains("the default microphone, from any program"),
            "1.7.3.31: the hotkey list names the microphone the app really mutes");

        string ag31 = File.ReadAllText(Path.Combine(FindUp("tests-linux"), "apo_glue_test.c"));
        Check(ag31.Contains("1.7.3.31: the volume soft-clips in the filter the way the cable path does"),
            "1.7.3.31: the soft clip is measured through the APO loop, not just written down");
    }
}

// 1.7.3.41: the app's volume goes in the same place on the cable path as in the filter, and the S-boost detector hears
// the sound before it. Both are measured through the code the two paths really run, not asserted from the source text.
{
    const int rate = 48000;
    // Voice clean-up with only the gate on, so what the gate sees is the only thing that differs between the two orders.
    var gateOnly = new VoiceParams(VoicePreset.Custom, 0, 0, true, -50, 30, false, false);
    var noEq = EnhanceParams.Off;

    double TailRms(Func<int, float> sample)
    {
        double sum = 0; int n = 0;
        for (int i = 0; i < 60000; i++)
        {
            float y = sample(i);
            if (i >= 50000) { sum += (double)y * y; n++; }   // the gate's close is a 120 ms ramp, so measure well after it
        }
        return Math.Sqrt(sum / Math.Max(1, n));
    }

    // a -60 dBFS hiss (0.001), which is below the gate's -50 dBFS threshold
    Func<int, float> hiss = i => (i & 1) == 0 ? 0.001f : -0.001f;   // -60 dBFS either way

    var cable = new MicChain();
    cable.Configure(gateOnly, noEq, rate, 4f);
    double cableRms = TailRms(i => cable.ProcessCable(hiss(i), 4f));

    var old = new MicChain();
    old.Configure(gateOnly, noEq, rate, 4f);
    // the order 1.7.3.40 used on the cable: the volume inside the mono mix, before the clean-up
    double oldRms = TailRms(i => old.ProcessRest(old.ProcessVoice(MonoMixer.SoftClip(hiss(i) * 4f))));

    Check(cableRms < oldRms / 8.0,
        $"1.7.3.41: the cable applies the volume after the voice clean-up, as the filter does: a -60 dBFS hiss at 400 percent is gated (RMS {cableRms:E2}) where the old order lifted it above the gate (RMS {oldRms:E2})");

    var unity = new MicChain();
    unity.Configure(gateOnly, noEq, rate, 1f);
    var unity2 = new MicChain();
    unity2.Configure(gateOnly, noEq, rate, 1f);
    bool same = true;
    for (int i = 0; i < 4000; i++)
    {
        float a = unity.ProcessCable(0.01f, 1f);
        float b = unity2.Process(0.01f);
        if (Math.Abs(a - b) > 1e-6) { same = false; break; }
    }
    Check(same, "1.7.3.41: at 100 percent the cable path and the plain chain give the same sample, so only the order moved");

    // the S-boost detector must hear the sound as it arrives, not after the app's volume
    var sboost = new EnhanceParams(EqPreset.Natural, 0, 0, 0, 0, 0, 0, CompPreset.Off, -22, 3, 10, 150, 4,
                                   SBoostPreset.Custom, 12, 6000, -18, 35);
    double HissBoostAt(float volume)
    {
        var ch = new MicChain();
        ch.Configure(VoiceParams.Off, sboost, rate, volume);
        for (int i = 0; i < 24000; i++) ch.Process((i & 1) == 0 ? 0.0028f : -0.0028f);   // -50 dBFS
        return ch.SBoostNowDb;
    }
    double loudBoost;
    {
        var ch = new MicChain();
        ch.Configure(VoiceParams.Off, sboost, rate, 1f);
        double t = 0;
        for (int i = 0; i < 24000; i++) { t += 2 * Math.PI * 6000 * i / rate; ch.Process((float)(0.1 * Math.Sin(t))); }  // -20 dBFS tone
        loudBoost = ch.SBoostNowDb;
    }
    double atFour = HissBoostAt(4f), atOne = HissBoostAt(1f);
    Check(atFour < 0.5 && atOne < 0.5,
        $"1.7.3.41: a -50 dBFS hiss never switches the S-boost on, at 100 percent ({atOne:F2} dB) or at 400 percent ({atFour:F2} dB): the volume is divided out of the detector with the preamp");
    Check(loudBoost > 1.0,
        $"1.7.3.41: and the detector still works: a -20 dBFS 6 kHz tone at 100 percent switches it on ({loudBoost:F2} dB)");
}

// 1.7.3.41: the volume thread's wait is bounded, so a stuck volume thread cannot hang a key press for ever.
{
    bool timedOut = false;
    try { VolumeThread.WaitFor(new TaskCompletionSource<int>().Task, 50); }
    catch (TimeoutException) { timedOut = true; }
    Check(timedOut && VolumeThread.WaitFor(Task.FromResult(7), 2000) == 7,
        "1.7.3.41: the volume thread's wait gives up with a timeout instead of hanging a press for ever, and still returns a finished answer");
}

// 1.7.3.41 (MEDIUM 10): the app's picture of a slot came only from the host's report file, which is written when the
// plugin loads, so a slot that failed while it was running still read as loaded. The filter now publishes each slot's
// live state and the window prefers it.
{
    var loaded = Vst.ParseInfo("state=loaded\nname=LoudMax\nupdated=2026-12-15 10:00:00\n");
    string gaveUp = Vst.StateText(loaded, true, true, true, 3);
    string couldNot = Vst.StateText(loaded, true, true, true, 4);
    Check(gaveUp.Contains("stopped working while the microphone was running") && !gaveUp.Contains("is loaded in the VST host"),
        "1.7.3.41: a slot the filter says gave up is shown as stopped, even though the report file still says loaded");
    Check(couldNot.Contains("could not start") && !couldNot.Contains("is loaded in the VST host"),
        "1.7.3.41: a slot the filter says could not start is shown that way too");
    Check(Vst.StateText(loaded, true, true, true, 1).Contains("is loaded in the VST host") && Vst.StateText(loaded, true, true, true).Contains("is loaded in the VST host"),
        "1.7.3.41: a running slot, and one with no live state at all, still read as loaded");
    // 1.7.3.41: a plugin that hangs on its very first load never writes a report file, and that is the case the live
    // state has to cover, so it is not gated on the file.
    Check(Vst.StateText(null, true, true, true, 4).Contains("could not start") && !Vst.StateText(null, true, true, true, 4).Contains("No report"),
        "1.7.3.41: a slot the filter says could not start is shown that way even when no report file exists yet");
    Check(Vst.StateText(null, true, true, true, 0).Contains("No report"),
        "1.7.3.41: a slot with nothing to report and no live failure still says there is no report yet");
}

// 1.7.3.41: copies of plugin files no slot uses any more are removed on start, and a plugin a slot does use is never
// touched.
{
    string dir = Path.Combine(Path.GetTempPath(), "ss-copies-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    File.WriteAllText(Path.Combine(dir, "LoudMax64.dll"), "used");
    File.WriteAllText(Path.Combine(dir, "LoudMax63.dll"), "old version");
    File.WriteAllText(Path.Combine(dir, "SomethingElse.dll"), "never in a slot");
    int removed = Vst.CleanPluginCopies(dir, new[] { "LoudMax64.dll", "", "LoudMax64.dll", "" });
    bool kept = File.Exists(Path.Combine(dir, "LoudMax64.dll"));
    bool gone = !File.Exists(Path.Combine(dir, "LoudMax63.dll")) && !File.Exists(Path.Combine(dir, "SomethingElse.dll"));
    Check(removed == 2 && kept && gone,
        "1.7.3.41: the plugin copies no slot uses are removed on start, and the one a slot uses is kept");
    Check(Vst.CleanPluginCopies(Path.Combine(dir, "missing"), new[] { "LoudMax64.dll" }) == 0,
        "1.7.3.41: a missing plugin folder is not an error");
    // 1.7.3.41: when not one slot name could be read, that is not evidence that nothing is in use. Nothing is deleted.
    {
        string dir2 = Path.Combine(Path.GetTempPath(), "ss-copies-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir2);
        File.WriteAllText(Path.Combine(dir2, "LoudMax64.dll"), "his imported plugin");
        int r2 = Vst.CleanPluginCopies(dir2, new[] { "", "", "", "" });
        Check(r2 == 0 && File.Exists(Path.Combine(dir2, "LoudMax64.dll")),
            "1.7.3.41: with no slot name readable, the plugin folder is left exactly as it is");
        try { Directory.Delete(dir2, true); } catch { }
    }
    try { Directory.Delete(dir, true); } catch { }
}

// 1.7.3.42: the app pushes the settings again when the filter starts again. Windows creates the microphone filter anew
// whenever the endpoint restarts, which a volume or mute change in Windows is enough to cause, and the new instance can
// come up on the filter's defaults while the window still shows what he applied.
{
    Check(OwnApo.NeedsRepush(0, 5), "1.7.3.42: a filter that has started (start count 5) is pushed its settings once, including at app start");
    Check(OwnApo.NeedsRepush(5, 6), "1.7.3.42: a filter that started again (5 then 6, which is what a volume or mute change does) is pushed its settings again");
    Check(!OwnApo.NeedsRepush(6, 6), "1.7.3.42: nothing is written while the filter has not restarted");
    Check(!OwnApo.NeedsRepush(0, 0) && !OwnApo.NeedsRepush(7, 0), "1.7.3.42: a filter that has never run, or whose counter cannot be read, is not pushed to");
    string mfRepush = File.ReadAllText(Path.Combine(FindUp("src"), "MainForm.cs"));
    Check(mfRepush.Contains("WatchFilterRestarts()") && mfRepush.Contains("SyncOwnFilterToSettings();\n            ApplyHum();"),
        "1.7.3.42: the restart watcher re-pushes the settings and the hum, which is what puts them back on the microphone");
    Check(mfRepush.Contains("if (SavedMicMissing()) return;") && mfRepush.Contains("HealthNote(\"the filter started again"),
        "1.7.3.42: the watcher writes nothing for a microphone that is not connected yet, and says in the health log what it did");
}

// 1.7.3.43: the words the window shows have to match what the filter does. The review found the text promising another
// try for every failure, which is not what a slot that gave up for good does. These are behaviour checks on the real
// StateText, not source text.
{
    string t5 = Vst.StateText(null, true, true, true, 5);
    Check(t5.Contains("crashed three times"), "1.7.3.43: the give-up text says the host crashed, not that it closed, since a clean end is not counted");
    Check(t5.Contains("stopped for good") && t5.Contains("Untick this slot"),
        "1.7.3.43: a slot that gave up for good says so, and names the slot's tick box as the way back");
    Check(!t5.Contains("tries it again by itself"),
        "1.7.3.43: a slot that gave up for good does not promise another try by itself");
    string t3 = Vst.StateText(null, true, true, true, 3);
    Check(t3.Contains("tries it again by itself") && !t3.Contains("stopped for good"),
        "1.7.3.43: a slot that is only between tries still says a new try follows");
    string t4 = Vst.StateText(null, true, true, true, 4);
    Check(t4.Contains("could not start") && !t4.Contains("stopped for good"),
        "1.7.3.43: a slot that could not start is not described as a give-up");
    Check(Vst.StateText(null, true, false, true, 5).Contains("MicTuneVstHost.exe is missing"),
        "1.7.3.43: a missing host program is still the first thing said, whatever the slot state");
}

// 1.7.3.43: the diagnose follows the same states, reads every slot's bitness, and says when it cannot read a header
// instead of printing an empty machine value. Source text: a PowerShell script cannot be run from these tests.
{
    string diag = File.ReadAllText(Path.Combine(FindUp("publish"), "diagnose.ps1"));
    Check(diag.Contains("for ($sn = 1; $sn -le 4; $sn++)") && diag.Contains("'Slot ' + $sn + ' plugin bitness"),
        "1.7.3.43: the diagnose reads the plugin bitness of all four slots, not slot 1 alone");
    Check(!diag.Contains("machine 0x' + $machine") && diag.Contains("could not be read, so the filter assumes 64-bit"),
        "1.7.3.43: the diagnose says in words that a header could not be read, and never prints an empty machine value");
    Check(diag.Contains("5 a slot stopped for good") && diag.Contains("3 a slot stopped and a new try follows"),
        "1.7.3.43: the diagnose explains state 5 and no longer describes 3 as a give-up that always tries again");
    Check(diag.Contains("only by the filter for the active microphone and only while VST is on") && diag.Contains("0 with VST on means"),
        "1.7.3.43: the diagnose says what the heartbeat now is: the active microphone's, only while VST is on, counting from 1");
}

// 1.7.3.43: the filter's own copy of the retry rule is gone, so the rule the C test drives is the one that runs. This is
// a wiring guard, not evidence: the evidence is tests-linux/vst_slot_test.c, which drives apo/mm_vst_slot.h as a branch.
{
    string apo43 = File.ReadAllText(Path.Combine(FindUp("apo"), "MicTuneAPO.cpp"));
    Check(apo43.Contains("#include \"mm_vst_slot.h\"") && apo43.Contains("mmslot_on_stop(") && apo43.Contains("mmslot_may_open(") &&
          apo43.Contains("mmslot_clear(") && apo43.Contains("mmslot_healthy("),
        "1.7.3.43 (wiring guard): every slot retry and give-up decision comes from apo/mm_vst_slot.h, which vst_slot_test drives");
    Check(!apo43.Contains("v.retryAt = 0xFFFFFFFF") && !apo43.Contains("(LONG)(GetTickCount() - v.retryAt)"),
        "1.7.3.43 (wiring guard): the filter keeps no give-up marker and no retry comparison of its own");
    Check(apo43.Contains("if (!StopWorker(RelockStopMs, false)) {") && apo43.Contains("return APOERR_APO_LOCKED;"),
        "1.7.3.43: a re-lock whose old worker will not stop is refused, instead of reporting a stream that has no worker");
    /* 1.7.3.46: the handle check grew a branch that reaps a worker which closed itself after the warm window, so this
       compares against the first thread-handle test after the stuck block rather than one exact line. The ordering it
       guards is unchanged: a worker that did not stop is reported and no second one starts. */
    int stuckAt43 = apo43.IndexOf("if (m_workerStuck) {"), handleAt43 = apo43.IndexOf("if (m_thread", stuckAt43 < 0 ? 0 : stuckAt43);
    Check(stuckAt43 >= 0 && handleAt43 > stuckAt43,
        "1.7.3.43: the stuck flag is checked before the thread handle, so a worker that did not stop is reported and no second one starts");
    Check(apo43.Contains("InterlockedIncrement(&m_scratchSeq)") && apo43.Contains("mmstream_take((volatile long*)&m_scratchSeq") &&
          apo43.Contains("if (!sv.ok) {") && apo43.Contains("m_retired[m_retiredN++] = old") && !apo43.Contains("m_scratchOld"),
        "1.7.3.43 (source check, not evidence): the block takes the published state through apo/mm_scratch_pub.h, passes the sound through when it could not, and replaced buffers are retired, not freed under the sound thread");
    /* 1.7.3.46: the heartbeat sits inside a block now, because the warm state is published under the same gate. The
       rule this guards is unchanged: only the active microphone, only while VST is on. */
    Check(apo43.Contains("if (m_vstOn && !m_endpointOff) {") && apo43.Contains("LiveSet(L\"LiveVstWorkerTicks\", (DWORD)ticks);") && apo43.Contains("DWORD ticks = 1;") &&
          apo43.Contains("LiveSet(L\"LiveVstWorkerTicks\", 0);"),
        "1.7.3.43: only the active microphone's filter writes the heartbeat, only while VST is on, it counts from 1, and Initialize puts it back to 0");
    /* These are source-text checks and I am not counting them as evidence: what a Windows-only branch does cannot be run
       from here. The rules they wire are measured in tests-linux/vst_slot_test.c. */
    Check(apo43.Contains("GetExitCodeProcess(v.proc, &code)") && apo43.Contains("int ce = v.sh ? v.sh->cleanExit : -1;") &&
          apo43.Contains("bool hostEndedItself = ce == 1 || ce == -1;") && apo43.Contains("MMSTOP_REFUSED") &&
          apo43.Contains("(code == 0 && hostEndedItself) ? MMSTOP_IDLE : MMSTOP_EXIT") && apo43.Contains("v.sh->cleanExit = -1;"),
        "1.7.3.43 (wiring guard): exit code 0 with the host's own cleanExit flag is an idle end, and 0 without it is a plugin calling exit(0); vst_slot_test measures what MMSTOP_IDLE does");
    { string hostc = File.ReadAllText(Path.Combine(FindUp("apo"), "MicTuneVstHost.c"));
      string linkh = File.ReadAllText(Path.Combine(FindUp("apo"), "mm_vst_link.h"));
      Check(linkh.Contains("volatile int cleanExit;") && hostc.Contains("s->cleanExit = 1;"),
          "1.7.3.43 (wiring guard): the host sets the clean-exit flag as its last act, and the block has a field for it"); }
    Check(apo43.Contains("MMStreamView sv = mmstream_take(") && apo43.Contains("float* buf = sv.buf;") && apo43.Contains("UINT32 ch = sv.channels;") &&
          apo43.Contains("if (guard) memcpy(buf, b, n * sizeof(float));") && apo43.Contains("memcpy(b, buf, n * sizeof(float))"),
        "1.7.3.43 (source check, not evidence): a block uses only the pointer, size and channel count it took once, through apo/mm_scratch_pub.h");
    Check(apo43.Contains("if (m_stopEv) ResetEvent(m_stopEv);"),
        "1.7.3.43 (source check, not evidence): a refused re-lock withdraws the stop request, so the worker it refused to wait for keeps running");
    Check(apo43.Contains("StopWorker(RelockStopMs, false)") && apo43.Contains("RelockStopMs = 2000") && apo43.Contains("bool StopWorker(DWORD waitMs = StopWaitMs, bool markStuck = true)"),
        "1.7.3.43: a re-lock waits 2 s and refuses, and does not mark the object stuck, while destruction keeps its 20 s");
    Check(apo43.Contains("if (!v.counts.gaveUp) v.state = 0;"),
        "1.7.3.43: the still-closing step does not publish 0 over a slot that has given up");
    string vstcs = File.ReadAllText(Path.Combine(FindUp("src"), "Vst.cs"));
    Check(vstcs.Contains("static string SlotCrashPath(int slot) => slot == 0 ? CrashPath") && vstcs.Contains("string c = SlotCrashPath(slot);"),
        "1.7.3.43: Try again and Import clear slot 1's real crash marker (vst-crash.txt), not a file the host never writes");
    Check(apo43.Contains("mmhost_exe(is32 ? 1 : 0)") && apo43.Contains("mmhost_is32(machine)"),
        "1.7.3.43 (wiring guard): the filter picks the host with the rule host_pick_test checks");
}

// 1.7.3.43: the version has to be 1.7.3.43 in every place the build and the updater read it, or the asset names and the
// tag disagree and an update cannot be downloaded. Source text, but the five files are what the build reads.
{
    string root = FindUp("apo");
    string br = File.ReadAllText(Path.Combine(root, "..", "build-release.sh"));
    string nsi = File.ReadAllText(Path.Combine(root, "..", "installer", "MicTune.nsi"));
    string csproj = File.ReadAllText(Path.Combine(root, "..", "src", "MicTune.csproj"));
    string cpp = File.ReadAllText(Path.Combine(root, "MicTuneAPO.cpp"));
    string notes = Path.Combine(root, "..", "releases", "RELEASE-NOTES-1.7.3.59.md");
    Check(br.Contains("V=1.7.3.59") && nsi.Contains("!define VERSION \"1.7.3.59\"") && csproj.Contains("<Version>1.7.3.59</Version>") &&
          csproj.Contains("<AssemblyVersion>1.7.3.59</AssemblyVersion>") && csproj.Contains("<FileVersion>1.7.3.59</FileVersion>") &&
          cpp.Contains("#define MT_FILTER_VERSION MM_BUILD_VERSION_W") && File.Exists(notes) &&
          File.ReadAllText(Path.Combine(root, "mm_version.h")).Contains("\"1.7.3.59\"") &&
          File.ReadAllText(Path.Combine(root, "mm_version.h")).Contains("L\"1.7.3.59\"") &&
          File.ReadAllText(Path.Combine(root, "MicTuneVstHost.c")).Contains("MM_BUILD_VERSION") &&
          File.ReadAllText(Path.Combine(root, "..", "publish", "NOTICE.txt")).StartsWith("SoundSetup 1.7.3.59 - NOTICE") &&
          File.ReadAllText(Path.Combine(root, "..", "publish", "README.txt")).StartsWith("SoundSetup 1.7.3.59, by") &&
          File.ReadAllText(Path.Combine(root, "..", "docs", "SHORTCUT-KEYS.txt")).StartsWith("SoundSetup 1.7.3.59 - shortcut keys"),
        "1.7.3.59: the build script, the installer, the project and the filter all say 1.7.3.59, the release notes exist, and so do the three files the packages ship (NOTICE, README, shortcut keys)");
}

// 1.7.3.49: the RNNoise notice has to travel with the program, not only sit in the repository. The BSD 3-Clause binary
// clause is the one that bites, so the text, the Xiph.Org copyright line and the vendored licence file are checked in
// the two files both packages ship, in the About text the app shows, and next to the source. Source text, and the point
// is that it is present in the files that are shipped.
{
    string root = FindUp("apo");
    string lic = File.ReadAllText(Path.Combine(root, "..", "publish", "LICENSES.txt"));
    string not = File.ReadAllText(Path.Combine(root, "..", "NOTICE.txt"));
    string about = File.ReadAllText(Path.Combine(root, "..", "src", "AboutInfo.cs"));
    string copying = Path.Combine(root, "..", "plugin", "rnnoise", "COPYING");
    string vend = File.ReadAllText(Path.Combine(root, "..", "plugin", "rnnoise", "README-VENDORED.txt"));
    Check(File.Exists(copying) && File.ReadAllText(copying).Contains("Copyright (c) 2005-2017, Xiph.Org Foundation") &&
          lic.Contains("3. RNNoise 0.1.1") && lic.Contains("Copyright (c) 2005-2017 Xiph.Org Foundation") &&
          lic.Contains("Neither the name of the Xiph.Org Foundation nor the names of its contributors") &&
          lic.Contains("Redistributions in binary form must reproduce the above copyright notice") &&
          not.Contains("7. RNNoise (BSD 3-Clause)") && not.Contains("Xiph.Org Foundation") &&
          about.Contains("RNNoise 0.1.1") && about.Contains("BSD 3-Clause") &&
          vend.Contains("tag v0.1.1"),
        "1.7.3.49: the RNNoise BSD 3-Clause notice and the Xiph.Org copyright line are in LICENSES.txt (entry 3, with the full text), NOTICE.txt (entry 7), the About text, and plugin/rnnoise/COPYING next to the vendored source");
    string br = File.ReadAllText(Path.Combine(root, "..", "build-release.sh"));
    Check(br.Contains("publish/LICENSES.txt publish/NOTICE.txt") && br.Contains("README.txt LICENSES.txt NOTICE.txt COPYING.txt"),
        "1.7.3.49: LICENSES.txt and NOTICE.txt are in the folder both packages are built from, so the notice reaches the installer and the portable build");
}

// 1.7.3.49: the neural switch is one setting with one meaning on both sides. The app writes it, the filter reads it, and
// the filter takes the spectral reducer as zero while it is on (two suppressors in series eat the consonants).
{
    string root = FindUp("apo");
    string own = File.ReadAllText(Path.Combine(root, "..", "src", "OwnApo.cs"));
    string set = File.ReadAllText(Path.Combine(root, "..", "src", "Settings.cs"));
    string cpp = File.ReadAllText(Path.Combine(root, "MicTuneAPO.cpp"));
    string st = File.ReadAllText(Path.Combine(root, "mm_stages.h"));
    Check(own.Contains("\"NeuralNoise\"") && set.Contains("public bool VoiceNeural") && cpp.Contains("L\"NeuralNoise\"") &&
          cpp.Contains("p.noise_db = mm_stages_noise_db((int)s->neural, p.noise_db);") &&
          cpp.Contains("(ReadDwordFrom(key, L\"NeuralNoise\", 0) != 0 && !p.on)") &&
          st.Contains("if (neural && vp && vp->on) *neural = 0;") &&
          st.Contains("static double mm_stages_noise_db"),
        "1.7.3.51: the app writes NeuralNoise, the filter reads it, the stage runs only while the clean-up is Off (his rule), the dB is forced to 0 while it is on and that decision sits immediately before the copy the filter runs. Source text: the behaviour is proved by tests-linux/neural_apo_test.cpp");
}

// 1.7.3.43: the portable package has the 32-bit host too. It was copied into dist/SoundSetup but left out of the zip, so
// a portable install had no 32-bit host at all.
{
    string br = File.ReadAllText(Path.Combine(FindUp("apo"), "..", "build-release.sh"));
    Check(br.Contains("MicTuneVstHost.exe MicTuneVstHost32.exe MicTuneTestVst.dll"),
        "1.7.3.43: the portable zip lists MicTuneVstHost32.exe next to the 64-bit host");
    string readme = File.ReadAllText(Path.Combine(FindUp("publish"), "README.txt"));
    Check(readme.Contains("MicTuneVstHost32.exe") && readme.Contains("keep both"),
        "1.7.3.43: the README lists the 32-bit host in the portable files and says both are needed");
}

// 1.7.3.46: the deferred close. The behaviour itself is measured by tests-linux/warm_worker_test.cpp on the real filter
// (a stream that comes back inside the window reuses the worker, one that does not lets it close its hosts and exit) and
// the rule is a property test in chain_logic_test.c. These entries only keep the wiring from drifting away from them:
// the window the filter uses, the live value diagnose reads, and the build step that runs the test.
{
    string apo46 = File.ReadAllText(Path.Combine(FindUp("apo"), "MicTuneAPO.cpp"));
    string vst46 = File.ReadAllText(Path.Combine(FindUp("apo"), "mm_vst_link.h"));
    string diag46 = File.ReadAllText(Path.Combine(FindUp("publish"), "diagnose.ps1"));
    string br46 = File.ReadAllText(Path.Combine(FindUp("apo"), "..", "build-release.sh"));
    Check(vst46.Contains("#define MMVL_WARM_MS ") && vst46.Contains("mmvl_warm_expired") && apo46.Contains("mmvl_warm_expired(GetTickCount(), m_noStreamAt)"),
        "1.7.3.46: the warm window is one named constant and the worker asks the shared rule when it may close, not a private copy of the arithmetic");
    Check(apo46.Contains("InterlockedCompareExchange(&m_warmState, 2, 1)") && apo46.Contains("InterlockedExchange(&m_warmState, 0)"),
        "1.7.3.46: the worker and the stream setup agree on who owns the close, so a stream that starts as the window runs out is never left with a closing worker");
    Check(!apo46.Contains("STDMETHOD(UnlockForProcess)() override { StopWorker();"),
        "1.7.3.46: the stream teardown no longer waits for the worker to stop, which is the wait that was heard as a drop");
    Check(apo46.Contains("LiveSet(L\"LiveVstWarm\"") && diag46.Contains("LiveVstWarm"),
        "1.7.3.46: the filter publishes the warm state and diagnose prints it, so a warm host and a reloaded one can be told apart");
    Check(br46.Contains("tests-linux/warm_worker_test.cpp") && br46.Contains("tests-linux/warm_close_race_test.cpp") && br46.Contains("tests-linux/warm_refuse_test.cpp"),
        "1.7.3.46: the build runs all three warm tests, so none can be skipped by accident");
    Check(apo46.Contains("bool m_reapPending") && apo46.Contains("if (m_reapPending) {") && apo46.Contains("static const DWORD ReapWaitMs = 5000;"),
        "1.7.3.46: a worker that took the close and was not reaped stays pending until its done event is seen, and the wait for it is the 5 s close bound, not the 20 s teardown one");
    Check(apo46.Contains("bool StartWorker()") && apo46.Contains("if (!m_passthrough && !StartWorker())") && apo46.Contains("return APOERR_APO_LOCKED;"),
        "1.7.3.46: a lock is never reported as started when no worker could be provided, it is refused the way the re-lock path refuses");
    Check(apo46.Contains("a re-lock on the same format"),
        "1.7.3.46: a re-lock on the same format keeps the worker and its hosts instead of reloading every plugin");
    Check(apo46.Contains("if (m_vstOn && !m_endpointOff) {") && apo46.Contains("LiveSet(L\"LiveVstWarm\", m_warmState ? 1 : 0);"),
        "1.7.3.46: the warm state is published only by the active microphone with VST on, like the heartbeat, so two installed filters cannot overwrite each other");
}

// 1.7.3.47: the answer-time measurement. The bucket arithmetic is a property test in chain_logic_test.c; these entries
// only keep the wiring from drifting away from it: the filter counts each answered block, the worker publishes the
// per-slot figures, and diagnose prints them as a sentence.
{
    string apo47 = File.ReadAllText(Path.Combine(FindUp("apo"), "MicTuneAPO.cpp"));
    string dg47 = File.ReadAllText(Path.Combine(FindUp("publish"), "diagnose.ps1"));
    string st47 = File.ReadAllText(Path.Combine(FindUp("apo"), "mm_vst_stats.h"));
    string cl47 = File.ReadAllText(Path.Combine(FindUp("tests-linux"), "chain_logic_test.c"));
    Check(apo47.Contains("#include \"mm_vst_stats.h\"") && apo47.Contains("mmvs_add(&v.ans, us)") && apo47.Contains("LiveVstP50Slot%d") && apo47.Contains("LiveVstP99Slot%d"),
        "1.7.3.47: the filter counts every answered block into the per-slot histogram and publishes the percentiles");
    Check(cl47.Contains("#include \"../apo/mm_vst_stats.h\"") && cl47.Contains("1.7.3.47 property"),
        "1.7.3.47: the bucket arithmetic is driven as a property by the C test, not only asserted as text");
    Check(st47.Contains("APPROXIMATE") && st47.Contains("MMVS_BUCKETS 32") && dg47.Contains("LiveVstP50Slot1") && dg47.Contains("approximate"),
        "1.7.3.47: the figures are approximate by construction and diagnose says so");

    /* 1.7.3.47, item 2: the sentence that says how many blocks went through unprocessed. This is a real test of the
       wording and the arithmetic, not a source check: the same function builds the window's sentence and diagnose's. */
    string vst47 = File.ReadAllText(Path.Combine(FindUp("src"), "Vst.cs"));
    string vf47 = File.ReadAllText(Path.Combine(FindUp("src"), "VstForm.cs"));
    /* These assert the rendered text, exactly, because the words are the deliverable. */
    Check(Vst.BlockSentence(0, 0) == "No blocks have gone through the plugins yet.",
        "1.7.3.47: with nothing measured the sentence says so instead of printing 0 of 0");
    Check(Vst.BlockSentence(1254484, 27939) == "Of 1,254,484 blocks through the plugins, 27,939, 2.2 percent, went through unprocessed because a plugin did not answer in time, which can be heard as roughness in the sound.",
        "1.7.3.47: his own figures, 27939 of 1254484, render word for word as the reviewed sentence");
    Check(Vst.BlockSentence(1000000, 1000) == "Of 1,000,000 blocks through the plugins, 1,000, 0.1 percent, went through unprocessed because a plugin did not answer in time, which is normally not audible.",
        "1.7.3.47: a tenth of a percent renders as a plain fact, not as an error");
    Check(Vst.BlockSentence(1000000, 1) == "Of 1,000,000 blocks through the plugins, 1, less than 0.1 percent, went through unprocessed because a plugin did not answer in time, which is normally not audible.",
        "1.7.3.47: one miss in a million renders as less than 0.1 percent, not as 0.0");
    Check(Vst.BlockSentence(1000, 30) == "Of 1,000 blocks through the plugins, 30, 3.0 percent, went through unprocessed because a plugin did not answer in time, which can be heard as roughness in the sound.",
        "1.7.3.47: three percent renders as roughness at the same words as his own figures");
    Check(Vst.BlockSentence(1000, 120) == "Of 1,000 blocks through the plugins, 120, 12.0 percent, went through unprocessed because a plugin did not answer in time, which is a lot of the sound and means the plugin is too heavy for the block size this app runs.",
        "1.7.3.47: twelve percent says a lot of the sound, never most of it, which would be false at five percent");
    Check(Vst.BlockSentence(1000, 600) == "Of 1,000 blocks through the plugins, 600, 60.0 percent, went through unprocessed because a plugin did not answer in time, which is a lot of the sound and means the plugin is too heavy for the block size this app runs.",
        "1.7.3.47: a majority share says the plugin is too heavy for the block size this app runs, at the same words");
    Check(!Vst.BlockSentence(1000, 60).Contains("most of the sound") && !Vst.BlockSentence(1000, 600).Contains("most of the sound"),
        "1.7.3.47: the words most of the sound never appear, at five percent or at sixty");
    Check(Vst.BlockSentence(1000000, 0) == "None of the 1,000,000 blocks went through unprocessed.",
        "1.7.3.47: with no misses at all the sentence says none of them, instead of leading with a zero");
    Check(!Vst.BlockSentence(1000, 30).Contains(". ") && Vst.BlockSentence(1000, 120).EndsWith(".")
          && !Vst.BlockSentence(1000000, 1000).Contains(". ") && !Vst.BlockSentence(1254484, 27939).Contains(". "),
        "1.7.3.47: it is one sentence at every share, not two sentences joined");
    /* The DWORD past 2^31: the count arrives negative, and the sentence must still read as a count, not as none yet. */
    long bigBlocks = Vst.AsUint(unchecked((int)3000000000u));
    Check(bigBlocks == 3000000000L && Vst.BlockSentence(bigBlocks, 66000000L).StartsWith("Of 3,000,000,000 blocks through the plugins, 66,000,000, 2.2 percent,"),
        "1.7.3.47: a count past 2^31 is read as unsigned, so a running counter never reads as none yet");
    Check(vst47.Contains("blocks = AsUint(b)") && vst47.Contains("misses = AsUint(m)"),
        "1.7.3.47 (source check): the live reader decodes both published counts through AsUint");
    Check(vst47.Contains("public static string BlockSentence") && vf47.Contains("Vst.BlockSentence(blocksThrough, blocksUnprocessed)")
          && dg47.Contains("went through unprocessed because a plugin did not answer in time"),
        "1.7.3.47: the VST window and diagnose print the same sentence, and the window builds it from the one function");
    Check(vf47.Contains("lblBlocks.AccessibleName = \"Blocks through the plugins\"") && vf47.Contains("lblBlocks.Text = chain.Length == 0 ? \"\" : Vst.BlockSentence(")
          && !vf47.Contains("lblTotal.Text += \" \" + Vst.BlockSentence"),
        "1.7.3.47: the blocks sentence has its own line and its own name, so it is not read out as chain latency");
    Check(dg47.Contains("which is a lot of the sound") && dg47.Contains("None of the ") && dg47.Contains("function MissText")
          && dg47.Contains("InvariantCulture") && !dg47.Contains("most of the sound"),
        "1.7.3.47: diagnose carries the same wording, the same healthy case, the miss split, and the invariant culture");

    /* 1.7.3.47, item 1: the answer times as he reads them. The open top bucket is not a number. */
    Check(Vst.MsText(549) == "0.5 ms" && Vst.MsText(6034) == "6.0 ms" && Vst.MsText(12000) == "12.0 ms",
        "1.7.3.47: an answer time inside a real bucket renders as a number of milliseconds");
    Check(Vst.MsText(Vst.AnswerOverTop) == "20 ms or more" && Vst.MsText(4294967295L) == "20 ms or more",
        "1.7.3.47: the open top bucket renders as 20 ms or more, never as a number of milliseconds");
    Check(Vst.AnswerSentence(new long[] { 549, 0, 0, 0 }, new long[] { 6034, 0, 0, 0 }, new long[] { 0, 0, 0, 0 }, new long[] { 0, 0, 0, 0 }, new long[] { 0, 0, 0, 0 })
          == "Answer times, last ten seconds, approximate: slot 1: about 0.5 ms for half the blocks, 6.0 ms for 99 percent of them.",
        "1.7.3.47: the answer times render as one sentence per slot that has been measured");
    Check(Vst.AnswerSentence(new long[] { 549, 0, 0, 0 }, new long[] { Vst.AnswerOverTop, 0, 0, 0 }, new long[] { 0, 0, 0, 0 }, new long[] { 0, 0, 0, 0 }, new long[] { 0, 0, 0, 0 })
          .Contains("about 0.5 ms for half the blocks, 20 ms or more for 99 percent of them"),
        "1.7.3.47: a slot whose 99th percentile fell in the open bucket says 20 ms or more in the sentence");
    Check(Vst.AnswerSentence(new long[] { 0, 0, 0, 0 }, new long[] { 0, 0, 0, 0 }, new long[] { 0, 0, 0, 0 }, new long[] { 0, 0, 0, 0 }, new long[] { 0, 0, 0, 0 })
          == "Answer times: nothing measured yet. They are published every ten seconds while the chain is on and an app is using the microphone.",
        "1.7.3.47: with nothing measured the answer times say so and say when they arrive");
    /* 1.7.3.47: the misses are the window's own, split into the two things the chain tells apart. */
    Check(Vst.AnswerSentence(new long[] { 549, 0, 0, 0 }, new long[] { 6034, 0, 0, 0 }, new long[] { 27, 0, 0, 0 }, new long[] { 20, 0, 0, 0 }, new long[] { 7, 0, 0, 0 })
          == "Answer times, last ten seconds, approximate: slot 1: about 0.5 ms for half the blocks, 6.0 ms for 99 percent of them, 27 blocks missed, 20 overran the deadline and 7 were still working on the previous block.",
        "1.7.3.47: the misses in the window say how many overran the deadline and how many found the plugin still busy");
    Check(Vst.AnswerSentence(new long[] { 549, 0, 0, 0 }, new long[] { 6034, 0, 0, 0 }, new long[] { 9, 0, 0, 0 }, new long[] { 9, 0, 0, 0 }, new long[] { 0, 0, 0, 0 })
          .EndsWith(", 9 blocks missed, all of them overran the deadline."),
        "1.7.3.47: when every miss was a late answer the sentence says so, without a second number");
    Check(Vst.AnswerSentence(new long[] { 549, 0, 0, 0 }, new long[] { 6034, 0, 0, 0 }, new long[] { 9, 0, 0, 0 }, new long[] { 0, 0, 0, 0 }, new long[] { 9, 0, 0, 0 })
          .EndsWith(", 9 blocks missed, all of them because the plugin was still working on the previous block."),
        "1.7.3.47: when every miss was a busy host the sentence says that instead, which is the worse of the two");
    Check(Vst.AnswerSentence(new long[] { 549, 0, 0, 0 }, new long[] { 6034, 0, 0, 0 }, new long[] { 9, 0, 0, 0 }, new long[] { 2, 0, 0, 0 }, new long[] { 3, 0, 0, 0 })
          .EndsWith(", 9 blocks missed."),
        "1.7.3.47: a split that does not add up to the total is not printed, so the sentence cannot contradict itself");
    /* 1.7.3.47: the same rounding in both places. 1.25 ms used to print 1.2 in diagnose and 1.3 in the window. */
    Check(Vst.MsText(1250) == "1.3 ms" && Vst.MsText(1249) == "1.2 ms" && Vst.MsText(1350) == "1.4 ms",
        "1.7.3.47: a time on a half tenth of a millisecond rounds up in both places, not to even in one of them");
    Check(vf47.Contains("Vst.AnswerSentence(") && dg47.Contains("Answer times, last ten seconds, approximate:") && dg47.Contains("MsText"),
        "1.7.3.47: the window and diagnose print the answer times in the same words");
}

// 1.7.3.48: the wait budget he can set. The arithmetic is a property in chain_logic_test.c; these are the words he reads
// and the wiring between the box, the registry and the filter.
{
    string apo48 = File.ReadAllText(Path.Combine(FindUp("apo"), "MicTuneAPO.cpp"));
    string ch48 = File.ReadAllText(Path.Combine(FindUp("apo"), "mm_vst_chain.h"));
    string lk48 = File.ReadAllText(Path.Combine(FindUp("apo"), "mm_vst_link.h"));
    string vst48 = File.ReadAllText(Path.Combine(FindUp("src"), "Vst.cs"));
    string vf48 = File.ReadAllText(Path.Combine(FindUp("src"), "VstForm.cs"));
    string dg48 = File.ReadAllText(Path.Combine(FindUp("publish"), "diagnose.ps1"));
    Check(Vst.WaitSentence(Vst.WaitAuto, 3, 2, Vst.WaitAuto) == "Wait budget: automatic, 3.0 ms now. Two plugins share it, 1.5 ms each; the last can have up to 3.0 ms.",
        "1.7.3.48: automatic in force says it is today's rule, and the split is one short clause");
    Check(Vst.WaitSentence(5, 5, 2, 5) == "Wait budget: 5 ms, in use. Two plugins share it, 2.5 ms each; the last can have up to 5.0 ms.",
        "1.7.3.48: a value in force says so and the split follows the budget he set");
    Check(Vst.WaitSentence(5, 3, 2, 5) == "Wait budget: 5 ms set, using 3.0 ms: half a block, with a 1 ms minimum. Two plugins share it, 1.5 ms each; the last can have up to 3.0 ms.",
        "1.7.3.48: a value cut down by the half-a-block rule says why, in the same breath as the split");
    Check(Vst.WaitSentence(5, 3, 2, 3) == "Wait budget: 5 ms. Not picked up yet; still using 3.0 ms.",
        "1.7.3.48: a change the filter has not read yet says that, and leaves the split out because it would describe the old value");
    Check(Vst.WaitSentence(Vst.WaitAuto, 5, 2, 5) == "Wait budget: automatic. Not picked up yet; still using 5.0 ms.",
        "1.7.3.48: going back to automatic while five is still in force says it has not been picked up yet, never that automatic is now 5 ms");
    Check(Vst.WaitSentence(5, 5, 1, 5) == "Wait budget: 5 ms, in use. One plugin gets the whole 5.0 ms.",
        "1.7.3.48: one plugin gets the whole wait");
    Check(Vst.WaitSentence(Vst.WaitAuto, 3, 4, Vst.WaitAuto) == "Wait budget: automatic, 3.0 ms now. Four plugins share it, 0.7 ms each; the last can have up to 3.0 ms.",
        "1.7.3.48: four plugins each get their own share, instead of one ladder of times attributed to the first slot");
    Check(Vst.WaitSentence(Vst.WaitAuto, 0, 0, Vst.WaitAuto) == "Wait budget: automatic. No plugin is running.",
        "1.7.3.48: with nothing running it says so, instead of naming a split for slots that are not there");
    Check(Vst.WaitSentence(4, 0, 0, 4) == "Wait budget: 4 ms, set by you. No plugin is running.",
        "1.7.3.48: and a value he set is still named when nothing is running");
    Check(Vst.WaitSentence(Vst.WaitAuto, 0, 0, -1) == "Wait budget: automatic, a third of a block up to 3 ms. The filter has not reported the value it is using yet.",
        "1.7.3.48: before the filter has reported anything the sentence says so and never invents a number");
    Check(Vst.WaitSentence(3, 3, 0, 3) == "Wait budget: 3 ms, set by you. No plugin is running.",
        "1.7.3.48: with no chain running there is no split to state, so none is stated");
    /* Every spoken form stays near the length of the agreed wording: the longest of them is the limited form at 31 words,
       and nothing may creep past 34 while this is read out over a live microphone. */
    foreach (int[] c in new[] { new[] { 0, 3, 2, 0 }, new[] { 5, 5, 2, 5 }, new[] { 5, 3, 2, 5 }, new[] { 0, 3, 4, 0 } })
        Check(Vst.WaitSentence(c[0], c[1], c[2], c[3]).Split(' ').Length <= 34,
            "1.7.3.48: every spoken form stays near the agreed length, so nothing creeps back into a paragraph");
    /* The app's clamp must be the filter's clamp, or the window and the filter disagree about what he set. */
    Check(Vst.WaitFromRaw(6) == 5 && Vst.WaitFromRaw(unchecked((int)0x80000000u)) == 5 && Vst.WaitFromRaw(unchecked((int)0xFFFFFFFEu)) == 5,
        "1.7.3.48: the window clamps a registry value above five to five, including one that reads as a negative number, exactly as the filter does");
    Check(Vst.WaitFromRaw(0) == Vst.WaitAuto && Vst.WaitFromRaw(-1) == Vst.WaitAuto && Vst.WaitFromRaw(4) == 4,
        "1.7.3.48: a zero and the absent sentinel are automatic, and a value inside the range is used as it is");

    /* The wiring: the clamp is in the filter, the value in use is published, and both places print the same words. */
    Check(ch48.Contains("static int mmchain_wait_ms(unsigned raw)") && apo48.Contains("s->waitMs = (DWORD)mmchain_wait_ms(ReadApoDword(L\"VstWaitMs\", 0xFFFFFFFFu))"),
        "1.7.3.48: the filter clamps the value it reads out of the registry, not the app alone");
    Check(lk48.Contains("static int mmvl_budget_ms_set(") && apo48.Contains("int waitMs = mmvl_budget_ms_set(frames,"),
        "1.7.3.48: the block loop takes its budget from the clamped setting, never above half a block");
    Check(apo48.Contains("LiveSet(L\"LiveVstWaitMsEff\", m_waitEff)") && apo48.Contains("LiveSet(L\"LiveVstRunning\", m_running)") && apo48.Contains("m_waitEff = (DWORD)waitMs;"),
        "1.7.3.48: the budget really in use and the number of slots it was shared between are published, so the window names the split for the setting he has");
    Check(apo48.Contains("LiveSet(L\"LiveVstWaitMsSet\", m_waitMs)") && vst48.Contains("public static int WaitSettingInUse()")
          && vf48.Contains("Vst.WaitSettingInUse()") && dg48.Contains("$wsetlive"),
        "1.7.3.48: the filter also publishes the setting it read, so he can confirm his change took effect and the window can tell that apart from the half-a-block cut");
    Check(vst48.Contains("VstWaitMs") && vst48.Contains("public static int WaitMsInUse()") && vst48.Contains("public static int RunningSlots()"),
        "1.7.3.48: the window reads the setting it wrote and the value the filter is really using");
    Check(vf48.Contains("cmbWait.AccessibleName = \"Wait budget\"") && vf48.Contains("Vst.SetWaitSetting(want)") && vf48.Contains("lblWait.Text = chain.Length == 0 ? \"\" : Vst.WaitSentence("),
        "1.7.3.48: the wait budget has its own named control, writes the setting at once, and shows the sentence beside the figures it moves");
    Check(vf48.Contains("? \" millisecond.\" : \" milliseconds.\"") && vf48.Contains("pendingWaitSay = true")
          && vf48.Contains("bool settled = waitInUseSet == waitSet;") && vf48.Contains("if (settled) { Say(lblWait.Text); pendingWaitSay = false; }")
          && vf48.IndexOf("pendingWaitAt > 15000) pendingWaitSay = false;") < vf48.IndexOf("if (pendingWaitSay && chain.Length > 0)"),
        "1.7.3.48: the change speaks only the short confirmation, and the sentence is spoken once from the poll when the filter's own reading matches, so he never hears the not-picked-up form as the last word");
    Check(dg48.Contains("function WaitSentence") && dg48.Contains("Say (WaitSentence $wset"),
        "1.7.3.48: diagnose prints the same sentence from the same numbers");
    Check(Vst.WaitAuto == 0 && Vst.WaitMinMs == 1 && Vst.WaitMaxMs == 5,
        "1.7.3.48: automatic is zero and the range he can set is 1 to 5 ms, the same numbers the filter clamps to");
}

Console.WriteLine(fail == 0 ? "ALL PASSED" : fail + " FAILED");
return fail;
