import fs from 'node:fs';
import { app } from 'electron';
import { paths } from './paths';
import type { Settings } from '../shared/types';

export const defaultSettings = (): Settings => ({
  language: app.getLocale().toLowerCase().startsWith('de') ? 'de' : 'en',
  animations: true,
  confirmActions: true,
  createRestorePoint: true,
  notifications: { inApp: true, native: true },
  startup: { launchAtLogin: false, startMinimized: false },
  updates: { autoCheck: true, autoDownload: true },
  privacy: { rememberSession: true, keepLogsDays: 90 },
});

let cache: Settings | null = null;

function merge<T>(base: T, over: any): T {
  if (typeof base !== 'object' || base === null || Array.isArray(base)) return (over ?? base) as T;
  const out: any = { ...base };
  for (const k of Object.keys(base as any)) {
    if (over && k in over) out[k] = merge((base as any)[k], over[k]);
  }
  return out;
}

export function getSettings(): Settings {
  if (cache) return cache;
  try {
    cache = merge(defaultSettings(), JSON.parse(fs.readFileSync(paths.settings(), 'utf8')));
  } catch {
    cache = defaultSettings();
  }
  if (cache!.language !== 'en' && cache!.language !== 'de') cache!.language = 'en';
  return cache!;
}

export function setSettings(patch: Partial<Settings>): Settings {
  const next = merge(getSettings(), patch);
  cache = next;
  fs.writeFileSync(paths.settings(), JSON.stringify(next, null, 2));
  applyOsSettings(next);
  return next;
}

export function resetSettings(): Settings {
  cache = defaultSettings();
  fs.writeFileSync(paths.settings(), JSON.stringify(cache, null, 2));
  applyOsSettings(cache);
  return cache;
}

export function applyOsSettings(s: Settings) {
  if (!app.isPackaged) return; // login items point at the dev electron binary otherwise
  app.setLoginItemSettings({
    openAtLogin: s.startup.launchAtLogin,
    args: s.startup.startMinimized ? ['--minimized'] : [],
  });
}

// Small JSON key/value store for recent history shown on the dashboard.
type History = { recentTweaks: { id: string; action: 'apply' | 'revert'; ts: number }[] };
export function getHistory(): History {
  try { return JSON.parse(fs.readFileSync(paths.history(), 'utf8')); } catch { return { recentTweaks: [] }; }
}
export function pushHistory(items: History['recentTweaks']) {
  const h = getHistory();
  h.recentTweaks = [...items, ...h.recentTweaks].slice(0, 50);
  fs.writeFileSync(paths.history(), JSON.stringify(h));
}
