// Preinstalled apps (Appx), startup entries and optional Windows features.
import fs from 'node:fs';
import path from 'node:path';
import { shell } from 'electron';
import { runPsJson, psJson, psStr, asArray } from './ps';
import { paths } from './paths';
import { log } from './logger';

// ------------------------------------------------------------------ Appx

export type AppxApp = { name: string; fullName: string; familyName: string; version: string; publisher: string; installLocation: string; removed?: boolean };

export async function listApps(): Promise<AppxApp[]> {
  const r = await runPsJson(`
$list = Get-AppxPackage | Where-Object { -not $_.IsFramework -and -not $_.NonRemovable -and $_.SignatureKind -ne 'Developer' } |
  Select-Object Name, PackageFullName, PackageFamilyName, Version, Publisher, InstallLocation
Out-Json @($list)`, { timeoutMs: 60_000 });
  const installed = asArray<any>(r).map((p) => ({
    name: p.Name, fullName: p.PackageFullName, familyName: p.PackageFamilyName, version: String(p.Version ?? ''),
    publisher: String(p.Publisher ?? '').replace(/^CN=([^,]+).*$/, '$1'), installLocation: p.InstallLocation ?? '',
  }));
  // Also list apps this utility removed, so they can be restored.
  const removed: AppxApp[] = [];
  for (const f of fs.readdirSync(paths.appBackups())) {
    try {
      const b = JSON.parse(fs.readFileSync(path.join(paths.appBackups(), f), 'utf8')) as AppxApp;
      if (!installed.some((i) => i.name === b.name)) removed.push({ ...b, removed: true });
      else fs.rmSync(path.join(paths.appBackups(), f), { force: true });
    } catch { /* ignore */ }
  }
  return [...installed, ...removed].sort((a, b) => a.name.localeCompare(b.name));
}

export async function removeApps(apps: AppxApp[]) {
  const results: { name: string; ok: boolean; error?: string }[] = [];
  const r = asArray<any>(await runPsJson(`
$res = @()
foreach ($a in @(${psJson(apps.map((a) => a.fullName))})) {
  try { Remove-AppxPackage -Package $a; $res += @{ n = $a; ok = $true } } catch { $res += @{ n = $a; ok = $false; e = $_.Exception.Message } }
}
Out-Json $res`, { timeoutMs: 300_000 }));
  for (const app of apps) {
    const x = r.find((i) => i.n === app.fullName);
    const ok = !!x?.ok;
    if (ok) fs.writeFileSync(path.join(paths.appBackups(), app.name.replace(/[^a-z0-9_.-]/gi, '_') + '.json'), JSON.stringify(app));
    log(ok ? 'success' : 'error', 'apps', ok ? `Removed app ${app.name}` : `Could not remove ${app.name}`, { key: ok ? 'log.appRemoved' : 'log.appRemoveFailed', params: { name: app.name }, details: x?.e });
    results.push({ name: app.name, ok, error: x?.e });
  }
  return results;
}

/** Re-registers the app from its system copy; falls back to its Microsoft Store page. */
export async function restoreApp(app: AppxApp) {
  const r = await runPsJson<{ ok: boolean; e?: string }>(`
$manifest = $null
$loc = ${psStr(app.installLocation)}
if ($loc -and (Test-Path -LiteralPath (Join-Path $loc 'AppxManifest.xml'))) { $manifest = Join-Path $loc 'AppxManifest.xml' }
if (-not $manifest) {
  $cand = Get-ChildItem -LiteralPath "$env:ProgramFiles\\WindowsApps" -Directory -Filter (${psStr(app.name)} + '_*') -ErrorAction SilentlyContinue | Sort-Object Name -Descending | Select-Object -First 1
  if ($cand) { $manifest = Join-Path $cand.FullName 'AppxManifest.xml' }
}
if (-not $manifest) { Out-Json @{ ok = $false; e = 'nofiles' }; return }
try { Add-AppxPackage -DisableDevelopmentMode -Register $manifest; Out-Json @{ ok = $true } } catch { Out-Json @{ ok = $false; e = $_.Exception.Message } }`, { timeoutMs: 180_000 });
  if (r.ok) {
    fs.rmSync(path.join(paths.appBackups(), app.name.replace(/[^a-z0-9_.-]/gi, '_') + '.json'), { force: true });
    log('success', 'apps', `Restored app ${app.name}`, { key: 'log.appRestored', params: { name: app.name } });
    return { ok: true, store: false };
  }
  await shell.openExternal(`ms-windows-store://pdp/?PFN=${encodeURIComponent(app.familyName)}`);
  log('warning', 'apps', `Opened Microsoft Store to reinstall ${app.name}`, { key: 'log.appStore', params: { name: app.name }, details: r.e });
  return { ok: false, store: true };
}

// ------------------------------------------------------------------ Startup apps

export type StartupItem = {
  id: string; name: string; command: string; source: 'HKCU' | 'HKLM' | 'HKLM32' | 'UserFolder' | 'CommonFolder';
  enabled: boolean; admin: boolean;
};

