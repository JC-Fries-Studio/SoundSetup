namespace SoundSetup;

/// <summary>
/// The Voice clean-up window (Alt+Z in the main window). Every change is heard right away. Keyboard only,
/// every control has a label that screen readers read.
/// </summary>
sealed class VoiceForm : Form
{
    readonly ComboBox cmbPreset = new();
    readonly ComboBox cmbHighPass = new();
    readonly NumericUpDown numNoise = new() { Minimum = 0, Maximum = 20, Increment = 1, DecimalPlaces = 0 };
    readonly CheckBox chkGate = new();
    readonly NumericUpDown numGate = new() { Minimum = -70, Maximum = -25, Increment = 1, DecimalPlaces = 0 };
    readonly NumericUpDown numRange = new() { Minimum = 3, Maximum = 40, Increment = 1, DecimalPlaces = 0 };
    readonly CheckBox chkClick = new();
    readonly CheckBox chkLimiter = new();
    readonly Button btnOff = new();
    readonly Button btnDone = new();

    readonly Action<VoiceParams, string?> changed;
    VoiceParams current;
    bool loading = true;

    public VoiceForm(VoiceParams start, Action<VoiceParams, string?> onChanged, string note)
    {
        current = start.Clamped();
        changed = onChanged;
        Text = "Voice clean-up - SoundSetup";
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

        Row(t, "&Preset:", cmbPreset, "Off does not touch the sound. Voice is a good first try. Strong noise is for a fan, hiss or a noisy room. Changing any value below makes it Custom.", ref tab);
        cmbPreset.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (VoicePreset p in Enum.GetValues<VoicePreset>()) cmbPreset.Items.Add(VoiceParams.Name(p));

        Row(t, "&High-pass, removes rumble below:", cmbHighPass, "Removes low rumble, desk bumps and fan hum below this frequency.", ref tab);
        cmbHighPass.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var hz in VoiceParams.HighPassChoices) cmbHighPass.Items.Add(hz == 0 ? "Off" : hz + " Hz");

        Row(t, "&Noise reduction, dB:", numNoise, "How much steady hiss and room noise is turned down. 0 is off. 6 is light, 10 is normal, 16 is strong. Higher can make your voice sound thin or watery.", ref tab);

        chkGate.Text = "N&oise gate on";
        Row(t, "", chkGate, "Turns the sound down between words when it is quieter than the threshold, so breathing and room noise are not heard.", ref tab);
        Row(t, "Gate &threshold, dB:", numGate, "Sound quieter than this counts as a pause. Lower, like -60, cuts less. Higher, like -40, cuts more but can clip soft words.", ref tab);
        Row(t, "Gate &range, dB:", numRange, "How far the sound is turned down in a pause. 15 is gentle. 30 is almost silent.", ref tab);

        chkClick.Text = "&De-click on";
        Row(t, "", chkClick, "Removes short mouth clicks and small pops. Speech is left alone.", ref tab);
        chkLimiter.Text = "&Limiter on (never louder than -1 dB)";
        Row(t, "", chkLimiter, "Stops sudden loud sounds from clipping, at the very end of the chain. It is also on whenever the equalizer or the compressor is on, because their boosts can clip, so unticking this never takes that away; it only adds the limiter while both of those are off. Same on the own mic filter and on the virtual cable.", ref tab);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, TabIndex = tab++ };
        btnOff.Text = "Turn voice clean-up of&f"; btnOff.AutoSize = true;
        btnOff.Click += (s, e) => { current = VoiceParams.Off; Fill(); changed(current, "Voice clean-up off."); };
        btnDone.Text = "&Close"; btnDone.AutoSize = true; btnDone.DialogResult = DialogResult.OK;
        buttons.Controls.Add(btnOff); buttons.Controls.Add(btnDone);
        t.Controls.Add(buttons); t.SetColumnSpan(buttons, 2);

        Controls.Add(t);
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        AcceptButton = btnDone; CancelButton = btnDone;

        Fill();
        loading = false;

        cmbPreset.SelectedIndexChanged += (s, e) =>
        {
            if (loading || cmbPreset.SelectedIndex < 0) return;
            var p = (VoicePreset)cmbPreset.SelectedIndex;
            current = current.WithPreset(p);
            Fill();
            changed(current, "Voice clean-up: " + VoiceParams.Name(p) + ".");
        };
        void Custom()
        {
            if (loading) return;
            current = new VoiceParams(VoicePreset.Custom,
                VoiceParams.HighPassChoices[Math.Max(0, cmbHighPass.SelectedIndex)], (double)numNoise.Value,
                chkGate.Checked, (double)numGate.Value, (double)numRange.Value, chkClick.Checked, chkLimiter.Checked);
            bool was = loading; loading = true; cmbPreset.SelectedIndex = (int)VoicePreset.Custom; loading = was;
            changed(current, null); // no spoken message on every step: the screen reader already reads the new value
        }
        cmbHighPass.SelectedIndexChanged += (s, e) => Custom();
        foreach (var n in new[] { numNoise, numGate, numRange }) n.ValueChanged += (s, e) => Custom();
        foreach (var c in new[] { chkGate, chkClick, chkLimiter }) c.CheckedChanged += (s, e) => Custom();
    }

    void Fill()
    {
        bool was = loading; loading = true;
        var v = current;
        cmbPreset.SelectedIndex = (int)v.Preset;
        int hp = Array.IndexOf(VoiceParams.HighPassChoices, v.HighPassHz);
        cmbHighPass.SelectedIndex = hp < 0 ? 0 : hp;
        numNoise.Value = Math.Clamp((decimal)v.NoiseReductionDb, numNoise.Minimum, numNoise.Maximum);
        chkGate.Checked = v.GateOn;
        numGate.Value = Math.Clamp((decimal)v.GateDb, numGate.Minimum, numGate.Maximum);
        numRange.Value = Math.Clamp((decimal)v.GateRangeDb, numRange.Minimum, numRange.Maximum);
        chkClick.Checked = v.DeClick; chkLimiter.Checked = v.Limiter;
        loading = was;
    }

    static void Row(TableLayoutPanel t, string label, Control c, string description, ref int tab)
    {
        var l = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, TabIndex = tab++ };
        c.TabIndex = tab++;
        c.Dock = DockStyle.Fill;
        c.AccessibleName = (label.Length > 0 ? label : (c as CheckBox)?.Text ?? "").Replace("&", "").TrimEnd(':');
        c.AccessibleDescription = description;
        t.Controls.Add(l);
        t.Controls.Add(c);
    }
}
