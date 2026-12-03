// BIOS settings through AMI SCEWIN (SCE for Windows). SCEWIN is proprietary AMI software, so the user
// points the app at their own copy (SCEWIN_64.exe plus its driver files). The app exports the BIOS setup
// variables, shows them, writes only the settings the user changes and verifies them by exporting again.
import fs from 'node:fs';
import path from 'node:path';
import { dialog, BrowserWindow } from 'electron';
import { paths } from './paths';
import { runPsJson, psStr } from './ps';
import { log } from './logger';

export type BiosOption = { value: string; label: string; current: boolean };
export type BiosSetting = {
  index: number; question: string; help: string; token: string; offset: string; width: string;
  biosDefault: string; options: BiosOption[]; numeric?: { value: string };
};
export type BiosDump = { file: string; readAt: number; settings: BiosSetting[]; header: string; crc: string };

const cfgFile = () => path.join(paths.bios(), 'config.json');
const getCfg = (): { scewinDir?: string } => { try { return JSON.parse(fs.readFileSync(cfgFile(), 'utf8')); } catch { return {}; } };
const setCfg = (c: { scewinDir?: string }) => fs.writeFileSync(cfgFile(), JSON.stringify(c));

export function scewinStatus() {
  const dir = getCfg().scewinDir;
  const exe = dir ? path.join(dir, 'SCEWIN_64.exe') : '';
  const ok = !!dir && fs.existsSync(exe);
  const drivers = ok ? ['amifldrv64.sys', 'amigendrv64.sys'].filter((d) => fs.existsSync(path.join(dir!, d))) : [];
  return { configured: ok, dir: ok ? dir : null, drivers, backups: listBackups() };
}

export async function chooseScewin(win: BrowserWindow) {
  const r = await dialog.showOpenDialog(win, {
    title: 'SCEWIN_64.exe', properties: ['openFile'], filters: [{ name: 'SCEWIN', extensions: ['exe'] }],
  });
  if (r.canceled || !r.filePaths[0]) return scewinStatus();
  if (!/^SCEWIN_64\.exe$/i.test(path.basename(r.filePaths[0]))) throw new Error('Please select SCEWIN_64.exe.');
  setCfg({ scewinDir: path.dirname(r.filePaths[0]) });
  log('info', 'bios', `SCEWIN location set to ${path.dirname(r.filePaths[0])}`, { key: 'log.scewinSet' });
  return scewinStatus();
}

function listBackups() {
  return fs.readdirSync(paths.bios()).filter((f) => /^nvram-.*\.txt$/.test(f)).sort().reverse()
    .map((f) => ({ file: f, ts: fs.statSync(path.join(paths.bios(), f)).mtimeMs, original: f.includes('-original') }));
}

// ------------------------------------------------------------------ parsing

function parse(text: string): { header: string; blocks: string[] } {
  const lines = text.replace(/\r\n/g, '\n').split('\n');
  const first = lines.findIndex((l) => /^\s*Setup Question\s*=/.test(l));
  const header = (first < 0 ? lines : lines.slice(0, first)).join('\n');
  const blocks: string[] = [];
  let cur: string[] = [];
  for (const l of first < 0 ? [] : lines.slice(first)) {
    if (/^\s*Setup Question\s*=/.test(l) && cur.length) { blocks.push(cur.join('\n')); cur = []; }
    cur.push(l);
  }
  if (cur.length) blocks.push(cur.join('\n'));
  return { header, blocks };
}

const field = (block: string, name: string) =>
  block.match(new RegExp(`^\\s*${name}\\s*=\\s*(.*?)\\s*(//.*)?$`, 'm'))?.[1]?.trim() ?? '';

