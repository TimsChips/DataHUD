using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace DataHUD;

/// An app-wide event that doesn't keep its listeners in memory. A plain static event would hold on to every window that was ever opened.
/// Used from the window thread only.
public sealed class Signal
{
    readonly List<WeakReference<object>> _who = new(); readonly ConditionalWeakTable<object, List<Action>> _what = new();

    /// what runs for as long as someone else still uses owner.
    public void On(object owner, Action what)
    {
        if (_what.TryGetValue(owner, out var list)) { list.Add(what); return; }
        _what.Add(owner, new() { what }); _who.RemoveAll(w => !w.TryGetTarget(out _)); _who.Add(new(owner));
    }

    public void Fire()
    {
        foreach (var w in _who.ToArray()) if (w.TryGetTarget(out var owner) && _what.TryGetValue(owner, out var list)) foreach (var a in list.ToArray()) a();
    }
}
