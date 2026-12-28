using System.Text.Json;

namespace SoundSetup;

/// <summary>How the two microphone channels become one.</summary>
public enum MonoMode
{
    MixBoth = 0,
    LeftOnly = 1,
    RightOnly = 2,
    MixInvertRight = 3,
    /// <summary>Clearest sound: the Test measures both channels and picks one channel, or a time-aligned mix.</summary>
    BestQuality = 4,
}

/// <summary>Where the mono conversion happens.</summary>
public enum Method
{
    /// <summary>Inside Windows through SoundSetup's own mic filter (an audio processing object). Every app gets the fixed microphone directly. Stored as 0 since the Equalizer APO days.</summary>
    OwnFilter = 0,
    /// <summary>This app captures the mic and plays the mono sound into a virtual cable.</summary>
    VirtualCable = 1,
}

public sealed class Settings
{
    public string? DeviceId { get; set; }
    public string? CableDeviceId { get; set; }
    public MonoMode Mode { get; set; } = MonoMode.BestQuality;
    public int GainPercent { get; set; } = 100;
    public Method Method { get; set; } = Method.OwnFilter;
    public bool Enabled { get; set; } = true;
    /// <summary>Kept only so old settings files still load. Since 1.6.1 there is no system-wide hotkey and nothing reads this.</summary>
    public bool HotkeyEnabled { get; set; } = true;

    // 1.7.1.0: microphone mute hotkey (system-wide, default mic only), how it speaks, and optional silent start with Windows.
    /// <summary>Windows modifier flags (Alt 1, Ctrl 2, Shift 4, Win 8). Default Ctrl+Alt.</summary>
    public int MuteHotkeyMods { get; set; } = Hotkeys.DefaultMods;
    /// <summary>Windows virtual-key code. Default F10 (0x79), so the default hotkey is Ctrl+Alt+F10.</summary>
    public int MuteHotkeyKey { get; set; } = Hotkeys.DefaultKey;

    // 1.7.3.6: the four volume keys, saved the same way as the mute key, so a choice survives a restart.
    /// <summary>Windows modifier flags for the app-volume keys. Default Windows (Win+F3 louder, Win+F2 quieter).</summary>
    public int AppVolumeUpMods { get; set; } = Hotkeys.Win;
    public int AppVolumeUpKey { get; set; } = 0x72;   // F3
    public int AppVolumeDownMods { get; set; } = Hotkeys.Win;
    public int AppVolumeDownKey { get; set; } = 0x71; // F2
    /// <summary>Windows modifier flags for the main-volume keys. Default Windows+Ctrl (Ctrl+Win+F3 louder, Ctrl+Win+F2 quieter).</summary>
    public int MainVolumeUpMods { get; set; } = Hotkeys.Win | Hotkeys.Ctrl;
    public int MainVolumeUpKey { get; set; } = 0x72;  // F3
    public int MainVolumeDownMods { get; set; } = Hotkeys.Win | Hotkeys.Ctrl;
    public int MainVolumeDownKey { get; set; } = 0x71; // F2

    /// <summary>The saved combination for one of the five actions.</summary>
    public (int Mods, int Vk) Hotkey(HotkeyAction action) => action switch
    {
        HotkeyAction.MuteMic => (MuteHotkeyMods, MuteHotkeyKey),
        HotkeyAction.AppVolumeUp => (AppVolumeUpMods, AppVolumeUpKey),
        HotkeyAction.AppVolumeDown => (AppVolumeDownMods, AppVolumeDownKey),
        HotkeyAction.MainVolumeUp => (MainVolumeUpMods, MainVolumeUpKey),
        HotkeyAction.MainVolumeDown => (MainVolumeDownMods, MainVolumeDownKey),
        _ => (Hotkeys.DefaultMods, Hotkeys.DefaultKey),
    };

    /// <summary>Saves one action's combination.</summary>
    public void SetHotkey(HotkeyAction action, int mods, int vk)
    {
        switch (action)
        {
            case HotkeyAction.MuteMic: MuteHotkeyMods = mods; MuteHotkeyKey = vk; break;
            case HotkeyAction.AppVolumeUp: AppVolumeUpMods = mods; AppVolumeUpKey = vk; break;
            case HotkeyAction.AppVolumeDown: AppVolumeDownMods = mods; AppVolumeDownKey = vk; break;
            case HotkeyAction.MainVolumeUp: MainVolumeUpMods = mods; MainVolumeUpKey = vk; break;
            case HotkeyAction.MainVolumeDown: MainVolumeDownMods = mods; MainVolumeDownKey = vk; break;
        }
    }
    /// <summary>1.7.3.13: say the new device when the Windows default output or default microphone changes. On by default.</summary>
    public bool SayDeviceChanges { get; set; } = true;

