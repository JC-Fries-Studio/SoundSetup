namespace SoundSetup;

/// <summary>
/// 1.7.3.7: how a short cue reaches the user, as plain data so every case can be tested without Windows.
///
/// The app has two ways to say something: the Status box, whose text change is announced by a UI Automation
/// notification (NVDA and JAWS read it), and the screen reader voice (NVDA, JAWS, then a Windows voice, then a
/// beep). The box only works while the window is there to be announced: a minimised or hidden window raises its
/// notification into nothing, so a cue sent that way is silent, which is exactly what he reported ("when the app is
/// minimised, it stops notifying").
///
/// The rule: with a usable window, use the box and its notification, and do not speak as well, because that would
/// say everything twice. Without one, speak, and fall back to a beep if nothing could speak. No tray balloons: he
/// asked for those to go (1.7.3.7), so nothing here shows one.
/// </summary>
public static class Notify
{
    /// <summary>Where a cue goes: the status box, its UI Automation notification, and the screen reader voice.</summary>
    public readonly record struct Plan(bool UpdateBox, bool UiaNotification, bool Speak);

    /// <summary>
    /// The plan for a cue. <paramref name="windowUsable"/> is true only when the main window is visible and not
    /// minimised: anything else means the status box cannot notify anyone.
    /// </summary>
    public static Plan For(bool windowUsable) => windowUsable
        ? new Plan(UpdateBox: true, UiaNotification: true, Speak: false)
        : new Plan(UpdateBox: true, UiaNotification: false, Speak: true);

    /// <summary>True when the window can carry a notification right now.</summary>
    public static bool WindowUsable(bool visible, bool minimised) => visible && !minimised;
}
