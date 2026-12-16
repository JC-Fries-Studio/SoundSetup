// VstForm.cs (1.7.0, EXPERIMENTAL): import and control VST2 plugins. Everything is a normal Windows control with an access key,
// so it works with the keyboard and a screen reader. A plugin's own editor window cannot open (the host runs inside the audio service's session).
// 1.7.3.35: the same window now holds a chain of up to four plugins in the order he chooses, and the chain's own latency.
namespace SoundSetup;

public sealed class VstForm : Form
{
    const int Slots = 4;
    readonly CheckBox chkOn = new();
    readonly TextBox txtStatus = new();
    readonly ListBox lstParams = new();
    readonly NumericUpDown numValue = new();
    readonly Label lblDisplay = new(), lblTotal = new(), lblAnswer = new(), lblBlocks = new(), lblWait = new();
    readonly ComboBox cmbWait = new();
    bool loadingWait;
    bool pendingWaitSay;        // 1.7.3.48: the sentence is owed once the filter has picked the change up
    long pendingWaitAt;
    readonly RadioButton[] rbSlot = new RadioButton[Slots];
    readonly CheckBox[] chkSlot = new CheckBox[Slots];
    readonly Label[] lblSlot = new Label[Slots];
    readonly Button btnChoose = new(), btnRemove = new(), btnUp = new(), btnDown = new(), btnAgain = new(), btnSave = new(), btnLoad = new(), btnDone = new();
    readonly System.Windows.Forms.Timer timer = new();
    readonly Action<string> say;
    VstInfo? info;
    int slot;                    // the slot the parameters and the four slot buttons act on
    string lastStamp = "";
    bool loading;
    readonly Dictionary<int, double> values = new();
    // 1.7.3.37: which parameter was focused in each slot, so coming back to the window puts him where he was, and a
    // pending announce says the plugin's own value text out loud once the host has reported it.
    readonly Dictionary<int, int> focusAt = new();
    bool pendingSay = false;
    int pendingIndex = -1, pendingSlot = -1; long pendingAt;   // 1.7.3.41: a long, not an int: TickCount64 in an int wraps every 49.7 days
    string pendingWas = "";
    // 1.7.3.37: the plugin's own value text, said once about half a second after a change. If that turns out to be noise,
    // set this to false: nothing else changes, and the list line still shows the plugin's own text.
    const bool SayPluginValue = true;

    public VstForm(Action<string> status)
    {
        say = status;
        Vst.EnsureChain();       // 1.7.3.35: a single plugin from 1.7.3.34 becomes slot 1 the first time this opens
        // 1.7.3.41: copies of plugins no slot uses any more (an upgrade leaves the old version's file behind)
        int cleaned = Vst.CleanPluginCopies();
        if (cleaned > 0) say("Removed " + cleaned + (cleaned == 1 ? " plugin copy" : " plugin copies") + " no slot uses any more.");
        Text = "VST plugins (experimental)";
        AccessibleName = "VST plugins";
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(10) };
        int tab = 0;

        var intro = new Label
        {
            AutoSize = true, MaximumSize = new Size(600, 0), TabIndex = tab++,
            Text = "Experimental, untested on Windows. Use your own copy of a VST2 plugin, for example loudmax64.dll. SoundSetup does not include or download plugins. Up to four plugins run in their own programs (MicTuneVstHost.exe, or the 32-bit host for a 32-bit plugin) beside the own mic filter, in the order shown here. A plugin's own window cannot open in this session: use the parameters below. The own mic filter must be installed, and Safe mode must be off."
        };
        t.Controls.Add(intro);

        chkOn.Text = "&Use the VST chain (off = the sound does not go through it)";
        chkOn.AutoSize = true; chkOn.TabIndex = tab++; chkOn.Checked = Vst.HostOn();
        chkOn.AccessibleDescription = "Turns the whole VST chain on or off. Off is the default and is always safe.";
        chkOn.CheckedChanged += (s, e) => { if (!loading) Apply(Vst.SetHostOn(chkOn.Checked), chkOn.Checked ? "VST on. It works while an app uses the microphone." : "VST off."); };
        t.Controls.Add(chkOn);

