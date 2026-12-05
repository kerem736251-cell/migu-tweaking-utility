using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Migu.Core;

/// <summary>
/// Client for the Migu backend. Every response that grants access or delivers tweak definitions is signed
/// (ECDSA P-256) by the server and verified here; forged or modified responses are rejected.
/// </summary>
public static class Api
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    static string? _token;

    public static Session? Session { get; private set; }
    public static Catalog? Catalog { get; private set; }
    public static Content? Content { get; private set; }

    static Api() { Http.DefaultRequestHeaders.UserAgent.ParseAdd($"MiguTweakingUtility/{AppConfig.Version}"); }

    sealed record Signed(string Payload, string Sig);

    static bool ManagedVerify(byte[] spki, byte[] data, byte[] sig)
    {
        if (sig.Length != 64) return false;
        var pub = (Org.BouncyCastle.Crypto.Parameters.ECPublicKeyParameters)Org.BouncyCastle.Security.PublicKeyFactory.CreateKey(spki);
        var signer = new Org.BouncyCastle.Crypto.Signers.ECDsaSigner();
        signer.Init(false, pub);
        var r = new Org.BouncyCastle.Math.BigInteger(1, sig, 0, 32);
        var sv = new Org.BouncyCastle.Math.BigInteger(1, sig, 32, 32);
        return signer.VerifySignature(SHA256.HashData(data), r, sv);
    }

    public static T Verify<T>(string signedJson)
    {
        var s = JsonSerializer.Deserialize<Signed>(signedJson, Json.Options) ?? throw new MiguException("BAD_RESPONSE", "Malformed server response.");
        var data = Encoding.UTF8.GetBytes(s.Payload);
        var sig = Convert.FromBase64String(s.Sig);
        var key = Convert.FromBase64String(AppConfig.SigningPublicKey);
        bool ok;
        try
        {
            using var ec = ECDsa.Create();
            ec.ImportSubjectPublicKeyInfo(key, out _);
            ok = ec.VerifyData(data, sig, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (CryptographicException)
        {
            // Windows CNG needs the "CNG Key Isolation" (KeyIso) service, which some tweak tools disable.
            // Fall back to a fully managed verifier so the app still works on those systems.
            ok = ManagedVerify(key, data, sig);
        }
        if (!ok) throw new MiguException("BAD_SIGNATURE", "Server response failed signature verification.");
        var node = JsonNode.Parse(s.Payload)!;
        var exp = node["expiresAt"]?.GetValue<double>() ?? 0;
        if (exp > 0 && DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() > exp + 5 * 60_000) throw new MiguException("EXPIRED", "Server response has expired.");
        return node.Deserialize<T>(Json.Options)!;
    }

    // ------------------------------------------------------------------ token storage (DPAPI)

    public static bool HasToken => _token != null;

    public static void LoadToken()
    {
        try { _token = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Paths.Session), null, DataProtectionScope.CurrentUser)); }
        catch { _token = null; }
    }

    public static void SaveToken(string? token)
    {
        _token = token;
        if (token == null || !SettingsStore.Current.RememberSession) { File.Delete(Paths.Session); return; }
        try { File.WriteAllBytes(Paths.Session, ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e)
        {
            // DPAPI can fail on some systems (e.g. RPC "no more endpoints available"). Keep the session in memory
            // for this run instead of failing the sign-in; the user just signs in again next start.
            try { File.Delete(Paths.Session); } catch { }
            Log.Write(LogLevel.Warning, "auth", "Could not store the session securely: " + e.Message);
        }
    }

    public static async Task<string> Call(string path, object? body = null, bool auth = true, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, AppConfig.BackendUrl + path);
        if (body != null) req.Content = JsonContent.Create(body, options: Json.Options);
        if (auth && _token != null) req.Headers.Authorization = new("Bearer", _token);
        HttpResponseMessage res;
        try { res = await Http.SendAsync(req, ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw new MiguException("NETWORK", $"Cannot reach the Migu server ({e.Message}).");
        }
        var text = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
        {
            string code = "HTTP_" + (int)res.StatusCode, msg = $"Server error {(int)res.StatusCode}";
            try { var j = JsonNode.Parse(text); code = j?["error"]?.ToString() ?? code; msg = j?["message"]?.ToString() ?? msg; } catch { }
            throw new MiguException(code, msg, (int)res.StatusCode);
        }
        return text;
    }

    sealed class MePayload { public string UserId { get; set; } = ""; public DiscordUser User { get; set; } = new(); public bool IsMember { get; set; } public Tier Tier { get; set; } public bool Owner { get; set; } }

    public static async Task<Session> FetchMe()
    {
        var me = Verify<MePayload>(await Call("/v1/me"));
        Session = new Session { User = me.User, IsMember = me.IsMember, Tier = me.Owner && me.Tier == Tier.Developer ? Tier.Owner : me.Tier, VerifiedAt = DateTime.Now };
        return Session;
    }

    public static async Task<Catalog> FetchCatalog()
    {
        var raw = await Call("/v1/catalog");
        var c = Verify<Catalog>(raw);
        if (Session != null && c.UserId != Session.User.Id) throw new MiguException("BAD_RESPONSE", "Catalog was issued for another user.");
        Catalog = c;
        await File.WriteAllTextAsync(Paths.CatalogCache, raw);
        return c;
    }

    /// <summary>Last signed catalog, used when the server is briefly unreachable (re-verified, must not be expired).</summary>
    public static bool LoadCachedCatalog()
    {
        try
        {
            var c = Verify<Catalog>(File.ReadAllText(Paths.CatalogCache));
            if (Session != null && c.UserId != Session.User.Id) return false;
            Catalog = c;
            return true;
        }
        catch { return false; }
    }

    public static async Task<Content?> FetchContent()
    {
        try
        {
            var raw = await Call("/v1/content", auth: false);
            Content = Verify<Content>(raw);
            await File.WriteAllTextAsync(Paths.ContentCache, raw);
        }
        catch
        {
            try { Content = Verify<Content>(File.ReadAllText(Paths.ContentCache)); } catch { }
        }
        return Content;
    }

    public static async Task<AppRelease> FetchLatestRelease() => Verify<AppRelease>(await Call("/v1/app/latest", auth: false));

    sealed class DriversPayload { public string UserId { get; set; } = ""; public List<DriverEntry> Drivers { get; set; } = new(); }
    public static async Task<List<DriverEntry>> FetchDrivers() => Verify<DriversPayload>(await Call("/v1/drivers")).Drivers;

    public static void ClearSession()
    {
        Session = null;
        Catalog = null;
        try { File.Delete(Paths.CatalogCache); } catch { }
        SaveToken(null);
    }

    // ------------------------------------------------------------------ gates

    public static bool Can(Tier required) => Tiers.Has(Session?.Tier, required);

    public static void RequireFeature(Func<FeatureGates, Tier> gate)
    {
        if (Session == null || Catalog == null) throw new MiguException("NOT_SIGNED_IN", "Not signed in.");
        if (!Can(gate(Catalog.Features))) throw new MiguException("LOCKED", "Your Discord role does not include this feature.");
    }
}
