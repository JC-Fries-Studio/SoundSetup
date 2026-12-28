using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace SoundSetup;

public sealed class MainForm : Form
{
    readonly Settings settings = Settings.Load();
    readonly CableBridge bridge = new();

    bool startHidden;
    bool exiting;
    bool loading = true;
    bool upgradedMode;

    // Controls, in Tab order.
    readonly CheckBox chkEnable = new();
    readonly ComboBox cmbMic = new();
    readonly ComboBox cmbMode = new();
    readonly NumericUpDown numGain = new();
    readonly ComboBox cmbMethod = new();
    readonly ComboBox cmbCable = new();
    readonly Button btnRemove = new();
    readonly Button btnOwnInstall = new();
    readonly Button btnOwnRemove = new();
    readonly Button btnOwnInstallAll = new();
    readonly CheckBox chkSafe = new();
    readonly Button btnTest = new();
    readonly Button btnCompare = new();
    readonly ComboBox cmbEq = new();
    readonly ComboBox cmbComp = new();
    readonly ComboBox cmbSBoost = new();
    readonly ComboBox cmbHum = new();
    readonly ComboBox cmbVoice = new();
    readonly CheckBox chkNeural = new();
    readonly Button btnVoice = new();
    readonly Button btnEnhance = new();
    readonly Button btnVst = new();
    readonly Button btnCompareEnhance = new();
    readonly Button btnAbout = new();
    readonly Button btnCheckUpdates = new();
    readonly CheckBox chkAutoUpdate = new();
    readonly System.Windows.Forms.Timer updateTimer = new();
    readonly Updater.Pending? justUpdated;
    ReleaseInfo? offeredRelease;   // a newer release found while SoundSetup was in the tray, offered when the window opens
    bool updateBusy;
    readonly TextBox txtStatus = new();
    readonly Button btnHide = new();
    readonly Button btnExit = new();
    readonly Button btnHotkeys = new();
    readonly Label lblCable = new();

    readonly NotifyIcon tray = new();
    readonly ToolStripMenuItem trayToggle = new();
    readonly ToolStripMenuItem trayMute = new();

    // 1.7.1.0: microphone mute hotkey, spoken cue, start with Windows.
    readonly Button btnMuteNow = new();
    readonly CheckBox chkSpeakSr = new();
    readonly CheckBox chkSayDevice = new();
    readonly ComboBox cmbSapiVoice = new();
    readonly CheckBox chkStart = new();
    GlobalHotkey? muteHotkey;
    VolumeHotkeys? volumeHotkeys;
    bool micMuted;
    bool muteBusy;
    readonly bool autoStarted;
    int hotkeyRetries;

    // Plain data only (ID and name). Core Audio objects live on AudioThread, never on this window thread.
    List<AudioDevice> mics = new();
    List<AudioDevice> outputs = new();


    public MainForm(bool startInTray, Updater.Pending? updated = null, bool autoStart = false)
    {
        startHidden = startInTray;
        autoStarted = autoStart;
        justUpdated = updated;
        Text = "SoundSetup - JC Fries Studio";
        AutoScaleMode = AutoScaleMode.Font;
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        KeyPreview = true;

        upgradedMode = settings.Upgrade();
        if (upgradedMode) settings.Save();
        BuildLayout();
        BuildTray();
        // 1.7.2.0: the mute hotkey and the tray come first. Listing the audio devices can take seconds right after Windows starts, so when
        // SoundSetup starts hidden (autostart) that part waits until the hotkey is live and the message loop runs.
        StartMuteHotkey();
        StartVolumeHotkeys();
        // 1.7.3.13: the Windows default device, said out loud when it changes.
        DeviceWatch.DefaultChanged -= OnDefaultDeviceChanged;
        DeviceWatch.DefaultChanged += OnDefaultDeviceChanged;
        if (!startInTray) EnsureReady();

        bridge.VoiceProblem = () => { try { BeginInvoke(() => Status("Voice clean-up stopped because of an internal problem, so it is off now and plain sound goes on. Choose a voice clean-up preset again to try once more.")); } catch { } };
        // 1.7.3.30: the microphone or the cable stopped under us. Say so once, then try the cable again after a moment.
        bridge.Stopped = text => { try { BeginInvoke(() => { Status(text); ScheduleBridgeRetry(); }); } catch { } };
        StartShowListener();
    }

    bool ready;
    /// <summary>Lists the audio devices and fills the controls from the settings. Once. Runs at once for a visible start, later for a hidden one.</summary>
    void EnsureReady()
    {
        if (ready) return;
        ready = true;
        LoadDevices();
        ApplySettingsToControls();
        loading = false;
        Startup.Log($"devices listed and settings applied, {Startup.ElapsedMs()} ms after the process started");
    }

    // ---------------- Layout ----------------

    void BuildLayout()
    {
        var table = new TableLayoutPanel
        {
            ColumnCount = 2,
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 460));
        int tab = 0;

        chkEnable.Text = "&Turn on mono (Ctrl+Alt+M while this window is open)";
        chkEnable.AutoSize = true;
        chkEnable.AccessibleName = "Turn on mono";
        chkEnable.AccessibleDescription = "When checked, both microphone channels become one. When not checked, the microphone is normal stereo.";
        chkEnable.CheckedChanged += (s, e) => { if (!loading) SetEnabled(chkEnable.Checked, fromCheckbox: true); };
        AddFull(table, chkEnable, ref tab);

        AddRow(table, "&Microphone:", cmbMic, ref tab);
        cmbMic.DropDownStyle = ComboBoxStyle.DropDownList;
        cmbMic.SelectedIndexChanged += (s, e) => { if (!loading) MicChanged(); };

