using System.Windows;
using System.Windows.Media;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

public sealed class CommunityPage : PageBase
{
    public override void Build()
    {
        Add(U.PageHeader("community", L.T("nav.community"), L.T("community.subtitle")));

        var logo = new System.Windows.Controls.Border { Width = 76, Height = 76, CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(Color.FromRgb(0x58, 0x65, 0xF2)), Child = Icons.Brand("discord", 42, Theme.White) };
        var text = U.Col(6, U.Txt(L.T("community.primary").ToUpperInvariant(), 11, Theme.Muted, FontWeights.SemiBold), U.Txt(L.T("community.discordTitle"), 22, Theme.Text, FontWeights.SemiBold, font: Theme.Display),
            U.Txt(L.T("community.discordBody"), 13, Theme.Text2, wrap: true));
        text.Margin = new Thickness(20, 0, 20, 0);
        var join = new Btn(L.T("community.join"), "discord", BtnKind.Discord, () => U.Open(AppConfig.DiscordInvite), big: true);
        var g = new System.Windows.Controls.Grid();
        g.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(logo);
        System.Windows.Controls.Grid.SetColumn(text, 1); g.Children.Add(text);
        System.Windows.Controls.Grid.SetColumn(join, 2); g.Children.Add(join);
        var hero = U.Box(g, pad: new Thickness(24));
        hero.Background = new LinearGradientBrush(Color.FromArgb(0x30, 0x58, 0x65, 0xF2), Color.FromRgb(0x0E, 0x0E, 0x0E), 0);
        Add(hero);

        Add(U.Cols(3, Social.All(large: true)));

        var sections = new[] { ("announcement", "community.announcements", "megaphone"), ("dev", "community.devUpdates", "code"), ("feature", "community.features", "rocket") };
        var cards = sections.Select(s =>
        {
            var items = (Api.Content?.Announcements ?? new()).Where(a => a.Kind == s.Item1 || (s.Item1 == "announcement" && a.Kind == "update")).Take(5).ToList();
            UIElement body = items.Count == 0 ? U.Empty(s.Item3, L.T("community.nothing"))
                : U.Col(16, items.Select(a => HomePage.NewsItem(null, L.Date(a.Date), L.Loc(a.Title), L.Loc(a.Body))).ToArray());
            return (UIElement)U.Card(L.T(s.Item2), s.Item3, body);
        });
        Add(U.Cols(3, cards, 16));

        Add(U.Card(L.T("community.support"), "support", U.Split(U.Muted(L.T("community.supportBody"), 13), new Btn(L.T("community.openTicket"), "support", BtnKind.Secondary, () => U.Open(AppConfig.DiscordInvite)))));
    }
}
