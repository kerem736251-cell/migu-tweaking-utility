import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import { api } from './api';
import { en } from '../i18n/en';
import { de } from '../i18n/de';
import { Icon } from '../components/Icon';
import type { AuthState, Catalog, Content, Lang, Localized, Settings, SystemInfo, Tier, TweakStatus, OpResult, Session } from '../../shared/types';
import { hasTier } from '../../shared/types';

export type Page = 'home' | 'bios' | 'gpu' | 'debloat' | 'windows' | 'cleanup' | 'logs' | 'settings' | 'community';

type Toast = { id: number; kind: 'success' | 'error' | 'info' | 'warning'; title: string; body?: string };
type ConfirmOpts = { title: string; body: ReactNode; confirm?: string; danger?: boolean; requireCheck?: string };

type Ctx = {
  lang: Lang;
  t: (key: string, params?: Record<string, string | number>) => string;
  loc: (l?: Localized) => string;
  settings: Settings | null;
  updateSettings: (p: Partial<Settings>) => Promise<void>;
  auth: AuthState;
  setAuth: (a: AuthState) => void;
  session: Session | null;
  catalog: Catalog | null;
  content: Content | null;
  system: SystemInfo | null;
  statuses: Record<string, TweakStatus>;
  detecting: boolean;
  refreshStatuses: () => Promise<void>;
  reloadCatalog: () => Promise<void>;
  page: Page;
  go: (p: Page) => void;
  toast: (kind: Toast['kind'], title: string, body?: string) => void;
  confirm: (o: ConfirmOpts) => Promise<boolean>;
  can: (tier: Tier) => boolean;
  runTweaks: (mode: 'apply' | 'revert', ids: string[]) => Promise<OpResult[] | null>;
  busyTweaks: Set<string>;
  errorText: (e: any) => string;
  logText: (e: { key?: string; params?: Record<string, string | number>; message: string }) => string;
};

const AppCtx = createContext<Ctx>(null as any);
export const useApp = () => useContext(AppCtx);

const dicts: Record<Lang, Record<string, string>> = { en, de };

