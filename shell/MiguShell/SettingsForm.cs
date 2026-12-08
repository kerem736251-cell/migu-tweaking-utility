using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MiguShell;

/// <summary>The Migu Shell control panel: Start menu options, live taskbar look, and the Windows UI tweaks.</summary>
internal sealed class SettingsForm : Form
{
    private readonly Settings _s;
    private readonly Action _changed;
    private readonly Label _status = new() { AutoSize = true, ForeColor = Color.DimGray, Padding = new Padding(0, 6, 0, 0) };
    private readonly Button _restartExplorer = new() { Text = "Explorer neu starten", AutoSize = true, Visible = false };

    public SettingsForm(Settings settings, Action changed)
    {
        _s = settings;
        _changed = changed;
        Text = "Migu Shell – Einstellungen";
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        Size = new Size(720, 640);
        MinimumSize = new Size(560, 480);
        StartPosition = FormStartPosition.CenterScreen;
        try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch { }

        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(14, 6) };
        tabs.TabPages.Add(StartPage());
        tabs.TabPages.Add(TaskbarPage());
        tabs.TabPages.Add(TweakPage("explorer", "Explorer"));
        tabs.TabPages.Add(TweakPage("look", "Darstellung"));
        tabs.TabPages.Add(TweakPage("start", "Windows-Start"));
        tabs.TabPages.Add(ProfilesPage());

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(10, 6, 10, 10), FlowDirection = FlowDirection.LeftToRight };
        _restartExplorer.Click += (_, _) => { Tweaks.RestartExplorer(); _restartExplorer.Visible = false; Status("Explorer wurde neu gestartet."); };
        bottom.Controls.Add(_restartExplorer);
        bottom.Controls.Add(_status);

        Controls.Add(tabs);
        Controls.Add(bottom);
    }

    private void Status(string text) => _status.Text = text;

    private static FlowLayoutPanel Column() => new()
    {
        Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(14, 12, 14, 12),
    };

    private static Label Heading(string text) => new() { Text = text, AutoSize = true, Font = new Font("Segoe UI Semibold", 11f), Margin = new Padding(0, 10, 0, 4) };
    private static Label Hint(string text) => new() { Text = text, AutoSize = true, MaximumSize = new Size(620, 0), ForeColor = Color.DimGray, Margin = new Padding(20, 0, 0, 6) };

    private CheckBox Check(string text, bool value, Action<bool> set)
    {
        var c = new CheckBox { Text = text, Checked = value, AutoSize = true, Margin = new Padding(0, 4, 0, 2) };
        c.CheckedChanged += (_, _) => { set(c.Checked); _s.Save(); _changed(); };
        return c;
    }

    private ComboBox Combo<T>(T value, (T val, string text)[] options, Action<T> set)
    {
        var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, Margin = new Padding(0, 2, 0, 6) };
        foreach (var o in options) c.Items.Add(o.text);
        c.SelectedIndex = Math.Max(0, Array.FindIndex(options, o => Equals(o.val, value)));
        c.SelectedIndexChanged += (_, _) => { set(options[c.SelectedIndex].val); _s.Save(); _changed(); };
        return c;
    }

    // ------------------------------------------------------------------ Start menu
    private TabPage StartPage()
    {
        var page = new TabPage("Startmenü");
        var col = Column();
        col.Controls.Add(Heading("Migu-Startmenü"));
        col.Controls.Add(Check("Windows-Startmenü durch das Migu-Startmenü ersetzen", _s.ReplaceStartMenu, v => _s.ReplaceStartMenu = v));
        col.Controls.Add(Hint("Shift+Win öffnet jederzeit weiter das Original-Startmenü von Windows."));
        col.Controls.Add(Check("Win-Taste und Strg+Esc öffnen das Migu-Startmenü", _s.WinKeyOpensMenu, v => _s.WinKeyOpensMenu = v));
        col.Controls.Add(Check("Klick auf den Start-Knopf öffnet das Migu-Startmenü", _s.StartButtonOpensMenu, v => _s.StartButtonOpensMenu = v));
        col.Controls.Add(Check("Häufig verwendete Programme anzeigen", _s.ShowFrequentApps, v => _s.ShowFrequentApps = v));

        col.Controls.Add(Heading("Aussehen"));
        col.Controls.Add(new Label { Text = "Farbschema", AutoSize = true });
        col.Controls.Add(Combo(_s.Theme, new[] { (MenuTheme.System, "Wie Windows"), (MenuTheme.Light, "Hell"), (MenuTheme.Dark, "Dunkel") }, v => _s.Theme = v));
        col.Controls.Add(new Label { Text = "Ecken", AutoSize = true });
        col.Controls.Add(Combo(_s.Corners, new[] { (Corners.Round, "Abgerundet (Windows 11)"), (Corners.Square, "Eckig (klassisch)") }, v => _s.Corners = v));
        col.Controls.Add(Check("Akzentfarbe für rechte Spalte und Ein/Aus-Knopf", _s.UseAccentColor, v => _s.UseAccentColor = v));

        col.Controls.Add(new Label { Text = "Deckkraft des Menüs", AutoSize = true, Margin = new Padding(0, 8, 0, 0) });
        var op = new TrackBar { Minimum = 60, Maximum = 100, TickFrequency = 10, Value = Math.Clamp(_s.MenuOpacityPercent, 60, 100), Width = 260 };
        op.ValueChanged += (_, _) => { _s.MenuOpacityPercent = op.Value; _s.Save(); _changed(); };
        col.Controls.Add(op);

        col.Controls.Add(Heading("Allgemein"));
        col.Controls.Add(Check("Migu Shell mit Windows starten", _s.RunAtLogon, v => { _s.RunAtLogon = v; Program.SetAutostart(v); }));
        page.Controls.Add(col);
        return page;
    }

    // ------------------------------------------------------------------ Taskbar
    private TabPage TaskbarPage()
    {
        var page = TweakPage("taskbar", "Taskleiste");
        var col = (FlowLayoutPanel)page.Controls[0];
        col.Controls.Add(Heading("Taskleisten-Hintergrund (experimentell)"));
        col.Controls.Add(Hint("Wird live gesetzt, ohne Registry. Unter Windows 11 kann die neue Taskleiste Teile davon überdecken; „Wie Windows“ schaltet es sofort ab."));
        col.Controls.Add(Combo(_s.TaskbarLook, new[]
        {
            (TaskbarLook.WindowsDefault, "Wie Windows"), (TaskbarLook.Opaque, "Deckend (eigene Farbe)"),
            (TaskbarLook.Transparent, "Durchsichtig"), (TaskbarLook.Blur, "Weichgezeichnet"), (TaskbarLook.Acrylic, "Acryl"),
        }, v => { _s.TaskbarLook = v; if (v == TaskbarLook.WindowsDefault) Taskbar.ResetLook(); }));

        var pick = new Button { Text = "Farbe wählen …", AutoSize = true };
        pick.Click += (_, _) =>
        {
            using var dlg = new ColorDialog { Color = Color.FromArgb(_s.TaskbarColor), FullOpen = true };
            if (dlg.ShowDialog(this) == DialogResult.OK) { _s.TaskbarColor = dlg.Color.ToArgb() & 0xFFFFFF; _s.Save(); _changed(); }
        };
        col.Controls.Add(pick);
        col.Controls.Add(new Label { Text = "Deckkraft (Weichzeichner/Acryl)", AutoSize = true, Margin = new Padding(0, 8, 0, 0) });
        var alpha = new TrackBar { Minimum = 0, Maximum = 255, TickFrequency = 32, Value = Math.Clamp(_s.TaskbarAlpha, 0, 255), Width = 260 };
        alpha.ValueChanged += (_, _) => { _s.TaskbarAlpha = alpha.Value; _s.Save(); _changed(); };
        col.Controls.Add(alpha);
        return page;
    }

    // ------------------------------------------------------------------ registry tweaks
    private TabPage TweakPage(string group, string title)
    {
        var page = new TabPage(title);
        var col = Column();
        col.Controls.Add(Heading(Tweaks.Groups.First(g => g.id == group).title));
        foreach (var t in Tweaks.All.Where(t => t.Group == group))
        {
            var c = new CheckBox { Text = t.Title + (t.NeedsAdmin ? "  (Admin)" : ""), AutoSize = true, Margin = new Padding(0, 6, 0, 0), Enabled = t.Supported };
            c.Checked = t.Supported && Tweaks.IsOn(t);
            c.CheckedChanged += (_, _) =>
            {
                try
                {
                    if (!Tweaks.Set(t, c.Checked)) { Status("Abgebrochen: dafür werden Adminrechte gebraucht."); c.Checked = Tweaks.IsOn(t); return; }
                    Native.BroadcastSettingChange();
                    if (t.RestartExplorer) { _restartExplorer.Visible = true; Status("Wird nach einem Explorer-Neustart sichtbar."); }
                    else Status($"„{t.Title}“ {(c.Checked ? "an" : "aus")}.");
                }
                catch (Exception ex) { Status("Fehler: " + ex.Message); Log.Write($"Tweak {t.Id}: {ex}"); }
            };
            col.Controls.Add(c);
            var hint = t.Supported ? t.Description : $"Braucht Windows-Build {t.MinBuild} oder neuer.";
            if (hint.Length > 0) col.Controls.Add(Hint(hint));
        }
        page.Controls.Add(col);
        return page;
    }

    // ------------------------------------------------------------------ presets
    private TabPage ProfilesPage()
    {
        var page = new TabPage("Profile");
        var col = Column();
        col.Controls.Add(Heading("Profile"));
        col.Controls.Add(Hint("Ein Profil setzt alle Tweaks auf einmal. Was Migu Shell ändert, wird vorher gesichert; „Windows-Standard“ stellt den ursprünglichen Zustand wieder her."));
        foreach (var name in Tweaks.Presets.Keys)
        {
            var b = new Button { Text = name, AutoSize = true, MinimumSize = new Size(300, 34), Margin = new Padding(0, 6, 0, 0) };
            b.Click += (_, _) =>
            {
                UseWaitCursor = true;
                try
                {
                    Tweaks.ApplyPreset(name, t => Status("Setze: " + t));
                    if (name == "Windows-Standard") { _s.ReplaceStartMenu = false; _s.TaskbarLook = TaskbarLook.WindowsDefault; Taskbar.ResetLook(); }
                    else _s.ReplaceStartMenu = true;
                    _s.Save(); _changed();
                    Native.BroadcastSettingChange();
                    Tweaks.RestartExplorer();
                    Status($"Profil „{name}“ angewendet.");
                }
                finally { UseWaitCursor = false; }
            };
            col.Controls.Add(b);
        }
        col.Controls.Add(Heading("Über"));
        col.Controls.Add(Hint($"Migu Shell {Application.ProductVersion} · Migu TweakingLab\nEinstellungen und Sicherungen: {Settings.Folder}"));
        page.Controls.Add(col);
        return page;
    }
}
