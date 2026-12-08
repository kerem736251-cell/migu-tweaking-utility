using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace MiguShell;

public enum EntryKind { Shortcut, PackagedApp, Command }

public sealed class AppEntry
{
    public required string Name { get; init; }
    /// <summary>Stable id used for pins and launch counts: a file path, "aumid:..." or "cmd:...".</summary>
    public required string Key { get; init; }
    public required EntryKind Kind { get; init; }
    public string Target { get; init; } = "";
    public string Arguments { get; init; } = "";
    public string? Folder { get; init; } // folder inside "All programs", null = top level
}

public sealed class AppFolder
{
    public required string Name { get; init; }
    public List<AppFolder> Folders { get; } = new();
    public List<AppEntry> Apps { get; } = new();
}

/// <summary>Collects every program from the Start Menu folders and every packaged (Store) app.</summary>
internal static class AppCatalog
{
    private static List<AppEntry> _all = new();
    private static AppFolder _root = new() { Name = "" };
    private static DateTime _loaded = DateTime.MinValue;
    private static int _loading;

    public static IReadOnlyList<AppEntry> All => _all;
    public static AppFolder Root => _root;

    public static AppEntry? Find(string key) => _all.FirstOrDefault(a => string.Equals(a.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reloads in the background when the list is older than a minute. Calls back on the worker thread.</summary>
    public static void RefreshAsync(Action? done = null, bool force = false)
    {
        if (!force && DateTime.UtcNow - _loaded < TimeSpan.FromMinutes(1)) return;
        if (Interlocked.Exchange(ref _loading, 1) == 1) return;
        var t = new Thread(() =>
        {
            try
            {
                Load();
                done?.Invoke();
                foreach (var e in _all) Icons.For(e, true); // warm the icon cache off the UI thread
            }
            catch (Exception ex) { Log.Write("Catalog load failed: " + ex); }
            finally { Interlocked.Exchange(ref _loading, 0); }
        }) { IsBackground = true, Name = "AppCatalog" };
        t.SetApartmentState(ApartmentState.STA); // Shell.Application needs STA
        t.Start();
    }

    public static void LoadNow() => Load();

    private static void Load()
    {
        var entries = new List<AppEntry>();
        var root = new AppFolder { Name = "" };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var dir in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in SafeEnumerate(dir))
            {
                var ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext is not (".lnk" or ".url" or ".appref-ms")) continue;
                var name = Path.GetFileNameWithoutExtension(file);
                if (IsNoise(name)) continue;
                var relDir = Path.GetRelativePath(dir, Path.GetDirectoryName(file)!);
                if (relDir == ".") relDir = "";
                // the same program often has a shortcut in both roots
                if (!seen.Add(relDir + "\\" + name)) continue;
                var e = new AppEntry { Name = name, Key = file, Kind = EntryKind.Shortcut, Target = file, Folder = relDir.Length == 0 ? null : relDir };
                entries.Add(e);
                FolderFor(root, relDir).Apps.Add(e);
            }
        }

