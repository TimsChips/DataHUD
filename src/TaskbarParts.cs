using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;

namespace DataHUD;

/// The buttons and icons on a taskbar and where they are, asked of Windows' accessibility layer directly.
/// .NET's own way of asking keeps a few KB for good each time, and DataHUD looks up to every three seconds, so it grew by several MB an hour. Here everything is given back right after the look.
/// All answers come with one question, so Explorer is asked once and not again for every button.
static class TaskbarParts
{
    internal sealed class Part { public IPart Which = null!; public Rect Box; public string Id = "", Kind = ""; public bool Unseen; }

    /// What one look found. Gives everything back at the end.
    internal sealed class Found : IDisposable
    {
        public readonly List<Part> All = new(); IPart? _kept;
        /// This one is asked again later, so it isn't given back with the others. .NET does that once nobody needs it any more.
        public IPart Keep(Part p) => _kept = p.Which;
        public void Dispose() { foreach (var p in All) if (!ReferenceEquals(p.Which, _kept)) Free(p.Which); All.Clear(); }
    }

    const int Descendants = 4, Box = 30001, KindOf = 30003, Id = 30011, Class = 30012, Offscreen = 30022, Button = 50000;
    static readonly object Lock = new(); static IAccess? _ask; static object? _buttons, _icons, _any; static IWanted? _want;

    static IAccess Ask()
    {
        lock (Lock)
        {
            if (_ask != null) return _ask;
            var a = (IAccess)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("ff48dba4-60ef-4201-aa87-54103eef594e"))!)!;
            _buttons = a.CreatePropertyCondition(KindOf, Button); _icons = a.CreatePropertyCondition(Id, "SystemTrayIcon"); _any = a.CreateTrueCondition();
            _want = a.CreateCacheRequest(); foreach (int p in new[] { Box, Id, Class, Offscreen }) _want.AddProperty(p);
            return _ask = a;
        }
    }

    public static Found Buttons(IntPtr bar) => Look(bar, () => _buttons!);
    public static Found TrayIcons(IntPtr bar) => Look(bar, () => _icons!);

    static Found Look(IntPtr bar, Func<object> which)
    {
        var top = Ask().ElementFromHandle(bar); if (top == null) throw new COMException("nothing known about this window"); try { return Under(top, which()); } finally { Free(top); }
    }

    static Found Under(IPart top, object which)
    {
        var f = new Found(); IParts? l = null;
        try
        {
            l = top.FindAllBuildCache(Descendants, which, _want!); if (l == null) return f; int n = l.Length();
            for (int i = 0; i < n; i++) { var e = l.GetElement(i); if (e == null) continue; f.All.Add(new Part { Which = e }); var p = f.All[f.All.Count - 1]; p.Box = Place(e.GetCachedPropertyValue(Box)); p.Id = e.GetCachedPropertyValue(Id) as string ?? ""; p.Kind = e.GetCachedPropertyValue(Class) as string ?? ""; p.Unseen = e.GetCachedPropertyValue(Offscreen) is true; }
            return f;
        }
        catch { f.Dispose(); throw; }
        finally { if (l != null) Free(l); }
    }

    /// Where the things inside a button are.
    public static List<Rect> Inside(Part button) { using var f = Under(button.Which, _any!); return f.All.ConvertAll(x => x.Box); }
    /// Where it is at this moment.
    public static Rect Now(IPart button) => Place(button.GetCurrentPropertyValue(Box));

    static Rect Place(object? v) => v is double[] { Length: 4 } d && d[2] >= 0 && d[3] >= 0 && (d[2] > 0 || d[3] > 0) ? new Rect(d[0], d[1], d[2], d[3]) : Rect.Empty;
    static void Free(object? o) { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }

    // Only what is needed. The order is Windows' own, so what isn't used keeps its place.
    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAccess
    {
        void _1(); void _2(); void _3(); IPart? ElementFromHandle(IntPtr window); void _5(); void _6(); void _7(); void _8(); void _9(); void _10(); void _11(); void _12(); void _13(); void _14(); void _15(); void _16(); void _17();
        IWanted CreateCacheRequest(); [return: MarshalAs(UnmanagedType.IUnknown)] object CreateTrueCondition(); void _20(); [return: MarshalAs(UnmanagedType.IUnknown)] object CreatePropertyCondition(int what, [MarshalAs(UnmanagedType.Struct)] object value);
    }
    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPart
    {
        void _1(); void _2(); void _3(); void _4(); void _5(); IParts? FindAllBuildCache(int where, [MarshalAs(UnmanagedType.IUnknown)] object which, IWanted what); void _7();
        [return: MarshalAs(UnmanagedType.Struct)] object? GetCurrentPropertyValue(int what); void _9(); [return: MarshalAs(UnmanagedType.Struct)] object? GetCachedPropertyValue(int what);
    }
    [ComImport, Guid("14314595-b4bc-4055-95f2-58f2e42c9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IParts { int Length(); IPart? GetElement(int at); }
    [ComImport, Guid("b32a92b5-bc25-4078-9c08-d7ee95c48e03"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWanted { void AddProperty(int what); }
}
