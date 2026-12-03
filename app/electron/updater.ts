// Two update paths:
//  1. Content updates (tweaks, presets, BIOS mappings, drivers, announcements) arrive as signed data from
//     the backend and are picked up by re-fetching the catalog; no reinstall needed.
//  2. App updates use electron-updater (SHA-512 verified, and publisher-checked when the app is code-signed).
import { app, BrowserWindow } from 'electron';
import { autoUpdater } from 'electron-updater';
import { log } from './logger';
import { getSettings } from './store';
import type { UpdateState } from '../shared/types';

let state: UpdateState = { status: 'idle' };
const emit = (s: UpdateState) => {
  state = s;
  for (const w of BrowserWindow.getAllWindows()) w.webContents.send('update:state', s);
};
export const getUpdateState = () => state;

export function initUpdater() {
  autoUpdater.autoDownload = getSettings().updates.autoDownload;
  autoUpdater.autoInstallOnAppQuit = true;
  autoUpdater.logger = null;
  autoUpdater.on('checking-for-update', () => emit({ status: 'checking' }));
  autoUpdater.on('update-not-available', () => emit({ status: 'not_available' }));
  autoUpdater.on('update-available', (i) => {
    emit({ status: 'available', version: i.version, notes: typeof i.releaseNotes === 'string' ? i.releaseNotes : undefined });
    log('info', 'update', `Update ${i.version} available`, { key: 'log.updateAvailable', params: { version: i.version } });
  });
  autoUpdater.on('download-progress', (p) => {
    const v = state.status === 'available' || state.status === 'downloading' ? state.version : '';
    emit({ status: 'downloading', version: v, percent: Math.round(p.percent) });
  });
  autoUpdater.on('update-downloaded', (i) => {
    emit({ status: 'downloaded', version: i.version });
    log('success', 'update', `Update ${i.version} downloaded and verified`, { key: 'log.updateDownloaded', params: { version: i.version } });
  });
  autoUpdater.on('error', (e) => {
    emit({ status: 'error', message: e.message });
    log('warning', 'update', 'Update check failed', { key: 'log.updateFailed', details: e.message });
  });
  if (app.isPackaged && getSettings().updates.autoCheck) {
    setTimeout(() => checkForUpdates(), 8_000);
    setInterval(() => checkForUpdates(), 4 * 3600_000);
  }
}

export async function checkForUpdates() {
  if (!app.isPackaged) { emit({ status: 'not_available' }); return state; }
  autoUpdater.autoDownload = getSettings().updates.autoDownload;
  try { await autoUpdater.checkForUpdates(); } catch (e: any) { emit({ status: 'error', message: e.message }); }
  return state;
}

export async function downloadUpdate() { await autoUpdater.downloadUpdate(); }
export function installUpdate() {
  log('info', 'update', 'Installing update and restarting', { key: 'log.updateInstalling' });
  autoUpdater.quitAndInstall(false, true);
}