        // Packaged apps (Calculator, Settings, Terminal, Xbox ...) from the shell's Apps folder.
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType != null)
            {
                dynamic shell = Activator.CreateInstance(shellType)!;
                dynamic folder = shell.NameSpace("shell:AppsFolder");
                var storeFolder = new AppFolder { Name = "Apps" };
                foreach (dynamic item in folder.Items())
                {
                    string name = item.Name;
                    string path = item.Path;
                    if (string.IsNullOrEmpty(path) || !path.Contains('!')) continue; // desktop apps are already listed
                    if (!seen.Add("\\" + name)) continue;
                    var e = new AppEntry { Name = name, Key = "aumid:" + path, Kind = EntryKind.PackagedApp, Target = path, Folder = null };
                    entries.Add(e);
                    root.Apps.Add(e);
                }
                Marshal.FinalReleaseComObject(shell);
            }
        }
        catch (Exception ex) { Log.Write("AppsFolder enumeration failed: " + ex.Message); }

        Sort(root);
        _all = entries.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        _root = root;
        _loaded = DateTime.UtcNow;
        Log.Write($"Catalog: {entries.Count} entries");
    }

    private static IEnumerable<string> SafeEnumerate(string dir)
    {
        var stack = new Stack<string>();
        stack.Push(dir);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            string[] files = Array.Empty<string>(), subs = Array.Empty<string>();
            try { files = Directory.GetFiles(d); subs = Directory.GetDirectories(d); } catch { }
            foreach (var f in files) yield return f;
            foreach (var s in subs) stack.Push(s);
        }
    }

    private static bool IsNoise(string name)
    {
        var n = name.ToLowerInvariant();
        return n.StartsWith("uninstall") || n.StartsWith("deinstall") || n.Contains("uninstall ") || n == "desktop" || n.EndsWith(" readme") || n.StartsWith("readme");
    }

    private static AppFolder FolderFor(AppFolder root, string rel)
    {
        if (string.IsNullOrEmpty(rel)) return root;
        var cur = root;
        foreach (var part in rel.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            var next = cur.Folders.FirstOrDefault(f => string.Equals(f.Name, part, StringComparison.OrdinalIgnoreCase));
            if (next == null) { next = new AppFolder { Name = part }; cur.Folders.Add(next); }
            cur = next;
        }
        return cur;
    }

    private static void Sort(AppFolder f)
    {
        f.Folders.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        f.Apps.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        foreach (var c in f.Folders) Sort(c);
        // a folder with a single shortcut is just noise: lift the shortcut up a level
        for (int i = f.Folders.Count - 1; i >= 0; i--)
        {
            var c = f.Folders[i];
            if (c.Folders.Count == 0 && c.Apps.Count == 1 && f.Name.Length == 0) { f.Apps.Add(c.Apps[0]); f.Folders.RemoveAt(i); }
        }
        f.Apps.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
    }

    // ------------------------------------------------------------------ search
    public static List<AppEntry> Search(string query, Settings s, int max = 12)
    {
        query = query.Trim();
        if (query.Length == 0) return new();
        var q = query.ToLowerInvariant();
        return _all
            .Select(e => (e, score: Score(e.Name.ToLowerInvariant(), q)))
            .Where(x => x.score > 0)
            .OrderByDescending(x => x.score + Math.Min(s.LaunchCounts.GetValueOrDefault(x.e.Key), 20))
            .ThenBy(x => x.e.Name.Length)
            .Take(max)
            .Select(x => x.e)
            .ToList();
    }

    private static int Score(string name, string q)
    {
        if (name == q) return 100;
        if (name.StartsWith(q)) return 80;
        if (name.Split(' ', '-', '_', '.').Any(w => w.StartsWith(q))) return 60;
        if (name.Contains(q)) return 40;
        // initials: "vsc" -> "Visual Studio Code"
        var initials = new string(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w[0]).ToArray());
        if (initials.StartsWith(q)) return 30;
        return 0;
    }

    // ------------------------------------------------------------------ launch
    public static void Launch(AppEntry e, Settings s, bool admin = false)
    {
        try
        {
            ProcessStartInfo psi = e.Kind switch
            {
                EntryKind.PackagedApp => new ProcessStartInfo("explorer.exe", "shell:AppsFolder\\" + e.Target),
                _ => new ProcessStartInfo(e.Target, e.Arguments),
            };
            psi.UseShellExecute = true;
            if (admin && e.Kind != EntryKind.PackagedApp) psi.Verb = "runas";
            Process.Start(psi);
            s.LaunchCounts[e.Key] = s.LaunchCounts.GetValueOrDefault(e.Key) + 1;
            s.Save();
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { /* UAC cancelled */ }
        catch (Exception ex) { Log.Write($"Launch {e.Key} failed: {ex.Message}"); }
    }

    public static void OpenLocation(AppEntry e)
    {
        if (e.Kind != EntryKind.Shortcut) return;
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{e.Target}\"") { UseShellExecute = true }); }
        catch (Exception ex) { Log.Write("Open location failed: " + ex.Message); }
    }
}

/// <summary>Loads and caches shell icons for entries and files.</summary>
internal static class Icons
{
    private static readonly ConcurrentDictionary<string, Bitmap?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static Bitmap? For(AppEntry e, bool large) => For(e.Kind == EntryKind.PackagedApp ? "shell:AppsFolder\\" + e.Target : e.Target, large);

    public static Bitmap? For(string pathOrParsingName, bool large)
    {
        if (string.IsNullOrEmpty(pathOrParsingName)) return null;
        return Cache.GetOrAdd((large ? "L|" : "S|") + pathOrParsingName, _ => LoadIcon(pathOrParsingName, large));
    }

    private static Bitmap? LoadIcon(string path, bool large)
    {
        var info = new Native.SHFILEINFO();
        uint flags = Native.SHGFI_ICON | (large ? Native.SHGFI_LARGEICON : Native.SHGFI_SMALLICON);
        IntPtr pidl = IntPtr.Zero;
        try
        {
            if (Native.SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out _) == 0 && pidl != IntPtr.Zero)
                Native.SHGetFileInfoPidl(pidl, 0, ref info, (uint)Marshal.SizeOf(info), flags | Native.SHGFI_PIDL);
            else
                Native.SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(info), flags);
            if (info.hIcon == IntPtr.Zero) return null;
            using var icon = Icon.FromHandle(info.hIcon);
            return icon.ToBitmap();
        }
        catch { return null; }
        finally
        {
            if (info.hIcon != IntPtr.Zero) Native.DestroyIcon(info.hIcon);
            if (pidl != IntPtr.Zero) Native.CoTaskMemFree(pidl);
        }
    }
}
