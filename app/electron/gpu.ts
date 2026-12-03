// NVIDIA support: live GPU data from nvidia-smi and driver profile (DRS) settings through
// NVIDIA Profile Inspector (MIT licensed, downloaded from its official GitHub releases on first use).
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { execFile } from 'node:child_process';
import { paths } from './paths';
import { runPsJson, psStr } from './ps';
import { log } from './logger';
import { getCatalog } from './api';
import type { NvidiaAction } from '../shared/types';

const SMI = path.join(process.env.SystemRoot || 'C:\\Windows', 'System32', 'nvidia-smi.exe');
const npiDir = () => path.join(paths.tools(), 'npi');
const stateFile = () => path.join(paths.root(), 'nvstate.json');

export type NvidiaLive = {
  name: string; driver: string; memoryTotalMb: number; maxGraphicsMhz: number; maxMemoryMhz: number;
  pcieGen: string; pcieWidth: string; temperatureC: number; powerLimitW: number; powerDrawW: number;
};

export function nvidiaSmi(): Promise<NvidiaLive[] | null> {
  if (!fs.existsSync(SMI)) return Promise.resolve(null);
  const fields = 'name,driver_version,memory.total,clocks.max.graphics,clocks.max.memory,pcie.link.gen.max,pcie.link.width.current,temperature.gpu,power.limit,power.draw';
  return new Promise((resolve) => {
    execFile(SMI, [`--query-gpu=${fields}`, '--format=csv,noheader,nounits'], { windowsHide: true, timeout: 15_000 }, (err, stdout) => {
      if (err) return resolve(null);
      const num = (s: string) => { const n = parseFloat(s); return Number.isFinite(n) ? n : 0; };
      resolve(stdout.trim().split(/\r?\n/).filter(Boolean).map((line) => {
        const c = line.split(',').map((x) => x.trim());
        return {
          name: c[0], driver: c[1], memoryTotalMb: num(c[2]), maxGraphicsMhz: num(c[3]), maxMemoryMhz: num(c[4]),
          pcieGen: c[5], pcieWidth: c[6], temperatureC: num(c[7]), powerLimitW: num(c[8]), powerDrawW: num(c[9]),
        };
      }));
    });
  });
}

// ------------------------------------------------------------------ NVIDIA Profile Inspector

function findNpiExe(): string | null {
  const dir = npiDir();
  if (!fs.existsSync(dir)) return null;
  const walk = (d: string): string | null => {
    for (const e of fs.readdirSync(d, { withFileTypes: true })) {
      const p = path.join(d, e.name);
      if (e.isDirectory()) { const r = walk(p); if (r) return r; }
      else if (/^nvidiaProfileInspector\.exe$/i.test(e.name)) return p;
    }
    return null;
  };
  return walk(dir);
}

export const npiInstalled = () => !!findNpiExe();

export async function installNpi(): Promise<void> {
  const cfg = getCatalog()?.tools?.npi;
  const api = cfg?.releasesApi ?? 'https://api.github.com/repos/Orbmu2k/nvidiaProfileInspector/releases/latest';
  let url = cfg?.url;
  let expected = cfg?.sha256?.toLowerCase();
  if (!url) {
    const rel: any = await (await fetch(api, { headers: { Accept: 'application/vnd.github+json', 'User-Agent': 'MiguTweakingUtility' } })).json();
    const asset = (rel.assets ?? []).find((a: any) => /\.zip$/i.test(a.name));
    if (!asset) throw new Error('No downloadable NVIDIA Profile Inspector release found.');
    url = asset.browser_download_url as string;
    if (!expected && typeof asset.digest === 'string' && asset.digest.startsWith('sha256:')) expected = asset.digest.slice(7).toLowerCase();
  }
  const res = await fetch(url!, { headers: { 'User-Agent': 'MiguTweakingUtility' } });
  if (!res.ok) throw new Error(`Download failed (${res.status})`);
  const buf = Buffer.from(await res.arrayBuffer());
  const hash = crypto.createHash('sha256').update(buf).digest('hex');
  if (expected && hash !== expected) throw new Error('NVIDIA Profile Inspector failed integrity verification.');
  const zip = path.join(paths.tools(), 'npi.zip');
  fs.writeFileSync(zip, buf);
  fs.rmSync(npiDir(), { recursive: true, force: true });
  await runPsJson(`Expand-Archive -LiteralPath ${psStr(zip)} -DestinationPath ${psStr(npiDir())} -Force; Out-Json $true`);
  fs.rmSync(zip, { force: true });
  if (!findNpiExe()) throw new Error('NVIDIA Profile Inspector was not found in the downloaded archive.');
  log('success', 'gpu', `Installed NVIDIA Profile Inspector (sha256 ${hash.slice(0, 16)}…${expected ? ', verified' : ''})`, { key: 'log.npiInstalled' });
}

/** Runs NPI. Start-Process uses ShellExecute, so Windows shows UAC itself if NPI requires admin. */
async function runNpi(args: string[]) {
  const exe = findNpiExe();
  if (!exe) throw new Error('NVIDIA Profile Inspector is not installed.');
  const argList = args.map((a) => psStr(a.includes(' ') ? `"${a}"` : a)).join(',');
  const r = await runPsJson<{ code: number }>(`
$p = Start-Process -FilePath ${psStr(exe)} -WorkingDirectory ${psStr(path.dirname(exe))} -ArgumentList @(${argList}) -Wait -PassThru -WindowStyle Hidden
Out-Json @{ code = $p.ExitCode }`, { timeoutMs: 120_000 });
  return { exe, code: r.code };
}

