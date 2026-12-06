using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Migu.Core;

/// <summary>Membership tiers in ascending order of access.</summary>
public enum Tier { Member, Customer, Booster, Vip, Developer, Owner }

public static class Tiers
{
    public static Tier Parse(string? s) => s?.ToLowerInvariant() switch
    {
        "customer" => Tier.Customer, "booster" => Tier.Booster, "vip" => Tier.Vip, "developer" => Tier.Developer, "owner" => Tier.Owner, _ => Tier.Member,
    };
    public static string Key(Tier t) => t.ToString().ToLowerInvariant();
    public static bool Has(Tier? user, Tier required) => user.HasValue && user.Value >= required;
}

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new TierConverter(), new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        WriteIndented = false,
    };

    sealed class TierConverter : JsonConverter<Tier>
    {
        public override Tier Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => Tiers.Parse(r.GetString());
        public override void Write(Utf8JsonWriter w, Tier v, JsonSerializerOptions o) => w.WriteStringValue(Tiers.Key(v));
    }
}

public sealed class Localized
{
    public string En { get; set; } = "";
    public string De { get; set; } = "";
    public string Get(string lang) => lang == "de" && !string.IsNullOrEmpty(De) ? De : En;
}

public sealed class Tweak
{
    public string Id { get; set; } = "";
    public string Category { get; set; } = "";
    public string Group { get; set; } = "";
    public Tier Tier { get; set; }
    public Localized Title { get; set; } = new();
    public Localized Description { get; set; } = new();
    public Localized Consequences { get; set; } = new();
    public string Risk { get; set; } = "low";
    public string RequiresRestart { get; set; } = "none";
    public bool Recommended { get; set; }
    public bool Experimental { get; set; }
    public int? MinBuild { get; set; }
    /// <summary>Raw action objects; only present when the server unlocked this tweak for the user's tier.</summary>
    public List<JsonObject>? Actions { get; set; }
    [JsonIgnore] public bool Locked => Actions is null;
}

public sealed class TweakGroup
{
    public string Id { get; set; } = "";
    public string Category { get; set; } = "";
    public Localized Title { get; set; } = new();
    public Localized? Description { get; set; }
}

public sealed class Preset
{
    public string Id { get; set; } = "";
    public string Category { get; set; } = "";
    public Tier Tier { get; set; }
    public Localized Title { get; set; } = new();
    public Localized Description { get; set; } = new();
    public List<string> TweakIds { get; set; } = new();
}

public sealed class BiosTweak
{
    public string Id { get; set; } = "";
    public Tier Tier { get; set; }
    public Localized Title { get; set; } = new();
    public Localized Description { get; set; } = new();
    public Localized Consequences { get; set; } = new();
    public string QuestionPattern { get; set; } = "$^";
    public string TargetOptionPattern { get; set; } = "$^";
    public bool Recommended { get; set; }
    /// <summary>BIOS section (cpu-power, memory, pcie ...); titles come from Catalog.BiosGroups.</summary>
    public string? Group { get; set; }
}

public sealed class DriverEntry
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string ReleaseDate { get; set; } = "";
    public string Kind { get; set; } = "official";
    public Tier Tier { get; set; }
    public string SupportedGpus { get; set; } = "";
    public string SupportedWindows { get; set; } = "";
    public Localized Description { get; set; } = new();
    public Localized Changelog { get; set; } = new();
    public string Url { get; set; } = "";
    public long? SizeBytes { get; set; }
    public string? Sha256 { get; set; }
    public string Signer { get; set; } = "NVIDIA Corporation";
}

public sealed class Announcement
{
    public string Id { get; set; } = "";
    public string Date { get; set; } = "";
    public string Kind { get; set; } = "announcement";
    public Localized Title { get; set; } = new();
    public Localized Body { get; set; } = new();
}

public sealed class ChangelogEntry
{
    public string Version { get; set; } = "";
    public string Date { get; set; } = "";
    public Localized Notes { get; set; } = new();
}

public sealed class FeatureGates
{
    public Tier Bios { get; set; } = Tier.Vip;
    public Tier BiosRawEditor { get; set; } = Tier.Developer;
    public Tier DriverLibrary { get; set; } = Tier.Member;
    public Tier DevTools { get; set; } = Tier.Developer;
}

public sealed class KnownApp
{
    public string Id { get; set; } = "";
    public Localized Name { get; set; } = new();
    public bool Recommended { get; set; }
}

public sealed class Catalog
{
    public string Version { get; set; } = "";
    public long IssuedAt { get; set; }
    public long ExpiresAt { get; set; }
    public string UserId { get; set; } = "";
    public Tier Tier { get; set; }
    public FeatureGates Features { get; set; } = new();
    public List<TweakGroup> Groups { get; set; } = new();
    public List<Tweak> Tweaks { get; set; } = new();
    public List<Preset> Presets { get; set; } = new();
    public List<BiosTweak> Bios { get; set; } = new();
    public List<TweakGroup>? BiosGroups { get; set; }
    public List<KnownApp> KnownApps { get; set; } = new();
    public JsonObject? Tools { get; set; }
}

public sealed class Content
{
    public List<Announcement> Announcements { get; set; } = new();
    public List<ChangelogEntry> Changelog { get; set; } = new();
}

public sealed class DiscordUser
{
    public string Id { get; set; } = "";
    public string Username { get; set; } = "";
    public string? GlobalName { get; set; }
    public string? AvatarUrl { get; set; }
    [JsonIgnore] public string Display => string.IsNullOrEmpty(GlobalName) ? Username : GlobalName!;
}

public sealed class Session
{
    public DiscordUser User { get; set; } = new();
    public bool IsMember { get; set; }
    public Tier Tier { get; set; }
    public DateTime VerifiedAt { get; set; }
}

public enum AuthStatus { SignedOut, NotMember, SignedIn, Error }

public sealed record AuthState(AuthStatus Status, Session? Session = null, DiscordUser? User = null, string? ErrorCode = null, string? Message = null);

public enum TweakStatus { Applied, NotApplied, Partial, Unavailable, Locked, Unknown }

public sealed record OpResult(string Id, bool Ok, string? Error = null, string? Restart = null);

public sealed class AppRelease
{
    public string Version { get; set; } = "";
    public string? Url { get; set; }
    public string? Sha256 { get; set; }
    public string ReleaseDate { get; set; } = "";
    public Localized Notes { get; set; } = new();
}

public sealed class MiguException : Exception
{
    public string Code { get; }
    public int Status { get; }
    public MiguException(string code, string message, int status = 0) : base(message) { Code = code; Status = status; }
}