function parseBlock(block: string, index: number): BiosSetting {
  const options: BiosOption[] = [];
  const lines = block.split('\n');
  const optStart = lines.findIndex((l) => /^\s*Options\s*=/.test(l));
  if (optStart >= 0) {
    for (let i = optStart; i < lines.length; i++) {
      const line = i === optStart ? lines[i].replace(/^\s*Options\s*=/, '') : lines[i];
      const m = line.match(/^\s*(\*?)\[([0-9A-Fa-f]+)\]\s*(.*?)\s*(\/\/.*)?$/);
      if (!m) { if (i > optStart) break; continue; }
      options.push({ current: m[1] === '*', value: m[2], label: m[3] });
    }
  }
  const valueLine = block.match(/^\s*Value\s*=\s*<([^>]*)>/m);
  return {
    index, question: field(block, 'Setup Question'), help: field(block, 'Help String'), token: field(block, 'Token'),
    offset: field(block, 'Offset'), width: field(block, 'Width'), biosDefault: field(block, 'BIOS Default'),
    options, numeric: valueLine ? { value: valueLine[1] } : undefined,
  };
}

let lastDump: { dump: BiosDump; blocks: string[] } | null = null;

function loadDump(file: string): BiosDump {
  const text = fs.readFileSync(file, 'latin1');
  const { header, blocks } = parse(text);
  const settings = blocks.map(parseBlock).filter((s) => s.question);
  const crc = header.match(/HIICrc32\s*=\s*(\S+)/i)?.[1] ?? '';
  const dump = { file: path.basename(file), readAt: fs.statSync(file).mtimeMs, settings, header, crc };
  lastDump = { dump, blocks };
  return dump;
}

// ------------------------------------------------------------------ SCEWIN runs

function scewinScript(steps: string) {
  const dir = getCfg().scewinDir;
  if (!dir || !fs.existsSync(path.join(dir, 'SCEWIN_64.exe'))) throw new Error('SCEWIN is not configured.');
  return `
Set-Location -LiteralPath ${psStr(dir)}
function Run-Sce([string[]]$a) { $o = & .\\SCEWIN_64.exe @a 2>&1 | Out-String; return @{ code = $LASTEXITCODE; out = $o } }
${steps}`;
}

const sceFailed = (r: { code: number; out: string }) => r.code !== 0;

export async function readBios(): Promise<BiosDump> {
  const ts = new Date().toISOString().replace(/[:.]/g, '-');
  const hasOriginal = listBackups().some((b) => b.original);
  const file = path.join(paths.bios(), `nvram-${ts}${hasOriginal ? '' : '-original'}.txt`);
  const r = await runPsJson<{ code: number; out: string }>(scewinScript(`
$r = Run-Sce @('/o', '/s', ${psStr(file)})
Out-Json $r`), { elevated: true, timeoutMs: 180_000 });
  if (!fs.existsSync(file) || fs.statSync(file).size < 100) {
    log('error', 'bios', 'SCEWIN could not export BIOS settings', { key: 'log.biosReadFailed', details: r.out?.trim() });
    throw new Error(`SCEWIN could not read this BIOS. ${r.out?.trim().split('\n').slice(-3).join(' ') ?? ''}`);
  }
  const dump = loadDump(file);
  // Keep the original export plus the 15 newest.
  const backups = listBackups().filter((b) => !b.original);
  for (const b of backups.slice(15)) fs.rmSync(path.join(paths.bios(), b.file), { force: true });
  log('success', 'bios', `Read ${dump.settings.length} BIOS settings`, { key: 'log.biosRead', params: { n: dump.settings.length } });
  return dump;
}

export function cachedBios(): BiosDump | null {
  if (lastDump) return lastDump.dump;
  const b = listBackups()[0];
  return b ? loadDump(path.join(paths.bios(), b.file)) : null;
}

export type BiosChange = { index: number; option?: string; numeric?: string };

