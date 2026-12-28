using System.Diagnostics;
using System.Globalization;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace SoundSetup;

/// <summary>
/// Everything about the Equalizer APO method.
/// One-time setup (needs administrator): writes MicTune.txt next to Equalizer APO's config.txt, adds
/// "Include: MicTune.txt" to config.txt, and creates a registry key that normal users may change.
/// After that, turning mono on or off, changing the mode or the gain only writes registry values.
/// Equalizer APO watches those values (readRegDWORD) and reloads by itself, so no administrator prompt
/// and no restart is needed for everyday use.
/// </summary>
public static class ApoSetup
{
    public const string RegPath = @"SOFTWARE\JCFriesStudio\MicTune";
    /// <summary>Equalizer and compressor values (1.1.1). Equalizer APO does not watch this key, so a change never makes it reload;
    /// the SoundSetup plugin picks the change up by itself and fades to it.</summary>
    public const string SoundPath = RegPath + @"\Sound";
    /// <summary>Written by the plugin about once a second: what it is really doing. Read for Status.</summary>
    public const string LivePath = RegPath + @"\Live";
    public const string IncludeFile = "MicTune.txt";
    public const string IncludeLine = "Include: MicTune.txt";

    static RegistryKey Hklm => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

    public static string? ConfigFolder()
    {
        try
        {
            using var k = Hklm.OpenSubKey(@"SOFTWARE\EqualizerAPO");
            if (k?.GetValue("ConfigPath") is string p && Directory.Exists(p)) return p;
        }
        catch { }
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var guess = Path.Combine(pf, "EqualizerAPO", "config");
        return Directory.Exists(guess) ? guess : null;
    }

    public static bool EqualizerApoInstalled => ConfigFolder() != null;

    /// <summary>The endpoint GUID Equalizer APO uses, taken from a Windows device id like "{0.0.1.00000000}.{guid}".</summary>
    public static string EndpointGuid(string deviceId)
    {
        int i = deviceId.LastIndexOf("}.{", StringComparison.Ordinal);
        string g = i >= 0 ? deviceId[(i + 2)..] : deviceId;
        return g.Trim('{', '}').ToLowerInvariant();
    }

    /// <summary>Which microphone the setup was done for (endpoint GUID), or null when setup was never done.</summary>
    public static string? SetupGuid()
    {
        try
        {
            using var k = Hklm.OpenSubKey(RegPath);
            var g = k?.GetValue("DeviceGuid") as string;
            var folder = ConfigFolder();
            if (g == null || folder == null) return null;
            if (!File.Exists(Path.Combine(folder, IncludeFile))) return null;
            if (!File.ReadAllText(Path.Combine(folder, "config.txt")).Contains(IncludeLine, StringComparison.OrdinalIgnoreCase)) return null;
            return g;
        }
        catch { return null; }
    }

    /// <summary>Writes Enabled, Mode, GainPercent and the Best quality values. Works without administrator after setup. Returns false when not allowed.</summary>
    public static bool WriteState(bool enabled, MonoMode mode, int gainPercent, BestParams best, EnhanceParams? enhance = null)
    {
        try
        {
            using var k = Hklm.OpenSubKey(RegPath, writable: true);
            if (k == null) return false;
            // A MicTune.txt from 1.0.0 or 1.0.1 has no Best quality branch and would let stereo through.
            // Until the setup button is pressed once more, Best quality runs as Mix both there.
            if (mode == MonoMode.BestQuality && ConfigVersion() < 2) mode = MonoMode.MixBoth;
            WriteValues(k, enabled, mode, gainPercent, best);
            WriteEnhance(k, enhance ?? EnhanceParams.Off);
            return true;
        }
        catch { return false; }
    }

    // Registry DWORDs cannot be negative, so weights are stored in thousandths plus this offset.
    public const int WeightOffset = 100000;
    public static int EncodeWeight(double w) => WeightOffset + (int)Math.Round(w * 1000);
    public static double DecodeWeight(int v) => (v - WeightOffset) / 1000.0;

