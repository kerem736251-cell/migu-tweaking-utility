import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { paths } from './paths';

const PS = path.join(process.env.SystemRoot || 'C:\\Windows', 'System32', 'WindowsPowerShell', 'v1.0', 'powershell.exe');

export class ElevationCancelled extends Error {
  code = 'ELEVATION_CANCELLED';
  constructor() { super('Administrator permission was declined.'); }
}

const PRELUDE = `
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
`;

/** Encodes a JS value so a script can read it back without any quoting issues. */
export function psJson(value: unknown): string {
  const b64 = Buffer.from(JSON.stringify(value), 'utf8').toString('base64');
  return `([System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('${b64}')) | ConvertFrom-Json)`;
}

/** Escapes a string for a single-quoted PowerShell literal. */
export const psStr = (s: string) => `'${String(s).replace(/'/g, "''")}'`;

function spawnPs(args: string[], timeoutMs: number): Promise<{ code: number; stdout: string; stderr: string }> {
  return new Promise((resolve, reject) => {
    const child = spawn(PS, ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', ...args], { windowsHide: true });
    let stdout = '';
    let stderr = '';
    child.stdout.on('data', (d) => (stdout += d.toString('utf8')));
    child.stderr.on('data', (d) => (stderr += d.toString('utf8')));
    const timer = setTimeout(() => { child.kill(); reject(new Error(`PowerShell timed out after ${timeoutMs / 1000}s`)); }, timeoutMs);
    child.on('error', (e) => { clearTimeout(timer); reject(e); });
    child.on('close', (code) => { clearTimeout(timer); resolve({ code: code ?? -1, stdout, stderr }); });
  });
}

function tempScript(body: string) {
  const dir = fs.mkdtempSync(path.join(paths.work(), 'ps-'));
  const file = path.join(dir, 'run.ps1');
  // UTF-8 with BOM so Windows PowerShell 5.1 reads non-ASCII text correctly.
  fs.writeFileSync(file, '\ufeff' + body, 'utf8');
  return { dir, file };
}

/**
 * Runs a script that ends by writing a JSON value with `Out-Json`. Returns the parsed value.
 * Runs elevated (UAC prompt) when `elevated` is set and the app is not already admin.
 */
export async function runPsJson<T = any>(body: string, opts: { elevated?: boolean; timeoutMs?: number } = {}): Promise<T> {
  const timeoutMs = opts.timeoutMs ?? 120_000;
  const outName = 'out-' + crypto.randomBytes(6).toString('hex') + '.json';
  const needsUac = opts.elevated && !(await isAdmin());
  const { dir, file } = tempScript(`${PRELUDE}
$__out = Join-Path $PSScriptRoot '${outName}'
function Out-Json($v) { $j = ConvertTo-Json -InputObject $v -Depth 12 -Compress; [System.IO.File]::WriteAllText($__out, $j, (New-Object System.Text.UTF8Encoding $false)) }
try {
${body}
} catch {
  Out-Json @{ __error = $_.Exception.Message }
}
`);
  try {
    if (needsUac) {
      const launcher = `$p = Start-Process -FilePath ${psStr(PS)} -Verb RunAs -WindowStyle Hidden -Wait -PassThru -ArgumentList @('-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-File', ${psStr('"' + file + '"')}); exit $p.ExitCode`;
      const r = await spawnPs(['-Command', launcher], timeoutMs);
      if (/cancel|abgebrochen/i.test(r.stderr)) throw new ElevationCancelled();
    } else {
      const r = await spawnPs(['-File', file], timeoutMs);
      if (r.code !== 0 && !fs.existsSync(path.join(dir, outName))) throw new Error(r.stderr.trim() || `PowerShell exited with ${r.code}`);
    }
    const outFile = path.join(dir, outName);
    if (!fs.existsSync(outFile)) throw new Error('The operation produced no result.');
    const text = fs.readFileSync(outFile, 'utf8').replace(/^\ufeff/, '');
    const val = text.trim() ? JSON.parse(text) : null;
    if (val && typeof val === 'object' && '__error' in val) throw new Error(String(val.__error));
    return val as T;
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
}

let adminCache: boolean | null = null;
export async function isAdmin(): Promise<boolean> {
  if (adminCache !== null) return adminCache;
  if (process.platform !== 'win32') return (adminCache = false);
  const r = await spawnPs(['-Command', "([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)"], 20_000);
  return (adminCache = r.stdout.trim().toLowerCase() === 'true');
}

/** Normalizes PowerShell's JSON: single items come back as objects instead of arrays. */
export const asArray = <T>(v: T | T[] | null | undefined): T[] => (v == null ? [] : Array.isArray(v) ? v : [v]);
