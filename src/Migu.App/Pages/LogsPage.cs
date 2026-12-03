using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

/// <summary>Activity log with search, level/type/time filters and export.</summary>
public sealed class LogsPage : PageBase
{
    static readonly LogLevel[] Levels = { LogLevel.Success, LogLevel.Info, LogLevel.Warning, LogLevel.Error };
    static readonly string[] Types = { "tweak_apply", "tweak_revert", "cleanup", "driver_download", "driver_install", "update", "auth", "bios", "gpu", "apps", "system", "error" };

    List<LogEntry> _logs = new();
    string _q = "", _type = "all", _range = "all";
    readonly HashSet<LogLevel> _levels = new(Levels);
    readonly HashSet<string> _open = new();
    Region? _list, _seg;

    public override void Build()
    {
        _logs = Log.ReadAll();
        var exp = new[] { "txt", "csv", "json" }.Select(f => (UIElement)new Btn(f.ToUpperInvariant(), "export", BtnKind.Ghost, () => Export(f))).ToList();
        exp.Add(new Btn(L.T("logs.clear"), "trash", BtnKind.Ghost, Clear));
        Add(U.PageHeader("logs", L.T("nav.logs"), L.T("logs.subtitle"), exp.ToArray()));

        _seg = new Region(LevelFilter);
        var type = new Dropdown<string>(new[] { ("all", L.T("logs.allTypes")) }.Concat(Types.Select(t => (t, L.T("logtype." + t)))), _type, v => { _type = v; _list!.Update(); }, 190);
        var range = new Dropdown<string>(new[] { ("all", L.T("logs.anyTime")), ("24h", L.T("logs.last24h")), ("7d", L.T("logs.last7d")), ("30d", L.T("logs.last30d")) }, _range, v => { _range = v; _list!.Update(); }, 160);
        Add(U.Row(10, new SearchBox(L.T("logs.search"), q => { _q = q; _list!.Update(); }, 280), _seg, type, range));

        _list = new Region(List);
        Add(U.Box(_list, pad: new Thickness(10)));

        Action<LogEntry> onLog = e => Dispatcher.BeginInvoke(() => { _logs.Insert(0, e); _list.Update(); _seg.Update(); });
        On(() => Log.Added += onLog, () => Log.Added -= onLog);
    }

    UIElement LevelFilter()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var l in Levels)
        {
            var on = _levels.Contains(l);
            var n = _logs.Count(e => e.Level == l);
            var b = new Border
            {
                CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 7), Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand,
                Background = on ? Theme.Surface3 : Theme.Transparent, BorderBrush = on ? Theme.Line3 : Theme.Line2, BorderThickness = new Thickness(1),
                Child = U.Row(6, new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = HomePage.LogBrush(l) }, U.Txt(L.T("level." + l.ToString().ToLowerInvariant()), 12.5, on ? Theme.Text : Theme.Muted, FontWeights.Medium), U.Txt(n.ToString(), 11, Theme.Dim)),
            };
            b.MouseLeftButtonUp += (_, _) => { if (!_levels.Remove(l)) _levels.Add(l); _seg!.Update(); _list!.Update(); };
            row.Children.Add(b);
        }
        return row;
    }

    List<LogEntry> Filtered()
    {
        var since = _range switch { "24h" => DateTime.Now.AddDays(-1), "7d" => DateTime.Now.AddDays(-7), "30d" => DateTime.Now.AddDays(-30), _ => DateTime.MinValue };
        return _logs.Where(e => _levels.Contains(e.Level) && (_type == "all" || e.Type == _type) && e.Time >= since
            && (_q.Length == 0 || $"{State.LogText(e)} {e.Message} {e.Details}".Contains(_q, StringComparison.OrdinalIgnoreCase))).ToList();
    }

    UIElement List()
    {
        var f = Filtered();
        if (f.Count == 0) return U.Empty("logs", _logs.Count > 0 ? L.T("common.noResults") : L.T("logs.empty"));
        var col = new StackPanel();
        foreach (var e in f.Take(1000))
        {
            var g = new Grid { Background = Theme.Transparent, Cursor = e.Details != null ? Cursors.Hand : Cursors.Arrow };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(Icons.Get(HomePage.LogIcon(e.Level), 15, HomePage.LogBrush(e.Level)));
            var time = U.Mono(L.DateTimeSec(e.Time), 11.5); Grid.SetColumn(time, 1); g.Children.Add(time);
            var chip = U.Chip(L.Has("logtype." + e.Type) ? L.T("logtype." + e.Type) : e.Type); chip.HorizontalAlignment = HorizontalAlignment.Left; Grid.SetColumn(chip, 2); g.Children.Add(chip);
            var msg = U.Txt(State.LogText(e), 13, Theme.Text); Grid.SetColumn(msg, 3); g.Children.Add(msg);
            if (e.Details != null) { var ch = Icons.Get(_open.Contains(e.Id) ? "chevronDown" : "chevronRight", 14, Theme.Muted); Grid.SetColumn(ch, 4); g.Children.Add(ch); }
            foreach (FrameworkElement c in g.Children) c.VerticalAlignment = VerticalAlignment.Center;
            var row = new Border { Padding = new Thickness(10, 8, 10, 8), CornerRadius = new CornerRadius(8), Child = g };
            row.MouseEnter += (_, _) => row.Background = Theme.Hover;
            row.MouseLeave += (_, _) => row.Background = Theme.Transparent;
            row.MouseLeftButtonUp += (_, _) => { if (e.Details == null) return; if (!_open.Remove(e.Id)) _open.Add(e.Id); _list!.Update(); };
            col.Children.Add(row);
            if (_open.Contains(e.Id) && e.Details != null)
            {
                var det = new TextBox
                {
                    Text = e.Details, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Background = Theme.Bg2, Foreground = Theme.Text2, BorderBrush = Theme.Line, BorderThickness = new Thickness(1),
                    FontFamily = Theme.Mono, FontSize = 11.5, Padding = new Thickness(10), Margin = new Thickness(38, 0, 10, 8), MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                };
                col.Children.Add(det);
            }
        }
        return col;
    }

    void Export(string format)
    {
        var dlg = new SaveFileDialog { FileName = $"migu-logs-{DateTime.Now:yyyy-MM-dd}.{format}", Filter = $"{format.ToUpperInvariant()}|*.{format}" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            Log.Export(dlg.FileName, format, Filtered());
            Overlay.Toast(ToastKind.Success, L.T("logs.exported"), dlg.FileName);
        }
        catch (Exception e) { Overlay.Error(e); }
    }

    async void Clear()
    {
        if (!await Overlay.Confirm(L.T("logs.clearTitle"), L.T("logs.clearBody"), L.T("logs.clear"), danger: true)) return;
        Log.Clear();
        _logs.Clear();
        _list!.Update(); _seg!.Update();
    }
}
