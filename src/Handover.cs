using System;
using System.Threading;

namespace DataHUD;

/// Closing DataHUD and opening it right away: the new copy waits until the old one has saved its charts and sessions, instead of finding it still there and giving up.
public static class Handover
{
    static string Name(string who) => who + ".Saving";
    /// Held by the copy that is closing, until it has saved or is gone.
    public static Mutex Hold(string who) { var m = new Mutex(false, Name(who)); try { m.WaitOne(0); } catch (AbandonedMutexException) { } return m; }
    /// False when the old copy still hasn't finished after this long.
    public static bool Wait(string who, int ms = 5000)
    {
        if (!Mutex.TryOpenExisting(Name(who), out var m)) return true;
        using (m) try { if (!m.WaitOne(ms)) return false; m.ReleaseMutex(); return true; } catch (AbandonedMutexException) { m.ReleaseMutex(); return true; }
    }
}
