using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;

namespace DataHUD;

/// The panel's colors. Everything on screen shares these brushes, so choosing another theme recolors it all at once.
/// The strip and the tray icon don't follow the theme: they have to be readable on the taskbar, whatever its color.
public sealed class Theme
{
    public string Name { get; }
    public string Tip { get; }
    public bool Light { get; }
    /// Which part of the list it belongs in: 0 stands still, 1 moves, 2 is a birthstone.
    public int Group => Motion == null || Motion.Kind == "still" ? 0 : Motion.Kind == "gem" ? 2 : 1;
    readonly Motion? _motion;
    public Motion? Motion { get => _motion; private init { _motion = value; if (Light) _colors["Well"] = Mix(_colors["Card"], _colors["Raised"], 0.7); } } // a graph sits on a card here, not on the vivid sky
    readonly Dictionary<string, Color> _colors = new();
    public Color this[string slot] => _colors[slot];

    // Back, Card and Raised are the surfaces, Text and Dim the words. The rest is mixed from them unless a theme says otherwise.
    Theme(string name, string tip, bool light, string back, string card, string raised, string text, string dim, string accent, string button, string danger, string cpu, string gpu, string ram, string game, params (string slot, string hex)[] own)
    {
        Name = name; Tip = tip; Light = light; var c = _colors;
        (c["Back"], c["Card"], c["Raised"], c["Text"], c["Dim"], c["Accent"], c["Button"], c["Danger"]) = (Hex(back), Hex(card), Hex(raised), Hex(text), Hex(dim), Hex(accent), Hex(button), Hex(danger));
        (c["Cpu"], c["Gpu"], c["Ram"], c["Game"]) = (Hex(cpu), Hex(gpu), Hex(ram), Hex(game));
        c["Well"] = Mix(c["Back"], c["Card"], 0.15); c["Lit"] = Mix(c["Card"], c["Raised"], 0.45); c["Tip"] = light ? c["Card"] : Mix(c["Card"], c["Raised"], 0.7);
        c["Line"] = Mix(c["Raised"], c["Text"], light ? 0.06 : 0.01); c["Track"] = Mix(c["Raised"], c["Text"], 0.05); c["Edge"] = Mix(c["Raised"], c["Text"], light ? 0.45 : 0.28);
        c["Soft"] = Mix(c["Text"], c["Dim"], 0.2); c["Words"] = Mix(c["Text"], c["Dim"], 0.5); c["AccentSoft"] = Mix(c["Accent"], c["Text"], 0.3); c["Frame"] = Mix(c["Accent"], c["Back"], 0.35);
        foreach (var (level, brush) in light ? OnLight : OnDark) c[level.ToString()] = brush.Color;
        foreach (var (slot, hex) in own) c[slot] = Hex(hex);
    }

    /// The colors of good, warm and hot, for a dark and for a light background.
    public static readonly Dictionary<Level, SolidColorBrush> OnDark = Levels("#6CCB7F", "#62B5E5", "#F7C948", "#FF9447", "#FF6B6B"), OnLight = Levels("#1B7A36", "#0B66B0", "#8A6100", "#B84A00", "#C42222");
    static Dictionary<Level, SolidColorBrush> Levels(string good, string info, string warn, string high, string hot)
    {
        SolidColorBrush F(string hex) { var b = new SolidColorBrush(Hex(hex)); b.Freeze(); return b; }
        return new() { [Level.Good] = F(good), [Level.Info] = F(info), [Level.Warn] = F(warn), [Level.High] = F(high), [Level.Hot] = F(hot) };
    }

