namespace SoundSetup;

/// <summary>
/// 1.7.3.5: the volume keys. Plain data and maths only (no Windows, no NAudio), so the percent step and the
/// session choice can be tested on any machine.
///
/// Keys: Win+F3 louder and Win+F2 quieter for the app in front; Ctrl+Win+F3 and Ctrl+Win+F2 for the main output.
/// One percent per press, and every press is spoken, because the sound is the only feedback a blind user gets.
/// </summary>
public static class VolumeKeys
{
    public const int Ctrl = 2, Win = 8;

    /// <summary>Percent moved by one press. One, as asked: fine enough to land on a wanted level.</summary>
    public const int Step = 1;

    // F2 is 0x71, F3 is 0x72 (Windows virtual-key codes).
    public const int VkDown = 0x71, VkUp = 0x72;

    public const int AppMods = Win;              // Win+F3 / Win+F2: the app in front
    public const int MainMods = Win | Ctrl;      // Ctrl+Win+F3 / Ctrl+Win+F2: the default playback device

    public const string AppKeys = "Windows+F3 and Windows+F2";
    public const string MainKeys = "Ctrl+Windows+F3 and Ctrl+Windows+F2";

    /// <summary>The new percent after one press, kept between 0 and 100.</summary>
    public static int Next(int current, int delta) => Math.Clamp(current + delta, 0, 100);

    /// <summary>What is spoken after a change, for example "Chrome 70 percent".</summary>
    public static string Say(string name, int percent) => name + " " + percent + " percent";

    /// <summary>What is spoken when the app in front has no audio session at all.</summary>
    public static string SayNoAudio(string name) => name + " is not playing any audio";

    /// <summary>What is spoken when the main output has no device to change.</summary>
    public const string NoOutput = "There is no playback device";

    /// <summary>What is spoken when a key could not be registered, naming the keys another program holds.</summary>
    public static string SayBusy(string keys) =>
        "The volume keys " + keys + " could not be set, because another program uses them";

    /// <summary>A short name for what is spoken: the process name with its first letter capitalized ("chrome" becomes "Chrome").</summary>
    public static string Name(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return "The app";
        string n = processName.Trim();
        // 1.7.3.58: drop a trailing ".exe" only. 1.7.3.6 cut at the FIRST dot, so a packaged app whose image is dotted
        // ("Telegram.Desktop") was announced as "Telegram", which names the wrong app. A dotted name is now spoken whole.
        if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n[..^4];
        if (n.Length == 0) return "The app";
        return char.ToUpperInvariant(n[0]) + n[1..];
    }

    /// <summary>One audio session, as much of it as the choice needs: which process it belongs to, that process's
    /// image name, and whether it is running.</summary>
    /// <summary>1.7.3.34: Instance is the session's instance identifier as Windows reports it. For a desktop app it
    /// starts with the process id; for a packaged (Store) app it starts with the package family name, and the process id
    /// is 0, which is why such an app was never found before.</summary>
    public readonly record struct Session(int ProcessId, string Name, bool Active, string Instance = "");

    /// <summary>
    /// Which session belongs to the app in front, or -1 when it has none (that is the "not playing any audio" case).
    ///
    /// Matching is by process id first and by image name second, because a Chromium browser (Chrome, Edge, Brave) plays
    /// audio from a helper process: the window belongs to chrome.exe, and the session belongs to a different chrome.exe
    /// with another pid. The image name is the same, so the session is still found.
    ///
    /// A running session always wins over a silent one from the same app. Session 0 (system sounds) has no name and is
    /// never matched, because it belongs to no window.
    /// </summary>
    public static int PickSession(int processId, string? processName, IReadOnlyList<Session> sessions, string? packageFamily = null)
    {
        var all = PickSessions(processId, processName, sessions, packageFamily);
        return all.Count > 0 ? all[0] : -1;
    }

    /// <summary>1.7.3.38: whether the cached device list can still be used: recent enough, and the default output device
    /// has not changed under it (plugging in a headset makes it default, and the app in front may be playing there).</summary>
    public static bool CacheUsable(long nowMs, long builtAtMs, string defaultNow, string defaultThen, long ttlMs)
        => builtAtMs != 0 && nowMs - builtAtMs <= ttlMs && defaultNow.Length > 0
           && string.Equals(defaultNow, defaultThen, StringComparison.OrdinalIgnoreCase);

    /// <summary>1.7.3.38: whether the walk can stop after this device. It can when something was turned and this was the
    /// default output device, which is where an app almost always plays. Found on another device, the walk carries on, so
    /// an app playing to a headset that is not the default is still found on every device that has it.</summary>
    public static bool StopAfterDevice(bool turnedSomething, bool isDefault) => turnedSomething && isDefault;

    /// <summary>1.7.3.38: the default output device first, then the rest in the order Windows lists them.</summary>
    public static List<int> DeviceOrder(IReadOnlyList<string> ids, string defaultId)
    {
        var order = new List<int>();
        for (int i = 0; i < ids.Count; i++) if (string.Equals(ids[i], defaultId, StringComparison.OrdinalIgnoreCase)) order.Add(i);
        for (int i = 0; i < ids.Count; i++) if (!string.Equals(ids[i], defaultId, StringComparison.OrdinalIgnoreCase)) order.Add(i);
        return order;
    }

    /// <summary>1.7.3.40: may a cached process identity be used? It must be younger than the time it is kept for, and
    /// either younger than the fresh window or still the same process (same start time), because process ids are reused.</summary>
    public static bool CacheTrusted(long nowMs, long cachedAtMs, long freshMs, bool sameProcess)
        => nowMs - cachedAtMs <= freshMs || sameProcess;

