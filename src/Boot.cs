using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace DataHUD;

/// How long starting and closing take, step by step. Only kept with the developer switch --timing <file>.
public static class Boot
{
    static List<string>? _marks; static string _file = ""; static DateTime _born;
    public static void Begin(string? file) { if (file == null) return; _file = file; _born = Process.GetCurrentProcess().StartTime; _marks = new(); Mark("Main"); }
    public static void Mark(string what)
    {
        if (_marks is not { } m) return;
        lock (m) m.Add(FormattableString.Invariant($"{(DateTime.Now - _born).TotalMilliseconds:0}\t{System.Runtime.JitInfo.GetCompilationTime().TotalMilliseconds:0}\t{what}"));
    }
    static readonly HashSet<string> _once = new();
    public static void Once(string what) { if (_marks == null) return; lock (_once) if (!_once.Add(what)) return; Mark(what); }
    public static void Save() { if (_marks is { } m) lock (m) System.IO.File.WriteAllLines(_file, m); }
}