    public static readonly Theme[] All =
    {
        new("Graphite", "Soft dark gray, like a dark taskbar", false, "#22201F", "#2D2B2A", "#403D3B", "#F3F3F3", "#ADAAA8", "#62B5E5", "#2F6F94", "#8A3535", "#F0A35E", "#62B5E5", "#B79CF0", "#7BC98B",
            ("Well", "#242221"), ("Lit", "#363331"), ("Tip", "#3A3735"), ("Line", "#413E3C"), ("Track", "#484543"), ("Edge", "#706C69"), ("Soft", "#E5E3E2"), ("Words", "#CDCAC8"), ("AccentSoft", "#8CC8EC"), ("Frame", "#3F7FA5")),
        new("Blackout", "Pure black, for OLED screens", false, "#000000", "#101113", "#24262A", "#FFFFFF", "#A0A3A9", "#D9DCE2", "#454A52", "#8A2F2F", "#F0A35E", "#62B5E5", "#B79CF0", "#7BC98B"),
        new("Slate", "Cool mid-gray, easy on the eyes", false, "#38404B", "#262B33", "#475262", "#F3F6FA", "#BFC9D5", "#8FBCEB", "#4F6785", "#8A3F48", "#FFB070", "#6CCBF5", "#C9B0FF", "#8FE39A") { Motion = new("still", 0.80, Set("#333A45", "#404955"), Set("#0F88A4C8", "#0C6E88A8"), Set()) },
        new("Light", "Bright white with a hint of blue", true, "#EEF5FC", "#FFFFFF", "#E4EDF6", "#15191E", "#4A5561", "#0B62A8", "#BBDCF6", "#F3BFB8", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("still", 0.86, Set("#FAFCFF", "#DCEAF8"), Set("#99FFFFFF", "#33CFE6FF"), Set()) },
        new("Cherry", "Bright cherry red", false, "#7D1216", "#3B0A0D", "#8C2D31", "#FFF3F1", "#F0BDB8", "#FFB4A6", "#C4282C", "#7A3A12", "#FFB070", "#6CCBF5", "#C9B0FF", "#8FE39A") { Motion = new("still", 0.80, Set("#740F14", "#8A171A"), Set("#15FF6A5A", "#10FF9A7A"), Set()) },
        new("Coral", "Light, warm red", true, "#FB9F98", "#FFFBFA", "#FFE4E0", "#2B0A0A", "#552422", "#B0232B", "#FFB3AB", "#F4B183", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("still", 0.88, Set("#F98F88", "#FFB8AF"), Set("#55FFE3D6", "#30FF7A7A"), Set()) },
        new("Tangerine", "Fresh, juicy orange", true, "#FFA854", "#FFFBF6", "#FFE8D0", "#2C1503", "#532E10", "#A33F00", "#FFBE80", "#F9B0A0", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("still", 0.86, Set("#FF9A42", "#FFBC6E"), Set("#66FFE0A8", "#40FF8A3D"), Set()) },
        new("Lemon", "Sunny lemon yellow", true, "#FFE767", "#FFFEF6", "#FFF6CC", "#262003", "#4C4210", "#735600", "#FFE66B", "#F8BBA6", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("still", 0.86, Set("#FFE04A", "#FFF193"), Set("#80FFFBD6", "#40FFD02E"), Set()) },
        new("Sage", "Muted gray sage, like a painted wall", true, "#9CA48F", "#FBFBF8", "#E2E6DA", "#0B0F09", "#2B3128", "#4A5A3E", "#BCC5AE", "#E6BBAE", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("still", 0.90, Set("#9EA691", "#99A18B"), Set("#40F3EEDC", "#30B9C2A8"), Set()) },
        new("Mint", "Minty sage, fresh and calm", true, "#B1D7BE", "#FAFEFB", "#DDEFE3", "#0A1E14", "#27443A", "#1E6B4C", "#ACDCBF", "#F0BDB0", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("still", 0.88, Set("#A5CFB5", "#C2E2CC"), Set("#66F1FFF4", "#3088C8A8"), Set()) },
        new("Juniper", "Deep sage walls and warm wood", false, "#414A3D", "#1F281D", "#4B5747", "#F6F7F0", "#CBD2C2", "#BCCBAA", "#5E6E55", "#8A4336", "#E3AE7C", "#9CC6D2", "#C6B7DA", "#B4D09A") { Motion = new("still", 0.84, Set("#444D40", "#3C4639"), Set("#09D9C9A0", "#078E9C84"), Set()) },
        new("Moss", "Deep moss after rain", false, "#243104", "#1A2307", "#3B4C10", "#F6FAE0", "#C6D09C", "#C6D438", "#566907", "#85402E", "#E3AE7C", "#9CC6D2", "#C6B7DA", "#B4D09A") { Motion = new("still", 0.82, Set("#1C2804", "#2F3F05"), Set("#2E84910F", "#24566907"), Set()) },
        new("Teal", "Deep, clear teal", false, "#063444", "#062833", "#144E60", "#EDFDFC", "#A6D6D4", "#63E2D8", "#117B81", "#87383F", "#FFB070", "#6CCBF5", "#C9B0FF", "#8FE39A") { Motion = new("still", 0.80, Set("#042C3A", "#084052"), Set("#193FD8CC", "#123F9AD8"), Set()) },
        new("Cobalt", "Bold royal blue", false, "#0B318D", "#0A1F5C", "#2349A6", "#F3F7FF", "#BCCEFA", "#9CC2FF", "#2B63E8", "#8E3350", "#FFB070", "#6CCBF5", "#C9B0FF", "#8FE39A") { Motion = new("still", 0.80, Set("#082B82", "#103B9E"), Set("#1A4F8CFF", "#132FC4FF"), Set()) },
        new("Ocean", "Bright ocean blue", true, "#71BAFA", "#F9FCFF", "#DCEDFC", "#061A2C", "#1B3C5C", "#0A56A8", "#A3D3FB", "#F3BAB6", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("still", 0.87, Set("#5BACF7", "#93D0FF"), Set("#66D6F1FF", "#4056C8F0"), Set()) },
        new("Midnight", "Midnight blue with a violet glow", false, "#112051", "#121E44", "#25377A", "#F0F5FF", "#BAC7E7", "#7DB2FF", "#2F62C8", "#8A3548", "#FFB070", "#6CCBF5", "#C9B0FF", "#8FE39A") { Motion = new("still", 0.78, Set("#0A1436", "#1C327A"), Set("#3A3D6BFF", "#2E7A4FFF"), Set()) },
        new("Lavender", "Soft lavender purple", true, "#D6C3F8", "#FEFCFF", "#EEE5FC", "#1F1433", "#483A66", "#6B35B8", "#D3BEF8", "#F4BCC2", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("still", 0.86, Set("#CBB4F4", "#E6D9FF"), Set("#80FFF2FC", "#40B8C4FF"), Set()) },
        new("Neon", "Violet with hot pink and cyan", false, "#240B41", "#1E0F34", "#3C2160", "#FBF2FF", "#D3BEE7", "#FF6FD0", "#A82A86", "#93304A", "#FF9A5C", "#3FE0F0", "#C49CFF", "#6FE8A5") { Motion = new("still", 0.80, Set("#14082A", "#3C1064"), Set("#36FF3FC0", "#2B2FD8F0"), Set()) },
        new("Blossom", "Easter pink with butter yellow and lilac", true, "#F5CEEB", "#FFFDFE", "#FFE5EF", "#33121F", "#5E3A4C", "#BC2C70", "#FFB9D4", "#F9B9AE", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("still", 0.84, Set("#FFC9DE", "#FCDDF0", "#E6D6FF"), Set("#99FFF2B8", "#66FFFFFF"), Set()) },
        new("Oak", "Warm oak and honey", true, "#EED0A1", "#FFFCF5", "#F6E6CC", "#291B10", "#54402D", "#7A4A22", "#EBC48E", "#F2B9A6", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("still", 0.84, Set("#F6E2B9", "#E2B57C"), Set("#80FFF6DC", "#40FFD9A0"), Set()) },
        new("Bubbles", "Pink and purple soda bubbles", true, "#E8A0E0", "#FFFCFE", "#FFE1F0", "#2A1030", "#4E2A4A", "#B0207A", "#FFB3DA", "#FFB9B0", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("bubbles", 0.86, Set("#FFA3CF", "#CBA8FF"), Set("#B3FFFFFF", "#99FFE3F4"), Set()) },
        new("Lagoon", "Bright water with rising bubbles", true, "#6FD5EA", "#FAFFFF", "#D3F3F5", "#06232E", "#173B49", "#00647A", "#8BDDE4", "#F8BDB4", "#A85200", "#0F5F9E", "#6D45AE", "#1F7042") { Motion = new("bubbles", 0.86, Set("#8AF2DF", "#5CBFF7"), Set("#B3FFFFFF", "#99DFFFFA"), Set()) },
        new("Lava", "A bright lava lamp", true, "#FF9A7E", "#FFFCFA", "#FFE1D5", "#2E0B12", "#51202A", "#B3243E", "#FFB59C", "#FFB0B4", "#A84A00", "#2A5DA8", "#7B3DAD", "#2A6E38") { Motion = new("blobs", 0.86, Set("#FFA766", "#FF8DB8"), Set("#CCFFD84D", "#B3FF9E5C", "#B3FFB0D8"), Set()) },
        new("Confetti", "Sunny yellow with falling confetti", true, "#FFD152", "#FFFEFA", "#FFF0BF", "#2B1B05", "#4C3712", "#B0207A", "#FFD65C", "#FFBBA8", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("confetti", 0.88, Set("#FFE66B", "#FFBE55"), Set(), Set("#FF5C9E", "#3FA9FF", "#38C987", "#9B6BFF", "#FF7A45", "#FFFFFF")) },
        new("Aurora", "Northern lights over deep blue", false, "#0C1734", "#131E3C", "#263560", "#F0FAFF", "#BBCCE0", "#6FE3C0", "#1F6E68", "#85384E", "#FFB070", "#6CCBF5", "#C4ACFF", "#8FE39A") { Motion = new("ribbons", 0.74, Set("#0A1030", "#11284A"), Set("#381FAE8A", "#387A4FE0", "#2E249CC0"), Set("#FFFFFF", "#CFF5FF")) },
        new("Fireflies", "A forest at night, full of fireflies", false, "#0D241B", "#142D23", "#24483A", "#F3F8EA", "#B9CEB7", "#FFD86B", "#3B6B45", "#853A35", "#FFB070", "#7FCBE0", "#C9B3F2", "#A6E088") { Motion = new("fireflies", 0.77, Set("#0A1C16", "#17392C"), Set("#403E8A5C", "#402F6E66"), Set("#FFE98A", "#FFD24D", "#E8FF9A")) },
        new("Lanterns", "Glowing lanterns rising into a violet dusk", false, "#441D4C", "#2B1548", "#4A2670", "#FFF4FA", "#DAC2E2", "#FF9FC4", "#9A3A86", "#97304A", "#FFB070", "#6CCBF5", "#C9B0FF", "#8FE39A") { Motion = new("lanterns", 0.78, Set("#231046", "#562364", "#753154"), Set("#1DFF8A4D"), Set("#FFB45C", "#FF8F6B", "#FF7FA8")) },
        new("Galaxy", "Stars and drifting nebulas", false, "#150E33", "#1B1440", "#342866", "#F6F2FF", "#CBC3E4", "#A9A0FF", "#54409E", "#8A3357", "#FFB070", "#6CCBF5", "#D0A8FF", "#8FE3A6") { Motion = new("stars", 0.74, Set("#0C0A24", "#2A1450"), Set("#4CC03FA8", "#4C4A5CE8", "#422F9EC0"), Set("#FFFFFF", "#FFE9C9", "#CFE0FF")) },
        new("Garnet", "January birthstone", false, "#4A0818", "#34060F", "#7A2239", "#FFF0F1", "#EABCC1", "#FF8E98", "#A81E3C", "#8F3A1C", "#FFB070", "#6CCBF5", "#C9B0FF", "#8FE39A") { Motion = new("gem", 0.78, Set("#3D0612", "#8A1430", "#5E0A20"), Set("#17FFFFFF"), Set("#FFFFFF", "#FFD9DE", "#FF9FB0")) },
        new("Amethyst", "February birthstone", false, "#2F1159", "#241042", "#5C3594", "#F8F1FF", "#D1BDEC", "#C79BFF", "#7238B8", "#92304E", "#FFB070", "#6CCBF5", "#C9B0FF", "#8FE39A") { Motion = new("gem", 0.78, Set("#2A0F52", "#572B8A", "#371464"), Set("#15FFFFFF"), Set("#FFFFFF", "#EBD6FF", "#C9A0FF")) },
        new("Aquamarine", "March birthstone", true, "#79DAE3", "#FAFFFF", "#D8F3F4", "#06262B", "#1E474D", "#00666F", "#93DFE4", "#F4BDB6", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("gem", 0.84, Set("#6AD3DE", "#C4F5F2", "#8FE4EA"), Set("#66FFFFFF"), Set("#FFFFFF", "#FFFFFF", "#21B5C4")) },
        new("Diamond", "April birthstone", true, "#CAD9EA", "#FFFFFF", "#E6ECF3", "#161B22", "#465260", "#3B5F8A", "#C3D5EA", "#F1C0BC", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("gem", 0.84, Set("#C3D3E6", "#F4F9FF", "#D5E1F0"), Set("#66FFFFFF"), Set("#FFFFFF", "#6FB6F5", "#F08CC8", "#F2B632", "#8C8CF0")) },
        new("Emerald", "May birthstone", false, "#022B1C", "#042C1E", "#0F5A40", "#EDFFF6", "#A2D8BF", "#52E6A4", "#0C7F54", "#85363A", "#FFB070", "#6CCBF5", "#C9B0FF", "#8FE39A") { Motion = new("gem", 0.78, Set("#022216", "#075135", "#033826"), Set("#17FFFFFF"), Set("#FFFFFF", "#D2FFE9", "#8CF5C4")) },
        new("Pearl", "June birthstone", true, "#E8D7DF", "#FFFEFC", "#F1E9E6", "#241D22", "#564A52", "#8A4A6A", "#E8CFDA", "#F3BDB4", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("gem", 0.84, Set("#F0D9D8", "#FFF6EC", "#DCD3EA"), Set("#66FFFFFF"), Set("#FFFFFF", "#E59BC0", "#C4A2E8", "#F0B56A")) },
        new("Ruby", "July birthstone", false, "#510423", "#43041E", "#8E1C4C", "#FFF0F5", "#F2B6C9", "#FF92B4", "#C41A56", "#8F3A1C", "#FFB070", "#6CCBF5", "#C9B0FF", "#8FE39A") { Motion = new("gem", 0.78, Set("#44021D", "#8C0B3A", "#64062B"), Set("#19FFFFFF"), Set("#FFFFFF", "#FFD6E4", "#FF9CC0")) },
        new("Peridot", "August birthstone", true, "#B1DD4A", "#FDFFF4", "#EAF5C6", "#1C260A", "#41511C", "#4A6A00", "#C6E670", "#F4BFAC", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("gem", 0.84, Set("#A6D63C", "#E2F88F", "#C2E860"), Set("#66FFFFFF"), Set("#FFFFFF", "#FFFFFF", "#7FB010")) },
        new("Sapphire", "September birthstone", false, "#081B59", "#081A4C", "#24479E", "#EFF4FF", "#B6C7EF", "#86B0FF", "#2557CC", "#8A3350", "#FFB070", "#6CCBF5", "#C9B0FF", "#8FE39A") { Motion = new("gem", 0.78, Set("#06164F", "#183A96", "#0B2269"), Set("#18FFFFFF"), Set("#FFFFFF", "#D6E4FF", "#94BAFF")) },
        new("Opal", "October birthstone", true, "#B2E5E6", "#FFFEFF", "#F0EAF6", "#221C2C", "#4F4760", "#7A3FA0", "#DCCDF2", "#F6BFC0", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("gem", 0.84, Set("#A9DDF3", "#FBC6DF", "#D6C4FA", "#BFF0D2"), Set("#66FFFFFF"), Set("#FFFFFF", "#F07CB4", "#4CB8E8", "#54C890", "#A67CF0")) },
        new("Topaz", "November birthstone", true, "#FFBA40", "#FFFDF5", "#FFEFC8", "#2B1A04", "#54390F", "#8A4A00", "#FFD06A", "#F8B8A2", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("gem", 0.84, Set("#FFB02E", "#FFE28C", "#FFC95A"), Set("#66FFFFFF"), Set("#FFFFFF", "#FFFFFF", "#E88A00")) },
        new("Turquoise", "December birthstone", true, "#6FDCD1", "#F9FFFD", "#D2F2EC", "#04261F", "#173F3B", "#00665E", "#84DDD3", "#F4BDB2", "#A84E00", "#1B5FA8", "#7A35B8", "#1F7042") { Motion = new("gem", 0.84, Set("#5FD6CC", "#B4F2E6", "#86E4D9"), Set("#66FFFFFF"), Set("#FFFFFF", "#FFFFFF", "#0FA59A")) },
    };
    /// Not in the list: it shows up in Fun. Words still have to be readable on it, which is all it has going for it.
    public static readonly Theme Secret = new(Fun.Chaos, "You asked for this", false, "#3A0050", "#1A0A2E", "#4A2470", "#FFFFFF", "#EADDF8", "#FFE14D", "#B0207A", "#97304A", "#FFB070", "#6CCBF5", "#D0B0FF", "#8FE39A")
        { Motion = new("chaos", 0.84, Set("#580068", "#003276", "#760032", "#00463C", "#642200", "#383A00"), Set("#1CFF3FC0", "#1830E0FF", "#12FFE14D"), Set("#FF3FA4", "#FFE14D", "#30E0FF", "#6CFF5C", "#FF7A2F", "#B07CFF")) };
    static Color[] Set(params string[] hex) => hex.Select(Hex).ToArray();

