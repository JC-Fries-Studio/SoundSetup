using System.Runtime.InteropServices;

namespace SoundSetup;

/// <summary>
/// 1.7.3.6: the Keyboard shortcuts window (Alt+0 in the main window, or Keyboard shortcuts in the tray menu).
///
/// Built for a blind, keyboard-only user:
/// - the list is the first thing focused, and every row says the action and the keys it has now
///   ("Louder: the app in front: Windows+F3"), so a screen reader reads the whole picture on the way in;
/// - Enter or Change starts recording, and the window says which action it is recording for;
/// - the captured combination is announced, and so is every refusal: a combination another of our actions uses,
///   one Windows says another program holds, one with no modifier, or one SoundSetup does not offer;
/// - Escape cancels recording and says the action keeps its keys; a second Escape closes the window.
/// Nothing changes until a combination is accepted, so the old keys always keep working.
/// </summary>
sealed class HotkeysForm : Form, IMessageFilter
{
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] static extern short GetKeyState(int vKey);

    readonly Settings settings;
    readonly Func<HotkeyAction, int, int, string?> apply;   // registers and saves; null means it worked, otherwise the line to say
    readonly Action<string> speak;

    readonly ListBox list = new();
    readonly Label lblHelp = new();
    readonly Button btnChange = new();
    readonly Button btnCancel = new();
    readonly Button btnClose = new();

    HotkeyAction? recording;

    public HotkeysForm(Settings settings, Func<HotkeyAction, int, int, string?> apply, Action<string> speak)
    {
        this.settings = settings;
        this.apply = apply;
        this.speak = speak;

        Text = "SoundSetup - keyboard shortcuts";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.Font;
        Font = new Font("Segoe UI", 10f);
        ClientSize = new Size(620, 380);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(12) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var intro = new Label
        {
            Text = "Every key below works from any program while SoundSetup is running.",
            AutoSize = true,
            AccessibleName = "Introduction",
        };
        root.Controls.Add(intro, 0, 0);

        list.Dock = DockStyle.Fill;
        list.IntegralHeight = false;
        list.AccessibleName = "Keyboard shortcuts";
        list.AccessibleDescription = "One line per action, with the keys it has now. Press Enter or Change to record a new combination.";
        list.DoubleClick += (s, e) => StartRecording();
        root.Controls.Add(list, 0, 1);

        lblHelp.AutoSize = true;
        lblHelp.MaximumSize = new Size(590, 0);
        lblHelp.AccessibleName = "Instructions";
        root.Controls.Add(lblHelp, 0, 2);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, Dock = DockStyle.Fill };
        btnChange.Text = "&Change";
        btnChange.AutoSize = true;
        btnChange.AccessibleDescription = "Record a new combination for the action selected in the list.";
        btnChange.Click += (s, e) => StartRecording();
        btnCancel.Text = "&Cancel";
        btnCancel.AutoSize = true;
        btnCancel.Enabled = false;
        btnCancel.AccessibleDescription = "Cancel recording and keep the keys the action has now.";
        btnCancel.Click += (s, e) => CancelRecording();
        btnClose.Text = "C&lose";
        btnClose.AutoSize = true;
        btnClose.Click += (s, e) => Close();
        buttons.Controls.Add(btnChange);
        buttons.Controls.Add(btnCancel);
        buttons.Controls.Add(btnClose);
        root.Controls.Add(buttons, 0, 3);

        Controls.Add(root);
        AcceptButton = btnChange;
        CancelButton = btnClose;

        FillList();
        Shown += (s, e) =>
        {
            list.Focus();
            string now = list.Items.Count > 0 ? list.Items[0].ToString() ?? "" : "";
            Speak("Keyboard shortcuts. " + now + ". Press Enter to record a new combination, Escape to close.");
        };
    }

    void FillList()
    {
        int keep = list.SelectedIndex;
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var spec in HotkeyActions.All)
        {
            var (mods, vk) = HotkeyActions.Current(spec.Action, settings.Hotkey);
            list.Items.Add(HotkeyActions.Row(spec.Action, mods, vk));
        }
        list.EndUpdate();
        list.SelectedIndex = keep >= 0 && keep < list.Items.Count ? keep : 0;
    }

    HotkeyAction SelectedAction()
    {
        int i = list.SelectedIndex;
        return HotkeyActions.All[i < 0 || i >= HotkeyActions.All.Length ? 0 : i].Action;
    }

    void StartRecording()
    {
        recording = SelectedAction();
        if (!filtering) { Application.AddMessageFilter(this); filtering = true; }
        btnChange.Enabled = false;
        btnCancel.Enabled = true;
        string name = HotkeyActions.NameOf(recording.Value);
        lblHelp.Text = "Recording for " + name + ". Press the new combination now. Escape cancels.";
        Speak("Recording for " + name + ". Press the new combination now. Escape cancels.");
        Focus();
    }

    void CancelRecording()
    {
        if (recording == null) return;
        var action = recording.Value;
        recording = null;
        StopFilter();
        btnChange.Enabled = true;
        btnCancel.Enabled = false;
        var (mods, vk) = HotkeyActions.Current(action, settings.Hotkey);
        lblHelp.Text = "Cancelled. " + HotkeyActions.NameOf(action) + " keeps " + Hotkeys.Describe(mods, vk) + ".";
        Speak("Cancelled. " + HotkeyActions.NameOf(action) + " keeps " + Hotkeys.Describe(mods, vk) + ".");
        FillList();
    }

    const int WM_KEYDOWN = 0x0100, WM_SYSKEYDOWN = 0x0104, VK_ESCAPE = 0x1B;
    const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C;
    const int VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3, VK_LMENU = 0xA4, VK_RMENU = 0xA5;

    bool filtering;

    /// <summary>
    /// The modifiers held at the moment the key arrives, read three ways and combined, so that no single unreliable
    /// source can hide a held key (1.7.3.7, the defect he found: every modifier combination was refused as needing
    /// one, because the only source was the static modifier property, which reads this thread's queue state and
    /// returned nothing here):
    /// - GetAsyncKeyState, the physical state, which a stale queue cannot fake;
    /// - GetKeyState, the state this thread's queue has seen;
    /// - the message itself: WM_SYSKEYDOWN means Alt is down by definition.
    /// </summary>
    static int ModifiersNow(bool altFromSysKey) => Hotkeys.ModsFrom(
        Async(VK_CONTROL) || Async(VK_LCONTROL) || Async(VK_RCONTROL) || Queue(VK_CONTROL) || Queue(VK_LCONTROL) || Queue(VK_RCONTROL),
        altFromSysKey || Async(VK_MENU) || Async(VK_LMENU) || Async(VK_RMENU) || Queue(VK_MENU) || Queue(VK_LMENU) || Queue(VK_RMENU),
        Async(VK_SHIFT) || Async(VK_LSHIFT) || Async(VK_RSHIFT) || Queue(VK_SHIFT) || Queue(VK_LSHIFT) || Queue(VK_RSHIFT),
        Async(VK_LWIN) || Async(VK_RWIN) || Queue(VK_LWIN) || Queue(VK_RWIN));

    static bool Async(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;
    static bool Queue(int vk) => (GetKeyState(vk) & 0x8000) != 0;

    /// <summary>
    /// Records the next key while recording is on. A message filter sees the key before the list or any button can
    /// use it, which is what makes a combination like Ctrl+slash, Ctrl+Up or Shift+letter reach the recorder at all:
    /// ProcessCmdKey only ever sees keys the focused control does not treat as input, so the arrows and the
    /// printable keys never got there. Everything is swallowed while recording, so the list cannot move or jump.
    /// </summary>
    public bool PreFilterMessage(ref Message m)
    {
        if (recording == null || !Visible || !ContainsFocus) return false;
        if (m.Msg != WM_KEYDOWN && m.Msg != WM_SYSKEYDOWN) return false;

        int vk = (int)m.WParam;
        if (Hotkeys.IsModifierKey(vk)) return true;   // wait for the real key, and keep it out of the list
        if (vk == VK_ESCAPE) { CancelRecording(); return true; }
        int mods = ModifiersNow(m.Msg == WM_SYSKEYDOWN);
        Startup.Log("hotkey capture: key " + vk + ", modifiers " + mods + " (async " + (GetAsyncKeyState(VK_CONTROL) & 0x8000) + (GetAsyncKeyState(VK_MENU) & 0x8000) + (GetAsyncKeyState(VK_SHIFT) & 0x8000) + (GetAsyncKeyState(VK_LWIN) & 0x8000) + ", queue " + (GetKeyState(VK_CONTROL) & 0x8000) + (GetKeyState(VK_MENU) & 0x8000) + (GetKeyState(VK_SHIFT) & 0x8000) + ")");
        CaptureKey(vk, mods);
        return true;
    }

    /// <summary>Applies the capture rule: register and save, or say exactly why not.</summary>
    void CaptureKey(int vk, int mods)
    {
        var action = recording ?? SelectedAction();
        var problem = Hotkeys.Check(mods, vk);
        if (problem == Hotkeys.CaptureProblem.None)
        {
            recording = null;
            StopFilter();
            btnChange.Enabled = true;
            btnCancel.Enabled = false;
            string? refusal = apply(action, mods, vk);
            FillList();
            if (refusal == null)
            {
                lblHelp.Text = HotkeyActions.Changed(action, mods, vk) + ".";
                Speak(HotkeyActions.Changed(action, mods, vk) + ".");
                return;
            }
            lblHelp.Text = refusal + ".";
            Speak(refusal + ".");
            return;
        }

        // Still recording, so the user can try again straight away. The line matches the reason exactly: a
        // combination that has a modifier is never told that it needs one.
        string line = problem == Hotkeys.CaptureProblem.NeedsModifier
            ? HotkeyActions.NotUsable(action, Hotkeys.NeedsModifier)
            : HotkeyActions.NotSupported(action, mods, vk);
        lblHelp.Text = line + ".";
        Speak(line + ".");
    }

    /// <summary>Nothing reaches the form's own key handling while recording; the filter above has already taken it.</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        recording != null || base.ProcessCmdKey(ref msg, keyData);

    void StopFilter()
    {
        if (!filtering) return;
        try { Application.RemoveMessageFilter(this); } catch { }
        filtering = false;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        StopFilter();
        base.OnFormClosed(e);
    }

    void Speak(string text) => speak(text);
}
