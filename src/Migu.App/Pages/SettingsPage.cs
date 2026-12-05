using System.Windows;
using System.Windows.Controls;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

public sealed class SettingsPage : PageBase
{
    readonly MainWindow _w;
    Region? _update;

    public SettingsPage(MainWindow w) { _w = w; }

    static AppSettings S => SettingsStore.Current;

    static Grid Row(string title, string? desc, UIElement ctrl)
    {
        var g = U.Split(U.Col(2, U.Txt(title, 13, Theme.Text, FontWeights.SemiBold), desc != null ? U.Muted(desc, 12) : null), ctrl);
        g.Margin = new Thickness(0, 8, 0, 8);
        return g;
    }

    static Toggle T(bool on, Action<AppSettings, bool> set)
    {
        Toggle? t = null;
        t = new Toggle(on, v => { SettingsStore.Save(s => set(s, v)); t!.On = v; });
        return t;
    }

    public override void Build()
    {
        Add(U.PageHeader("settings", L.T("nav.settings"), L.T("settings.subtitle")));
        var session = State.Session!;

        var general = U.Card(L.T("settings.general"), "globe", U.Col(0,
            Row(L.T("settings.language"), L.T("settings.languageDesc"), new Segmented(new[] { ("de", "Deutsch"), ("en", "English") }, id => S.Language == id, id => SettingsStore.Save(s => s.Language = id))),
            Row(L.T("settings.animations"), L.T("settings.animationsDesc"), T(S.Animations, (s, v) => s.Animations = v)),
            Row(L.T("settings.confirm"), L.T("settings.confirmDesc"), T(S.ConfirmActions, (s, v) => s.ConfirmActions = v)),
            Row(L.T("settings.restorePoint"), L.T("settings.restorePointDesc"), T(S.CreateRestorePoint, (s, v) => s.CreateRestorePoint = v))));

        var refresh = new Btn(L.T("settings.refreshRoles"), "refresh", BtnKind.Ghost);
        refresh.Click += async () =>
        {
            refresh.Busy = true;
            var a = await Auth.Refresh();
            refresh.Busy = false;
            if (a.Status == AuthStatus.Error) { Overlay.Toast(ToastKind.Error, L.T("toast.operationFailed"), a.Message); return; }
            Overlay.Toast(ToastKind.Success, L.T("settings.rolesRefreshed"));
            _w.SetAuth(a);
        };
        var signOut = new Btn(L.T("settings.signOut"), "power", BtnKind.Ghost);
        signOut.Click += async () =>
        {
            if (await Overlay.Confirm(L.T("settings.signOutTitle"), L.T("settings.signOutBody"), L.T("settings.signOut"))) _w.SetAuth(await Auth.SignOut());
        };
        var badge = U.Row(8, U.TierBadge(session.Tier), U.Chip(L.T("auth.verifiedDiscord"), "verified", Theme.Text));
        var account = U.Card(L.T("settings.account"), "user", U.Col(0,
            U.Row(14, MainWindow.Avatar(session.User, 52), U.Col(4, U.Txt(session.User.Display, 15, Theme.Text, FontWeights.SemiBold), U.Muted($"@{session.User.Username} · ID {session.User.Id}", 12, false), badge)),
            U.Divider(),
            Row(L.T("settings.membership"), L.T("settings.membershipDesc", ("time", session.VerifiedAt.ToString("T", L.Culture))), refresh),
            Row(L.T("settings.signOut"), null, signOut)));

        var notif = U.Card(L.T("settings.notifications"), "bell", U.Col(0,
            Row(L.T("settings.inApp"), L.T("settings.inAppDesc"), T(S.InAppNotifications, (s, v) => s.InAppNotifications = v)),
            Row(L.T("settings.native"), L.T("settings.nativeDesc"), T(S.NativeNotifications, (s, v) => s.NativeNotifications = v))));

        Toggle? minimized = null;
        var launch = T(S.LaunchAtLogin, (s, v) => { s.LaunchAtLogin = v; if (minimized != null) minimized.IsEnabled = v; });
        minimized = T(S.StartMinimized, (s, v) => s.StartMinimized = v);
        minimized.IsEnabled = S.LaunchAtLogin;
        var startup = U.Card(L.T("settings.startup"), "power", U.Col(0,
            Row(L.T("settings.launchAtLogin"), L.T("settings.launchAtLoginDesc"), launch),
            Row(L.T("settings.startMinimized"), L.T("settings.startMinimizedDesc"), minimized)));

        _update = new Region(UpdateBox);
        Action<UpdateState> onUpd = _ => Dispatcher.BeginInvoke(_update.Update);
        On(() => Updater.Changed += onUpd, () => Updater.Changed -= onUpd);
        var history = U.Col(14, (Api.Content?.Changelog ?? new()).Select(c => HomePage.NewsItem("v" + c.Version, L.Date(c.Date), null, L.Loc(c.Notes))).ToArray());
        var updates = U.Card(L.T("settings.updates"), "rocket", U.Col(0,
            Row(L.T("settings.autoCheck"), L.T("settings.autoCheckDesc"), T(S.AutoCheckUpdates, (s, v) => s.AutoCheckUpdates = v)),
            Row(L.T("settings.autoDownload"), L.T("settings.autoDownloadDesc"), T(S.AutoDownloadUpdates, (s, v) => s.AutoDownloadUpdates = v)),
            _update, U.Divider(), U.Txt(L.T("settings.versionHistory"), 12.5, Theme.Muted, FontWeights.SemiBold), new Border { Height = 10 }, history));

        var sys = State.System;
        var system = U.Card(L.T("settings.system"), "monitor", sys == null ? new Spinner(18) : U.Kv(
            U.KvText(L.T("hw.windows"), $"{sys.OsCaption} {sys.OsDisplayVersion}"), U.KvText("Build", $"{sys.Build}.{sys.Ubr} · {sys.Arch}"),
            U.KvText(L.T("hw.cpu"), sys.CpuName), U.KvText(L.T("hw.gpu"), string.Join(", ", sys.Gpus.Select(g => g.Name))), U.KvText(L.T("hw.ram"), L.Bytes(sys.RamBytes)),
            U.KvText(L.T("bios.board"), $"{sys.BoardManufacturer} {sys.BoardProduct}"), U.KvText(L.T("settings.adminMode"), sys.IsAdmin ? L.T("common.yes") : L.T("settings.adminOnDemand"))));

        var retention = new Dropdown<int>(new[] { 30, 90, 365, 0 }.Select(d => (d, d > 0 ? L.T("settings.days", ("n", d)) : L.T("settings.forever"))), S.KeepLogsDays,
            v => { SettingsStore.Save(s => s.KeepLogsDays = v); Log.Prune(v); }, 150);
        var privacy = U.Card(L.T("settings.privacy"), "shield", U.Col(0,
            Row(L.T("settings.rememberSession"), L.T("settings.rememberSessionDesc"), T(S.RememberSession, (s, v) => s.RememberSession = v)),
            Row(L.T("settings.logRetention"), L.T("settings.logRetentionDesc"), retention),
            U.Muted(L.T("settings.privacyNote"), 12)));

        var support = U.Card(L.T("settings.support"), "support", U.Col(12,
            Social.Button("discord", L.T("settings.supportDiscord"), "discord.gg/ZPDD3afJK", AppConfig.DiscordInvite),
            new Btn(L.T("settings.openData"), "folder", BtnKind.Ghost, () => U.Open(Paths.Root)) { HorizontalAlignment = HorizontalAlignment.Left },
            U.Muted($"Migu Tweaking Utility v{AppConfig.Version} · © 2026 Migu Tweaks", 12)));

        UIElement? dev = null;
        if (State.Can(State.Catalog?.Features.DevTools ?? Tier.Developer))
        {
            var rp = new Btn(L.T("settings.createRestorePoint"), "shield");
            rp.Click += async () =>
            {
                rp.Busy = true;
                try { var (ok, msg) = await Tweaks.CreateRestorePoint(); Overlay.Toast(ok ? ToastKind.Success : ToastKind.Warning, ok ? L.T("log.restorePoint") : L.T("log.restorePointFailed"), msg); }
                catch (Exception e) { Overlay.Error(e); }
                finally { rp.Busy = false; }
            };
            dev = U.Card(L.T("settings.devTools"), "code", U.Col(12, U.Muted(L.T("settings.devToolsDesc"), 12),
                U.Kv(U.KvText("Backend", AppConfig.BackendUrl, mono: true), U.KvText(L.T("settings.libraryVersion", ("v", "")).Trim(), State.Catalog?.Version ?? "-"), U.KvText("Data", Paths.Root, mono: true)),
                U.Row(8, rp, new Btn(L.T("settings.openLogsFolder"), "folder", BtnKind.Ghost, () => U.Open(Paths.Logs)))));
        }

        var reset = new Btn(L.T("settings.reset"), "undo", BtnKind.Danger);
        reset.Click += async () =>
        {
            if (!await Overlay.Confirm(L.T("settings.resetTitle"), L.T("settings.resetBody"), L.T("settings.reset"), danger: true)) return;
            SettingsStore.Reset();
            Overlay.Toast(ToastKind.Success, L.T("settings.resetDone"));
            _w.Go("settings");
        };
        var resetCard = U.Card(L.T("settings.resetTitle"), "undo", Row(L.T("settings.reset"), L.T("settings.resetDesc"), reset));

        var layout = new Layout(2)
            .Put(general, 0, 0).Put(account, 0, 1)
            .Put(notif, 1, 0).Put(startup, 1, 1)
            .Put(updates, 2, 0, 2)
            .Put(system, 3, 0).Put(privacy, 3, 1)
            .Put(support, 4, 0).Put(dev ?? resetCard, 4, 1);
        if (dev != null) layout.Put(resetCard, 5, 0);
        Add(layout);
    }

