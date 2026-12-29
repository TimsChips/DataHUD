using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;

namespace DataHUD;

/// Keeps DataHUD small while nobody looks at it.
public static class Memory
{
    static int _shut; static bool? _card;

    /// Called every second. .NET keeps memory for the next busy moment; a while after the start, and after the panel closes, that moment is over.
    public static void Tidy(bool open)
    {
        if (open) { _shut = 0; return; }
        if (++_shut % 60 != 15) return; // and once a minute after that, or it fills up again
        if (_shut == 15) { Icons.Clear(); foreach (var p in Panel.Every) p.LetGo(); }
        GC.Collect(2, GCCollectionMode.Aggressive, true, true); // takes about 25 ms
        if (_shut == 15 && _card == true && !Panel.Every.Any(p => p.Scene.Moving)) { _card = false; RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly; }
        var o = new Optimize { Version = 1 }; HeapSetInformation(IntPtr.Zero, 3, ref o, 8); // Windows gives back what drawing the panel left over
        if (_shut == 15 && _card != true) { RenderOptions.ProcessRenderMode = RenderMode.Default; RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly; } // changing it makes Windows drop the pictures it kept of the closed panel
    }

    [StructLayout(LayoutKind.Sequential)] struct Optimize { public uint Version, Flags; }
    [DllImport("kernel32.dll")] static extern bool HeapSetInformation(IntPtr heap, int what, ref Optimize how, nint size);

    /// Called at the start, and whenever a theme starts or stops moving.
    /// Only a moving theme is worth the graphics card. Everything else is a few numbers a second, which the processor draws as fast and without loading the driver's 100 MB.
    public static void Draw()
    {
        bool moving = Panel.Every.Any(p => p.Scene.Moving); if (moving == _card || _card == true) return; // back to the processor only once the panel has been closed for a while: each change costs time, and leaves a few handles with the driver
        _card = moving; RenderOptions.ProcessRenderMode = moving ? RenderMode.Default : RenderMode.SoftwareOnly;
    }
}
