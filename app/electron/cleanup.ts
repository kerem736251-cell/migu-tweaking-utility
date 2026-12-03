// System cleanup. A scan lists exactly which files would be removed; deletion only touches files from
// that scan, re-checks that each path is still inside its category root and never follows links.
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { runPsJson, psJson, asArray } from './ps';
import { log } from './logger';
import type { CleanupCategoryId, CleanupScan } from '../shared/types';

const env = (k: string) => process.env[k] || '';
const LOCAL = () => env('LOCALAPPDATA');
const WIN = () => env('SystemRoot') || 'C:\\Windows';

type Cat = { id: CleanupCategoryId; admin: boolean; roots: () => string[]; filter?: (name: string) => boolean; minAgeMs?: number };

function browserCacheRoots(): string[] {
  const out: string[] = [];
  const chromium = [
    path.join(LOCAL(), 'Google', 'Chrome', 'User Data'),
    path.join(LOCAL(), 'Microsoft', 'Edge', 'User Data'),
    path.join(LOCAL(), 'BraveSoftware', 'Brave-Browser', 'User Data'),
    path.join(LOCAL(), 'Vivaldi', 'User Data'),
  ];
  for (const base of chromium) {
    if (!fs.existsSync(base)) continue;
    for (const prof of safeReaddir(base)) {
      if (!(prof === 'Default' || /^Profile \d+$/.test(prof))) continue;
      for (const c of ['Cache', 'Code Cache', 'GPUCache', path.join('Service Worker', 'CacheStorage')]) out.push(path.join(base, prof, c));
    }
    out.push(path.join(base, 'ShaderCache'), path.join(base, 'GrShaderCache'));
  }
  for (const opera of ['Opera Stable', 'Opera GX Stable']) {
    out.push(path.join(LOCAL(), 'Opera Software', opera, 'Cache'));
  }
  const ff = path.join(LOCAL(), 'Mozilla', 'Firefox', 'Profiles');
  for (const p of safeReaddir(ff)) out.push(path.join(ff, p, 'cache2'));
  return out;
}

const CATS: Cat[] = [
  { id: 'userTemp', admin: false, roots: () => [os.tmpdir()], minAgeMs: 3600_000 },
  { id: 'winTemp', admin: true, roots: () => [path.join(WIN(), 'Temp')], minAgeMs: 3600_000 },
  { id: 'wuCache', admin: true, roots: () => [path.join(WIN(), 'SoftwareDistribution', 'Download')] },
  { id: 'dxShader', admin: false, roots: () => [path.join(LOCAL(), 'D3DSCache')] },
  { id: 'nvShader', admin: false, roots: () => [
    path.join(LOCAL(), 'NVIDIA', 'DXCache'), path.join(LOCAL(), 'NVIDIA', 'GLCache'),
    path.join(LOCAL() + 'Low', 'NVIDIA', 'PerDriverVersion', 'DXCache'), path.join(LOCAL() + 'Low', 'NVIDIA', 'PerDriverVersion', 'GLCache'),
  ] },
  { id: 'amdShader', admin: false, roots: () => ['DxCache', 'DxcCache', 'GLCache', 'VkCache'].map((d) => path.join(LOCAL(), 'AMD', d)) },
  { id: 'thumbCache', admin: false, roots: () => [path.join(LOCAL(), 'Microsoft', 'Windows', 'Explorer')], filter: (n) => /^(thumbcache|iconcache)_.*\.db$/i.test(n) },
  { id: 'crashDumps', admin: false, roots: () => [path.join(LOCAL(), 'CrashDumps'), path.join(LOCAL(), 'Microsoft', 'Windows', 'WER')] },
  { id: 'winLogs', admin: true, roots: () => [
    path.join(WIN(), 'Logs', 'CBS'), path.join(WIN(), 'Logs', 'DISM'), path.join(WIN(), 'Logs', 'MoSetup'),
    path.join(env('ProgramData') || 'C:\\ProgramData', 'Microsoft', 'Windows', 'WER', 'ReportArchive'),
    path.join(env('ProgramData') || 'C:\\ProgramData', 'Microsoft', 'Windows', 'WER', 'ReportQueue'),
  ], filter: (n) => /\.(log|cab|etl|wer|dmp|txt|hdmp|mdmp|xml|csv)$/i.test(n) },
  { id: 'browserCache', admin: false, roots: browserCacheRoots },
];

