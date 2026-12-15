namespace SoundSetup;

/// <summary>
/// 1.7.3.7: hold-to-repeat for the volume keys. RegisterHotKey reports a press, not a hold, so SoundSetup drives the
/// repeats itself with a timer and reads the key's real state: a tap moves exactly one percent, and holding keeps
/// moving at a steady rate that does not depend on the Windows key-repeat settings (which some people turn off).
///
/// The schedule: the first step happens on the press. After DelayMs of holding, one more step every IntervalMs
/// until the key is let go. The spoken line comes once, at the end, so a long hold does not flood the screen reader.
/// The maths lives here as plain data so the schedule can be tested without Windows.
/// </summary>
public static class VolumeRepeat
{
    /// <summary>How long the key must be held before it starts repeating. Long enough that a tap never repeats.</summary>
    public const int DelayMs = 250;

    /// <summary>One step this often while the key stays down.</summary>
    public const int IntervalMs = 40;

    /// <summary>How many percent steps a hold of this length has made, counting the one on the press.</summary>
    public static int StepsAt(int heldMs)
    {
        if (heldMs < 0) heldMs = 0;
        if (heldMs < DelayMs) return 1;
        return 2 + (heldMs - DelayMs) / IntervalMs;
    }

    /// <summary>True when a hold of this length would have started repeating, so the press is no longer a single tap.</summary>
    public static bool Repeats(int heldMs) => StepsAt(heldMs) > 1;
}
