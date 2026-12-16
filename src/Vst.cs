// Vst.cs (1.7.0, EXPERIMENTAL): the app side of SoundSetup's VST2 hosting. The plugin runs in MicTuneVstHost.exe, started by the audio filter.
// The app and the host talk through SoundSetup's registry key (app writes, host reads) and C:\ProgramData\MicTune\vst-info.txt (host writes, app reads).
using Microsoft.Win32;
using System.Globalization;
using System.Text;

namespace SoundSetup;

/// <summary>1.7.3.37: how a parameter is changed, from the plugin's own description of it (VST2 effGetParameterProperties).
/// Switch = on/off, Stepped = whole steps, Continuous = the plugin's own float range, Unknown = the plugin does not
/// describe it, so it is treated as continuous.</summary>
public enum VstParamKind { Unknown, Continuous, Switch, Stepped }

public sealed record VstParam(int Index, string Name, string Display, string Label, double Value, int Flags = 0, int StepInt = 0, int LargeStepInt = 0)
{
    /// <summary>1 = switch, 2 = integer min/max, 4 = float step, 8 = integer step (VST2's parameter property flags).</summary>
    public const int FlagSwitch = 1, FlagInteger = 2, FlagFloatStep = 4, FlagIntStep = 8;

    public VstParamKind Kind => (Flags & FlagSwitch) != 0 ? VstParamKind.Switch
        : (Flags & (FlagIntStep | FlagInteger)) != 0 || StepInt > 0 ? VstParamKind.Stepped
        : Flags == 0 ? VstParamKind.Unknown : VstParamKind.Continuous;

    /// <summary>How many steps the parameter has, or 0 when it is continuous or not described.</summary>
    public int Steps => Kind == VstParamKind.Switch ? 2 : Kind == VstParamKind.Stepped ? (StepInt > 0 ? StepInt : (Flags & FlagInteger) != 0 ? 127 : 0) : 0;
}

public sealed class VstInfo
{
    public string State = "none";
    public string File = "", Name = "", Vendor = "", Updated = "";
    public int Inputs, Outputs, Delay, ParamCount, Rate;
    public bool HasChunks;
    public string ChunkBase64 = "";
    public List<VstParam> Params = new();
    public bool Loaded => State == "loaded";
}

public static class Vst
{
    public const string HostFileName = "MicTuneVstHost.exe";
    public const string HostFileName32 = "MicTuneVstHost32.exe";   // 1.7.3.43: the host a 32-bit plugin runs in
    // 1.7.3.9: this stays MicTune. MicTuneVstHost.exe and the filter DLL are shipped binaries that read and write
    // this folder by that name, so the app must look in the same place or the VST chain would stop finding its plugin.
    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MicTune");
    public static string PluginDir => Path.Combine(DataDir, "plugins");
    public static string InfoPath => Path.Combine(DataDir, "vst-info.txt");
    public static string CrashPath => Path.Combine(DataDir, "vst-crash.txt");
    public const long MaxPluginBytes = 60L * 1024 * 1024;

    // ---------- pure logic (unit tested on Linux) ----------

    /// <summary>Reads the text the host writes. Lines it does not know are ignored. Never throws.</summary>
    public static VstInfo ParseInfo(string text)
    {
        var info = new VstInfo();
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string k = line[..eq], v = line[(eq + 1)..];
            switch (k)
            {
                case "state": info.State = v.StartsWith("loaded") ? "loaded" : v; break;
                case "file": info.File = v; break;
                case "name": info.Name = v.Trim(); break;
                case "vendor": info.Vendor = v.Trim(); break;
                case "updated": info.Updated = v; break;
                case "inputs": info.Inputs = ToInt(v); break;
                case "outputs": info.Outputs = ToInt(v); break;
                case "delay": info.Delay = ToInt(v); break;
                case "rate": info.Rate = ToInt(v); break;
                case "params": info.ParamCount = ToInt(v); break;
                case "chunks": info.HasChunks = v == "1"; break;
                case "chunk": info.ChunkBase64 = v.Trim(); break;
                default:
                    if (k.Length > 1 && k[0] == 'p' && int.TryParse(k.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int idx))
                    {
                        var parts = v.Split('|');
                        if (parts.Length >= 4 && double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
                        {
                            // 1.7.3.37: the plugin's own description comes after the four fields every older host wrote, so a
                            // missing tail simply means "not described" and the parameter is treated as continuous.
                            int flags = parts.Length > 4 && int.TryParse(parts[4].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int f0) ? f0 : 0;
                            int step = parts.Length > 5 && int.TryParse(parts[5].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int s0) ? s0 : 0;
                            int large = parts.Length > 6 && int.TryParse(parts[6].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int l0) ? l0 : 0;
                            info.Params.Add(new VstParam(idx, parts[0].Trim(), parts[1].Trim(), parts[2].Trim(), Math.Clamp(val, 0, 1), flags, step, large));
                        }
                    }
                    break;
            }
        }
        return info;
    }

    static int ToInt(string v) => int.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;

    /// <summary>1.7.3.37: the value one arrow press gives a parameter. A switch flips, a stepped one moves by whole steps,
    /// a continuous one moves by a hundredth or, with Shift, a tenth, and every result is kept inside 0..1 and on the
    /// parameter's own step grid so the plugin always sees a value it can display.</summary>
    public static double StepValue(VstParam p, double value, int direction, bool coarse)
    {
        if (p.Kind == VstParamKind.Switch) return value < 0.5 ? 1.0 : 0.0;
        int steps = p.Steps;
        if (steps > 1)
        {
            double per = 1.0 / (steps - 1);
            double at = Math.Round(value / per) + direction * (coarse ? Math.Max(1, steps / 10) : 1);
            at = Math.Clamp(at, 0, steps - 1);
            return Math.Clamp(at * per, 0, 1);
        }
        return Math.Clamp(Math.Round(value + direction * (coarse ? 0.1 : 0.01), 6), 0, 1);
    }

    /// <summary>1.7.3.37: what is said out loud after a change: the parameter's name, the plugin's own value text with its
    /// unit, and how it is being changed. Short, because it is spoken on every arrow press.</summary>
    public static string SpeakParam(VstParam p, string display, string label, double value)
    {
        string unit = (display + " " + label).Trim();
        if (unit.Length == 0) unit = (value * 100).ToString("0.#", CultureInfo.InvariantCulture) + " percent";
        string how = p.Kind switch
        {
            VstParamKind.Switch => value < 0.5 ? "switch, off" : "switch, on",
            VstParamKind.Stepped => "step " + Math.Round(value * (Math.Max(2, p.Steps) - 1) + 1) + " of " + Math.Max(2, p.Steps),
            _ => "continuous, " + (value * 100).ToString("0.#", CultureInfo.InvariantCulture) + " percent",
        };
        return p.Name + ": " + unit + ", " + how;
    }