function safeReaddir(p: string): string[] { try { return fs.readdirSync(p); } catch { return []; } }

type FileRec = { path: string; bytes: number };
const lastScan = new Map<CleanupCategoryId, { files: FileRec[]; roots: string[] }>();

function walk(root: string, cat: Cat, out: FileRec[], state: { partial: boolean }, depth = 0) {
  if (depth > 24) return;
  let entries: fs.Dirent[];
  try { entries = fs.readdirSync(root, { withFileTypes: true }); } catch { state.partial = true; return; }
  const now = Date.now();
  for (const e of entries) {
    const p = path.join(root, e.name);
    if (e.isSymbolicLink()) continue; // never follow links or junctions
    let st: fs.Stats;
    try { st = fs.lstatSync(p); } catch { state.partial = true; continue; }
    if (st.isSymbolicLink()) continue;
    if (st.isDirectory()) {
      // Reparse points (junctions) show up as directories with this attribute on Windows; lstat catches symlinks,
      // realpath check catches junctions.
      try { if (fs.realpathSync(p).toLowerCase() !== p.toLowerCase()) continue; } catch { continue; }
      walk(p, cat, out, state, depth + 1);
    } else if (st.isFile()) {
      if (cat.filter && !cat.filter(e.name)) continue;
      if (cat.minAgeMs && now - st.mtimeMs < cat.minAgeMs) continue;
      out.push({ path: p, bytes: st.size });
    }
  }
}

async function scanRecycleBin(): Promise<CleanupScan> {
  const r = asArray<any>(await runPsJson(`
$sh = New-Object -ComObject Shell.Application
$bin = $sh.NameSpace(10)
$res = @()
foreach ($i in $bin.Items()) { $res += @{ p = $i.Name; s = [int64]$i.Size } }
Out-Json $res`, { timeoutMs: 60_000 }));
  const files = r.map((x) => ({ path: String(x.p), bytes: Number(x.s) || 0 }));
  return {
    id: 'recycleBin', admin: false, partial: false, roots: ['Recycle Bin'],
    bytes: files.reduce((s, f) => s + f.bytes, 0), files: files.length, preview: files.slice(0, 200),
  };
}

async function scanDeliveryOptimization(): Promise<CleanupScan> {
  let bytes = 0;
  try {
    const r = await runPsJson<any>(`try { $s = Get-DeliveryOptimizationStatus -ErrorAction Stop | Measure-Object -Property FileSize -Sum; Out-Json @{ b = [int64]$s.Sum } } catch { Out-Json @{ b = 0 } }`);
    bytes = Number(r?.b ?? 0);
  } catch { /* not available */ }
  return { id: 'doCache', admin: true, partial: false, roots: ['Delivery Optimization'], bytes, files: 0, preview: [] };
}

export async function scan(ids: CleanupCategoryId[]): Promise<CleanupScan[]> {
  const out: CleanupScan[] = [];
  for (const id of ids) {
    if (id === 'recycleBin') { out.push(await scanRecycleBin()); continue; }
    if (id === 'doCache') { out.push(await scanDeliveryOptimization()); continue; }
    const cat = CATS.find((c) => c.id === id);
    if (!cat) continue;
    const roots = cat.roots().filter((r) => fs.existsSync(r));
    const files: FileRec[] = [];
    const state = { partial: false };
    for (const r of roots) walk(r, cat, files, state);
    files.sort((a, b) => b.bytes - a.bytes);
    lastScan.set(id, { files, roots });
    out.push({
      id, admin: cat.admin, partial: state.partial, roots,
      bytes: files.reduce((s, f) => s + f.bytes, 0), files: files.length, preview: files.slice(0, 200),
    });
  }
  return out;
}

const inside = (file: string, roots: string[]) => {
  const f = path.resolve(file).toLowerCase();
  return roots.some((r) => f.startsWith(path.resolve(r).toLowerCase() + path.sep));
};

function removeEmptyDirs(dir: string, keepRoot: boolean) {
  for (const e of safeReaddir(dir)) {
    const p = path.join(dir, e);
    try { if (fs.lstatSync(p).isDirectory()) removeEmptyDirs(p, false); } catch { /* ignore */ }
  }
  if (!keepRoot) { try { fs.rmdirSync(dir); } catch { /* not empty or locked */ } }
}

