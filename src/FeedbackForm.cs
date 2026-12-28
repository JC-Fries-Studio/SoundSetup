namespace SoundSetup;

/// <summary>
/// The feedback window: one message box and a Send button. The message goes straight to JC Fries Studio
/// through the form-to-email service, so the user needs no account and no mail program. Keyboard only, and
/// every outcome is read out, because the person using it may not see the status line.
/// </summary>
sealed class FeedbackForm : Form
{
    readonly TextBox txtMessage = new();
    readonly Button btnSend = new();
    readonly Button btnClose = new();
    readonly Label lblStatus = new();
    readonly string version;
    readonly Action<string, bool> speak;
    bool sending;

    /// <param name="version">The app version, shown in the heading and sent with the message.</param>
    /// <param name="speak">Reads a line out through the app's voice; the second argument is true for good news.</param>
    public FeedbackForm(string version, Action<string, bool> speak)
    {
        this.version = version;
        this.speak = speak;

        Text = "Send feedback - SoundSetup";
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

        var head = new Label
        {
            Text = "Send feedback or make a request - SoundSetup " + version,
            AutoSize = true,
            MaximumSize = new Size(520, 0),
            TabIndex = tab++
        };
        t.Controls.Add(head);

        var intro = new Label
        {
            Text = "Type your message below and press Send. It goes straight to JC Fries Studio. No account and no mail program needed.",
            AutoSize = true,
            MaximumSize = new Size(520, 0),
            TabIndex = tab++
        };
        t.Controls.Add(intro);

        txtMessage.Multiline = true;
        txtMessage.WordWrap = true;
        txtMessage.ScrollBars = ScrollBars.Vertical;
        txtMessage.Width = 520;
        txtMessage.Height = 170;
        txtMessage.TabIndex = tab++;
        txtMessage.AccessibleName = "Your message";
        txtMessage.AccessibleDescription = "Your feedback or your request. Press Send when it is written.";
        t.Controls.Add(txtMessage);

        lblStatus.Text = "";
        lblStatus.AutoSize = true;
        lblStatus.MaximumSize = new Size(520, 0);
        lblStatus.TabIndex = tab++;
        lblStatus.AccessibleName = "Status";
        lblStatus.AccessibleRole = AccessibleRole.StaticText;
        t.Controls.Add(lblStatus);

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            TabIndex = tab++
        };
        btnSend.Text = "&Send";
        btnSend.AutoSize = true;
        btnSend.TabIndex = 0;
        btnSend.AccessibleDescription = "Sends your message to JC Fries Studio.";
        btnSend.Click += async (s, e) => await SendNow();
        btnClose.Text = "&Close";
        btnClose.AutoSize = true;
        btnClose.TabIndex = 1;
        btnClose.DialogResult = DialogResult.Cancel;
        buttons.Controls.Add(btnSend);
        buttons.Controls.Add(btnClose);
        t.Controls.Add(buttons);

        Controls.Add(t);
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        AcceptButton = btnSend;
        CancelButton = btnClose;

        // A keyboard-only user should be able to type the moment the window opens.
        Shown += (s, e) => txtMessage.Focus();
    }

    async Task SendNow()
    {
        if (sending) return;
        sending = true;
        btnSend.Enabled = false;
        lblStatus.Text = Feedback.SendingText;
        Feedback.Result r;
        try { r = await Feedback.SendAsync(txtMessage.Text, version); }
        finally { sending = false; }

        string line = Feedback.TextFor(r);
        lblStatus.Text = line;
        bool ok = r == Feedback.Result.Sent;
        try { speak(line, ok); } catch (Exception) { /* no voice available: the line is on screen */ }

        if (ok)
        {
            /* 1.7.3.59: Send stays usable after a successful send, so a second message does not need the window reopened
               (review, smaller findings). A send in flight is still blocked by the guard above. */
            txtMessage.Text = "";
            btnSend.Enabled = true;
            txtMessage.Focus();
        }
        else
        {
            btnSend.Enabled = true;
            txtMessage.Focus();
        }
    }
}
