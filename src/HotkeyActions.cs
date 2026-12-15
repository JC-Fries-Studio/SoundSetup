namespace SoundSetup;

/// <summary>
/// 1.7.3.6: every system-wide key SoundSetup owns, in one place. The names, the defaults and the clash check live here
/// as plain data, so the Settings window and the tests can use them without Windows.
///
/// Five actions: the microphone mute toggle, and the four volume keys. Each one is registered on its own, so a key
/// another program holds never stops the others, and each one keeps its own saved combination.
/// </summary>
public enum HotkeyAction
{
    MuteMic = 0,
    AppVolumeUp = 1,
    AppVolumeDown = 2,
    MainVolumeUp = 3,
    MainVolumeDown = 4,
}

public static class HotkeyActions
{
    /// <summary>One action, the name a screen reader says, and the combination it starts with.</summary>
    public readonly record struct Spec(HotkeyAction Action, string Name, string Detail, int Mods, int Vk);

    /// <summary>
    /// The five actions in the order the Settings window lists them. Defaults: mute Ctrl+Alt+F10 (as since 1.7.1.0),
    /// app volume Windows+F3 and Windows+F2, main volume Ctrl+Windows+F3 and Ctrl+Windows+F2.
    /// </summary>
    public static readonly Spec[] All =
    {
        new(HotkeyAction.MuteMic, "Mute or unmute the microphone", "the microphone chosen in SoundSetup, from any program", Hotkeys.Ctrl | Hotkeys.Alt, 0x79),
        new(HotkeyAction.AppVolumeUp, "Louder: the app in front", "one percent each press, spoken", Hotkeys.Win, 0x72),
        new(HotkeyAction.AppVolumeDown, "Quieter: the app in front", "one percent each press, spoken", Hotkeys.Win, 0x71),
        new(HotkeyAction.MainVolumeUp, "Louder: the main output", "one percent each press, spoken", Hotkeys.Win | Hotkeys.Ctrl, 0x72),
        new(HotkeyAction.MainVolumeDown, "Quieter: the main output", "one percent each press, spoken", Hotkeys.Win | Hotkeys.Ctrl, 0x71),
    };

    public static Spec Get(HotkeyAction action) => All.First(a => a.Action == action);

    public static string NameOf(HotkeyAction action) => Get(action).Name;

    /// <summary>The saved combination for one action, or its default when the settings file has nothing usable.</summary>
    public static (int Mods, int Vk) Current(HotkeyAction action, Func<HotkeyAction, (int Mods, int Vk)> saved)
    {
        var spec = Get(action);
        var (mods, vk) = saved(action);
        return Hotkeys.IsValid(mods, vk) ? (mods, vk) : (spec.Mods, spec.Vk);
    }

    /// <summary>
    /// The other action that already uses this combination, or null when it is free. A combination can only belong to
    /// one action, so the Settings window can say plainly which one holds it.
    /// </summary>
    public static HotkeyAction? Conflict(HotkeyAction action, int mods, int vk, Func<HotkeyAction, (int Mods, int Vk)> current)
    {
        foreach (var a in All)
        {
            if (a.Action == action) continue;
            var (m, k) = current(a.Action);
            if (m == mods && k == vk) return a.Action;
        }
        return null;
    }

    /// <summary>What the Settings window shows for one action: its name and the keys it has now, for example "Louder: the app in front: Windows+F3".</summary>
    public static string Row(HotkeyAction action, int mods, int vk) => NameOf(action) + ": " + Hotkeys.Describe(mods, vk);

    /// <summary>The line said after a change, for example "Louder: the app in front is now Windows+F3".</summary>
    public static string Changed(HotkeyAction action, int mods, int vk) => NameOf(action) + " is now " + Hotkeys.Describe(mods, vk);

    /// <summary>The line said when the combination belongs to another of our own actions.</summary>
    public static string TakenBy(HotkeyAction action, int mods, int vk, HotkeyAction other) =>
        Hotkeys.Describe(mods, vk) + " is already used by " + NameOf(other) + ", so " + NameOf(action) + " keeps its keys";

    /// <summary>The line said when Windows refuses the combination because another program holds it.</summary>
    public static string TakenByAnotherProgram(HotkeyAction action, int mods, int vk) =>
        Hotkeys.Describe(mods, vk) + " is used by another program, so " + NameOf(action) + " keeps its keys";

    /// <summary>
    /// The line said when the key itself cannot be used, with a modifier or without one (Caps Lock, Print Screen,
    /// a key SoundSetup does not offer, or a modifier set SoundSetup does not offer). 1.7.3.7: kept separate from the
    /// needs-a-modifier line, so a combination that has a modifier is never told that it needs one.
    /// </summary>
    public static string NotSupported(HotkeyAction action, int mods, int vk)
    {
        string what = Hotkeys.Describe(mods, vk);
        if (what == "(none)") what = "That key";
        return what + " is not a combination SoundSetup offers, so " + NameOf(action) + " keeps its keys";
    }

    /// <summary>The line said when a captured combination cannot be used at all (no modifier, or a key SoundSetup does not offer).</summary>
    public static string NotUsable(HotkeyAction action, string why) =>
        why + ", so " + NameOf(action) + " keeps its keys";
}
