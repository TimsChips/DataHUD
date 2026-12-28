using System;
namespace DataHud.Reader;

/// The two kinds of read the driver's signed modules allow. A test hands in made-up values instead of a processor.
public interface IRegisters { ulong Msr(uint at); uint Smn(uint at); }

public enum Maker { Other, Amd, Intel }

/// Which processor this is and how its temperature and power are stored. Unknown processors give nothing, never a guess.
public sealed class Chip
{
    public Maker Maker { get; } public int Family { get; } public int Model { get; } public string Name { get; } public bool PackageSensor { get; }
    public Chip(Maker maker, int family, int model, string name, bool packageSensor = true) { Maker = maker; Family = family; Model = model; Name = name ?? ""; PackageSensor = packageSensor; }

    /// The module this processor needs, or null when it isn't supported. Intel moves from family 6 to 18 with Nova Lake; Linux reads all of them the same way, except the Pentium 4 (15).
    public string? Module => Maker == Maker.Amd && Family is >= 0x17 and <= 0x1A ? "AMDFamily17" : Maker == Maker.Intel && (Family == 6 || Family >= 18) && PackageSensor ? "IntelMSR" : null;

    /// Older Ryzens report a higher number on purpose, for their fans. The same list as Linux (k10temp).
    double Extra => Maker != Maker.Amd || Family != 0x17 ? 0 : Has("1600X", "1700X", "1800X") ? 20 : Has("2700X") ? 10 : Has("Threadripper 19", "Threadripper 29") ? 27 : 0;
    bool Has(params string[] parts) { foreach (var p in parts) if (Name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true; return false; }

    public double? Temperature(IRegisters r)
    {
        double t;
        if (Module == "AMDFamily17")
        {
            uint v = r.Smn(0x59800); if (v is 0 or uint.MaxValue) return null;
            t = (v >> 21) * .125; if ((v & 0x80000) != 0 || (v & 0x30000) == 0x30000) t -= 49; t -= Extra;
        }
        else if (Module == "IntelMSR")
        {
            uint limit = (uint)r.Msr(0x1A2) >> 16 & 0xFF, v = (uint)r.Msr(0x1B1); if (limit is < 60 or > 125 || v == 0) return null;
            t = limit - (v >> 16 & 0xFF);
        }
        else return null;
        return t is > 0 and < 125 ? t : null;
    }

    /// The sensor inside each group of cores. It follows every short burst, so it jumps more than the main one. The same places as Linux (k10temp); other models give nothing.
    public double? Cores(IRegisters r, int group)
    {
        uint at = Module != "AMDFamily17" ? 0 : (Family, Model) switch
        {
            (0x17, 0x01 or 0x08 or 0x11 or 0x18 or 0x31 or 0x47 or 0x60 or 0x68 or 0x71) or (0x19, 0x00 or 0x01 or 0x08 or 0x21 or >= 0x50 and <= 0x5F) => 0x59954u,
            (0x17, >= 0xA0 and <= 0xAF) or (0x19, >= 0x10 and <= 0x1F or >= 0x40 and <= 0x4F) => 0x59B00u,
            (0x19, >= 0x60 and <= 0x7F) or (0x1A, >= 0x40 and <= 0x4F) => 0x59B08u, _ => 0u
        };
        if (at == 0 || group is < 0 or > 1) return null; if (r.Smn(at + 8) is var third && third != uint.MaxValue && (third & 0x800) != 0) return null; // a Threadripper has more than two, and two of eight would mislead
        uint v = r.Smn(at + (uint)group * 4); if (v == uint.MaxValue || (v & 0x800) == 0) return null; double t = (v & 0x7FF) * .125 - 49; return t is > 0 and < 125 ? t : null;
    }

    public bool Hot(IRegisters r) => Module == "IntelMSR" && ((uint)r.Msr(0x1B1) & 1) != 0;

    /// Joules per step of the energy counter.
    public double? Step(IRegisters r) { if (Module == null) return null; uint u = (uint)r.Msr(Maker == Maker.Amd ? 0xC0010299 : 0x606u) >> 8 & 31; return u is 0 or 31 ? null : Math.Pow(.5, u); }
    public uint Energy(IRegisters r) => (uint)r.Msr(Maker == Maker.Amd ? 0xC001029B : 0x611u);
}

/// Watts from the processor's energy counter. The counter starts over about every ten minutes at 100 W, and a sleeping PC leaves a hole.
public sealed class PowerMeter
{
    uint _last; double _at; bool _has;
    public double? Next(uint counter, double seconds, double step)
    {
        double gap = seconds - _at; uint used = unchecked(counter - _last); bool had = _has; _last = counter; _at = seconds; _has = true;
        if (!had || gap is <= .05 or > 10) return null; double w = used * step / gap; return w is > 0 and < 1500 ? w : null;
    }
    public void Forget() => _has = false;
}
