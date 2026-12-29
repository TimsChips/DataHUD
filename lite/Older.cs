using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

// Windows' own folder only, so a file placed next to DataHUD Lite is never loaded in place of a real one.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace DataHUD
{
    /// What the shared files use and the .NET Framework in Windows doesn't have yet.
    static class Older
    {
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        static readonly string Me = Process.GetCurrentProcess().MainModule.FileName; static readonly int Id = Process.GetCurrentProcess().Id;

        extension(Environment) { public static long TickCount64 => (long)GetTickCount64(); public static string? ProcessPath => Me; public static int ProcessId => Id; }
        extension(Math)
        {
            public static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
            public static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
        }
        extension(double) { public static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v); }
        extension(Encoding) { public static Encoding Latin1 => Encoding.GetEncoding(28591); }
        extension(File) { public static void Move(string from, string to, bool over) { if (over && File.Exists(to)) File.Delete(to); File.Move(from, to); } }

        public static bool Contains(this string s, string part, StringComparison how) => s.IndexOf(part, how) >= 0;
        public static bool Contains(this string s, char c) => s.IndexOf(c) >= 0;
        public static bool StartsWith(this string s, char c) => s.Length > 0 && s[0] == c;
        public static string[] Split(this string s, char by, int most) => s.Split(new[] { by }, most);
        public static IEnumerable<T> Order<T>(this IEnumerable<T> all) => all.OrderBy(x => x);
        public static T? MinBy<T, K>(this IEnumerable<T> all, Func<T, K> by) => all.OrderBy(by).FirstOrDefault();
        public static T? MaxBy<T, K>(this IEnumerable<T> all, Func<T, K> by) => all.OrderByDescending(by).FirstOrDefault();
        public static IEnumerable<T> DistinctBy<T, K>(this IEnumerable<T> all, Func<T, K> by) => all.GroupBy(by).Select(g => g.First());
        public static IEnumerable<T> TakeLast<T>(this IEnumerable<T> all, int n) { var l = all.ToList(); return l.Skip(Math.Max(0, l.Count - n)); }
        public static V GetValueOrDefault<K, V>(this IReadOnlyDictionary<K, V> d, K key, V other) => d.TryGetValue(key, out var v) ? v : other;
        public static void Deconstruct<K, V>(this KeyValuePair<K, V> p, out K key, out V value) { key = p.Key; value = p.Value; }
        public static void Kill(this Process p, bool tree) => p.Kill();
        public static Task WaitForExitAsync(this Process p) => Task.Run(() => p.WaitForExit());
    }

    public static class Degrees
    {
        public static bool F;
        public static double Show(double c) => F ? c * 1.8 + 32 : c;
        public static string Say(double c) => $"{Show(c):0} {(F ? "°F" : "°C")}";
    }
    /// Lite lists no apps, so nothing has to be left out.
    static class WindowsParts { public static System.Collections.Generic.IEnumerable<AppUse> Apps(this System.Collections.Generic.IEnumerable<AppUse> all) => all; }
    public record AppUse(string Name, double Cpu, double Ram, double Gpu, int Count = 1) { public string Label = Name; public double Held { get; set; } }
}

namespace System
{
    readonly struct Index
    {
        readonly int _v; public Index(int value, bool fromEnd = false) => _v = fromEnd ? ~value : value;
        public static implicit operator Index(int v) => new(v);
        public int GetOffset(int length) => _v < 0 ? length + _v + 1 : _v;
        public static Index End => new(0, true); public static Index Start => new(0);
    }
    readonly struct Range
    {
        public Index Start { get; } public Index End { get; } public Range(Index a, Index b) { Start = a; End = b; }
        public static Range StartAt(Index a) => new(a, Index.End); public static Range EndAt(Index b) => new(Index.Start, b); public static Range All => new(Index.Start, Index.End);
    }
}

namespace System.Runtime.CompilerServices { static class IsExternalInit { } }