    static void WriteValues(RegistryKey k, bool enabled, MonoMode mode, int gainPercent, BestParams best)
    {
        // Best values first, so Equalizer APO never reloads with a new mode and old values.
        k.SetValue("BestLeft", EncodeWeight(best.WeightLeft), RegistryValueKind.DWord);
        k.SetValue("BestRight", EncodeWeight(best.WeightRight), RegistryValueKind.DWord);
        k.SetValue("DelayLeftUs", Math.Clamp(best.DelayLeftUs, 0, 5000), RegistryValueKind.DWord);
        k.SetValue("DelayRightUs", Math.Clamp(best.DelayRightUs, 0, 5000), RegistryValueKind.DWord);
        k.SetValue("Mode", (int)mode, RegistryValueKind.DWord);
        k.SetValue("GainPercent", gainPercent, RegistryValueKind.DWord);
        k.SetValue("Enabled", enabled ? 1 : 0, RegistryValueKind.DWord);
    }

    /// <summary>Only Enabled, for the Test, which needs the untouched stereo for a moment.</summary>
    // Tenths of a dB (or ms, or ratio) plus this offset, so negative values fit in a DWORD. The plugin decodes the same way.
    public const int TenthsOffset = 100000;
    public static int EncodeTenths(double v) => TenthsOffset + (int)Math.Round(v * 10);
    public static double DecodeTenths(int v) => (v - TenthsOffset) / 10.0;

    /// <summary>The equalizer and compressor values that MicTune.txt and MicTuneDynamics.dll read.</summary>
    public static IReadOnlyList<(string name, int value)> EnhanceValues(EnhanceParams e)
    {
        e = e.Clamped();
        return new List<(string, int)>
        {
            ("EqOn", e.EqOn ? 1 : 0),
            ("EqLowCut", e.LowCutHz),
            ("EqBass", EncodeTenths(e.BassDb)),
            ("EqLowMid", EncodeTenths(e.LowMidDb)),
            ("EqPresence", EncodeTenths(e.PresenceDb)),
            ("EqTreble", EncodeTenths(e.TrebleDb)),
            ("EqPreamp", EncodeTenths(e.PreampDb)),
            ("CompOn", e.CompOn ? 1 : 0),
            ("CompThreshold", EncodeTenths(e.ThresholdDb)),
            ("CompRatio", EncodeTenths(e.Ratio)),
            ("CompAttack", EncodeTenths(e.AttackMs)),
            ("CompRelease", EncodeTenths(e.ReleaseMs)),
            ("CompMakeup", EncodeTenths(e.MakeupDb)),
            ("OutputGain", EncodeTenths(0)),
            // 1.2.3: the s-boost. Switch and tenths like the rest; the band (Hz) and release (ms) are plain numbers, as the plugin reads them.
            ("SBoostOn", e.SBoostOn ? 1 : 0),
            ("SBoost", EncodeTenths(e.SBoostDb)),
            ("SBoostFreq", e.SBoostFreqHz),
            ("SBoostSens", EncodeTenths(e.SBoostSensDb)),
            ("SBoostRelease", (int)Math.Round(e.SBoostReleaseMs)),
            // 1.7.3.29: the filter's stage mask, written every time. It used to be read and never written, so a value left
            // by an older build could switch a stage off while every row in the window said on.
            ("Stages", 7),
        };
    }

    static void WriteEnhance(RegistryKey main, EnhanceParams e)
    {
        // 1.1.1: into the Sound key, which Equalizer APO does not watch (no reload, no click). A setup from 1.1.0 has no
        // Sound key yet: then the main key, as before, until the setup is refreshed (the installer does that).
        RegistryKey? sound = null;
        try { sound = Hklm.OpenSubKey(SoundPath, writable: true); } catch { sound = null; }
        try
        {
            var k = sound ?? main;
            foreach (var (name, value) in EnhanceValues(e))
            {
                if (k.GetValue(name) is int old && old == value) continue;
                k.SetValue(name, value, RegistryValueKind.DWord);
            }
        }
        finally { sound?.Dispose(); }
    }

    /// <summary>True when the Sound key exists and this user may change it.</summary>
    public static bool SoundKeyWritable()
    {
        try { using var k = Hklm.OpenSubKey(SoundPath, writable: true); return k != null; }
        catch { return false; }
    }

