using System.Windows;
using System.Windows.Controls;

namespace Migu.App.Pages;

/// <summary>A page builds its content once; parts that change are <see cref="Ui.Region"/>s that re-render.</summary>
public abstract class PageBase : StackPanel
{
    readonly List<Action> _unsubscribe = new();

    /// <summary>Subscribes to an event for the lifetime of the page.</summary>
    protected void On(Action subscribe, Action unsubscribe) { subscribe(); _unsubscribe.Add(unsubscribe); }

    protected void Add(UIElement? e)
    {
        if (e == null) return;
        if (Children.Count > 0 && e is FrameworkElement fe && fe.Margin.Top <= 0) fe.Margin = new Thickness(fe.Margin.Left, fe.Margin.Top + 22, fe.Margin.Right, fe.Margin.Bottom);
        Children.Add(e);
    }

    /// <summary>Header content that stays above the scrolling page (title, tabs, filters).</summary>
    public StackPanel Pinned { get; } = new();

    protected void Pin(UIElement? e)
    {
        if (e == null) return;
        if (Pinned.Children.Count > 0 && e is FrameworkElement fe && fe.Margin.Top == 0) fe.Margin = new Thickness(fe.Margin.Left, 14, fe.Margin.Right, fe.Margin.Bottom);
        Pinned.Children.Add(e);
    }

    public abstract void Build();

    public virtual void Leave() { foreach (var u in _unsubscribe) u(); _unsubscribe.Clear(); }

    /// <summary>Runs an async UI action and reports failures as a toast.</summary>
    protected static async void Run(Func<Task> f, string? errorTitle = null)
    {
        try { await f(); }
        catch (Exception e) { Ui.Overlay.Error(e, errorTitle); }
    }
}