    /// <summary>"3=0.500000;7=0.250000": the text the host applies with setParameter.</summary>
    public static string ParamsText(IEnumerable<(int index, double value)> values) =>
        string.Join(";", values.Select(p => p.index.ToString(CultureInfo.InvariantCulture) + "=" + Math.Clamp(p.value, 0, 1).ToString("0.000000", CultureInfo.InvariantCulture)));

    /// <summary>Reads "3=0.5;7=0.25" into index/value pairs. Bad pieces are skipped.</summary>
    public static SortedDictionary<int, double> ParseParamsText(string? text)
    {
        var d = new SortedDictionary<int, double>();
        if (string.IsNullOrWhiteSpace(text)) return d;
        foreach (var piece in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = piece.IndexOf('=');
            if (eq <= 0) continue;
            if (int.TryParse(piece[..eq].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) && i >= 0
                && double.TryParse(piece[(eq + 1)..].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && !double.IsNaN(v))
                d[i] = Math.Clamp(v, 0, 1);
        }
        return d;
    }

    /// <summary>1.7.0.2: put ONLY the changed parameters into the saved text and keep every other saved value as it is. In 1.7.0.1 the whole list was
    /// written from the window's copy, which was refilled from the plugin's read-back, so an edit could undo an earlier edit of another parameter.</summary>
    public static string MergeParamsText(string? existing, IEnumerable<(int index, double value)> changes)
    {
        var d = ParseParamsText(existing);
        foreach (var (i, v) in changes) if (i >= 0) d[i] = Math.Clamp(double.IsNaN(v) ? 0 : v, 0, 1);
        return ParamsText(d.Select(kv => (kv.Key, kv.Value)));
    }

    /// <summary>Import of the SAME plugin file name keeps the saved parameter values and saved state; a different plugin starts clean.</summary>
    public static bool KeepSettingsOnImport(string? currentPluginName, string newName) =>
        !string.IsNullOrEmpty(currentPluginName) && string.Equals(currentPluginName, newName, StringComparison.OrdinalIgnoreCase);

    /// <summary>A plugin file name the host accepts: no folders, only plain characters. Returns null when nothing usable is left.</summary>
    public static string? SafeFileName(string fileName)
    {
        string n = Path.GetFileName(fileName);
        var sb = new StringBuilder();
        foreach (char c in n) sb.Append(char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or ' ' or '(' or ')' ? c : '_');
        string r = sb.ToString().Trim().Trim('.');
        if (r.Contains("..") || r.Length == 0 || r.Length > 150) return null;
        return r.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? r : null;
    }

    /// <summary>Why a file cannot be a 64-bit Windows DLL (null when it looks right). Reads only the PE header.</summary>
    public static string? CheckPlugin64(byte[] head)
    {
        if (head.Length < 0x40 || head[0] != 'M' || head[1] != 'Z') return "This is not a Windows .dll file.";
        int pe = BitConverter.ToInt32(head, 0x3C);
        if (pe < 0 || pe + 26 > head.Length || head[pe] != 'P' || head[pe + 1] != 'E') return "This is not a Windows .dll file.";
        ushort machine = BitConverter.ToUInt16(head, pe + 4);
        ushort chars = BitConverter.ToUInt16(head, pe + 22);
        if (machine == 0x014C) return "This is a 32-bit plugin. SoundSetup needs the 64-bit version of the plugin (for example loudmax64.dll).";
        if (machine != 0x8664) return "This .dll is not for 64-bit Windows.";
        if ((chars & 0x2000) == 0) return "This file is a program, not a plugin .dll.";
        return null;
    }

    /// <summary>1.7.3.35: 32- and 64-bit plugins are both allowed now (the filter starts the matching host for each).
    /// Why a file cannot be a Windows plugin .dll (null when it looks right). Reads only the PE header.</summary>
    public static string? CheckPluginAny(byte[] head)
    {
        if (head.Length < 0x40 || head[0] != 'M' || head[1] != 'Z') return "This is not a Windows .dll file.";
        int pe = BitConverter.ToInt32(head, 0x3C);
        if (pe < 0 || pe + 26 > head.Length || head[pe] != 'P' || head[pe + 1] != 'E') return "This is not a Windows .dll file.";
        ushort machine = BitConverter.ToUInt16(head, pe + 4);
        ushort chars = BitConverter.ToUInt16(head, pe + 22);
        if (machine != 0x8664 && machine != 0x014C) return "This .dll is not for Windows (neither 32-bit nor 64-bit x86).";
        if ((chars & 0x2000) == 0) return "This file is a program, not a plugin .dll.";
        return null;
    }

    public const string PresetHeader = "SoundSetup VST preset 1";

    public static string PresetText(string pluginFile, VstInfo info, IEnumerable<(int index, double value)> values)
    {
        var sb = new StringBuilder();
        sb.AppendLine(PresetHeader);
        sb.AppendLine("plugin=" + pluginFile);
        foreach (var (i, v) in values) sb.AppendLine("p" + i.ToString(CultureInfo.InvariantCulture) + "=" + Math.Clamp(v, 0, 1).ToString("0.000000", CultureInfo.InvariantCulture));
        if (info.ChunkBase64.Length > 0) sb.AppendLine("chunk=" + info.ChunkBase64);
        return sb.ToString();
    }

    /// <summary>Reads a preset file. Returns null for text that is not a SoundSetup VST preset.</summary>
    public static (string plugin, List<(int index, double value)> values, string chunk)? ParsePreset(string text)
    {
        var lines = text.Replace("\r", "").Split('\n');
        if (lines.Length == 0 || lines[0].Trim() != PresetHeader) return null;
        string plugin = "", chunk = "";
        var values = new List<(int, double)>();
        foreach (string l in lines.Skip(1))
        {
            int eq = l.IndexOf('=');
            if (eq <= 0) continue;
            string k = l[..eq], v = l[(eq + 1)..].Trim();
            if (k == "plugin") plugin = v;
            else if (k == "chunk") { if (v.All(c => char.IsLetterOrDigit(c) || c is '+' or '/' or '=') && v.Length <= 90000) chunk = v; }
            else if (k.Length > 1 && k[0] == 'p' && int.TryParse(k.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int i) && i < 4096
                     && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && !double.IsNaN(d))
                values.Add((i, Math.Clamp(d, 0, 1)));
        }
        return (plugin, values, chunk);
    }

    /// <summary>1.7.3.47: a DWORD from the registry arrives as a signed int, so past 2^31 a running count reads as a
    /// negative number and the sentence falls back to "none yet" while it is counting. Every published count is read
    /// through this, so the count is the count.</summary>
    public static long AsUint(int v) => (uint)v;

    /// <summary>1.7.3.47: the chain-wide block and miss counters the filter publishes (LiveVstBlocks, LiveVstMisses).
    /// 0, 0 when nothing has run yet.</summary>
    public static void LiveCounts(out long blocks, out long misses)
    {
        blocks = 0; misses = 0;
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(OwnApo.ParamsPath);
            if (k?.GetValue("LiveVstBlocks") is int b) blocks = AsUint(b);
            if (k?.GetValue("LiveVstMisses") is int m) misses = AsUint(m);
        }
        catch { }
    }

