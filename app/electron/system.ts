import { runPsJson, asArray, isAdmin } from './ps';
import type { SystemInfo } from '../shared/types';

let cache: SystemInfo | null = null;

/** Converts a Windows NVIDIA driver version (e.g. 32.0.15.6094) to the marketing version (560.94). */
export function nvidiaVersionFromWindows(v: string): string | undefined {
  const parts = v.split('.');
  if (parts.length !== 4) return undefined;
  const digits = (parts[2].slice(-1) + parts[3].padStart(4, '0')).slice(-5);
  return `${digits.slice(0, 3)}.${digits.slice(3)}`;
}

export async function getSystemInfo(force = false): Promise<SystemInfo> {
  if (cache && !force) return cache;
  const r = await runPsJson<any>(`
$cpu = Get-CimInstance Win32_Processor | Select-Object -First 1 Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed
$gpus = @(Get-CimInstance Win32_VideoController | Select-Object Name, AdapterCompatibility, DriverVersion, AdapterRAM, PNPDeviceID)
# AdapterRAM is capped at 4 GB; read the 64-bit value from the display class key when present.
$vram = @{}
Get-ChildItem 'HKLM:\\SYSTEM\\ControlSet001\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}' -ErrorAction SilentlyContinue | ForEach-Object {
  $p = Get-ItemProperty $_.PSPath -ErrorAction SilentlyContinue
  if ($p.'HardwareInformation.qwMemorySize' -and $p.DriverDesc) { $vram[$p.DriverDesc] = [int64]$p.'HardwareInformation.qwMemorySize' }
}
$mem = @(Get-CimInstance Win32_PhysicalMemory | Select-Object Capacity, ConfiguredClockSpeed, Speed)
$cs = Get-CimInstance Win32_ComputerSystem | Select-Object TotalPhysicalMemory
$os = Get-CimInstance Win32_OperatingSystem | Select-Object Caption, BuildNumber, OSArchitecture
$cv = Get-ItemProperty 'HKLM:\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion'
$bb = Get-CimInstance Win32_BaseBoard | Select-Object -First 1 Manufacturer, Product
$bios = Get-CimInstance Win32_BIOS | Select-Object -First 1 Manufacturer, SMBIOSBIOSVersion
$drives = @(Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' | Select-Object DeviceID, Size, FreeSpace)
Out-Json @{
  cpu = $cpu; gpus = $gpus; vram = $vram; mem = $mem; total = $cs.TotalPhysicalMemory; os = $os
  displayVersion = $cv.DisplayVersion; ubr = $cv.UBR; board = $bb; bios = $bios; drives = $drives
}`, { timeoutMs: 60_000 });

  const vendorOf = (s: string): SystemInfo['gpus'][number]['vendor'] =>
    /nvidia/i.test(s) ? 'nvidia' : /amd|advanced micro|radeon/i.test(s) ? 'amd' : /intel/i.test(s) ? 'intel' : 'other';
  const mem = asArray<any>(r.mem);
  const build = Number(r.os?.BuildNumber ?? 0);
  let caption = String(r.os?.Caption ?? 'Windows').replace(/^Microsoft\s+/, '');
  // Win32_OperatingSystem reports "Windows 10" on some Windows 11 installs; the build number is authoritative.
  if (build >= 22000) caption = caption.replace('Windows 10', 'Windows 11');

  cache = {
    cpu: {
      name: String(r.cpu?.Name ?? 'Unknown CPU').trim().replace(/\s+/g, ' '),
      cores: r.cpu?.NumberOfCores ?? 0,
      threads: r.cpu?.NumberOfLogicalProcessors ?? 0,
      maxClockMhz: r.cpu?.MaxClockSpeed ?? 0,
    },
    gpus: asArray<any>(r.gpus)
      .filter((g) => !/basic display|remote|virtual|parsec|meta/i.test(g.Name))
      .map((g) => {
        const vendor = vendorOf(`${g.AdapterCompatibility} ${g.Name}`);
        return {
          name: g.Name,
          vendor,
          driverVersion: g.DriverVersion ?? '',
          vramBytes: Number(r.vram?.[g.Name] ?? g.AdapterRAM ?? 0),
          nvidiaDriver: vendor === 'nvidia' ? nvidiaVersionFromWindows(g.DriverVersion ?? '') : undefined,
        };
      }),
    ram: {
      totalBytes: Number(r.total ?? 0),
      speedMhz: Math.max(0, ...mem.map((m) => Number(m.ConfiguredClockSpeed || m.Speed || 0))),
      modules: mem.length,
    },
    os: { caption, displayVersion: r.displayVersion ?? '', build, ubr: Number(r.ubr ?? 0), arch: r.os?.OSArchitecture ?? '' },
    board: {
      manufacturer: r.board?.Manufacturer ?? '', product: r.board?.Product ?? '',
      biosVendor: r.bios?.Manufacturer ?? '', biosVersion: r.bios?.SMBIOSBIOSVersion ?? '',
    },
    drives: asArray<any>(r.drives).map((d) => ({ name: d.DeviceID, totalBytes: Number(d.Size ?? 0), freeBytes: Number(d.FreeSpace ?? 0) })),
    isAdmin: await isAdmin(),
  };
  return cache;
}
