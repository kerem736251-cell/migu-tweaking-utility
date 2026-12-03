using Migu.App.Ui;
using Migu.Core;

namespace Migu.App;

/// <summary>Shared app state: session, tweak statuses and the tweak runner.</summary>
public static class State
{
    public static AuthState Auth { get; set; } = new(AuthStatus.SignedOut);
    public static Session? Session => Auth.Status == AuthStatus.SignedIn ? Auth.Session : null;
    public static Catalog? Catalog => Api.Catalog;
    public static SystemInfo? System { get; private set; }
    public static Dictionary<string, TweakStatus> Statuses { get; private set; } = new();
    public static HashSet<string> Busy { get; } = new();
    public static bool Detecting { get; private set; }

    /// <summary>Statuses, busy set or catalog changed.</summary>
    public static event Action? Changed;
    public static event Action? SystemChanged;
    public static void Notify() => Changed?.Invoke();

    public static bool Can(Tier t) => Api.Can(t);

    public static TweakStatus StatusOf(Tweak t) => t.Locked ? TweakStatus.Locked : Statuses.TryGetValue(t.Id, out var s) ? s : TweakStatus.Unknown;

    public static async Task LoadSystem(bool force = false)
    {
        try { System = await SystemInfo.Get(force); SystemChanged?.Invoke(); }
        catch (Exception e) { Log.Write(LogLevel.Warning, "system", "Could not read system information", details: e.Message); }
    }

    public static async Task RefreshStatuses()
    {
        Detecting = true; Notify();
        try { Statuses = await Tweaks.Detect(); }
        catch (Exception e) { Overlay.Toast(ToastKind.Error, L.T("error.detect"), ErrorText(e)); }
        finally { Detecting = false; Notify(); }
    }

    public static async Task<List<OpResult>?> RunTweaks(bool apply, IReadOnlyCollection<string> ids)
    {
        foreach (var i in ids) Busy.Add(i);
        Notify();
        try
        {
            var r = apply ? await Tweaks.Apply(ids) : await Tweaks.Revert(ids);
            var ok = r.Where(x => x.Ok).ToList();
            var failed = r.Where(x => !x.Ok).ToList();
            if (ok.Count > 0)
            {
                var restart = ok.Any(x => x.Restart == "reboot") ? "reboot" : ok.Any(x => x.Restart == "signout") ? "signout" : null;
                Overlay.Toast(ToastKind.Success, L.T(apply ? "toast.applied" : "toast.reverted", ("n", ok.Count)),
                    restart == null ? null : L.T(restart == "reboot" ? "toast.needsReboot" : "toast.needsSignout"));
            }
            if (failed.Count > 0)
                Overlay.Toast(ToastKind.Error, L.T(apply ? "toast.applyFailed" : "toast.revertFailed", ("n", failed.Count)), string.Join("\n", failed.Select(f => f.Error)));
            await RefreshStatuses();
            return r;
        }
        catch (Exception e)
        {
            Overlay.Error(e);
            return null;
        }
        finally
        {
            foreach (var i in ids) Busy.Remove(i);
            Notify();
        }
    }

    public static string ErrorText(Exception e)
    {
        if (e is MiguException m && L.Has("error." + m.Code)) return L.T("error." + m.Code);
        return e.Message;
    }

    public static string LogText(LogEntry e)
    {
        if (e.Key == null || !L.Has(e.Key)) return e.Message;
        var p = (e.Params ?? new()).ToDictionary(k => k.Key, v => (object?)v.Value);
        if (p.TryGetValue("id", out var id) && Catalog?.Tweaks.FirstOrDefault(x => x.Id == (string?)id) is { } tw) p["name"] = L.Loc(tw.Title);
        foreach (var k in new[] { "tier", "from", "to" })
            if (p.TryGetValue(k, out var v) && v is string s && L.Has("tier." + s)) p[k] = L.T("tier." + s);
        return L.T(e.Key, p.Select(kv => (kv.Key, kv.Value)).ToArray());
    }

    public static string? NvidiaDriver => System?.Nvidia?.NvidiaDriver;
}
