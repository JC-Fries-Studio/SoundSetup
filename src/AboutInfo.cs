using System.Diagnostics;

namespace SoundSetup;

/// <summary>
/// The About screen's wording and links, kept in one place. Nothing here names a person, and there is no
/// mail address: the two buttons open the issues page and the feedback window.
/// </summary>
static class AboutInfo
{
    public const string AppName = "SoundSetup";
    public const string Maker = "JC Fries Studio";

    /// <summary>Contact developer: the issues page.</summary>
    public const string IssuesUrl = "https://github.com/JC-Fries-Studio/MicTune/issues";

    public const string LicenceLine =
        "Free to download and use. Not for sale, and not to be shared, changed or redistributed. The SoundSetup License has the details.";

    public const string Credits =
        "NAudio 2.2.1 by Mark Heath, MIT licence. NVDA controller client, LGPL 2.1. .NET, MIT licence. RNNoise 0.1.1 by Jean-Marc Valin and the Xiph.Org Foundation, BSD 3-Clause licence, the speech model behind Neural noise removal. The mic filter MicTuneAPO.dll is SoundSetup's own code apart from RNNoise. The full licence texts are in LICENSES.txt, next to SoundSetup.exe.";

    public static string Text(string version)
    {
        string head = version.Length > 0 ? AppName + " " + version : AppName;
        return head + "\r\n" +
               "Made by " + Maker + "\r\n\r\n" +
               LicenceLine + "\r\n\r\n" +
               "Turns a stereo microphone into one clear channel, with an equalizer and a compressor. Can also use VB-CABLE by VB-Audio, installed by you.\r\n\r\n" +
               "Volume keys that work from any program: Windows+F3 and Windows+F2 for the app in front, Ctrl+Windows+F3 and Ctrl+Windows+F2 for the main output, one percent each press, spoken. Hold one to keep going. Every system-wide key can be changed in the Keyboard shortcuts window, Alt+0.\r\n\r\n" +
               Credits + "\r\n\r\n" +
               "Issues and feedback: " + IssuesUrl + "\r\n";
    }

    public static void OpenContact() => Open(IssuesUrl);

    static void Open(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception) { /* no browser: the address stays on screen to type in */ }
    }
}
