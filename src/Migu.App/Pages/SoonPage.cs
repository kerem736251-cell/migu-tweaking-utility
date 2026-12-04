using System.Windows;
using System.Windows.Controls;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

/// <summary>Features that are announced but not released yet (MiguLag beta, AI tuning).</summary>
public sealed class SoonPage : PageBase
{
    readonly string _id;
    readonly Tier? _tier;

    public SoonPage(string id, Tier? tier) { _id = id; _tier = tier; }

    public override void Build()
    {
        Pin(U.PageHeader(_id, L.T("nav." + _id), L.T(_id + ".subtitle")));
        var points = U.Col(10, L.T(_id + ".points").Split('|').Select(p => (UIElement?)U.Row(10, Icons.Get("check", 13, Theme.Text2), U.Txt(p, Theme.FsBody, Theme.Text2))).ToArray());
        var status = U.Row(8, new Border
        {
            BorderBrush = Theme.Line2, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 2),
            Child = U.Txt(L.T(_id + ".status"), Theme.FsLabel, Theme.Text, FontWeights.Medium),
        }, _tier is { } t ? (State.Can(t) ? U.TierBadge(t, true) : U.LockBadge(t)) : null);
        var body = U.Col(16, status, U.Txt(L.T(_id + ".title"), 20, Theme.Text, FontWeights.SemiBold, font: Theme.Display),
            U.Txt(L.T(_id + ".body"), Theme.FsBody, Theme.Muted, wrap: true), points);
        ((FrameworkElement)body.Children[2]).MaxWidth = 620;
        ((FrameworkElement)body.Children[2]).HorizontalAlignment = HorizontalAlignment.Left;
        Add(U.Box(body, Theme.Surface, Theme.Line, 10, new Thickness(28, 24, 28, 28)));
    }
}