    /// <summary>1.7.3.38: whether this press is worth a line in the health log. Writing the survey to disk on every press
    /// cost more than the survey itself and it sat on the path where he waits for the volume to move, so a normal press is
    /// logged at most once every <paramref name="everyMs"/>, and a press that found nothing or was slow is always logged.</summary>
    public static bool ShouldNoteVolume(long nowMs, long lastMs, bool foundSomething, double tookMs, long everyMs, double slowMs = 25)
        => !foundSomething || tookMs > slowMs || lastMs == 0 || nowMs - lastMs >= everyMs;

    /// <summary>
    /// 1.7.3.34: every session that belongs to the app in front, the running ones first. This is what lets an app that
    /// plays through more than one session have all of them turned, and it is where a packaged app is found: Windows
    /// reports its session with process id 0 and puts the package family name in the instance identifier instead, so
    /// matching by pid or image name alone could never reach it (that is why the volume keys did nothing in Unigram).
    ///
    /// A running session still wins: when the app has both a silent and a running session, only the running ones are
    /// returned, so a stray helper session is not moved as well. When none of them is running, the best silent one is
    /// returned on its own, which is the old behaviour and keeps the "it is not playing anything" case working.
    /// </summary>
    public static List<int> PickSessions(int processId, string? processName, IReadOnlyList<Session> sessions, string? packageFamily = null)
    {
        var active = new List<int>();
        var silent = new List<int>();
        if (sessions == null || sessions.Count == 0) return active;
        string want = Normalize(processName);
        string wantPkg = (packageFamily ?? "").Trim();
        int byPidSilent = -1, byNameSilent = -1, byPkgSilent = -1;
        for (int i = 0; i < sessions.Count; i++)
        {
            var s = sessions[i];
            bool byPid = processId > 0 && s.ProcessId == processId;
            bool byName = want.Length > 0 && Normalize(s.Name) == want;
            bool byPkg = wantPkg.Length > 0 && PackageOf(s.Instance).Equals(wantPkg, StringComparison.OrdinalIgnoreCase);
            if (!byPid && !byName && !byPkg) continue;
            if (s.Active) { active.Add(i); continue; }
            if (byPid && byPidSilent < 0) byPidSilent = i;
            if (byName && byNameSilent < 0) byNameSilent = i;
            if (byPkg && byPkgSilent < 0) byPkgSilent = i;
        }
        if (active.Count > 0) return active;
        int pick = byPidSilent >= 0 ? byPidSilent : byNameSilent >= 0 ? byNameSilent : byPkgSilent;
        if (pick >= 0) silent.Add(pick);
        return silent;
    }

    /// <summary>1.7.3.57: the app a window in front really belongs to.
    ///
    /// A packaged (UWP) app's window belongs to ApplicationFrameHost.exe, and that host's process carries no package:
    /// its pid, its image name and its package family name all describe the host, not the app. That is what made the
    /// volume keys say "ApplicationFrameHost is not playing any audio" for Unigram. The app behind the host owns the
    /// content window inside it, so the caller looks that up and passes it in here as behindImage/behindPackage.
    ///
    /// Rules, in order: a packaged process behind the host is the app; else a packaged window process is the app; else
    /// the app behind the host is named by its own image name or the window title; else it is what the window process
    /// said, which is the desktop behaviour and is unchanged.
    /// </summary>
    /// 1.7.3.58: hostWindow is the gate. The look-through and the window title are used ONLY when the window in front
    /// belongs to a UWP host; for every other window the answer is the process's own name, exactly as before. Without
    /// that gate a desktop app was announced by its window title ("Gmail - Inbox (3) - Google Chrome"), which is both a
    /// regression and a privacy fault: it reads whatever is on his screen out loud.
    public static (string Name, string Package) Identify(string? image, string? package, string? behindImage = null,
                                                         string? behindPackage = null, string? windowTitle = null,
                                                         bool hostWindow = false)
    {
        string host = package?.Trim() ?? "";
        string behind = behindPackage?.Trim() ?? "";
        if (host.Length > 0) return (Name(image ?? ""), host);
        if (hostWindow)
        {
            if (behind.Length > 0) return (Name(behindImage ?? ""), behind);
            if (!string.IsNullOrWhiteSpace(behindImage)) return (Name(behindImage), "");
            if (!string.IsNullOrWhiteSpace(windowTitle)) return (windowTitle!.Trim(), "");
        }
        return (Name(image ?? ""), "");
    }

    /// <summary>The package family name inside a session instance identifier ("Name_publisher!App/..." gives
    /// "Name_publisher"), or "" for a desktop session, whose identifier starts with the process id instead.</summary>
    public static string PackageOf(string? instance)
    {
        if (string.IsNullOrWhiteSpace(instance)) return "";
        int bang = instance.IndexOf('!');
        if (bang <= 0) return "";
        string pkg = instance[..bang].Trim();
        int slash = pkg.LastIndexOf('/');           // some identifiers put a path before the package name
        if (slash >= 0) pkg = pkg[(slash + 1)..];
        return pkg;
    }

    /// 1.7.3.59: the same rule as Name: drop a trailing ".exe" and keep a dotted name whole. Cutting at the FIRST dot
    /// made every Microsoft.* image normalize to "microsoft", so a window in front of Microsoft.Photos matched a
    /// Microsoft.Teams session by name. 1.7.3.58 fed a packaged app's dotted image in here for the first time.
    static string Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        string n = name.Trim().ToLowerInvariant();
        if (n.EndsWith(".exe", StringComparison.Ordinal)) n = n[..^4];
        return n;
    }
}
