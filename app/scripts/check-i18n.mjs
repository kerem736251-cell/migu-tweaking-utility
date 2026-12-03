// Verifies every translation key used in the code exists in both English and German.
import fs from 'node:fs';
import path from 'node:path';
import { createRequire } from 'node:module';
import * as esbuild from 'esbuild';

const load = async (f) => {
  const r = await esbuild.build({ entryPoints: [f], bundle: true, write: false, format: 'cjs', platform: 'node' });
  const m = { exports: {} }; new Function('module', 'exports', 'require', r.outputFiles[0].text)(m, m.exports, createRequire(import.meta.url));
  return m.exports;
};
const { en } = await load('src/i18n/en.ts');
const { de } = await load('src/i18n/de.ts');
const files = [];
const walk = (d) => fs.readdirSync(d, { withFileTypes: true }).forEach((e) => e.isDirectory() ? walk(path.join(d, e.name)) : /\.tsx?$/.test(e.name) && !d.includes('i18n') && files.push(path.join(d, e.name)));
walk('src'); walk('electron');
const NS = 'toast|tweak|status|risk|restart|restartShort|tier|error|update|news|quick|level|logtype|startup|features|drivers|cleanup|bios|gpu|home|login|settings|common|preset|community|social|auth|lock|debloat|windows|logs|nav|log|hw';
const used = new Set();
for (const f of files) for (const m of fs.readFileSync(f, 'utf8').matchAll(new RegExp(`'((?:${NS})\\.[a-zA-Z0-9_.]+)'`, 'g'))) if (!m[1].endsWith('.') && !m[1].endsWith('.json')) used.add(m[1]);
// dynamic prefixes
const dyn = {
  'tier.': ['member', 'booster', 'vip', 'developer'], 'status.': ['applied', 'not_applied', 'partial', 'unavailable', 'locked', 'unknown'],
  'risk.': ['low', 'medium', 'high'], 'restart.': ['none', 'explorer', 'signout', 'reboot'], 'restartShort.': ['none', 'explorer', 'signout', 'reboot'],
  'home.featuresOf.': ['member', 'booster', 'vip', 'developer'], 'news.': ['announcement', 'update', 'feature', 'dev'],
  'quick.': ['bios', 'gpu', 'debloat', 'windows', 'cleanup'], 'nav.': ['home', 'bios', 'gpu', 'debloat', 'windows', 'cleanup', 'logs', 'settings', 'community'],
  'level.': ['success', 'info', 'warning', 'error'], 'update.': ['idle', 'checking', 'not_available', 'available', 'downloading', 'downloaded', 'error'],
  'drivers.kind.': ['official', 'custom'], 'cleanup.group.': ['system', 'cache', 'personal'], 'startup.src.': ['HKCU', 'HKLM', 'HKLM32', 'UserFolder', 'CommonFolder'],
  'logtype.': ['tweak_apply', 'tweak_revert', 'cleanup', 'driver_download', 'driver_install', 'update', 'auth', 'bios', 'gpu', 'apps', 'system', 'error'],
};
const cats = ['userTemp', 'winTemp', 'wuCache', 'dxShader', 'nvShader', 'amdShader', 'thumbCache', 'crashDumps', 'winLogs', 'browserCache', 'recycleBin', 'doCache'];
dyn['cleanup.cat.'] = cats; dyn['cleanup.desc.'] = cats;
for (const [p, vs] of Object.entries(dyn)) vs.forEach((v) => used.add(p + v));
let bad = 0;
for (const k of [...used].sort()) {
  if (!(k in en)) { console.log('missing EN', k); bad++; }
  if (!(k in de)) { console.log('missing DE', k); bad++; }
}
for (const k of Object.keys(en)) if (!(k in de)) { console.log('EN only', k); bad++; }
for (const k of Object.keys(de)) if (!(k in en)) { console.log('DE only', k); bad++; }
console.log(`${used.size} keys used, ${Object.keys(en).length} EN, ${Object.keys(de).length} DE, ${bad} problems`);
process.exit(bad ? 1 : 0);
