using System;
using System.Collections.Generic;

namespace DataHUD;

/// The lowest, average and highest of every reading since Reset Readings. HWiNFO64 keeps its own since it was opened,
/// and nothing outside it can clear those, so after a reset DataHUD counts for itself.
public sealed class Since
{
    struct Kept { public string Sensor, Label, Unit; public double Low, High, Sum; public int Count; }
    Kept[] _kept = Array.Empty<Kept>();

    public bool On { get; private set; }
    public void Start() { On = true; _kept = Array.Empty<Kept>(); }

    /// Puts the values since the reset in place of HWiNFO64's. Before a reset it changes nothing.
    public void Apply(List<Raw> raw)
    {
        if (!On || raw.Count == 0) return;
        if (!Same(raw)) Match(raw);
        for (int i = 0; i < raw.Count; i++)
        {
            ref var k = ref _kept[i]; double v = raw[i].Now;
            if (k.Count == 0) k.Low = k.High = v; else { k.Low = Math.Min(k.Low, v); k.High = Math.Max(k.High, v); }
            k.Sum += v; k.Count++;
            raw[i] = raw[i] with { Min = k.Low, Max = k.High, Avg = k.Sum / k.Count };
        }
    }

    static bool Is(in Kept k, Raw r) => k.Label == r.Label && k.Sensor == r.Sensor && k.Unit == r.Unit;
    bool Same(List<Raw> raw)
    {
        if (raw.Count != _kept.Length) return false;
        for (int i = 0; i < raw.Count; i++) if (!Is(_kept[i], raw[i])) return false;
        return true;
    }

    /// A sensor came or went, so every reading finds its own values again. The same name can appear twice; those keep their order.
    void Match(List<Raw> raw)
    {
        var old = new Dictionary<(string, string, string), Queue<Kept>>();
        foreach (var k in _kept) { if (!old.TryGetValue((k.Sensor, k.Label, k.Unit), out var q)) old[(k.Sensor, k.Label, k.Unit)] = q = new(); q.Enqueue(k); }
        _kept = new Kept[raw.Count];
        for (int i = 0; i < raw.Count; i++)
        {
            var r = raw[i];
            _kept[i] = old.TryGetValue((r.Sensor, r.Label, r.Unit), out var q) && q.Count > 0 ? q.Dequeue() : new Kept { Sensor = r.Sensor, Label = r.Label, Unit = r.Unit };
        }
    }
}