export async function clean(ids: CleanupCategoryId[]) {
  const results: { id: CleanupCategoryId; freedBytes: number; deleted: number; skipped: number; error?: string }[] = [];
  for (const id of ids) {
    try {
      if (id === 'recycleBin') {
        const before = await scanRecycleBin();
        await runPsJson(`Clear-RecycleBin -Force -ErrorAction SilentlyContinue; Out-Json $true`, { timeoutMs: 300_000 });
        results.push({ id, freedBytes: before.bytes, deleted: before.files, skipped: 0 });
        continue;
      }
      if (id === 'doCache') {
        const before = await scanDeliveryOptimization();
        await runPsJson(`Delete-DeliveryOptimizationCache -Force; Out-Json $true`, { elevated: true, timeoutMs: 300_000 });
        results.push({ id, freedBytes: before.bytes, deleted: 0, skipped: 0 });
        continue;
      }
      const cat = CATS.find((c) => c.id === id)!;
      const s = lastScan.get(id);
      if (!s) throw new Error('Scan first.');
      const files = s.files.filter((f) => inside(f.path, s.roots));
      let freed = 0, deleted = 0, skipped = 0;
      if (cat.admin) {
        const r = await runPsJson<any>(`
$roots = @(${psJson(s.roots)})
$files = @(${psJson(files.map((f) => f.path))})
$stopWu = ${id === 'wuCache' ? '$true' : '$false'}
if ($stopWu) { Stop-Service wuauserv -Force -ErrorAction SilentlyContinue; Stop-Service bits -Force -ErrorAction SilentlyContinue }
$freed = 0; $del = 0; $skip = 0
foreach ($f in $files) {
  $ok = $false
  foreach ($r in $roots) { if ($f.ToLower().StartsWith(($r.TrimEnd('\\') + '\\').ToLower())) { $ok = $true } }
  if (-not $ok) { $skip++; continue }
  try {
    $it = Get-Item -LiteralPath $f -Force -ErrorAction Stop
    if ($it.Attributes -band [IO.FileAttributes]::ReparsePoint) { $skip++; continue }
    $len = $it.Length; Remove-Item -LiteralPath $f -Force -ErrorAction Stop; $freed += $len; $del++
  } catch { $skip++ }
}
if ($stopWu) { Start-Service bits -ErrorAction SilentlyContinue; Start-Service wuauserv -ErrorAction SilentlyContinue }
Out-Json @{ freed = $freed; del = $del; skip = $skip }`, { elevated: true, timeoutMs: 900_000 });
        freed = Number(r.freed); deleted = Number(r.del); skipped = Number(r.skip);
      } else {
        for (const f of files) {
          try {
            const st = fs.lstatSync(f.path);
            if (!st.isFile()) { skipped++; continue; }
            fs.unlinkSync(f.path);
            freed += st.size; deleted++;
          } catch { skipped++; }
        }
      }
      if (!cat.filter) for (const r of s.roots) removeEmptyDirs(r, true);
      lastScan.delete(id);
      results.push({ id, freedBytes: freed, deleted, skipped });
    } catch (e: any) {
      results.push({ id, freedBytes: 0, deleted: 0, skipped: 0, error: e.message });
    }
  }
  const total = results.reduce((s, r) => s + r.freedBytes, 0);
  const failed = results.filter((r) => r.error);
  log(failed.length ? 'warning' : 'success', 'cleanup', `Cleanup freed ${(total / 1048576).toFixed(1)} MB (${results.map((r) => r.id).join(', ')})`, {
    key: 'log.cleanup', params: { mb: (total / 1048576).toFixed(1) },
    details: results.map((r) => `${r.id}: ${r.deleted} deleted, ${r.skipped} skipped${r.error ? ', error: ' + r.error : ''}`).join('; '),
  });
  return results;
}

/** Long-running Windows component store cleanup (DISM). */
export async function componentCleanup() {
  await runPsJson(`$o = & dism.exe /Online /Cleanup-Image /StartComponentCleanup /NoRestart 2>&1; if ($LASTEXITCODE -ne 0) { throw ($o -join ' ') }; Out-Json $true`, { elevated: true, timeoutMs: 3_600_000 });
  log('success', 'cleanup', 'Component store cleanup completed', { key: 'log.dismDone' });
}