    /// <summary>Only the equalizer and compressor values. Works without administrator after setup.</summary>
    public static bool WriteEnhanceOnly(EnhanceParams e)
    {
        try
        {
            using var k = Hklm.OpenSubKey(RegPath, writable: true);
            if (k == null) return false;
            WriteEnhance(k, e);
            return true;
        }
        catch { return false; }
    }

    /// <summary>What the plugin inside Equalizer APO reported last. Null when it never wrote anything.</summary>
    public sealed record LiveState(DateTime HeartbeatUtc, int Version, int Source, int Rate, int Channels, EnhanceParams Applied,
        double ReductionDb, double LimiterDb, double PeakDb, double SBoostNowDb = 0)
    {
        public bool Recent => DateTime.UtcNow - HeartbeatUtc < TimeSpan.FromSeconds(4) && DateTime.UtcNow >= HeartbeatUtc - TimeSpan.FromSeconds(60);
    }

    public static LiveState? ReadLive()
    {
        try
        {
            using var k = Hklm.OpenSubKey(LivePath);
            if (k?.GetValue("Heartbeat") is not long hb) return null;
            int I(string n, int d = 0) => k.GetValue(n) is int v ? v : d;
            double T(string n) => DecodeTenths(I(n, TenthsOffset));
            var applied = new EnhanceParams(I("EqOn") == 1 ? EqPreset.Custom : EqPreset.Natural, I("EqLowCut"), T("EqBass"), T("EqLowMid"),
                T("EqPresence"), T("EqTreble"), T("EqPreamp"), I("CompOn") == 1 ? CompPreset.Custom : CompPreset.Off,
                T("CompThreshold"), T("CompRatio"), T("CompAttack"), T("CompRelease"), T("CompMakeup"),
                I("SBoostOn") == 1 ? SBoostPreset.Custom : SBoostPreset.Off, T("SBoost"));
            return new LiveState(DateTime.FromFileTimeUtc(hb), I("Version"), I("Source"), I("Rate"), I("Channels"), applied,
                T("ReductionTenths"), T("LimiterTenths"), T("PeakTenths"), T("SBoostNow"));
        }
        catch { return null; }
    }

