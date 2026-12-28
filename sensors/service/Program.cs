using System; using System.Diagnostics; using System.IO; using System.Linq; using System.Reflection; using System.Runtime.InteropServices; using System.ServiceProcess; using System.Threading;
using DataHud.Reader;
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
namespace System.Runtime.CompilerServices { static class IsExternalInit { } }

/// The part with rights. It has no window, no network and no settings, takes no commands, and starts one other program: the FPS tool from its own folder.
sealed class Sensors : ServiceBase
{
    const string Session = "DataHUD Sensors"; readonly CancellationTokenSource _stop = new(); Thread? _t;
    static double Utc() => (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds;
    static string Folder => Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!;
    static Process? Tool(string args, bool read) => Process.Start(new ProcessStartInfo(Path.Combine(Folder, "PresentMon.exe"), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = read, WorkingDirectory = Folder });

    internal static void Work(CancellationToken stop, Func<Board>? sheet = null, Action<FrameTool?>? got = null)
    {
        using var board = sheet?.Invoke() ?? Board.Create(); using var job = new Together(); var chip = Driver.ThisPc();
        using var tool = File.Exists(Path.Combine(Folder, "PresentMon.exe")) ? new FrameTool(() => { var p = Tool($"--output_stdout --no_console_stats --no_track_input --no_track_gpu --session_name \"{Session}\"", true); if (p != null) job.Add(p); return p; }, () => { using var p = Tool($"--session_name \"{Session}\" --terminate_existing_session", false); p?.WaitForExit(5000); }, Utc) : null;
        got?.Invoke(tool); new Feeder(chip, () => new Driver(chip.Module!), board, tool, Wanted, Utc).Run(stop);
    }
    static bool Wanted() { bool any = false; foreach (var n in new[] { "DataHUD", "DataHUD Lite" }) foreach (var p in Process.GetProcessesByName(n)) { any = true; p.Dispose(); } return any; }

    protected override void OnStart(string[] args) { _t = new Thread(() => { try { Work(_stop.Token); ExitCode = 0; } catch (Exception) { ExitCode = 1064; } if (!_stop.IsCancellationRequested) Stop(); }) { IsBackground = true }; _t.Start(); }
    protected override void OnStop() { _stop.Cancel(); if (Thread.CurrentThread != _t) _t?.Join(15000); }

    static int Main(string[] args)
    {
#if PRETEND
        return Pretend.Run(args);
#elif TRIAL
        return Trial.Run(args);
#else
        if (Environment.UserInteractive) return 1; Run(new Sensors { ServiceName = "DataHUDSensors", CanShutdown = true }); return 0;
#endif
    }
}

/// Windows ends everything in here together with this program, so the FPS tool is never left behind, not even after a crash.
sealed class Together : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct Limits { public long A, B; public uint Flags; public UIntPtr C, D; public uint E; public UIntPtr F; public uint G, H; public ulong I, J, K, L, M, N; public UIntPtr O, P, Q, R; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObjectW(IntPtr s, string? n); [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr j, int k, ref Limits l, int n); [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr j, IntPtr p); [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    readonly IntPtr _j = CreateJobObjectW(IntPtr.Zero, null); public bool Ok { get; }
    public Together() { var l = new Limits { Flags = 0x2000 }; Ok = SetInformationJobObject(_j, 9, ref l, Marshal.SizeOf<Limits>()); }
    public bool Add(Process p) => AssignProcessToJobObject(_j, p.Handle); public void Dispose() => CloseHandle(_j);
}
#if TRIAL
/// Test only. "Trial Sensors.exe" seconds log: the real thing with rights, but not as a service and with a sheet of its own. Halfway it ends the FPS tool, to see it come back.
static class Trial
{
    public const string Name = @"Global\DataHUD.Trial";
    public static int Run(string[] a)
    {
        int seconds = int.Parse(a[0]); using var log = new StreamWriter(a[1]) { AutoFlush = true }; void Say(string s) => log.WriteLine($"{DateTime.Now:HH:mm:ss} {s}"); Say("started, processor " + Driver.ThisPc());
        try
        {
            using var stop = new CancellationTokenSource(seconds * 1000); FrameTool? tool = null; var m = Process.GetCurrentProcess();
            using var half = new Timer(_ => { Say("ending the FPS tool on purpose, starts so far " + tool?.Starts); tool?.Again(); }, null, seconds * 500, -1);
            using var look = new Timer(_ => { m.Refresh(); Say($"{m.WorkingSet64 / 1048576} MB, private {m.PrivateMemorySize64 / 1048576} MB, handles {m.HandleCount}, {m.TotalProcessorTime.TotalSeconds:0.00} s of processor time, FPS tool starts {tool?.Starts}, understood {tool?.Lines.Understood}"); }, null, 20000, 60000);
            Sensors.Work(stop.Token, () => Board.Create(Name, "O:BAG:BAD:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GR;;;IU)", s => s.IsWellKnown(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid)), t => tool = t); Say("done, FPS tool starts " + tool?.Starts); return 0;
        }
        catch (Exception x) { Say("FAILED " + x); return 1; }
    }
}
#endif
#if PRETEND
/// Test only. "Pretend Sensors.exe" name rights seconds: the same code with pretend sensors. "... tool": pretends to be the FPS tool.
static class Pretend
{
    sealed class Pc : IRegisters { readonly Stopwatch _w = Stopwatch.StartNew(); public ulong Msr(uint a) => a == 0xC0010299 ? 16u << 8 : a == 0xC001029B ? (uint)(ulong)(_w.Elapsed.TotalSeconds * 90 * 65536) : 0; public uint Smn(uint a) => (uint)((71.5 + 49) * 8) << 21 | 0x80000; }
    public static int Run(string[] a)
    {
        string me = Assembly.GetExecutingAssembly().Location; if (a[0] == "tool")
        {
            var o = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true }; o.WriteLine("Application,ProcessID,SwapChainAddress,TimeInMs,MsBetweenPresents"); var w = Stopwatch.StartNew(); var C = System.Globalization.CultureInfo.InvariantCulture; double x = 0, y = 0;
            while (true) { double n = w.Elapsed.TotalMilliseconds; for (; x + 1000 / 144.0 < n; x += 1000 / 144.0) o.WriteLine(string.Format(C, "game.exe,777,0xA,{0},{1}", x, 1000 / 144.0)); for (; y + 20 < n; y += 20) o.WriteLine(string.Format(C, "other.exe,888,0xB,{0},20", y)); Thread.Sleep(15); }
        }
        using var job = new Together(); string self = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value; using var board = Board.Create(a[0], a[1], s => s.Value == self || s.IsWellKnown(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid)); double utc() => (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds;
        using var tool = new FrameTool(() => { var p = Process.Start(new ProcessStartInfo(me, "tool") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }); if (p != null && !job.Add(p)) Console.WriteLine("job refused"); return p; }, () => { }, utc);
        using var stop = new CancellationTokenSource(int.Parse(a[2]) * 1000); Console.WriteLine("job " + job.Ok); new Feeder(new Chip(Maker.Amd, 0x1A, 0x44, "Ryzen"), () => new Pc(), board, tool, () => true, utc).Run(stop.Token);
        var m = Process.GetCurrentProcess(); Console.WriteLine($"{m.WorkingSet64 / 1048576} MB, private {m.PrivateMemorySize64 / 1048576} MB, {m.TotalProcessorTime.TotalSeconds / int.Parse(a[2]) / Environment.ProcessorCount * 100:0.000}% of the processor, handles {m.HandleCount}"); return 0;
    }
}
#endif
