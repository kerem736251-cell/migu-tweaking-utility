import { useEffect, useMemo, useState } from 'react';
import { Icon } from '../components/Icon';
import { Btn, Card, Empty, PageHeader, Spinner, Tabs, Toggle } from '../components/ui';
import { TweakList } from '../components/TweakList';
import { api, type AppxApp, type OptionalFeature, type StartupItem } from '../lib/api';
import { useApp } from '../lib/app';

type Tab = 'tweaks' | 'apps' | 'startup' | 'features';

export function Debloat() {
  const { t } = useApp();
  const [tab, setTab] = useState<Tab>('tweaks');
  const [q, setQ] = useState('');
  return (
    <>
      <PageHeader icon="debloat" title={t('nav.debloat')} subtitle={t('debloat.subtitle')} actions={tab === 'tweaks' && <SearchBox value={q} onChange={setQ} />} />
      <Tabs value={tab} onChange={setTab} tabs={[
        { id: 'tweaks', label: t('debloat.tabTweaks'), icon: 'sliders' },
        { id: 'apps', label: t('debloat.tabApps'), icon: 'layers' },
        { id: 'startup', label: t('debloat.tabStartup'), icon: 'power' },
        { id: 'features', label: t('debloat.tabFeatures'), icon: 'windows' },
      ]} />
      {tab === 'tweaks' && <TweakList category="debloat" search={q} />}
      {tab === 'apps' && <AppsPanel />}
      {tab === 'startup' && <StartupPanel />}
      {tab === 'features' && <FeaturesPanel />}
    </>
  );
}

export function SearchBox({ value, onChange, placeholder }: { value: string; onChange: (v: string) => void; placeholder?: string }) {
  const { t } = useApp();
  return (
    <div className="search">
      <Icon name="search" size={15} />
      <input value={value} onChange={(e) => onChange(e.target.value)} placeholder={placeholder ?? t('common.search')} />
      {value && <button className="icon-btn" onClick={() => onChange('')}><Icon name="close" size={13} /></button>}
    </div>
  );
}

function AppsPanel() {
  const { t, loc, catalog, confirm, toast, errorText } = useApp();
  const [apps, setApps] = useState<AppxApp[] | null>(null);
  const [sel, setSel] = useState<Set<string>>(new Set());
  const [busy, setBusy] = useState(false);
  const [q, setQ] = useState('');
  const [onlyKnown, setOnlyKnown] = useState(true);
  const known = useMemo(() => new Map((catalog?.knownApps ?? []).map((k) => [k.id.toLowerCase(), k])), [catalog]);
  const load = () => api.apps.list().then(setApps).catch((e) => { toast('error', t('debloat.appsLoadFailed'), errorText(e)); setApps([]); });
  useEffect(() => { load(); }, []);

  const list = (apps ?? []).filter((a) => (!onlyKnown || known.has(a.name.toLowerCase()) || a.removed) && (!q || a.name.toLowerCase().includes(q.toLowerCase()) || loc(known.get(a.name.toLowerCase())?.name).toLowerCase().includes(q.toLowerCase())));
  const selApps = list.filter((a) => sel.has(a.fullName) && !a.removed);

  const remove = async () => {
    const ok = await confirm({
      title: t('debloat.removeTitle', { n: selApps.length }), danger: true,
      body: <div><p>{t('debloat.removeBody')}</p><ul className="confirm-list">{selApps.map((a) => <li key={a.fullName}>{loc(known.get(a.name.toLowerCase())?.name) || a.name}</li>)}</ul></div>,
      confirm: t('debloat.remove'),
    });
    if (!ok) return;
    setBusy(true);
    try {
      const r = await api.apps.remove(selApps);
      const failed = r.filter((x) => !x.ok);
      toast(failed.length ? 'warning' : 'success', t('debloat.removed', { n: r.length - failed.length }), failed.map((f) => `${f.name}: ${f.error}`).join('\n') || undefined);
      setSel(new Set());
      await load();
    } catch (e) { toast('error', t('toast.operationFailed'), errorText(e)); } finally { setBusy(false); }
  };
  const restore = async (a: AppxApp) => {
    setBusy(true);
    try {
      const r = await api.apps.restore(a);
      toast(r.ok ? 'success' : 'info', r.ok ? t('debloat.restored', { name: a.name }) : t('debloat.restoreStore'));
      await load();
    } catch (e) { toast('error', t('toast.operationFailed'), errorText(e)); } finally { setBusy(false); }
  };

  return (
    <Card title={t('debloat.appsTitle')} icon="layers" actions={
      <>
        <SearchBox value={q} onChange={setQ} />
        <label className="check-inline"><input type="checkbox" checked={onlyKnown} onChange={(e) => setOnlyKnown(e.target.checked)} />{t('debloat.onlyKnown')}</label>
        <Btn kind="danger" icon="trash" disabled={!selApps.length} busy={busy} onClick={remove}>{t('debloat.removeN', { n: selApps.length })}</Btn>
      </>
    }>
      <p className="card-desc">{t('debloat.appsDesc')}</p>
      {!apps ? <div className="center-pad"><Spinner size={22} /></div> : list.length === 0 ? <Empty icon="checkCircle" title={t('common.noResults')} /> : (
        <div className="table">
          {list.map((a) => {
            const k = known.get(a.name.toLowerCase());
            return (
              <div key={a.fullName} className={`table-row ${a.removed ? 'dim' : ''}`}>
                {!a.removed ? <input type="checkbox" checked={sel.has(a.fullName)} onChange={(e) => { const n = new Set(sel); e.target.checked ? n.add(a.fullName) : n.delete(a.fullName); setSel(n); }} /> : <span style={{ width: 16 }} />}
                <div className="table-main">
                  <b>{loc(k?.name) || a.name}{k?.recommended && <span className="chip chip-rec"><Icon name="star" size={11} />{t('debloat.safeToRemove')}</span>}</b>
                  <small>{a.name} · {a.version} · {a.publisher}</small>
                  {k?.note && <small className="muted">{loc(k.note)}</small>}
                </div>
                {a.removed ? <Btn kind="ghost" icon="undo" busy={busy} onClick={() => restore(a)}>{t('debloat.restore')}</Btn> : <span className="status-pill st-applied"><span className="dot" />{t('debloat.installed')}</span>}
              </div>
            );
          })}
        </div>
      )}
    </Card>
  );
}

