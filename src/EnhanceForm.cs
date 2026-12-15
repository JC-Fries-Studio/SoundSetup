namespace SoundSetup;

/// <summary>
/// The Equalizer, compressor and s-boost window (Alt+E in the main window). Every change is heard right away;
/// there is nothing to save. Keyboard only, every control has a label that screen readers read.
/// </summary>
sealed class EnhanceForm : Form
{
    readonly ComboBox cmbEq = new();
    readonly ComboBox cmbLowCut = new();
    readonly NumericUpDown numBass = Db(), numLowMid = Db(), numPresence = Db(), numTreble = Db(), numPreamp = Db();
    readonly ComboBox cmbComp = new();
    readonly NumericUpDown numThreshold = new() { Minimum = -60, Maximum = 0, Increment = 1, DecimalPlaces = 0 };
    readonly NumericUpDown numRatio = new() { Minimum = 1, Maximum = 20, Increment = 0.5m, DecimalPlaces = 1 };
    readonly NumericUpDown numAttack = new() { Minimum = 1, Maximum = 200, Increment = 1, DecimalPlaces = 0 };
    readonly NumericUpDown numRelease = new() { Minimum = 10, Maximum = 2000, Increment = 10, DecimalPlaces = 0 };
    readonly NumericUpDown numMakeup = new() { Minimum = 0, Maximum = 24, Increment = 0.5m, DecimalPlaces = 1 };
    readonly ComboBox cmbSBoost = new();
    readonly NumericUpDown numSBoost = new() { Minimum = 0, Maximum = 12, Increment = 0.5m, DecimalPlaces = 1 };
    readonly NumericUpDown numSFreq = new() { Minimum = 3000, Maximum = 10000, Increment = 100, DecimalPlaces = 0 };
    readonly NumericUpDown numSSens = new() { Minimum = -22, Maximum = -2, Increment = 1, DecimalPlaces = 0 };
    readonly NumericUpDown numSRelease = new() { Minimum = 5, Maximum = 100, Increment = 5, DecimalPlaces = 0 };
    readonly Button btnOff = new();
    readonly Button btnCompare = new();
    readonly Button btnDone = new();
    readonly Button btnSavePreset = new();
    readonly Button btnDeletePreset = new();
    readonly Label purpose = new();

    /// <summary>1.7.3.27: the built-in presets, in the order of the combo box, and his own saved ones after them.</summary>
    readonly EqPreset[] builtin = Enum.GetValues<EqPreset>();
    readonly List<SavedPreset> mine;
    readonly Action<string, EnhanceParams> onSavePreset;
    readonly Action<string> onDeletePreset;

    readonly Action<EnhanceParams, string?> changed;
    readonly Func<Task> compare;
    EnhanceParams current;
    bool loading = true;

    static NumericUpDown Db() => new() { Minimum = -12, Maximum = 12, Increment = 0.5m, DecimalPlaces = 1 };

