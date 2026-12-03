using System.Text.RegularExpressions;

namespace Migu.Core;

public sealed record GpuInfo(string Name, string Vendor, string DriverVersion, long VramBytes, string? NvidiaDriver);
public sealed record DriveInfoRec(string Name, long TotalBytes, long FreeBytes);

public sealed class SystemInfo
{
    public string CpuName { get; init; } = "";
    public int Cores { get; init; }
    public int Threads { get; init; }
    public int MaxClockMhz { get; init; }
    public List<GpuInfo> Gpus { get; init; } = new();
    public long RamBytes { get; init; }
    public int RamSpeedMhz { get; init; }
    public int RamModules { get; init; }
    public string OsCaption { get; init; } = "";
    public string OsDisplayVersion { get; init; } = "";
    public int Build { get; init; }
    public int Ubr { get; init; }
    public string Arch { get; init; } = "";
    public string BoardManufacturer { get; init; } = "";
    public string BoardProduct { get; init; } = "";
    public string BiosVendor { get; init; } = "";
    public string BiosVersion { get; init; } = "";
    public List<DriveInfoRec> Drives { get; init; } = new();
    public bool IsAdmin { get; init; }
    public GpuInfo? Nvidia => Gpus.FirstOrDefault(g => g.Vendor == "nvidia");

    static SystemInfo? _cache;

    /// <summary>Converts a Windows NVIDIA driver version (e.g. 32.0.15.6094) to the marketing version (560.94).</summary>
    public static string? NvidiaVersionFromWindows(string v)
    {
        var p = v.Split('.');
        if (p.Length != 4) return null;
        var d = (p[2][^1..] + p[3].PadLeft(4, '0'));
        d = d[^5..];
        return $"{d[..3]}.{d[3..]}";
    }

    public static async Task<SystemInfo> Get(bool force = false)
    {
        if (_cache != null && !force) return _cache;
        var r = await PowerShell.RunJson("""
            $cpu = Get-CimInstance Win32_Processor | Select-Object -First 1 Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed
            $gpus = @(Get-CimInstance Win32_VideoController | Select-Object Name, AdapterCompatibility, DriverVersion, AdapterRAM)
            $vram = @{}
            Get-ChildItem 'HKLM:\SYSTEM\ControlSet001\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}' -ErrorAction SilentlyContinue | ForEach-Object {
              $p = Get-ItemProperty $_.PSPath -ErrorAction SilentlyContinue
              if ($p.'HardwareInformation.qwMemorySize' -and $p.DriverDesc) { $vram[$p.DriverDesc] = [int64]$p.'HardwareInformation.qwMemorySize' }
            }
            $mem = @(Get-CimInstance Win32_PhysicalMemory | Select-Object Capacity, ConfiguredClockSpeed, Speed)
            $cs = Get-CimInstance Win32_ComputerSystem | Select-Object TotalPhysicalMemory
            $os = Get-CimInstance Win32_OperatingSystem | Select-Object Caption, BuildNumber, OSArchitecture
            $cv = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
            $bb = Get-CimInstance Win32_BaseBoard | Select-Object -First 1 Manufacturer, Product
            $bios = Get-CimInstance Win32_BIOS | Select-Object -First 1 Manufacturer, SMBIOSBIOSVersion
            $drives = @(Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' | Select-Object DeviceID, Size, FreeSpace)
            Out-Json @{
              cpu = $cpu; gpus = $gpus; vram = $vram; mem = $mem; total = $cs.TotalPhysicalMemory; os = $os
              displayVersion = $cv.DisplayVersion; ubr = $cv.UBR; board = $bb; bios = $bios; drives = $drives
            }
            """, timeoutSec: 60);
        static string Vendor(string s) =>
            Regex.IsMatch(s, "nvidia", RegexOptions.IgnoreCase) ? "nvidia"
            : Regex.IsMatch(s, "amd|advanced micro|radeon", RegexOptions.IgnoreCase) ? "amd"
            : Regex.IsMatch(s, "intel", RegexOptions.IgnoreCase) ? "intel" : "other";
        var mem = PowerShell.AsArray(r?["mem"]).ToList();
        var build = (int)r?["os"].L("BuildNumber")!;
        var caption = Regex.Replace(r?["os"].S("Caption") ?? "Windows", @"^Microsoft\s+", "");
        // Win32_OperatingSystem reports "Windows 10" on some Windows 11 installs; the build number is authoritative.
        if (build >= 22000) caption = caption.Replace("Windows 10", "Windows 11");
        var cpu = r?["cpu"];
        _cache = new SystemInfo
        {
            CpuName = Regex.Replace(cpu.S("Name").Trim(), @"\s+", " "),
            Cores = (int)cpu.L("NumberOfCores"), Threads = (int)cpu.L("NumberOfLogicalProcessors"), MaxClockMhz = (int)cpu.L("MaxClockSpeed"),
            Gpus = PowerShell.AsArray(r?["gpus"])
                .Where(g => !Regex.IsMatch(g.S("Name"), "basic display|remote|virtual|parsec|meta", RegexOptions.IgnoreCase))
                .Select(g =>
                {
                    var v = Vendor(g.S("AdapterCompatibility") + " " + g.S("Name"));
                    var vram = r?["vram"]?[g.S("Name")] != null ? r["vram"].L(g.S("Name")) : g.L("AdapterRAM");
                    return new GpuInfo(g.S("Name"), v, g.S("DriverVersion"), vram, v == "nvidia" ? NvidiaVersionFromWindows(g.S("DriverVersion")) : null);
                }).ToList(),
            RamBytes = r.L("total"),
            RamSpeedMhz = mem.Count == 0 ? 0 : (int)mem.Max(m => Math.Max(m.L("ConfiguredClockSpeed"), m.L("Speed"))),
            RamModules = mem.Count,
            OsCaption = caption, OsDisplayVersion = r.S("displayVersion"), Build = build, Ubr = (int)r.L("ubr"), Arch = r?["os"].S("OSArchitecture") ?? "",
            BoardManufacturer = r?["board"].S("Manufacturer") ?? "", BoardProduct = r?["board"].S("Product") ?? "",
            BiosVendor = r?["bios"].S("Manufacturer") ?? "", BiosVersion = r?["bios"].S("SMBIOSBIOSVersion") ?? "",
            Drives = PowerShell.AsArray(r?["drives"]).Select(d => new DriveInfoRec(d.S("DeviceID"), d.L("Size"), d.L("FreeSpace"))).ToList(),
            IsAdmin = PowerShell.IsAdmin,
        };
        return _cache;
    }
}
