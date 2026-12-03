import { app, BrowserWindow, ipcMain, shell, dialog, Notification, nativeTheme } from 'electron';
import path from 'node:path';
import { CONFIG } from './config';
import { getSettings, setSettings, resetSettings, applyOsSettings, getHistory } from './store';
import { log, readLogs, clearLogs, exportLogs, pruneLogs } from './logger';
import { loadToken, getSession, getCatalog, fetchContent, getContentCached } from './api';
import { signIn, signOut, refreshAuth, cancelSignIn } from './auth';
import { getSystemInfo } from './system';
import { detectTweaks, applyTweaks, revertTweaks, createRestorePoint, hasBackup } from './tweaks';
import * as apps from './apps';
import * as cleanup from './cleanup';
import * as gpu from './gpu';
import * as drivers from './drivers';
import * as bios from './bios';
import { initUpdater, checkForUpdates, downloadUpdate, installUpdate, getUpdateState } from './updater';
import { ElevationCancelled } from './ps';
import { hasTier, type Tier, type FeatureGates } from '../shared/types';

let win: BrowserWindow | null = null;

if (!app.requestSingleInstanceLock()) app.quit();
app.on('second-instance', () => { if (win) { if (win.isMinimized()) win.restore(); win.focus(); } });
app.setAppUserModelId('com.migutweaks.utility');

