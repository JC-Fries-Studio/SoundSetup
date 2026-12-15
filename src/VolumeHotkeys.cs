using System.Runtime.InteropServices;

namespace SoundSetup;

/// <summary>
/// 1.7.3.6: the four volume keys, on the same hidden message-only window idea as the mute hotkey (GlobalHotkey).
/// They work while any program has the keyboard focus, as long as SoundSetup is running.
///
/// Default keys: Windows+F3 louder and Windows+F2 quieter for the app in front; Ctrl+Windows+F3 and
/// Ctrl+Windows+F2 for the main output. Every key can be changed in the Keyboard shortcuts window, and each one is
/// registered on its own, so a key held by another program (or a clash between two of ours) never stops the others.
/// </summary>
sealed class VolumeHotkeys : NativeWindow, IDisposable
{
    const int WM_HOTKEY = 0x0312;
    const uint MOD_NOREPEAT = 0x4000;

    // One id per action, so the message can say which key was pressed and which registration failed.
    const int IdAppUp = 0x4E01, IdAppDown = 0x4E02, IdMainUp = 0x4E03, IdMainDown = 0x4E04;

    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    /// <summary>Raised on the window thread: which action was pressed.</summary>
    public event Action<HotkeyAction>? Pressed;

    readonly Dictionary<HotkeyAction, bool> live = new();
    readonly Dictionary<HotkeyAction, int> errors = new();

    public VolumeHotkeys()
    {
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE: no visible window
    }

    static int IdOf(HotkeyAction action) => action switch
    {
        HotkeyAction.AppVolumeUp => IdAppUp,
        HotkeyAction.AppVolumeDown => IdAppDown,
        HotkeyAction.MainVolumeUp => IdMainUp,
        HotkeyAction.MainVolumeDown => IdMainDown,
        _ => 0,
    };

    /// <summary>True when this action's key is registered right now.</summary>
    public bool IsRegistered(HotkeyAction action) => live.TryGetValue(action, out bool ok) && ok;

    /// <summary>The Windows error from the last failed attempt for this action, or 0.</summary>
    public int ErrorOf(HotkeyAction action) => errors.TryGetValue(action, out int e) ? e : 0;

    /// <summary>
    /// Registers (or re-registers) one action's key. Returns true when Windows took it. The previous key for that
    /// action is released first, so a change never leaves the old combination behind.
    /// </summary>
    public bool Register(HotkeyAction action, int mods, int vk)
    {
        int id = IdOf(action);
        if (id == 0) return false;
        if (IsRegistered(action)) { try { UnregisterHotKey(Handle, id); } catch { } }
        live[action] = false;
        bool ok = RegisterHotKey(Handle, id, (uint)mods | MOD_NOREPEAT, (uint)vk);
        live[action] = ok;
        errors[action] = ok ? 0 : Marshal.GetLastWin32Error();
        return ok;
    }

    /// <summary>Registers all four from the saved settings. Returns the actions that Windows refused.</summary>
    public List<HotkeyAction> RegisterAll(Func<HotkeyAction, (int Mods, int Vk)> combination)
    {
        var failed = new List<HotkeyAction>();
        foreach (var a in new[] { HotkeyAction.AppVolumeUp, HotkeyAction.AppVolumeDown, HotkeyAction.MainVolumeUp, HotkeyAction.MainVolumeDown })
        {
            var (mods, vk) = combination(a);
            if (!Register(a, mods, vk)) failed.Add(a);
        }
        return failed;
    }

    public void UnregisterAll()
    {
        foreach (var a in new[] { HotkeyAction.AppVolumeUp, HotkeyAction.AppVolumeDown, HotkeyAction.MainVolumeUp, HotkeyAction.MainVolumeDown })
        {
            int id = IdOf(a);
            if (IsRegistered(a)) { try { UnregisterHotKey(Handle, id); } catch { } }
            live[a] = false;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            switch ((int)m.WParam)
            {
                case IdAppUp: Pressed?.Invoke(HotkeyAction.AppVolumeUp); break;
                case IdAppDown: Pressed?.Invoke(HotkeyAction.AppVolumeDown); break;
                case IdMainUp: Pressed?.Invoke(HotkeyAction.MainVolumeUp); break;
                case IdMainDown: Pressed?.Invoke(HotkeyAction.MainVolumeDown); break;
            }
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        UnregisterAll();
        if (Handle != IntPtr.Zero) DestroyHandle();
    }
}
