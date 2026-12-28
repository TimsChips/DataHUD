using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace DataHUD;

/// How long the motherboard took before Windows began to load: "Last BIOS time" on Task Manager's Startup Apps page. The board measures it, Windows writes it down at the start.
public static class Bios
{
    /// One start of this PC: when Windows began, the board's milliseconds, and how it started (0 in full, 1 with Fast Startup, 2 out of hibernation).
    public sealed record Start(DateTime At, int Ms, int Kind = 0);
    public const string Label = "Last BIOS Time"; const int Keep = 10, Enough = 3;
    /// The last start, or null when the board doesn't say. Asked for off the main thread.
    public static Start? Last { get; private set; }
    /// Earlier starts of this PC, newest last.
    public static IReadOnlyList<Start> Before = Array.Empty<Start>();
    /// Someone keeps the starts, for comparing.
    public static Action<Start>? Found;

    public static void Look()
    {
        var now = Judge(Machine("FwPOSTTime"), Began()); bool fresh = now != null && now != Last; Last = now; if (fresh) Found?.Invoke(now!);
    }
    /// Older PCs, and those that start the old way without UEFI, have no number or a zero.
    public static Start? Judge(object? said, (DateTime At, int Kind) began) => said is int and > 0 and var ms ? new(began.At, ms, began.Kind) : null;
    static object? Machine(string name) { try { return Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Power", name, null); } catch (Exception e) when (e is System.Security.SecurityException or System.IO.IOException) { return null; } }
    /// Fast Startup and hibernation don't begin Windows' own clock again, so the log says when the PC was really turned on.
    static (DateTime, int) Began()
    {
        try
        {
            var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("System", System.Diagnostics.Eventing.Reader.PathType.LogName, "*[System[Provider[@Name='Microsoft-Windows-Kernel-Boot'] and EventID=27]]") { ReverseDirection = true };
            using var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q); using var e = r.ReadEvent();
            if (e?.TimeCreated is { } at) return (at, e.Properties.Count > 0 && int.TryParse(e.Properties[0].Value?.ToString(), out int kind) ? kind : 0);
        }
        catch (Exception e) when (e is System.Diagnostics.Eventing.Reader.EventLogException or UnauthorizedAccessException) { }
        return (DateTime.Now.AddMilliseconds(-Environment.TickCount64), 0);
    }

    /// The saved starts with this one added, or null when it is there already. The same millisecond twice is most likely a number that wasn't measured again.
    public static List<Start>? With(IReadOnlyList<Start>? saved, Start now)
    {
        var l = (saved ?? Array.Empty<Start>()).Where(s => s is { Ms: > 0 }).OrderBy(s => s.At).ToList(); if (l.Any(s => Math.Abs((s.At - now.At).TotalMinutes) < 2) || l.LastOrDefault()?.Ms == now.Ms) return null;
        l.Add(now); return l.TakeLast(Keep + 1).ToList();
    }
    /// The middle of the starts before this one, once there are a few.
    public static (double Seconds, int Of)? Usual(IReadOnlyList<Start> saved, Start now)
    {
        var l = saved.Where(s => s.At < now.At.AddMinutes(-2)).OrderByDescending(s => s.At).Take(Keep).Select(s => s.Ms / 1000.0).Order().ToList(); return l.Count < Enough ? null : ((l[(l.Count - 1) / 2] + l[l.Count / 2]) / 2, l.Count);
    }
    static string Day(DateTime at) => at.ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture);
    public static string Text(Start s) => $"{(s.Ms / 1000.0).ToString("0.0", CultureInfo.InvariantCulture)} s, when the PC started on {Day(s.At)}";
    public static string Tip(Start s, IReadOnlyList<Start> saved)
    {
        string how = s.Kind switch { 1 => " with Fast Startup", 2 => " out of hibernation", _ => "" }, t = $"How long the motherboard needed after power on, before Windows began to load. Task Manager calls it Last BIOS time.\nFrom the start on {Day(s.At)}{how}. Waking from sleep doesn't count.";
        if (Usual(saved, s) is { } u) { double now = s.Ms / 1000.0; t += $"\nUsually about {u.Seconds.ToString("0", CultureInfo.InvariantCulture)} s on this PC (last {u.Of} starts)." + (now >= u.Seconds * 1.5 && now >= u.Seconds + 5 ? " This one took longer." : ""); }
        return t + "\n\nWhat can make it long:\n• The board testing its memory, most with DDR5, and after a BIOS update or new RAM\n• Many drives or USB devices\n• Starting from the network turned on in the BIOS\n• Fast Boot turned off in the BIOS";
    }
    public static string? Tip() => Last is { } s ? Tip(s, Before) : null;
}
