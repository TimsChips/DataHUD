using System;
using System.Runtime.InteropServices;

namespace DataHUD;

/// Whether a laptop runs on its battery right now. DataHUD then reads less and draws less.
public static class Power
{
    static bool _on; static long _asked = -1; static bool? _pretend;
    /// Asked at most every five seconds.
    public static bool OnBattery
    {
        get
        {
            if (_pretend is { } p) return p;
            long now = Environment.TickCount64; if (_asked >= 0 && now - _asked < 5000) return _on;
            _asked = now; return _on = GetSystemPowerStatus(out var s) && s.Line == 0; // 255 is unknown, as on some desktops
        }
    }
    /// Developer check.
    public static void Pretend(bool? on) => _pretend = on;

    [StructLayout(LayoutKind.Sequential)] struct Status { public byte Line, Flag, Percent, Saver; public int Life, FullLife; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out Status s);
}