function StartupPanel() {
  const { t, toast, errorText, confirm } = useApp();
  const [items, setItems] = useState<StartupItem[] | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const load = () => api.startup.list().then(setItems).catch((e) => { toast('error', t('toast.operationFailed'), errorText(e)); setItems([]); });
  useEffect(() => { load(); }, []);
  const set = async (it: StartupItem, on: boolean) => {
    if (!on && /security|defender|windowsdefender|securityhealth/i.test(it.name + it.command)) {
      const ok = await confirm({ title: t('startup.securityTitle'), body: t('startup.securityBody'), danger: true, confirm: t('startup.disableAnyway') });
      if (!ok) return;
    }
    setBusy(it.id);
    try { await api.startup.set(it, on); toast('success', t(on ? 'startup.enabled' : 'startup.disabled', { name: it.name })); await load(); }
    catch (e) { toast('error', t('toast.operationFailed'), errorText(e)); } finally { setBusy(null); }
  };
  return (
    <Card title={t('startup.title')} icon="power" actions={<Btn kind="ghost" icon="refresh" onClick={load}>{t('common.refresh')}</Btn>}>
      <p className="card-desc">{t('startup.desc')}</p>
      {!items ? <div className="center-pad"><Spinner size={22} /></div> : items.length === 0 ? <Empty icon="power" title={t('startup.none')} /> : (
        <div className="table">
          {items.map((it) => (
            <div key={it.id} className="table-row">
              <div className="list-icon"><Icon name="power" size={14} /></div>
              <div className="table-main"><b>{it.name}</b><small className="mono">{it.command}</small></div>
              <span className="chip">{t('startup.src.' + it.source)}{it.admin && <Icon name="shield" size={11} />}</span>
              <Toggle on={it.enabled} busy={busy === it.id} onChange={(v) => set(it, v)} label={it.name} />
            </div>
          ))}
        </div>
      )}
    </Card>
  );
}

function FeaturesPanel() {
  const { t, toast, errorText, confirm } = useApp();
  const [items, setItems] = useState<OptionalFeature[] | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [q, setQ] = useState('');
  const load = () => api.features.list().then(setItems).catch((e) => { toast('error', t('toast.operationFailed'), errorText(e)); setItems([]); });
  useEffect(() => { load(); }, []);
  const set = async (f: OptionalFeature, on: boolean) => {
    const ok = await confirm({ title: t(on ? 'features.enableTitle' : 'features.disableTitle', { name: f.caption }), body: t('features.body'), confirm: t('common.confirm') });
    if (!ok) return;
    setBusy(f.name);
    try {
      const r = await api.features.set(f.name, on);
      toast('success', t(on ? 'features.enabled' : 'features.disabled', { name: f.caption }), r.restart ? t('toast.needsReboot') : undefined);
      await load();
    } catch (e) { toast('error', t('toast.operationFailed'), errorText(e)); } finally { setBusy(null); }
  };
  const list = (items ?? []).filter((f) => !q || (f.caption + f.name).toLowerCase().includes(q.toLowerCase()));
  return (
    <Card title={t('features.title')} icon="windows" actions={<SearchBox value={q} onChange={setQ} />}>
      <p className="card-desc">{t('features.desc')}</p>
      {!items ? <div className="center-pad"><Spinner size={22} /></div> : (
        <div className="table">
          {list.map((f) => (
            <div key={f.name} className="table-row">
              <div className="table-main"><b>{f.caption}</b><small className="mono">{f.name}</small></div>
              <Toggle on={f.state === 'enabled'} busy={busy === f.name} disabled={!!busy && busy !== f.name} onChange={(v) => set(f, v)} label={f.caption} />
            </div>
          ))}
        </div>
      )}
    </Card>
  );
}