    UIElement UpdateBox()
    {
        var u = Updater.State;
        var statusKey = u.Status switch
        {
            UpdateStatus.Checking => "checking", UpdateStatus.NotAvailable => "not_available", UpdateStatus.Available => "available",
            UpdateStatus.Downloading => "downloading", UpdateStatus.Downloaded => "downloaded", UpdateStatus.Error => "error", _ => "idle",
        };
        var info = U.Col(4, U.Txt($"{L.T("settings.updateStatus")}: {L.T("update." + statusKey, ("v", AppConfig.Display(u.Version)), ("p", u.Percent))}", 13, Theme.Text, FontWeights.SemiBold),
            U.Muted($"{L.T("settings.currentVersion", ("v", AppConfig.Display(AppConfig.FullVersion)))} · {L.T("settings.libraryVersion", ("v", State.Catalog?.Version ?? "-"))}", 12, false),
            u.Status == UpdateStatus.Downloading ? new Progress(u.Percent / 100.0) { Width = 280, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) } : null,
            u.Status == UpdateStatus.Error && u.Message != null ? U.Txt(u.Message, 12, Theme.Err, wrap: true) : null);
        var check = new Btn(L.T("settings.checkNow"), "refresh", BtnKind.Ghost) { Busy = u.Status == UpdateStatus.Checking };
        check.Click += async () =>
        {
            await Updater.Check();
            // The library (tweaks, presets, BIOS mappings, drivers) updates from the server without reinstalling.
            try { await Api.FetchCatalog(); await Api.FetchContent(); await State.RefreshStatuses(); } catch (Exception e) { Overlay.Error(e); }
        };
        var actions = new List<UIElement>();
        if (u.Status == UpdateStatus.Available && !S.AutoDownloadUpdates)
            actions.Add(new Btn(L.T("settings.download"), "download", BtnKind.Primary, async () => await Updater.Download()));
        if (u.Status == UpdateStatus.Downloaded)
            actions.Add(new Btn(L.T("settings.installRestart"), "restart", BtnKind.Primary, () =>
            {
                try { Updater.Install(); Application.Current.Shutdown(); } catch (Exception e) { Overlay.Error(e); }
            }));
        actions.Add(check);
        var box = U.Box(U.Split(info, actions.ToArray()), Theme.Bg2, Theme.Line, 12, new Thickness(16));
        box.Margin = new Thickness(0, 10, 0, 0);
        return box;
    }
}
