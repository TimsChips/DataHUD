using System.Collections.Generic; using System.Linq;
namespace DataHUD;

/// All Data without HWiNFO64: everything DataHUD reads by itself. The names are HWiNFO64's where it has the same reading, so cards and taskbar numbers someone added keep working.
public static class OwnRaw
{
    public static void Fill(List<Raw> to, Sample s, string cpu, string gpu, double?[] speeds, OwnExtra? extra = null, System.IntPtr card = default)
    {
        void Add(uint type, string part, string label, string unit, double? v) { if (v is { } x && double.IsFinite(x)) to.Add(new(type, part, label, unit, x, x, x, x)); }
        string c = cpu == "" ? "CPU" : "CPU [#0]: " + cpu; Add(1, c, "CPU (Tctl/Tdie)", "°C", s.CpuTemp); Add(1, c, "CPU CCD1 (Tdie)", "°C", OwnSensors.Cores.First); Add(1, c, "CPU CCD2 (Tdie)", "°C", OwnSensors.Cores.Second); Add(5, c, "CPU Package Power", "W", s.CpuPower); Add(7, c, "Total CPU Usage", "%", s.CpuLoad); Add(7, c, "Max CPU/Thread Usage", "%", s.CpuCoreMax); Add(6, c, "Core Clocks (avg)", "MHz", s.CpuClock * 1000); Add(6, c, "Core 0 Clock", "MHz", speeds.Length > 0 ? speeds[0] : s.CpuClock * 1000);
        for (int i = 0; i < (s.Cores?.Length ?? 0); i++) Add(7, c, $"CPU {i} Usage", "%", s.Cores![i]);
        for (int i = 0; i < speeds.Length; i++) Add(6, c, $"CPU {i} Speed", "MHz", speeds[i]);
        bool nv = gpu != ""; string g = "GPU [#0]: " + (gpu == "" ? "Graphics Card" : gpu.StartsWith("GeForce", System.StringComparison.Ordinal) ? "NVIDIA " + gpu : gpu); Add(1, g, "GPU Temperature", "°C", s.GpuTemp); Add(7, g, nv ? "GPU Core Load" : "GPU Utilization", "%", s.GpuLoad); Add(6, g, "GPU Clock", "MHz", s.GpuClock * 1000); Add(5, g, "GPU Power", "W", s.GpuPower); Add(5, g, "GPU Power Limit", "W", s.GpuPowerLimit); Add(1, g, "GPU Memory Junction Temperature", "°C", s.GpuMemTemp); Add(1, g, "GPU Hot Spot Temperature", "°C", s.GpuHotSpot); Add(2, g, "GPU Core Voltage", "V", NvMore.Volts); Add(3, g, "GPU Fan1", "RPM", s.GpuFan); Add(8, g, nv ? "GPU Memory Allocated" : "GPU D3D Memory Dedicated", "MB", s.VramUsed * 1024); Add(7, g, "GPU Memory Usage", "%", s.VramUsed / s.VramTotal * 100);
        extra?.Fill(to, c, g, card);
        const string m = "System: Memory"; Add(8, m, "Physical Memory Used", "MB", s.RamUsed * 1024); Add(8, m, "Physical Memory Available", "MB", (s.RamTotal - s.RamUsed) * 1024); Add(7, m, "Physical Memory Load", "%", s.RamUsed / s.RamTotal * 100); Add(8, m, "Virtual Memory Committed", "MB", (s.RoomTotal - s.Room) * 1024); Add(8, m, "Memory Speed", "MT/s", RamFacts.Last?.Speed); Add(8, m, "Virtual Memory Available", "MB", s.Room * 1024);
        foreach (var (d, t) in s.Drives.OrderBy(x => x.Key)) { string at = $"S.M.A.R.T.: Drive [{d}]"; Add(1, at, "Drive Temperature", "°C", t); if (DriveHealth.Last.TryGetValue(d, out var h)) { Add(7, at, "Drive Remaining Life", "%", h.LifeLeft); Add(7, at, "Drive Available Spare", "%", h.Spare); Add(8, at, "Total Host Writes", "GB", h.WrittenGB); Add(8, at, "Total Host Reads", "GB", h.ReadGB); Add(8, at, "Power On Hours", "h", h.Hours); Add(8, at, "Drive Errors", "", h.Errors); Add(1, at, "Drive Temperature 2", "°C", h.Second); Add(1, at, "Drive Temperature 3", "°C", h.Third); Add(8, at, "Drive Warning", "Yes/No", h.Warning ? 1 : 0); } } Add(7, "Drive: All Drives", "Total Activity", "%", s.DiskActive); Add(8, "Drive: All Drives", "Read and Write Rate", "MB/s", s.DiskRate);
        Add(8, "Network: This PC", "Current DL rate", "KB/s", s.NetDown * 1e6 / 8 / 1024); Add(8, "Network: This PC", "Current UP rate", "KB/s", s.NetUp * 1e6 / 8 / 1024);
        Add(8, "Windows Hardware Errors (WHEA)", "Total Errors", "", HardwareErrors.Last);
        const string f = "PresentMon"; Add(8, f, "Framerate Presented (avg)", "FPS", s.Fps); Add(8, f, "Framerate Presented (1% low)", "FPS", s.FpsLow); Add(8, f, "Framerate Presented (0.1% low)", "FPS", s.FpsLow01); Add(8, f, "Frame Time Presented (avg)", "ms", s.FrameMs); Add(8, f, "Frame Time Presented (99%)", "ms", s.FrameMsHigh); Add(8, f, "GPU Busy (avg)", "ms", s.GpuBusy); Add(8, f, "CPU Busy (avg)", "ms", s.CpuBusy);
        foreach (var (name, fps) in s.AllFps ?? new()) Add(8, f, name + " Framerate", "FPS", fps);
    }
}
