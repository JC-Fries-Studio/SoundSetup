namespace SoundSetup;

static class Program
{
    const string MutexName = "JCFriesStudio.MicTune.SingleInstance";
    public const string ShowEventName = "JCFriesStudio.MicTune.Show";

    [STAThread]
    static int Main(string[] args)
    {
        // 1.7.2.0: the very first thing, so start.log shows the process began even if it dies later.
        if (args.Length == 0 || !args[0].StartsWith("--apo") && !args[0].StartsWith("--ownapo") && !args[0].StartsWith("--migrate"))
            Startup.Log("process started, args: " + (args.Length == 0 ? "(none)" : string.Join(" ", args.Where(a => a == "--tray" || a == "--autostart"))));
        AppDomain.CurrentDomain.UnhandledException += (s, e) => Startup.Log("UNHANDLED " + e.ExceptionObject);

        // Elevated helper calls (the app starts itself with administrator rights for the one-time setup).
        if (args.Length >= 1 && args[0] == "--apo-setup" && args.Length >= 6)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var best = BestParams.Untested;
            if (args.Length >= 11)
                best = new BestParams(double.Parse(args[5], inv), double.Parse(args[6], inv), int.Parse(args[7]), int.Parse(args[8]), args[9] == "1");
            return ApoSetup.ElevatedSetup(args[1], (MonoMode)int.Parse(args[2]), int.Parse(args[3]), args[4] == "1", best, args[^1]);
        }
        // Run by the installer (already administrator): bring an existing Equalizer APO setup up to this version.
        if (args.Length >= 1 && args[0] == "--apo-refresh")
        {
            return ApoSetup.ElevatedRefresh();
        }
        // Run by the installer (already administrator): move a Mono Mic (old name) setup over to SoundSetup.
        if (args.Length >= 1 && args[0] == "--migrate-monomic")
        {
            return ApoSetup.ElevatedMigrateFromMonoMic(args.Length >= 2 ? args[1] : null);
        }
        if (args.Length >= 2 && args[0] == "--apo-remove")
        {
            return ApoSetup.ElevatedRemove(args[1]);
        }

        if (args.Length >= 1 && args[0] == "--ownapo-refresh-recovery") return OwnApo.ElevatedRefreshRecovery();

        // 1.7.3.15: Setup moved the program to another folder; the filter's COM registration follows it.
        if (args.Length >= 2 && args[0] == "--ownapo-repoint") return OwnApo.ElevatedRepoint(args[1]);

        if (args.Length >= 10 && args[0] == "--ownapo-install")
        {
            var vp = new VoiceParams(args[2] == "1" ? VoicePreset.Custom : VoicePreset.Off, int.Parse(args[3]), int.Parse(args[4]) / 10.0,
                args[5] == "1", int.Parse(args[6]) / 10.0, int.Parse(args[7]) / 10.0, args[8] == "1", true);
            return OwnApo.ElevatedInstall(args[1], vp, args[^1]);
        }
        if (args.Length >= 2 && args[0] == "--ownapo-remove")
        {
            return OwnApo.ElevatedRemove(args[1]);
        }

        bool isAuto = args.Contains("--autostart");
        // 1.7.2.0: the scheduled task and the Run entry can both start SoundSetup at sign-in. The second one leaves quietly, and the window
        // is never raised for it. An autostart also leaves when the user turned "Start SoundSetup with Windows" off.
        if (isAuto && !Settings.Load().StartWithWindows) { Startup.Log("autostart ignored: Start with Windows is off"); return 0; }
        /* 1.7.3.59: the event that brings the first window up is created HERE, before the mutex check. It used to be created
           in MainForm.StartShowListener, which runs after Settings.Load and the layout, so a second launch inside that
           window found no event, swallowed the failure and exited in silence (review finding 8). */
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        using var mutex = new Mutex(true, MutexName, out bool first);
        if (!first)
        {
            if (isAuto) { Startup.Log("autostart: SoundSetup already running, this copy exits"); return 0; }
            // Already running (maybe in the tray): bring that window up instead of starting twice.
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
            return 0;
        }

        /* 1.7.3.59: after an install whose audio service did not come back, the window comes up even if it was hidden
           before, because the only way to tell him what happened is the window and its speech (review item N6). */
        bool startInTray = args.Contains("--tray") && !OwnApo.ServiceDownNoteExists();
        bool autoStarted = args.Contains("--autostart");
        // Started by Windows at sign-in, the current folder is not SoundSetup's folder. Make it so.
        try { var dir = Path.GetDirectoryName(Environment.ProcessPath); if (!string.IsNullOrEmpty(dir)) Environment.CurrentDirectory = dir; } catch { }
        // Opened again by the installer after an update: come back the way it was (in the tray or with the window).
        var updated = Updater.TakePending();
        if (updated != null) startInTray = updated.Tray;
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(startInTray, updated, autoStarted));
        return 0;
    }
}