    public EnhanceForm(EnhanceParams start, Action<EnhanceParams, string?> onChanged, Func<Task> onCompare, string note,
        List<SavedPreset> savedPresets, Action<string, EnhanceParams> savePreset, Action<string> deletePreset)
    {
        current = start.Clamped();
        changed = onChanged;
        compare = onCompare;
        mine = savedPresets;
        onSavePreset = savePreset;
        onDeletePreset = deletePreset;
        Text = "Equalizer, compressor and S-boost - SoundSetup";
        AutoScaleMode = AutoScaleMode.Font;
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;

        var t = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, Padding = new Padding(12), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 340));
        int tab = 0;

        var intro = new Label { Text = note, AutoSize = true, MaximumSize = new Size(560, 0), TabIndex = tab++ };
        t.Controls.Add(intro); t.SetColumnSpan(intro, 2);

        Row(t, "E&qualizer preset:", cmbEq, "Natural turns the equalizer off. Clear voice is a good first try. No preset brings a low cut: the low cut below is yours to set, and the presets leave it alone.", ref tab);
        cmbEq.DropDownStyle = ComboBoxStyle.DropDownList;
        FillPresetItems();
        purpose.AutoSize = true; purpose.MaximumSize = new Size(560, 0); purpose.TabIndex = tab++;
        purpose.AccessibleName = "What this preset is for";
        t.Controls.Add(purpose); t.SetColumnSpan(purpose, 2);

        Row(t, "&Low cut, removes rumble below:", cmbLowCut, "A cut of 12 dB for every octave below this frequency, so it is already 3 dB down at the frequency itself and 6 dB down at half of it. That takes rumble, desk bumps and fan noise, and it also takes the weight out of a deep voice, so choose Off to keep the bottom of your voice. No preset brings one; this is yours to set, and every preset leaves it as you set it. The voice clean-up's own 50 Hz high-pass is there whenever voice clean-up is on, so a cut here comes on top of it.", ref tab);
        cmbLowCut.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var hz in EnhanceParams.LowCutChoices) cmbLowCut.Items.Add(hz == 0 ? "Off" : hz + " Hz");

        Row(t, "&Bass, 120 Hz, dB:", numBass, "Fullness and boom. Plus is more, minus is less.", ref tab);
        Row(t, "Low-m&id, 300 Hz, dB:", numLowMid, "Muddy or boxy sound. Turn it down for a clearer voice.", ref tab);
        Row(t, "&Presence, 3500 Hz, dB:", numPresence, "How clearly words come through. Plus is clearer, minus is softer.", ref tab);
        Row(t, "&Treble, 8000 Hz, dB:", numTreble, "Air and brightness. Turn it down if S sounds are sharp.", ref tab);
        Row(t, "Equalizer pre&amp, dB:", numPreamp, "Volume before the equalizer. Turn it down when you boost bands a lot.", ref tab);

        Row(t, "&Compressor:", cmbComp, "Evens out loud and quiet parts of your voice. Medium is a good first try.", ref tab);
        cmbComp.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (CompPreset p in Enum.GetValues<CompPreset>()) cmbComp.Items.Add(EnhanceParams.CompName(p));

        Row(t, "T&hreshold, dB:", numThreshold, "Sound louder than this is turned down. Lower means the compressor works more often.", ref tab);
        Row(t, "&Ratio, to 1:", numRatio, "How strongly loud sound is turned down. 2 is gentle, 5 is strong.", ref tab);
        Row(t, "Attac&k, milliseconds:", numAttack, "How fast the compressor reacts to loud sound.", ref tab);
        Row(t, "Relea&se, milliseconds:", numRelease, "How fast it lets go after the loud sound.", ref tab);
        Row(t, "&Makeup gain, dB:", numMakeup, "Makes the whole voice louder again after compressing.", ref tab);

        Row(t, "&Weak S fix (S-boost):", cmbSBoost, "Lifts only your S sound, and only while an S is heard. Normal is a good first try. Weak mic and Tinny mic are made for a weak or thin microphone.", ref tab);
        cmbSBoost.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (SBoostPreset p in Enum.GetValues<SBoostPreset>()) cmbSBoost.Items.Add(EnhanceParams.SBoostName(p));
        Row(t, "Boost amo&unt, dB:", numSBoost, "The most it adds to your S. 3 is light, 6 is normal, 9 or more is strong.", ref tab);
        Row(t, "Band fr&equency, Hz:", numSFreq, "Where your S sounds. 6000 fits most voices. Lower it (5000) if your S is dull, raise it (7000) if your S is already thin.", ref tab);
        Row(t, "Sensiti&vity, dB:", numSSens, "Lower, like -22, hears a weaker S. Higher, like -14, acts only on a strong S. Raise it if other sounds get sharp.", ref tab);
        Row(t, "S-boost &fade out, milliseconds:", numSRelease, "How fast the lift lets go after the S. Higher is smoother, lower is quicker.", ref tab);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, TabIndex = tab++ };
        btnCompare.Text = "Compare o&n and off"; btnCompare.AutoSize = true;
        btnCompare.AccessibleDescription = "Plays your last Test twice: first mono without equalizer, compressor and S-boost, then with them. It leaves out mains hum removal, so a hum you still hear is in both halves of the comparison.";
        btnCompare.Click += async (s, e) => { btnCompare.Enabled = false; try { await compare(); } finally { btnCompare.Enabled = true; } };
        btnOff.Text = "Turn all &off"; btnOff.AutoSize = true;
        btnOff.Click += (s, e) => { current = current.WithEqPreset(EqPreset.Natural).WithCompPreset(CompPreset.Off).WithSBoostPreset(SBoostPreset.Off); Fill(); changed(current, "Equalizer, compressor and S-boost off."); };
        btnDone.Text = "&Done"; btnDone.AutoSize = true; btnDone.DialogResult = DialogResult.OK;
        buttons.Controls.Add(btnCompare);
        btnSavePreset.Text = "Save as m&y preset..."; btnSavePreset.AutoSize = true;
        btnSavePreset.AccessibleDescription = "Saves everything in this window under a name you choose, so you can pick it again from the preset list. It is kept with your settings, so it is still there after an update.";
        btnSavePreset.Click += (s, e) => SaveAsPreset();
        btnDeletePreset.Text = "For&get my preset..."; btnDeletePreset.AutoSize = true;
        btnDeletePreset.AccessibleDescription = "Deletes the preset you saved. The sound stays as it is now.";
        btnDeletePreset.Click += (s, e) => DeleteMyPreset();
        buttons.Controls.Add(btnSavePreset); buttons.Controls.Add(btnDeletePreset);
        buttons.Controls.Add(btnOff); buttons.Controls.Add(btnDone);
        t.Controls.Add(buttons); t.SetColumnSpan(buttons, 2);

        Controls.Add(t);
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        AcceptButton = btnDone; CancelButton = btnDone;

        Fill();
        loading = false;

        cmbEq.SelectedIndexChanged += (s, e) =>
        {
            if (loading || cmbEq.SelectedIndex < 0) return;
            int idx = cmbEq.SelectedIndex;
            if (idx < builtin.Length)
            {
                var p = builtin[idx];
                current = current.WithSoundPreset(p);
                Fill();
                string msg = "Equalizer: " + EnhanceParams.EqName(p) + ".";
                if (EnhanceParams.CompanionComp(p) is CompPreset cc) msg += " Compressor: " + EnhanceParams.CompName(cc) + ".";
                changed(current, msg + " " + EnhanceParams.EqPurpose(p));
                return;
            }
            int at = idx - builtin.Length;
            if (at < 0 || at >= mine.Count) return;
            var sp = mine[at];
            current = sp.Values;
            Fill();
            changed(current, "Your preset " + sp.Name + ".");
        };
        cmbComp.SelectedIndexChanged += (s, e) =>
        {
            if (loading || cmbComp.SelectedIndex < 0) return;
            var p = (CompPreset)cmbComp.SelectedIndex;
            current = current.WithCompPreset(p);
            Fill();
            changed(current, "Compressor: " + EnhanceParams.CompName(p) + ".");
        };
        cmbSBoost.SelectedIndexChanged += (s, e) =>
        {
            if (loading || cmbSBoost.SelectedIndex < 0) return;
            var p = (SBoostPreset)cmbSBoost.SelectedIndex;
            current = current.WithSBoostPreset(p);
            Fill();
            changed(current, "S-boost: " + EnhanceParams.SBoostName(p) + ".");
        };
        foreach (var c in new Control[] { numSBoost, numSFreq, numSSens, numSRelease })
            Hook(c, () =>
            {
                current = current with
                {
                    SBoost = SBoostPreset.Custom,
                    SBoostDb = (double)numSBoost.Value, SBoostFreqHz = (int)numSFreq.Value,
                    SBoostSensDb = (double)numSSens.Value, SBoostReleaseMs = (double)numSRelease.Value,
                };
                SetCombo(cmbSBoost, (int)SBoostPreset.Custom);
            });
        foreach (var c in new Control[] { cmbLowCut, numBass, numLowMid, numPresence, numTreble, numPreamp })
            Hook(c, () =>
            {
                current = current with
                {
                    // 1.7.3.27: the low cut is its own setting, so moving it does not turn a preset into Custom.
                    Eq = c == cmbLowCut ? current.Eq : EqPreset.Custom,
                    LowCutHz = EnhanceParams.LowCutChoices[Math.Max(0, cmbLowCut.SelectedIndex)],
                    BassDb = (double)numBass.Value, LowMidDb = (double)numLowMid.Value, PresenceDb = (double)numPresence.Value,
                    TrebleDb = (double)numTreble.Value, PreampDb = (double)numPreamp.Value,
                };
                SetCombo(cmbEq, EqIndexFor(current));
                UpdatePresetButtons();
            });
        foreach (var c in new Control[] { numThreshold, numRatio, numAttack, numRelease, numMakeup })
            Hook(c, () =>
            {
                current = current with
                {
                    Comp = CompPreset.Custom,
                    ThresholdDb = (double)numThreshold.Value, Ratio = (double)numRatio.Value, AttackMs = (double)numAttack.Value,
                    ReleaseMs = (double)numRelease.Value, MakeupDb = (double)numMakeup.Value,
                };
                SetCombo(cmbComp, (int)CompPreset.Custom);
            });
    }

    void Hook(Control c, Action update)
    {
        void Go(object? s, EventArgs e)
        {
            if (loading) return;
            update();
            changed(current, null); // no spoken message on every step: the screen reader already reads the new value
        }
        if (c is NumericUpDown n) n.ValueChanged += Go;
        else if (c is ComboBox cb) cb.SelectedIndexChanged += Go;
    }

    void SetCombo(ComboBox c, int index)
    {
        bool was = loading; loading = true;
        c.SelectedIndex = index;
        loading = was;
    }

    static void Set(NumericUpDown n, double v) => n.Value = Math.Clamp((decimal)v, n.Minimum, n.Maximum);

    void Fill()
    {
        bool was = loading; loading = true;
        var e = current;
        cmbEq.SelectedIndex = EqIndexFor(e);
        int lc = Array.IndexOf(EnhanceParams.LowCutChoices, e.LowCutHz);
        cmbLowCut.SelectedIndex = lc < 0 ? 0 : lc;
        Set(numBass, e.BassDb); Set(numLowMid, e.LowMidDb); Set(numPresence, e.PresenceDb); Set(numTreble, e.TrebleDb); Set(numPreamp, e.PreampDb);
        cmbComp.SelectedIndex = (int)e.Comp;
        Set(numThreshold, e.ThresholdDb); Set(numRatio, e.Ratio); Set(numAttack, e.AttackMs); Set(numRelease, e.ReleaseMs); Set(numMakeup, e.MakeupDb);
        cmbSBoost.SelectedIndex = (int)e.SBoost;
        Set(numSBoost, e.SBoostDb); Set(numSFreq, e.SBoostFreqHz); Set(numSSens, e.SBoostSensDb); Set(numSRelease, e.SBoostReleaseMs);
        loading = was;
        ShowPurpose();
        UpdatePresetButtons();
    }

    // ---------------- 1.7.3.27: presets in the list, and his own saved ones ----------------

    void FillPresetItems() => FillPresetItems(cmbEq);

    /// <summary>The built-in presets first, then his own, so the index says which one is which.</summary>
    void FillPresetItems(ComboBox c)
    {
        c.Items.Clear();
        foreach (var p in builtin) c.Items.Add(EnhanceParams.EqName(p));
        foreach (var sp in mine) c.Items.Add("My preset: " + sp.Name);
    }

    /// <summary>The combo index of these values: one of his own presets when the sound is exactly one of them, otherwise the built-in one.</summary>
    int EqIndexFor(EnhanceParams e)
    {
        for (int i = 0; i < mine.Count; i++) if (SameSound(mine[i].Values, e)) return builtin.Length + i;
        int at = Array.IndexOf(builtin, e.Eq);
        return at < 0 ? 0 : at;
    }

    /// <summary>Two settings that sound the same. The low cut is left out: it is his own setting, not part of a preset.</summary>
    static bool SameSound(EnhanceParams a, EnhanceParams b) => (a with { LowCutHz = 0 }) == (b with { LowCutHz = 0 });

    void ShowPurpose()
    {
        int idx = cmbEq.SelectedIndex;
        if (idx >= 0 && idx < builtin.Length) purpose.Text = EnhanceParams.EqPurpose(builtin[idx]);
        else if (idx >= builtin.Length && idx - builtin.Length < mine.Count) purpose.Text = "Your own preset: " + mine[idx - builtin.Length].Name + ".";
        else purpose.Text = "";
        // 1.7.3.29: the same words on the combo, so a screen reader can read what the preset is for at any time, not only
        // in the moment it was chosen.
        cmbEq.AccessibleDescription = purpose.Text.Length > 0 ? purpose.Text + " No preset brings a low cut." : "Natural turns the equalizer off.";
    }

    void UpdatePresetButtons()
    {
        bool savedSelected = cmbEq.SelectedIndex >= builtin.Length && cmbEq.SelectedIndex - builtin.Length < mine.Count;
        btnDeletePreset.Enabled = savedSelected;
    }

    void SaveAsPreset()
    {
        string? name = AskName("Save as my preset", "Name for this preset:", SuggestName());
        if (name == null) return;
        var clean = SavedPreset.CleanName(name);
        if (clean.Length == 0) return;
        bool replaced = mine.Exists(p => string.Equals(p.Name, clean, StringComparison.OrdinalIgnoreCase));
        onSavePreset(clean, current);
        bool was = loading; loading = true;
        FillPresetItems(cmbEq);
        cmbEq.SelectedIndex = EqIndexFor(current);
        loading = was;
        ShowPurpose();
        UpdatePresetButtons();
        changed(current, (replaced ? "Your preset " + clean + " was replaced." : "Saved as your preset " + clean + ".") +
            " It is in the preset list, and it stays after an update.");
    }

    void DeleteMyPreset()
    {
        int idx = cmbEq.SelectedIndex;
        if (idx < builtin.Length || idx - builtin.Length >= mine.Count) return;
        string name = mine[idx - builtin.Length].Name;
        var answer = MessageBox.Show(this, "Delete your preset \"" + name + "\"? The sound stays as it is now.", "Delete preset",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes) return;
        onDeletePreset(name);
        bool was = loading; loading = true;
        FillPresetItems(cmbEq);
        cmbEq.SelectedIndex = EqIndexFor(current);
        loading = was;
        ShowPurpose();
        UpdatePresetButtons();
        changed(current, "Deleted your preset " + name + ". The sound stays as it is.");
    }

    /// <summary>A starting name: the preset he has now, without the hint in brackets.</summary>
    string SuggestName()
    {
        int idx = cmbEq.SelectedIndex;
        if (idx >= builtin.Length && idx - builtin.Length < mine.Count) return mine[idx - builtin.Length].Name;
        string n = EnhanceParams.EqName(current.Eq);
        int k = n.IndexOf('(');
        if (k > 0) n = n[..k];
        return n.Trim();
    }

    /// <summary>A small window with one box: the name. Keyboard first, the box has focus and Enter saves.</summary>
    string? AskName(string title, string label, string suggestion)
    {
        using var f = new Form
        {
            Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, Font = Font,
            AutoScaleMode = AutoScaleMode.Font, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        };
        var l = new Label { Text = label, AutoSize = true, TabIndex = 0 };
        var box = new TextBox { Text = suggestion, Width = 320, TabIndex = 1 };
        box.AccessibleName = "Preset name";
        box.AccessibleDescription = "Type a name for your preset, then press Enter.";
        var ok = new Button { Text = "Save", DialogResult = DialogResult.OK, AutoSize = true, TabIndex = 2 };
        ok.AccessibleDescription = "Saves the preset under this name. Enter does the same.";
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, TabIndex = 3 };
        cancel.AccessibleDescription = "Saves nothing. Escape does the same.";
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        buttons.Controls.Add(cancel); buttons.Controls.Add(ok);
        var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(12) };
        t.Controls.Add(l); t.Controls.Add(box); t.Controls.Add(buttons);
        f.Controls.Add(t);
        f.AcceptButton = ok; f.CancelButton = cancel;
        f.Shown += (s, e) => { box.Focus(); box.SelectAll(); };
        return f.ShowDialog(this) == DialogResult.OK ? box.Text : null;
    }

    static void Row(TableLayoutPanel t, string label, Control c, string description, ref int tab)
    {
        var l = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, TabIndex = tab++ };
        c.TabIndex = tab++;
        c.Dock = DockStyle.Fill;
        c.AccessibleName = label.Replace("&", "").TrimEnd(':');
        c.AccessibleDescription = description;
        t.Controls.Add(l);
        t.Controls.Add(c);
    }
}