    /// <summary>Say the mute cue through NVDA or JAWS when one is running; otherwise a Windows voice, otherwise a beep.</summary>
    public bool SpeakViaScreenReader { get; set; } = true;
    /// <summary>Description of the Windows (SAPI) voice to use when no screen reader speaks; null means the Windows default voice.</summary>
    public string? SapiVoice { get; set; }
    /// <summary>Start SoundSetup with Windows, hidden in the tray (a Run entry for the current user).</summary>
    public bool StartWithWindows { get; set; } = true;

    // What the last Test picked for Best quality.
    public double BestWeightLeft { get; set; } = 0.5;
    public double BestWeightRight { get; set; } = 0.5;
    public int BestDelayLeftUs { get; set; }
    public int BestDelayRightUs { get; set; }
    public bool BestTested { get; set; }
    public string? BestForDeviceId { get; set; }

    // Equalizer and compressor (1.1.0). They run after the mono step.
    public EqPreset EqPreset { get; set; } = EqPreset.Natural;
    public int EqLowCutHz { get; set; }
    public double EqBassDb { get; set; }
    public double EqLowMidDb { get; set; }
    public double EqPresenceDb { get; set; }
    public double EqTrebleDb { get; set; }
    public double EqPreampDb { get; set; }
    public CompPreset CompPreset { get; set; } = CompPreset.Off;
    public double CompThresholdDb { get; set; } = -22;
    public double CompRatio { get; set; } = 3;
    public double CompAttackMs { get; set; } = 10;
    public double CompReleaseMs { get; set; } = 150;
    public double CompMakeupDb { get; set; } = 4;

    // S-boost (1.2.3). The defaults are what 1.2.2 always did: on, +6 dB at 6 kHz.
    public SBoostPreset SBoostPreset { get; set; } = SBoostPreset.Normal;
    public double SBoostDb { get; set; } = 6;
    public int SBoostFreqHz { get; set; } = 6000;
    public double SBoostSensDb { get; set; } = -18;
    public double SBoostReleaseMs { get; set; } = 35;

    // 1.7.3.27: his own presets, saved with everything else, so they are in the list again after an update.
    public List<SavedPreset> SavedPresets { get; set; } = new();

    /// <summary>Saves these values under a name. A name already in the list is replaced, so saving twice does not pile up copies.</summary>
    public SavedPreset SavePreset(string name, EnhanceParams values)
    {
        var clean = SavedPreset.CleanName(name);
        var p = new SavedPreset { Name = clean, Values = values };
        SavedPresets ??= new();
        int at = SavedPresets.FindIndex(s => string.Equals(s.Name, clean, StringComparison.OrdinalIgnoreCase));
        if (at >= 0) SavedPresets[at] = p; else SavedPresets.Add(p);
        return p;
    }

    /// <summary>True when a preset with this name was removed.</summary>
    public bool DeletePreset(string name)
    {
        SavedPresets ??= new();
        return SavedPresets.RemoveAll(s => string.Equals(s.Name, SavedPreset.CleanName(name), StringComparison.OrdinalIgnoreCase)) > 0;
    }

    /// <summary>The preset with this name, or null.</summary>
    public SavedPreset? FindPreset(string name) =>
        (SavedPresets ?? new()).FirstOrDefault(s => string.Equals(s.Name, SavedPreset.CleanName(name), StringComparison.OrdinalIgnoreCase));

    // Voice clean-up (1.3.0): high-pass, de-click, noise reduction, noise gate and a final limiter. Voice is the default.
    public VoicePreset VoicePreset { get; set; } = VoicePreset.Voice;
    public int VoiceHighPassHz { get; set; } = 50;
    public double VoiceNoiseDb { get; set; } = 6;
    public bool VoiceGateOn { get; set; } = true;
    public double VoiceGateDb { get; set; } = -52;
    public double VoiceGateRangeDb { get; set; } = 15;
    public bool VoiceDeClick { get; set; } = true;
    public bool VoiceLimiter { get; set; } = true;

