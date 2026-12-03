import { contextBridge, ipcRenderer } from 'electron';

type Res<T> = { ok: true; data: T } | { ok: false; code: string; error: string };

const invoke = async (channel: string, ...args: unknown[]) => {
  const r = (await ipcRenderer.invoke(channel, ...args)) as Res<unknown>;
  if (r.ok) return r.data;
  const err = new Error(r.error) as Error & { code: string };
  err.code = r.code;
  throw err;
};

const on = (channel: string) => (cb: (payload: any) => void) => {
  const listener = (_: unknown, p: unknown) => cb(p);
  ipcRenderer.on(channel, listener);
  return () => ipcRenderer.removeListener(channel, listener);
};

contextBridge.exposeInMainWorld('migu', {
  invoke,
  onLog: on('log:new'),
  onUpdate: on('update:state'),
  onDriverProgress: on('driver:progress'),
  onAuthChanged: on('auth:changed'),
  onCatalogUpdated: on('catalog:updated'),
  onContentUpdated: on('content:updated'),
  onMaximized: on('window:maximized'),
});