function createWindow() {
  nativeTheme.themeSource = 'dark';
  win = new BrowserWindow({
    width: 1360, height: 860, minWidth: 1120, minHeight: 720,
    frame: false, backgroundColor: '#050505', show: false,
    icon: path.join(__dirname, '..', 'build', 'icon.ico'),
    webPreferences: { preload: path.join(__dirname, 'preload.js'), contextIsolation: true, nodeIntegration: false, sandbox: true },
  });
  win.once('ready-to-show', () => {
    if (process.argv.includes('--minimized') && getSettings().startup.startMinimized) win!.minimize();
    else win!.show();
  });
  win.on('maximize', () => win?.webContents.send('window:maximized', true));
  win.on('unmaximize', () => win?.webContents.send('window:maximized', false));
  // Open external links in the browser, never inside the app.
  win.webContents.setWindowOpenHandler(({ url }) => { if (/^https:\/\//.test(url)) shell.openExternal(url); return { action: 'deny' }; });
  win.webContents.on('will-navigate', (e, url) => { if (!url.startsWith('file:') && !url.startsWith(process.env.MIGU_RENDERER_URL ?? '\0')) e.preventDefault(); });
  if (process.env.MIGU_RENDERER_URL) win.loadURL(process.env.MIGU_RENDERER_URL);
  else win.loadFile(path.join(__dirname, '..', 'dist', 'index.html'));
}

// ------------------------------------------------------------------ IPC helpers

type Handler = (...args: any[]) => any;
function handle(channel: string, fn: Handler) {
  ipcMain.handle(channel, async (_e, ...args) => {
    try { return { ok: true, data: await fn(...args) }; }
    catch (e: any) {
      const code = e instanceof ElevationCancelled ? 'ELEVATION_CANCELLED' : e?.code ?? 'ERROR';
      if (code !== 'ELEVATION_CANCELLED') log('error', 'error', `${channel}: ${e?.message ?? e}`, { key: 'log.opFailed', params: { op: channel } });
      return { ok: false, code, error: String(e?.message ?? e) };
    }
  });
}

/** Feature gates come from the signed catalog; tier comes from the server-verified session. */
function requireFeature(f: keyof FeatureGates) {
  const s = getSession();
  const c = getCatalog();
  if (!s || !c) throw Object.assign(new Error('Not signed in.'), { code: 'NOT_SIGNED_IN' });
  if (!hasTier(s.tier, c.features[f])) throw Object.assign(new Error(`Requires ${c.features[f]} role.`), { code: 'LOCKED' });
}
function requireSignedIn() {
  if (!getSession() || !getCatalog()) throw Object.assign(new Error('Not signed in.'), { code: 'NOT_SIGNED_IN' });
}

function notify(title: string, body: string) {
  const s = getSettings();
  if (s.notifications.native && Notification.isSupported() && !win?.isFocused()) new Notification({ title, body, silent: false }).show();
}

function registerIpc() {
  // window
  handle('window:minimize', () => win?.minimize());
  handle('window:maximize', () => (win?.isMaximized() ? win.unmaximize() : win?.maximize()));
  handle('window:close', () => win?.close());
  handle('app:info', () => ({ version: app.getVersion(), links: CONFIG.links, isPackaged: app.isPackaged, backend: CONFIG.backendUrl }));
  handle('app:openExternal', (url: string) => { if (/^(https:\/\/|ms-settings:)/.test(url)) return shell.openExternal(url); throw new Error('Blocked URL'); });
  handle('app:notify', (title: string, body: string) => notify(title, body));
  handle('app:openDataFolder', () => shell.openPath(app.getPath('userData')));
  handle('app:devtools', () => { requireFeature('devTools'); win?.webContents.openDevTools({ mode: 'detach' }); });

  // settings
  handle('settings:get', () => getSettings());
  handle('settings:set', (patch) => setSettings(patch));
  handle('settings:reset', () => { const s = resetSettings(); log('info', 'system', 'Application settings reset', { key: 'log.settingsReset' }); return s; });

  // auth
  handle('auth:state', async () => (getSession() ? refreshAuth() : loadToken() ? refreshAuth() : { status: 'signed_out' }));
  handle('auth:signIn', () => signIn());
  handle('auth:cancel', () => cancelSignIn());
  handle('auth:refresh', () => refreshAuth());
  handle('auth:signOut', () => signOut());

  // data
  handle('catalog:get', () => getCatalog());
  handle('content:get', async () => { try { return await fetchContent(); } catch { return getContentCached(); } });
  handle('history:get', () => getHistory());
  handle('system:info', (force?: boolean) => getSystemInfo(!!force));

  // tweaks
  handle('tweaks:detect', () => { requireSignedIn(); return detectTweaks(); });
  handle('tweaks:apply', async (ids: string[]) => { requireSignedIn(); const r = await applyTweaks(ids); notifyResult(r, 'apply'); return r; });
  handle('tweaks:revert', async (ids: string[]) => { requireSignedIn(); const r = await revertTweaks(ids); notifyResult(r, 'revert'); return r; });
  handle('tweaks:hasBackup', (id: string) => hasBackup(id));
  handle('system:restorePoint', () => createRestorePoint());

  // debloat
  handle('apps:list', () => { requireSignedIn(); return apps.listApps(); });
  handle('apps:remove', (list) => { requireSignedIn(); return apps.removeApps(list); });
  handle('apps:restore', (a) => { requireSignedIn(); return apps.restoreApp(a); });
  handle('startup:list', () => { requireSignedIn(); return apps.listStartup(); });
  handle('startup:set', (item, enabled: boolean) => { requireSignedIn(); return apps.setStartup(item, enabled); });
  handle('features:list', () => { requireSignedIn(); return apps.listFeatures(); });
  handle('features:set', (name: string, enabled: boolean) => { requireSignedIn(); return apps.setFeature(name, enabled); });

  // cleanup
  handle('cleanup:scan', (ids) => { requireSignedIn(); return cleanup.scan(ids); });
  handle('cleanup:clean', async (ids) => {
    requireSignedIn();
    const r = await cleanup.clean(ids);
    const mb = (r.reduce((s, x) => s + x.freedBytes, 0) / 1048576).toFixed(1);
    notify('Migu Tweaking Utility', getSettings().language === 'de' ? `Bereinigung abgeschlossen: ${mb} MB freigegeben` : `Cleanup finished: ${mb} MB freed`);
    return r;
  });
  handle('cleanup:component', () => { requireSignedIn(); return cleanup.componentCleanup(); });

  // gpu
  handle('gpu:live', () => gpu.nvidiaSmi());
  handle('gpu:npiStatus', () => ({ installed: gpu.npiInstalled(), state: gpu.nvCachedState() }));
  handle('gpu:npiInstall', () => { requireSignedIn(); return gpu.installNpi(); });
  handle('gpu:nvRefresh', () => { requireSignedIn(); return gpu.nvRefreshState(); });
  handle('drivers:list', () => { requireFeature('driverLibrary'); return drivers.listDrivers(); });
  handle('drivers:download', (id: string) => { requireFeature('driverLibrary'); return drivers.downloadDriver(id, win); });
  handle('drivers:cancel', (id: string) => drivers.cancelDownload(id));
  handle('drivers:install', (id: string) => { requireFeature('driverLibrary'); return drivers.installDriver(id); });
  handle('drivers:delete', (id: string) => drivers.deleteDownload(id));

  // bios
  handle('bios:status', () => { requireFeature('bios'); return { ...bios.scewinStatus(), dump: bios.cachedBios() }; });
  handle('bios:choose', () => { requireFeature('bios'); return bios.chooseScewin(win!); });
  handle('bios:read', () => { requireFeature('bios'); return bios.readBios(); });
  handle('bios:apply', (changes, raw?: boolean) => {
    requireFeature('bios');
    if (raw) requireFeature('biosRawEditor');
    else {
      // Without the raw editor permission only catalog-mapped settings may be changed.
      const dump = bios.cachedBios();
      const patterns = (getCatalog()?.bios ?? []).filter((b) => hasTier(getSession()!.tier, b.tier)).map((b) => new RegExp(b.questionPattern, 'i'));
      for (const c of changes) {
        const q = dump?.settings.find((s) => s.index === c.index)?.question ?? '';
        if (!patterns.some((p) => p.test(q))) throw Object.assign(new Error(`Not permitted: ${q}`), { code: 'LOCKED' });
      }
    }
    return bios.applyBios(changes);
  });
  handle('bios:restore', (file: string) => { requireFeature('bios'); return bios.restoreBios(file); });

  // logs
  handle('logs:list', () => readLogs());
  handle('logs:clear', () => clearLogs());
  handle('logs:export', async (format: 'json' | 'csv' | 'txt', entries) => {
    const r = await dialog.showSaveDialog(win!, {
      defaultPath: `migu-logs-${new Date().toISOString().slice(0, 10)}.${format}`,
      filters: [{ name: format.toUpperCase(), extensions: [format] }],
    });
    if (r.canceled || !r.filePath) return null;
    exportLogs(r.filePath, format, entries);
    return r.filePath;
  });

  // updates
  handle('update:state', () => getUpdateState());
  handle('update:check', () => checkForUpdates());
  handle('update:download', () => downloadUpdate());
  handle('update:install', () => installUpdate());
}

function notifyResult(r: { ok: boolean }[], kind: 'apply' | 'revert') {
  const ok = r.filter((x) => x.ok).length;
  const de = getSettings().language === 'de';
  const body = kind === 'apply'
    ? (de ? `${ok} von ${r.length} Tweaks angewendet` : `${ok} of ${r.length} tweaks applied`)
    : (de ? `${ok} von ${r.length} Tweaks zurückgesetzt` : `${ok} of ${r.length} tweaks reverted`);
  notify('Migu Tweaking Utility', body);
}

/** Background refresh of signed content (modular updates) and role re-verification. */
function startBackgroundSync() {
  setInterval(async () => {
    if (!getSession()) return;
    const prev = getCatalog()?.version;
    const st = await refreshAuth().catch(() => null);
    win?.webContents.send('auth:changed', st);
    const now = getCatalog()?.version;
    if (prev && now && prev !== now) {
      log('success', 'update', `Tweak library updated to ${now}`, { key: 'log.catalogUpdated', params: { version: now } });
      win?.webContents.send('catalog:updated', now);
    }
    fetchContent().then((c) => win?.webContents.send('content:updated', c)).catch(() => undefined);
  }, 20 * 60_000);
}

app.whenReady().then(() => {
  pruneLogs();
  applyOsSettings(getSettings());
  registerIpc();
  createWindow();
  initUpdater();
  startBackgroundSync();
  log('info', 'system', `Started Migu Tweaking Utility ${app.getVersion()}`, { key: 'log.started', params: { version: app.getVersion() } });
});

app.on('window-all-closed', () => app.quit());
