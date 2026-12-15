using System.Runtime.InteropServices;

namespace SoundSetup;

/// <summary>
/// 1.7.1.0: one system-wide hotkey (the microphone mute key) through Windows' RegisterHotKey, on a hidden message-only window.
/// It works while any program has the keyboard focus, as long as SoundSetup is running (hidden in the tray is fine).
/// The mono toggle Ctrl+Alt+M is not touched: it still works only inside the SoundSetup window.
/// </summary>
sealed class GlobalHotkey : NativeWindow, IDisposable
{
    const int WM_HOTKEY = 0x0312;
    const uint MOD_NOREPEAT = 0x4000;
    const int HotkeyId = 0x4D54;

    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public event Action? Pressed;
    public bool Registered { get; private set; }
    public int LastError { get; private set; }

    public GlobalHotkey()
    {
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE: no visible window
    }

    public bool Register(int mods, int vk)
    {
        Unregister();
        Registered = RegisterHotKey(Handle, HotkeyId, (uint)mods | MOD_NOREPEAT, (uint)vk);
        LastError = Registered ? 0 : Marshal.GetLastWin32Error();
        return Registered;
    }

    public void Unregister()
    {
        if (Registered) { try { UnregisterHotKey(Handle, HotkeyId); } catch { } }
        Registered = false;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && (int)m.WParam == HotkeyId) Pressed?.Invoke();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        Unregister();
        if (Handle != IntPtr.Zero) DestroyHandle();
    }
}