/** Writes only the changed settings (header kept for SCEWIN's HII CRC check), then verifies by re-export. */
export async function applyBios(changes: BiosChange[]) {
  if (!lastDump) throw new Error('Read the BIOS settings first.');
  const { dump, blocks } = lastDump;
  const out: string[] = [];
  for (const c of changes) {
    const s = dump.settings.find((x) => x.index === c.index);
    if (!s) throw new Error(`Unknown setting #${c.index}`);
    let b = blocks[c.index];
    if (c.option !== undefined) {
      if (!s.options.some((o) => o.value === c.option)) throw new Error(`Invalid option for ${s.question}`);
      b = b.replace(/\*\[/g, '[').replace(new RegExp(`\\[${c.option}\\]`), `*[${c.option}]`);
    } else if (c.numeric !== undefined && s.numeric) {
      if (!/^[0-9A-Fa-fx]+$/.test(c.numeric)) throw new Error(`Invalid value for ${s.question}`);
      b = b.replace(/(^\s*Value\s*=\s*<)[^>]*(>)/m, `$1${c.numeric}$2`);
    }
    out.push(b);
  }
  const ts = new Date().toISOString().replace(/[:.]/g, '-');
  const importFile = path.join(paths.bios(), `import-${ts}.txt`);
  const verifyFile = path.join(paths.bios(), `nvram-${ts}.txt`);
  fs.writeFileSync(importFile, dump.header.replace(/\n/g, '\r\n') + '\r\n' + out.join('\r\n\r\n').replace(/\r?\n/g, '\r\n') + '\r\n', 'latin1');
  const r = await runPsJson<{ imp: { code: number; out: string }; exp: { code: number; out: string } }>(scewinScript(`
$imp = Run-Sce @('/i', '/s', ${psStr(importFile)})
$exp = Run-Sce @('/o', '/s', ${psStr(verifyFile)})
Out-Json @{ imp = $imp; exp = $exp }`), { elevated: true, timeoutMs: 300_000 });
  fs.rmSync(importFile, { force: true });
  if (!fs.existsSync(verifyFile)) throw new Error('SCEWIN did not confirm the changes.');
  const before = new Map(dump.settings.map((s) => [s.index, s]));
  const after = loadDump(verifyFile);
  const results = changes.map((c) => {
    const s = after.settings.find((x) => x.index === c.index);
    const ok = c.option !== undefined ? s?.options.find((o) => o.current)?.value === c.option : s?.numeric?.value === c.numeric;
    return { index: c.index, question: before.get(c.index)?.question ?? '', ok: !!ok };
  });
  // The re-export is the source of truth; SCEWIN's exit code alone is not reliable across versions.
  const allOk = results.every((x) => x.ok);
  log(allOk ? 'success' : 'error', 'bios', `${allOk ? 'Applied' : 'Problem applying'} ${changes.length} BIOS setting(s); restart required`, {
    key: allOk ? 'log.biosApplied' : 'log.biosApplyFailed', params: { n: changes.length },
    details: results.map((x) => `${x.question}: ${x.ok ? 'ok' : 'not confirmed'}`).join('; ') + (sceFailed(r.imp) ? ' | ' + r.imp.out.trim() : ''),
  });
  return { ok: allOk, results, dump: after, output: r.imp.out };
}

/** Re-imports a complete earlier export. */
export async function restoreBios(file: string) {
  const src = path.join(paths.bios(), path.basename(file));
  if (!fs.existsSync(src)) throw new Error('Backup not found.');
  const ts = new Date().toISOString().replace(/[:.]/g, '-');
  const verifyFile = path.join(paths.bios(), `nvram-${ts}.txt`);
  const r = await runPsJson<{ imp: { code: number; out: string } }>(scewinScript(`
$imp = Run-Sce @('/i', '/s', ${psStr(src)})
$exp = Run-Sce @('/o', '/s', ${psStr(verifyFile)})
Out-Json @{ imp = $imp }`), { elevated: true, timeoutMs: 300_000 });
  const ok = !sceFailed(r.imp);
  log(ok ? 'success' : 'error', 'bios', `${ok ? 'Restored' : 'Failed to restore'} BIOS settings from ${path.basename(file)}`, { key: ok ? 'log.biosRestored' : 'log.biosRestoreFailed', details: r.imp.out.trim() });
  return { ok, dump: fs.existsSync(verifyFile) ? loadDump(verifyFile) : cachedBios(), output: r.imp.out };
}
