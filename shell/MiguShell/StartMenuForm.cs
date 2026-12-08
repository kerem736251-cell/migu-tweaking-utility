using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MiguShell;

/// <summary>
/// The Migu Start menu: a two-column classic layout. Left: pinned and frequent programs, "All programs" as a folder
/// tree, and search results. Right: user folders, system places and the power button.
/// </summary>
internal sealed class StartMenuForm : Form
{
    private enum Mode { Home, AllPrograms, Search }

    private readonly Settings _settings;
    private Theme _theme;
    private readonly ItemList _left, _right;
    private readonly TextBox _search;
    private readonly Panel _searchBox;
    private readonly FlatButton _allPrograms, _power, _powerMore, _settingsBtn;
    private readonly ContextMenuStrip _itemMenu = new(), _powerMenu = new();
    private Mode _mode = Mode.Home;
    private readonly Stack<AppFolder> _folderStack = new();
    private DateTime _hiddenAt;

    public Action? OpenSettings { get; set; }

    public StartMenuForm(Settings settings)
    {
        _settings = settings;
        _theme = Theme.Current(settings);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None; // we scale by DeviceDpi ourselves
        Text = "Migu Start";

        _left = new ItemList(_theme) { RowHeight96 = 40, IconSize96 = 32 };
        _right = new ItemList(_theme) { RowHeight96 = 34, IconSize96 = 20, RightColumnStyle = true };
        _search = new TextBox { BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 10.5f), PlaceholderText = "Programme und Dateien durchsuchen" };
        _searchBox = new Panel();
        _searchBox.Controls.Add(_search);
        _allPrograms = new FlatButton(_theme) { Text = "Alle Programme", Glyph = "" };
        _power = new FlatButton(_theme) { Text = "Herunterfahren", Glyph = "", Fill = _theme.Accent };
        _powerMore = new FlatButton(_theme) { Glyph = "", Fill = _theme.Accent };
        _settingsBtn = new FlatButton(_theme) { Glyph = "" };

        Controls.AddRange(new Control[] { _left, _right, _searchBox, _allPrograms, _power, _powerMore, _settingsBtn });

        _left.ItemClicked += OnLeftClick;
        _right.ItemClicked += (it, btn, _) => { if (btn == MouseButtons.Left && it.Tag is Action a) { HideMenu(); a(); } };
        _search.TextChanged += (_, _) => UpdateLeft();
        _search.KeyDown += OnSearchKey;
        _allPrograms.Click += (_, _) => { _mode = _mode == Mode.AllPrograms ? Mode.Home : Mode.AllPrograms; _folderStack.Clear(); UpdateLeft(); };
        _power.Click += (_, _) => { HideMenu(); Power("shutdown"); };
        _powerMore.Click += (_, _) => _powerMenu.Show(_powerMore, new Point(0, _powerMore.Height), ToolStripDropDownDirection.BelowRight);
        _settingsBtn.Click += (_, _) => { HideMenu(); OpenSettings?.Invoke(); };

        foreach (var (text, verb) in new[] { ("Neu starten", "restart"), ("Energie sparen", "sleep"), ("Abmelden", "logoff"), ("Sperren", "lock") })
            _powerMenu.Items.Add(text, null, (_, _) => { HideMenu(); Power(verb); });