    /// <summary>1.7.3.47: how many blocks went through unprocessed, in ONE sentence that names the cause and not the
    /// person. Used word for word in the window and in diagnose. One decimal, rounded down, so 2.249 percent reads 2.2.
    /// The share decides the closing clause, so 0.1 percent reads as a fact and not as an error.</summary>
    public static string BlockSentence(long blocks, long misses)
    {
        var inv = CultureInfo.InvariantCulture;
        if (blocks <= 0) return "No blocks have gone through the plugins yet.";
        if (misses < 0) misses = 0;
        if (misses > blocks) misses = blocks;
        /* 1.7.3.47: the healthy case says so in its own words instead of leading with a zero. */
        if (misses == 0) return "None of the " + blocks.ToString("N0", inv) + " blocks went through unprocessed.";
        long tenths = misses * 1000 / blocks;
        string share = tenths == 0 ? "less than 0.1" : (tenths / 10).ToString(inv) + "." + (tenths % 10).ToString(inv);
        /* 1.7.3.47: at five percent it is a lot of the sound, not most of it. The old wording overstated the band he
           reaches first if the plugin gets heavier, which is the one place this sentence must not do. */
        string tail = tenths >= 50 ? "which is a lot of the sound and means the plugin is too heavy for the block size this app runs"
                    : tenths >= 10 ? "which can be heard as roughness in the sound"
                    : "which is normally not audible";
        return "Of " + blocks.ToString("N0", inv) + " blocks through the plugins, " + misses.ToString("N0", inv) + ", "
             + share + " percent, went through unprocessed because a plugin did not answer in time, " + tail + ".";
    }

    /// <summary>1.7.3.48: the wait budget he can set, in milliseconds. WaitAuto is automatic: the rule the build has always
    /// used, a third of a block capped at 3 ms, and it is the default. A number he sets is used as it is, but the filter
    /// never waits more than half a block, and it clamps anything outside 1 to 5 that it finds in the registry.</summary>
    public const int WaitAuto = 0, WaitMinMs = 1, WaitMaxMs = 5;

    /// <summary>1.7.3.48: the same clamp the filter applies (apo/mm_vst_chain.h mmchain_wait_ms), as a pure function so it
    /// can be tested: a DWORD above five is five, including 0x80000000, which would arrive as a negative int; only a zero or
    /// the absent sentinel is automatic. The window and the filter can therefore never disagree about what he set.</summary>
    public static int WaitFromRaw(int raw)
    {
        uint u = (uint)raw;
        if (u == 0u || u == 0xFFFFFFFFu) return WaitAuto;
        return u > (uint)WaitMaxMs ? WaitMaxMs : (int)u;
    }

