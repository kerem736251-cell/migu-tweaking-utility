using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Migu.Core;

namespace Migu.App.Ui;

public enum ToastKind { Success, Error, Info, Warning }

/// <summary>Confirmation dialogs, modal panels and toasts, drawn inside the main window.</summary>
public static class Overlay
{
    static Grid? _modal;
    static StackPanel? _toasts;
    static Window? _window;

    public static void Init(Window w, Grid modalLayer, StackPanel toastPanel) { _window = w; _modal = modalLayer; _toasts = toastPanel; }

    // ------------------------------------------------------------------ modal

    static TaskCompletionSource<bool>? _current;

    /// <summary>Shows a modal panel; returns when it closes. <paramref name="build"/> receives a close callback.</summary>
    public static Task<bool> Modal(Func<Action<bool>, UIElement> build, double width = 480)
    {
        if (_modal == null) return Task.FromResult(false);
        _current?.TrySetResult(false);
        var tcs = new TaskCompletionSource<bool>();
        _current = tcs;
        var modal = _modal;
        void Close(bool v)
        {
            modal.Visibility = Visibility.Collapsed;
            modal.Children.Clear();
            tcs.TrySetResult(v);
        }
        var panel = new Border
        {
            Width = width, MaxHeight = 640, Background = Theme.Surface2, BorderBrush = Theme.Line3, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16),
            Padding = new Thickness(24, 22, 24, 20), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 40, ShadowDepth = 10, Opacity = 0.6, Color = Colors.Black },
            Child = build(Close),
        };
        panel.MouseLeftButtonDown += (_, e) => e.Handled = true;
        var backdrop = new Border { Background = new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0)) };
        backdrop.MouseLeftButtonDown += (_, _) => Close(false);
        _modal.Children.Clear();
        _modal.Children.Add(backdrop);
        _modal.Children.Add(panel);
        _modal.Visibility = Visibility.Visible;
        U.FadeIn(panel, 12);
        _modal.Focusable = true;
        _modal.Focus();
        _modal.KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(false); };
        return tcs.Task;
    }

    public static Task<bool> Confirm(string title, UIElement? body, string? confirm = null, bool danger = false, string? requireCheck = null) =>
        Modal(close =>
        {
            var ok = new Btn(confirm ?? L.T("common.confirm"), null, danger ? BtnKind.Danger : BtnKind.Primary, () => close(true));
            var cancel = new Btn(L.T("common.cancel"), null, BtnKind.Ghost, () => close(false));
            Check? ack = null;
            if (requireCheck != null)
            {
                ok.IsEnabled = false;
                ack = new Check(false, requireCheck, v => ok.IsEnabled = v) { Margin = new Thickness(0, 16, 0, 0) };
            }
            var head = U.Row(12, U.IconTile(danger ? "warning" : "info", 36, 18, danger ? Theme.Warn : Theme.Text), U.Txt(title, 16, Theme.Text, FontWeights.SemiBold, wrap: true));
            ((TextBlock)head.Children[1]).MaxWidth = 380;
            var actions = U.Row(8, cancel, ok);
            actions.HorizontalAlignment = HorizontalAlignment.Right;
            actions.Margin = new Thickness(0, 20, 0, 0);
            var col = new StackPanel { Children = { head } };
            if (body != null)
            {
                var sv = new ScrollViewer { Content = body, MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 16, 0, 0) };
                col.Children.Add(sv);
            }
            if (ack != null) col.Children.Add(ack);
            col.Children.Add(actions);
            return col;
        });

    public static Task<bool> Confirm(string title, string body, string? confirm = null, bool danger = false, string? requireCheck = null) =>
        Confirm(title, U.Txt(body, 13, Theme.Text2, wrap: true), confirm, danger, requireCheck);

    /// <summary>Bullet list for confirmation bodies.</summary>
    public static StackPanel Bullets(IEnumerable<string> items, string? intro = null)
    {
        var col = new StackPanel();
        if (intro != null) col.Children.Add(new TextBlock { Text = intro, Foreground = Theme.Text2, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        foreach (var i in items)
        {
            var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), Background = Theme.Muted, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(2, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left });
            var t = new TextBlock { Text = i, Foreground = Theme.Text, FontSize = 13, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(t, 1); g.Children.Add(t);
            col.Children.Add(g);
        }
        return col;
    }

    // ------------------------------------------------------------------ toasts

    public static void Toast(ToastKind kind, string title, string? body = null)
    {
        var s = SettingsStore.Current;
        if (_window != null && !_window.IsActive && s.NativeNotifications) Native(title, body);
        if (_toasts == null || (!s.InAppNotifications && kind != ToastKind.Error)) return;
        var icon = kind switch { ToastKind.Success => "checkCircle", ToastKind.Error => "error", ToastKind.Warning => "warning", _ => "info" };
        var fg = kind switch { ToastKind.Error => Theme.Err, ToastKind.Warning => Theme.Warn, _ => Theme.White };
        Border? card = null;
        var close = new Btn(null, "close", BtnKind.Ghost) { Padding = new Thickness(4), VerticalAlignment = VerticalAlignment.Top };
        var text = U.Col(2, U.Txt(title, 13, Theme.Text, FontWeights.SemiBold, wrap: true), body != null ? U.Txt(body.Length > 600 ? body[..600] + "..." : body, 12, Theme.Muted, wrap: true) : null);
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var ic = Icons.Get(icon, 18, fg);
        ic.VerticalAlignment = VerticalAlignment.Top;
        ic.Margin = new Thickness(0, 0, 12, 0);
        g.Children.Add(ic);
        Grid.SetColumn(text, 1); g.Children.Add(text);
        Grid.SetColumn(close, 2); g.Children.Add(close);
        card = new Border
        {
            Width = 360, Margin = new Thickness(0, 10, 0, 0), Background = Theme.Surface2, BorderBrush = Theme.Line3, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 12, 8, 12), Child = g,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 6, Opacity = 0.55, Color = Colors.Black },
        };
        var toasts = _toasts;
        void Remove() { if (toasts.Children.Contains(card)) toasts.Children.Remove(card); }
        close.Click += Remove;
        while (_toasts.Children.Count >= 4) _toasts.Children.RemoveAt(0);
        _toasts.Children.Add(card);
        U.FadeIn(card, 14);
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(kind == ToastKind.Error ? 9000 : 5000) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (!Theme.Animations) { Remove(); return; }
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
            a.Completed += (_, _) => Remove();
            card.BeginAnimation(UIElement.OpacityProperty, a);
        };
        timer.Start();
    }

    /// <summary>Windows notification (shown when the app is not in the foreground).</summary>
    static void Native(string title, string? body)
    {
        try
        {
            var b = new Microsoft.Toolkit.Uwp.Notifications.ToastContentBuilder().AddText(title);
            if (!string.IsNullOrEmpty(body)) b.AddText(body.Length > 200 ? body[..200] : body);
            b.Show();
        }
        catch { /* notifications unavailable */ }
    }

    public static void Error(Exception e, string? title = null)
    {
        var warn = e is MiguException { Code: "ELEVATION_CANCELLED" };
        Toast(warn ? ToastKind.Warning : ToastKind.Error, title ?? L.T("toast.operationFailed"), State.ErrorText(e));
    }
}