        Deactivate += (_, _) => { if (!_itemMenu.Visible && !_powerMenu.Visible) HideMenu(); };
        _itemMenu.Closed += (_, _) => { if (!ContainsFocus && Visible && Form.ActiveForm != this) HideMenu(); };
        _powerMenu.Closed += (_, _) => { if (Visible && Form.ActiveForm != this) HideMenu(); };
    }

    // ------------------------------------------------------------------ show / hide
    public void Toggle()
    {
        if (Visible) { HideMenu(); return; }
        // A click on the Start button first deactivates the menu (hiding it) and then toggles it: ignore that echo.
        if ((DateTime.UtcNow - _hiddenAt).TotalMilliseconds < 250) return;
        ShowMenu();
    }

    public void ShowMenu()
    {
        AppCatalog.RefreshAsync(() => BeginInvokeSafe(UpdateLeft));
        ApplyTheme();
        _mode = Mode.Home;
        _folderStack.Clear();
        _search.Text = "";
        LayoutMenu();
        UpdateLeft();
        UpdateRight();
        Show();
        Native.SetForegroundWindow(Handle);
        ForceForeground();
        Activate();
        _search.Focus();
    }

    public void HideMenu()
    {
        if (!Visible) return;
        _hiddenAt = DateTime.UtcNow;
        Hide();
    }

    private void BeginInvokeSafe(Action a) { if (IsHandleCreated) BeginInvoke(a); }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80;      // WS_EX_TOOLWINDOW: no taskbar button, no Alt+Tab entry
            cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int corner = _settings.Corners == Corners.Round ? Native.DWMWCP_ROUND : Native.DWMWCP_DONOTROUND;
        Native.DwmSetWindowAttribute(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
    }

    private void ForceForeground()
    {
        // Windows only lets the process that received the last input take the foreground. Our hook saw the key,
        // but the key went to another window, so join that window's input queue for a moment.
        var fg = GetForegroundWindow();
        uint fgThread = GetWindowThreadProcessId(fg, IntPtr.Zero), me = GetCurrentThreadId();
        if (fgThread != 0 && fgThread != me)
        {
            AttachThreadInput(me, fgThread, true);
            Native.SetForegroundWindow(Handle);
            AttachThreadInput(me, fgThread, false);
        }
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr pid);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint a, uint b, bool attach);

    // ------------------------------------------------------------------ layout
    private int S(int v) => (int)(v * DeviceDpi / 96f);

    private void LayoutMenu()
    {
        var (bar, edge) = Taskbar.Position();
        var screen = Screen.FromRectangle(bar.IsEmpty ? Screen.PrimaryScreen!.Bounds : bar);
        // DeviceDpi follows the monitor once the window is there; place it first, then size it.
        Location = new Point(screen.WorkingArea.Left, screen.WorkingArea.Top);
        int w = S(600), h = Math.Min(S(640), screen.WorkingArea.Height - S(16));
        Size = new Size(w, h);

        int gap = S(8);
        var start = Program.StartButtonBounds;
        int x = start.HasValue ? start.Value.Left : bar.Left + gap;
        Point p = edge switch
        {
            Native.ABE_TOP => new Point(x, bar.Bottom + gap),
            Native.ABE_LEFT => new Point(bar.Right + gap, screen.WorkingArea.Bottom - h - gap),
            Native.ABE_RIGHT => new Point(bar.Left - w - gap, screen.WorkingArea.Bottom - h - gap),
            _ => new Point(x, bar.Top - h - gap),
        };
        p.X = Math.Max(screen.WorkingArea.Left + gap, Math.Min(p.X, screen.WorkingArea.Right - w - gap));
        p.Y = Math.Max(screen.WorkingArea.Top + gap, Math.Min(p.Y, screen.WorkingArea.Bottom - h - gap));
        Location = p;

        int rightW = S(210), pad = S(10), btnH = S(36), searchH = S(36);
        int leftW = w - rightW;
        _searchBox.Bounds = new Rectangle(pad, h - pad - searchH, leftW - 2 * pad, searchH);
        _search.Bounds = new Rectangle(S(12), (searchH - _search.PreferredHeight) / 2, _searchBox.Width - S(24), _search.PreferredHeight);
        _allPrograms.Bounds = new Rectangle(pad, _searchBox.Top - S(6) - btnH, leftW - 2 * pad, btnH);
        _left.Bounds = new Rectangle(pad / 2, pad, leftW - pad, _allPrograms.Top - S(6) - pad);

        _right.Bounds = new Rectangle(leftW + pad / 2, pad, rightW - pad, h - 3 * pad - btnH);
        _settingsBtn.Bounds = new Rectangle(w - pad - btnH, h - pad - btnH, btnH, btnH);
        _powerMore.Bounds = new Rectangle(_settingsBtn.Left - S(6) - S(30), h - pad - btnH, S(30), btnH);
        _power.Bounds = new Rectangle(leftW + pad, h - pad - btnH, _powerMore.Left - S(2) - leftW - pad, btnH);
        Opacity = Math.Clamp(_settings.MenuOpacityPercent, 60, 100) / 100.0;
    }

    private void ApplyTheme()
    {
        _theme = Theme.Current(_settings);
        BackColor = _theme.Left;
        _left.Theme = _theme; _left.BackColor = _theme.Left;
        _right.Theme = _theme; _right.BackColor = _theme.Right;
        _searchBox.BackColor = _search.BackColor = _theme.SearchBack;
        _search.ForeColor = _theme.Text;
        foreach (var b in new[] { _allPrograms, _settingsBtn }) { b.Theme = _theme; b.BackColor = _theme.Left; }
        _settingsBtn.BackColor = _theme.Right;
        foreach (var b in new[] { _power, _powerMore }) { b.Theme = _theme; b.BackColor = _theme.Right; b.Fill = _theme.Accent; }
        int dark = _theme.Dark ? 1 : 0;
        if (IsHandleCreated)
        {
            Native.DwmSetWindowAttribute(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            int corner = _settings.Corners == Corners.Round ? Native.DWMWCP_ROUND : Native.DWMWCP_DONOTROUND;
            Native.DwmSetWindowAttribute(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
        }
        var renderer = new ToolStripProfessionalRenderer(new MenuColors(_theme));
        _itemMenu.Renderer = _powerMenu.Renderer = renderer;
        _itemMenu.ForeColor = _powerMenu.ForeColor = _theme.Text;
        Invalidate(true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var b = new SolidBrush(_theme.Right);
        e.Graphics.FillRectangle(b, new Rectangle(Width - S(210), 0, S(210), Height));
        using var pen = new Pen(_theme.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    // ------------------------------------------------------------------ left column
    private void UpdateLeft()
    {
        var q = _search.Text;
        if (q.Trim().Length > 0) _mode = Mode.Search;
        else if (_mode == Mode.Search) _mode = Mode.Home;

        var items = new List<ListItem>();
        switch (_mode)
        {
            case Mode.Home:
                _left.RowHeight96 = 40; _left.IconSize96 = 32;
                var pinned = _settings.Pinned.Select(AppCatalog.Find).Where(e => e != null).Cast<AppEntry>().ToList();
                foreach (var e in pinned) items.Add(EntryItem(e));
                if (_settings.ShowFrequentApps)
                {
                    var frequent = _settings.LaunchCounts.OrderByDescending(kv => kv.Value)
                        .Select(kv => AppCatalog.Find(kv.Key)).Where(e => e != null && !_settings.Pinned.Contains(e.Key, StringComparer.OrdinalIgnoreCase))
                        .Cast<AppEntry>().Take(_settings.FrequentAppsCount).ToList();
                    if (frequent.Count > 0)
                    {
                        if (items.Count > 0) items.Add(new ListItem { Kind = ItemKind.Separator });
                        items.Add(new ListItem { Kind = ItemKind.Header, Text = "Häufig verwendet" });
                        foreach (var e in frequent) items.Add(EntryItem(e));
                    }
                }
                if (items.Count == 0)
                    items.Add(new ListItem { Kind = ItemKind.Header, Text = AppCatalog.All.Count == 0 ? "Programme werden geladen …" : "Rechtsklick auf ein Programm → „An Start anheften“" });
                _allPrograms.Text = "Alle Programme"; _allPrograms.Glyph = "";
                break;

            case Mode.AllPrograms:
                _left.RowHeight96 = 32; _left.IconSize96 = 24;
                var folder = _folderStack.Count > 0 ? _folderStack.Peek() : AppCatalog.Root;
                if (_folderStack.Count > 0)
                {
                    items.Add(new ListItem { Kind = ItemKind.Back, Text = "Zurück", Tag = "back" });
                    items.Add(new ListItem { Kind = ItemKind.Header, Text = folder.Name });
                }
                // classic order: programs first, then folders
                foreach (var e in folder.Apps) items.Add(EntryItem(e, small: true));
                foreach (var f in folder.Folders) items.Add(new ListItem { Kind = ItemKind.Folder, Text = f.Name, Tag = f });
                _allPrograms.Text = "Zurück"; _allPrograms.Glyph = "";
                break;

            case Mode.Search:
                _left.RowHeight96 = 40; _left.IconSize96 = 32;
                var results = AppCatalog.Search(q, _settings);
                if (results.Count > 0) items.Add(new ListItem { Kind = ItemKind.Header, Text = "Programme" });
                foreach (var e in results) items.Add(EntryItem(e));
                items.Add(new ListItem { Kind = ItemKind.Separator });
                items.Add(new ListItem { Kind = ItemKind.Action, Text = $"Dateien durchsuchen: „{q.Trim()}“", Sub = "Im Explorer suchen",
                    IconLoader = () => Icons.For("shell:MyComputerFolder", true),
                    Tag = (Action)(() => Shell("search-ms:query=" + Uri.EscapeDataString(q.Trim()))) });
                items.Add(new ListItem { Kind = ItemKind.Action, Text = $"Ausführen: {q.Trim()}", Sub = "Als Befehl starten",
                    IconLoader = () => Icons.For("shell:::{2559a1f3-21d7-11d4-bdaf-00c04f60b9f0}", true),
                    Tag = (Action)(() => Shell(q.Trim())) });
                _allPrograms.Text = "Alle Programme"; _allPrograms.Glyph = "";
                break;
        }
        _left.SetItems(items, selectFirst: _mode == Mode.Search);
        _allPrograms.Invalidate();
    }

    private static ListItem EntryItem(AppEntry e, bool small = false) => new()
    {
        Kind = ItemKind.Entry, Text = e.Name, Tag = e, IconLoader = () => Icons.For(e, true),
    };

    private void OnLeftClick(ListItem it, MouseButtons button, Point screenPt)
    {
        if (button == MouseButtons.Right && it.Tag is AppEntry entry) { ShowItemMenu(entry, screenPt); return; }
        if (button != MouseButtons.Left) return;
        Open(it);
    }

    private void Open(ListItem it)
    {
        switch (it.Kind)
        {
            case ItemKind.Entry when it.Tag is AppEntry e:
                HideMenu();
                AppCatalog.Launch(e, _settings, admin: (Control.ModifierKeys & (Keys.Control | Keys.Shift)) == (Keys.Control | Keys.Shift));
                break;
            case ItemKind.Folder when it.Tag is AppFolder f:
                _folderStack.Push(f); UpdateLeft(); break;
            case ItemKind.Back:
                if (_folderStack.Count > 0) _folderStack.Pop(); UpdateLeft(); break;
            case ItemKind.Action when it.Tag is Action a:
                HideMenu(); a(); break;
        }
    }

    private void ShowItemMenu(AppEntry e, Point at)
    {
        _itemMenu.Items.Clear();
        bool pinned = _settings.Pinned.Contains(e.Key, StringComparer.OrdinalIgnoreCase);
        _itemMenu.Items.Add("Öffnen", null, (_, _) => { HideMenu(); AppCatalog.Launch(e, _settings); });
        if (e.Kind != EntryKind.PackagedApp)
            _itemMenu.Items.Add("Als Administrator ausführen", null, (_, _) => { HideMenu(); AppCatalog.Launch(e, _settings, admin: true); });
        _itemMenu.Items.Add(new ToolStripSeparator());
        _itemMenu.Items.Add(pinned ? "Von Start lösen" : "An Start anheften", null, (_, _) =>
        {
            if (pinned) _settings.Pinned.RemoveAll(k => string.Equals(k, e.Key, StringComparison.OrdinalIgnoreCase));
            else _settings.Pinned.Add(e.Key);
            _settings.Save();
            UpdateLeft();
        });
        if (pinned)
        {
            int idx = _settings.Pinned.FindIndex(k => string.Equals(k, e.Key, StringComparison.OrdinalIgnoreCase));
            if (idx > 0) _itemMenu.Items.Add("Nach oben", null, (_, _) => { MovePin(idx, -1); });
            if (idx >= 0 && idx < _settings.Pinned.Count - 1) _itemMenu.Items.Add("Nach unten", null, (_, _) => { MovePin(idx, 1); });
        }
        if (_settings.LaunchCounts.ContainsKey(e.Key))
            _itemMenu.Items.Add("Aus „Häufig verwendet“ entfernen", null, (_, _) => { _settings.LaunchCounts.Remove(e.Key); _settings.Save(); UpdateLeft(); });
        if (e.Kind == EntryKind.Shortcut)
        {
            _itemMenu.Items.Add(new ToolStripSeparator());
            _itemMenu.Items.Add("Dateispeicherort öffnen", null, (_, _) => { HideMenu(); AppCatalog.OpenLocation(e); });
        }
        _itemMenu.Show(at);
    }

    private void MovePin(int idx, int dir)
    {
        var p = _settings.Pinned;
        (p[idx], p[idx + dir]) = (p[idx + dir], p[idx]);
        _settings.Save();
        UpdateLeft();
    }

    private void OnSearchKey(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Down: _left.MoveSelection(1); e.Handled = true; break;
            case Keys.Up: _left.MoveSelection(-1); e.Handled = true; break;
            case Keys.Enter:
                if (_left.SelectedItem is { } it) Open(it);
                e.Handled = e.SuppressKeyPress = true; break;
            case Keys.Escape:
                if (_search.Text.Length > 0) _search.Text = "";
                else if (_mode == Mode.AllPrograms && _folderStack.Count > 0) { _folderStack.Pop(); UpdateLeft(); }
                else if (_mode == Mode.AllPrograms) { _mode = Mode.Home; UpdateLeft(); }
                else HideMenu();
                e.Handled = e.SuppressKeyPress = true; break;
            case Keys.Left when _mode == Mode.AllPrograms && _search.Text.Length == 0 && _folderStack.Count > 0:
                _folderStack.Pop(); UpdateLeft(); e.Handled = true; break;
            case Keys.Right when _left.SelectedItem?.Kind == ItemKind.Folder && _search.Text.Length == 0:
                Open(_left.SelectedItem); e.Handled = true; break;
        }
    }

    // ------------------------------------------------------------------ right column
    private void UpdateRight()
    {
        var items = new List<ListItem>();
        foreach (var id in _settings.RightColumn)
        {
            var it = RightItem(id);
            if (it != null) items.Add(it);
        }
        _right.SetItems(items);
    }

    private static ListItem? RightItem(string id)
    {
        if (id == "-") return new ListItem { Kind = ItemKind.Separator };
        (string text, string iconSource, string target)? def = id switch
        {
            "user" => (Environment.UserName, "shell:Profile", "shell:Profile"),
            "documents" => ("Dokumente", "shell:Personal", "shell:Personal"),
            "pictures" => ("Bilder", "shell:My Pictures", "shell:My Pictures"),
            "music" => ("Musik", "shell:My Music", "shell:My Music"),
            "videos" => ("Videos", "shell:My Video", "shell:My Video"),
            "downloads" => ("Downloads", "shell:Downloads", "shell:Downloads"),
            "thispc" => ("Dieser PC", "shell:MyComputerFolder", "shell:MyComputerFolder"),
            "network" => ("Netzwerk", "shell:NetworkPlacesFolder", "shell:NetworkPlacesFolder"),
            "recycle" => ("Papierkorb", "shell:RecycleBinFolder", "shell:RecycleBinFolder"),
            "settings" => ("Einstellungen", "shell:AppsFolder\\windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel", "ms-settings:"),
            "controlpanel" => ("Systemsteuerung", "shell:ControlPanelFolder", "shell:ControlPanelFolder"),
            "devices" => ("Geräte und Drucker", "shell:PrintersFolder", "ms-settings:bluetooth"),
            "run" => ("Ausführen …", "shell:::{2559a1f3-21d7-11d4-bdaf-00c04f60b9f0}", "shell:::{2559a1f3-21d7-11d4-bdaf-00c04f60b9f0}"),
            "taskmgr" => ("Task-Manager", Path.Combine(Environment.SystemDirectory, "Taskmgr.exe"), "taskmgr.exe"),
            _ => null,
        };
        if (def == null) return null;
        var (text, icon, target) = def.Value;
        return new ListItem
        {
            Kind = ItemKind.Action, Text = text, IconLoader = () => Icons.For(icon, true),
            Tag = (Action)(() => Shell(target)),
        };
    }

    // ------------------------------------------------------------------ actions
    private static void Shell(string target)
    {
        try
        {
            if (target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
                Process.Start(new ProcessStartInfo("explorer.exe", target) { UseShellExecute = true });
            else
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Write($"Open {target} failed: {ex.Message}"); }
    }

    private static void Power(string verb)
    {
        try
        {
            switch (verb)
            {
                case "shutdown": Process.Start(new ProcessStartInfo("shutdown.exe", "/s /hybrid /t 0") { CreateNoWindow = true, UseShellExecute = false }); break;
                case "restart": Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0") { CreateNoWindow = true, UseShellExecute = false }); break;
                case "logoff": Process.Start(new ProcessStartInfo("shutdown.exe", "/l") { CreateNoWindow = true, UseShellExecute = false }); break;
                case "sleep": Native.SetSuspendState(false, false, false); break;
                case "lock": Native.LockWorkStation(); break;
            }
        }
        catch (Exception ex) { Log.Write($"Power {verb} failed: {ex.Message}"); }
    }

    private sealed class MenuColors : ProfessionalColorTable
    {
        private readonly Theme _t;
        public MenuColors(Theme t) { _t = t; UseSystemColors = false; }
        public override Color ToolStripDropDownBackground => _t.Left;
        public override Color ImageMarginGradientBegin => _t.Left;
        public override Color ImageMarginGradientMiddle => _t.Left;
        public override Color ImageMarginGradientEnd => _t.Left;
        public override Color MenuItemSelected => _t.Hover;
        public override Color MenuItemBorder => _t.Hover;
        public override Color MenuBorder => _t.Border;
        public override Color SeparatorDark => _t.Separator;
        public override Color SeparatorLight => _t.Separator;
    }
}
