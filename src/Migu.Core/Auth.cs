using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Migu.Core;

/// <summary>
/// Discord sign-in. The system browser opens Discord's OAuth2 page and redirects back to a short-lived
/// loopback listener on 127.0.0.1. The code goes to the Migu backend, which holds the client secret.
/// Membership and roles are verified by the backend on every /v1/me call; nothing is trusted locally.
/// </summary>
public static class Auth
{
    static CancellationTokenSource? _pending;

    public static void Cancel() => _pending?.Cancel();

    public static async Task<AuthState> SignIn()
    {
        Cancel();
        _pending = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var ct = _pending.Token;
        var cfg = JsonNode.Parse(await Api.Call("/v1/auth/config", auth: false, ct: ct))!;
        TcpListener? listener = null;
        int port = 0;
        foreach (var p in AppConfig.LoopbackPorts)
        {
            try { listener = new TcpListener(IPAddress.Loopback, p); listener.Start(); port = p; break; }
            catch (SocketException) { listener = null; }
        }
        if (listener == null) throw new MiguException("PORT_BUSY", "No free local port for the sign-in redirect.");
        var state = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        var redirect = $"http://127.0.0.1:{port}/callback";
        var scopes = string.Join(' ', (cfg["scopes"] as JsonArray ?? new JsonArray("identify")).Select(x => x!.ToString()));
        var url = "https://discord.com/oauth2/authorize?client_id=" + Uri.EscapeDataString(cfg["clientId"]!.ToString())
            + "&response_type=code&scope=" + Uri.EscapeDataString(scopes)
            + "&redirect_uri=" + Uri.EscapeDataString(redirect) + "&state=" + state + "&prompt=none";
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

        string code;
        try
        {
            code = await WaitForCode(listener, state, ct);
        }
        catch (OperationCanceledException)
        {
            throw new MiguException(_pending.IsCancellationRequested && !ct.IsCancellationRequested ? "CANCELLED" : "CANCELLED", "Sign-in cancelled.");
        }
        finally { listener.Stop(); }

        var r = JsonNode.Parse(await Api.Call("/v1/auth/exchange", new { code, redirectUri = redirect }, auth: false))!;
        Api.SaveToken(r["token"]!.ToString());
        return await Refresh(fresh: true);
    }

    static async Task<string> WaitForCode(TcpListener listener, string state, CancellationToken ct)
    {
        while (true)
        {
            using var client = await listener.AcceptTcpClientAsync(ct);
            using var stream = client.GetStream();
            var buf = new byte[8192];
            var n = await stream.ReadAsync(buf, ct);
            var request = Encoding.ASCII.GetString(buf, 0, n);
            var line = request.Split("\r\n")[0];
            var target = line.Split(' ').ElementAtOrDefault(1) ?? "/";
            if (!target.StartsWith("/callback")) { await Respond(stream, 404, "Not found", ""); continue; }
            var q = System.Web.HttpUtility.ParseQueryString(new Uri("http://x" + target).Query);
            var ok = q["state"] == state && !string.IsNullOrEmpty(q["code"]);
            await Respond(stream, 200, ok ? "Signed in" : "Sign-in failed",
                ok ? "You can close this tab and return to Migu Tweaking Utility. / Du kannst diesen Tab schließen."
                   : "Please try again from the app. / Bitte erneut in der App versuchen.");
            if (ok) return q["code"]!;
            throw new MiguException(q["error"] == "access_denied" ? "DENIED" : "BAD_STATE", "Discord sign-in was not completed.");
        }
    }

    static async Task Respond(NetworkStream s, int status, string title, string text)
    {
        var html = $"<!doctype html><html><head><meta charset=\"utf-8\"><title>{title}</title><style>body{{margin:0;height:100vh;display:grid;place-items:center;background:#050505;color:#f2f2f2;font-family:Segoe UI,sans-serif}}div{{text-align:center}}h1{{font-weight:600;font-size:22px;margin:0 0 8px}}p{{color:#8a8a8a;margin:0}}</style></head><body><div><h1>{title}</h1><p>{text}</p></div></body></html>";
        var body = Encoding.UTF8.GetBytes(html);
        var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        await s.WriteAsync(head);
        await s.WriteAsync(body);
    }

    /// <summary>Re-verifies membership and roles with the server and reloads the catalog for the current tier.</summary>
    public static async Task<AuthState> Refresh(bool fresh = false)
    {
        if (!Api.HasToken) return new AuthState(AuthStatus.SignedOut);
        try
        {
            var prev = Api.Session?.Tier;
            var s = await Api.FetchMe();
            if (!s.IsMember) return new AuthState(AuthStatus.NotMember, User: s.User);
            await Api.FetchCatalog();
            if (fresh) Log.Write(LogLevel.Success, "auth", $"Signed in as {s.User.Username} ({Tiers.Key(s.Tier)})", "log.signedIn", new() { ["user"] = s.User.Username, ["tier"] = Tiers.Key(s.Tier) });
            else if (prev.HasValue && prev != s.Tier) Log.Write(LogLevel.Info, "auth", $"Membership changed: {prev} -> {s.Tier}", "log.tierChanged", new() { ["from"] = Tiers.Key(prev.Value), ["to"] = Tiers.Key(s.Tier) });
            return new AuthState(AuthStatus.SignedIn, s);
        }
        catch (MiguException e) when (e.Status == 401 || e.Code == "INVALID_SESSION")
        {
            Api.ClearSession();
            return new AuthState(AuthStatus.SignedOut);
        }
        catch (MiguException e) when (e.Code == "NETWORK" && Api.Session is { } s && (DateTime.Now - s.VerifiedAt).TotalHours < 12 && Api.LoadCachedCatalog())
        {
            return new AuthState(AuthStatus.SignedIn, s);
        }
        catch (Exception e)
        {
            Log.Write(LogLevel.Error, "auth", "Membership verification failed", "log.authFailed", details: e.Message);
            return new AuthState(AuthStatus.Error, ErrorCode: (e as MiguException)?.Code ?? "UNKNOWN", Message: e.Message);
        }
    }

    public static async Task<AuthState> SignOut()
    {
        try { await Api.Call("/v1/auth/logout", new { }); } catch { }
        Api.ClearSession();
        Log.Write(LogLevel.Info, "auth", "Signed out", "log.signedOut");
        return new AuthState(AuthStatus.SignedOut);
    }
}