    // ---- the theme in use ----

    static readonly Dictionary<string, SolidColorBrush> Live = All[0]._colors.ToDictionary(c => c.Key, c => new SolidColorBrush(c.Value));
    public static readonly Brush Back = Live["Back"], Card = Live["Card"], Raised = Live["Raised"], Text = Live["Text"], Dim = Live["Dim"], Accent = Live["Accent"], Button = Live["Button"], Danger = Live["Danger"],
        Cpu = Live["Cpu"], Gpu = Live["Gpu"], Ram = Live["Ram"], Game = Live["Game"], Well = Live["Well"], Lit = Live["Lit"], Line = Live["Line"], Track = Live["Track"], Edge = Live["Edge"], Words = Live["Words"],
        AccentSoft = Live["AccentSoft"], Frame = Live["Frame"];
    public static readonly Dictionary<Level, Brush> Status = Enum.GetValues<Level>().Where(l => Live.ContainsKey(l.ToString())).ToDictionary(l => l, l => (Brush)Live[l.ToString()]);
    public static Theme Now { get; private set; } = All[0];

    /// Until someone picks a theme, DataHUD goes with Windows: Graphite in dark mode, Light in light mode.
    public static string Standard(bool lightWindows) => lightWindows ? "Light" : All[0].Name;