        var lblStatus = new Label { Text = "Status:", AutoSize = true, TabIndex = tab++ };
        txtStatus.ReadOnly = true; txtStatus.Multiline = true; txtStatus.Width = 520; txtStatus.Height = 62; txtStatus.TabIndex = tab++;
        txtStatus.AccessibleName = "VST status"; txtStatus.ScrollBars = ScrollBars.Vertical;
        t.Controls.Add(lblStatus); t.Controls.Add(txtStatus);

        var lblSlots = new Label
        {
            Text = "Plugins in the chain, in order. Alt with 1 to 4 chooses a slot, then use the buttons under the list:", AutoSize = true, TabIndex = tab++
        };
        t.Controls.Add(lblSlots);

        var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, TabIndex = tab++, Margin = new Padding(0) };
        for (int i = 0; i < Slots; i++)
        {
            int n = i;
            var rb = new RadioButton { Text = "Slot &" + (i + 1), AutoSize = true, TabIndex = tab++, Margin = new Padding(3, 4, 10, 4) };
            rb.AccessibleName = "Slot " + (i + 1);
            rb.AccessibleDescription = "Choose this slot to change its plugin and its parameters.";
            rb.CheckedChanged += (s, e) => { if (rb.Checked && !loading) { slot = n; lastStamp = ""; pendingSay = false; Poll(true); RestoreFocus(); } };
            var cb = new CheckBox { Text = "on", AutoSize = true, TabIndex = tab++, Margin = new Padding(3, 4, 10, 4) };
            cb.AccessibleName = "Slot " + (i + 1) + " on";
            cb.AccessibleDescription = "Off takes this plugin out of the sound without losing its settings.";
            cb.CheckedChanged += (s, e) => { if (!loading) Apply(Vst.SetSlotOn(n, cb.Checked), "Slot " + (n + 1) + (cb.Checked ? " on." : " off.")); };
            var lb = new Label { AutoSize = true, Text = "(no plugin)", TabIndex = tab++, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 4) };
            lb.AccessibleName = "Slot " + (i + 1) + " plugin";
            lb.Click += (s, e) => { rb.Checked = true; };
            rbSlot[i] = rb; chkSlot[i] = cb; lblSlot[i] = lb;
            grid.Controls.Add(rb, 0, i); grid.Controls.Add(cb, 1, i); grid.Controls.Add(lb, 2, i);
        }
        t.Controls.Add(grid);

        var slotButtons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, TabIndex = tab++, WrapContents = true, MaximumSize = new Size(600, 0) };
        void B(Button b, string text, string desc, EventHandler h) { b.Text = text; b.AutoSize = true; b.TabIndex = tab++; b.AccessibleDescription = desc; b.Click += h; slotButtons.Controls.Add(b); }
        B(btnChoose, "&Choose plugin...", "Pick a VST2 .dll for the chosen slot. SoundSetup copies it to C:\\ProgramData\\MicTune\\plugins so the audio service can read it. Your original stays where it is.", (s, e) => DoChoose());
        B(btnRemove, "&Take the plugin out of this slot", "Forgets the plugin in the chosen slot and deletes SoundSetup's copy of the file if no other slot uses it. Your original file is not touched.", (s, e) => DoRemove());
        B(btnUp, "&Move up", "Moves the chosen plugin one place earlier in the chain.", (s, e) => { Apply(Vst.MoveSlot(slot, -1), "Slot " + (slot + 1) + " moved up."); Poll(true); });
        B(btnDown, "Move do&wn", "Moves the chosen plugin one place later in the chain.", (s, e) => { Apply(Vst.MoveSlot(slot, +1), "Slot " + (slot + 1) + " moved down."); Poll(true); });
        B(btnAgain, "Try a&gain", "Loads this slot's plugin again. Use it after a plugin crashed its host twice and was blocked.", (s, e) => Apply(Vst.TryAgainSlot(slot), "Loading slot " + (slot + 1) + " again."));
        t.Controls.Add(slotButtons);

        lblTotal.AutoSize = true; lblTotal.TabIndex = tab++; lblTotal.AccessibleName = "Chain latency";
        t.Controls.Add(lblTotal);
        /* 1.7.3.48: the wait budget he can change, next to the figures it moves. Automatic is today's rule; a number he
           picks is used as it is, but the filter never waits more than half a block and clamps what it reads. */
        var waitRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, TabIndex = tab++ };
        var lblWaitName = new Label { Text = "Wait &budget", AutoSize = true, Margin = new Padding(0, 6, 6, 0) };
        cmbWait.DropDownStyle = ComboBoxStyle.DropDownList;
        cmbWait.Items.AddRange(new object[] { "Automatic, a third of a block up to 3 ms", "1 ms", "2 ms", "3 ms", "4 ms", "5 ms" });
        cmbWait.AccessibleName = "Wait budget";
        cmbWait.AccessibleDescription = "Automatic keeps the rule SoundSetup has always used: a third of a block, up to 3 ms. A number you set is used as it is, but never more than half of a block. Up and down change it, and it takes effect at once.";
        cmbWait.SelectedIndexChanged += (s2, e2) =>
        {
            if (loadingWait) return;
            int want = cmbWait.SelectedIndex;
            string? err = Vst.SetWaitSetting(want);
            if (err != null) { Say(err); return; }
            /* 1.7.3.48: only the short confirmation here. The filter applies a change in about half a second and the published
               figures refresh every two, so speaking the sentence now would always speak the "not picked up yet" form and
               nothing would correct it. The sentence is spoken from Poll once the filter's own reading matches, and the two
               are never spoken back to back, because two notifications in a row cut each other off. */
            Say(want == Vst.WaitAuto ? "Wait budget automatic." : "Wait budget " + want + (want == 1 ? " millisecond." : " milliseconds."));
            pendingWaitSay = true; pendingWaitAt = Environment.TickCount64;
            Poll(true);
        };
        waitRow.Controls.Add(lblWaitName); waitRow.Controls.Add(cmbWait);
        t.Controls.Add(waitRow);
        lblWait.AutoSize = true; lblWait.MaximumSize = new Size(600, 0); lblWait.TabIndex = tab++; lblWait.AccessibleName = "Wait budget in use";
        t.Controls.Add(lblWait);
        /* 1.7.3.47: the share that went through unprocessed, on its own line: it is not chain latency, and it changes
           every two seconds, so it must not be read out as part of the latency sentence. */
        lblBlocks.AutoSize = true; lblBlocks.MaximumSize = new Size(600, 0); lblBlocks.TabIndex = tab++; lblBlocks.AccessibleName = "Blocks through the plugins";
        t.Controls.Add(lblBlocks);
        /* 1.7.3.47: how long the plugins actually take, on its own line so the chain sentence stays one thought. */
        lblAnswer.AutoSize = true; lblAnswer.MaximumSize = new Size(600, 0); lblAnswer.TabIndex = tab++; lblAnswer.AccessibleName = "Plugin answer times";
        t.Controls.Add(lblAnswer);

        var lblList = new Label
        {
            Text = "Pa&rameters of the chosen slot. Up and down choose a parameter, left and right change it, Shift with left or right changes it faster, Ctrl with Home or End goes to the lowest or highest value, and Enter types an exact value.", AutoSize = true, MaximumSize = new Size(600, 0), TabIndex = tab++
        };
        lstParams.Width = 520; lstParams.Height = 140; lstParams.TabIndex = tab++;
        lstParams.AccessibleName = "Plugin parameters";
        lstParams.AccessibleDescription = "Each line is one parameter: its name, the value in the plugin's own words, and whether it is a switch, a stepped control or a continuous one. Left and right change the value.";
        lstParams.SelectedIndexChanged += (s, e) => { if (!loading) ShowSelected(); };
        // 1.7.3.37: the list is the way to work. Arrow keys change the value in place, so a parameter never needs the
        // plugin's own window (which cannot open here at all) and never needs a trip to the value box.
        lstParams.KeyDown += (s, e) =>
        {
            switch (e.KeyCode)
            {
                case Keys.Left: e.Handled = true; e.SuppressKeyPress = true; Nudge(-1, e.Shift); break;
                case Keys.Right: e.Handled = true; e.SuppressKeyPress = true; Nudge(+1, e.Shift); break;
                case Keys.PageDown: e.Handled = true; e.SuppressKeyPress = true; Nudge(-1, true); break;
                case Keys.PageUp: e.Handled = true; e.SuppressKeyPress = true; Nudge(+1, true); break;
                case Keys.Home: if (e.Control) { e.Handled = true; e.SuppressKeyPress = true; Nudge(-100, false); } break;   // plain Home still goes to the first parameter
                case Keys.End: if (e.Control) { e.Handled = true; e.SuppressKeyPress = true; Nudge(+100, false); } break;
                case Keys.Enter: e.Handled = true; e.SuppressKeyPress = true; numValue.Focus(); numValue.Select(0, numValue.Text.Length); break;
            }
        };
        t.Controls.Add(lblList); t.Controls.Add(lstParams);

        var lblVal = new Label { Text = "&Value, percent:", AutoSize = true, TabIndex = tab++ };
        numValue.DecimalPlaces = 1; numValue.Minimum = 0; numValue.Maximum = 100; numValue.Increment = 1; numValue.TabIndex = tab++;
        numValue.AccessibleName = "Value of the selected parameter, percent";
        numValue.AccessibleDescription = "0 to 100 percent of the plugin's own range. The plugin shows what it means in the text next to this box.";
        numValue.ValueChanged += (s, e) => ValueChanged(false);
        // 1.7.0.2: Enter saves right away (and says so); leaving the box saves a typed number too
        // 1.7.3.39: CommitTyped already saves and speaks when the typed number is a new one, so only force it when the
        // number was already there (it used to speak every Enter twice).
        numValue.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; e.Handled = true; double was = (double)numValue.Value; CommitTyped(); if ((double)numValue.Value == was) ValueChanged(true); } };
        numValue.Leave += (s, e) => CommitTyped();
        lblDisplay.AutoSize = true; lblDisplay.TabIndex = tab++;
        var valRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, TabIndex = tab++ };
        valRow.Controls.Add(numValue); valRow.Controls.Add(lblDisplay);
        t.Controls.Add(lblVal); t.Controls.Add(valRow);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, TabIndex = tab++, WrapContents = true, MaximumSize = new Size(600, 0) };
        B(btnSave, "&Save preset...", "Saves the chosen slot's current settings to a file.", async (s, e) => await DoSave());
        B(btnLoad, "&Load preset...", "Loads settings saved with Save preset into the chosen slot.", (s, e) => DoLoad());
        btnDone.Text = "&Done"; btnDone.AutoSize = true; btnDone.TabIndex = tab++; btnDone.DialogResult = DialogResult.OK; buttons.Controls.Add(btnDone);
        t.Controls.Add(buttons);
        // 1.7.3.37: say plainly that the plugin's own window is not a way in here, so nobody goes looking for it. Everything
        // a plugin offers is in the list above.
        var note = new Label
        {
            AutoSize = true, MaximumSize = new Size(600, 0), TabIndex = tab++,
            Text = "A plugin's own window cannot open here: it runs inside the audio service, which has no screen. Every parameter it has is in the list above, with its name and the plugin's own value text, so nothing needs that window."
        };
        t.Controls.Add(note);

        Controls.Add(t);
        AcceptButton = btnDone; CancelButton = btnDone;
        timer.Interval = 1000; timer.Tick += (s, e) => Poll(); timer.Start();
        FormClosed += (s, e) => timer.Stop();
        // 1.7.0.3: a number typed but not confirmed is saved when the window is left, minimized away or closed (the box's own Leave event does not fire then)
        Deactivate += (s, e) => CommitTyped();
        FormClosing += (s, e) => { pendingSay = false; CommitTyped(); };
        var chain = Vst.Chain();
        slot = chain.Length > 0 ? chain[0] : 0;
        loading = true; rbSlot[slot].Checked = true; loading = false;
        Poll(true);
        // 1.7.3.37: he comes back to the window to work on parameters, so the parameter list takes the focus, on the
        // parameter he was last on, instead of starting him at the top of the window.
        Shown += (s, e) => { RestoreFocus(); };
    }

    /// <summary>1.7.3.37: puts the keyboard on the parameter list, at the parameter he was last on in this slot.</summary>
    void RestoreFocus()
    {
        if (lstParams.Items.Count == 0) { rbSlot[slot].Focus(); return; }
        int at = focusAt.TryGetValue(slot, out int i) && i >= 0 && i < lstParams.Items.Count ? i : 0;
        lstParams.SelectedIndex = at;
        lstParams.Focus();
        if (lstParams.Items.Count > 0) lstParams.TopIndex = Math.Max(0, at - 3);
    }

    /// <summary>1.7.3.39: a line for the screen reader, from this window as well as through the app's status box. The status
    /// box belongs to the main window, and while this dialog has the focus its notification is not always announced; the
    /// notification raised here comes from the focused window, so the parameter list cannot be silent on an arrow press.</summary>
    void Say(string text)
    {
        /* 1.7.3.41: one announcement, not two. The status box in the main window is read by its own live region, and the
           notification raised here comes from the window that has the focus, so doing both read every parameter out
           twice. While this window is open, this is the one that speaks. */
        try
        {
            AccessibilityObject?.RaiseAutomationNotification(
                System.Windows.Forms.Automation.AutomationNotificationKind.Other,
                System.Windows.Forms.Automation.AutomationNotificationProcessing.ImportantMostRecent, text);
        }
        catch { }
    }

    void Apply(string? error, string ok) { if (error != null) { MessageBox.Show(this, error, "SoundSetup VST", MessageBoxButtons.OK, MessageBoxIcon.Warning); say(error); } else if (ok.Length > 0) say(ok); }

    /// <summary>The plugin file name of one slot, as a person reads it, or "(no plugin)".</summary>
    static string NameOf(int s)
    {
        string f = Vst.SlotPlugin(s);
        if (f.Length == 0) return "(no plugin)";
        try { return Path.GetFileNameWithoutExtension(f); } catch { return f; }
    }

    void Poll(bool first = false)
    {
        loading = true;
        chkOn.Checked = Vst.HostOn();
        var chain = Vst.Chain();
        int rate = 48000;
        for (int i = 0; i < Slots; i++)
        {
            var si = Vst.ReadInfo(i);
            if (si != null && si.Rate > 0) rate = si.Rate;
            string name = NameOf(i);
            bool has = name != "(no plugin)";
            chkSlot[i].Enabled = has;
            chkSlot[i].Checked = has && Vst.SlotOn(i);
            int pos = Array.IndexOf(chain, i);
            string where = pos < 0 ? "not in the chain" : (pos + 1) + (pos == 0 ? "st, first" : pos == 1 ? "nd, second" : pos == 2 ? "rd, third" : "th, last");
            if (pos > 2) where = (pos + 1) + "th, last";
            if (!has) lblSlot[i].Text = "(no plugin)";
            else
            {
                double ms = (si?.Delay ?? 0) * 1000.0 / rate;
                string state = si == null ? "not loaded yet" : si.Loaded ? (si.Delay > 0 ? "loaded, " + ms.ToString("0.0") + " ms" : "loaded, no delay") : "not loaded";
                lblSlot[i].Text = where + ": " + name + " (" + state + ")";
            }
        }
        var perSlot = new int[Slots];
        double totalMs = Vst.ChainLatencyMs(rate, out perSlot);
        int totalSamples = 0; foreach (int d in perSlot) totalSamples += d;
        int running = 0; for (int i = 0; i < Slots; i++) if (Array.IndexOf(chain, i) >= 0 && Vst.SlotOn(i) && NameOf(i) != "(no plugin)") running++;
        lblTotal.Text = chain.Length == 0
            ? "Chain: no plugins. The sound goes through the own mic filter only."
            : "Chain: " + running + (running == 1 ? " plugin" : " plugins") + ". Latency " + totalSamples + " samples (" + totalMs.ToString("0.0") + " ms) at " + (rate / 1000.0).ToString("0.0#") + " kHz.";
        /* 1.7.3.47: and what the plugins actually managed, in the same sentence diagnose prints. He could not see the
           share of blocks that went through unprocessed, and that is what he was hearing. */
        int waitSet = Vst.WaitSetting();
        loadingWait = true;
        int wantIndex = waitSet == Vst.WaitAuto ? 0 : Math.Clamp(waitSet, Vst.WaitMinMs, Vst.WaitMaxMs);
        if (cmbWait.SelectedIndex != wantIndex) cmbWait.SelectedIndex = wantIndex;
        loadingWait = false;
        int waitInUseSet = Vst.WaitSettingInUse();
        lblWait.Text = chain.Length == 0 ? "" : Vst.WaitSentence(waitSet, Vst.WaitMsInUse(), Vst.RunningSlots(), waitInUseSet);
        /* 1.7.3.48: now that the filter's own reading is the value he set, say what is really in force. Said once, and only
           when it is the settled sentence. The 15 s bound is for the case where it never settles (VST off, no chain): he
           has had the confirmation, and a sentence arriving much later would be a surprise. */
        /* 1.7.3.48: the bound is checked before the chain guard, or it would never run in the case it exists for: a budget
           set while there is no chain, and a plugin added inside the same window, would speak minutes later. */
        if (pendingWaitSay && Environment.TickCount64 - pendingWaitAt > 15000) pendingWaitSay = false;
        if (pendingWaitSay && chain.Length > 0)
        {
            bool settled = waitInUseSet == waitSet;
            if (settled) { Say(lblWait.Text); pendingWaitSay = false; }
        }
        Vst.LiveCounts(out long blocksThrough, out long blocksUnprocessed);
        lblBlocks.Text = chain.Length == 0 ? "" : Vst.BlockSentence(blocksThrough, blocksUnprocessed);
        Vst.LiveAnswerTimes(out long[] ap50, out long[] ap99, out long[] amiss, out long[] alate, out long[] abusy);
        lblAnswer.Text = chain.Length == 0 ? "" : Vst.AnswerSentence(ap50, ap99, amiss, alate, abusy);
        info = Vst.ReadInfo(slot);
        string text = Vst.StateText(info, chkOn.Checked, Vst.HostExeThere(), Vst.HostRunning(), Vst.SlotLiveState(slot));
        if (txtStatus.Text != text) txtStatus.Text = text;
        bool hasSel = info != null && info.Loaded;
        btnSave.Enabled = hasSel; btnLoad.Enabled = NameOf(slot) != "(no plugin)"; lstParams.Enabled = hasSel; numValue.Enabled = hasSel && lstParams.SelectedIndex >= 0;
        btnRemove.Enabled = NameOf(slot) != "(no plugin)";
        int at = Array.IndexOf(chain, slot);
        btnUp.Enabled = at > 0; btnDown.Enabled = at >= 0 && at < chain.Length - 1;
        if (info != null && info.Loaded && (first || info.Updated != lastStamp || lstParams.Items.Count != info.Params.Count))
        {
            lastStamp = info.Updated;
            int sel = lstParams.SelectedIndex;
            lstParams.Items.Clear(); values.Clear();
            var saved = Vst.SlotParams(slot);   // 1.7.0.2: what SoundSetup saved wins over the plugin's read-back (the read-back can lag behind or snap)
            foreach (var p in info.Params)
            {
                double shown = saved.TryGetValue(p.Index, out double sv) ? sv : p.Value;
                values[p.Index] = shown;
                lstParams.Items.Add(Line(p, shown));
            }
            if (lstParams.Items.Count > 0) lstParams.SelectedIndex = sel >= 0 && sel < lstParams.Items.Count ? sel : 0;
        }
        else if (info == null || !info.Loaded) { lstParams.Items.Clear(); values.Clear(); lblDisplay.Text = ""; }
        loading = false;
        // 1.7.3.37: the plugin's own words for the value that was just changed, said once when the host reports them.
        if (SayPluginValue && pendingSay && info != null && info.Loaded && pendingIndex >= 0 && pendingSlot == slot)
        {
            var pp = info.Params.FirstOrDefault(x => x.Index == pendingIndex);
            string now = pp == null ? "" : (pp.Display + " " + pp.Label).Trim();
            /* 1.7.3.39: only when the plugin has actually reported something new. A poll that arrives before the host has
               rewritten its file still shows the old text; announcing it and clearing the flag spoke the previous value
               and never corrected it. */
            if (now.Length > 0 && !string.Equals(now, pendingWas, StringComparison.Ordinal))
            {
                Say((pp!.Name + ": " + now).Trim());   // the plugin's own value, in its own words
                pendingSay = false;
            }
            else if (Environment.TickCount64 - pendingAt > 3000) pendingSay = false;   // give up after a few seconds
        }
        ShowSelected();
    }

    /// <summary>1.7.3.37: one parameter as the screen reader reads it: name, the plugin's own value and unit, and whether
    /// it is a switch, a stepped control or continuous.</summary>
    static string Line(VstParam p, double value)
    {
        string unit = (p.Display + " " + p.Label).Trim();
        string how = p.Kind switch
        {
            VstParamKind.Switch => value < 0.5 ? "switch, off" : "switch, on",
            VstParamKind.Stepped => "step " + Math.Round(value * (Math.Max(2, p.Steps) - 1) + 1) + " of " + Math.Max(2, p.Steps),
            _ => "continuous, " + (value * 100).ToString("0.#") + " percent",
        };
        return p.Name + ": " + (unit.Length > 0 ? unit : (value * 100).ToString("0.#") + " percent") + ", " + how;
    }

    /// <summary>1.7.3.37: left and right in the list. A switch flips, a stepped parameter moves one step, a continuous one
    /// moves a hundredth (a tenth with Shift), and the new value is spoken with the parameter's name and kind.</summary>
    void Nudge(int direction, bool coarse)
    {
        if (loading || info == null || !info.Loaded || lstParams.SelectedIndex < 0 || lstParams.SelectedIndex >= info.Params.Count) return;
        var p = info.Params[lstParams.SelectedIndex];
        double cur = values.TryGetValue(p.Index, out double v) ? v : p.Value;
        double next = direction <= -100 ? 0 : direction >= 100 ? 1 : Vst.StepValue(p, cur, direction, coarse);
        if (Math.Abs(next - cur) < 1e-9)
        {
            say(Line(p, cur) + (cur >= 0.999 ? ", at the highest value" : cur <= 0.001 ? ", at the lowest value" : ""));
            return;
        }
        values[p.Index] = next;
        string? err = Vst.SetSlotParam(slot, p.Index, next);
        if (err != null) { MessageBox.Show(this, err, "SoundSetup VST", MessageBoxButtons.OK, MessageBoxIcon.Warning); say(err); return; }
        // the line is rewritten with what we know now, and spoken with the plugin's own words as soon as it reports them
        int at = lstParams.SelectedIndex;
        loading = true; lstParams.Items[at] = Line(p, next); loading = false;
        Say(Vst.SpeakParam(p, "", "", next));
        pendingSay = true; pendingIndex = p.Index; pendingSlot = slot; pendingAt = Environment.TickCount64;
        pendingWas = (p.Display + " " + p.Label).Trim();
    }

    void ShowSelected()
    {
        if (info == null || lstParams.SelectedIndex < 0 || lstParams.SelectedIndex >= info.Params.Count) return;
        focusAt[slot] = lstParams.SelectedIndex;   // 1.7.3.37: where he was in this slot's list
        var p = info.Params[lstParams.SelectedIndex];
        bool was = loading; loading = true;
        double v = values.TryGetValue(p.Index, out double cur) ? cur : p.Value;
        numValue.Value = (decimal)Math.Clamp(v * 100, 0, 100);
        lblDisplay.Text = $"{p.Display} {p.Label}".Trim();
        numValue.Enabled = info.Loaded;
        loading = was;
    }

    /// <summary>A typed number that was not committed yet (NumericUpDown does that itself only when focus leaves): read the text and set the value.</summary>
    void CommitTyped()
    {
        if (decimal.TryParse(numValue.Text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.CurrentCulture, out decimal d))
        {
            d = Math.Round(Math.Clamp(d, numValue.Minimum, numValue.Maximum), 1);
            if (d != numValue.Value) numValue.Value = d;
        }
    }

    void ValueChanged(bool force)
    {
        if (loading || info == null || lstParams.SelectedIndex < 0 || lstParams.SelectedIndex >= info.Params.Count) return;
        var p = info.Params[lstParams.SelectedIndex];
        double v = (double)numValue.Value / 100.0;
        if (!force && values.TryGetValue(p.Index, out double old) && Math.Abs(old - v) < 1e-9) return;
        values[p.Index] = v;
        string? err = Vst.SetSlotParam(slot, p.Index, v);   // only this parameter of this slot is written; the other saved values stay as they are
        Say(err ?? Vst.SpeakParam(p, "", "", v) + ", saved");
        if (err == null) { pendingSay = true; pendingIndex = p.Index; pendingSlot = slot; pendingAt = Environment.TickCount64; pendingWas = (p.Display + " " + p.Label).Trim(); int at = lstParams.SelectedIndex; if (at >= 0) { loading = true; lstParams.Items[at] = Line(p, v); loading = false; } }
        if (err != null) MessageBox.Show(this, err, "SoundSetup VST", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    void DoChoose()
    {
        using var d = new OpenFileDialog { Title = "Choose a VST2 plugin (.dll) for slot " + (slot + 1), Filter = "VST2 plugin (*.dll)|*.dll", CheckFileExists = true };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        string? err = Vst.ImportInto(slot, d.FileName);
        if (err != null) { MessageBox.Show(this, err, "SoundSetup VST", MessageBoxButtons.OK, MessageBoxIcon.Warning); say(err); return; }
        Say("Plugin copied into slot " + (slot + 1) + ". The host loads it within a second when the chain is on and an app uses the microphone.");
        lastStamp = ""; Poll(true);
        MessageBox.Show(this, "The plugin was copied into slot " + (slot + 1) + ". Tick \"Use the VST chain\" to send the sound through it. The status line tells you if it loaded.", "SoundSetup VST");
    }

    void DoRemove()
    {
        if (MessageBox.Show(this, "Take the plugin out of slot " + (slot + 1) + " and delete SoundSetup's copy of the file? Its settings are forgotten. Your original file is not touched.", "SoundSetup VST", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        Apply(Vst.ClearSlot(slot), "Slot " + (slot + 1) + " emptied.");
        lastStamp = ""; Poll(true);
    }

    async Task DoSave()
    {
        string? err = Vst.RefreshSlot(slot);
        if (err != null) { Apply(err, ""); return; }
        await Task.Delay(1500);
        var cur = Vst.ReadInfo(slot);
        if (cur == null || !cur.Loaded) { Apply("No plugin is loaded in slot " + (slot + 1) + ", so there is nothing to save.", ""); return; }
        using var d = new SaveFileDialog { Title = "Save the plugin settings", Filter = "SoundSetup VST preset (*.mtvst)|*.mtvst", FileName = "preset.mtvst", OverwritePrompt = true };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            File.WriteAllText(d.FileName, Vst.PresetText(Vst.SlotPlugin(slot), cur, cur.Params.Select(p => (p.Index, p.Value))));
            say("Preset saved: " + d.FileName + (cur.ChunkBase64.Length > 0 ? " (with the plugin's own saved state)." : " (parameters only, this plugin has no saved state)."));
        }
        catch (Exception ex) { Apply("Could not save the preset: " + ex.Message, ""); }
    }

    void DoLoad()
    {
        using var d = new OpenFileDialog { Title = "Load plugin settings", Filter = "SoundSetup VST preset (*.mtvst)|*.mtvst", CheckFileExists = true };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var pr = Vst.ParsePreset(File.ReadAllText(d.FileName));
            if (pr == null) { Apply("That file is not a SoundSetup VST preset.", ""); return; }
            if (pr.Value.plugin.Length > 0 && !string.Equals(pr.Value.plugin, Vst.SlotPlugin(slot), StringComparison.OrdinalIgnoreCase)
                && MessageBox.Show(this, "This preset was saved for " + pr.Value.plugin + ", not for the plugin in slot " + (slot + 1) + ". Load it anyway?", "SoundSetup VST", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Apply(Vst.SetSlotState(slot, pr.Value.chunk, pr.Value.values), "Preset loaded into slot " + (slot + 1) + ". The host applies it within a second.");
            lastStamp = ""; Poll(true);
        }
        catch (Exception ex) { Apply("Could not read the preset: " + ex.Message, ""); }
    }
}