    /// <summary>
    /// 1.7.3.49: the built-in neural noise suppressor (RNNoise, compiled into the filter) instead of the spectral noise
    /// reducer above. Off by default, so an upgrade sounds exactly as it did. The filter takes the two as one or the
    /// other, never both: with this on, VoiceNoiseDb is not used.
    /// </summary>
    /// <summary>1.7.3.51: how much of the original signal the neural stage mixes back under the model's output, in
    /// percent. 0 is the model alone, which is the default.</summary>
    public int VoiceNeuralMix { get; set; }

    /// <summary>1.7.3.51: when these settings were last written, in Unix seconds. The per-microphone profile carries the
    /// same stamp, and the newer of the two wins, so a stale profile cannot overwrite newer work.</summary>
    public long SavedUnix { get; set; }

    public bool VoiceNeural { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public VoiceParams Voice
    {
        get => new VoiceParams(VoicePreset, VoiceHighPassHz, VoiceNoiseDb, VoiceGateOn, VoiceGateDb, VoiceGateRangeDb, VoiceDeClick, VoiceLimiter).Clamped();
        set
        {
            var v = value.Clamped();
            VoicePreset = v.Preset; VoiceHighPassHz = v.HighPassHz; VoiceNoiseDb = v.NoiseReductionDb; VoiceGateOn = v.GateOn;
            VoiceGateDb = v.GateDb; VoiceGateRangeDb = v.GateRangeDb; VoiceDeClick = v.DeClick; VoiceLimiter = v.Limiter;
        }
    }

    // Mains hum (1.7.3.22; the filter cancels it adaptively since 1.7.3.25). Off by default: a fresh install must not
    // sound different from before. 60 Hz is the mains frequency where he lives; 50 Hz is offered for everywhere that uses it.
    public bool HumOn { get; set; }
    public int HumBaseHz { get; set; } = 60;

    // Auto-update from GitHub Releases (1.2.0).
    public bool AutoCheckUpdates { get; set; } = true;
    public DateTime? LastUpdateCheckUtc { get; set; }
    /// <summary>The version the user answered Later to, and when. Automatic checks do not ask about it again for a day.</summary>
    public string? LaterVersion { get; set; }
    public DateTime? LaterUtc { get; set; }

    /// <summary>Kept only so old settings files still load. Since 1.6.2 nothing reads it.</summary>
    public string? StartupChoiceStamp { get; set; }

    public EnhanceParams Enhance
    {
        get => new EnhanceParams(EqPreset, EqLowCutHz, EqBassDb, EqLowMidDb, EqPresenceDb, EqTrebleDb, EqPreampDb,
            CompPreset, CompThresholdDb, CompRatio, CompAttackMs, CompReleaseMs, CompMakeupDb,
            SBoostPreset, SBoostDb, SBoostFreqHz, SBoostSensDb, SBoostReleaseMs).Clamped();
        set
        {
            var e = value.Clamped();
            EqPreset = e.Eq; EqLowCutHz = e.LowCutHz; EqBassDb = e.BassDb; EqLowMidDb = e.LowMidDb;
            EqPresenceDb = e.PresenceDb; EqTrebleDb = e.TrebleDb; EqPreampDb = e.PreampDb;
            CompPreset = e.Comp; CompThresholdDb = e.ThresholdDb; CompRatio = e.Ratio; CompAttackMs = e.AttackMs;
            CompReleaseMs = e.ReleaseMs; CompMakeupDb = e.MakeupDb;
            SBoostPreset = e.SBoost; SBoostDb = e.SBoostDb; SBoostFreqHz = e.SBoostFreqHz; SBoostSensDb = e.SBoostSensDb; SBoostReleaseMs = e.SBoostReleaseMs;
        }
    }

    /// <summary>2 since 1.0.2, 3 since 1.1.0. Older settings files read as 0.</summary>
    public int SettingsVersion { get; set; }

    /// <summary>
    /// 1.7.3.30: the weights belong to the microphone they were measured on. After a microphone change they used to be
    /// carried over, and the hint claimed they worked like Mix both, which is only true of the untouched defaults. Now a
    /// different microphone reads as untested, so Best quality falls back to the plain mix until Test has run on it.
    /// </summary>
    public BestParams Best => BestTested && BestForDeviceId != null && BestForDeviceId == DeviceId
        ? new BestParams(BestWeightLeft, BestWeightRight, BestDelayLeftUs, BestDelayRightUs, true)
        : BestParams.Untested;

    public void SetBest(BestParams b, string? deviceId)
    {
        BestWeightLeft = b.WeightLeft; BestWeightRight = b.WeightRight;
        BestDelayLeftUs = b.DelayLeftUs; BestDelayRightUs = b.DelayRightUs;
        BestTested = b.Tested; BestForDeviceId = deviceId;
    }

    /// <summary>
    /// 1.0.2: Mix both channels was the default and is what sounded muddy. Settings that still have it move to
    /// Best quality, which sounds exactly like Mix both until the Test has run, so nothing changes by surprise.
    /// Returns true when something was moved.
    /// </summary>
    public bool Upgrade()
    {
        bool moved = false;
        if (SettingsVersion < 2)
        {
            moved = Mode == MonoMode.MixBoth;
            if (moved) Mode = MonoMode.BestQuality;
        }
        if (SettingsVersion < 3) { SettingsVersion = 3; FirstRunOf110 = true; }
        if (SettingsVersion < 4)
        {
            SettingsVersion = 4;
            // 1.7.3.23: the voice presets cut too much of the low end on a real voice (lost bass, congested). Saved values that are
            // still exactly the old preset numbers move to the gentler ones and say so once; anything set by hand stays as it is.
            var was = VoiceParams.Previous(VoicePreset);
            if (was != null && VoiceHighPassHz == was.HighPassHz && Math.Abs(VoiceNoiseDb - was.NoiseReductionDb) < 0.01)
            {
                var now = VoiceParams.Of(VoicePreset);
                VoiceHighPassHz = now.HighPassHz;
                VoiceNoiseDb = now.NoiseReductionDb;
                VoiceLowEndFix = true;
            }
        }
        if (SettingsVersion < 5)
        {
            SettingsVersion = 5;
            // 1.7.3.27: no equalizer preset brings a low cut any more (the voice clean-up's high-pass is the only one).
            // A saved low cut that is exactly what a preset used to bring, on that preset's own band values, was never his
            // choice, so it goes and the window says so once. A low cut he set himself, or on bands he set himself, stays.
            if (EqLowCutHz != 0 && EnhanceParams.OldPresetLowCutFor(EqBassDb, EqLowMidDb, EqPresenceDb, EqTrebleDb, EqPreampDb) is int wasCut && wasCut == EqLowCutHz)
            {
                EqLowCutHz = 0;
                LowCutPresetFix = true;
            }
        }
        return moved;
    }

    /// <summary>True only while this run is the first one of 1.1.0 (not saved).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool FirstRunOf110 { get; private set; }

    /// <summary>1.7.3.23: true only on the run where the gentler voice clean-up replaced the old preset numbers (not saved).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool VoiceLowEndFix { get; private set; }

    /// <summary>1.7.3.27: true only on the run where a preset's low cut was taken out of a saved setting (not saved).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool LowCutPresetFix { get; private set; }

    public const int CurrentVersion = 5;

    public static string Folder => FolderOverride ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SoundSetup");

    /// <summary>1.7.3.29: the tests point the settings file at a folder of their own. The app never sets this.</summary>
    public static string? FolderOverride;

    static string FilePath => Path.Combine(Folder, "settings.json");
    /// <summary>Written first, then swapped in, so a half-written file can never be the one that is read.</summary>
    static string TempPath => Path.Combine(Folder, "settings.tmp");
    /// <summary>The last file that read cleanly. A bad write cannot take out both.</summary>
    static string BackupPath => Path.Combine(Folder, "settings.bak.json");
    /// <summary>The file that would not read, kept so nothing is thrown away without a trace.</summary>
    public static string BadPath => Path.Combine(Folder, "settings.bad.json");

    /// <summary>Where Mono Mic (1.0.0 to 1.1.1, the old name) kept its settings.</summary>
    public static string LegacyFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MonoMic");

    /// <summary>True when this start copied the settings over from Mono Mic (not saved).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool MovedFromMonoMic { get; private set; }

    /// <summary>1.7.3.9: the folder the app used under its old name, MicTune, before the rename to SoundSetup.</summary>
    public static string RenamedFromFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MicTune");

    /// <summary>True when this start copied a MicTune settings file over to the SoundSetup folder.</summary>
    public bool MovedFromMicTune { get; private set; }

    /// <summary>
    /// First start of SoundSetup after Mono Mic: copy %APPDATA%\MonoMic\settings.json to %APPDATA%\SoundSetup once.
    /// The old file stays where it is, so going back to Mono Mic would still work.
    /// </summary>
    /// <summary>Copies settings.json from an older folder once, when the new folder has none. True when it copied.</summary>
    public static bool MigrateFrom(string legacyFolder, string newFolder)
    {
        try
        {
            if (Directory.Exists(newFolder) && File.Exists(Path.Combine(newFolder, "settings.json"))) return false;
            string dst = Path.Combine(newFolder, "settings.json"), src = Path.Combine(legacyFolder, "settings.json");
            if (File.Exists(dst) || !File.Exists(src)) return false;
            Directory.CreateDirectory(newFolder);
            File.Copy(src, dst);
            return true;
        }
        catch { return false; }
    }

    public static bool MigrateFromMonoMic(string newFolder, string legacyFolder)
    {
        try
        {
            string dst = Path.Combine(newFolder, "settings.json"), src = Path.Combine(legacyFolder, "settings.json");
            if (File.Exists(dst) || !File.Exists(src)) return false;
            Directory.CreateDirectory(newFolder);
            File.Copy(src, dst);
            return true;
        }
        catch { return false; }
    }

    public static Settings Load()
    {
        // 1.7.3.9: the product is called SoundSetup. A settings file from MicTune is copied over once, before the
        // older Mono Mic fallback, so his keys, mute setting, devices and everything else come along.
        bool renamed = MigrateFrom(RenamedFromFolder, Folder);
        bool moved = MigrateFromMonoMic(Folder, LegacyFolder);
        var s = LoadFile();
        s.MovedFromMicTune = renamed;
        s.MovedFromMonoMic = moved;
        return s;
    }

    /// <summary>
    /// 1.7.3.29: a settings file that does not read used to become a fresh set of defaults in silence, and the next save
    /// wrote over it: every device, key and preset gone without a word. Now the bad file is kept as settings.bad.json, the
    /// last good copy is tried next, and either way the window says one plain line at the next start.
    /// </summary>
    static Settings LoadFile()
    {
        if (!File.Exists(FilePath)) return new Settings { SettingsVersion = CurrentVersion };
        try
        {
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath))
                ?? throw new InvalidDataException("the settings file read as nothing");
        }
        catch
        {
            try { File.Copy(FilePath, BadPath, overwrite: true); } catch { }
            if (File.Exists(BackupPath))
            {
                try
                {
                    var good = JsonSerializer.Deserialize<Settings>(File.ReadAllText(BackupPath));
                    if (good != null) { good.SettingsRecoveredFromBackup = true; return good; }
                }
                catch { }
            }
            return new Settings { SettingsVersion = CurrentVersion, SettingsWereReset = true };
        }
    }

    /// <summary>1.7.3.29: true when the file would not read and the last good copy was used instead (not saved).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool SettingsRecoveredFromBackup { get; set; }

    /// <summary>1.7.3.29: true when the file would not read and there was no good copy, so defaults are in use (not saved).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool SettingsWereReset { get; set; }

    /// <summary>
    /// 1.7.3.29: write a temp file, then swap it in, keeping the previous good file as settings.bak.json. File.Replace
    /// either swaps or leaves both files as they were, so a write that fails half way cannot leave a broken settings file
    /// behind; the fallback rename does the same thing on a filesystem that has no replace.
    /// </summary>
    /// 1.7.3.59: true when the file was really written. A full disk, an antivirus lock or a permissions change used to
    /// lose every change silently while the window said "Mono on" (review finding 4). Callers say it once.
    public bool Save()
    {
        /* 1.7.3.53: the stamp is kept as information only. Which microphone the settings belong to is decided by
           DeviceId (ProfileMap.LoadProfile), because a timestamp cannot: this line runs on every save. */
        SavedUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(TempPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            if (!File.Exists(FilePath)) { File.Move(TempPath, FilePath); return true; }
            try { File.Replace(TempPath, FilePath, BackupPath, ignoreMetadataErrors: true); }
            catch { File.Move(TempPath, FilePath, overwrite: true); }
            return true;
        }
        catch
        {
            /* 1.7.3.59: say it once, in the window's own words, instead of losing every change in silence (review finding 4). */
            if (!saidSaveFailure) { saidSaveFailure = true; try { SaveFailed?.Invoke(SaveFailedText); } catch { } }
            return false;
        }
    }

    /// <summary>1.7.3.59: what the window says the first time a save fails.</summary>
    public const string SaveFailedText = "Your settings could not be saved. The disk may be full, or another program is holding the file.";

    /// <summary>1.7.3.59: set by the window; called at most once per run.</summary>
    public static Action<string>? SaveFailed;
    static bool saidSaveFailure;
}