type NipSetting = { id: number; value: number; type: string; raw: string };

function readNip(file: string): string {
  const buf = fs.readFileSync(file);
  if (buf[0] === 0xff && buf[1] === 0xfe) return buf.subarray(2).toString('utf16le');
  if (buf[0] === 0xef && buf[1] === 0xbb) return buf.subarray(3).toString('utf8');
  return buf.toString('utf8');
}

function parseBaseProfile(xml: string): NipSetting[] {
  const profiles = xml.split(/<Profile>/).slice(1);
  const base = profiles.find((p) => /<ProfileName>\s*Base Profile\s*<\/ProfileName>/i.test(p));
  if (!base) return [];
  const out: NipSetting[] = [];
  for (const m of base.matchAll(/<ProfileSetting>([\s\S]*?)<\/ProfileSetting>/g)) {
    const g = (tag: string) => m[1].match(new RegExp(`<${tag}>([\\s\\S]*?)</${tag}>`))?.[1]?.trim() ?? '';
    out.push({ id: Number(g('SettingID')), value: Number(g('SettingValue')), type: g('ValueType') || 'Dword', raw: m[0] });
  }
  return out;
}

/** Exports all customized profiles, keeps a backup copy and returns the Base Profile settings. */
async function exportBase(): Promise<Map<number, NipSetting>> {
  const exe = findNpiExe();
  if (!exe) throw new Error('NVIDIA Profile Inspector is not installed.');
  const dir = path.dirname(exe);
  const before = new Set(fs.readdirSync(dir));
  await runNpi(['-exportCustomized']);
  const created = fs.readdirSync(dir).filter((f) => f.toLowerCase().endsWith('.nip') && !before.has(f));
  if (!created.length) throw new Error('NVIDIA Profile Inspector did not export the driver profile.');
  const file = path.join(dir, created.sort().pop()!);
  const backup = path.join(paths.nvBackups(), `drs-${new Date().toISOString().replace(/[:.]/g, '-')}.nip`);
  fs.renameSync(file, backup);
  const map = new Map(parseBaseProfile(readNip(backup)).map((s) => [s.id, s] as const));
  fs.writeFileSync(stateFile(), JSON.stringify({ ts: Date.now(), values: Object.fromEntries([...map].map(([k, v]) => [k, v.value])) }));
  // Keep the 20 newest DRS backups.
  const all = fs.readdirSync(paths.nvBackups()).filter((f) => f.startsWith('drs-')).sort();
  for (const f of all.slice(0, Math.max(0, all.length - 20))) fs.rmSync(path.join(paths.nvBackups(), f), { force: true });
  return map;
}

export function nvCachedState(): Record<number, number> | null {
  try { return JSON.parse(fs.readFileSync(stateFile(), 'utf8')).values; } catch { return null; }
}

export async function nvRefreshState() {
  await exportBase();
  log('info', 'gpu', 'Read NVIDIA driver profile', { key: 'log.nvRead' });
  return nvCachedState();
}

async function importBase(settings: Map<number, NipSetting>) {
  const body = [...settings.values()].map((s) => s.raw).join('\n');
  const xml = `<?xml version="1.0" encoding="utf-16"?>
<ArrayOfProfile>
  <Profile>
    <ProfileName>Base Profile</ProfileName>
    <Executeables />
    <Settings>
${body}
    </Settings>
  </Profile>
</ArrayOfProfile>`;
  const file = path.join(paths.work(), `migu-${Date.now()}.nip`);
  fs.writeFileSync(file, Buffer.concat([Buffer.from([0xff, 0xfe]), Buffer.from(xml, 'utf16le')]));
  try { await runNpi(['-silentImport', file]); } finally { fs.rmSync(file, { force: true }); }
}

const settingXml = (id: number, value: number) => `      <ProfileSetting>
        <SettingNameInfo> </SettingNameInfo>
        <SettingID>${id >>> 0}</SettingID>
        <SettingValue>${value >>> 0}</SettingValue>
        <ValueType>Dword</ValueType>
      </ProfileSetting>`;

async function writeSettings(changes: { settingId: number; value: number }[]) {
  const current = await exportBase();
  for (const c of changes) current.set(c.settingId, { id: c.settingId, value: c.value, type: 'Dword', raw: settingXml(c.settingId, c.value) });
  await importBase(current);
  const after = await exportBase();
  const failed = changes.filter((c) => (after.get(c.settingId)?.value ?? NaN) !== (c.value >>> 0));
  return { failed };
}

/** Applies settings and returns each setting's previous value (null = was not customized). */
export async function nvApplySettings(actions: NvidiaAction[]): Promise<Record<number, number | null>> {
  if (!npiInstalled()) await installNpi();
  const current = await exportBase();
  const prev: Record<number, number | null> = {};
  for (const a of actions) prev[a.settingId] = current.get(a.settingId)?.value ?? null;
  const { failed } = await writeSettings(actions.map((a) => ({ settingId: a.settingId, value: a.value })));
  // A value equal to the driver default may legitimately not appear as "customized".
  const realFails = failed.filter((f) => actions.find((a) => a.settingId === f.settingId)?.defaultValue !== f.value);
  if (realFails.length) throw new Error(`Driver did not accept setting(s): ${realFails.map((f) => '0x' + f.settingId.toString(16)).join(', ')}`);
  return prev;
}

export async function nvRestoreSettings(items: { settingId: number; value: number }[]) {
  if (!npiInstalled()) await installNpi();
  await writeSettings(items);
}
