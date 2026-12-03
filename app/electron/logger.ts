import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { BrowserWindow } from 'electron';
import { paths } from './paths';
import { getSettings } from './store';
import type { LogEntry, LogLevel, LogType } from '../shared/types';

const file = () => path.join(paths.logs(), 'activity.jsonl');

export function log(
  level: LogLevel,
  type: LogType,
  message: string,
  extra: { key?: string; params?: Record<string, string | number>; details?: string } = {},
): LogEntry {
  const entry: LogEntry = { id: crypto.randomUUID(), ts: Date.now(), level, type, message, ...extra };
  try { fs.appendFileSync(file(), JSON.stringify(entry) + '\n'); } catch { /* disk full / locked: ignore */ }
  for (const w of BrowserWindow.getAllWindows()) w.webContents.send('log:new', entry);
  return entry;
}

export function readLogs(): LogEntry[] {
  let raw = '';
  try { raw = fs.readFileSync(file(), 'utf8'); } catch { return []; }
  const out: LogEntry[] = [];
  for (const line of raw.split('\n')) {
    if (!line.trim()) continue;
    try { out.push(JSON.parse(line)); } catch { /* skip corrupt line */ }
  }
  return out.reverse();
}

/** Drops entries older than the retention window. Runs at startup. */
export function pruneLogs() {
  const days = getSettings().privacy.keepLogsDays;
  if (!days) return;
  const cutoff = Date.now() - days * 86400_000;
  const keep = readLogs().filter((e) => e.ts >= cutoff).reverse();
  fs.writeFileSync(file(), keep.map((e) => JSON.stringify(e)).join('\n') + (keep.length ? '\n' : ''));
}

export function clearLogs() { fs.writeFileSync(file(), ''); }

export function exportLogs(target: string, format: 'json' | 'csv' | 'txt', entries: LogEntry[]) {
  let body = '';
  if (format === 'json') body = JSON.stringify(entries, null, 2);
  else if (format === 'csv') {
    const esc = (s: string) => '"' + String(s ?? '').replace(/"/g, '""') + '"';
    body = 'timestamp,level,type,message,details\n' +
      entries.map((e) => [new Date(e.ts).toISOString(), e.level, e.type, e.message, e.details ?? ''].map(esc).join(',')).join('\n');
  } else {
    body = entries.map((e) => `[${new Date(e.ts).toISOString()}] ${e.level.toUpperCase().padEnd(7)} ${e.type.padEnd(16)} ${e.message}${e.details ? ' | ' + e.details : ''}`).join('\r\n');
  }
  fs.writeFileSync(target, body, 'utf8');
}
