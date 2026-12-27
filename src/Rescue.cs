using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace DataHUD;

/// When something unexpected goes wrong: writes down what happened, saves the game being played and opens DataHUD again.
/// After three times in ten minutes it stops trying and says so instead.
public static class Rescue
{
    const int Tries = 3; static readonly TimeSpan Within = TimeSpan.FromMinutes(10);
    static readonly DateTime Started = DateTime.Now;
    static int _busy;

    /// This copy was opened again after a crash.
    public static bool Reopened { get; private set; }
    public static string FileIn(string folder) => Path.Combine(folder, "DataHUD Errors.txt");

    /// Waits until the crashed copy is really gone, or this one would think DataHUD is already running.
    public static void Begin(string[] args)
    {
        // Without this, an error in the tray menu shows Windows' own error box and never gets here.
        System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.ThrowException);
        if (After(args, "--after") is not { } id) return;
        Reopened = true;
        try { using var p = Process.GetProcessById(int.Parse(id)); if (p.ProcessName == Process.GetCurrentProcess().ProcessName) p.WaitForExit(10000); }
        catch (Exception e) when (e is ArgumentException or FormatException or InvalidOperationException or System.ComponentModel.Win32Exception) { } // already gone
    }

    public static void Watch(string[] args, string folder, Action tidy) => AppDomain.CurrentDomain.UnhandledException += (_, e) =>
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) Thread.Sleep(Timeout.Infinite); // a second error while handling the first
        string file = FileIn(folder);
        try { Write(file, e.ExceptionObject?.ToString() ?? "Unknown error"); } catch (Exception) { } // a full disk must not stop the rest
        try { tidy(); } catch (Exception) { }
        try { Reopen(args, file, folder); } catch (Exception) { }
        Process.GetCurrentProcess().Kill(); // skips Windows' own crash handling, which can take a while
    };

    /// Settings that break every start are kept under another name, and DataHUD begins with fresh ones. Games stay.
    static void SetAside(string folder)
    {
        string s = Path.Combine(folder, "settings.json"); if (File.Exists(s)) File.Move(s, Path.Combine(folder, "settings set aside.json"), true); File.Delete(s + ".bak");
    }

    static void Reopen(string[] args, string file, string folder)
    {
        var now = DateTime.Now;
        var before = (After(args, "--crashes") ?? "").Split(',').Select(t => long.TryParse(t, out long n) && n > 0 && n <= now.Ticks ? new DateTime(n) : default).Where(t => now - t < Within).ToList();
        var go = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Environment.ProcessPath!)! };
        if (before.Count == Tries - 1 && now - Started < TimeSpan.FromSeconds(30)) try { SetAside(folder); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the last try
        if (before.Count >= Tries)
        {
            foreach (var a in new[] { "--stopped", file }) go.ArgumentList.Add(a);
            if (After(args, "--stopped-shot") is { } shot) { go.ArgumentList.Add("--shot"); go.ArgumentList.Add(shot); } // developer check
        }
        else
        {
            for (int i = 0; i < args.Length; i++) if (args[i] is "--after" or "--crashes") i++; else go.ArgumentList.Add(args[i]);
            foreach (var a in new[] { "--after", Environment.ProcessId.ToString(), "--crashes", string.Join(",", before.Append(now).Select(t => t.Ticks)) }) go.ArgumentList.Add(a);
        }
        Process.Start(go)?.Dispose();
    }

    const string Line = "\r\n----------------------------------------\r\n";

    /// Newest first, the last ten only.
    static void Write(string file, string what)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var old = File.Exists(file) ? File.ReadAllText(file).Split(Line).Skip(1).Where(t => t.Trim() != "").Take(9) : Enumerable.Empty<string>();
        var up = DateTime.Now - Started; if (what.Length > 6000) what = what[..6000] + "…";
        string note = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}, after running {(int)up.TotalHours}h {up.Minutes}m {up.Seconds}s\r\nDataHUD {SelfUpdate.Mine}, build {typeof(Rescue).Module.ModuleVersionId.ToString()[..8]}, Windows {Environment.OSVersion.Version}\r\n{Private(what)}\r\n";
        File.WriteAllText(file, "If DataHUD keeps closing, send this file to the person who gave it to you.\r\n" + Line + string.Join(Line, old.Prepend(note)));
    }

    /// The file is meant to be sent to someone, so it leaves out the Windows user name and the PC's name.
    public static string Private(string text)
    {
        text = text.Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "~", StringComparison.OrdinalIgnoreCase);
        foreach (var (name, word) in new[] { (Environment.UserName, "(user)"), (Environment.MachineName, "(pc)") })
            if (name.Length > 1) text = System.Text.RegularExpressions.Regex.Replace(text, $@"(?<!\w){System.Text.RegularExpressions.Regex.Escape(name)}(?!\w)", word, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return text;
    }

    public static void Show(string file)
    {
        if (File.Exists(file)) Process.Start("explorer.exe", $"/select,\"{file}\"")?.Dispose();
    }

    static string? After(string[] args, string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

    /// Developer check: breaks on purpose, in the different places an error can come from.
    public static void Break(string where, System.Windows.Threading.Dispatcher ui)
    {
        void Bad() => throw new InvalidOperationException($"Broken on purpose ({where}) in {Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)} by {Environment.UserName}");
        if (where == "start") Bad();
        if (where == "menu") { var t = new System.Windows.Forms.Timer { Interval = 2500 }; t.Tick += (_, _) => { t.Stop(); Bad(); }; t.Start(); return; }
        new Thread(() => { Thread.Sleep(2500); if (where == "ui") ui.BeginInvoke(Bad); else Bad(); }) { IsBackground = true }.Start();
    }
}
