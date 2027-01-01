using System;
using System.Linq;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Shapes;
using Button = System.Windows.Controls.Button;

namespace DataHUD;

/// Celsius or Fahrenheit, one choice for the whole app. Everything is measured, compared and saved in Celsius;
/// only what is shown or typed goes through here.
public static class Degrees
{
    public static bool F { get; private set; }
    public static readonly Signal Changed = new();
    public static void Use(bool fahrenheit) { if (F == fahrenheit) return; F = fahrenheit; Changed.Fire(); }

    /// Raised when the user picks one, in any of the places that offer it.
    public static event Action<bool>? Picked;
    public static void Pick(bool fahrenheit) => Picked?.Invoke(fahrenheit);

    public static string Unit => F ? "°F" : "°C";
    public static double Show(double c) => F ? c * 1.8 + 32 : c;
    public static double Read(double shown) => F ? (shown - 32) / 1.8 : shown;
    public static string Say(double c) => $"{Show(c):0} {Unit}";

    /// A number and its unit, changed only if it is a temperature.
    public static (string n, string u) Write(double v, string format, string unit) => unit is "°C" or "°" ? (Show(v).ToString(format), unit == "°" ? unit : Unit) : (v.ToString(format), unit);

    /// A reading as HWiNFO64 shares it, which can be in either unit. A distance to a limit has no zero point to move.
    public static (double v, string unit) Of(double v, string unit, string? label)
    {
        bool gap = label?.Contains("Distance to", StringComparison.OrdinalIgnoreCase) == true;
        if (unit == "°C" && F) return (gap ? v * 1.8 : Show(v), "°F");
        if (unit == "°F" && !F && !gap) return ((v - 32) / 1.8, "°C"); // it isn't clear how HWiNFO64 converts a distance, so that stays
        return (v, unit);
    }

    /// A heat level as it stands in its box.
    public static string Level(double c) => Show(c).ToString(F ? "0" : "0.#");
    /// What was typed, in Celsius. A box that still says the automatic or the present level means exactly that, without the rounding of what is shown.
    public static double? Typed(string text, double automatic, double present) =>
        text.Trim() == Level(automatic) ? automatic : text.Trim() == Level(present) ? present : double.TryParse(text, out var v) ? Math.Round(Read(v), 2) : null;

    /// Changes the temperatures inside a sentence written in Celsius, such as a tooltip or a saved event.
    public static string Words(string s) => !F ? s : Regex.Replace(s, @"(?:(\d+) to )?(\d+) °C( above)?", m =>
    {
        string To(string n) => (m.Groups[3].Success ? double.Parse(n) * 1.8 : Show(double.Parse(n))).ToString("0");
        return (m.Groups[1].Success ? To(m.Groups[1].Value) + " to " : "") + To(m.Groups[2].Value) + " °F" + m.Groups[3].Value;
    });
}

/// Lets every tooltip follow the choice at the moment it opens.
public sealed class DegreeWords : IValueConverter
{
    public static readonly DegreeWords It = new();
    public object? Convert(object? v, Type t, object? p, CultureInfo c) => v is string s ? Asides.Room(Degrees.Words(s)) : v;
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

/// In a hover text, what follows a tab stands at the right edge in gray. Lines after them must be short enough not to wrap.
public sealed class Asides : IValueConverter
{
    public static readonly Asides It = new();
    /// The text without them, with room left at the end of those lines.
    public static string Room(string s) => !s.Contains('\t') ? s : string.Join("\n", s.Split('\n').Select(l => l.Split('\t') is { Length: 2 } a ? a[0] + new string('\u00A0', a[1].Length * 2 + 1) : l));
    /// Counted from the first line that has one to the end, with an empty line for the others, because the two texts are lined up at the bottom.
    public static string Of(string s) => string.Join("\n", s.Split('\n').SkipWhile(l => !l.Contains('\t')).Select(l => l.Contains('\t') ? l.Split('\t')[1] : ""));
    public object? Convert(object? v, Type t, object? p, CultureInfo c) => v is string s ? Of(s) : "";
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

/// Two radio buttons, Celsius and Fahrenheit. The same choice stands in every place people look for it.
public sealed class DegreePick : StackPanel
{
    public DegreePick()
    {
        Orientation = System.Windows.Controls.Orientation.Horizontal; VerticalAlignment = VerticalAlignment.Center;
        foreach (bool f in new[] { false, true })
        {
            var dot = new Ellipse { Width = 6, Height = 6, Fill = Theme.Accent }; var ring = new Ellipse { Width = 13, Height = 13, StrokeThickness = 1.3 };
            var words = new TextBlock { Text = f ? "°F" : "°C", FontSize = 12, Margin = new Thickness(5, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center };
            var b = new Button { Background = System.Windows.Media.Brushes.Transparent, Padding = new Thickness(5, 3, 5, 3), Template = Panel.Pill(), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = (f ? "Fahrenheit" : "Celsius") + ", everywhere in DataHUD.",
                Content = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { new Grid { VerticalAlignment = VerticalAlignment.Center, Children = { ring, dot } }, words } } };
            System.Windows.Automation.AutomationProperties.SetName(b, f ? "Fahrenheit" : "Celsius");
            void Paint() { bool on = Degrees.F == f; dot.Visibility = on ? Visibility.Visible : Visibility.Hidden; ring.Stroke = on ? Theme.Accent : Panel.Dim; words.Foreground = on ? Panel.Text : Panel.Dim; System.Windows.Automation.AutomationProperties.SetItemStatus(b, on ? "Selected" : ""); }
            b.Click += (_, _) => Degrees.Pick(f); Degrees.Changed.On(this, Paint); Paint(); Children.Add(b);
        }
    }
}