    /// An unknown name, such as one from a newer version, gives the first theme.
    public static Theme Find(string? name) => All.FirstOrDefault(t => t.Name == name) ?? (name == Secret.Name ? Secret : All[0]);

    public static void Use(string? name)
    {
        Now = Find(name);
        foreach (var (slot, brush) in Live) brush.Color = slot == "Card" && Now.Motion is { } m ? Color.FromArgb((byte)(255 * m.Glass), Now[slot].R, Now[slot].G, Now[slot].B) : Now[slot];
        // Templates written as text look their colors up here by name. Windows freezes what is put in, so they get their own.
        if (System.Windows.Application.Current is { } app) foreach (var slot in Live.Keys) { var b = new SolidColorBrush(Now[slot]); b.Freeze(); app.Resources[slot] = b; }
        Changed.Fire();
    }
    public static readonly Signal Changed = new();

    static Color Hex(string hex) => (Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
    static Color Over(Color top, Color under, double solid) => Mix(under, Color.FromRgb(top.R, top.G, top.B), solid);

    /// Every color that can end up behind words outside a card, and through one. Two soft shapes can overlap, but not in a gem or between lanterns. The tiny sparks are left out.
    public System.Collections.Generic.IEnumerable<(Color back, Color card)> Behind()
    {
        if (Motion == null) { yield return (_colors["Back"], _colors["Card"]); yield break; }
        var all = Motion.Sky.ToList(); foreach (var sky in Motion.Sky) foreach (var a in Motion.Shapes) { var once = Over(a, sky, a.A / 255.0); all.Add(once); if (Motion.Kind is not ("gem" or "lanterns")) foreach (var b in Motion.Shapes) all.Add(Over(b, once, b.A / 255.0)); }
        foreach (var c in all) yield return (c, Over(_colors["Card"], c, Motion.Glass));
    }

    static Color Mix(Color a, Color b, double f) { byte M(byte x, byte y) => (byte)Math.Round(x + (y - x) * f); return Color.FromRgb(M(a.R, b.R), M(a.G, b.G), M(a.B, b.B)); }

    /// How well one color reads on another: 1 is invisible, 21 is black on white. Small text needs 4.5.
    public static double Contrast(Color a, Color b)
    {
        double L(Color c) { double P(byte v) { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); } return 0.2126 * P(c.R) + 0.7152 * P(c.G) + 0.0722 * P(c.B); }
        double p = L(a) + 0.05, q = L(b) + 0.05; return Math.Max(p, q) / Math.Min(p, q);
    }
}