const APPROVED = {
  HKCU: ['HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run', false],
  HKLM: ['HKLM:\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run', true],
  HKLM32: ['HKLM:\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run32', true],
  UserFolder: ['HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\StartupFolder', false],
  CommonFolder: ['HKLM:\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\StartupFolder', true],
} as const;

export async function listStartup(): Promise<StartupItem[]> {
  const r = asArray<any>(await runPsJson(`
$res = @()
function Approved($key, $name) {
  $v = (Get-ItemProperty -LiteralPath $key -Name $name -ErrorAction SilentlyContinue).$name
  if ($null -eq $v -or $v.Length -lt 1) { return $true }
  return (($v[0] % 2) -eq 0)
}
$runs = @(
  @('HKCU', 'HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Run', ${psStr(APPROVED.HKCU[0])}),
  @('HKLM', 'HKLM:\\Software\\Microsoft\\Windows\\CurrentVersion\\Run', ${psStr(APPROVED.HKLM[0])}),
  @('HKLM32', 'HKLM:\\Software\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run', ${psStr(APPROVED.HKLM32[0])})
)
foreach ($r in $runs) {
  $item = Get-Item -LiteralPath $r[1] -ErrorAction SilentlyContinue
  if (-not $item) { continue }
  foreach ($n in $item.GetValueNames()) {
    if (-not $n) { continue }
    $res += @{ name = $n; command = [string]$item.GetValue($n); source = $r[0]; enabled = (Approved $r[2] $n) }
  }
}
$folders = @(
  @('UserFolder', [Environment]::GetFolderPath('Startup'), ${psStr(APPROVED.UserFolder[0])}),
  @('CommonFolder', [Environment]::GetFolderPath('CommonStartup'), ${psStr(APPROVED.CommonFolder[0])})
)
foreach ($f in $folders) {
  if (-not (Test-Path -LiteralPath $f[1])) { continue }
  foreach ($file in Get-ChildItem -LiteralPath $f[1] -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne 'desktop.ini' }) {
    $res += @{ name = $file.Name; command = $file.FullName; source = $f[0]; enabled = (Approved $f[2] $file.Name) }
  }
}
Out-Json $res`));
  return r.map((x) => ({
    id: `${x.source}:${x.name}`, name: x.name, command: x.command, source: x.source, enabled: !!x.enabled,
    admin: APPROVED[x.source as keyof typeof APPROVED][1],
  }));
}

/** Same mechanism Task Manager uses: a StartupApproved flag, fully reversible, the entry itself is untouched. */
export async function setStartup(item: StartupItem, enabled: boolean) {
  const [key] = APPROVED[item.source];
  await runPsJson(`
$key = ${psStr(key)}
if (-not (Test-Path -LiteralPath $key)) { New-Item -Path $key -Force | Out-Null }
$bytes = New-Object byte[] 12
$bytes[0] = ${enabled ? 2 : 3}
${enabled ? '' : '[BitConverter]::GetBytes([DateTime]::Now.ToFileTime()).CopyTo($bytes, 4)'}
New-ItemProperty -LiteralPath $key -Name ${psStr(item.name)} -PropertyType Binary -Value $bytes -Force | Out-Null
Out-Json $true`, { elevated: item.admin });
  log('success', 'apps', `${enabled ? 'Enabled' : 'Disabled'} startup item ${item.name}`, { key: enabled ? 'log.startupEnabled' : 'log.startupDisabled', params: { name: item.name } });
}

// ------------------------------------------------------------------ Optional features

export type OptionalFeature = { name: string; caption: string; state: 'enabled' | 'disabled' | 'absent' | 'unknown' };

export async function listFeatures(): Promise<OptionalFeature[]> {
  const r = asArray<any>(await runPsJson(`Out-Json @(Get-CimInstance Win32_OptionalFeature | Select-Object Name, Caption, InstallState)`, { timeoutMs: 90_000 }));
  const st = (n: number): OptionalFeature['state'] => (n === 1 ? 'enabled' : n === 2 ? 'disabled' : n === 3 ? 'absent' : 'unknown');
  return r.map((f) => ({ name: f.Name, caption: f.Caption || f.Name, state: st(f.InstallState) }))
    .filter((f) => f.state !== 'absent')
    .sort((a, b) => a.caption.localeCompare(b.caption));
}

export async function setFeature(name: string, enabled: boolean) {
  const r = await runPsJson<{ restart: boolean }>(`
$r = ${enabled ? 'Enable' : 'Disable'}-WindowsOptionalFeature -Online -FeatureName ${psStr(name)} -NoRestart ${enabled ? '-All' : ''}
Out-Json @{ restart = [bool]$r.RestartNeeded }`, { elevated: true, timeoutMs: 600_000 });
  log('success', 'apps', `${enabled ? 'Enabled' : 'Disabled'} Windows feature ${name}`, { key: enabled ? 'log.featureEnabled' : 'log.featureDisabled', params: { name } });
  return r;
}
