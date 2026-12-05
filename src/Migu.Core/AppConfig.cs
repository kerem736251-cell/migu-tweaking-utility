namespace Migu.Core;

/// <summary>Build-time configuration. Change BackendUrl after deploying the Cloudflare Worker.</summary>
public static class AppConfig
{
    /// <summary>URL of the deployed Migu backend (Cloudflare Worker), without trailing slash.</summary>
    public static string BackendUrl => Environment.GetEnvironmentVariable("MIGU_BACKEND_URL") ?? "https://migu-backend.kerem736251.workers.dev";

    /// <summary>ECDSA P-256 public key (SPKI, base64) matching the backend SIGNING_KEY secret.</summary>
    public const string SigningPublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEvJhe95gbgeWM/RX4c8PAghdGPNukT+IwStiN8r2QulDiZBkUAzfTaMWzbGSsrfU4dePxGnP4ZZDsvSgKGjGLHA==";

    public const string DiscordInvite = "https://discord.gg/ZPDD3afJK";
    public const string OwnerX = "https://x.com/migufnr9";
    public const string DeveloperX = "https://x.com/quantixfnr";
    public static readonly int[] LoopbackPorts = { 53682, 53683, 53684 };

    public static string Version => typeof(AppConfig).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "1.0.0";

    /// <summary>Release build number (0 for local builds). Releases are compared as Version.Build, e.g. 1.0.0.57.</summary>
    public static int Build => Math.Max(0, typeof(AppConfig).Assembly.GetName().Version?.Revision ?? 0);
    public static string FullVersion => $"{Version}.{Build}";

    /// <summary>"1.0.0.57" shown as "1.0.0 (Build 57)".</summary>
    public static string Display(string? v)
    {
        var p = (v ?? "").TrimStart('v').Split('.');
        return p.Length >= 4 ? $"{string.Join('.', p.Take(3))} (Build {p[3]})" : v ?? "";
    }
}
