namespace Migu.Core;

public static class Paths
{
    public static string Root { get; } = Ensure(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Migu Tweaking Utility"));
    static string Ensure(string p) { Directory.CreateDirectory(p); return p; }

    public static string Settings => Path.Combine(Root, "settings.json");
    public static string Session => Path.Combine(Root, "session.bin");
    public static string CatalogCache => Path.Combine(Root, "catalog.signed.json");
    public static string ContentCache => Path.Combine(Root, "content.signed.json");
    public static string History => Path.Combine(Root, "history.json");
    public static string NvState => Path.Combine(Root, "nvstate.json");
    public static string Logs => Ensure(Path.Combine(Root, "logs"));
    public static string Backups => Ensure(Path.Combine(Root, "backups"));
    public static string AppBackups => Ensure(Path.Combine(Root, "backups", "apps"));
    public static string NvBackups => Ensure(Path.Combine(Root, "backups", "nvidia"));
    public static string Bios => Ensure(Path.Combine(Root, "bios"));
    public static string Tools => Ensure(Path.Combine(Root, "tools"));
    public static string Drivers => Ensure(Path.Combine(Root, "drivers"));
    public static string Updates => Ensure(Path.Combine(Root, "updates"));
    public static string Work => Ensure(Path.Combine(Root, "work"));
}
