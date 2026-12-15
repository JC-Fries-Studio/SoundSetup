// VolumeThread.cs (1.7.3.40): the volume keys get a thread of their own.
//
// 1.7.3.34 to 1.7.3.39 ran every volume press on AudioThread, the same queue the app uses for recording, playback and
// device work. A press therefore waited behind whatever was already queued there: with a live microphone in use, a key
// press could sit in that queue for the length of the job in front of it, and the window looked hung. Core Audio work
// has to stay on one MTA thread, so the fix is a second MTA thread for the volume path alone: a press never queues
// behind a recording, and a recording never waits for a key press.
using System.Collections.Concurrent;

namespace SoundSetup;

public static class VolumeThread
{
    static readonly BlockingCollection<Action> queue = new();
    static readonly Thread thread;

    static VolumeThread()
    {
        thread = new Thread(Loop) { IsBackground = true, Name = "SoundSetup Volume Keys" };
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

    /// <summary>Throws if Core Audio is about to be used from any other thread. Called by every volume entry point.</summary>
    public static void EnsureOn()
    {
        if (!IsCurrent)
            throw new InvalidOperationException("Internal error: the volume path used Core Audio outside its own thread.");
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

    /// <summary>Runs the work and waits for it. A volume step is a few milliseconds, so waiting is what a key press does.</summary>
    // 1.7.3.41: the wait is bounded. If the volume thread is stuck behind something, a key press used to wait for ever and
    // the window looked hung. After five seconds it gives up and throws, and the caller already turns that into
    // "Cannot change the volume".
    public static T Invoke<T>(Func<T> work) => WaitFor(Run(work), 5000);

    /// <summary>The bounded wait, in one place so a test can prove it gives up instead of waiting for ever.</summary>
    public static T WaitFor<T>(Task<T> task, int milliseconds)
    {
        try
        {
            if (!task.Wait(milliseconds)) throw new TimeoutException("the volume thread did not answer within " + milliseconds + " ms");
        }
        catch (AggregateException) { /* the work itself failed: GetResult below throws the real exception */ }
        return task.GetAwaiter().GetResult();
    }
}
