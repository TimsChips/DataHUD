using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;

namespace DataHUD;

/// Manage Games on the Sessions tab: every game DataHUD knows, whether it is saved, and a way to delete what was saved.
public sealed partial class Panel
{
    bool _managing; string? _deleting, _failed; // the game whose Delete was clicked; "" is all of them

    public void ManageGames(SessionLog log, bool on)
    {
        if (on) { Customize(false); ChooseView(View.Look); Select(4); }
        _managing = on; _heavy = false; _deleting = _failed = null; _sessionsShown = null; ShowSessions(log); if (on) _sessionsView.ScrollToTop();
    }

    UIElement GameList(SessionLog log)
    {
        var games = log.Games(); var p = new StackPanel(); void Again() { _sessionsShown = null; ShowSessions(log); }
        var done = SmallButton("Done"); done.Background = Theme.Button; done.HorizontalAlignment = System.Windows.HorizontalAlignment.Right; done.Click += (_, _) => ManageGames(log, false);
        p.Children.Add(new Grid { Children = { T("Manage Games", 15, Text, true), done }, Margin = new Thickness(0, 0, 0, 6) });

        Button Tick(string words, string sub, bool on, string tip, Action click)
        {
            var box = new TextBlock { Text = on ? "\uE73A" : "\uE739", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15, Foreground = on ? Theme.Accent : Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 10, 0) };
            var name = T(words, 13, on ? Text : Dim); name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis;
            var line = new DockPanel { Children = { box, new StackPanel { Children = { name, T(sub, 11, Dim) } } } };
            var b = new Button { Content = line, Background = System.Windows.Media.Brushes.Transparent, Template = Pill(), Padding = new Thickness(6, 4, 6, 5), Margin = new Thickness(-6, 0, 0, 0), HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = tip };
            System.Windows.Automation.AutomationProperties.SetName(b, $"{words}, {(on ? "saved" : "not saved")}"); b.Click += (_, _) => click(); return b;
        }
        p.Children.Add(Tick("Save Game History", log.Keep ? "New games are added by themselves" : "Off, so no games are saved", log.Keep, "Off saves no games at all. What is already saved stays.", () => log.AskKeep(!log.Keep)));
        p.Children.Add(new Border { Height = 1, Background = Line, Margin = new Thickness(0, 5, 0, 5) });
        if (games.Count == 0) p.Children.Add(T("Your games show up here once you have played them for a minute.", 12.5, Dim));

        void Delete(DockPanel row, string which, int count, string ask)
        {
            Button Small(string s) { var b = SmallButton(s); b.FontSize = 11.5; b.Padding = new Thickness(10, 3, 10, 4); b.VerticalAlignment = VerticalAlignment.Center; return b; }
            var right = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(right, Dock.Right); row.Children.Insert(0, right);
            if (_deleting != which)
            {
                var del = Small(which == "" ? "Delete All" : "Delete"); del.ToolTip = ask; System.Windows.Automation.AutomationProperties.SetName(del, which == "" ? "Delete all saved games" : "Delete what was saved of " + which);
                del.Click += (_, _) => { _deleting = which; _failed = null; Again(); }; right.Children.Add(del); return;
            }
            var yes = Small(count == 1 ? "Delete It" : $"Delete All {count}"); yes.Background = Theme.Danger; var no = Small("Cancel"); no.Click += (_, _) => { _deleting = null; Again(); };
            yes.Click += (_, _) => { bool ok = which == "" ? log.Clear() : log.Delete(which); _deleting = null; _failed = ok ? null : which; Again(); }; right.Children.Add(yes); right.Children.Add(no);
        }
        const string Bin = "The old file goes to the Recycle Bin.";
        foreach (var (app, times, minutes) in games)
        {
            bool on = !log.IsNever(app); string sub = _failed == app ? "The file is in use. Try again in a moment." : times == 0 ? "Nothing saved" : $"Saved {(times == 1 ? "once" : times + " times")}, {Plays.Long(minutes)}";
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) }; if (times > 0) Delete(row, app, times, $"Deletes what was saved of {app}. Other games stay. " + Bin);
            var tick = Tick(app, sub, on, on ? $"{app} is saved each time you play. Click to stop saving it." : $"{app} is never saved. Click to save it again.", () => log.SetNever(app, on)); tick.IsEnabled = log.Keep; tick.Opacity = log.Keep ? 1 : 0.5; row.Children.Add(tick);
            p.Children.Add(row);
        }
        if (log.Past.Count > 0)
        {
            var row = new DockPanel { Margin = new Thickness(0, 9, 0, 0) }; Delete(row, "", log.Past.Count, "Deletes everything that was saved. " + Bin);
            row.Children.Add(T(_failed == "" ? "The file is in use. Try again in a moment." : _deleting != null ? Bin : "Unchecked games are never saved. What is already saved stays until you delete it.", 11.5, Dim)); p.Children.Add(row);
        }
        return new Border { Background = CardBack, CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 11, 14, 12), Margin = new Thickness(0, 0, 0, 8), Child = p };
    }
}
