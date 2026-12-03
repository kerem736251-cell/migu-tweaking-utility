import type {
  AuthState, Catalog, Content, Settings, SystemInfo, TweakStatus, OpResult, LogEntry, CleanupCategoryId,
  CleanupScan, UpdateState, DriverEntry,
} from '../../shared/types';

declare global {
  interface Window {
    migu: {
      invoke: (channel: string, ...args: unknown[]) => Promise<any>;
      onLog: (cb: (e: LogEntry) => void) => () => void;
      onUpdate: (cb: (s: UpdateState) => void) => () => void;
      onDriverProgress: (cb: (p: { id: string; got?: number; total?: number; done?: boolean; error?: string }) => void) => () => void;
      onAuthChanged: (cb: (s: AuthState | null) => void) => () => void;
      onCatalogUpdated: (cb: (v: string) => void) => () => void;
      onContentUpdated: (cb: (c: Content) => void) => () => void;
      onMaximized: (cb: (m: boolean) => void) => () => void;
    };
  }
}

const i = window.migu.invoke;

export type AppxApp = { name: string; fullName: string; familyName: string; version: string; publisher: string; installLocation: string; removed?: boolean };
export type StartupItem = { id: string; name: string; command: string; source: string; enabled: boolean; admin: boolean };
export type OptionalFeature = { name: string; caption: string; state: 'enabled' | 'disabled' | 'absent' | 'unknown' };
export type NvidiaLive = { name: string; driver: string; memoryTotalMb: number; maxGraphicsMhz: number; maxMemoryMhz: number; pcieGen: string; pcieWidth: string; temperatureC: number; powerLimitW: number; powerDrawW: number };
export type DriverRow = DriverEntry & { installed: boolean; downloaded: boolean };
export type BiosOption = { value: string; label: string; current: boolean };
export type BiosSetting = { index: number; question: string; help: string; token: string; offset: string; width: string; biosDefault: string; options: BiosOption[]; numeric?: { value: string } };
export type BiosDump = { file: string; readAt: number; settings: BiosSetting[]; header: string; crc: string };
export type BiosStatus = { configured: boolean; dir: string | null; drivers: string[]; backups: { file: string; ts: number; original: boolean }[]; dump: BiosDump | null };

export const api = {
  window: { minimize: () => i('window:minimize'), maximize: () => i('window:maximize'), close: () => i('window:close') },
  app: {
    info: (): Promise<{ version: string; links: { discord: string; ownerX: string; developerX: string }; isPackaged: boolean; backend: string }> => i('app:info'),
    open: (url: string) => i('app:openExternal', url),
    notify: (title: string, body: string) => i('app:notify', title, body),
    openDataFolder: () => i('app:openDataFolder'),
    devtools: () => i('app:devtools'),
  },
  settings: {
    get: (): Promise<Settings> => i('settings:get'),
    set: (p: Partial<Settings>): Promise<Settings> => i('settings:set', p),
    reset: (): Promise<Settings> => i('settings:reset'),
  },
  auth: {
    state: (): Promise<AuthState> => i('auth:state'),
    signIn: (): Promise<AuthState> => i('auth:signIn'),
    cancel: () => i('auth:cancel'),
    refresh: (): Promise<AuthState> => i('auth:refresh'),
    signOut: (): Promise<AuthState> => i('auth:signOut'),
  },
  catalog: (): Promise<Catalog | null> => i('catalog:get'),
  content: (): Promise<Content | null> => i('content:get'),
  history: (): Promise<{ recentTweaks: { id: string; action: 'apply' | 'revert'; ts: number }[] }> => i('history:get'),
  system: (force?: boolean): Promise<SystemInfo> => i('system:info', force),
  restorePoint: (): Promise<{ ok: boolean; message: string }> => i('system:restorePoint'),
  tweaks: {
    detect: (): Promise<Record<string, TweakStatus>> => i('tweaks:detect'),
    apply: (ids: string[]): Promise<OpResult[]> => i('tweaks:apply', ids),
    revert: (ids: string[]): Promise<OpResult[]> => i('tweaks:revert', ids),
  },
  apps: {
    list: (): Promise<AppxApp[]> => i('apps:list'),
    remove: (a: AppxApp[]): Promise<{ name: string; ok: boolean; error?: string }[]> => i('apps:remove', a),
    restore: (a: AppxApp): Promise<{ ok: boolean; store: boolean }> => i('apps:restore', a),
  },
  startup: {
    list: (): Promise<StartupItem[]> => i('startup:list'),
    set: (item: StartupItem, enabled: boolean) => i('startup:set', item, enabled),
  },
  features: {
    list: (): Promise<OptionalFeature[]> => i('features:list'),
    set: (name: string, enabled: boolean): Promise<{ restart: boolean }> => i('features:set', name, enabled),
  },
  cleanup: {
    scan: (ids: CleanupCategoryId[]): Promise<CleanupScan[]> => i('cleanup:scan', ids),
    clean: (ids: CleanupCategoryId[]): Promise<{ id: CleanupCategoryId; freedBytes: number; deleted: number; skipped: number; error?: string }[]> => i('cleanup:clean', ids),
    component: () => i('cleanup:component'),
  },
  gpu: {
    live: (): Promise<NvidiaLive[] | null> => i('gpu:live'),
    npiStatus: (): Promise<{ installed: boolean; state: Record<number, number> | null }> => i('gpu:npiStatus'),
    npiInstall: () => i('gpu:npiInstall'),
    nvRefresh: () => i('gpu:nvRefresh'),
  },
  drivers: {
    list: (): Promise<{ current: string | null; history: { version: string; ts: number; from?: string }[]; drivers: DriverRow[] }> => i('drivers:list'),
    download: (id: string) => i('drivers:download', id),
    cancel: (id: string) => i('drivers:cancel', id),
    install: (id: string): Promise<{ ok: boolean; exitCode: number; active: string | null; restartLikely: boolean }> => i('drivers:install', id),
    remove: (id: string) => i('drivers:delete', id),
  },
  bios: {
    status: (): Promise<BiosStatus> => i('bios:status'),
    choose: (): Promise<BiosStatus> => i('bios:choose'),
    read: (): Promise<BiosDump> => i('bios:read'),
    apply: (changes: { index: number; option?: string; numeric?: string }[], raw?: boolean): Promise<{ ok: boolean; results: { index: number; question: string; ok: boolean }[]; dump: BiosDump; output: string }> => i('bios:apply', changes, raw),
    restore: (file: string): Promise<{ ok: boolean; dump: BiosDump | null; output: string }> => i('bios:restore', file),
  },
  logs: {
    list: (): Promise<LogEntry[]> => i('logs:list'),
    clear: () => i('logs:clear'),
    export: (format: 'json' | 'csv' | 'txt', entries: LogEntry[]): Promise<string | null> => i('logs:export', format, entries),
  },
  update: {
    state: (): Promise<UpdateState> => i('update:state'),
    check: (): Promise<UpdateState> => i('update:check'),
    download: () => i('update:download'),
    install: () => i('update:install'),
  },
};
