using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using DataHUD;

/// The RAM of an app is the private working set of all its processes, as Task Manager counts it. Compared with what Windows says about the same processes right before and right after.
/// The processes are quiet copies of this program under a name of their own: DataHUD adds up everything with one name, and other test runs can be open.
static class RamTests
{
    /// Between the two, give or take only the rounding.
    static bool Agrees(double ours, double before, double after) => ours >= Math.Min(before, after) - 1024 && ours <= Math.Max(before, after) + 1024;

    public static void Run(Action<string, bool> C)
    {
        string name = "RamCheck" + Environment.ProcessId, exe = Path.Combine(AppContext.BaseDirectory, name + ".exe"); File.Copy(Environment.ProcessPath!, exe, true); var open = new List<Process>();
        try
        {
            var apps = new AppMonitor(); foreach (int many in new[] { 1, 2 })
            {
                var p = Process.Start(new ProcessStartInfo(exe, "--quiet-child") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true })!; open.Add(p); p.StandardOutput.ReadLine(); Thread.Sleep(500);
                bool told = true; double Windows() => open.Sum(o => { double v = Private(o); told &= v > 0; return v; });
                double before = Windows(), ours = (apps.Read(false).FirstOrDefault(a => a.Name == name)?.Ram ?? 0) * 1073741824, after = Windows(); string what = many == 1 ? "ram of an app" : "ram of an app with two processes";
                if (!told) { foreach (var o in open) o.Refresh(); C($"{what} is no more than Windows says about all it uses (this Windows doesn't tell its private part)", ours > 1 << 20 && ours <= open.Sum(o => o.WorkingSet64)); continue; }
                C($"{what} agrees with Windows ({ours / 1048576:0.0} MB, Windows {before / 1048576:0.0} and {after / 1048576:0.0})", Agrees(ours, before, after)); C($"{what}: 5% off would be noticed", !Agrees(ours * 1.05, before, after) && !Agrees(ours * 0.95, before, after));
            }
        }
        finally { foreach (var p in open) { p.StandardInput.Close(); if (!p.WaitForExit(5000)) p.Kill(); p.WaitForExit(); p.Dispose(); } try { File.Delete(exe); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }
    /// Holds some memory and does nothing until the checks let go of it.
    public static void Child() { var keep = new byte[60 << 20]; new Random(1).NextBytes(keep); Console.WriteLine("ready"); Console.In.ReadLine(); GC.KeepAlive(keep); }

    /// Zero when this Windows doesn't tell it yet.
    static double Private(Process p) { var m = new Memory { Size = (uint)Marshal.SizeOf<Memory>() }; return K32GetProcessMemoryInfo(p.Handle, ref m, m.Size) ? m.PrivateWorkingSet : 0; }
    [StructLayout(LayoutKind.Sequential)] struct Memory { public uint Size, Faults; public nuint PeakWorkingSet, WorkingSet, A, B, C, D, Pagefile, PeakPagefile, Private, PrivateWorkingSet; public ulong Shared; }
    [DllImport("kernel32.dll")] static extern bool K32GetProcessMemoryInfo(IntPtr process, ref Memory m, uint size);
}
