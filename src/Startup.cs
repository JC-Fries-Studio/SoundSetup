using Microsoft.Win32;

namespace SoundSetup;

/// <summary>
/// 1.7.1.0: optional start with Windows, silent, hidden in the tray, so the mute hotkey works right after the computer starts.
/// One value in the current user's Run key: the full path in quotes, then the switches. Windows keeps its own on/off value for each
/// Run entry (StartupApproved); it is set to "on" every time, because an old "off" value makes Windows skip the entry without a word.
/// Nothing is shown or spoken. The only trace is one line in start.log in the settings folder.
/// </summary>
public static class Startup
{
    public const string ValueName = "SoundSetup";

    /// <summary>1.7.3.9: the Run value name before the rename. The installer removes it, so the old entry cannot start a deleted exe.</summary>
    public const string OldValueName = "MicTune";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    /// <summary>"C:\Program Files\SoundSetup\SoundSetup.exe" --tray --autostart (the path always in quotes).</summary>
    public static string BuildCommand(string exePath) => "\"" + exePath.Trim().Trim('"') + "\" --tray --autostart";

    /// <summary>Windows' own value for an enabled startup entry: 12 bytes, the first one 2, the rest 0.</summary>
    public static byte[] EnabledApprovedBytes() => new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

    /// <summary>Makes the Run entry match the setting. Called at every start, so a moved install folder repairs itself.</summary>
    public static void Sync(bool enabled)
    {
        try
        {
            // The old Mono Mic name never starts with Windows any more, and neither does the name the app had
            // before the rename to SoundSetup (1.7.3.9): that entry points at a MicTune.exe that is gone.
            RemoveName("MonoMic");
            RemoveName(OldValueName);
            if (!enabled) { RemoveName(ValueName); return; }
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return;
            using (var run = Registry.CurrentUser.CreateSubKey(RunKey, writable: true))
                run?.SetValue(ValueName, BuildCommand(exe), RegistryValueKind.String);
            using (var ap = Registry.CurrentUser.CreateSubKey(ApprovedKey, writable: true))
                ap?.SetValue(ValueName, EnabledApprovedBytes(), RegistryValueKind.Binary);
        }
        catch { }
    }

    static void RemoveName(string name)
    {
        foreach (string key in new[] { RunKey, ApprovedKey })
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(key, writable: true);
                k?.DeleteValue(name, false);
            }
            catch { }
        }
    }

    /// <summary>Milliseconds since this process started (for the timing lines in start.log).</summary>
    public static long ElapsedMs()
    {
        try { using var p = System.Diagnostics.Process.GetCurrentProcess(); return (long)(DateTime.Now - p.StartTime).TotalMilliseconds; } catch { return -1; }
    }

    /// <summary>The quiet log line. Never shown to the user; only for finding out why a hotkey did not work. Keeps the last 100 lines.</summary>
    public static void Log(string line)
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            string path = Path.Combine(Settings.Folder, "start.log");
            var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
            lines.Add(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + line);
            if (lines.Count > 100) lines = lines.Skip(lines.Count - 100).ToList();
            File.WriteAllLines(path, lines);
        }
        catch { }
    }
}
