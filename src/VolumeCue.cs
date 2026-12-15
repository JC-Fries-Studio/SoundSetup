namespace SoundSetup;

/// <summary>
/// 1.7.3.28: one volume key press, as plain data: what gets said, and when. No Windows, no timer, no speech, so the
/// number of announcements can be counted in a test.
///
/// The fault this replaces: MainForm said the line on the press and then again on the release tick, so a tap heard the
/// same value twice ("Chrome 71 percent" twice), for the app volume and for the main output alike.
///
/// The rule now: a press says its line once, straight away. The release says the final level only when the value moved
/// under a held key, so a tap says one line and a hold says the press value and then the final value.
/// </summary>
public sealed class VolumePress
{
    /// <summary>The action whose key started this press, or null when nothing is going on.</summary>
    public HotkeyAction? Action { get; private set; }

    /// <summary>What the press was about: the app's name, or "Main volume". Kept from the press, so a window that
    /// changes while the key is held cannot make the release name a different app.</summary>
    public string Name { get; private set; } = "";

    /// <summary>The percent the press moved to, and the line that was said for it.</summary>
    public int PercentAtPress { get; private set; } = -1;
    public string TextAtPress { get; private set; } = "";

    /// <summary>The percent now, after any repeat steps, and the line for it.</summary>
    public int Percent { get; private set; } = -1;
    public string Text { get; private set; } = "";

    /// <summary>How many repeat steps have run since the press.</summary>
    public int RepeatSteps { get; private set; }

    public bool Active => Action != null;

    /// <summary>A key was pressed and the volume moved. Returns the line to say now: one per press, value included.</summary>
    public string Press(HotkeyAction action, string name, string text, int percent)
    {
        Action = action;
        Name = name;
        PercentAtPress = Percent = percent;
        TextAtPress = Text = text;
        RepeatSteps = 0;
        return text;
    }

    /// <summary>One repeat step while the key is held. Says nothing: the release says the final level.</summary>
    public void Step(string text, int percent)
    {
        if (!Active) return;
        Text = text;
        Percent = percent;
        RepeatSteps++;
    }

    /// <summary>
    /// The key was let go, or the cap was reached. The line to say, or null when nothing moved since the press: that is
    /// the tap case, and the press already said that value.
    /// </summary>
    public string? Release() => Percent != PercentAtPress ? VolumeKeys.Say(Name, Percent) : null;

    /// <summary>Forgets the press. Called when the repeat stops, before a new press, or when there is nothing to repeat.</summary>
    public void Stop()
    {
        Action = null;
        Name = "";
        PercentAtPress = Percent = -1;
        TextAtPress = Text = "";
        RepeatSteps = 0;
    }
}
