import { app } from 'electron';
import path from 'node:path';
import fs from 'node:fs';

const root = () => app.getPath('userData');
const ensure = (p: string) => { fs.mkdirSync(p, { recursive: true }); return p; };

export const paths = {
  root,
  settings: () => path.join(root(), 'settings.json'),
  session: () => path.join(root(), 'session.bin'),
  catalogCache: () => path.join(root(), 'catalog.signed.json'),
  contentCache: () => path.join(root(), 'content.signed.json'),
  history: () => path.join(root(), 'history.json'),
  logs: () => ensure(path.join(root(), 'logs')),
  backups: () => ensure(path.join(root(), 'backups')),
  appBackups: () => ensure(path.join(root(), 'backups', 'apps')),
  nvBackups: () => ensure(path.join(root(), 'backups', 'nvidia')),
  bios: () => ensure(path.join(root(), 'bios')),
  tools: () => ensure(path.join(root(), 'tools')),
  drivers: () => ensure(path.join(root(), 'drivers')),
  work: () => ensure(path.join(root(), 'work')),
};