    /// <summary>Elevated: the Sound key (users may change it, the audio service reads it) and the Live key (the audio service writes it).</summary>
    static void EnsureSubKeys()
    {
        var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        var localService = new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null);
        using (var k = Hklm.CreateSubKey(SoundPath, writable: true))
        {
            var sec = k.GetAccessControl();
            sec.AddAccessRule(new RegistryAccessRule(users, RegistryRights.SetValue | RegistryRights.QueryValues | RegistryRights.ReadKey,
                InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
            sec.AddAccessRule(new RegistryAccessRule(localService, RegistryRights.ReadKey, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
            k.SetAccessControl(sec);
            // Carry over the values a 1.1.0 setup kept in the main key.
            using var main = Hklm.OpenSubKey(RegPath);
            if (main != null && k.GetValue("EqOn") == null)
                foreach (var n in new[] { "EqOn", "EqLowCut", "EqBass", "EqLowMid", "EqPresence", "EqTreble", "EqPreamp", "CompOn",
                                          "CompThreshold", "CompRatio", "CompAttack", "CompRelease", "CompMakeup", "OutputGain",
                                          "SBoostOn", "SBoost", "SBoostFreq", "SBoostSens", "SBoostRelease" })
                    if (main.GetValue(n) is int v) k.SetValue(n, v, RegistryValueKind.DWord);
        }
        using (var k = Hklm.CreateSubKey(LivePath, writable: true))
        {
            var sec = k.GetAccessControl();
            sec.AddAccessRule(new RegistryAccessRule(localService, RegistryRights.SetValue | RegistryRights.QueryValues | RegistryRights.ReadKey,
                InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
            sec.AddAccessRule(new RegistryAccessRule(users, RegistryRights.ReadKey, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
            k.SetAccessControl(sec);
        }
    }

    public static bool WriteEnabledOnly(bool enabled)
    {
        try
        {
            using var k = Hklm.OpenSubKey(RegPath, writable: true);
            if (k == null) return false;
            k.SetValue("Enabled", enabled ? 1 : 0, RegistryValueKind.DWord);
            return true;
        }
        catch { return false; }
    }

    public static bool? ReadEnabled()
    {
        try
        {
            using var k = Hklm.OpenSubKey(RegPath);
            return k?.GetValue("Enabled") is int v ? v == 1 : null;
        }
        catch { return null; }
    }

    /// <summary>True when MicTune.txt was written by this version (Best quality, equalizer, compressor). Older files need the setup once more.</summary>
    public static bool ConfigIsCurrent() => ConfigVersion() >= CurrentConfigVersion;

    /// <summary>0 = none or not clean, 1 = 1.0.0/1.0.1 (no Best quality), 2 = 1.0.2 (no equalizer), 3 = 1.1.0, 4 = 1.1.1 (equalizer in the plugin).</summary>
    public static int ConfigVersion()
    {
        try
        {
            var folder = ConfigFolder();
            if (folder == null) return 0;
            string inc = Path.Combine(folder, IncludeFile);
            if (!File.Exists(inc)) return 0;
            if (!MainConfigIsClean(File.ReadAllText(Path.Combine(folder, "config.txt")))) return 0;
            return ConfigVersionOf(File.ReadAllText(inc));
        }
        catch { return 0; }
    }

    public static int ConfigVersionOf(string includeText)
    {
        var m = System.Text.RegularExpressions.Regex.Match(includeText, @"# (?:MicTune|SoundSetup|Mono Mic) config version (\d+)");
        return m.Success ? int.Parse(m.Groups[1].Value) : 1;
    }

    /// <summary>True when the compressor plugin is in place for Equalizer APO.</summary>
    public static bool PluginInstalled()
    {
        try
        {
            var folder = ConfigFolder();
            if (folder == null) return false;
            var inc = Path.Combine(folder, IncludeFile);
            if (!File.Exists(inc)) return false;
            var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(inc), "VSTPlugin: Library \"([^\"]+)\"");
            return m.Success && File.Exists(m.Groups[1].Value);
        }
        catch { return false; }
    }

    public const int CurrentConfigVersion = 4;

    // Mono Mic, the old name (1.0.0 to 1.1.1). MicTune 1.2.0 moves its Equalizer APO setup over to the MicTune names.
    public const string LegacyRegPath = @"SOFTWARE\JCFriesStudio\MonoMic";
    public const string LegacyIncludeFile = "MonoMic.txt";
    public const string LegacyIncludeLine = "Include: MonoMic.txt";
    public const string LegacyBlockStart = "# Mono Mic start (keep these lines first)";
    public const string LegacyBlockEnd = "# Mono Mic end";
    public const string LegacyPluginFolder = "MonoMic";
    public const string ConfigVersionTag = "# MicTune config version 4";
    public const string PluginFileName = "MicTuneDynamics.dll";
    public const string PluginInstalledName = "MicTuneDynamics-1.2.2.dll";
    public const string BlockStart = "# MicTune start (keep these lines first)";
    public const string BlockEnd = "# MicTune end";

    /// <summary>
    /// config.txt is clean when the SoundSetup block is first, so the other lines (Equalizer APO's own example
    /// Preamp -6 dB and EQ, or the user's own playback EQ) never touch the microphone.
    /// </summary>
    public static bool MainConfigIsClean(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        return lines.Count >= 5 && lines[0] == BlockStart && lines[1].Equals(IncludeLine, StringComparison.OrdinalIgnoreCase)
            // A Mono Mic (old name) line left anywhere would process the microphone twice.
            && !lines.Any(l => l.Equals(LegacyIncludeLine, StringComparison.OrdinalIgnoreCase) || l == LegacyBlockStart);
    }

    /// <summary>
    /// Rewrites config.txt: the SoundSetup block goes first, then "Stage: pre-mix", so everything after it works only on playback, the same stage Equalizer APO uses for speakers by default,
    /// and not on any microphone. Older SoundSetup lines are removed. Everything else stays.
    /// </summary>
    public static string PatchMainConfig(string text)
    {
        var rest = StripSoundSetup(text);
        var sb = new StringBuilder();
        sb.AppendLine(BlockStart);
        sb.AppendLine(IncludeLine);
        sb.AppendLine("# Lines below this block are for speakers only, so they never change the microphone.");
        sb.AppendLine("Stage: pre-mix");
        sb.AppendLine(BlockEnd);
        sb.Append(rest);
        if (rest.Length > 0 && !rest.EndsWith('\n')) sb.AppendLine();
        return sb.ToString();
    }

    /// <summary>config.txt without any line SoundSetup added, or Mono Mic (its old name) added in 1.0.0 to 1.1.1.</summary>
    public static string StripSoundSetup(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        var outLines = new List<string>();
        bool inBlock = false;
        foreach (var raw in lines)
        {
            var l = raw.Trim();
            if (l == BlockStart || l == LegacyBlockStart) { inBlock = true; continue; }
            if (inBlock) { if (l == BlockEnd || l == LegacyBlockEnd) inBlock = false; continue; }
            if (l.Equals(IncludeLine, StringComparison.OrdinalIgnoreCase) || l.Equals(LegacyIncludeLine, StringComparison.OrdinalIgnoreCase)) continue;
            outLines.Add(raw);
        }
        while (outLines.Count > 0 && outLines[^1].Trim().Length == 0) outLines.RemoveAt(outLines.Count - 1);
        return outLines.Count == 0 ? "" : string.Join(Environment.NewLine, outLines) + Environment.NewLine;
    }

    /// <summary>The text of MicTune.txt for one microphone.</summary>
    public static string BuildConfig(string guid, string? pluginPath = null)
    {
        string key = (@"HKEY_LOCAL_MACHINE\" + RegPath).Replace(@"\", @"\\");
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("# MicTune by JC Fries Studio. Written by MicTune.exe, please do not edit by hand.");
        sb.AppendLine(ConfigVersionTag);
        sb.AppendLine("# Turns one stereo microphone into mono. On/off, mode, gain and the Best quality values come from the registry,");
        sb.AppendLine("# so Equalizer APO reloads by itself when SoundSetup changes them. After the mono step comes SoundSetup's own plugin");
        sb.AppendLine("# (MicTuneDynamics.dll, by JC Fries Studio) with the equalizer, compressor and safety limiter. Equalizer APO's example EQ is not used.");
        sb.AppendLine("Stage: capture");
        sb.AppendLine($"Eval: mmThis = sizeof(regexSearch(\"{guid}\", tolower(deviceGuid))) > 0");
        sb.AppendLine("If: mmThis and inputChannelCount >= 2");
        sb.AppendLine($"  Eval: mmKey = \"{key}\"");
        sb.AppendLine("  Eval: mmOn = readRegDWORD(mmKey, \"Enabled\"); mmMode = readRegDWORD(mmKey, \"Mode\"); mmGain = readRegDWORD(mmKey, \"GainPercent\") / 100.0");
        sb.AppendLine("  If: mmOn == 1");
        bool first = true;
        foreach (MonoMode m in Enum.GetValues<MonoMode>())
        {
            sb.AppendLine(first ? $"    If: mmMode == {(int)m}" : $"    ElseIf: mmMode == {(int)m}");
            first = false;
            if (m == MonoMode.BestQuality)
            {
                // Line the two sides up in time, then add them with the weights the Test found.
                sb.AppendLine($"      Eval: mmWL = (readRegDWORD(mmKey, \"BestLeft\") - {WeightOffset}) / 1000.0 * mmGain; mmWR = (readRegDWORD(mmKey, \"BestRight\") - {WeightOffset}) / 1000.0 * mmGain");
                sb.AppendLine("      Eval: mmDL = readRegDWORD(mmKey, \"DelayLeftUs\") / 1000.0; mmDR = readRegDWORD(mmKey, \"DelayRightUs\") / 1000.0");
                sb.AppendLine("      Channel: 1");
                sb.AppendLine("      Delay: `mmDL` ms");
                sb.AppendLine("      Channel: 2");
                sb.AppendLine("      Delay: `mmDR` ms");
                sb.AppendLine("      Channel: all");
                sb.AppendLine("      Copy: 1=`mmWL`*1+`mmWR`*2 2=`mmWL`*1+`mmWR`*2");
                continue;
            }
            var (l, r) = MonoMixer.Factors(m);
            string expr = Term(l, "1") + (Term(l, "1").Length > 0 && Term(r, "2").Length > 0 ? "+" : "") + Term(r, "2");
            sb.AppendLine($"      Copy: 1={expr} 2={expr}");
        }
        sb.AppendLine("    EndIf:");
        // Equalizer, compressor and safety limiter, on the mono sound only: all inside SoundSetup's own plugin since 1.1.1.
        // It reads its settings from the Sound key, which this file does not read, so Equalizer APO never reloads for them.
        if (pluginPath != null)
        {
            sb.AppendLine("    # Equalizer, compressor and safety limiter (never louder than -1 dB), by JC Fries Studio. Settings: the Sound registry key.");
            sb.AppendLine($"    VSTPlugin: Library \"{pluginPath}\"");
        }
        else
        {
            sb.AppendLine("    # The SoundSetup sound plugin was not found when this file was written, so the equalizer and compressor do not run here.");
        }
        sb.AppendLine("  EndIf:");
        sb.AppendLine("EndIf:");
        sb.AppendLine("Stage: pre-mix");
        return sb.ToString();

        string Term(double f, string ch) =>
            f == 0 ? "" : $"`{f.ToString("0.0###", inv)}*mmGain`*{ch}";
    }

    // ---------- Administrator part (runs in a second, elevated copy of SoundSetup.exe) ----------

    /// <summary>1.7.3.59: what the elevated helper said and what it answered with. The app needs the code as well as the
    /// text: code 3 means the filter WAS installed or removed and the audio service did not start, and calling that
    /// "Not installed" tells him the opposite of what happened (review item N1).</summary>
    public readonly record struct ElevatedResult(int Code, string? Error)
    {
        public bool Ok => Code == 0;
    }

    /// <summary>Starts an elevated copy of this exe with the given arguments and waits. Returns an error text or null.</summary>
    public static string? RunElevated(string args) => RunElevatedCode(args).Error;

    /// <summary>1.7.3.59: the same call, with the helper's exit code, so a caller can tell "worked" from "worked, but the
    /// audio service did not come back" from "did not work".</summary>
    public static ElevatedResult RunElevatedCode(string args)
    {
        string errFile = Path.Combine(Path.GetTempPath(), "MicTune-elevated-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            var psi = new ProcessStartInfo(Environment.ProcessPath!, args + $" \"{errFile}\"")
            {
                UseShellExecute = true,
                Verb = "runas",
            };
            using var p = Process.Start(psi)!;
            p.WaitForExit();
            string? text = File.Exists(errFile) ? File.ReadAllText(errFile).Trim() : null;
            if (p.ExitCode == 0 && string.IsNullOrEmpty(text)) return new ElevatedResult(0, null);
            if (p.ExitCode == 0) return new ElevatedResult(0, text);          // a note with no failure, e.g. "settings not restored"
            return new ElevatedResult(p.ExitCode, text ?? ("The setup stopped with error code " + p.ExitCode + "."));
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return new ElevatedResult(-1, "Administrator permission was not given, so nothing was changed.");
        }
        catch (Exception ex) { return new ElevatedResult(-1, ex.Message); }
        finally { try { File.Delete(errFile); } catch { } }
    }

    /// <summary>Elevated: the main key, which normal users may change and the audio service may read.</summary>
    static RegistryKey CreateMainKey()
    {
        var k = Hklm.CreateSubKey(RegPath, writable: true);
        var sec = k.GetAccessControl();
        var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        sec.AddAccessRule(new RegistryAccessRule(users,
            RegistryRights.SetValue | RegistryRights.QueryValues | RegistryRights.ReadKey,
            InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
        var localService = new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null);
        sec.AddAccessRule(new RegistryAccessRule(localService, RegistryRights.ReadKey,
            InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
        k.SetAccessControl(sec);
        return k;
    }

    /// <summary>Elevated: set up Equalizer APO for one microphone.</summary>
    public static int ElevatedSetup(string guid, MonoMode mode, int gain, bool enabled, BestParams best, string errFile)
    {
        try
        {
            var folder = ConfigFolder() ?? throw new Exception("Equalizer APO is not installed. Install it first, then try again.");

            using (var k = CreateMainKey())
            {
                k.SetValue("DeviceGuid", guid, RegistryValueKind.String);
                WriteValues(k, enabled, mode, gain, best);
            }
            EnsureSubKeys();

            File.WriteAllText(Path.Combine(folder, IncludeFile), BuildConfig(guid, InstallPlugin(folder)), new UTF8Encoding(false));

            string cfg = Path.Combine(folder, "config.txt");
            string text = File.Exists(cfg) ? File.ReadAllText(cfg) : "";
            if (!MainConfigIsClean(text))
            {
                string backup = Path.Combine(folder, "config-before-MicTune.txt");
                if (!File.Exists(backup) && text.Length > 0) File.WriteAllText(backup, text, new UTF8Encoding(false));
                File.WriteAllText(cfg, PatchMainConfig(text), new UTF8Encoding(false));
            }
            return 0;
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(errFile, ex.Message); } catch { }
            return 1;
        }
    }

    /// <summary>
    /// Elevated: copies MicTuneDynamics.dll from next to SoundSetup.exe into Equalizer APO's own folder, where the Windows audio
    /// service can always read it (it cannot read a Downloads or Desktop folder). Returns its full path, or null when it is missing.
    /// The file name carries the version, because Windows keeps a plugin in use locked while sound plays.
    /// </summary>
    public static string? InstallPlugin(string configFolder)
    {
        var src = Path.Combine(AppContext.BaseDirectory, PluginFileName);
        if (!File.Exists(src)) return null;
        var root = Path.GetDirectoryName(configFolder.TrimEnd('\\', '/')) ?? configFolder;
        var dir = Path.Combine(root, "VSTPlugins", "SoundSetup");
        Directory.CreateDirectory(dir);
        var dst = Path.Combine(dir, PluginInstalledName);
        try
        {
            if (!File.Exists(dst) || !File.ReadAllBytes(dst).AsSpan().SequenceEqual(File.ReadAllBytes(src)))
                File.Copy(src, dst, overwrite: true);
        }
        catch (IOException) when (File.Exists(dst)) { /* in use by the audio service: the one there is used */ }
        return dst;
    }

    /// <summary>
    /// Elevated, called by the installer: when Equalizer APO was already set up for SoundSetup, rewrites MicTune.txt in the
    /// newest form and puts the plugin in place, so an update needs no second setup. Does nothing when it was never set up.
    /// </summary>
    public static int ElevatedRefresh()
    {
        try
        {
            var folder = ConfigFolder();
            if (folder == null) return 0;
            string? guid;
            using (var k = Hklm.OpenSubKey(RegPath)) guid = k?.GetValue("DeviceGuid") as string;
            if (guid == null) return 0;
            string inc = Path.Combine(folder, IncludeFile);
            if (!File.Exists(inc)) return 0;
            EnsureSubKeys();
            File.WriteAllText(inc, BuildConfig(guid, InstallPlugin(folder)), new UTF8Encoding(false));
            string cfg = Path.Combine(folder, "config.txt");
            string text = File.Exists(cfg) ? File.ReadAllText(cfg) : "";
            if (!MainConfigIsClean(text)) File.WriteAllText(cfg, PatchMainConfig(text), new UTF8Encoding(false));
            return 0;
        }
        catch { return 1; }
    }

    /// <summary>Elevated: remove everything SoundSetup added. The microphone goes back to normal stereo.</summary>
    public static int ElevatedRemove(string errFile)
    {
        try
        {
            var folder = ConfigFolder();
            if (folder != null)
            {
                string cfg = Path.Combine(folder, "config.txt");
                if (File.Exists(cfg))
                    File.WriteAllText(cfg, StripSoundSetup(File.ReadAllText(cfg)), new UTF8Encoding(false));
                string inc = Path.Combine(folder, IncludeFile);
                if (File.Exists(inc)) File.Delete(inc);
                // The compressor plugin. It can still be in use for a moment, so a locked file is left for later.
                var root = Path.GetDirectoryName(folder.TrimEnd('\\', '/')) ?? folder;
                var dir = Path.Combine(root, "VSTPlugins", "SoundSetup");
                try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
            }
            // The own mic filter keeps its install marker and backup state in this key; do not erase it.
            if (OwnApo.InstalledEndpoint() == null) Hklm.DeleteSubKeyTree(RegPath, throwOnMissingSubKey: false);
            return 0;
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(errFile, ex.Message); } catch { }
            return 1;
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern bool MoveFileEx(string existing, string? newName, int flags);
    const int MOVEFILE_DELAY_UNTIL_REBOOT = 4;

    /// <summary>
    /// Elevated, run by the SoundSetup installer: moves a Mono Mic (old name) Equalizer APO setup over to SoundSetup, so nothing is lost
    /// and the microphone is never processed twice. Copies the microphone, on/off, mode, gain, Best quality, equalizer and compressor
    /// values to SoundSetup's key, writes MicTune.txt with the SoundSetup plugin, puts "Include: MicTune.txt" in config.txt in place of
    /// "Include: MonoMic.txt", then removes MonoMic.txt, the old plugin folder and the old key. Does nothing when there is no Mono Mic setup.
    /// Returns 0 when done or nothing to do, 1 on an error (written to errFile when given).
    /// </summary>
    public static int ElevatedMigrateFromMonoMic(string? errFile)
    {
        try
        {
            var folder = ConfigFolder();
            using (var old = Hklm.OpenSubKey(LegacyRegPath))
            {
                string? oldGuid = old?.GetValue("DeviceGuid") as string;
                bool oldWasSetUp = old != null && oldGuid != null && folder != null && File.Exists(Path.Combine(folder, LegacyIncludeFile));
                string? newGuid;
                using (var cur = Hklm.OpenSubKey(RegPath)) newGuid = cur?.GetValue("DeviceGuid") as string;

                if (oldWasSetUp && newGuid == null)
                {
                    using (var k = CreateMainKey()) CopyValues(old!, k);
                    EnsureSubKeys();
                    using (var oldSound = old!.OpenSubKey("Sound"))
                    using (var newSound = Hklm.OpenSubKey(SoundPath, writable: true))
                        if (oldSound != null && newSound != null) CopyValues(oldSound, newSound);
                    File.WriteAllText(Path.Combine(folder!, IncludeFile), BuildConfig(oldGuid!, InstallPlugin(folder!)), new UTF8Encoding(false));
                }
            }

            if (folder != null)
            {
                string cfg = Path.Combine(folder, "config.txt");
                if (File.Exists(cfg))
                {
                    string text = File.ReadAllText(cfg);
                    bool micTuneSetUp = File.Exists(Path.Combine(folder, IncludeFile)) && SetupGuidRaw() != null;
                    // SoundSetup set up: its block first, old Mono Mic lines gone. Not set up: only the old lines go.
                    string fixedText = micTuneSetUp ? PatchMainConfig(text) : StripSoundSetup(text);
                    if (fixedText != text) File.WriteAllText(cfg, fixedText, new UTF8Encoding(false));
                }
                string oldInc = Path.Combine(folder, LegacyIncludeFile);
                if (File.Exists(oldInc)) File.Delete(oldInc);
                var root = Path.GetDirectoryName(folder.TrimEnd('\\', '/')) ?? folder;
                var oldDir = Path.Combine(root, "VSTPlugins", LegacyPluginFolder);
                if (Directory.Exists(oldDir))
                {
                    foreach (var f in Directory.GetFiles(oldDir))
                    {
                        // The audio service may still hold the old plugin for a moment: then it goes at the next restart.
                        try { File.Delete(f); } catch { MoveFileEx(f, null, MOVEFILE_DELAY_UNTIL_REBOOT); }
                    }
                    try { Directory.Delete(oldDir); } catch { MoveFileEx(oldDir, null, MOVEFILE_DELAY_UNTIL_REBOOT); }
                }
            }
            Hklm.DeleteSubKeyTree(LegacyRegPath, throwOnMissingSubKey: false);
            return 0;
        }
        catch (Exception ex)
        {
            try { if (errFile != null) File.WriteAllText(errFile, ex.Message); } catch { }
            return 1;
        }
    }

    static string? SetupGuidRaw()
    {
        try { using var k = Hklm.OpenSubKey(RegPath); return k?.GetValue("DeviceGuid") as string; }
        catch { return null; }
    }

    static void CopyValues(RegistryKey from, RegistryKey to)
    {
        foreach (var n in from.GetValueNames())
        {
            var v = from.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (v != null) to.SetValue(n, v, from.GetValueKind(n));
        }
    }

    /// <summary>The config.txt text after a Mono Mic to SoundSetup move, for tests: the old include gone, SoundSetup's block first.</summary>
    public static string MigrateMainConfigText(string text) => PatchMainConfig(text);
}
