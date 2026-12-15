namespace SoundSetup;

/// <summary>
/// 1.7.3.21: which microphone a mute press lands on, and what is said when it cannot. Plain data only (no Windows, no Core
/// Audio), so every case is tested without a sound card. The hotkey mutes the microphone chosen in SoundSetup, by its
/// endpoint ID, so the Windows default recording device can stay a different microphone and is left untouched.
/// </summary>
public static class MuteChoice
{
    /// <summary>Which microphone a mute press lands on.</summary>
    public enum Target { AppDevice, WindowsDefault, MissingAppDevice }

    /// <summary>A chosen microphone wins when it is there; with no choice at all the Windows default is used, as every
    /// version before this did; a choice that is not connected mutes nothing.</summary>
    public static Target Choose(bool hasAppDeviceId, bool appDeviceExists) =>
        hasAppDeviceId ? (appDeviceExists ? Target.AppDevice : Target.MissingAppDevice) : Target.WindowsDefault;

    /// <summary>The words after a press that changed nothing, because the chosen microphone is not connected.</summary>
    public static string MissingCue(string? name) =>
        string.IsNullOrWhiteSpace(name)
            ? "The microphone chosen in SoundSetup is not connected, so nothing was muted"
            : "The microphone chosen in SoundSetup is not connected (" + name + "), so nothing was muted";
}
