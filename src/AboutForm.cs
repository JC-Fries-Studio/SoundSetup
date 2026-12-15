namespace SoundSetup;

/// <summary>
/// The About window (Alt+B in the main window, or About SoundSetup in the tray menu). Keyboard only, every
/// control is labelled, and the text sits in a read-only box so a screen reader can read it line by line.
/// </summary>
sealed class AboutForm : Form
{
    public AboutForm(string version, Action openFeedback)
    {
        Text = "About " + AboutInfo.AppName;
        AutoScaleMode = AutoScaleMode.Font;
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;

        var t = new TableLayoutPanel
        {
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        int tab = 0;

        var text = new TextBox
        {
            Text = AboutInfo.Text(version),
            ReadOnly = true,
            Multiline = true,
            WordWrap = true,
            BorderStyle = BorderStyle.FixedSingle,
            ScrollBars = ScrollBars.Vertical,
            Width = 520,
            Height = 230,
            TabIndex = tab++,
            AccessibleName = "About " + AboutInfo.AppName,
            AccessibleDescription = "App name and version, who made it, the licence, third-party credits and how to get in touch."
        };
        t.Controls.Add(text);

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            TabIndex = tab++
        };
        var btnContact = new Button
        {
            Text = "&Contact developer", AutoSize = true, TabIndex = 0,
            AccessibleDescription = "Opens the SoundSetup issues page in your web browser."
        };
        var btnFeedback = new Button
        {
            Text = "Send &feedback or make a request", AutoSize = true, TabIndex = 1,
            AccessibleDescription = "Opens the feedback window, where you can write a message and send it to JC Fries Studio."
        };
        var btnClose = new Button { Text = "&Close", AutoSize = true, DialogResult = DialogResult.OK, TabIndex = 2 };

        btnContact.Click += (s, e) => AboutInfo.OpenContact();
        btnFeedback.Click += (s, e) => { Close(); openFeedback(); };
        buttons.Controls.Add(btnContact);
        buttons.Controls.Add(btnFeedback);
        buttons.Controls.Add(btnClose);
        t.Controls.Add(buttons);

        Controls.Add(t);
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        AcceptButton = btnClose;
        CancelButton = btnClose;
    }
}