export function AppProvider({ children }: { children: ReactNode }) {
  const [settings, setSettings] = useState<Settings | null>(null);
  const [auth, setAuth] = useState<AuthState>({ status: 'pending' });
  const [catalog, setCatalog] = useState<Catalog | null>(null);
  const [content, setContent] = useState<Content | null>(null);
  const [system, setSystem] = useState<SystemInfo | null>(null);
  const [statuses, setStatuses] = useState<Record<string, TweakStatus>>({});
  const [detecting, setDetecting] = useState(false);
  const [page, setPage] = useState<Page>('home');
  const [toasts, setToasts] = useState<Toast[]>([]);
  const [confirmState, setConfirmState] = useState<(ConfirmOpts & { resolve: (v: boolean) => void }) | null>(null);
  const [busyTweaks, setBusy] = useState<Set<string>>(new Set());
  const toastId = useRef(0);

  const lang: Lang = settings?.language ?? 'en';
  const t = useCallback((key: string, params?: Record<string, string | number>) => {
    let s = dicts[lang][key] ?? dicts.en[key] ?? key;
    if (params) for (const [k, v] of Object.entries(params)) s = s.replaceAll(`{${k}}`, String(v));
    return s;
  }, [lang]);
  const loc = useCallback((l?: Localized) => (l ? l[lang] || l.en : ''), [lang]);

  const toast = useCallback((kind: Toast['kind'], title: string, body?: string) => {
    if (settings && !settings.notifications.inApp && kind !== 'error') return;
    const id = ++toastId.current;
    setToasts((ts) => [...ts.slice(-3), { id, kind, title, body }]);
    setTimeout(() => setToasts((ts) => ts.filter((x) => x.id !== id)), kind === 'error' ? 8000 : 4500);
  }, [settings]);

  const confirm = useCallback((o: ConfirmOpts) => new Promise<boolean>((resolve) => setConfirmState({ ...o, resolve })), []);

  const errorText = useCallback((e: any) => {
    const code = e?.code as string | undefined;
    if (code && dicts.en['error.' + code]) return t('error.' + code);
    return e?.message ?? String(e);
  }, [t]);

  const refreshStatuses = useCallback(async () => {
    setDetecting(true);
    try { setStatuses(await api.tweaks.detect()); } catch (e) { toast('error', t('error.detect'), errorText(e)); }
    finally { setDetecting(false); }
  }, [t, toast, errorText]);

  const reloadCatalog = useCallback(async () => { setCatalog(await api.catalog()); }, []);

  useEffect(() => {
    api.settings.get().then(setSettings);
    api.auth.state().then(setAuth).catch(() => setAuth({ status: 'signed_out' }));
    api.system().then(setSystem).catch(() => undefined);
    api.content().then(setContent).catch(() => undefined);
    const offs = [
      window.migu.onAuthChanged((s) => { if (s) setAuth(s); api.catalog().then(setCatalog); }),
      window.migu.onCatalogUpdated(() => { api.catalog().then(setCatalog); }),
      window.migu.onContentUpdated(setContent),
    ];
    return () => offs.forEach((o) => o());
  }, []);

  useEffect(() => {
    if (auth.status === 'signed_in') api.catalog().then(setCatalog);
    else setCatalog(null);
  }, [auth]);

  useEffect(() => { if (catalog) refreshStatuses(); }, [catalog?.version, catalog?.tier]); // eslint-disable-line

  useEffect(() => {
    document.documentElement.lang = lang;
    document.documentElement.dataset.motion = settings?.animations === false ? 'off' : 'on';
  }, [lang, settings?.animations]);

  const logText = useCallback((e: { key?: string; params?: Record<string, string | number>; message: string }) => {
    if (!e.key) return e.message;
    const p = { ...(e.params ?? {}) };
    const tw = p.id ? catalog?.tweaks.find((x) => x.id === p.id) : undefined;
    if (tw) p.name = loc(tw.title);
    if (typeof p.tier === 'string') p.tier = t('tier.' + p.tier);
    return t(e.key, p);
  }, [catalog, loc, t]);

  const updateSettings = useCallback(async (p: Partial<Settings>) => setSettings(await api.settings.set(p)), []);
  const session = auth.status === 'signed_in' ? auth.session : null;
  const can = useCallback((tier: Tier) => hasTier(session?.tier, tier), [session]);

  const runTweaks = useCallback(async (mode: 'apply' | 'revert', ids: string[]) => {
    setBusy((b) => new Set([...b, ...ids]));
    try {
      const r = mode === 'apply' ? await api.tweaks.apply(ids) : await api.tweaks.revert(ids);
      const ok = r.filter((x) => x.ok);
      const failed = r.filter((x) => !x.ok);
      if (ok.length) {
        const restart = ok.map((x) => x.restart).find((x) => x === 'reboot') ?? ok.map((x) => x.restart).find((x) => x === 'signout');
        toast('success', t(mode === 'apply' ? 'toast.applied' : 'toast.reverted', { n: ok.length }),
          restart ? t(restart === 'reboot' ? 'toast.needsReboot' : 'toast.needsSignout') : undefined);
      }
      if (failed.length) toast('error', t(mode === 'apply' ? 'toast.applyFailed' : 'toast.revertFailed', { n: failed.length }), failed.map((f) => f.error).join('\n'));
      await refreshStatuses();
      return r;
    } catch (e: any) {
      toast(e?.code === 'ELEVATION_CANCELLED' ? 'warning' : 'error', t('toast.operationFailed'), errorText(e));
      return null;
    } finally {
      setBusy((b) => { const n = new Set(b); ids.forEach((i) => n.delete(i)); return n; });
    }
  }, [refreshStatuses, t, toast, errorText]);

  const value = useMemo<Ctx>(() => ({
    lang, t, loc, settings, updateSettings, auth, setAuth, session, catalog, content, system, statuses, detecting,
    refreshStatuses, reloadCatalog, page, go: setPage, toast, confirm, can, runTweaks, busyTweaks, errorText, logText,
  }), [logText, lang, t, loc, settings, updateSettings, auth, session, catalog, content, system, statuses, detecting, refreshStatuses, reloadCatalog, page, toast, confirm, can, runTweaks, busyTweaks, errorText]);

  return (
    <AppCtx.Provider value={value}>
      {children}
      <div className="toasts">
        <AnimatePresence>
          {toasts.map((x) => (
            <motion.div key={x.id} className={`toast toast-${x.kind}`} initial={{ opacity: 0, y: 16, scale: 0.98 }} animate={{ opacity: 1, y: 0, scale: 1 }} exit={{ opacity: 0, x: 40 }} transition={{ duration: 0.22 }}>
              <Icon name={x.kind === 'success' ? 'checkCircle' : x.kind === 'error' ? 'error' : x.kind === 'warning' ? 'warning' : 'info'} size={18} />
              <div>
                <div className="toast-title">{x.title}</div>
                {x.body && <div className="toast-body">{x.body}</div>}
              </div>
              <button className="icon-btn" onClick={() => setToasts((ts) => ts.filter((y) => y.id !== x.id))}><Icon name="close" size={14} /></button>
            </motion.div>
          ))}
        </AnimatePresence>
      </div>
      <ConfirmDialog state={confirmState} t={t} onDone={(v) => { confirmState?.resolve(v); setConfirmState(null); }} />
    </AppCtx.Provider>
  );
}

function ConfirmDialog({ state, onDone, t }: { state: (ConfirmOpts & { resolve: (v: boolean) => void }) | null; onDone: (v: boolean) => void; t: Ctx['t'] }) {
  const [checked, setChecked] = useState(false);
  useEffect(() => setChecked(false), [state]);
  return (
    <AnimatePresence>
      {state && (
        <motion.div className="modal-backdrop" initial={{ opacity: 0 }} animate={{ opacity: 1 }} exit={{ opacity: 0 }} onMouseDown={() => onDone(false)}>
          <motion.div className="modal" initial={{ opacity: 0, y: 12, scale: 0.98 }} animate={{ opacity: 1, y: 0, scale: 1 }} exit={{ opacity: 0, y: 8 }} transition={{ duration: 0.2 }} onMouseDown={(e) => e.stopPropagation()}>
            <div className="modal-head">
              <div className={`modal-icon ${state.danger ? 'danger' : ''}`}><Icon name={state.danger ? 'warning' : 'info'} size={18} /></div>
              <h3>{state.title}</h3>
            </div>
            <div className="modal-body">{state.body}</div>
            {state.requireCheck && (
              <label className="check-row">
                <input type="checkbox" checked={checked} onChange={(e) => setChecked(e.target.checked)} />
                <span>{state.requireCheck}</span>
              </label>
            )}
            <div className="modal-actions">
              <button className="btn ghost" onClick={() => onDone(false)}>{t('common.cancel')}</button>
              <button className={`btn ${state.danger ? 'danger' : 'primary'}`} disabled={!!state.requireCheck && !checked} onClick={() => onDone(true)}>
                {state.confirm ?? t('common.confirm')}
              </button>
            </div>
          </motion.div>
        </motion.div>
      )}
    </AnimatePresence>
  );
}
