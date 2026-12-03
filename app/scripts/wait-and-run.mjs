// Dev helper: waits for the Vite dev server and the main bundle, then starts Electron.
import { spawn } from 'node:child_process';
import { existsSync } from 'node:fs';
import http from 'node:http';
import electron from 'electron';

const ping = () => new Promise((r) => http.get('http://localhost:5183', () => r(true)).on('error', () => r(false)));
while (!(await ping()) || !existsSync('dist-electron/main.js') || !existsSync('dist-electron/preload.js')) {
  await new Promise((r) => setTimeout(r, 400));
}
const child = spawn(electron, ['.'], { stdio: 'inherit', env: { ...process.env, MIGU_RENDERER_URL: 'http://localhost:5183' } });
child.on('exit', (code) => process.exit(code ?? 0));