        AddRow(table, "Mo&de:", cmbMode, ref tab);
        cmbMode.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var m in ModeOrder) cmbMode.Items.Add(ModeName(m));
        cmbMode.AccessibleDescription = "Best quality is the clearest. Press Test once so it can measure your microphone.";
        cmbMode.SelectedIndexChanged += (s, e) => { if (!loading) StateChanged("Mode: " + cmbMode.Text + "."); };

        AddRow(table, "&Volume, percent:", numGain, ref tab);
        numGain.Minimum = 25; numGain.Maximum = 400; numGain.Increment = 10;
        numGain.AccessibleDescription = "100 is normal. Higher makes your voice louder.";
        numGain.ValueChanged += (s, e) => { if (!loading) StateChanged(null); };

        AddRow(table, "E&qualizer:", cmbEq, ref tab);
        cmbEq.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (EqPreset p in Enum.GetValues<EqPreset>()) cmbEq.Items.Add(EnhanceParams.EqName(p));
        cmbEq.AccessibleDescription = "Shapes the sound of your voice after the mono step. Natural turns it off. Clear voice is a good first try.";
        cmbEq.SelectedIndexChanged += (s, e) =>
        {
            if (loading || cmbEq.SelectedIndex < 0) return;
            var pr = (EqPreset)cmbEq.SelectedIndex;
            string m = "Equalizer: " + EnhanceParams.EqName(pr) + ".";
            if (EnhanceParams.CompanionComp(pr) is CompPreset cc) m += " Compressor: " + EnhanceParams.CompName(cc) + ".";
            ApplyEnhance(settings.Enhance.WithSoundPreset(pr), m + " " + EnhanceParams.EqPurpose(pr));
        };

        AddRow(table, "Com&pressor:", cmbComp, ref tab);
        cmbComp.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (CompPreset p in Enum.GetValues<CompPreset>()) cmbComp.Items.Add(EnhanceParams.CompName(p));
        cmbComp.AccessibleDescription = "Evens out loud and quiet parts of your voice. Medium is a good first try.";
        cmbComp.SelectedIndexChanged += (s, e) =>
        {
            if (loading || cmbComp.SelectedIndex < 0) return;
            var pr = (CompPreset)cmbComp.SelectedIndex;
            ApplyEnhance(settings.Enhance.WithCompPreset(pr), "Compressor: " + EnhanceParams.CompName(pr) + ".");
        };

        AddRow(table, "&Fix weak S (S-boost):", cmbSBoost, ref tab);
        cmbSBoost.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (SBoostPreset p in Enum.GetValues<SBoostPreset>()) cmbSBoost.Items.Add(EnhanceParams.SBoostName(p));
        cmbSBoost.AccessibleDescription = "Lifts only your S sound, and only while an S is heard. Normal is a good first try. Weak mic and Tinny mic are for a weak or thin microphone. Every value is in the settings window.";
        cmbSBoost.SelectedIndexChanged += (s, e) =>
        {
            if (loading || cmbSBoost.SelectedIndex < 0) return;
            var pr = (SBoostPreset)cmbSBoost.SelectedIndex;
            ApplyEnhance(settings.Enhance.WithSBoostPreset(pr), "S-boost: " + EnhanceParams.SBoostName(pr) + ".");
        };

        // 1.7.3.22: the mains hum control. Off by default, and its own row so a screen reader reads the name and the value.
        // 1.7.3.25: the filter now learns the hum and subtracts it instead of cutting a fixed notch, so the row says
        // what it does: on or off, and which mains frequency. The harmonics are the filter's business, not his.
        AddRow(table, "&Remove mains hum:", cmbHum, ref tab);
        cmbHum.DropDownStyle = ComboBoxStyle.DropDownList;
        cmbHum.Items.Add("Off");
        cmbHum.Items.Add("On, 60 Hz");
        cmbHum.Items.Add("On, 50 Hz");
        cmbHum.AccessibleName = "Remove mains hum";
        cmbHum.AccessibleDescription = "Takes the mains hum a microphone picks up out of your sound, and every harmonic of it up to about 1 kHz, and leaves the rest of your voice alone. It learns the hum from your own microphone and follows a mains frequency that drifts, so it still works when the hum is not exactly on the frequency. Off is the default. Choose 60 Hz where the mains is 60 Hz, like the Philippines, or 50 Hz where it is 50 Hz. Works with the own mic filter method. Diagnose shows whether it has locked on.";
        cmbHum.SelectedIndexChanged += (s, e) =>
        {
            if (loading || cmbHum.SelectedIndex < 0) return;
            settings.HumOn = cmbHum.SelectedIndex > 0;
            settings.HumBaseHz = cmbHum.SelectedIndex == 2 ? 50 : 60;
            settings.Save();
            ApplyHum();
            Status(HumCue());
        };

        AddRow(table, "Voice c&lean-up:", cmbVoice, ref tab);
        cmbVoice.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (VoicePreset p in Enum.GetValues<VoicePreset>()) cmbVoice.Items.Add(VoiceParams.Name(p));
        cmbVoice.AccessibleDescription = "Cleans your microphone before the equalizer: cuts rumble, clicks, hiss and room noise, and ends with a limiter so you never clip. Works with the own mic filter and with the Virtual cable method. Voice is a good first try.";
        cmbVoice.SelectedIndexChanged += (s, e) =>
        {
            if (loading || cmbVoice.SelectedIndex < 0) return;
            var pr = (VoicePreset)cmbVoice.SelectedIndex;
            var v = settings.Voice.WithPreset(pr);
            bool neural = settings.VoiceNeural;
            string m = "Voice clean-up: " + VoiceParams.Name(pr) + ".";
            if (neural && !VoiceParams.NeuralAllowed(v))
            {
                /* 1.7.3.51: the two cannot run together, so the clean-up wins and the box goes off. He hears why. */
                neural = false;
                m += " Neural noise removal is off now: it runs only while the voice clean-up is Off.";
            }
            ApplyVoice(v, neural, m);
        };

        /* 1.7.3.50: the neural stage's one and only control, beside the voice clean-up it belongs to (Telegram 203929438:
           put it in the main window). It is not a preset and it never rewrites his preset values: ticking it only turns
           the clean-up on when that is Off, and the filter forces the noise reduction amount to 0 while it is on, which
           is the one thing it overrides. */
        chkNeural.Text = "Neural noise removal (RNNoise)";
        chkNeural.AutoSize = true;
        chkNeural.AccessibleName = "Neural noise removal";
        chkNeural.AccessibleDescription = "Removes steady noise like a fan, a hiss or a room with a speech model built into the own mic filter, instead of the dB noise reduction. While it is ticked the noise reduction amount is 0 in the filter and in the Customize window, so two noise removers never run on one sound; the amount you set is kept and comes back when you untick this box. It overrides that one setting and nothing else: your high-pass, gate and de-click values are left as they are. It runs only while the voice clean-up is Off: with any clean-up that is on, the box refuses to stay ticked and tells you to set the voice clean-up to Off first. It never changes your preset or your values. It works only in the own mic filter, not on the virtual cable, and it adds 10 milliseconds of delay.";
        chkNeural.CheckedChanged += (s, e) =>
        {
            if (loading) return;
            bool on = chkNeural.Checked;
            /* 1.7.3.51, his rule: the neural stage runs only while the voice clean-up is Off, because any clean-up that
               is on would be a second suppressor on the same sound. So the box refuses while the clean-up is on, says
               why in one sentence that names the clean-up, and puts itself back: it never touches the preset, which is
               what 1.7.3.50 got wrong. */
            if (on && !VoiceParams.NeuralFor(settings.Voice, on))
            {
                loading = true; chkNeural.Checked = false; loading = false;
                Status("Neural noise removal stays off while the voice clean-up is on. Set Voice clean-up to Off first: the two remove noise in different ways and running both at once is what made your voice thin. Your preset and your values are unchanged.");
                Tones.Beep(false);
                return;
            }
            ApplyVoice(settings.Voice, on, on
                ? "Neural noise removal on. The voice clean-up is Off, so the neural stage is the only noise removal running, and your preset is unchanged."
                : "Neural noise removal off.");
        };
        AddFull(table, chkNeural, ref tab);

        btnVoice.Text = "Customi&ze voice clean-up...";
        btnVoice.AutoSize = true;
        btnVoice.AccessibleDescription = "Opens every voice clean-up setting: high-pass, noise reduction, noise gate, de-click and limiter. Changes are heard right away.";
        btnVoice.Click += (s, e) => OpenVoice();
        AddFull(table, btnVoice, ref tab);

        btnEnhance.Text = "&Equalizer, compressor and S-boost settings...";
        btnEnhance.AutoSize = true;
        btnEnhance.AccessibleDescription = "Opens every equalizer band, compressor and S-boost setting. Changes are heard right away.";
        btnEnhance.Click += (s, e) => OpenEnhance();
        AddFull(table, btnEnhance, ref tab);

        btnCompareEnhance.Text = "Compare equalizer, compressor and S-boost o&n and off";
        btnCompareEnhance.AutoSize = true;
        btnCompareEnhance.AccessibleDescription = "Plays your last Test twice: first mono without equalizer and compressor, then with them. It leaves out mains hum removal, so a hum you still hear is in both halves of the comparison.";
        btnCompareEnhance.Click += async (s, e) => await CompareEnhance();
        AddFull(table, btnCompareEnhance, ref tab);

        AddRow(table, "Met&hod:", cmbMethod, ref tab);
        cmbMethod.DropDownStyle = ComboBoxStyle.DropDownList;
        cmbMethod.Items.AddRange(new object[]
        {
            "Own mic filter (experimental: every app hears the fixed microphone, press Alt+J to install)",
            "Virtual cable (fallback that worked before: apps must choose CABLE Output as microphone)",
        });
        cmbMethod.SelectedIndexChanged += (s, e) => { if (!loading) MethodChanged(); };

        lblCable.Text = "&Cable to play into:";
        AddRow(table, lblCable, cmbCable, ref tab);
        cmbCable.DropDownStyle = ComboBoxStyle.DropDownList;
        cmbCable.SelectedIndexChanged += (s, e) => { if (!loading) { SaveFromControls(); RestartBridge(); } };

        btnRemove.Text = "Remove the old Equalizer APO setup made by earlier MicTune versions";
        btnRemove.AutoSize = true;
        btnRemove.AccessibleDescription = "Cleanup only. Takes SoundSetup out of Equalizer APO's config file. SoundSetup no longer needs or uses Equalizer APO. Shown only when an old setup is found.";
        btnRemove.Click += (s, e) => DoRemove();
        btnRemove.Visible = ApoSetup.SetupGuid() != null;
        AddFull(table, btnRemove, ref tab);

        btnOwnInstall.Text = "Install own mic filter (Alt+&J)";
        btnOwnInstall.AutoSize = true;
        btnOwnInstall.AccessibleDescription = "Experimental. Puts SoundSetup's own filter on the selected microphone. Needs administrator permission, saves a backup first, and refuses a microphone that another audio effect program is on. It starts in safe mode: the sound is not changed until you untick safe mode.";
        btnOwnInstall.Click += (s, e) => DoOwnInstall();
        AddFull(table, btnOwnInstall, ref tab);

        btnOwnInstallAll.Text = "Install own mic filter on all microphones (Alt+&S)";
        btnOwnInstallAll.AutoSize = true;
        btnOwnInstallAll.AccessibleDescription = "Experimental. Puts SoundSetup's own filter on every microphone that is plugged in and enabled, in one run with one audio service restart. Needs administrator permission, saves a backup of each microphone first, and skips any microphone that another audio effect program is on. Then you switch microphones with the Microphone box, with no restart.";
        btnOwnInstallAll.Click += (s, e) => DoOwnInstallAll();
        AddFull(table, btnOwnInstallAll, ref tab);

        btnOwnRemove.Text = "Remove own mic filter and restore the microphone (Alt+&Y)";
        btnOwnRemove.AutoSize = true;
        btnOwnRemove.Click += (s, e) => DoOwnRemove();
        AddFull(table, btnOwnRemove, ref tab);

        btnVst.Text = "VST plugin, experimental (Alt+&K)...";
        btnVst.AutoSize = true;
        btnVst.AccessibleDescription = "Experimental. Import your own 64-bit VST2 plugin, such as LoudMax, and send the filtered sound through it. Off by default. Needs the own mic filter.";
        btnVst.Click += (s, e) => { using var f = new VstForm(m => Status(m)); f.ShowDialog(this); };
        AddFull(table, btnVst, ref tab);

        chkSafe.Text = "Safe mode: own mic filter passes the sound through unchanged";
        chkSafe.AutoSize = true;
        chkSafe.Checked = OwnApo.GetSafeMode();
        chkSafe.CheckedChanged += (s, e) => { if (!loading) DoSafeMode(); };
        AddFull(table, chkSafe, ref tab);

        btnTest.Text = "Test: record &5 seconds, find the clearest mono, and compare";
        btnTest.AutoSize = true;
        btnTest.AccessibleDescription = "Speak for 5 seconds. SoundSetup measures both channels, picks the clearest mono for Best quality, then plays your real microphone and the mono sound one after the other.";
        btnTest.Click += async (s, e) => await DoTest();
        AddFull(table, btnTest, ref tab);

        btnCompare.Text = "Play the comparison a&gain";
        btnCompare.AutoSize = true;
        btnCompare.Enabled = false;
        btnCompare.AccessibleDescription = "Plays the last test again: first your real microphone, then the mono sound.";
        btnCompare.Click += async (s, e) => await PlayComparison();
        AddFull(table, btnCompare, ref tab);


        btnMuteNow.Text = "Mute or unmute the microphone now (Alt+&4)";
        btnMuteNow.AutoSize = true;
        btnMuteNow.AccessibleName = "Mute or unmute the microphone now";
        btnMuteNow.AccessibleDescription = "Does the same as the mute hotkey: switches the microphone chosen here off or on in Windows and says which. The Windows default recording device is left alone.";
        btnMuteNow.Click += async (s, e) => await ToggleMute();
        AddFull(table, btnMuteNow, ref tab);

        // 1.7.3.12: the mute hotkey is set in the Keyboard shortcuts window (Alt+0) and nowhere else. It used to have
        // its own two lists here as well, which meant two places to change one key.
        chkSpeakSr.Text = "Say the mute cue through the screen reader when it is running (Alt+&2)";
        chkSpeakSr.AutoSize = true;
        chkSpeakSr.AccessibleName = "Say the mute cue through the screen reader";
        chkSpeakSr.AccessibleDescription = "NVDA or JAWS says Mic muted or Mic on. If neither is running, a Windows voice says it, and if that fails, a beep.";
        chkSpeakSr.CheckedChanged += (s, e) => { if (loading) return; settings.SpeakViaScreenReader = chkSpeakSr.Checked; settings.Save(); };
        AddFull(table, chkSpeakSr, ref tab);

        // 1.7.3.13: the new setting. No letter mnemonic: every letter is already a mnemonic somewhere in this window.
        chkSayDevice.Text = "Say when the Windows default device changes";
        chkSayDevice.AutoSize = true;
        chkSayDevice.AccessibleName = "Say when the Windows default device changes";
        chkSayDevice.AccessibleDescription = "When the default output or the default microphone changes in Windows, SoundSetup says which one it is now, for example Default output: Speakers, Realtek. It uses the same voice as the other cues, also with the window minimised or in the tray. On by default.";
        chkSayDevice.CheckedChanged += (s, e) => { if (loading) return; settings.SayDeviceChanges = chkSayDevice.Checked; settings.Save(); };
        AddFull(table, chkSayDevice, ref tab);

        AddRow(table, "Windows voice for the mute cue (Alt+&3):", cmbSapiVoice, ref tab);
        cmbSapiVoice.DropDownStyle = ComboBoxStyle.DropDownList;
        cmbSapiVoice.Items.Add("Windows default voice");
        cmbSapiVoice.AccessibleDescription = "Used when no screen reader speaks the cue.";
        cmbSapiVoice.SelectedIndex = 0;
        cmbSapiVoice.SelectedIndexChanged += (s, e) =>
        {
            if (loading) return;
            settings.SapiVoice = cmbSapiVoice.SelectedIndex > 0 ? cmbSapiVoice.Text : null; settings.Save();
        };

        chkStart.Text = "Start SoundSetup with &Windows, hidden in the tray";
        chkStart.AutoSize = true;
        chkStart.AccessibleName = "Start SoundSetup with Windows";
        chkStart.AccessibleDescription = "SoundSetup starts quietly when you sign in to Windows and waits in the tray, so the mute hotkey works right away. Nothing is shown or spoken.";
        chkStart.CheckedChanged += (s, e) =>
        {
            if (loading) return;
            settings.StartWithWindows = chkStart.Checked; settings.Save();
            Startup.Sync(settings.StartWithWindows);
            Status(chkStart.Checked ? "SoundSetup will start with Windows, hidden in the tray." : "SoundSetup will not start with Windows.");
        };
        AddFull(table, chkStart, ref tab);

        chkAutoUpdate.Text = "Check for updates automat&ically (when SoundSetup starts and once a day)";
        chkAutoUpdate.AutoSize = true;
        chkAutoUpdate.AccessibleDescription = "SoundSetup asks GitHub whether a newer version is out. Nothing is installed unless you choose Update now.";
        chkAutoUpdate.CheckedChanged += (s, e) =>
        {
            if (loading) return;
            settings.AutoCheckUpdates = chkAutoUpdate.Checked; settings.Save();
            Status(chkAutoUpdate.Checked ? "Automatic update checks on." : "Automatic update checks off. You can still press Check for updates (Alt+O).");
        };
        AddFull(table, chkAutoUpdate, ref tab);

        btnCheckUpdates.Text = "Check f&or updates";
        btnCheckUpdates.AutoSize = true;
        btnCheckUpdates.AccessibleDescription = "Asks GitHub now whether a newer SoundSetup is out, and offers to install it.";
        btnCheckUpdates.Click += async (s, e) => await CheckForUpdates(manual: true);
        AddFull(table, btnCheckUpdates, ref tab);

        AddRow(table, "Stat&us:", txtStatus, ref tab);
        txtStatus.ReadOnly = true;
        txtStatus.Multiline = true;
        txtStatus.Height = 110;
        txtStatus.ScrollBars = ScrollBars.Vertical;
        txtStatus.AccessibleName = "Status";

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
        // 1.7.3.12: the Keyboard shortcuts window gets a button here, so it is not only on Alt+0 and in the tray menu.
        // Its key is in the text, the way the other buttons show theirs; no letter mnemonic, because Alt+0 already
        // opens it and every letter is taken by another control.
        btnHotkeys.Text = "Keyboard shortcuts (Alt+0)"; btnHotkeys.AutoSize = true; btnHotkeys.TabIndex = 2;
        btnHotkeys.AccessibleName = "Keyboard shortcuts";
        btnHotkeys.AccessibleDescription = "Opens the Keyboard shortcuts window: every system-wide key SoundSetup owns, what it is now, and Change to record a new one. Alt+0 does the same.";
        btnHotkeys.Click += (s, e) => OpenHotkeys();
        btnAbout.Text = "A&bout SoundSetup"; btnAbout.AutoSize = true; btnAbout.TabIndex = 3;
        btnAbout.Click += (s, e) => ShowAbout();
        btnHide.Text = "Hide to tr&ay"; btnHide.AutoSize = true; btnHide.TabIndex = 0;
        btnHide.Click += (s, e) => HideToTray();
        btnExit.Text = "E&xit"; btnExit.AutoSize = true; btnExit.TabIndex = 1;
        btnExit.Click += (s, e) => ExitApp();
        buttons.Controls.Add(btnHide);
        buttons.Controls.Add(btnExit);
        buttons.Controls.Add(btnHotkeys);
        buttons.Controls.Add(btnAbout);
        buttons.TabIndex = tab++;
        table.Controls.Add(buttons);
        table.SetColumnSpan(buttons, 2);

        Controls.Add(table);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        CancelButton = btnHide;
    }

    /// <summary>The order of the Mode list. Best quality first, because it is the one to use.</summary>
    static readonly MonoMode[] ModeOrder =
    {
        MonoMode.BestQuality, MonoMode.LeftOnly, MonoMode.RightOnly, MonoMode.MixBoth, MonoMode.MixInvertRight,
    };

    static string ModeName(MonoMode m) => m switch
    {
        MonoMode.BestQuality => "Best quality, clearest (recommended, Test sets it up)",
        MonoMode.LeftOnly => "Left channel only",
        MonoMode.RightOnly => "Right channel only",
        MonoMode.MixBoth => "Mix both channels, plain (can sound muddy)",
        _ => "Mix both, fix out of phase (invert right)",
    };

    MonoMode SelectedMode => cmbMode.SelectedIndex >= 0 && cmbMode.SelectedIndex < ModeOrder.Length ? ModeOrder[cmbMode.SelectedIndex] : MonoMode.BestQuality;

    static void AddRow(TableLayoutPanel t, string label, Control c, ref int tab) =>
        AddRow(t, new Label { Text = label }, c, ref tab);

    static void AddRow(TableLayoutPanel t, Label l, Control c, ref int tab)
    {
        l.AutoSize = true;
        l.Anchor = AnchorStyles.Left;
        l.TabIndex = tab++;           // label just before its control, so Alt+letter moves to the control
        c.TabIndex = tab++;
        c.Dock = DockStyle.Fill;
        if (string.IsNullOrEmpty(c.AccessibleName)) c.AccessibleName = l.Text.Replace("&", "").TrimEnd(':');
        t.Controls.Add(l);
        t.Controls.Add(c);
    }

    static void AddFull(TableLayoutPanel t, Control c, ref int tab)
    {
        c.TabIndex = tab++;
        t.Controls.Add(c);
        t.SetColumnSpan(c, 2);
    }

    void BuildTray()
    {
        tray.Icon = Icon = SystemIcons.Application;
        tray.Text = "SoundSetup";
        var menu = new ContextMenuStrip();
        trayToggle.Text = "Mono on";
        trayToggle.Click += (s, e) => { EnsureReady(); SetEnabled(!settings.Enabled, fromCheckbox: false); };
        menu.Items.Add(trayToggle);
        trayMute.Text = "Mute microphone";
        trayMute.Click += async (s, e) => await ToggleMute();
        menu.Items.Add(trayMute);
        menu.Items.Add("Open SoundSetup", null, (s, e) => ShowFromTray());
        menu.Items.Add("Keyboard shortcuts", null, (s, e) => { ShowFromTray(); OpenHotkeys(); });
        menu.Items.Add("About SoundSetup", null, (s, e) => { ShowFromTray(); ShowAbout(); });
        menu.Items.Add("Check for updates", null, async (s, e) => { ShowFromTray(); await CheckForUpdates(manual: true); });
        menu.Items.Add("Exit", null, (s, e) => ExitApp());
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (s, e) => ShowFromTray();
        tray.Visible = true;
    }

    // ---------------- Devices and settings ----------------

    void LoadDevices()
    {
        bool was = loading; loading = true;
        string? defaultMic = null;
        try
        {
            var lists = AudioThread.Invoke(AudioDevices.List);
            mics = lists.Mics; outputs = lists.Outputs; defaultMic = lists.DefaultMicId;
        }
        catch (AudioThreadTimeout) { mics = new(); outputs = new(); Status("The audio engine is not answering, so the device list cannot be read. Close SoundSetup and open it again."); }
        catch (Exception ex) { mics = new(); outputs = new(); Status("Could not list the audio devices: " + ex.Message); }

        cmbMic.Items.Clear();
        foreach (var m in mics) cmbMic.Items.Add(m.Name);
        string? want = settings.DeviceId;
        int idx = mics.FindIndex(m => m.Id == want);
        if (idx < 0) idx = mics.FindIndex(m => m.Name.Contains("Realtek", StringComparison.OrdinalIgnoreCase));
        if (idx < 0) idx = mics.FindIndex(m => m.Id == defaultMic);
        if (idx < 0 && mics.Count > 0) idx = 0;
        cmbMic.SelectedIndex = idx;

        cmbCable.Items.Clear();
        foreach (var o in outputs) cmbCable.Items.Add(o.Name);
        int cidx = outputs.FindIndex(o => o.Id == settings.CableDeviceId);
        if (cidx < 0) cidx = outputs.FindIndex(o => o.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase));
        cmbCable.SelectedIndex = cidx;
        loading = was;
    }

    AudioDevice? SelectedMic => cmbMic.SelectedIndex >= 0 && cmbMic.SelectedIndex < mics.Count ? mics[cmbMic.SelectedIndex] : null;
    AudioDevice? SelectedCable => cmbCable.SelectedIndex >= 0 && cmbCable.SelectedIndex < outputs.Count ? outputs[cmbCable.SelectedIndex] : null;

    void ApplySettingsToControls()
    {
        chkEnable.Checked = settings.Enabled;
        cmbMode.SelectedIndex = Math.Max(0, Array.IndexOf(ModeOrder, settings.Mode));
        numGain.Value = Math.Clamp(settings.GainPercent, 25, 400);
        cmbEq.SelectedIndex = (int)settings.EqPreset;
        cmbComp.SelectedIndex = (int)settings.CompPreset;
        cmbSBoost.SelectedIndex = (int)settings.SBoostPreset;
        cmbHum.SelectedIndex = settings.HumOn ? (settings.HumBaseHz == 50 ? 2 : 1) : 0;
        cmbVoice.SelectedIndex = (int)settings.VoicePreset;
        chkNeural.Checked = settings.VoiceNeural;
        cmbMethod.SelectedIndex = (int)settings.Method;
        chkAutoUpdate.Checked = settings.AutoCheckUpdates;
        if (!Hotkeys.IsValid(settings.MuteHotkeyMods, settings.MuteHotkeyKey)) { settings.MuteHotkeyMods = Hotkeys.DefaultMods; settings.MuteHotkeyKey = Hotkeys.DefaultKey; }
        chkSpeakSr.Checked = settings.SpeakViaScreenReader;
        chkSayDevice.Checked = settings.SayDeviceChanges;
        chkStart.Checked = settings.StartWithWindows;
        UpdateMethodControls();
        UpdateTray();
    }

    void SaveFromControls()
    {
        settings.DeviceId = SelectedMic?.Id;
        settings.CableDeviceId = SelectedCable?.Id;
        settings.Mode = SelectedMode;
        settings.GainPercent = (int)numGain.Value;
        settings.Method = (Method)Math.Max(0, cmbMethod.SelectedIndex);
        settings.Enabled = chkEnable.Checked;
        settings.Save();
    }

    void UpdateMethodControls()
    {
        bool own = cmbMethod.SelectedIndex == (int)Method.OwnFilter;
        cmbCable.Enabled = !own;
        lblCable.Enabled = !own;
    }

    void UpdateTray()
    {
        trayToggle.Checked = settings.Enabled;
        tray.Text = settings.Enabled ? "SoundSetup: mono on" : "SoundSetup: mono off (stereo)";
    }

    // ---------------- Actions ----------------

    /// <summary>Turns mono on or off from the checkbox, Ctrl+Alt+M in the window, or the tray menu.</summary>
    void SetEnabled(bool on, bool fromCheckbox)
    {
        if (!fromCheckbox)
        {
            loading = true; chkEnable.Checked = on; loading = false;
        }
        settings.Enabled = on;
        Tones.Beep(on);
        StateChanged(on ? "Mono on." : "Mono off. The microphone is normal stereo again.");
        UpdateTray();
    }

    /// <summary>Pushes on/off, mode and volume to where the work happens.</summary>
    void StateChanged(string? message)
    {
        SaveFromControls();
        if (settings.Method == Method.OwnFilter)
        {
            if (OwnApo.InstalledEndpoint() == null)
            {
                Status((message ?? "") + " The own mic filter is not installed yet, so nothing changes. Press Install own mic filter (Alt+J), or choose the Virtual cable method.");
                return;
            }
            string? pg = ActiveProfileGuid();
            if (pg != null) OwnApo.SetActiveEndpoint(pg);
            bool ok = OwnApo.WriteMono(settings.Enabled, settings.Mode, settings.Best, settings.GainPercent, pg) && OwnApo.WriteEnhance(settings.Enhance, pg) && OwnApo.WriteParams(settings.Voice, pg) && OwnApo.WriteNeural(settings.VoiceNeural, settings.VoiceNeuralMix, pg);
            if (!ok) { Status((message ?? "") + " Could not save the change for the own mic filter."); return; }
            if (message != null) Status(message + " The filter picks this up within a second, no restart needed." + ModeHint());
        }
        else
        {
            PushBridgeConfig();
            if (!bridge.Running) RestartBridge();
            if (message != null && bridge.Running) Status(message + ModeHint());
        }
    }

    string ConfigHint() => "";

    static string Db(double v) => (v > 0 ? "+" : "") + v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " dB";

    static string EqDetails(EnhanceParams e) =>
        $"low cut {(e.LowCutHz > 0 ? e.LowCutHz + " Hz" : "off")}, bass {Db(e.BassDb)}, low-mid {Db(e.LowMidDb)}, presence {Db(e.PresenceDb)}, treble {Db(e.TrebleDb)}, preamp {Db(e.PreampDb)}";

    static string CompDetails(EnhanceParams e) =>
        $"threshold {Db(e.ThresholdDb)}, ratio {e.Ratio.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} to 1, attack {e.AttackMs:0.#} ms, release {e.ReleaseMs:0} ms, makeup {Db(e.MakeupDb)}";

    static bool Near(double a, double b) => Math.Abs(a - b) < 0.06;

    string SoundReport() => "";

    void ReportSoundSoon(string before, int ms = 2500) { }

    void PushBridgeConfig() =>
        bridge.Config = new MixConfig(settings.Enabled, settings.Mode, settings.Best, settings.GainPercent / 100f, settings.Enhance, settings.Voice);

    /// <summary>New equalizer or compressor values: save them and send them where the work happens.</summary>
    void ApplyEnhance(EnhanceParams e, string? message)
    {
        settings.Enhance = e;
        settings.Save();
        bool was = loading; loading = true;
        cmbEq.SelectedIndex = (int)settings.EqPreset;
        cmbComp.SelectedIndex = (int)settings.CompPreset;
        cmbSBoost.SelectedIndex = (int)settings.SBoostPreset;
        loading = was;
        string extra = "";
        if (settings.Method == Method.OwnFilter)
        {
            if (OwnApo.InstalledEndpoint() == null) extra = " The own mic filter is not installed yet. Press Install own mic filter (Alt+J).";
            else if (!OwnApo.WriteEnhance(settings.Enhance, ActiveProfileGuid())) extra = " Could not save the change for the own mic filter.";
            else extra = " Heard within a second, while the microphone stays open.";
        }
        else PushBridgeConfig();
        // 1.7.3.29: only the cable path needs mono on; the own mic filter runs these stages either way.
        if (!settings.Enabled && settings.Enhance.AnyEffect && message != null && settings.Method == Method.VirtualCable)
            extra += " Mono is off: the equalizer, compressor and S-boost work only while mono is on.";
        if (message != null || extra.Length > 0) Status((message ?? "") + extra);
    }

    /// <summary>New voice clean-up values: save them and send them to the filter (MicTuneAPO runs plugin/mm_voice.h too) or to the cable.</summary>
    void ApplyVoice(VoiceParams v, bool neural, string? message)
    {
        /* 1.7.3.52: the one place both windows pass through. The Customize window's own flag was still true when he
           changed the preset there, so the app held clean-up on plus box ticked while the filter refused the stage: the
           box stayed ticked and noise removal stopped silently. Now the rule is applied here, so no caller can leave the
           two disagreeing, and he is told. */
        if (neural && !VoiceParams.NeuralFor(v, neural))
        {
            neural = false;
            message = (message == null ? "" : message + " ") +
                "Neural noise removal is off now: it runs only while the voice clean-up is Off.";
        }
        settings.Voice = v;
        settings.VoiceNeural = neural;
        settings.Save();
        bool was = loading; loading = true;
        cmbVoice.SelectedIndex = (int)settings.VoicePreset;
        chkNeural.Checked = settings.VoiceNeural;
        loading = was;
        string extra = "";
        if (settings.Method == Method.OwnFilter)
        {
            if (OwnApo.InstalledEndpoint() == null) extra = " The own mic filter is not installed yet. Press Install own mic filter (Alt+J).";
            else if (!(OwnApo.WriteParams(settings.Voice, ActiveProfileGuid()) && OwnApo.WriteNeural(settings.VoiceNeural, settings.VoiceNeuralMix, ActiveProfileGuid()))) extra = " Could not save the change for the own mic filter.";
            else extra = " Heard within a second, while the microphone stays open.";
        }
        else
        {
            if (bridge.VoiceFailed) RestartBridge(); // a new try after an internal problem
            else PushBridgeConfig();
            // 1.7.3.29: only the cable path needs mono on; the own mic filter cleans the microphone either way.
            if (!settings.Enabled && v.On && message != null && settings.Method == Method.VirtualCable)
                extra += " Mono is off: voice clean-up works only while mono is on.";
        }
        if (message != null || extra.Length > 0) Status((message ?? "") + extra);
    }

    VoiceForm? voiceWindow;
    void OpenVoice()
    {
        if (voiceWindow != null) { voiceWindow.Activate(); return; }
        string note = settings.Method == Method.VirtualCable
            ? "Changes are heard right away in CABLE Output. They work while mono is on."
            : "Heard in the own mic filter within a second, while the microphone stays open.";
        using var f = new VoiceForm(settings.Voice, settings.VoiceNeural, ApplyVoice, note, settings.VoiceNeuralMix, mix =>
        {
            settings.VoiceNeuralMix = VoiceParams.NeuralMixClamped(mix);
            settings.Save();
            string? pg = ActiveProfileGuid();
            if (pg != null) OwnApo.WriteNeural(settings.VoiceNeural, settings.VoiceNeuralMix, pg);
            Status("Neural noise removal: " + settings.VoiceNeuralMix + " percent of your own voice mixed back under the model" +
                (settings.VoiceNeuralMix == 0 ? ", which is the model alone." : ". More of your own voice keeps the s and the ends of words, and lets more room noise through."));
        });
        voiceWindow = f;
        try { f.ShowDialog(this); }
        finally { voiceWindow = null; }
    }

    EnhanceForm? enhanceWindow;
    void OpenEnhance()
    {
        if (enhanceWindow != null) { enhanceWindow.Activate(); return; }
        string note = settings.Method == Method.OwnFilter
            ? "Heard in every app through the own mic filter, within a second, while the microphone stays open."
            : "Changes are heard right away in CABLE Output. They work while mono is on.";
        using var f = new EnhanceForm(settings.Enhance, ApplyEnhance, () => CompareEnhance(), note,
            settings.SavedPresets,
            (name, values) => { settings.SavePreset(name, values); settings.Save(); },
            name => { settings.DeletePreset(name); settings.Save(); });
        enhanceWindow = f;
        try { f.ShowDialog(this); }
        finally { enhanceWindow = null; }
        string done = "Equalizer: " + EnhanceParams.EqName(settings.EqPreset) + ". Compressor: " + EnhanceParams.CompName(settings.CompPreset) + "." + ConfigHint();
        Status(done);
        ReportSoundSoon(done.Trim(), 1500);
    }

    void ShowAbout()
    {
        var v = typeof(MainForm).Assembly.GetName().Version;
        string ver = v == null ? "" : $"{v.Major}.{v.Minor}.{v.Build}.{Math.Max(v.Revision, 0)}";
        using var f = new AboutForm(ver, OpenFeedback);
        f.ShowDialog(this);
    }

    /// <summary>The feedback window: the message goes to JC Fries Studio through the form-to-email service, and the outcome is read out.</summary>
    void OpenFeedback()
    {
        var v = typeof(MainForm).Assembly.GetName().Version;
        string ver = v == null ? "" : $"{v.Major}.{v.Minor}.{v.Build}.{Math.Max(v.Revision, 0)}";
        using var f = new FeedbackForm(ver, (text, ok) =>
            ScreenReaderSpeech.Speak(text, settings.SpeakViaScreenReader, settings.SapiVoice, way =>
            {
                if (way == ScreenReaderSpeech.Way.None) Tones.Beep(ok);
            }));
        f.ShowDialog(this);
    }

    /// <summary>A reminder to run the Test when Best quality has nothing measured yet.</summary>
    string ModeHint()
    {
        if (settings.Mode != MonoMode.BestQuality || !settings.Enabled) return "";
        if (!settings.BestTested || settings.BestForDeviceId != settings.DeviceId)
            return " Press Test (Alt+5) so Best quality can measure this microphone. Until then it works like Mix both.";
        return "";
    }

    void MicChanged()
    {
        /* 1.7.3.52: which microphone the app's own settings belong to is the discriminator, not a timestamp. Save()
           stamps the settings file on every save (including the one three lines down), so a "newer record wins" test
           could never be true and every switch took the wrong branch: it wrote the current microphone's values into the
           new one's profile and never loaded. */
        string? belongedTo = settings.DeviceId;
        SaveFromControls();
        if (settings.Method == Method.OwnFilter)
        {
            var mic = SelectedMic;
            if (mic == null) { Status("Choose a microphone."); return; }
            string guid = ApoSetup.EndpointGuid(mic.Id);
            if (!OwnApo.InstalledEndpoints().Contains(guid))
            {
                Status("Microphone: " + mic.Name + ". The own mic filter is not on this microphone. Press Install own mic filter (Alt+J) to add it; installed microphones keep working.");
                return;
            }
            OwnApo.SetActiveEndpoint(guid);
            bool hadProfile = LoadProfile(guid, string.Equals(belongedTo, mic.Id, StringComparison.OrdinalIgnoreCase));
            Status("Microphone: " + mic.Name + ". It is the active one now, no restart needed." +
                (hadProfile ? " Its own saved settings are back." : " It keeps the current settings until you change them."));
        }
        else RestartBridge();
    }

    /// <summary>The selected microphone's guid when the own filter is installed on it, else null (profile writes need the install).</summary>
    string? ActiveProfileGuid()
    {
        var mic = SelectedMic;
        if (mic == null) return null;
        string guid = ApoSetup.EndpointGuid(mic.Id);
        return OwnApo.InstalledEndpoints().Contains(guid) ? guid : null;
    }

    /// <summary>1.5.8: a microphone's own settings, saved in its profile key. Returns false when it has none yet.</summary>
    bool LoadProfile(string guid, bool settingsBelongToThisMic)
    {
        /* 1.7.3.53: this is the rule ProfileMap.LoadProfile states in one line, and it is written out here because it
           also writes the other microphone's values through OwnApo. If you change one, change both: the C# suite drives
           the pure function, so a drift between them shows up there first. */
        /* 1.7.3.52: the app's settings belong to one microphone (settings.DeviceId). Switching back to that one keeps
           them and writes them into its profile; switching to another one loads that microphone's own profile when it
           has one. Nothing is compared against a timestamp, so no save can make the load path unreachable. */
        if (settingsBelongToThisMic)
        {
            string? pg = ActiveProfileGuid();
            if (pg != null)
            {
                OwnApo.WriteMono(settings.Enabled, settings.Mode, settings.Best, settings.GainPercent, pg);
                OwnApo.WriteEnhance(settings.Enhance, pg);
                OwnApo.WriteParams(settings.Voice, pg);
                OwnApo.WriteNeural(settings.VoiceNeural, settings.VoiceNeuralMix, pg);
            }
            return false;
        }
        var vals = OwnApo.ReadProfile(guid);
        if (vals == null) return false;
        double T(string n, double fb) => vals.TryGetValue(n, out int x) ? ApoSetup.DecodeTenths(x) : fb;
        loading = true;
        try
        {
            if (vals.TryGetValue("MonoOn", out int mo)) settings.Enabled = mo != 0;
            if (vals.TryGetValue("MonoWeightLeftX1000", out int wl) && vals.TryGetValue("MonoWeightRightX1000", out int wr))
            {
                settings.Mode = (wl, wr) switch
                {
                    (1000, 0) => MonoMode.LeftOnly,
                    (0, 1000) => MonoMode.RightOnly,
                    (500, 500) => MonoMode.MixBoth,
                    (500, -500) => MonoMode.MixInvertRight,
                    _ => MonoMode.BestQuality,
                };
                if (settings.Mode == MonoMode.BestQuality)
                    settings.SetBest(new BestParams(wl / 1000.0, wr / 1000.0, settings.Best.DelayLeftUs, settings.Best.DelayRightUs, true), SelectedMic?.Id);
            }
            // 1.7.3.31: the volume is written into the profile too, so it has to come back out of it: a microphone whose
            // profile was written by this build applies the slider's value instead of 100 percent.
            settings.GainPercent = Math.Clamp(vals.GetValueOrDefault("GainPercent", settings.GainPercent), 25, 400);
            var e = settings.Enhance;
            settings.Enhance = new EnhanceParams(
                ProfileMap.Eq(vals.TryGetValue("EqPreset", out int eqp) ? eqp : null, vals.GetValueOrDefault("EqOn", 0)),
                vals.GetValueOrDefault("EqLowCut", e.LowCutHz),
                T("EqBass", e.BassDb), T("EqLowMid", e.LowMidDb), T("EqPresence", e.PresenceDb), T("EqTreble", e.TrebleDb), T("EqPreamp", e.PreampDb),
                ProfileMap.Comp(vals.TryGetValue("CompPreset", out int cmp) ? cmp : null, vals.GetValueOrDefault("CompOn", 0)),
                T("CompThreshold", e.ThresholdDb), T("CompRatio", e.Ratio), T("CompAttack", e.AttackMs), T("CompRelease", e.ReleaseMs), T("CompMakeup", e.MakeupDb),
                ProfileMap.SBoost(vals.TryGetValue("SBoostPreset", out int sbp) ? sbp : null, vals.GetValueOrDefault("SBoostOn", 0)),
                T("SBoost", e.SBoostDb), vals.GetValueOrDefault("SBoostFreq", e.SBoostFreqHz), T("SBoostSens", e.SBoostSensDb), vals.GetValueOrDefault("SBoostRelease", (int)e.SBoostReleaseMs));
            var v = settings.Voice;
            settings.Voice = new VoiceParams(
                ProfileMap.Voice(vals.TryGetValue("Preset", out int vp2) ? vp2 : null, vals.GetValueOrDefault("On", 0)),
                vals.GetValueOrDefault("HighpassHz", v.HighPassHz),
                vals.GetValueOrDefault("NoiseDbX10", (int)Math.Round(v.NoiseReductionDb * 10)) / 10.0,
                vals.GetValueOrDefault("GateOn", 0) == 1,
                vals.GetValueOrDefault("GateDbX10", (int)Math.Round(v.GateDb * 10)) / 10.0,
                vals.GetValueOrDefault("GateRangeDbX10", (int)Math.Round(v.GateRangeDb * 10)) / 10.0,
                vals.GetValueOrDefault("Declick", 0) == 1, vals.GetValueOrDefault("LimitOn", v.Limiter ? 1 : 0) == 1);
            settings.VoiceNeural = vals.GetValueOrDefault("NeuralNoise", settings.VoiceNeural ? 1 : 0) == 1;
            settings.VoiceNeuralMix = VoiceParams.NeuralMixClamped(vals.GetValueOrDefault("NeuralMix", settings.VoiceNeuralMix));
            /* 1.7.3.51: the same rule the filter applies, in the app: the neural stage only runs while the clean-up is
               off, so a profile cannot leave the window showing a combination the filter would refuse. */
            if (!VoiceParams.NeuralAllowed(settings.Voice)) settings.VoiceNeural = false;
            ApplySettingsToControls();
            settings.Save();
        }
        finally { loading = false; }
        return true;
    }

    void MethodChanged()
    {
        SaveFromControls();
        UpdateMethodControls();
        if (settings.Method == Method.OwnFilter)
        {
            _ = bridge.StopAsync();
            Status("Method: own mic filter. " + ApoStatusText());
        }
        else
        {
            RestartBridge();
        }
    }

    int bridgeRequest;

    /// <summary>Restarts the virtual cable on the audio thread; the window does not wait for it.</summary>
    void RestartBridge(bool startup = false)
    {
        // Restarting the cable can make Windows re-pick the default devices; that is the app, not him.
        DeviceWatch.Suppress(TimeSpan.FromSeconds(10));
        int request = ++bridgeRequest;
        if (settings.Method != Method.VirtualCable) { _ = bridge.StopAsync(); return; }
        var mic = SelectedMic; var cable = SelectedCable;
        if (mic == null) { _ = bridge.StopAsync(); ReportOrStartup(startup, "Choose a microphone."); return; }
        if (cable == null)
        {
            _ = bridge.StopAsync();
            ReportOrStartup(startup, "No virtual cable found. Install VB-CABLE from vb-audio.com, restart the computer, then choose CABLE Input here.");
            return;
        }
        if (cable.Name.Contains("Realtek", StringComparison.OrdinalIgnoreCase) ||
            cable.Name.Contains("Speaker", StringComparison.OrdinalIgnoreCase) && !cable.Name.Contains("CABLE", StringComparison.OrdinalIgnoreCase))
        {
            ReportOrStartup(startup, "Warning: " + cable.Name + " looks like your speakers, not a virtual cable. Choose CABLE Input.");
        }
        PushBridgeConfig();
        bridge.StartAsync(mic.Id, cable.Id).ContinueWith(t =>
        {
            if (request != bridgeRequest) return; // a newer start or stop came after this one
            if (t.Exception != null)
                ReportOrStartup(startup, "Could not start: " + t.Exception.GetBaseException().Message);
            else
                Status($"Running. {(settings.Enabled ? "Mono" : "Normal stereo")} sound from {mic.Name} goes into {cable.Name}. In your other apps, choose CABLE Output as the microphone. {bridge.FormatInfo}{ModeHint()}{VoiceHint()}");
        }, TaskScheduler.Default);
    }

    /// <summary>Plain words about the voice clean-up in the Running message, with its delay (an estimate at 48000 Hz, not measured on a PC).</summary>
    string VoiceHint()
    {
        var v = settings.Voice;
        if (!v.On) return " Voice clean-up is off.";
        var c = new MicChain();
        c.Configure(v, settings.Enhance, 48000);
        return $" Voice clean-up: {VoiceParams.Name(v.Preset)}. SoundSetup's own processing adds about {c.Latency * 1000.0 / 48000.0:0} ms, plus the capture and playback buffers.";
    }

    string ApoStatusText()
    {
        var inst = OwnApo.InstalledEndpoints();
        if (inst.Length == 0) return "The own mic filter is not installed yet. Press Install own mic filter (Alt+J). It starts in safe mode.";
        string names = string.Join(", ", inst.Select(g => mics.FirstOrDefault(m => ApoSetup.EndpointGuid(m.Id) == g)?.Name ?? "a microphone that is not connected now"));
        string? active = OwnApo.GetActiveEndpoint();
        string activeName = active == null ? "every installed microphone" : (mics.FirstOrDefault(m => ApoSetup.EndpointGuid(m.Id) == active)?.Name ?? active);
        return $"The own mic filter is on: {names}. Active: {activeName}. Mono is {(settings.Enabled ? "on" : "off")}." + ModeHint();
    }

    void DoOwnInstall()
    {
        SaveFromControls();
        var mic = SelectedMic;
        if (mic == null) { Status("Choose a microphone first."); return; }
        string guid = ApoSetup.EndpointGuid(mic.Id);
        if (OwnApo.InstalledEndpoints().Contains(guid) && !OwnApo.NeedsAttach(guid))
        {
            OwnApo.SetActiveEndpoint(guid);
            Status("The own mic filter is already on " + mic.Name + ". It is the active one now.");
            return;
        }
        if (OwnApo.EndpointHasEqualizerApo(guid)) { Status("Equalizer APO is on this microphone. SoundSetup will not touch it. Remove it there first."); return; }
        Status("Windows will ask for administrator permission. Choose Yes. This microphone's settings are backed up first. The audio service restarts, so sound may cut out for a second.");
        // The audio service restart makes Windows re-pick defaults; that is us, not him, so stay quiet about it.
        DeviceWatch.Suppress(TimeSpan.FromSeconds(30));
        /* 1.7.3.59: the helper's exit code decides the sentence. Code 3 means the filter IS installed and the audio service
           is down, so the microphone is still made active and safe mode is still refreshed (review item N1). */
        var res = ApoSetup.RunElevatedCode(OwnApo.InstallArgs(guid, settings.Voice));
        if (!res.Ok)
        {
            if (res.Code == 3) { OwnApo.SetActiveEndpoint(guid); loading = true; chkSafe.Checked = OwnApo.GetSafeMode(); loading = false; }
            Status(OwnApo.InstallResultText(res.Code, res.Error));
            return;
        }
        OwnApo.SetActiveEndpoint(guid);
        loading = true; chkSafe.Checked = OwnApo.GetSafeMode(); loading = false;
        int n = OwnApo.InstalledEndpoints().Length;
        Status($"Installed on {mic.Name} ({n} microphone{(n == 1 ? "" : "s")} with the filter)." +
            (chkSafe.Checked ? " It starts in safe mode: the sound is not changed yet. Untick Safe mode to hear it. " : " ") +
            "Switching microphones in the Microphone combo needs no restart, and each microphone keeps its own settings. If anything is wrong, press Remove, or run recovery\\recovery.bat as administrator.");
    }

    /// <summary>1.5.9: one run, one administrator prompt and one audio service restart for every plugged-in, enabled microphone.</summary>
    void DoOwnInstallAll()
    {
        SaveFromControls();
        if (mics.Count == 0) { Status("No microphone was found. Nothing was changed."); return; }
        var already = OwnApo.InstalledEndpoints();
        var todo = new List<string>(); var skipped = new List<string>();
        foreach (var m in mics)
        {
            string g = ApoSetup.EndpointGuid(m.Id);
            if (already.Contains(g) && !OwnApo.NeedsAttach(g)) continue;
            if (OwnApo.EndpointHasEqualizerApo(g)) skipped.Add(m.Name); else todo.Add(g);
        }
        string skipText = skipped.Count == 0 ? "" : " Skipped, because Equalizer APO is on it: " + string.Join(", ", skipped) + ".";
        if (todo.Count == 0)
        {
            Status("Nothing to install. Every microphone that is plugged in already has the own mic filter, or has Equalizer APO." + skipText);
            return;
        }
        Status($"Windows will ask for administrator permission. Choose Yes. The filter goes on {todo.Count} microphone{(todo.Count == 1 ? "" : "s")}, each one is backed up first, and the audio service restarts once, so sound may cut out for a second.");
        var res = ApoSetup.RunElevatedCode(OwnApo.InstallArgs(string.Join(",", todo), settings.Voice));
        if (!res.Ok)
        {
            if (res.Code == 3)
            {
                string? sel0 = ActiveProfileGuid();
                if (sel0 != null) OwnApo.SetActiveEndpoint(sel0);
                loading = true; chkSafe.Checked = OwnApo.GetSafeMode(); loading = false;
            }
            Status(OwnApo.InstallResultText(res.Code, res.Error));
            return;
        }
        string? sel = ActiveProfileGuid();
        if (sel != null) OwnApo.SetActiveEndpoint(sel);
        loading = true; chkSafe.Checked = OwnApo.GetSafeMode(); loading = false;
        int n = OwnApo.InstalledEndpoints().Length;
        Status($"Installed on {todo.Count} microphone{(todo.Count == 1 ? "" : "s")}. {n} microphone{(n == 1 ? "" : "s")} now have the filter." + skipText +
            (chkSafe.Checked ? " It starts in safe mode: the sound is not changed yet. Untick Safe mode to hear it." : "") +
            " Choose a microphone in the Microphone box to switch, no restart. If anything is wrong, press Remove, or run recovery\\recovery.bat as administrator.");
    }

    void DoOwnRemove()
    {
        Status("Windows will ask for administrator permission. Choose Yes.");
        var res = ApoSetup.RunElevatedCode("--ownapo-remove");
        Status(res.Ok && string.IsNullOrEmpty(res.Error)
            ? "Removed. The microphone settings are back exactly as they were before the install."
            : OwnApo.RemoveResultText(res.Code, res.Error));
        loading = true; chkSafe.Checked = OwnApo.GetSafeMode(); loading = false;
    }

    void DoSafeMode()
    {
        if (OwnApo.InstalledEndpoint() == null) { Status("The own mic filter is not installed."); return; }
        if (!chkSafe.Checked) { string? pg = ActiveProfileGuid(); OwnApo.WriteParams(settings.Voice, pg); OwnApo.WriteNeural(settings.VoiceNeural, settings.VoiceNeuralMix, pg); OwnApo.WriteMono(settings.Enabled, settings.Mode, settings.Best, settings.GainPercent, pg); OwnApo.WriteEnhance(settings.Enhance, pg); }
        bool ok = OwnApo.SetSafeMode(chkSafe.Checked);
        Status(ok ? (chkSafe.Checked ? "Safe mode on. Heard within a second, while the microphone stays open." : "Safe mode off. The clean-up is back within a second, while the microphone stays open.") : "Could not change safe mode. Run recovery\\recovery.bat or press Remove.");
    }

    void DoRemove()
    {
        Status("Windows will ask for administrator permission. Choose Yes.");
        string? err = ApoSetup.RunElevated("--apo-remove");
        Status(err == null ? "The old Equalizer APO setup is removed. Equalizer APO itself was not changed except for SoundSetup's lines." : "Not removed. " + err);
    }

    // The last test, for Play the comparison again.
    Recording? lastRecording;

    async Task DoTest()
    {
        var mic = SelectedMic;
        if (mic == null) { Status("Choose a microphone first."); return; }
        SaveFromControls();
        btnTest.Enabled = false; btnCompare.Enabled = false;
        bool cable = settings.Method == Method.VirtualCable;
        bool bridgeWas = bridge.Running;
        try
        {
            Status("Recording for 5 seconds. Speak normally, the way you talk in your apps.");
            Tones.Beep(true);
            await Task.Delay(300);
            var rec = await MicTester.RecordAsync(mic.Id, 5);
            lastRecording = rec;

            var a = MicAnalyzer.Analyze(rec.Stereo, rec.SampleRate, rec.Channels);
            string text = MicAnalyzer.Explain(a);
            bool usable = a.Kind != BestKind.NoSound && rec.Channels >= 2;
            if (usable)
            {
                settings.SetBest(a.Best, mic.Id);
                settings.Save();
            }
            if (usable && settings.Mode != MonoMode.BestQuality)
                text += $" You use {ModeName(settings.Mode)}. For the clearest sound, choose Best quality in Mode (Alt+D).";
            else if (usable)
                text += " Best quality now uses this.";

            // Put the new values where the work happens.
            if (settings.Method == Method.OwnFilter && OwnApo.InstalledEndpoint() != null)
                OwnApo.WriteMono(settings.Enabled, settings.Mode, settings.Best, settings.GainPercent, ActiveProfileGuid());
            if (cable) PushBridgeConfig();

            string report = SoundReport();
            if (report.Length > 0) text += " Check: " + report;
            Status(text);
            btnCompare.Enabled = true;
            await Task.Delay(3000);
            await PlayComparison(announceDone: false);
            Status(text + " Comparison finished. Play the comparison again is Alt+G.");
        }
        catch (Exception ex)
        {
            Status("Test failed: " + ex.Message);
        }
        finally
        {
            btnTest.Enabled = true;
            btnCompare.Enabled = lastRecording != null;
            if (cable && bridgeWas && !bridge.Running) RestartBridge();
        }
    }

    /// <summary>Plays the last test: first the real microphone (both channels, as recorded), then the mono sound with the current mode.</summary>
    async Task PlayComparison(bool announceDone = true)
    {
        var rec = lastRecording;
        if (rec == null) { Status("Press Test first."); return; }
        bool wasEnabled = btnCompare.Enabled;
        btnCompare.Enabled = false;
        try
        {
            var mono = MonoProcessor.Render(rec.Stereo, settings.Mode, settings.Best, settings.GainPercent / 100f, rec.SampleRate);
            Status("First: your real microphone.");
            await Task.Delay(1500);
            await MicTester.PlayAsync(rec.Stereo, rec.SampleRate);
            var en = settings.Enhance;
            Status("Now: mono, " + ModeName(settings.Mode) + (en.AnyEffect || settings.Voice.On ? ", without voice clean-up, equalizer, compressor and S-boost." : "."));
            await Task.Delay(1800);
            await MicTester.PlayAsync(mono, rec.SampleRate);
            if (en.AnyEffect || settings.Voice.On)
            {
                Status("Last: mono with " + EnhanceText(en) + ".");
                await Task.Delay(1800);
                await MicTester.PlayAsync(MicChain.Render(mono, settings.Voice, en, rec.SampleRate), rec.SampleRate);
            }
            if (announceDone) Status("Comparison finished.");
        }
        catch (Exception ex) { Status("Could not play: " + ex.Message); }
        finally { btnCompare.Enabled = wasEnabled || lastRecording != null; }
    }

    string EnhanceText(EnhanceParams e)
    {
        var voiceNow = settings.Voice;
        var parts = new List<string>();
        if (voiceNow.On) parts.Add("voice clean-up " + VoiceParams.Name(voiceNow.Preset));
        if (e.EqOn) parts.Add("equalizer " + EnhanceParams.EqName(e.Eq));
        if (e.CompOn) parts.Add("compressor " + EnhanceParams.CompName(e.Comp));
        if (e.SBoostOn) parts.Add("S-boost " + EnhanceParams.SBoostName(e.SBoost));
        return parts.Count == 0 ? "nothing" : parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];
    }

    bool comparingEnhance;
    /// <summary>Alt+N: the last test as mono, first without the equalizer and compressor, then with them.</summary>
    async Task CompareEnhance()
    {
        var rec = lastRecording;
        if (rec == null) { Status("Press Test (Alt+5) first, so there is a recording to compare."); return; }
        var en = settings.Enhance;
        if (!en.AnyEffect && !settings.Voice.On) { Status("Voice clean-up, equalizer, compressor and S-boost are all off. Choose a preset first, for example Voice clean-up Voice, Clear voice or Medium."); return; }
        if (comparingEnhance) return;
        comparingEnhance = true; btnCompareEnhance.Enabled = false;
        try
        {
            var mono = MonoProcessor.Render(rec.Stereo, settings.Mode, settings.Best, settings.GainPercent / 100f, rec.SampleRate);
            Status("First: mono without equalizer, compressor and S-boost.");
            await Task.Delay(1500);
            await MicTester.PlayAsync(mono, rec.SampleRate);
            Status("Now: with " + EnhanceText(en) + ".");
            await Task.Delay(1800);
            await MicTester.PlayAsync(MicChain.Render(mono, settings.Voice, en, rec.SampleRate), rec.SampleRate);
            Status("Comparison finished. Alt+N plays it again.");
        }
        catch (Exception ex) { Status("Could not play: " + ex.Message); }
        finally { comparingEnhance = false; btnCompareEnhance.Enabled = true; }
    }

    // ---------------- Tray ----------------

    /// <summary>The first words in Status after a start: the rename, or the update that just finished.</summary>
    string StartNote()
    {
        if (justUpdated != null)
        {
            string now = Updater.Show(Updater.CurrentVersion);
            return justUpdated.To == now
                ? $"Updated to SoundSetup {now}. Your settings are kept. "
                : $"The update to SoundSetup {justUpdated.To} did not finish; this is still SoundSetup {now}. Press Check for updates (Alt+O) to try again. ";
        }
        if (settings.SettingsWereReset) return "Your settings could not be read, so SoundSetup started with its defaults. The file that would not read was kept as settings.bad.json in your SoundSetup settings folder. ";
        if (settings.SettingsRecoveredFromBackup) return "Your settings file could not be read, so SoundSetup used the last good copy it had. The file that would not read was kept as settings.bad.json. ";
        if (settings.MovedFromMicTune) return "MicTune is now called SoundSetup. Your settings came along. ";
        if (settings.MovedFromMonoMic) return "Mono Mic is now called SoundSetup. Your settings came along. ";
        if (settings.VoiceLowEndFix) return "Voice clean-up keeps more of your voice now: the rumble cut starts at 50 Hz instead of 80, and the noise cut is 6 dB instead of 10. To get the old sound back, open Customize voice clean-up and choose 80 Hz and 10 dB. ";
        if (settings.LowCutPresetFix) return "The equalizer presets no longer bring a low cut, so the 80 Hz cut your preset was adding is gone. Your voice keeps more of its bottom end and may sound fuller. If you want a low cut, it is yours to set in the equalizer settings window (Alt+E), low cut row. ";
        if (settings.FirstRunOf110) return "SoundSetup: equalizer (Alt+Q) and compressor (Alt+P). ";
        return "";
    }

    // ---------------- Microphone mute hotkey (1.7.1.0) ----------------

    /// <summary>Registers the system-wide mute hotkey. If another program already owns the key, it tries again a few times (a late-starting
    /// program may let go), then says so once in the Status box. Nothing is shown or spoken at sign-in; the result goes to start.log only.</summary>
    void StartMuteHotkey()
    {
        try
        {
            muteHotkey ??= new GlobalHotkey();
            muteHotkey.Pressed -= OnMuteHotkey;
            muteHotkey.Pressed += OnMuteHotkey;
        }
        catch (Exception ex) { Startup.Log("hotkey window failed: " + ex.Message); return; }
        TryRegisterHotkey(first: true);
    }

    void TryRegisterHotkey(bool first)
    {
        if (muteHotkey == null) return;
        string name = Hotkeys.Describe(settings.MuteHotkeyMods, settings.MuteHotkeyKey);
        bool ok = muteHotkey.Register(settings.MuteHotkeyMods, settings.MuteHotkeyKey);
        if (first) Startup.Log($"{(autoStarted ? "auto" : "manual")} start, SoundSetup {Application.ProductVersion}, mute hotkey {name}: " + (ok ? "registered" : "FAILED (error " + muteHotkey.LastError + ")") + $", {Startup.ElapsedMs()} ms after the process started");
        if (ok) { hotkeyRetries = 0; return; }
        int[] waitsMs = { 5_000, 15_000, 30_000, 60_000 };
        if (hotkeyRetries < waitsMs.Length)
        {
            var t = new System.Windows.Forms.Timer { Interval = waitsMs[hotkeyRetries++] };
            t.Tick += (s, e) => { t.Stop(); t.Dispose(); TryRegisterHotkey(first: false); };
            t.Start();
            return;
        }
        Startup.Log("mute hotkey " + name + " gave up: another program uses this key");
        Status($"The mute hotkey {name} could not be set, because another program uses it. Choose other keys in Keyboard shortcuts (Alt+0).");
    }

    async void OnMuteHotkey() => await ToggleMute();

    // ---------------- Volume keys (1.7.3.5) ----------------

    /// <summary>Registers the four volume keys from the saved settings. Each key is its own registration, so one held by
    /// another program leaves the others working; every one that failed is named out loud with its combination, because a
    /// silent key would look like a broken app.</summary>
    void StartVolumeHotkeys()
    {
        try
        {
            volumeHotkeys ??= new VolumeHotkeys();
            volumeHotkeys.Pressed -= OnVolumeHotkey;
            volumeHotkeys.Pressed += OnVolumeHotkey;
        }
        catch (Exception ex) { Startup.Log("volume hotkey window failed: " + ex.Message); return; }

        var failed = volumeHotkeys.RegisterAll(a => settings.Hotkey(a));
        foreach (var a in failed) Startup.Log("volume hotkey " + Hotkeys.Describe(settings.Hotkey(a).Mods, settings.Hotkey(a).Vk) + " for " + HotkeyActions.NameOf(a) + " FAILED (error " + volumeHotkeys.ErrorOf(a) + ")");
        if (failed.Count == 0) return;

        var parts = failed.Select(a => HotkeyActions.NameOf(a) + " (" + Hotkeys.Describe(settings.Hotkey(a).Mods, settings.Hotkey(a).Vk) + ")");
        SayVolume("These keys could not be set, because another program uses them: " + string.Join(", ", parts) + ". Change them in Keyboard shortcuts, Alt+0");
    }

    /// <summary>One handler for all four keys: the action says which volume to move and in which direction.
    /// 1.7.3.28: one line per press, value included, and no press is ever dropped. The old guard ("already moving under a
    /// held key") threw away a second press inside the 250 ms repeat delay, and the release tick said the tap's value a
    /// second time, which is the doubled speech he reported.</summary>
    void OnVolumeHotkey(HotkeyAction action)
    {
        var (text, percent, name) = StepVolume(action);
        if (percent == null) { StopRepeat(); SayVolume(text); return; }   // nothing to change: say why, once
        StopRepeat();                 // a new press replaces a pending one instead of being dropped
        SayVolume(text);              // the one line this press says
        repeatPress.Press(action, name, text, percent.Value);
        StartRepeat();
    }

    /// <summary>
    /// Moves the volume one step for this action. Returns the line to say, the new percent, and what the line is about
    /// (the app's name, or "Main volume"); the percent is null when there was nothing to change (no window in front, no
    /// session, no playback device).
    /// Runs on AudioThread through Invoke, which is quick enough for a key press and keeps the repeat timer steady.
    /// </summary>
    (string Text, int? Percent, string Name) StepVolume(HotkeyAction action)
    {
        bool up = action is HotkeyAction.AppVolumeUp or HotkeyAction.MainVolumeUp;
        int delta = up ? VolumeKeys.Step : -VolumeKeys.Step;
        try
        {
            if (action is HotkeyAction.AppVolumeUp or HotkeyAction.AppVolumeDown)
            {
                var front = Volume.Foreground();
                if (front == null) return ("No app is in front", null, "");
                // 1.7.3.34: the window's package family name goes with the pid and the image name, so a packaged (Store)
                // app, whose session reports process id 0, is found. Every session on every active output device is
                // surveyed and written to the health log, so a machine that behaves differently can be read from its
                // own log instead of guessed at.
                int? p = VolumeThread.Invoke(() => Volume.StepApp(front.Value.Pid, front.Value.Image, delta, front.Value.Package));   // 1.7.3.40: its own thread
                // 1.7.3.38: the survey goes to the log when it found nothing, when the press was slow, and otherwise at most
                // once every 30 s. Writing it on every press was disk work on the path where he waits for the sound to move.
                if (VolumeKeys.ShouldNoteVolume(Environment.TickCount64, lastVolumeNoteMs, p != null, Volume.LastSessionTookMs, 30000))
                {
                    lastVolumeNoteMs = Environment.TickCount64;
                    /* 1.7.3.57: when a UWP host was looked through, the note says what it found, so a machine that still
                       does not respond can be read from its own log instead of guessed at. */
                    HealthNote("app volume: " + (Volume.LastHostNote.Length > 0 ? Volume.LastHostNote + " | " : "") + Volume.LastSessionDump);
                }
                return p == null ? (VolumeKeys.SayNoAudio(front.Value.Name), null, front.Value.Name)
                                 : (VolumeKeys.Say(front.Value.Name, p.Value), p, front.Value.Name);
            }
            int? m = VolumeThread.Invoke(() => Volume.StepMain(delta));   // 1.7.3.40: its own thread
            return m == null ? (VolumeKeys.NoOutput, null, "Main volume") : (VolumeKeys.Say("Main volume", m.Value), m, "Main volume");
        }
        catch { return ("Cannot change the volume", null, ""); }
    }

    static long lastVolumeNoteMs;   // 1.7.3.38: when the app-volume survey was last written to the health log

    // ---------------- Hold-to-repeat (1.7.3.7) ----------------

    System.Windows.Forms.Timer? repeatTimer;
    readonly VolumePress repeatPress = new();   // 1.7.3.28: what this press says, and when
    readonly System.Diagnostics.Stopwatch repeatHeld = new();
    const int RepeatCapMs = 5000;   // a key-up that never arrives must not run the volume away

    /// <summary>Starts the self-driven repeat: after a short delay, one step every VolumeRepeat.IntervalMs while the key is held.</summary>
    void StartRepeat()
    {
        repeatHeld.Restart();
        repeatTimer ??= new System.Windows.Forms.Timer();
        repeatTimer.Tick -= OnRepeatTick;
        repeatTimer.Tick += OnRepeatTick;
        repeatTimer.Interval = VolumeRepeat.DelayMs;
        repeatTimer.Start();
    }

    /// <summary>One repeat tick: step again while the key is really down, and say the final level when it is let go, but
    /// only when the value really moved under the held key. A tap therefore says one line, not the same line twice.</summary>
    void OnRepeatTick(object? sender, EventArgs e)
    {
        if (!repeatPress.Active || repeatPress.Action == null) { StopRepeat(); return; }
        var action = repeatPress.Action.Value;
        if (!VolumeRepeatKeyHeld(action) || repeatHeld.ElapsedMilliseconds >= RepeatCapMs)
        {
            string? finalText = repeatPress.Release();
            StopRepeat();
            if (finalText != null) SayVolume(finalText);
            return;
        }
        var (text, percent, _) = StepVolume(action);
        if (percent == null) { StopRepeat(); SayVolume(text); return; }
        repeatPress.Step(text, percent.Value);
        if (repeatTimer != null && repeatTimer.Interval != VolumeRepeat.IntervalMs) repeatTimer.Interval = VolumeRepeat.IntervalMs;
    }

    void StopRepeat()
    {
        repeatTimer?.Stop();
        repeatHeld.Reset();
        repeatPress.Stop();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);
    const int VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12;

    /// <summary>True while the action's key and its modifiers are physically down, which is what ends a repeat.</summary>
    bool VolumeRepeatKeyHeld(HotkeyAction action)
    {
        var (mods, vk) = settings.Hotkey(action);
        if ((GetAsyncKeyState(vk) & 0x8000) == 0) return false;
        bool ctrl = (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
        bool alt = (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
        bool shift = (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;
        bool win = (GetAsyncKeyState(VK_LWIN) & 0x8000) != 0 || (GetAsyncKeyState(VK_RWIN) & 0x8000) != 0;
        if (((mods & Hotkeys.Ctrl) != 0) != ctrl) return false;
        if (((mods & Hotkeys.Alt) != 0) != alt) return false;
        if (((mods & Hotkeys.Shift) != 0) != shift) return false;
        if (((mods & Hotkeys.Win) != 0) != win) return false;
        return true;
    }

    // ---------------- Keyboard shortcuts window (1.7.3.6) ----------------

    /// <summary>Opens the Keyboard shortcuts window: every action, the keys it has now, and recording for a new one.</summary>
    void OpenHotkeys()
    {
        using var f = new HotkeysForm(settings, TryApplyHotkey, SpeakNow);
        f.ShowDialog(this);
    }

    /// <summary>
    /// Registers and saves one new combination. Returns null when it worked, or the line to say when it did not:
    /// another of our own actions holds it, Windows says another program holds it, or the combination is not usable.
    /// On any refusal nothing is saved and the previous keys keep working.
    /// </summary>
    string? TryApplyHotkey(HotkeyAction action, int mods, int vk)
    {
        var other = HotkeyActions.Conflict(action, mods, vk, a => settings.Hotkey(a));
        if (other != null) return HotkeyActions.TakenBy(action, mods, vk, other.Value);

        // The previous combination, so a refused change can put it back: a key that cannot be registered must never
        // leave the action with nothing.
        var previous = settings.Hotkey(action);

        if (action == HotkeyAction.MuteMic)
        {
            if (muteHotkey == null) return HotkeyActions.TakenByAnotherProgram(action, mods, vk);
            if (!muteHotkey.Register(mods, vk))
            {
                muteHotkey.Register(previous.Mods, previous.Vk);
                return HotkeyActions.TakenByAnotherProgram(action, mods, vk);
            }
        }
        else
        {
            if (volumeHotkeys == null) return HotkeyActions.TakenByAnotherProgram(action, mods, vk);
            if (!volumeHotkeys.Register(action, mods, vk))
            {
                volumeHotkeys.Register(action, previous.Mods, previous.Vk);
                return HotkeyActions.TakenByAnotherProgram(action, mods, vk);
            }
        }
        settings.SetHotkey(action, mods, vk);
        settings.Save();
        return null;
    }

    /// <summary>Speaks a line without touching the Status box (used by the shortcuts window, which has its own text).</summary>
    void SpeakNow(string text) =>
        ScreenReaderSpeech.Speak(text, settings.SpeakViaScreenReader, settings.SapiVoice, way =>
        {
            if (way == ScreenReaderSpeech.Way.None) Tones.Beep(false);
        });

    /// <summary>Puts the line in the Status box and says it through the screen reader (Windows voice, then beep, as the mute cue does).</summary>
    void SayVolume(string text)
    {
        try { txtStatus.Text = text + "."; } catch { }
        SpeakCue(text, beepOn: false);
    }

    /// <summary>
    /// 1.7.3.13: Windows says the default output or default microphone changed; say which one it is now, through the
    /// same path as the volume cues, so it behaves the same with the window minimised or in the tray. The event comes
    /// from a background thread, so nothing here touches a control.
    /// </summary>
    void OnDefaultDeviceChanged(bool playback, string name)
    {
        try
        {
            if (!settings.SayDeviceChanges) return;
            if (!DeviceCue.WorthSaying(name)) return;
            SpeakCue(DeviceCue.Text(playback, name), beepOn: false);
        }
        catch { }
    }

    /// <summary>Mutes or unmutes the microphone chosen in SoundSetup (1.7.3.21), then says the result: screen reader, else
    /// Windows voice, else beep. The Windows default recording device is not touched while the app has a microphone of its own.</summary>
    async Task ToggleMute()
    {
        if (muteBusy) return;
        muteBusy = true;
        try
        {
            // The microphone shown in the app's own list. Before the list is filled (a very early press) the saved choice.
            string? id = SelectedMic?.Id ?? settings.DeviceId;
            MicMute.Outcome? outcome = null;
            try { outcome = await AudioThread.Run(() => MicMute.ToggleSelected(id)); }
            catch { outcome = null; }
            string text;
            bool beepOn = false;
            if (outcome == null) text = "Cannot change the microphone mute";
            else if (outcome.Target == MuteChoice.Target.MissingAppDevice)
            {
                // Nothing was muted, and the window says why: muting a device he is not using would be a surprise.
                text = MuteChoice.MissingCue(outcome.DeviceName);
            }
            else if (outcome.Muted == null) text = "Cannot change the microphone mute";
            else
            {
                micMuted = outcome.Muted.Value;
                text = micMuted ? "Mic muted" : "Mic on";
                beepOn = outcome.Muted == false;
            }
            trayMute.Checked = micMuted;
            // Set the box text directly: the Status method would make the screen reader say it a second time.
            txtStatus.Text = text + ".";
            SpeakCue(text, beepOn);
        }
        finally { muteBusy = false; }
    }

    /// <summary>Fills the Windows voice list once, in the background.</summary>
    void LoadSapiVoices()
    {
        ScreenReaderSpeech.ListVoices(names =>
        {
            try
            {
                BeginInvoke(new Action(() =>
                {
                    bool was = loading; loading = true;
                    foreach (var n in names) cmbSapiVoice.Items.Add(n);
                    int idx = settings.SapiVoice == null ? 0 : cmbSapiVoice.Items.IndexOf(settings.SapiVoice);
                    cmbSapiVoice.SelectedIndex = idx < 0 ? 0 : idx;
                    loading = was;
                }));
            }
            catch { }
        });
    }

    /// <summary>1.6.1: Ctrl+Alt+M works only while a SoundSetup window has the keyboard focus. There is no system-wide hotkey any more,
    /// so no other program loses Ctrl+Alt+M, and a hidden (tray) SoundSetup does not react to it. Same beep as the checkbox and the tray menu.</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.Alt | Keys.M))
        {
            SetEnabled(!settings.Enabled, fromCheckbox: false);
            return true;
        }
        if (keyData == (Keys.Alt | Keys.D0) || keyData == (Keys.Alt | Keys.NumPad0))
        {
            OpenHotkeys();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void SetVisibleCore(bool value)
    {
        if (startHidden)
        {
            startHidden = false;
            if (!IsHandleCreated) CreateHandle();
            value = false;
            BeginInvoke(new Action(StartBackgroundWork));
        }
        base.SetVisibleCore(value);
    }

    protected override void OnShown(EventArgs e)
    {
        /* 1.7.3.59: a settings write that fails is said once, in the status line and in the start log, instead of being lost
           in silence (review finding 4). */
        Settings.SaveFailed = msg => { try { Startup.Log(msg); } catch { } try { Status(msg); } catch { } };
        base.OnShown(e);
        StartBackgroundWork();
        chkEnable.Focus();
        // 1.7.3.19: he opened the window, so the words kept from the start are said now, through the box, once.
        if (pendingStartReport != null)
        {
            string text = pendingStartReport;
            pendingStartReport = null;
            if (Notify.WindowUsable(Visible, WindowState == FormWindowState.Minimized)) AnnounceInBox(text);
        }
    }

    bool backgroundStarted;
    void StartBackgroundWork()
    {
        if (backgroundStarted) return;
        backgroundStarted = true;
        EnsureReady();
        if (settings.FirstRunOf110 || settings.VoiceLowEndFix || settings.LowCutPresetFix || settings.MovedFromMonoMic || settings.MovedFromMicTune) settings.Save();
        Startup.Sync(settings.StartWithWindows);
        LoadSapiVoices();
        StartUpdateChecks();
        DeviceWatch.Start();
        WatchFilterRestarts();
        if (settings.Method == Method.VirtualCable) { RestartBridge(startup: true); ScheduleBridgeRetry(); }
        else
        {
            // 1.6.2: right after Windows starts, a USB microphone can appear late. The list then holds only the other microphones and the
            // combo falls back to one of them; writing that microphone's profile and making it the active one would hand the sound of the
            // microphone the user really uses to the wrong profile. So when the saved microphone is not in the list yet, write nothing and wait.
            /* 1.7.3.59: the installer's note is read and said FIRST, before the microphone branch. It used to sit inside the
               else, so a start with the saved microphone unplugged never said it and never consumed it (review pass 2). */
            string? serviceNote = OwnApo.TakeServiceDownNote();
            string notePrefix = serviceNote != null ? serviceNote + " " : "";
            if (SavedMicMissing())
            {
                StartupReport(notePrefix + StartNote() + "Your saved microphone is not connected yet. SoundSetup waits for it for up to 2 minutes and changes nothing until it appears.");
                ScheduleOwnMicRetry();
            }
            else
            {
                SyncOwnFilterToSettings();
                StartupReport(notePrefix + StartNote() + (upgradedMode ? "Mode is now Best quality, for a clearer mono. " : "") + ApoStatusText() + FilterHealth());
            }
        }
    }

    string MicNameOf(string guid) => mics.FirstOrDefault(m => ApoSetup.EndpointGuid(m.Id) == guid)?.Name ?? "a microphone that is not connected now";

    /// <summary>1.6.2: why the filter might not be doing anything right now, in plain words (empty when all is as installed). Also written to
    /// C:\ProgramData\SoundSetup\app-health.log with the time, so a filter that vanished after a restart can be traced.</summary>
    string FilterHealth()
    {
        var inst = OwnApo.InstalledEndpoints();
        if (inst.Length == 0) return "";
        var problems = new List<string>();
        var log = new List<string>();
        foreach (string g in inst)
        {
            bool attached = OwnApo.IsInstalledOn(g), off = OwnApo.EnhancementsOff(g);
            log.Add($"endpoint {g} ({MicNameOf(g)}): filter attached={attached}, Windows audio enhancements off={off}");
            if (!attached) problems.Add($" The filter is no longer attached to {MicNameOf(g)}: Windows or the sound driver removed it. Select that microphone and press Install own mic filter (Alt+J) to put it back.");
            else if (off) problems.Add($" Windows has Audio enhancements switched off for {MicNameOf(g)}, so Windows skips the filter. Select it and press Install own mic filter (Alt+J), or switch enhancements on in Sound settings.");
        }
        var sel = SelectedMic;
        string? active = OwnApo.GetActiveEndpoint();
        log.Add($"selected={sel?.Name ?? "none"}; active endpoint={active ?? "all"}; safe mode={OwnApo.GetSafeMode()}");
        if (sel != null && !inst.Contains(ApoSetup.EndpointGuid(sel.Id)))
            problems.Add($" The selected microphone {sel.Name} has no filter. A USB microphone in another port counts as a new microphone to Windows. Alt+J adds it.");
        if (OwnApo.GetSafeMode()) problems.Add(" Safe mode is on, so the filter passes the sound through unchanged. Untick Safe mode to hear it.");
        // 1.7.3.22: which filter build the audio service loaded, so a build can be told apart from the one before it.
        string loaded = OwnApo.LoadedFilterVersion();
        log.Add("filter build loaded by Windows: " + (loaded.Length > 0 ? loaded : "none yet"));
        /* 1.7.3.59: the build Windows loaded has to be the one that shipped. The installer stages the new filter as .new and
           lets Windows move it into place at the next start; if that rename does not happen the old filter keeps running and
           nothing said so (review finding 5). This line is also the check that tells us the staging works at all. */
        string mine = Updater.Show(Updater.CurrentVersion);
        if (loaded.Length > 0 && !string.Equals(loaded, mine, StringComparison.OrdinalIgnoreCase))
        {
            bool staged = File.Exists(Path.Combine(AppContext.BaseDirectory, "MicTuneAPO.dll.new"));
            log.Add($"filter build: loaded={loaded}, this program={mine}, staged .new beside the filter={staged}");
            problems.Add(staged
                ? $" The new filter is waiting for a restart: Windows is still running filter build {loaded}, and it puts {mine} in place at the next start."
                : $" Windows is running filter build {loaded}, not {mine}. Press Install own mic filter (Alt+J) to put this one back.");
        }
        HealthLog(log, problems.Count);
        return string.Concat(problems);
    }

    /// <summary>1.7.3.34: one line in the same health log, for something that happens while the window is open (the
    /// app-volume survey). Never throws, and does nothing when the folder cannot be written.</summary>
    internal static void HealthNote(string line)
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SoundSetup");
            Directory.CreateDirectory(dir);
            string f = Path.Combine(dir, "app-health.log");
            if (File.Exists(f) && new FileInfo(f).Length > 200_000) File.Delete(f);
            File.AppendAllText(f, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}   {line}\r\n");
        }
        catch { }
    }

    static void HealthLog(List<string> lines, int problemCount)
    {
        try
        {
            // 1.7.3.30: the folder the comment above has always named. It used to write into the old MicTune folder.
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SoundSetup");
            Directory.CreateDirectory(dir);
            string f = Path.Combine(dir, "app-health.log");
            if (File.Exists(f) && new FileInfo(f).Length > 200_000) File.Delete(f);
            string stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            File.AppendAllText(f, $"{stamp} SoundSetup {Updater.Show(Updater.CurrentVersion)} started; problems found: {problemCount}\r\n" + string.Concat(lines.Select(l => $"{stamp}   {l}\r\n")));
        }
        catch { }
    }

    bool SavedMicMissing() => !string.IsNullOrEmpty(settings.DeviceId) && !mics.Any(m => m.Id == settings.DeviceId);

    /// <summary>Keep the own mic filter in step with the saved settings: mono, equalizer and voice go to the selected microphone's profile.</summary>
    /// <summary>1.7.3.22: pushes the hum setting into the filter, for the active microphone and the global fallback.
    /// 1.7.3.25: the same two values now drive the adaptive canceler.</summary>
    void ApplyHum() => ApplyHum(ActiveProfileGuid());

    void ApplyHum(string? profileGuid)
    {
        if (OwnApo.InstalledEndpoint() == null) return;
        OwnApo.WriteHum(settings.HumOn, settings.HumBaseHz, profileGuid);
    }

    /// <summary>The words for the hum choice, said when it changes and written in the Status box.</summary>
    string HumCue() => !settings.HumOn
        ? "Mains hum removal off."
        : "Mains hum removal on, " + settings.HumBaseHz + " Hz.";

    void SyncOwnFilterToSettings()
    {
        if (OwnApo.InstalledEndpoint() == null) return;
        string? pg = ActiveProfileGuid();
        OwnApo.WriteMono(settings.Enabled, settings.Mode, settings.Best, settings.GainPercent, pg);
        OwnApo.WriteHum(settings.HumOn, settings.HumBaseHz, pg);
        OwnApo.WriteEnhance(settings.Enhance, pg);
        OwnApo.WriteParams(settings.Voice, pg);
        OwnApo.WriteNeural(settings.VoiceNeural, settings.VoiceNeuralMix, pg);
        if (pg != null) OwnApo.SetActiveEndpoint(pg);
    }

    /// <summary>Own mic filter at login: look again every 10 seconds, for up to 2 minutes, until the saved microphone is listed.</summary>
    void ScheduleOwnMicRetry()
    {
        int tries = 0;
        var timer = new System.Windows.Forms.Timer { Interval = 10000 };
        timer.Tick += (s, e) =>
        {
            tries++;
            LoadDevices();
            if (!SavedMicMissing())
            {
                timer.Stop(); timer.Dispose();
                SyncOwnFilterToSettings();
                StartupReport("Your saved microphone is connected now. " + ApoStatusText() + FilterHealth());
            }
            else if (tries >= 12)
            {
                timer.Stop(); timer.Dispose();
                StartupReport("Your saved microphone did not appear. SoundSetup changed nothing. Choose a microphone in the Microphone box, Alt+M.");
            }
        };
        timer.Start();
    }

    /// <summary>1.7.3.42: Windows creates the microphone filter again whenever the endpoint restarts, and a volume or
    /// mute change in Windows is enough to do it. The new instance reads the settings itself, but it reads the key it can
    /// find, so a microphone whose endpoint id changed (or an instance Windows gave no id) comes up on the filter's
    /// defaults while the window still shows the settings he applied. This watches the filter's own start counter and
    /// pushes the current settings again whenever it goes up, which also repairs a value that failed to write earlier.
    /// The rule is a plain function in OwnApo so it is tested without Windows.</summary>
    void WatchFilterRestarts()
    {
        long last = OwnApo.LiveInitCount();
        var timer = new System.Windows.Forms.Timer { Interval = 2000 };
        timer.Tick += (s, e) =>
        {
            if (OwnApo.InstalledEndpoint() == null) { last = 0; return; }
            long now = OwnApo.LiveInitCount();
            if (!OwnApo.NeedsRepush(last, now)) return;
            last = now;
            // A late start or a missing microphone must not write another microphone's profile: the same rule the start uses.
            if (SavedMicMissing()) return;
            SyncOwnFilterToSettings();
            ApplyHum();
            HealthNote("the filter started again (start count " + now + "): settings pushed to it again");
        };
        timer.Start();
    }

    /// <summary>
    /// Right after Windows starts, the microphone or the virtual cable can appear a few seconds late.
    /// So the Virtual cable method tries again every 10 seconds, for up to 2 minutes, until it runs.
    /// </summary>
    void ScheduleBridgeRetry()
    {
        int tries = 0;
        var timer = new System.Windows.Forms.Timer { Interval = 10000 };
        timer.Tick += (s, e) =>
        {
            tries++;
            if (settings.Method != Method.VirtualCable || bridge.Running) { timer.Stop(); timer.Dispose(); return; }
            if (tries > 12)
            {
                timer.Stop(); timer.Dispose();
                // 1.7.3.31: two minutes of trying used to end in silence, and the window still said Running.
                Status("The virtual cable has not started after two minutes of trying. Check that CABLE Input exists in Sound settings, that the cable is chosen below, then press Start again or choose the own mic filter.");
                return;
            }
            // 1.7.3.31: no LoadDevices here: re-reading the device list could move the Microphone row to another
            // microphone while the retry kept trying the missing one.
            RestartBridge(startup: true);
        };
        timer.Start();
    }

    /// <summary>1.7.3.7: hides to the tray with no balloon. He asked for the notification to go; the tray icon, its
    /// tooltip and its menu stay, so the app is still reachable the same way.</summary>
    void HideToTray()
    {
        Hide();
    }

    void ShowFromTray()
    {
        EnsureReady();
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        chkEnable.Focus();
        if (offeredRelease != null && !updateBusy)
        {
            var r = offeredRelease; offeredRelease = null;
            BeginInvoke(new Action(async () => await OfferUpdate(r)));
        }
    }

    // ---------------- Auto-update from GitHub Releases ----------------

    /// <summary>Starts the automatic checks: 20 seconds after start (so Windows startup is not slowed), then every hour it looks whether a day has passed.</summary>
    void StartUpdateChecks()
    {
        Updater.CleanOldDownloads();
        updateTimer.Interval = 20_000;
        updateTimer.Tick += async (s, e) =>
        {
            updateTimer.Interval = 60 * 60 * 1000;
            if (!settings.AutoCheckUpdates || updateBusy) return;
            // 1.7.2.1: the at-open check also respects the 23-hour throttle, so every open no longer spends a GitHub call
            // (shared internet connections hit GitHub's hourly limit). Manual checks (Alt+O) stay immediate.
            var last = settings.LastUpdateCheckUtc;
            if (last == null || DateTime.UtcNow - last.Value >= TimeSpan.FromHours(23))
                await CheckForUpdates(manual: false);
        };
        updateTimer.Start();
    }

    /// <summary>
    /// Asks GitHub for the newest release. Automatic checks stay quiet unless a newer version is found;
    /// Check for updates always says what happened, in Status and in a message.
    /// </summary>
    async Task CheckForUpdates(bool manual)
    {
        if (updateBusy) { if (manual) Status("An update check or download is already running."); return; }
        updateBusy = true;
        btnCheckUpdates.Enabled = false;
        try
        {
            if (manual) Status("Checking GitHub for a newer SoundSetup...");
            var result = await Updater.CheckAsync();
            if (result.Outcome is CheckOutcome.UpToDate or CheckOutcome.NewerAvailable or CheckOutcome.NoReleases)
            {
                settings.LastUpdateCheckUtc = DateTime.UtcNow; settings.Save();
            }
            if (result.Outcome == CheckOutcome.NewerAvailable && result.Release != null)
            {
                var rel = result.Release;
                string ver = Updater.Show(rel.Version);
                // Answered Later to this version less than a day ago: automatic checks do not ask again yet.
                if (!manual && settings.LaterVersion == ver && settings.LaterUtc is DateTime lu && DateTime.UtcNow - lu < TimeSpan.FromHours(23)) return;
                if (!Visible)
                {
                    // 1.7.3.7: no balloon. The offer waits and opens the next time the window does.
                    offeredRelease = rel;
                    return;
                }
                updateBusy = false;
                await OfferUpdate(rel);
                return;
            }
            if (manual)
            {
                string msg = result.Message ?? "The update check did not work.";
                Status(msg);
                MessageBox.Show(this, msg, "Check for updates", MessageBoxButtons.OK,
                    result.Outcome == CheckOutcome.UpToDate ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
        }
        finally
        {
            updateBusy = false;
            btnCheckUpdates.Enabled = true;
        }
    }

    /// <summary>The update message: version, release notes, Update now or Later. A standard Windows dialog, so NVDA and JAWS read all of it.</summary>
    async Task OfferUpdate(ReleaseInfo rel)
    {
        string ver = Updater.Show(rel.Version);
        string notes = rel.Notes.Length > 0 ? rel.Notes : "No release notes were written for this version.";
        var updateNow = new TaskDialogButton("&Update now");
        var later = new TaskDialogButton("&Later");
        var page = new TaskDialogPage
        {
            Caption = "SoundSetup update",
            Heading = $"SoundSetup {ver} is available. You have {Updater.Show(Updater.CurrentVersion)}.",
            Text = "What is new:\r\n" + notes + "\r\n\r\nUpdate now downloads it from GitHub, checks it, installs it and opens SoundSetup again. Your sound stops for a few seconds while it installs. Your settings are kept. Windows asks once for permission: choose Yes.",
            Icon = TaskDialogIcon.Information,
            Buttons = { updateNow, later },
            DefaultButton = updateNow,
            AllowCancel = true,
        };
        var answer = TaskDialog.ShowDialog(this, page);
        if (answer != updateNow)
        {
            settings.LaterVersion = ver; settings.LaterUtc = DateTime.UtcNow; settings.Save();
            Status($"Update to SoundSetup {ver} later. Press Check for updates (Alt+O) when you are ready.");
            return;
        }
        await InstallUpdate(rel);
    }

    async Task InstallUpdate(ReleaseInfo rel)
    {
        if (updateBusy) return;
        updateBusy = true;
        btnCheckUpdates.Enabled = false;
        string ver = Updater.Show(rel.Version);
        try
        {
            Status($"Downloading SoundSetup {ver}...");
            int lastSaid = 0;
            var progress = new Progress<int>(pct =>
            {
                if (pct >= lastSaid + 25 && pct < 100) { lastSaid = pct / 25 * 25; Status($"Downloading SoundSetup {ver}: {lastSaid} percent."); }
            });
            string setup = await Updater.DownloadAndVerifyAsync(rel, progress);
            /* 1.7.3.59 (review pass 3): the installer stops the Windows audio service to replace the filter, so the silence is
               announced before it happens rather than discovered. */
            Status($"SoundSetup {ver} is downloaded and its checksum matches. Installing. SoundSetup closes now and opens again by itself. The sound stops for up to a minute and comes back by itself.");
            Updater.WritePending(rel.Version, tray: !Visible);
            if (!Updater.StartInstaller(setup))
            {
                Updater.ClearPending();
                Status("The update was not installed, because Windows did not get permission (Yes). Press Check for updates (Alt+O) to try again.");
                return;
            }
            await Task.Delay(500);
            ExitApp();
        }
        catch (UpdateException ex)
        {
            Status(ex.Message);
            MessageBox.Show(this, ex.Message, "SoundSetup update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            string msg = "The update did not work: " + ex.Message + " Nothing was changed.";
            Status(msg);
            MessageBox.Show(this, msg, "SoundSetup update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            updateBusy = false;
            btnCheckUpdates.Enabled = true;
        }
    }

    void StartShowListener()
    {
        var ev = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
        var t = new Thread(() =>
        {
            while (true)
            {
                ev.WaitOne();
                try { BeginInvoke(new Action(ShowFromTray)); } catch { return; }
            }
        }) { IsBackground = true };
        t.Start();
    }

    void ExitApp()
    {
        exiting = true;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!exiting && e.CloseReason == CloseReason.UserClosing)
        {
            // Closing the window keeps SoundSetup in the tray, so the virtual cable and the own mic filter keep working.
            e.Cancel = true;
            HideToTray();
            return;
        }
        bridge.Dispose();
        try { muteHotkey?.Dispose(); } catch { }
        /* 1.7.3.59: the volume hotkeys and the timers are let go here too, instead of being left to the process exit
           (review, smaller findings). */
        try { volumeHotkeys?.Dispose(); } catch { }
        try { repeatTimer?.Stop(); repeatTimer?.Dispose(); } catch { }
        try { updateTimer?.Stop(); } catch { }
        tray.Visible = false;
        tray.Dispose();
        base.OnFormClosing(e);
    }

    // ---------------- Status ----------------

    /// <summary>Shows a message in the Status box and asks the screen reader to say it.</summary>
    /// <summary>
    /// Says a short line. 1.7.3.7: the status box can only notify while the window is there to be announced, so a
    /// minimised or hidden window gets the same line through the screen reader instead, and a tray balloon if no
    /// voice could speak. The decision is Notify.For, which is tested without Windows.
    /// </summary>
    /// <summary>1.7.3.18: the words after a start go into the Status box and never into the room. Started by the logon task the window is
    /// hidden, so a normal Status cue would be spoken out loud, and he heard the whole filter status line at every sign-in. The text is
    /// written down instead, and announced once through the box (never the Windows voice) when he opens the window himself.</summary>
    void StartupReport(string text)
    {
        if (InvokeRequired) { BeginInvoke(new Action(() => StartupReport(text))); return; }
        text = text.Trim();
        txtStatus.Text = text;
        Startup.Log("status at start: " + text);
        if (!Notify.WindowUsable(Visible, WindowState == FormWindowState.Minimized))
        {
            // Hidden start: keep it for the moment he opens the window. Nothing is said now.
            pendingStartReport = text;
            return;
        }
        AnnounceInBox(text);
    }

    /// <summary>1.7.3.19: the words after a start, waiting for the window to be opened by him.</summary>
    string? pendingStartReport;

    /// <summary>1.7.3.19: raise the box's UI Automation notification, the way every other cue reaches a screen reader, without any
    /// Windows voice.</summary>
    void AnnounceInBox(string text)
    {
        try
        {
            txtStatus.AccessibilityObject.RaiseAutomationNotification(
                System.Windows.Forms.Automation.AutomationNotificationKind.Other,
                System.Windows.Forms.Automation.AutomationNotificationProcessing.ImportantMostRecent,
                text);
        }
        catch { }
    }

    /// <summary>1.7.3.18: a message that can come either from something he did or from the start at sign-in.</summary>
    void ReportOrStartup(bool startup, string text)
    {
        if (startup) StartupReport(text); else Status(text);
    }

    void Status(string text)
    {
        if (InvokeRequired) { BeginInvoke(new Action(() => Status(text))); return; }
        text = text.Trim();
        var plan = Notify.For(Notify.WindowUsable(Visible, WindowState == FormWindowState.Minimized));
        if (plan.UpdateBox) txtStatus.Text = text;
        if (plan.UiaNotification)
        {
            try
            {
                txtStatus.AccessibilityObject.RaiseAutomationNotification(
                    System.Windows.Forms.Automation.AutomationNotificationKind.Other,
                    System.Windows.Forms.Automation.AutomationNotificationProcessing.ImportantMostRecent,
                    text);
            }
            catch { }
        }
        if (plan.Speak) SpeakCue(text, beepOn: false);
    }

    /// <summary>
    /// Speaks a cue through the screen reader, then a Windows voice, then a beep, and puts a tray balloon up when no
    /// voice could speak and the window is not there to show the status box. Works the same minimised, in the tray
    /// and with the window open.
    /// </summary>
    void SpeakCue(string text, bool beepOn) =>
        ScreenReaderSpeech.Speak(text, settings.SpeakViaScreenReader, settings.SapiVoice, way =>
        {
            if (way == ScreenReaderSpeech.Way.None) Tones.Beep(beepOn);
        });
}
