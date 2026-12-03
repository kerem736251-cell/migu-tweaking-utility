using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

/// <summary>Discord and both X accounts as buttons with the real brand logos.</summary>
public static class Social
{
    public static Border Button(string brand, string title, string sub, string url, bool large = false)
    {
        var discord = brand == "discord";
        var logo = new Border
        {
            Width = large ? 46 : 38, Height = large ? 46 : 38, CornerRadius = new CornerRadius(11),
            Background = discord ? new SolidColorBrush(Color.FromRgb(0x58, 0x65, 0xF2)) : Theme.Black,
            BorderBrush = discord ? Theme.Transparent : Theme.Line3, BorderThickness = new Thickness(1),
            Child = Icons.Brand(brand, discord ? (large ? 24 : 20) : (large ? 20 : 17), Theme.White),
        };
        var text = U.Col(1, U.Txt(title, 13.5, Theme.Text, FontWeights.SemiBold), U.Txt(sub, 12, Theme.Muted));
        text.Margin = new Thickness(12, 0, 0, 0);
        text.VerticalAlignment = VerticalAlignment.Center;
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(logo);
        Grid.SetColumn(text, 1); g.Children.Add(text);
        var ext = Icons.Get("external", 14);
        ext.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(ext, 2); g.Children.Add(ext);
        var b = new Border
        {
            CornerRadius = new CornerRadius(12), Padding = new Thickness(10), Background = Theme.Surface2, BorderBrush = Theme.Line2, BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand, Child = g, ToolTip = url,
        };
        TextElement.SetForeground(b, Theme.Muted);
        b.MouseEnter += (_, _) => { b.Background = Theme.Surface3; b.BorderBrush = Theme.Line3; TextElement.SetForeground(b, Theme.White); };
        b.MouseLeave += (_, _) => { b.Background = Theme.Surface2; b.BorderBrush = Theme.Line2; TextElement.SetForeground(b, Theme.Muted); };
        b.MouseLeftButtonUp += (_, _) => U.Open(url);
        return b;
    }

    public static UIElement[] All(bool large = false) => new UIElement[]
    {
        Button("discord", L.T("social.discord"), "discord.gg/ZPDD3afJK", AppConfig.DiscordInvite, large),
        Button("x", "@migufnr9", L.T("social.owner"), AppConfig.OwnerX, large),
        Button("x", "@quantixfnr", L.T("social.developer"), AppConfig.DeveloperX, large),
    };
}
