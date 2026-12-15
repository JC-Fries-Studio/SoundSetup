using System.Diagnostics;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace SoundSetup;

/// <summary>
/// 1.7.1.0: says a short cue (such as "Mic muted"). Order: NVDA (its controller client DLL, next to SoundSetup.exe), then JAWS (its COM
/// object), then a Windows SAPI voice, then the caller
/// plays a beep. A step that is missing or fails hands over to the next one, and only one of them speaks. Everything runs on one
/// background thread, so a hotkey press never waits for speech.
/// </summary>
public static class ScreenReaderSpeech
{
    public enum Way { None, Nvda, Jaws, Sapi }

    sealed record Job(string Text, bool UseScreenReader, string? Voice, Action<Way> Done);

    static readonly BlockingCollection<Job> queue = new();
    static Thread? worker;
    static readonly object gate = new();

    // NVDA controller client (LGPL 2.1, file nvdaControllerClient.dll from NV Access, 64-bit).
    delegate int NvdaTest();
    delegate int NvdaSpeak([MarshalAs(UnmanagedType.LPWStr)] string text);
    static NvdaTest? nvdaTest;
    static NvdaSpeak? nvdaSpeak;
    static bool nvdaLoadTried;

    static dynamic? sapi;   // SAPI.SpVoice, created and used only on the worker thread
    static string? sapiVoiceName;

    /// <summary>Speaks the text the best way available and tells which way was used (None means nothing spoke: play a beep).</summary>
    public static void Speak(string text, bool useScreenReader, string? sapiVoice, Action<Way> done)
    {
        lock (gate)
        {
            if (worker == null)
            {
                worker = new Thread(Loop) { IsBackground = true, Name = "SoundSetup speech" };
                if (OperatingSystem.IsWindows()) worker.SetApartmentState(ApartmentState.STA);
                worker.Start();
            }
        }
        queue.Add(new Job(text, useScreenReader, sapiVoice, done));
    }

    /// <summary>Names of the installed SAPI voices, for the Settings list. Runs on the speech thread; the result comes back through the callback.</summary>
    public static void ListVoices(Action<List<string>> done)
    {
        lock (gate)
        {
            if (worker == null)
            {
                worker = new Thread(Loop) { IsBackground = true, Name = "SoundSetup speech" };
                if (OperatingSystem.IsWindows()) worker.SetApartmentState(ApartmentState.STA);
                worker.Start();
            }
        }
        listCallback = done;
        queue.Add(new Job("\u0001list", false, null, _ => { }));
    }
    static Action<List<string>>? listCallback;

    static void Loop()
    {
        foreach (var job in queue.GetConsumingEnumerable())
        {
            Way used = Way.None;
            try
            {
                if (job.Text == "\u0001list") { DoList(); continue; }
                if (job.UseScreenReader)
                {
                    if (TryNvda(job.Text)) used = Way.Nvda;
                    else if (TryJaws(job.Text)) used = Way.Jaws;
                }
                if (used == Way.None && TrySapi(job.Text, job.Voice)) used = Way.Sapi;
            }
            catch { }
            try { job.Done(used); } catch { }
        }
    }

    static bool TryNvda(string text)
    {
        try
        {
            if (!nvdaLoadTried)
            {
                nvdaLoadTried = true;
                string path = Path.Combine(AppContext.BaseDirectory, "nvdaControllerClient.dll");
                if (File.Exists(path) && NativeLibrary.TryLoad(path, out var h))
                {
                    if (NativeLibrary.TryGetExport(h, "nvdaController_testIfRunning", out var a) &&
                        NativeLibrary.TryGetExport(h, "nvdaController_speakText", out var b))
                    {
                        nvdaTest = Marshal.GetDelegateForFunctionPointer<NvdaTest>(a);
                        nvdaSpeak = Marshal.GetDelegateForFunctionPointer<NvdaSpeak>(b);
                    }
                }
            }
            if (nvdaTest == null || nvdaSpeak == null) return false;
            if (nvdaTest() != 0) return false;      // NVDA is not running
            return nvdaSpeak(text) == 0;
        }
        catch { return false; }
    }

    static bool TryJaws(string text)
    {
        try
        {
            if (Process.GetProcessesByName("jfw").Length == 0) return false;   // JAWS is not running
            var t = Type.GetTypeFromProgID("FreedomSci.JawsApi");
            if (t == null) return false;                                       // JAWS is not registered for COM
            object? o = Activator.CreateInstance(t);
            if (o == null) return false;
            try
            {
                object? r = t.InvokeMember("SayString", System.Reflection.BindingFlags.InvokeMethod, null, o, new object[] { text, true });
                return r is bool b ? b : true;
            }
            finally { try { Marshal.FinalReleaseComObject(o); } catch { } }
        }
        catch { return false; }
    }

    static bool TrySapi(string text, string? voiceName)
    {
        try
        {
            if (sapi == null)
            {
                var t = Type.GetTypeFromProgID("SAPI.SpVoice");
                if (t == null) return false;
                sapi = Activator.CreateInstance(t);
                sapiVoiceName = "\u0000";
            }
            if (sapi == null) return false;
            string want = voiceName ?? "";
            if (sapiVoiceName != want)
            {
                sapiVoiceName = want;
                if (want.Length > 0)
                {
                    dynamic voices = sapi.GetVoices();
                    int n = voices.Count;
                    for (int i = 0; i < n; i++)
                    {
                        dynamic v = voices.Item(i);
                        if ((string)v.GetDescription() == want) { sapi.Voice = v; break; }
                    }
                }
            }
            sapi.Speak(text, 0);   // synchronous on the speech thread
            return true;
        }
        catch { return false; }
    }

    static void DoList()
    {
        var names = new List<string>();
        try
        {
            var t = Type.GetTypeFromProgID("SAPI.SpVoice");
            if (t != null)
            {
                dynamic? s = Activator.CreateInstance(t);
                if (s != null)
                {
                    dynamic voices = s.GetVoices();
                    int n = voices.Count;
                    for (int i = 0; i < n; i++) names.Add((string)voices.Item(i).GetDescription());
                }
            }
        }
        catch { }
        try { listCallback?.Invoke(names); } catch { }
    }
}
