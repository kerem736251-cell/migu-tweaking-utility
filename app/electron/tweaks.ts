import fs from 'node:fs';
import path from 'node:path';
import { paths } from './paths';
import { runPsJson, psJson, asArray } from './ps';
import { log } from './logger';
import { getSettings, pushHistory } from './store';
import { getCatalog } from './api';
import { nvApplySettings, nvRestoreSettings, nvCachedState } from './gpu';
import ENGINE from './engine.ps1';
import type { Tweak, TweakAction, TweakStatus, OpResult, NvidiaAction } from '../shared/types';

type Backup = { tweakId: string; appliedAt: number; actions: Record<number, any> };

const HIVES: Record<string, string> = {
  HKLM: 'HKEY_LOCAL_MACHINE', HKCU: 'HKEY_CURRENT_USER', HKCR: 'HKEY_CLASSES_ROOT', HKU: 'HKEY_USERS',
};
const normPath = (p: string) => {
  const [hive, ...rest] = p.replace(/\//g, '\\').split('\\');
  return [HIVES[hive.toUpperCase()] ?? hive.toUpperCase(), ...rest].join('\\');
};
const normalize = (a: TweakAction): TweakAction => (a.type === 'reg' ? { ...a, path: normPath(a.path) } : a);

export function needsAdmin(a: TweakAction): boolean {
  switch (a.type) {
    case 'reg': return !normPath(a.path).startsWith('HKEY_CURRENT_USER');
    case 'service': case 'task': case 'nvidia': return true;
    case 'ps': return a.admin;
  }
}

const backupFile = (id: string) => path.join(paths.backups(), id.replace(/[^a-z0-9_.-]/gi, '_') + '.json');
const readBackup = (id: string): Backup | null => {
  try { return JSON.parse(fs.readFileSync(backupFile(id), 'utf8')); } catch { return null; }
};
export const hasBackup = (id: string) => fs.existsSync(backupFile(id));

function unlocked(ids?: string[]): Tweak[] {
  const cat = getCatalog();
  if (!cat) throw new Error('Catalog not loaded. Please sign in again.');
  const list = cat.tweaks.filter((t) => t.actions && (!ids || ids.includes(t.id)));
  if (ids) {
    const missing = ids.filter((id) => !list.some((t) => t.id === id));
    if (missing.length) throw new Error(`Not permitted or unknown: ${missing.join(', ')}`);
  }
  return list;
}

// ------------------------------------------------------------------ detection

export async function detectTweaks(): Promise<Record<string, TweakStatus>> {
  const cat = getCatalog();
  if (!cat) return {};
  const out: Record<string, TweakStatus> = {};
  const items: { tweakId: string; idx: number; action: TweakAction }[] = [];
  for (const t of cat.tweaks) {
    if (!t.actions) { out[t.id] = 'locked'; continue; }
    t.actions.forEach((a, idx) => { if (a.type !== 'nvidia') items.push({ tweakId: t.id, idx, action: normalize(a) }); });
  }
  const res = items.length
    ? asArray<any>(await runPsJson(`${ENGINE}
$items = ${psJson(items)}
$res = @()
foreach ($it in $items) {
  try { $r = Test-Action $it.action; $res += @{ t = $it.tweakId; i = $it.idx; s = $r.state } }
  catch { $res += @{ t = $it.tweakId; i = $it.idx; s = 'error' } }
}
Out-Json $res`, { timeoutMs: 90_000 }))
    : [];
  const nv = nvCachedState();
  const states = new Map<string, string[]>();
  for (const r of res) states.set(r.t, [...(states.get(r.t) ?? []), r.s]);
  for (const t of cat.tweaks) {
    if (!t.actions) continue;
    const s = [...(states.get(t.id) ?? [])];
    for (const a of t.actions) {
      if (a.type !== 'nvidia') continue;
      if (!nv) s.push('unknown');
      else s.push((nv[a.settingId] ?? a.defaultValue) === a.value ? 'applied' : 'not_applied');
    }
    const relevant = s.filter((x) => x !== 'na');
    if (!relevant.length) out[t.id] = 'unavailable';
    else if (relevant.includes('unknown') || relevant.includes('error')) out[t.id] = 'unknown';
    else if (relevant.every((x) => x === 'applied')) out[t.id] = 'applied';
    else if (relevant.every((x) => x === 'not_applied')) out[t.id] = 'not_applied';
    else out[t.id] = 'partial';
  }
  return out;
}

// ------------------------------------------------------------------ restore point

let lastRestorePoint = 0;
const RESTORE_POINT_PS = `
$__rp = 'skipped'
try {
  $k = 'HKLM:\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\SystemRestore'
  $old = (Get-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue).SystemRestorePointCreationFrequency
  New-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -PropertyType DWord -Value 0 -Force | Out-Null
  try { Checkpoint-Computer -Description 'Migu Tweaking Utility' -RestorePointType MODIFY_SETTINGS -WarningAction Stop; $__rp = 'created' }
  finally {
    if ($null -eq $old) { Remove-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue }
    else { New-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -PropertyType DWord -Value $old -Force | Out-Null }
  }
} catch { $__rp = 'failed: ' + $_.Exception.Message }
`;

async function maybeRestorePointPs(): Promise<string> {
  if (!getSettings().createRestorePoint) return '$__rp = "disabled"';
  if (Date.now() - lastRestorePoint < 30 * 60_000) return '$__rp = "recent"';
  return RESTORE_POINT_PS;
}

/** Creates a restore point on its own (used before driver installs and BIOS imports). */
export async function createRestorePoint(): Promise<{ ok: boolean; message: string }> {
  const r = await runPsJson<{ rp: string }>(`${RESTORE_POINT_PS}\nOut-Json @{ rp = $__rp }`, { elevated: true, timeoutMs: 180_000 });
  const ok = r.rp === 'created';
  if (ok) lastRestorePoint = Date.now();
  log(ok ? 'success' : 'warning', 'system', ok ? 'System restore point created' : `Restore point not created: ${r.rp}`, { key: ok ? 'log.restorePoint' : 'log.restorePointFailed' });
  return { ok, message: r.rp };
}

// ------------------------------------------------------------------ apply / revert

type Item = { tweakId: string; idx: number; action: TweakAction; prev?: any };

async function runBatch(mode: 'apply' | 'revert', items: Item[], elevated: boolean, withRestorePoint: boolean) {
  if (!items.length) return { results: [] as any[], rp: 'none' };
  const rp = withRestorePoint ? await maybeRestorePointPs() : '$__rp = "none"';
  const body = mode === 'apply'
    ? `
$items = @(${psJson(items)})
$res = @()
foreach ($g in ($items | Group-Object tweakId)) {
  $done = @()
  $failed = $null
  foreach ($it in $g.Group) {
    try { $prev = Invoke-Action $it.action; $done += @{ it = $it; prev = $prev } }
    catch { $failed = "$($it.action.type) #$($it.idx): $($_.Exception.Message)"; break }
  }
  if ($failed) {
    [array]::Reverse($done)
    foreach ($d in $done) { try { Restore-Action $d.it.action $d.prev } catch {} }
    $res += @{ tweakId = $g.Name; ok = $false; error = $failed }
  } else {
    $prevs = @{}
    foreach ($d in $done) { $prevs["$($d.it.idx)"] = $d.prev }
    $res += @{ tweakId = $g.Name; ok = $true; prev = $prevs }
  }
}`
    : `
$items = @(${psJson(items)})
$res = @()
foreach ($g in ($items | Group-Object tweakId)) {
  $err = $null
  $list = @($g.Group); [array]::Reverse($list)
  foreach ($it in $list) {
    try { Restore-Action $it.action $it.prev } catch { $err = "$($it.action.type) #$($it.idx): $($_.Exception.Message)" }
  }
  $res += @{ tweakId = $g.Name; ok = ($null -eq $err); error = $err }
}`;
  const out = await runPsJson<{ res: any; rp: string }>(`${ENGINE}\n${elevated ? rp : '$__rp = "none"'}\n${body}\nOut-Json @{ res = $res; rp = $__rp }`, { elevated, timeoutMs: 300_000 });
  if (out.rp === 'created') lastRestorePoint = Date.now();
  else if (out.rp?.startsWith('failed')) log('warning', 'system', `Restore point not created: ${out.rp}`, { key: 'log.restorePointFailed' });
  return { results: asArray<any>(out.res), rp: out.rp };
}

export async function applyTweaks(ids: string[]): Promise<OpResult[]> {
  const tweaks = unlocked(ids);
  const userItems: Item[] = [], adminItems: Item[] = [], nvItems: { tweakId: string; idx: number; action: NvidiaAction }[] = [];
  for (const t of tweaks) t.actions!.forEach((a, idx) => {
    if (a.type === 'nvidia') nvItems.push({ tweakId: t.id, idx, action: a });
    else (needsAdmin(a) ? adminItems : userItems).push({ tweakId: t.id, idx, action: normalize(a) });
  });

  const merged = new Map<string, { ok: boolean; error?: string; prev: Record<string, any> }>();
  const take = (r: any, prefix = '') => {
    const cur = merged.get(r.tweakId) ?? { ok: true, prev: {} };
    if (!r.ok) { cur.ok = false; cur.error = (cur.error ? cur.error + '; ' : '') + prefix + r.error; }
    for (const [k, v] of Object.entries(r.prev ?? {})) cur.prev[k] = v;
    merged.set(r.tweakId, cur);
  };

  (await runBatch('apply', adminItems, true, true)).results.forEach((r) => take(r));
  (await runBatch('apply', userItems, false, false)).results.forEach((r) => take(r));
  if (nvItems.length) {
    try {
      const prev = await nvApplySettings(nvItems.map((n) => n.action));
      for (const n of nvItems) take({ tweakId: n.tweakId, ok: true, prev: { [n.idx]: { nv: prev[n.action.settingId] ?? null } } });
    } catch (e: any) {
      for (const n of nvItems) take({ tweakId: n.tweakId, ok: false, error: e.message }, 'NVIDIA: ');
    }
  }

  const results: OpResult[] = [];
  for (const t of tweaks) {
    const m = merged.get(t.id) ?? { ok: true, prev: {} };
    if (m.ok) {
      const existing = readBackup(t.id);
      const backup: Backup = { tweakId: t.id, appliedAt: Date.now(), actions: { ...m.prev, ...(existing?.actions ?? {}) } };
      fs.writeFileSync(backupFile(t.id), JSON.stringify(backup, null, 2));
      log('success', 'tweak_apply', `Applied tweak "${t.title.en}"`, { key: 'log.tweakApplied', params: { id: t.id, name: t.title.en } });
    } else {
      log('error', 'tweak_apply', `Failed to apply "${t.title.en}"`, { key: 'log.tweakApplyFailed', params: { id: t.id }, details: m.error });
    }
    results.push({ id: t.id, ok: m.ok, error: m.error, restart: m.ok ? t.requiresRestart : undefined });
  }
  pushHistory(results.filter((r) => r.ok).map((r) => ({ id: r.id, action: 'apply' as const, ts: Date.now() })));
  await maybeRestartExplorer(tweaks.filter((t, i) => results[i].ok));
  return results;
}

export async function revertTweaks(ids: string[]): Promise<OpResult[]> {
  const tweaks = unlocked(ids);
  const userItems: Item[] = [], adminItems: Item[] = [], nvItems: { tweakId: string; action: NvidiaAction; prev: number | null | undefined }[] = [];
  for (const t of tweaks) {
    const b = readBackup(t.id);
    t.actions!.forEach((a, idx) => {
      const prev = b?.actions?.[idx];
      if (a.type === 'nvidia') nvItems.push({ tweakId: t.id, action: a, prev: prev ? prev.nv : undefined });
      else (needsAdmin(a) ? adminItems : userItems).push({ tweakId: t.id, idx, action: normalize(a), prev: prev ?? null });
    });
  }
  const errors = new Map<string, string>();
  const take = (r: any) => { if (!r.ok) errors.set(r.tweakId, (errors.get(r.tweakId) ? errors.get(r.tweakId) + '; ' : '') + r.error); };
  (await runBatch('revert', adminItems, true, false)).results.forEach(take);
  (await runBatch('revert', userItems, false, false)).results.forEach(take);
  if (nvItems.length) {
    try { await nvRestoreSettings(nvItems.map((n) => ({ settingId: n.action.settingId, value: n.prev ?? n.action.defaultValue }))); }
    catch (e: any) { for (const n of nvItems) errors.set(n.tweakId, 'NVIDIA: ' + e.message); }
  }
  const results: OpResult[] = tweaks.map((t) => {
    const err = errors.get(t.id);
    if (!err) {
      fs.rmSync(backupFile(t.id), { force: true });
      log('success', 'tweak_revert', `Reverted tweak "${t.title.en}"`, { key: 'log.tweakReverted', params: { id: t.id, name: t.title.en } });
    } else {
      log('error', 'tweak_revert', `Failed to revert "${t.title.en}"`, { key: 'log.tweakRevertFailed', params: { id: t.id }, details: err });
    }
    return { id: t.id, ok: !err, error: err, restart: err ? undefined : t.requiresRestart };
  });
  pushHistory(results.filter((r) => r.ok).map((r) => ({ id: r.id, action: 'revert' as const, ts: Date.now() })));
  await maybeRestartExplorer(tweaks.filter((t, i) => results[i].ok));
  return results;
}

async function maybeRestartExplorer(tweaks: Tweak[]) {
  if (!tweaks.some((t) => t.requiresRestart === 'explorer')) return;
  try {
    await runPsJson(`Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 800; if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe }; Out-Json $true`);
  } catch { /* the change still applies on next sign-in */ }
}
