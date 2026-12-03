import * as esbuild from 'esbuild';

const watch = process.argv.includes('--watch');
const common = {
  bundle: true,
  platform: 'node',
  target: 'node22',
  format: 'cjs',
  external: ['electron'],
  sourcemap: watch ? 'inline' : false,
  minify: !watch,
  loader: { '.ps1': 'text' },
  define: { 'process.env.MIGU_DEV': JSON.stringify(watch ? '1' : '') },
  logLevel: 'info',
};
const entries = [
  { entryPoints: ['electron/main.ts'], outfile: 'dist-electron/main.js' },
  { entryPoints: ['electron/preload.ts'], outfile: 'dist-electron/preload.js' },
];
for (const e of entries) {
  const ctx = await esbuild.context({ ...common, ...e });
  if (watch) await ctx.watch();
  else { await ctx.rebuild(); await ctx.dispose(); }
}
