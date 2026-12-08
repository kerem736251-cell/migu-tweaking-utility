using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MiguShell;

internal static class Program
{
    private static Settings _settings = new();
    private static Taskbar? _taskbar;
    private static StartMenuForm? _menu;
    private static SettingsForm? _settingsForm;
    private static NotifyIcon? _tray;

    public static Rectangle? StartButtonBounds => _taskbar?.StartButton;

    [STAThread]
    private static int Main(string[] args)
    {
        // Elevated helper mode: apply HKLM tweaks and exit.
        if (args.Length > 0 && args[0] == "--tweak") return Tweaks.RunTweakArgs(args);

        using var mutex = new Mutex(true, "MiguShell.Singleton", out bool first);
        using var showSettings = new EventWaitHandle(false, EventResetMode.AutoReset, "MiguShell.ShowSettings");
        if (!first)
        {
            showSettings.Set(); // second start: open the settings of the running instance
            return 0;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException += (_, e) => Log.Write("UI exception: " + e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("Fatal: " + e.ExceptionObject);

        _settings = Settings.Load();
        _taskbar = new Taskbar();
        _menu = new StartMenuForm(_settings) { OpenSettings = ShowSettings };
        _ = _menu.Handle; // create the window now so hooks can marshal to it

        using var hooks = new InputHooks
        {
            WinKeyEnabled = () => _settings.ReplaceStartMenu && _settings.WinKeyOpensMenu,
            ClickEnabled = () => _settings.ReplaceStartMenu && _settings.StartButtonOpensMenu,
            StartButtonBounds = () => _taskbar.StartButton,
        };
        hooks.StartRequested += () => _menu.BeginInvoke(_menu.Toggle);
        hooks.Install();

        AppCatalog.RefreshAsync(() => _menu.BeginInvoke(PinDefaultsOnce), force: true);

        // Taskbar look has to be re-applied: Explorer resets it whenever the taskbar redraws.
        using var lookTimer = new System.Windows.Forms.Timer { Interval = 150 };
        lookTimer.Tick += (_, _) => { if (_settings.TaskbarLook != TaskbarLook.WindowsDefault) Taskbar.ApplyLook(_settings.TaskbarLook, _settings.TaskbarColor, _settings.TaskbarAlpha); };
        lookTimer.Start();

        // Second instance asked us to show the settings.
        var waiter = new Thread(() => { while (showSettings.WaitOne()) _menu.BeginInvoke(ShowSettings); }) { IsBackground = true };
        waiter.Start();

        _tray = CreateTray();
        SetAutostart(_settings.RunAtLogon);

        if (!_settings.FirstRunDone || args.Contains("--settings")) ShowSettings();

        Application.Run();

        _tray.Visible = false;
        Taskbar.ResetLook();
        _taskbar.Dispose();
        return 0;
    }

    private static NotifyIcon CreateTray()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Startmenü öffnen", null, (_, _) => _menu!.ShowMenu());
        menu.Items.Add("Einstellungen", null, (_, _) => ShowSettings());
        var toggle = new ToolStripMenuItem("Migu-Startmenü aktiv") { Checked = _settings.ReplaceStartMenu, CheckOnClick = true };
        toggle.CheckedChanged += (_, _) => { _settings.ReplaceStartMenu = toggle.Checked; _settings.Save(); };
        menu.Items.Add(toggle);
        menu.Items.Add("Explorer neu starten", null, (_, _) => Tweaks.RestartExplorer());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Beenden", null, (_, _) => Application.Exit());
        menu.Opening += (_, _) => toggle.Checked = _settings.ReplaceStartMenu;

        Icon icon;
        try { icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? SystemIcons.Application; } catch { icon = SystemIcons.Application; }
        var tray = new NotifyIcon { Icon = icon, Text = "Migu Shell", Visible = true, ContextMenuStrip = menu };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) _menu!.ShowMenu(); };
        return tray;
    }

    private static void ShowSettings()
    {
        if (_settingsForm is { IsDisposed: false }) { _settingsForm.Activate(); return; }
        _settingsForm = new SettingsForm(_settings, () => { });
        _settingsForm.FormClosed += (_, _) =>
        {
            if (!_settings.FirstRunDone) { _settings.FirstRunDone = true; _settings.Save(); }
        };
        _settingsForm.Show();
        _settingsForm.Activate();
    }

    /// <summary>On the first run, pin a sensible default set so the menu is not empty.</summary>
    private static void PinDefaultsOnce()
    {
        if (_settings.Pinned.Count > 0 || _settings.FirstRunDone) return;
        string[][] wanted =
        {
            new[] { "Datei-Explorer", "File Explorer" },
            new[] { "Einstellungen", "Settings" },
            new[] { "Microsoft Edge" },
            new[] { "Terminal", "Windows Terminal" },
            new[] { "Rechner", "Calculator" },
            new[] { "Editor", "Notepad" },
        };
        foreach (var names in wanted)
        {
            var e = AppCatalog.All.FirstOrDefault(a => names.Any(n => string.Equals(a.Name, n, StringComparison.CurrentCultureIgnoreCase)));
            if (e != null) _settings.Pinned.Add(e.Key);
        }
        _settings.Save();
    }

    public static void SetAutostart(bool on)
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (run == null) return;
            if (on) run.SetValue("MiguShell", $"\"{Environment.ProcessPath}\"");
            else run.DeleteValue("MiguShell", false);
        }
        catch (Exception ex) { Log.Write("Autostart failed: " + ex.Message); }
    }
}
