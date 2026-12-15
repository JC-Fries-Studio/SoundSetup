using System.Collections.Concurrent;

namespace SoundSetup;

/// <summary>
/// The one thread that touches Windows Core Audio (NAudio's MMDevice, MMDeviceEnumerator, WasapiCapture, WasapiOut).
///
/// Why: the window runs on an STA thread. Core Audio objects made there cannot be used from another thread,
/// because IMMDevice has no marshalling proxy, so the cast fails with E_NOINTERFACE (0x80004002).
/// That was the 1.0.0 Test error. Now every Core Audio object is made, used and disposed on this one MTA thread,
/// and only plain data (device ID strings, names, samples) leaves it.
/// </summary>
public static class AudioThread
{
    static readonly BlockingCollection<Action> queue = new();
    static readonly Thread thread;

    static AudioThread()
    {
        thread = new Thread(Loop) { IsBackground = true, Name = "SoundSetup Core Audio" };
        if (OperatingSystem.IsWindows()) thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    static void Loop()
    {
        foreach (var work in queue.GetConsumingEnumerable())
        {
            try { work(); } catch { /* each job reports its own errors through its Task */ }
        }
    }

    public static bool IsCurrent => Thread.CurrentThread == thread;

    /// <summary>Throws if Core Audio is about to be used from any other thread. Called by every Core Audio entry point.</summary>
    public static void EnsureOn()
    {
        if (!IsCurrent)
            throw new InvalidOperationException("Internal error: Core Audio used outside the audio thread.");
    }

    public static Task<T> Run<T>(Func<T> work)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (IsCurrent)
        {
            try { tcs.SetResult(work()); } catch (Exception ex) { tcs.SetException(ex); }
            return tcs.Task;
        }
        queue.Add(() =>
        {
            try { tcs.SetResult(work()); } catch (Exception ex) { tcs.SetException(ex); }
        });
        return tcs.Task;
    }

    public static Task Run(Action work) => Run(() => { work(); return true; });

    /// <summary>Runs the work and waits for it (for quick jobs such as listing devices or starting the cable).</summary>
    public static T Invoke<T>(Func<T> work) => Run(work).GetAwaiter().GetResult();

    public static void Invoke(Action work) => Run(work).GetAwaiter().GetResult();

    /// <summary>Waits at most the given time; used when the app closes so it never hangs.</summary>
    public static bool Invoke(Action work, TimeSpan timeout)
    {
        var t = Run(work);
        try { return t.Wait(timeout); } catch { return true; }
    }

    /// <summary>Queues the work without waiting (beeps).</summary>
    public static void Post(Action work) => queue.Add(() => { try { work(); } catch { } });
}

/// <summary>A device as plain data, safe to keep on the window thread.</summary>
public sealed record AudioDevice(string Id, string Name);
