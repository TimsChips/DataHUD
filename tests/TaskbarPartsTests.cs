using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using DataHUD;
using Forms = System.Windows.Forms;

/// The look for a taskbar's buttons and icons, on a window made here. It lies outside the screen and never takes focus.
static class TaskbarPartsTests
{
    sealed class Bar : Forms.Form { protected override bool ShowWithoutActivation => true; protected override Forms.CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000080; return p; } } }
    [StructLayout(LayoutKind.Sequential)] struct Sum { public uint Size; public nuint Used, Held, Reserved, Most; }
    [DllImport("kernel32.dll")] static extern IntPtr GetProcessHeap(); [DllImport("kernel32.dll")] static extern bool HeapSummary(IntPtr heap, uint flags, ref Sum s);
    static double Used() { for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); } var s = new Sum { Size = (uint)Marshal.SizeOf<Sum>() }; return HeapSummary(GetProcessHeap(), 0, ref s) ? s.Used / 1024.0 : 0; }

    /// Alone: tests - --taskbar-memory. The old way left about 880 KB after each 300 looks.
    public static int Memory()
    {
        int code = 1; With(handle =>
        {
            void Look(int n) { for (int i = 0; i < n; i++) { using var a = TaskbarParts.Buttons(handle); if (a.All.Count > 0) { a.Keep(a.All[0]); TaskbarParts.Inside(a.All[0]); } using var b = TaskbarParts.TrayIcons(handle); } }
            Look(600); var more = Enumerable.Range(0, 5).Select(_ => { double was = Used(); Look(300); return Used() - was; }).ToList(); double middle = more.Order().ElementAt(2);
            Console.WriteLine($"KB after each 300 looks: {string.Join(", ", more.Select(x => x.ToString("0")))}, at most 100 in the middle"); code = middle < 100 ? 0 : 1;
        });
        return code;
    }

    /// A window with two buttons, on a thread of its own. The work runs off that thread, as in the app.
    static void With(Action<IntPtr> work)
    {
        IntPtr handle = IntPtr.Zero; Bar? bar = null; using var ready = new ManualResetEventSlim();
        var t = new Thread(() => { bar = new Bar { FormBorderStyle = Forms.FormBorderStyle.None, StartPosition = Forms.FormStartPosition.Manual, Left = -9000, Top = -9000, Width = 600, Height = 48, ShowInTaskbar = false, Text = "DataHUD check" }; foreach (int x in new[] { 10, 200 }) bar.Controls.Add(new Forms.Button { Name = "Button" + x, Text = "x", Left = x, Top = 4, Width = 100, Height = 40 }); bar.Controls.Add(new Forms.Label { Text = "no button", Left = 400, Width = 80 }); bar.Shown += (_, _) => { handle = bar.Handle; ready.Set(); }; Forms.Application.Run(bar); }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA); t.Start(); if (!ready.Wait(10_000)) throw new TimeoutException("no window to look at");
        try { System.Threading.Tasks.Task.Run(() => work(handle)).Wait(); }
        finally { bar!.BeginInvoke(() => bar.Close()); t.Join(5000); }
    }

    public static void Run(Action<string, bool> check) => With(handle =>
    {
        using (var f = TaskbarParts.Buttons(handle)) { var l = f.All.OrderBy(p => p.Box.X).ToList(); check("taskbar look: both buttons and nothing else", l.Count == 2 && l.All(p => p.Box.Width > 0 && p.Kind != "") && l[0].Id != l[1].Id); check("taskbar look: where one is now", l.Count == 2 && TaskbarParts.Now(l[1].Which) == l[1].Box); check("taskbar look: inside a button", l.Count == 2 && TaskbarParts.Inside(l[0]).Count == 0); var kept = l.Count == 2 ? f.Keep(l[0]) : null; var at = l.Count == 2 ? l[0].Box : default; f.Dispose(); check("taskbar look: a kept button can still be asked", kept != null && TaskbarParts.Now(kept) == at); }
        using (var f = TaskbarParts.TrayIcons(handle)) check("taskbar look: no tray icons there", f.All.Count == 0);
        bool said = false; try { TaskbarParts.Buttons(new IntPtr(-5)); } catch (Exception) { said = true; } check("taskbar look: a window that is gone is an error, which the caller expects", said);
        // In a program of its own: the checks before this one still give memory back meanwhile, far more than this is about.
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, new[] { "-", "--taskbar-memory" }) { RedirectStandardOutput = true, CreateNoWindow = true })!; string told = p.StandardOutput.ReadToEnd().Trim().Split('\n')[^1]; p.WaitForExit(); check("taskbar look: nothing stays behind: " + told, p.ExitCode == 0 && told != "");
    });
}
