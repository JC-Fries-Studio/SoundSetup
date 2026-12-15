namespace SoundSetup;

/// <summary>
/// 1.7.1.0: choices and names for the microphone mute hotkey. Plain data only, so it can be tested without Windows.
/// Modifier values are the Windows MOD_ flags: Alt 1, Ctrl 2, Shift 4, Win 8.
/// </summary>
public static class Hotkeys
{
    public const int Alt = 1, Ctrl = 2, Shift = 4, Win = 8;

    /// <summary>
    /// The modifier sets SoundSetup offers. 1.7.3.7 adds Ctrl, Alt and Shift on their own: the rule says a combination
    /// needs Ctrl, Alt, Shift or Windows, and Ctrl+slash or Ctrl+F9 are ordinary global keys. Without them a
    /// combination that clearly had a modifier was refused as if it had none.
    /// </summary>
    public static readonly (int Mods, string Name)[] ModifierChoices =
    {
        (Ctrl, "Ctrl"),
        (Alt, "Alt"),
        (Shift, "Shift"),
        (Ctrl | Alt, "Ctrl+Alt"),
        (Ctrl | Shift, "Ctrl+Shift"),
        (Ctrl | Alt | Shift, "Ctrl+Alt+Shift"),
        (Alt | Shift, "Alt+Shift"),
        (Win, "Windows"),
        (Win | Ctrl, "Windows+Ctrl"),
        (Win | Shift, "Windows+Shift"),
        (Win | Alt, "Windows+Alt"),
    };

    /// <summary>
    /// The keys in the Key list: F1 to F24, A to Z, 0 to 9, and the punctuation keys (VK_OEM_1 to VK_OEM_7).
    /// The number is the Windows virtual-key code. 1.7.3.7 adds the punctuation keys: with Ctrl, Alt, Shift or
    /// Windows in front they are ordinary global keys (Ctrl+slash is a natural one), and refusing them was wrong.
    /// </summary>
    public static readonly (int Vk, string Name)[] KeyChoices = BuildKeys();

    static (int, string)[] BuildKeys()
    {
        var l = new List<(int, string)>();
        for (int i = 1; i <= 24; i++) l.Add((0x6F + i, "F" + i));
        for (char c = 'A'; c <= 'Z'; c++) l.Add((c, c.ToString()));
        for (char c = '0'; c <= '9'; c++) l.Add((c, c.ToString()));
        // The punctuation keys, named by what they type on a US keyboard. The key is the same key on other layouts,
        // so the name can differ from the character printed on it; the combination still records that key.
        l.Add((0xBA, ";"));   // VK_OEM_1
        l.Add((0xBB, "="));   // VK_OEM_PLUS
        l.Add((0xBC, ","));   // VK_OEM_COMMA
        l.Add((0xBD, "-"));   // VK_OEM_MINUS
        l.Add((0xBE, "."));   // VK_OEM_PERIOD
        l.Add((0xBF, "/"));   // VK_OEM_2
        l.Add((0xC0, "`"));   // VK_OEM_3
        l.Add((0xDB, "["));   // VK_OEM_4
        l.Add((0xDC, "\\"));  // VK_OEM_5
        l.Add((0xDD, "]"));   // VK_OEM_6
        l.Add((0xDE, "'"));   // VK_OEM_7
        return l.ToArray();
    }

    public const int DefaultMods = Ctrl | Alt;
    public const int DefaultKey = 0x79; // F10

    /// <summary>F1 (0x70) to F24 (0x87). A function key does not type anything, so it can be used on its own.</summary>
    public static bool IsFunctionKey(int vk) => vk >= 0x70 && vk <= 0x87;

    /// <summary>True when the modifier flags are one of the combinations SoundSetup offers.</summary>
    public static bool IsModifierSet(int mods) => ModifierChoices.Any(m => m.Mods == mods);

    /// <summary>
    /// True when this is a combination SoundSetup can hold. A key needs Ctrl, Alt, Shift or Windows, because a bare
    /// letter, digit, space, Tab, Enter, arrow or punctuation key would be stolen from normal typing. A function key
    /// is the exception: F1 to F24 types nothing, so it may stand alone (1.7.3.7).
    /// </summary>
    public static bool IsValid(int mods, int vk) =>
        KeyChoices.Any(k => k.Vk == vk) && (IsModifierSet(mods) || (mods == 0 && IsFunctionKey(vk)));

    /// <summary>The modifier flags for four key states, so the capture's reading of the keyboard is plain data.</summary>
    public static int ModsFrom(bool ctrl, bool alt, bool shift, bool win)
    {
        int m = 0;
        if (ctrl) m |= Ctrl;
        if (alt) m |= Alt;
        if (shift) m |= Shift;
        if (win) m |= Win;
        return m;
    }

    /// <summary>True for a key that is itself a modifier: Shift, Ctrl, Alt, the Windows keys and their left and right forms.</summary>
    public static bool IsModifierKey(int vk) =>
        vk is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5;

    /// <summary>What a capture has to say about a combination: nothing, needs a modifier, or a key SoundSetup cannot use.</summary>
    public enum CaptureProblem { None, NeedsModifier, NotSupported }

    /// <summary>
    /// The rule the recording window applies, as plain data so every case can be tested. A combination with a
    /// modifier is never reported as needing one: a modifier present and the key unusable is a different refusal.
    /// </summary>
    public static CaptureProblem Check(int mods, int vk)
    {
        if (IsValid(mods, vk)) return CaptureProblem.None;
        // No modifier and not a function key: that is the needs-a-modifier case, whatever the key is.
        if (mods == 0 && !IsFunctionKey(vk)) return CaptureProblem.NeedsModifier;
        return CaptureProblem.NotSupported;
    }

    /// <summary>The name of a key, or "" when SoundSetup does not offer it.</summary>
    public static string KeyName(int vk) => KeyChoices.FirstOrDefault(k => k.Vk == vk).Name ?? "";

    /// <summary>The spoken line when a combination has no modifier and is not a function key.</summary>
    public const string NeedsModifier =
        "A combination needs Ctrl, Alt, Shift or Windows, or a function key on its own";

    public static string Describe(int mods, int vk)
    {
        string k = KeyChoices.FirstOrDefault(x => x.Vk == vk).Name ?? "";
        if (k.Length == 0) return "(none)";
        string m = ModifierChoices.FirstOrDefault(x => x.Mods == mods).Name ?? "";
        return m.Length == 0 ? k : m + "+" + k;
    }
}
