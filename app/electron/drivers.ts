// NVIDIA driver library: entries come from the signed server catalog (filtered by tier on the server).
// Every download is checked against its published SHA-256 (when given) and its Authenticode signature
// must be valid and issued to the expected signer before the installer may run.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { BrowserWindow } from 'electron';
import { call, verifySigned } from './api';
import { paths } from './paths';
import { runPsJson, psStr } from './ps';
import { log } from './logger';
import { getSystemInfo } from './system';
import { createRestorePoint } from './tweaks';
import { getSettings } from './store';
import type { DriverEntry } from '../shared/types';

const histFile = () => path.join(paths.drivers(), 'history.json');
type Hist = { installs: { version: string; ts: number; from?: string }[] };
const readHist = (): Hist => { try { return JSON.parse(fs.readFileSync(histFile(), 'utf8')); } catch { return { installs: [] }; } };

let entries: DriverEntry[] = [];
const fileFor = (e: DriverEntry) => path.join(paths.drivers(), `${e.id.replace(/[^a-z0-9_.-]/gi, '_')}-${e.version}.exe`);
const verifiedMarker = (e: DriverEntry) => fileFor(e) + '.verified';

export async function listDrivers() {
  const r = verifySigned<{ drivers: DriverEntry[]; userId: string }>(await call('/v1/drivers'));
  entries = r.drivers.sort((a, b) => b.releaseDate.localeCompare(a.releaseDate));
  const sys = await getSystemInfo();
  const current = sys.gpus.find((g) => g.vendor === 'nvidia')?.nvidiaDriver ?? null;
  return {
    current,
    history: readHist().installs,
    drivers: entries.map((e) => ({
      ...e,
      installed: current === e.version,
      downloaded: fs.existsSync(fileFor(e)) && fs.existsSync(verifiedMarker(e)),
    })),
  };
}

const active = new Map<string, AbortController>();

export async function downloadDriver(id: string, win: BrowserWindow | null) {
  const e = entries.find((x) => x.id === id);
  if (!e) throw new Error('Unknown driver.');
  if (!/^https:\/\//.test(e.url)) throw new Error('Driver URL must use HTTPS.');
  const ctrl = new AbortController();
  active.set(id, ctrl);
  const file = fileFor(e);
  const tmp = file + '.part';
  log('info', 'driver_download', `Downloading driver ${e.name} ${e.version}`, { key: 'log.driverDownloadStart', params: { name: e.name, version: e.version } });
  try {
    const res = await fetch(e.url, { signal: ctrl.signal, headers: { 'User-Agent': 'MiguTweakingUtility' } });
    if (!res.ok || !res.body) throw new Error(`Download failed (${res.status})`);
    const total = Number(res.headers.get('content-length')) || e.sizeBytes || 0;
    const hash = crypto.createHash('sha256');
    const out = fs.createWriteStream(tmp);
    let got = 0, lastEmit = 0;
    for await (const chunk of res.body as any as AsyncIterable<Uint8Array>) {
      hash.update(chunk);
      got += chunk.length;
      if (!out.write(chunk)) await new Promise((r) => out.once('drain', r));
      if (Date.now() - lastEmit > 250) { lastEmit = Date.now(); win?.webContents.send('driver:progress', { id, got, total }); }
    }
    await new Promise<void>((r, j) => out.end((err: any) => (err ? j(err) : r())));
    const digest = hash.digest('hex');
    if (e.sha256 && digest !== e.sha256.toLowerCase()) throw new Error('SHA-256 mismatch: the file is not the published driver.');
    fs.renameSync(tmp, file);
    const sig = await runPsJson<{ status: string; subject: string }>(`
$s = Get-AuthenticodeSignature -LiteralPath ${psStr(file)}
Out-Json @{ status = $s.Status.ToString(); subject = [string]$s.SignerCertificate.Subject }`);
    if (sig.status !== 'Valid' || !sig.subject.includes(e.signer)) {
      fs.rmSync(file, { force: true });
      throw new Error(`Signature check failed (${sig.status}, ${sig.subject || 'unsigned'}).`);
    }
    fs.writeFileSync(verifiedMarker(e), JSON.stringify({ sha256: digest, signer: sig.subject, ts: Date.now() }));
    win?.webContents.send('driver:progress', { id, got, total: got, done: true });
    log('success', 'driver_download', `Downloaded and verified ${e.name} ${e.version}`, { key: 'log.driverDownloaded', params: { name: e.name, version: e.version }, details: `sha256 ${digest}; signer ${sig.subject}` });
  } catch (err: any) {
    fs.rmSync(tmp, { force: true });
    win?.webContents.send('driver:progress', { id, error: err.message });
    log('error', 'driver_download', `Driver download failed: ${e.name} ${e.version}`, { key: 'log.driverDownloadFailed', params: { name: e.name, version: e.version }, details: err.message });
    throw err;
  } finally {
    active.delete(id);
  }
}

export function cancelDownload(id: string) { active.get(id)?.abort(); }

/** Launches the verified NVIDIA installer (interactive; it requests admin itself) and waits for it. */
export async function installDriver(id: string) {
  const e = entries.find((x) => x.id === id);
  if (!e) throw new Error('Unknown driver.');
  const file = fileFor(e);
  if (!fs.existsSync(file) || !fs.existsSync(verifiedMarker(e))) throw new Error('Download and verify the driver first.');
  // Re-check the signature right before running, in case the file changed on disk.
  const sig = await runPsJson<{ status: string; subject: string }>(`$s = Get-AuthenticodeSignature -LiteralPath ${psStr(file)}; Out-Json @{ status = $s.Status.ToString(); subject = [string]$s.SignerCertificate.Subject }`);
  if (sig.status !== 'Valid' || !sig.subject.includes(e.signer)) throw new Error('The installer signature is no longer valid.');
  if (getSettings().createRestorePoint) await createRestorePoint().catch(() => undefined);
  const before = (await getSystemInfo(true)).gpus.find((g) => g.vendor === 'nvidia')?.nvidiaDriver;
  log('info', 'driver_install', `Started installer for ${e.name} ${e.version}`, { key: 'log.driverInstallStart', params: { name: e.name, version: e.version } });
  const r = await runPsJson<{ code: number }>(`$p = Start-Process -FilePath ${psStr(file)} -Wait -PassThru; Out-Json @{ code = $p.ExitCode }`, { timeoutMs: 3_600_000 });
  const after = (await getSystemInfo(true)).gpus.find((g) => g.vendor === 'nvidia')?.nvidiaDriver;
  const ok = after === e.version;
  if (ok) {
    const h = readHist();
    h.installs.unshift({ version: e.version, ts: Date.now(), from: before });
    fs.writeFileSync(histFile(), JSON.stringify(h));
  }
  log(ok ? 'success' : 'warning', 'driver_install', ok ? `Installed driver ${e.version}` : `Installer finished (exit ${r.code}); active driver is ${after ?? 'unknown'}`, {
    key: ok ? 'log.driverInstalled' : 'log.driverInstallUnconfirmed', params: { version: e.version, code: r.code, active: after ?? '?' },
  });
  return { ok, exitCode: r.code, active: after ?? null, restartLikely: !ok && r.code === 0 };
}

export function deleteDownload(id: string) {
  const e = entries.find((x) => x.id === id);
  if (!e) return;
  fs.rmSync(fileFor(e), { force: true });
  fs.rmSync(verifiedMarker(e), { force: true });
}