    /// <summary>1.7.3.48: the value he set, WaitAuto for automatic, clamped the way the filter clamps it.</summary>
    public static int WaitSetting()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(OwnApo.ParamsPath);
            if (k?.GetValue("VstWaitMs") is int v) return WaitFromRaw(v);
        }
        catch { }
        return WaitAuto;
    }

    public static string? SetWaitSetting(int ms)
        => ms == WaitAuto
           ? Write(k => { if (k.GetValue("VstWaitMs") != null) k.DeleteValue("VstWaitMs", false); })
           : Write(k => k.SetValue("VstWaitMs", Math.Clamp(ms, WaitMinMs, WaitMaxMs), RegistryValueKind.DWord));

    /// <summary>1.7.3.48: the budget the filter is really using, in ms, or 0 when it has not published one yet.</summary>
    public static int WaitMsInUse()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(OwnApo.ParamsPath);
            if (k?.GetValue("LiveVstWaitMsEff") is int v) return (int)(uint)v;
        }
        catch { }
        return 0;
    }

    /// <summary>1.7.3.48: the setting the filter itself read, 0 for automatic, or -1 when it has not published one. This is
    /// what tells "it has not picked the change up yet" apart from "it had to cut the value down".</summary>
    public static int WaitSettingInUse()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(OwnApo.ParamsPath);
            if (k?.GetValue("LiveVstWaitMsSet") is int v) return (int)(uint)v;
        }
        catch { }
        return -1;
    }

    /// <summary>1.7.3.48: how many slots the last block's wait was shared between, or 0 when no chain has run.</summary>
    public static int RunningSlots()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(OwnApo.ParamsPath);
            if (k?.GetValue("LiveVstRunning") is int v) return (int)(uint)v;
        }
        catch { }
        return 0;
    }

    static string Ms1(long tenths) => (tenths / 10).ToString(CultureInfo.InvariantCulture) + "." + (tenths % 10).ToString(CultureInfo.InvariantCulture) + " ms";

    /// <summary>1.7.3.48: the wait budget in force and how the filter shares it out, in the same words in the window and in
    /// diagnose. Kept short on purpose: this is spoken while he is listening to a live microphone, so the split is one
    /// clause and the reason the last slot can have more is in the README, not in the line. The split is left out of the
    /// not-picked-up form, because it would describe the old value; the settled sentence follows a second or two later.</summary>
    public static string WaitSentence(int set, int inUse, int running, int inUseSet)
    {
        var inv = CultureInfo.InvariantCulture;
        if (inUseSet < 0)
            return set == WaitAuto
                 ? "Wait budget: automatic, a third of a block up to 3 ms. The filter has not reported the value it is using yet."
                 : "Wait budget: " + set.ToString(inv) + " ms, set by you. The filter has not reported the value it is using yet.";
        if (running <= 0)
            return set == WaitAuto
                 ? "Wait budget: automatic. No plugin is running."
                 : "Wait budget: " + set.ToString(inv) + " ms, set by you. No plugin is running.";
        if (inUseSet != set)
            return set == WaitAuto
                 ? "Wait budget: automatic. Not picked up yet; still using " + Ms1(inUse * 10L) + "."
                 : "Wait budget: " + set.ToString(inv) + " ms. Not picked up yet; still using " + Ms1(inUse * 10L) + ".";
        string head = set == WaitAuto ? "Wait budget: automatic, " + Ms1(inUse * 10L) + " now."
                    : inUse == set ? "Wait budget: " + set.ToString(inv) + " ms, in use."
                    : "Wait budget: " + set.ToString(inv) + " ms set, using " + Ms1(inUse * 10L) + ": half a block, with a 1 ms minimum.";
        return head + SplitText(inUse * 10L, running);
    }

    /// <summary>1.7.3.48: who gets what. Every running slot gets an equal share; the deadlines are cumulative because the
    /// slots run in chain order, so the last slot can have the whole wait if the earlier ones used nothing.</summary>
    static string SplitText(long all, int running)
    {
        if (running <= 0) return "";
        if (running == 1) return " One plugin gets the whole " + Ms1(all) + ".";
        string n = running == 2 ? "Two" : running == 3 ? "Three" : running == 4 ? "Four" : running.ToString(CultureInfo.InvariantCulture);
        return " " + n + " plugins share it, " + Ms1(all / running) + " each; the last can have up to " + Ms1(all) + ".";
    }

    /// <summary>1.7.3.47: the value a percentile carries when the answer fell in the open top bucket. It is not a time:
    /// it means slower than the highest real bound, and it is always spoken as words.</summary>
    public const uint AnswerOverTop = 0xFFFFFFFFu;

    /// <summary>1.7.3.47: one answer time as he reads it. The open top bucket reads as 20 ms or more, never as a number.</summary>
    public static string MsText(long us)
    {
        if (us >= AnswerOverTop) return "20 ms or more";
        /* 1.7.3.47: tenths of a millisecond in whole numbers, rounded half up. The format string rounds to even, which
           printed 1.2 ms here and 1.3 ms in diagnose for the same 1.25 ms, and culture-dependent formatting made the
           two disagree on any machine whose decimal separator is not a point. */
        long tenths = (us + 50) / 100;
        return (tenths / 10).ToString(CultureInfo.InvariantCulture) + "." + (tenths % 10).ToString(CultureInfo.InvariantCulture) + " ms";
    }

    /// <summary>1.7.3.47: the per-slot answer times the filter publishes, or 0 when nothing has been measured. Read as
    /// unsigned: a DWORD past 2^31 arrives negative, and the open top bucket is exactly that.</summary>
    public static void LiveAnswerTimes(out long[] p50, out long[] p99, out long[] misses, out long[] late, out long[] busy)
    {
        p50 = new long[4]; p99 = new long[4]; misses = new long[4]; late = new long[4]; busy = new long[4];
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(OwnApo.ParamsPath);
            if (k == null) return;
            for (int i = 0; i < 4; i++)
            {
                if (k.GetValue("LiveVstP50Slot" + (i + 1)) is int a) p50[i] = (uint)a;
                if (k.GetValue("LiveVstP99Slot" + (i + 1)) is int b) p99[i] = (uint)b;
                if (k.GetValue("LiveVstMissSlot" + (i + 1)) is int m) misses[i] = (uint)m;
                if (k.GetValue("LiveVstLateSlot" + (i + 1)) is int l) late[i] = (uint)l;
                if (k.GetValue("LiveVstBusySlot" + (i + 1)) is int u) busy[i] = (uint)u;
            }
        }
        catch { }
    }

    /// <summary>1.7.3.47: the misses in the window, split the way the chain already tells them apart: a block the plugin
    /// answered too late for, and a block that could not be handed over because the host was still on the one before.
    /// The counts are a delta since the last publish, so they belong to the same ten seconds as the answer times.</summary>
    static string MissText(long misses, long late, long busy)
    {
        var inv = CultureInfo.InvariantCulture;
        if (misses <= 0) return "";
        string n = misses.ToString("N0", inv);
        if (late + busy != misses) return ", " + n + " blocks missed";
        if (busy <= 0) return ", " + n + " blocks missed, all of them overran the deadline";
        if (late <= 0) return ", " + n + " blocks missed, all of them because the plugin was still working on the previous block";
        return ", " + n + " blocks missed, " + late.ToString("N0", inv) + " overran the deadline and "
             + busy.ToString("N0", inv) + " were still working on the previous block";
    }

    /// <summary>1.7.3.47: the answer times in one sentence, the same words in the window and in diagnose.</summary>
    public static string AnswerSentence(long[] p50, long[] p99, long[] misses, long[] late, long[] busy)
    {
        var parts = new List<string>();
        for (int i = 0; i < 4 && i < p50.Length; i++)
        {
            if (p50[i] <= 0 && p99[i] <= 0) continue;
            string one = "slot " + (i + 1) + ": about " + MsText(p50[i]) + " for half the blocks, " + MsText(p99[i]) + " for 99 percent of them";
            one += MissText(misses[i], i < late.Length ? late[i] : 0, i < busy.Length ? busy[i] : 0);
            parts.Add(one);
        }
        if (parts.Count == 0) return "Answer times: nothing measured yet. They are published every ten seconds while the chain is on and an app is using the microphone.";
        return "Answer times, last ten seconds, approximate: " + string.Join("; ", parts) + ".";
    }

    /// <summary>1.7.3.41: each slot's state as the filter sees it right now (0 off, 1 running, 3 between tries, 4 could
    /// not start, 5 stopped for good), or -1 when the filter has not published one. The report file is written when the
    /// host loads the plugin, so it cannot show a slot that failed while it was running; this can.</summary>
    public static int SlotLiveState(int slot)
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(OwnApo.ParamsPath);
            return k?.GetValue("LiveVstSlot" + (slot + 1)) is int v ? v : -1;
        }
        catch { return -1; }
    }

    /// <summary>Plain words for the state the host reports, for the window and for screen readers.</summary>
    public static string StateText(VstInfo? info, bool hostOn, bool hostExeThere, bool hostRunning = true, int liveState = -1)
    {
        if (!hostExeThere) return "MicTuneVstHost.exe is missing next to SoundSetup. Run Setup again.";
        /* 1.7.3.41 (MEDIUM 10): what the filter sees now wins over the file, which is only written on load. This is not
           gated on the file any more: a plugin that hangs on its very first load never writes one, and that is exactly
           the case this has to show. */
        if (hostOn && (liveState == 3 || liveState == 4 || liveState == 5 || liveState == 6))
        {
            string who = info != null && info.Name.Length > 0 ? info.Name
                       : info != null && info.File.Length > 0 ? info.File
                       : "The plugin in this slot";
            /* 1.7.3.43: state 6 is the host that could not run at all, which in practice means a VST host from another
               build of SoundSetup than the filter. Try again cannot fix that, so the text names Setup instead. */
            if (liveState == 6)
                return who + " could not run: the VST host would not take the sound, usually because it is from a different version of SoundSetup than the microphone filter. The sound goes through without it. Run Setup again to put a matching host in place, then tick the slot again.";
            /* 1.7.3.43: state 5 is the give-up that does not try again. The old text promised another try for every
               failure, which is not what the filter does once it has given up, and a promise the program does not keep
               is worse than the plain truth. The way back is named: the slot's own tick box, the plugin chooser, or
               Try again, all of which clear the filter's count (apo/MicTuneAPO.cpp, VstReadChain). */
            if (liveState == 5)
                return who + " stopped for good: the VST host it runs in crashed three times without a minute of clean running between them, so SoundSetup does not start it again. The sound goes through without it. Untick this slot in the list and tick it again to try it once more, or choose the plugin again; Try again does the same.";
            return liveState == 3
                ? who + " stopped working while the microphone was running, so the sound goes through without it. SoundSetup tries it again by itself after a short pause; Try again tries it now."
                : who + " could not start, so the sound goes through without it. Try again reloads it; if it keeps failing, take it out of the chain.";
        }
        if (info == null) return hostOn
            ? "No report from the VST host yet. It starts when an app uses the microphone, with the own mic filter installed and Safe mode off."
            : "VST is off. No plugin has been loaded yet.";
        string s = info.State;
        if (info.Loaded && hostOn && !hostRunning)   // 1.7.0.3: the info file is old: the host only runs while an app uses the microphone
            return (info.Name.Length > 0 ? info.Name : info.File) + " is not running right now. The VST host runs only while an app uses the microphone. What you set is saved, and it is applied the next time the host starts. What the list shows from the plugin itself was read the last time it ran."
                + (info.Updated.Length > 0 ? " Last report from " + info.Updated + "." : "");
        if (info.Loaded)
            return (info.Name.Length > 0 ? info.Name : info.File) + " is loaded in the VST host" + (info.Vendor.Length > 0 ? " (" + info.Vendor + ")" : "") + "."
                + (hostOn ? "" : " The VST switch is off, so the sound does not go through it.")
                + (info.Delay > 0 ? " Latency: " + info.Delay + " samples" + (info.Rate > 0 ? " (" + (info.Delay * 1000.0 / info.Rate).ToString("0.0", CultureInfo.InvariantCulture) + " ms)" : "") + ", which the filter adds to its own delay." : "")
                + (info.Updated.Length > 0 ? " Report from " + info.Updated + "." : "");
        if (s == "none") return "No plugin chosen. Press Import plugin file.";
        if (s.StartsWith("failed:") || s.StartsWith("blocked:")) return "The plugin is not working. " + s[(s.IndexOf(':') + 1)..].Trim();
        return "VST host state: " + s;
    }

    // ---------- Windows side (not unit tested, untested on real Windows when written) ----------

    public static bool HostExeThere()
    {
        /* 1.7.3.43: a 32-bit plugin runs in MicTuneVstHost32.exe, so a missing 64-bit host alone is not "missing". */
        try { return File.Exists(Path.Combine(AppContext.BaseDirectory, HostFileName)) || File.Exists(Path.Combine(AppContext.BaseDirectory, HostFileName32)); } catch { return false; }
    }

    /// <summary>True while MicTuneVstHost.exe is running (it runs only while an app has the microphone open).</summary>
    public static bool HostRunning()
    {
        /* 1.7.3.43: either host program counts. Only MicTuneVstHost was checked, so a working 32-bit plugin read as
           "not running right now". */
        try
        {
            bool any = false;
            foreach (string n in new[] { "MicTuneVstHost", "MicTuneVstHost32" })
            {
                var ps = System.Diagnostics.Process.GetProcessesByName(n);
                if (ps.Length > 0) any = true;
                foreach (var p in ps) p.Dispose();
            }
            return any;
        }
        catch { return true; }
    }

    public static bool HostOn()
    {
        try { using var k = Registry.LocalMachine.OpenSubKey(OwnApo.ParamsPath); return k?.GetValue("VstHostOn") is int v && v == 1; } catch { return false; }
    }

    public static string PluginFile()
    {
        try { using var k = Registry.LocalMachine.OpenSubKey(OwnApo.ParamsPath); return k?.GetValue("VstPlugin") as string ?? ""; } catch { return ""; }
    }

    public static VstInfo? ReadInfo()
    {
        try { return File.Exists(InfoPath) ? ParseInfo(File.ReadAllText(InfoPath, Encoding.UTF8)) : null; } catch { return null; }
    }

    static int NextSeq(RegistryKey k, string name) => (k.GetValue(name) is int v ? v : 0) + 1;

    static string? Write(Action<RegistryKey> w)
    {
        try { using var k = Registry.LocalMachine.CreateSubKey(OwnApo.ParamsPath); w(k); return null; }
        catch (Exception ex) { return "Could not save the setting (" + ex.Message + "). The own mic filter must be installed first."; }
    }

    public static string? SetHostOn(bool on) => Write(k => k.SetValue("VstHostOn", on ? 1 : 0, RegistryValueKind.DWord));

    // ---------- 1.7.3.35: the chain ----------
    // Up to four slots, each one its own host process. The order lives in VstChain ("2,1"), and each slot keeps its own
    // VstPlugin<n>, VstSlotOn<n>, VstParams<n>/VstParamSeq<n>, VstChunk<n>/VstChunkSeq<n> and VstReloadSeq<n>. The old
    // unsuffixed values stay exactly as they were, so putting 1.7.3.34 back still finds its single plugin.

    /// <summary>The slots in the chain, in order, 0-based (0..3). Empty when nothing is chained.</summary>
    public static int[] Chain()
    {
        try { using var k = Registry.LocalMachine.OpenSubKey(OwnApo.ParamsPath); return ParseChain(k?.GetValue("VstChain") as string); }
        catch { return Array.Empty<int>(); }
    }

    /// <summary>"2,1" becomes {1,0}: what the filter reads. Duplicates and anything outside 1..4 are dropped, so a
    /// damaged value can never make the filter run a slot twice.</summary>
    public static int[] ParseChain(string? text)
    {
        var list = new List<int>();
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<int>();
        foreach (string part in text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part.Trim(), out int v)) continue;
            if (v < 1 || v > 4) continue;                 // written as 1..4 for a person to read
            if (list.Contains(v - 1)) continue;
            list.Add(v - 1);
        }
        return list.ToArray();
    }

    /// <summary>The chain as the registry text a person can read: {1,0} becomes "2,1".</summary>
    public static string ChainText(IEnumerable<int> slots)
        => string.Join(",", slots.Where(s => s >= 0 && s < 4).Distinct().Select(s => (s + 1).ToString(CultureInfo.InvariantCulture)));

    public static string? SetChain(IEnumerable<int> slots) => Write(k => k.SetValue("VstChain", ChainText(slots), RegistryValueKind.String));

    public static bool SlotOn(int slot)
    {
        try { using var k = Registry.LocalMachine.OpenSubKey(OwnApo.ParamsPath); return k?.GetValue("VstSlotOn" + (slot + 1)) is not int v || v != 0; }
        catch { return true; }
    }

    public static string? SetSlotOn(int slot, bool on) => Write(k => k.SetValue("VstSlotOn" + (slot + 1), on ? 1 : 0, RegistryValueKind.DWord));

    public static string SlotPlugin(int slot)
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(OwnApo.ParamsPath);
            string own = k?.GetValue("VstPlugin" + (slot + 1)) as string ?? "";
            if (own.Length == 0 && slot == 0) own = k?.GetValue("VstPlugin") as string ?? "";   // the old single plugin
            return own;
        }
        catch { return ""; }
    }

    /// <summary>Puts a plugin in a slot and tells that slot's host to load it. The slot joins the chain if it was not in it.</summary>
    public static string? SetSlotPlugin(int slot, string path)
    {
        return Write(k =>
        {
            k.SetValue("VstPlugin" + (slot + 1), path, RegistryValueKind.String);
            k.SetValue("VstReloadSeq" + (slot + 1), NextSeq(k, "VstReloadSeq" + (slot + 1)), RegistryValueKind.DWord);
            var chain = ParseChain(k.GetValue("VstChain") as string).ToList();
            if (!chain.Contains(slot)) { chain.Add(slot); k.SetValue("VstChain", ChainText(chain), RegistryValueKind.String); }
        });
    }

    /// <summary>Takes a slot out of the chain. Its settings stay, so putting it back is one click.</summary>
    public static string? RemoveSlot(int slot)
        => Write(k => k.SetValue("VstChain", ChainText(ParseChain(k.GetValue("VstChain") as string).Where(x => x != slot)), RegistryValueKind.String));

    /// <summary>Moves a slot one place earlier (-1) or later (+1) in the chain.</summary>
    public static string? MoveSlot(int slot, int by)
    {
        return Write(k =>
        {
            var chain = ParseChain(k.GetValue("VstChain") as string).ToList();
            int at = chain.IndexOf(slot), to = at + by;
            if (at < 0 || to < 0 || to >= chain.Count) return;
            (chain[at], chain[to]) = (chain[to], chain[at]);
            k.SetValue("VstChain", ChainText(chain), RegistryValueKind.String);
        });
    }

    /// <summary>
    /// 1.7.3.35: a chain that has never been written takes over the single plugin of 1.7.3.34 and earlier as slot 1, with
    /// its saved parameters and its saved state, and leaves the old values in place so an older build still finds them.
    /// Called once at start; does nothing once VstChain exists.
    /// </summary>
    public static string? EnsureChain()
    {
        return Write(k =>
        {
            bool have = k.GetValue("VstChain") is string;
            string old = k.GetValue("VstPlugin") as string ?? "";
            /* 1.7.3.41: an empty VstChain sitting next to a VstPlugin is what a slot removal left behind, because the old
               single-plugin values are kept for rollback. This used to return as soon as VstChain existed, so that state
               was never repaired and the plugin looked lost. A chain that names at least one slot is left alone. */
            if (have && (old.Length == 0 || ParseChain(k.GetValue("VstChain") as string).Length > 0)) return;
            if (old.Length == 0) { k.SetValue("VstChain", "", RegistryValueKind.String); return; }
            k.SetValue("VstChain", "1", RegistryValueKind.String);
            k.SetValue("VstPlugin1", old, RegistryValueKind.String);
            k.SetValue("VstSlotOn1", 1, RegistryValueKind.DWord);
            foreach (string name in new[] { "VstParams", "VstChunk" })
                if (k.GetValue(name) is string v && v.Length > 0) k.SetValue(name + "1", v, RegistryValueKind.String);
            foreach (string name in new[] { "VstParamSeq", "VstChunkSeq" })
                if (k.GetValue(name) is int v) k.SetValue(name + "1", v, RegistryValueKind.DWord);
        });
    }

    /// <summary>1.7.3.41: copies of plugin files that no slot uses any more. An upgrade leaves the previous version's copy
    /// in C:\ProgramData\MicTune\plugins for ever: a plugin that was replaced, or a slot an older build cleared without
    /// deleting the file. Only files in this folder whose name no slot names are removed, so a plugin in use is never
    /// touched, and the count is returned for the log. The directory and the names come in as arguments so this can be
    /// tested without Windows.</summary>
    public static int CleanPluginCopies(string dir, IEnumerable<string> slotFiles)
    {
        int removed = 0;
        try
        {
            if (!Directory.Exists(dir)) return 0;
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string n in slotFiles) if (!string.IsNullOrWhiteSpace(n)) used.Add(Path.GetFileName(n));
            /* 1.7.3.41: when not one slot name could be read (the key is missing, or a read failed) this is not evidence
               that no slot uses anything: it is evidence that we know nothing, and emptying his imported plugin files is
               the one outcome that must never happen. Do nothing. */
            if (used.Count == 0) return 0;
            foreach (string f in Directory.GetFiles(dir))
            {
                if (used.Contains(Path.GetFileName(f))) continue;
                try { File.Delete(f); removed++; } catch { }
            }
        }
        catch { }
        return removed;
    }

    /// <summary>1.7.3.41: the same cleanup with the app's own folder and its four slots.</summary>
    public static int CleanPluginCopies()
        => CleanPluginCopies(PluginDir, new[] { SlotPlugin(0), SlotPlugin(1), SlotPlugin(2), SlotPlugin(3) });

    /// <summary>The host's report for one slot. Slot 1 falls back to the old single file, which is what 1.7.3.34 wrote.</summary>
    public static VstInfo? ReadInfo(int slot)
    {
        try
        {
            string f = Path.Combine(DataDir, "vst-info-" + (slot + 1) + ".txt");
            if (!File.Exists(f) && slot == 0) f = InfoPath;
            return File.Exists(f) ? ParseInfo(File.ReadAllText(f, Encoding.UTF8)) : null;
        }
        catch { return null; }
    }

    // 1.7.3.35: per-slot settings. Slot 1 is also written under the old unsuffixed name (VstParams, VstChunk, VstReloadSeq,
    // VstParamSeq, VstChunkSeq), so putting 1.7.3.34 back finds its single plugin with the values it had. An older build
    // never sees slots 2 to 4 at all, and ignores the slot names it does not know.
    static void SetSlotStr(RegistryKey k, int slot, string name, string value, RegistryValueKind kind)
    {
        k.SetValue(name + (slot + 1), value, kind);
        if (slot == 0) k.SetValue(name, value, kind);
    }

    static void DelSlotValue(RegistryKey k, int slot, string name)
    {
        k.DeleteValue(name + (slot + 1), false);
        if (slot == 0) k.DeleteValue(name, false);
    }

    static void BumpSlotSeq(RegistryKey k, int slot, string name)
    {
        k.SetValue(name + (slot + 1), NextSeq(k, name + (slot + 1)), RegistryValueKind.DWord);
        if (slot == 0) k.SetValue(name, NextSeq(k, name), RegistryValueKind.DWord);
    }

    /// <summary>The values saved for one slot. Slot 1 falls back to the old single-plugin value.</summary>
    public static SortedDictionary<int, double> SlotParams(int slot)
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(OwnApo.ParamsPath);
            string? text = k?.GetValue("VstParams" + (slot + 1)) as string;
            if (string.IsNullOrEmpty(text) && slot == 0) text = k?.GetValue("VstParams") as string;
            return ParseParamsText(text);
        }
        catch { return new SortedDictionary<int, double>(); }
    }

    /// <summary>Saves ONE changed parameter of one slot, merged into that slot's saved values.</summary>
    public static string? SetSlotParam(int slot, int index, double value)
    {
        return Write(k =>
        {
            /* 1.7.3.41: slot 1 reads through to the old single VstParams when its own value is missing (SlotParams), so a
               write has to merge into that same base. Merging into nothing dropped the values an older build had saved. */
            string? baseText = k.GetValue("VstParams" + (slot + 1)) as string;
            if (string.IsNullOrEmpty(baseText) && slot == 0) baseText = k.GetValue("VstParams") as string;
            string merged = MergeParamsText(baseText, new[] { (index, value) });
            SetSlotStr(k, slot, "VstParams", merged, RegistryValueKind.String);
            BumpSlotSeq(k, slot, "VstParamSeq");
        });
    }

    /// <summary>A whole saved state (the plugin's own chunk and every parameter) for one slot.</summary>
    public static string? SetSlotState(int slot, string chunkBase64, IEnumerable<(int index, double value)> values)
    {
        string text = ParamsText(values);
        return Write(k =>
        {
            if (chunkBase64.Length > 0) { SetSlotStr(k, slot, "VstChunk", chunkBase64, RegistryValueKind.String); BumpSlotSeq(k, slot, "VstChunkSeq"); }
            if (text.Length > 0) { SetSlotStr(k, slot, "VstParams", text, RegistryValueKind.String); BumpSlotSeq(k, slot, "VstParamSeq"); }
        });
    }

    public static string? RefreshSlot(int slot) => Write(k => BumpSlotSeq(k, slot, "VstRefreshSeq"));

    /// <summary>1.7.3.43: the host writes its crash marker as vst-crash.txt for slot 1 and vst-crash-N.txt for the other
    /// three (apo/MicTuneVstHost.c, CrashFile), so clearing slot 1's marker means the unsuffixed name. Try again and
    /// Import used to delete vst-crash-1.txt for slot 1, a file the host never writes, and left the real marker in place.</summary>
    static string SlotCrashPath(int slot) => slot == 0 ? CrashPath : Path.Combine(DataDir, "vst-crash-" + (slot + 1) + ".txt");

    public static string? TryAgainSlot(int slot)
    {
        try { string c = SlotCrashPath(slot); if (File.Exists(c)) File.Delete(c); } catch { }
        return Write(k => BumpSlotSeq(k, slot, "VstReloadSeq"));
    }

    /// <summary>Copies a plugin the user picked into the plugin folder and puts it in one slot. A 32-bit plugin is allowed
    /// here: the filter picks the 32-bit host for it by reading the file's own header.</summary>
    public static string? ImportInto(int slot, string sourcePath)
    {
        try
        {
            var fi = new FileInfo(sourcePath);
            if (!fi.Exists) return "That file was not found.";
            if (fi.Length > MaxPluginBytes) return "That file is larger than 60 MB. It is not a normal VST plugin.";
            byte[] head = new byte[1024];
            using (var fs = fi.OpenRead()) { int n = fs.Read(head, 0, head.Length); Array.Resize(ref head, n); }
            string? bad = CheckPluginAny(head);
            if (bad != null) return bad;
            string? name = SafeFileName(fi.Name);
            if (name == null) return "The file name is not usable. Rename it to something like loudmax64.dll and try again.";
            if (!Directory.Exists(DataDir)) return "Install the own mic filter first (Alt+J). The plugin folder is made by it.";
            Directory.CreateDirectory(PluginDir);
            File.Copy(fi.FullName, Path.Combine(PluginDir, name), overwrite: true);
            try { string c = SlotCrashPath(slot); if (File.Exists(c)) File.Delete(c); } catch { }
            string? err = Write(k =>
            {
                bool keep = KeepSettingsOnImport(SlotPlugin(slot), name);   // the same file name keeps that slot's saved values
                SetSlotStr(k, slot, "VstPlugin", name, RegistryValueKind.String);
                if (!keep) { DelSlotValue(k, slot, "VstParams"); DelSlotValue(k, slot, "VstChunk"); }
                var chain = ParseChain(k.GetValue("VstChain") as string).ToList();
                if (!chain.Contains(slot)) { chain.Add(slot); k.SetValue("VstChain", ChainText(chain), RegistryValueKind.String); }
                BumpSlotSeq(k, slot, "VstReloadSeq");
            });
            return err;
        }
        catch (UnauthorizedAccessException) { return "Windows would not let SoundSetup copy the plugin into C:\\ProgramData\\MicTune\\plugins. Run Install own mic filter (Alt+J) again, then retry. If the plugin is in use right now, set VST off, wait a few seconds and retry."; }
        catch (IOException ex) { return "Could not copy the plugin (" + ex.Message + "). If it is in use, set VST off, wait a few seconds and retry."; }
    }

    /// <summary>Takes a plugin out of one slot and forgets that slot's settings. The file stays while another slot uses it.</summary>
    public static string? ClearSlot(int slot)
    {
        string name = SlotPlugin(slot);
        string? err = Write(k =>
        {
            DelSlotValue(k, slot, "VstPlugin");
            DelSlotValue(k, slot, "VstParams");
            DelSlotValue(k, slot, "VstChunk");
            k.SetValue("VstChain", ChainText(ParseChain(k.GetValue("VstChain") as string).Where(x => x != slot)), RegistryValueKind.String);
            BumpSlotSeq(k, slot, "VstReloadSeq");
            // 1.7.3.34 and earlier read the old names, so the old single-plugin values go too when slot 1 is cleared.
            if (slot == 0 && Chain().Length == 0) k.SetValue("VstHostOn", 0, RegistryValueKind.DWord);
        });
        try
        {
            string n = SafeFileName(name) ?? "";
            bool used = false;
            for (int i = 0; i < 4; i++) if (i != slot && string.Equals(SafeFileName(SlotPlugin(i)) ?? "", n, StringComparison.OrdinalIgnoreCase)) used = true;
            string p = n.Length > 0 ? Path.Combine(PluginDir, n) : "";
            if (!used && p.Length > 0 && File.Exists(p)) File.Delete(p);
        }
        catch { /* in use: it is deleted by Remove again */ }
        try
        {
            File.Delete(Path.Combine(DataDir, "vst-info-" + (slot + 1) + ".txt"));
            // 1.7.3.39: slot 1's host still writes the old unsuffixed crash marker, so both names are cleared.
            File.Delete(Path.Combine(DataDir, "vst-crash-" + (slot + 1) + ".txt"));
            if (slot == 0) { File.Delete(InfoPath); File.Delete(CrashPath); }
        }
        catch { }
        return err;
    }

    /// <summary>The chain's own latency: the sum of every slot's reported delay, in milliseconds at the given rate.</summary>
    public static double ChainLatencyMs(int rate, out int[] perSlot)
    {
        perSlot = new int[4];
        int total = 0;
        if (rate <= 0) rate = 48000;
        foreach (int slot in Chain())
        {
            if (!SlotOn(slot)) continue;   // 1.7.3.39: a switched-off plugin is not in the path, so it is not in the latency
            var info = ReadInfo(slot);
            int d = info?.Delay ?? 0;
            perSlot[slot] = d;
            total += d;
        }
        return total * 1000.0 / rate;
    }

    /// <summary>Saves ONE changed parameter (merged into what is already saved).</summary>
    public static string? SetParam(int index, double value)
    {
        return Write(k =>
        {
            string merged = MergeParamsText(k.GetValue("VstParams") as string, new[] { (index, value) });
            k.SetValue("VstParams", merged, RegistryValueKind.String); k.SetValue("VstParamSeq", NextSeq(k, "VstParamSeq"), RegistryValueKind.DWord);
        });
    }

    /// <summary>The values saved in the registry (what the host applies each time it starts). Empty when nothing is saved.</summary>
    public static SortedDictionary<int, double> SavedParams()
    {
        try { using var k = Registry.LocalMachine.OpenSubKey(OwnApo.ParamsPath); return ParseParamsText(k?.GetValue("VstParams") as string); } catch { return new SortedDictionary<int, double>(); }
    }

    public static string? SetState(string chunkBase64, IEnumerable<(int index, double value)> values)
    {
        string text = ParamsText(values);
        return Write(k =>
        {
            if (chunkBase64.Length > 0) { k.SetValue("VstChunk", chunkBase64, RegistryValueKind.String); k.SetValue("VstChunkSeq", NextSeq(k, "VstChunkSeq"), RegistryValueKind.DWord); }
            if (text.Length > 0) { k.SetValue("VstParams", text, RegistryValueKind.String); k.SetValue("VstParamSeq", NextSeq(k, "VstParamSeq"), RegistryValueKind.DWord); }
        });
    }

    public static string? Refresh() => Write(k => k.SetValue("VstRefreshSeq", NextSeq(k, "VstRefreshSeq"), RegistryValueKind.DWord));

    public static string? TryAgain()
    {
        try { File.Delete(CrashPath); } catch { }
        return Write(k => k.SetValue("VstReloadSeq", NextSeq(k, "VstReloadSeq"), RegistryValueKind.DWord));
    }

    /// <summary>Copies the plugin file the user picked into the plugin folder the audio service can read, and tells the host to load it.</summary>
    public static string? Import(string sourcePath)
    {
        try
        {
            var fi = new FileInfo(sourcePath);
            if (!fi.Exists) return "That file was not found.";
            if (fi.Length > MaxPluginBytes) return "That file is larger than 60 MB. It is not a normal VST plugin.";
            byte[] head = new byte[1024];
            using (var fs = fi.OpenRead()) { int n = fs.Read(head, 0, head.Length); Array.Resize(ref head, n); }
            string? bad = CheckPlugin64(head);
            if (bad != null) return bad;
            string? name = SafeFileName(fi.Name);
            if (name == null) return "The file name is not usable. Rename it to something like loudmax64.dll and try again.";
            if (!Directory.Exists(DataDir)) return "Install the own mic filter first (Alt+J). The plugin folder is made by it.";
            Directory.CreateDirectory(PluginDir);
            string dest = Path.Combine(PluginDir, name);
            File.Copy(fi.FullName, dest, overwrite: true);
            try { File.Delete(CrashPath); } catch { }
            return Write(k =>
            {
                bool keep = KeepSettingsOnImport(k.GetValue("VstPlugin") as string, name);   // 1.7.0.2: same file name keeps the saved values
                k.SetValue("VstPlugin", name, RegistryValueKind.String);
                if (!keep) { k.DeleteValue("VstParams", false); k.DeleteValue("VstChunk", false); }
                k.SetValue("VstReloadSeq", NextSeq(k, "VstReloadSeq"), RegistryValueKind.DWord);
            });
        }
        catch (UnauthorizedAccessException) { return "Windows would not let SoundSetup copy the plugin into C:\\ProgramData\\MicTune\\plugins. Run Install own mic filter (Alt+J) again, then retry. If the plugin is in use right now, set VST off, wait a few seconds and retry."; }
        catch (IOException ex) { return "Could not copy the plugin (" + ex.Message + "). If it is in use, set VST off, wait a few seconds and retry."; }
    }

    public static string? RemovePlugin()
    {
        string file = PluginFile();
        string? err = Write(k => { k.DeleteValue("VstPlugin", false); k.DeleteValue("VstParams", false); k.DeleteValue("VstChunk", false); k.SetValue("VstHostOn", 0, RegistryValueKind.DWord); k.SetValue("VstReloadSeq", NextSeq(k, "VstReloadSeq"), RegistryValueKind.DWord); });
        try { string n = SafeFileName(file) ?? ""; if (n.Length > 0) { string p = Path.Combine(PluginDir, n); if (File.Exists(p)) File.Delete(p); } } catch { /* in use: it is deleted later by Remove again */ }
        try { File.Delete(CrashPath); File.Delete(InfoPath); } catch { }
        return err;
    }
}
