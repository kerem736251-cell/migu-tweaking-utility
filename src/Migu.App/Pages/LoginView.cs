using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

/// <summary>Discord sign-in. Access requires membership on the Migu server; non-members get a Join Discord button.</summary>
public sealed class LoginView : Grid
{
    readonly MainWindow _w;
    readonly Region _region;
    bool _busy;
    string? _err;

    public LoginView(MainWindow w)
    {
        _w = w;
        Background = new RadialGradientBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF), Color.FromArgb(0, 0xFF, 0xFF, 0xFF)) { RadiusX = 0.55, RadiusY = 0.6 };
        _region = new Region(Card) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Children.Add(_region);
        U.FadeIn(_region, 16);
    }

    UIElement Card()
    {
        var a = State.Auth;
        var col = new StackPanel { Width = 420 };
        var logo = Icons.Logo(72);
        logo.HorizontalAlignment = HorizontalAlignment.Center;
        col.Children.Add(logo);
        col.Children.Add(new TextBlock { Text = "Migu Tweaking Utility", FontSize = 26, FontWeight = FontWeights.SemiBold, FontFamily = Theme.Display, Foreground = Theme.Text, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 18, 0, 6) });
        col.Children.Add(new TextBlock { Text = L.T("login.subtitle"), FontSize = 13.5, Foreground = Theme.Muted, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 26) });

        if (a.Status == AuthStatus.NotMember)
        {
            col.Children.Add(U.Callout("lock", L.T("login.notMemberTitle", ("name", a.User?.Display ?? "")), L.T("login.notMemberBody"), warn: true));
            var join = new Btn(L.T("login.joinDiscord"), "discord", BtnKind.Discord, () => U.Open(AppConfig.DiscordInvite), big: true) { Margin = new Thickness(0, 16, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
            col.Children.Add(join);
            var recheck = new Btn(L.T("login.recheck"), "refresh", BtnKind.Secondary) { Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch, Busy = _busy };
            recheck.Click += Recheck;
            col.Children.Add(recheck);
            var other = new Btn(L.T("login.otherAccount"), null, BtnKind.Ghost) { Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
            other.Click += async () => { _w.SetAuth(await Auth.SignOut()); };
            col.Children.Add(other);
        }
        else
        {
            var signIn = new Btn(_busy ? L.T("login.waiting") : L.T("login.signIn"), "discord", BtnKind.Discord, null, big: true) { HorizontalAlignment = HorizontalAlignment.Stretch, Busy = _busy };
            signIn.Click += SignIn;
            col.Children.Add(signIn);
            if (_busy)
            {
                var cancel = new Btn(L.T("common.cancel"), null, BtnKind.Ghost, Auth.Cancel) { Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
                col.Children.Add(cancel);
            }
            var err = _err ?? (a.Status == AuthStatus.Error ? L.T("login.verifyFailed") + " " + (a.ErrorCode != null && L.Has("error." + a.ErrorCode) ? L.T("error." + a.ErrorCode) : a.Message) : null);
            if (err != null) col.Children.Add(new TextBlock { Text = err, Foreground = Theme.Err, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 12, 0, 0) });
            var points = U.Col(10,
                U.Row(10, Icons.Get("shield", 15, Theme.Text2), U.Txt(L.T("login.point1"), 12.5, Theme.Text2, wrap: true)),
                U.Row(10, Icons.Get("verified", 15, Theme.Text2), U.Txt(L.T("login.point2"), 12.5, Theme.Text2, wrap: true)),
                U.Row(10, Icons.Get("lock", 15, Theme.Text2), U.Txt(L.T("login.point3"), 12.5, Theme.Text2, wrap: true)));
            foreach (StackPanel r in points.Children) ((TextBlock)r.Children[1]).MaxWidth = 360;
            points.Margin = new Thickness(6, 24, 0, 0);
            col.Children.Add(points);
        }

        var lang = new Segmented(new[] { ("en", "English"), ("de", "Deutsch") }, id => L.Lang == id, id => { SettingsStore.Save(s => s.Language = id); _region.Update(); })
        { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 28, 0, 0) };
        col.Children.Add(lang);
        return U.Box(col, Theme.Surface, Theme.Line2, 22, new Thickness(36, 34, 36, 28));
    }

    async void SignIn()
    {
        _busy = true; _err = null; _region.Update();
        try { var a = await Auth.SignIn(); _busy = false; _w.SetAuth(a); if (a.Status != AuthStatus.SignedIn) _region.Update(); }
        catch (MiguException e) when (e.Code == "CANCELLED") { _busy = false; _region.Update(); }
        catch (Exception e) { _busy = false; _err = State.ErrorText(e); _region.Update(); }
    }

    async void Recheck()
    {
        _busy = true; _err = null; _region.Update();
        try { var a = await Auth.Refresh(); _busy = false; _w.SetAuth(a); if (a.Status != AuthStatus.SignedIn) _region.Update(); }
        catch (Exception e) { _busy = false; _err = State.ErrorText(e); _region.Update(); }
    }
}
