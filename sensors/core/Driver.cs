using System; using System.ComponentModel; using System.IO; using System.Runtime.InteropServices; using System.Text; using System.Threading; using Microsoft.Win32.SafeHandles;
namespace DataHud.Reader;

/// PawnIO with one of its signed modules. Only asks for the few values Chip needs; there is no way to write through it.
public sealed unsafe class Driver : IRegisters, IDisposable
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string n, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr t);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte* i, uint il, byte* o, uint ol, out uint got, IntPtr ov);
    readonly SafeFileHandle _h; readonly Mutex? _pci;
    public Driver(string module)
    {
        _h = CreateFileW(@"\\?\GLOBALROOT\Device\PawnIO", 0xC0000000, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero); if (_h.IsInvalid) throw new Win32Exception();
        using var s = typeof(Driver).Assembly.GetManifestResourceStream(module + ".bin") ?? throw new FileNotFoundException(module); var b = new byte[s.Length]; for (int n = 0, k; n < b.Length; n += k) if ((k = s.Read(b, n, b.Length - n)) == 0) throw new EndOfStreamException();
        fixed (byte* p = b) if (!DeviceIoControl(_h, 41394u << 16 | 0x821 << 2, p, (uint)b.Length, null, 0, out _, IntPtr.Zero)) { int e = Marshal.GetLastWin32Error(); _h.Dispose(); throw new Win32Exception(e); }
        if (module.StartsWith("AMD", StringComparison.Ordinal)) _pci = new Mutex(false, @"Global\Access_PCI");     // shared by HWiNFO64, FanControl and the like
    }
    ulong Ask(string what, uint at)
    {
        var i = new byte[40]; Encoding.ASCII.GetBytes(what, 0, what.Length, i, 0); BitConverter.GetBytes((long)at).CopyTo(i, 32); ulong r = 0;
        fixed (byte* p = i) if (!DeviceIoControl(_h, 41394u << 16 | 0x841 << 2, p, 40, (byte*)&r, 8, out _, IntPtr.Zero)) throw new Win32Exception(); return r;
    }
    public ulong Msr(uint at) => Ask("ioctl_read_msr", at);
    /// Zero when another program holds the line for too long; Chip turns that into "nothing".
    public uint Smn(uint at)
    {
        bool mine; try { mine = _pci!.WaitOne(50); } catch (AbandonedMutexException) { mine = true; } if (!mine) return 0;
        try { return (uint)Ask("ioctl_read_smn", at); } finally { _pci!.ReleaseMutex(); }
    }
    public void Dispose() { _h.Dispose(); _pci?.Dispose(); }

    /// Which processor Windows says this is; the same in every .NET.
    public static Chip ThisPc()
    {
        using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"); return Named(k?.GetValue("VendorIdentifier") as string, k?.GetValue("Identifier") as string, k?.GetValue("ProcessorNameString") as string);
    }
    public static Chip Named(string? maker, string? id, string? name)
    {
        int Of(string word) { var p = (id ?? "").Split(' '); int i = Array.IndexOf(p, word); return i >= 0 && i + 1 < p.Length && int.TryParse(p[i + 1], out int v) ? v : 0; }
        return new(maker == "AuthenticAMD" ? Maker.Amd : maker == "GenuineIntel" ? Maker.Intel : Maker.Other, Of("Family"), Of("Model"), (name ?? "").Trim());
    }
}
