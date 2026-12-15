namespace SoundSetup;

/// <summary>
/// 1.7.3.13: what is said when the Windows default device changes, and how often. Plain data only (no Windows, no
/// NAudio), so the wording and the "say it once" rule can be tested anywhere.
///
/// Windows reports a default-device change once per role (Multimedia, Communications, Console), so changing the
/// device in Sound settings arrives three times in a row. The gate says it once.
/// </summary>
public static class DeviceCue
{
    /// <summary>The spoken line, for example "Default output: Speakers, Realtek" or "Default microphone: USB Microphone".</summary>
    public static string Text(bool playback, string name) =>
        (playback ? "Default output: " : "Default microphone: ") + name.Trim();

    /// <summary>The line for a change that arrived with no usable name, so nothing is ever said about "": empty means say nothing.</summary>
    public static bool WorthSaying(string name) => !string.IsNullOrWhiteSpace(name);
}

/// <summary>
/// Says one device change once. Windows sends the same change for each role within a few milliseconds, and a device
/// that is unplugged can produce two changes in a row; the same device inside the window is ignored.
/// </summary>
public sealed class DeviceCueGate
{
    /// <summary>How long the same device counts as already said.</summary>
    public const int WindowMs = 2000;

    string? lastKey;
    DateTime lastAt = DateTime.MinValue;

    /// <summary>True when this change should be spoken. <paramref name="key"/> names the device and the flow.</summary>
    public bool ShouldSay(string key, DateTime now)
    {
        if (key.Length == 0) return false;
        if (key == lastKey && (now - lastAt).TotalMilliseconds < WindowMs) return false;
        lastKey = key;
        lastAt = now;
        return true;
    }
}
