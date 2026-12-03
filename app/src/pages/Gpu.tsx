import { useEffect, useState } from 'react';
import { Icon } from '../components/Icon';
import { Btn, Card, Empty, LockedPanel, PageHeader, Spinner, Tabs, fmtBytes, StatusPill, TierBadge } from '../components/ui';
import { TweakList } from '../components/TweakList';
import { api, type DriverRow, type NvidiaLive } from '../lib/api';
import { useApp } from '../lib/app';

type Tab = 'tweaks' | 'drivers';

export function Gpu() {
  const { t, system, catalog, can } = useApp();
  const [tab, setTab] = useState<Tab>('tweaks');
  const nv = system?.gpus.filter((g) => g.vendor === 'nvidia') ?? [];
  const driverTier = catalog?.features.driverLibrary ?? 'member';
  return (
    <>
      <PageHeader icon="gpu" title={t('nav.gpu')} subtitle={t('gpu.subtitle')} />
      <GpuOverview />
      {system && nv.length === 0 && (
        <div className="callout warn"><Icon name="warning" size={16} /><div><b>{t('gpu.noNvidia')}</b><p>{t('gpu.noNvidiaBody')}</p></div></div>
      )}
      <Tabs value={tab} onChange={setTab} tabs={[
        { id: 'tweaks', label: t('gpu.tabTweaks'), icon: 'sliders' },
        { id: 'drivers', label: t('gpu.tabDrivers'), icon: 'download', locked: can(driverTier) ? undefined : driverTier },
      ]} />
      {tab === 'tweaks' && <><NpiPanel /><TweakList category="gpu" /></>}
      {tab === 'drivers' && (can(driverTier) ? <DriverLibrary /> : <LockedPanel tier={driverTier} feature={t('gpu.tabDrivers')} />)}
    </>
  );
}

function GpuOverview() {
  const { t, system } = useApp();
  const [live, setLive] = useState<NvidiaLive[] | null | undefined>(undefined);
  useEffect(() => {
    const load = () => api.gpu.live().then(setLive).catch(() => setLive(null));
    load();
    const id = setInterval(load, 5000);
    return () => clearInterval(id);
  }, []);
  const g = live?.[0];
  const sysGpu = system?.gpus.find((x) => x.vendor === 'nvidia');
  if (!sysGpu && !g) return null;
  return (
    <Card className="gpu-overview">
      <div className="gpu-head">
        <div className="gpu-badge"><Icon name="gpu" size={26} /></div>
        <div>
          <p className="eyebrow">{t('gpu.detected')}</p>
          <h2>{g?.name ?? sysGpu?.name}</h2>
          <p className="muted small">{t('hw.driver')} {g?.driver ?? sysGpu?.nvidiaDriver ?? '—'} · {sysGpu?.driverVersion}</p>
        </div>
      </div>
      <div className="spec-grid">
        <Spec label={t('gpu.vram')} value={g ? `${(g.memoryTotalMb / 1024).toFixed(0)} GB` : sysGpu ? fmtBytes(sysGpu.vramBytes) : '—'} />
        <Spec label={t('gpu.coreClock')} value={g ? `${g.maxGraphicsMhz} MHz` : '—'} />
        <Spec label={t('gpu.memClock')} value={g ? `${g.maxMemoryMhz} MHz` : '—'} />
        <Spec label={t('gpu.pcie')} value={g ? `Gen ${g.pcieGen} ×${g.pcieWidth}` : '—'} />
        <Spec label={t('gpu.temp')} value={g ? `${g.temperatureC} °C` : '—'} />
        <Spec label={t('gpu.power')} value={g ? `${g.powerDrawW.toFixed(0)} / ${g.powerLimitW.toFixed(0)} W` : '—'} />
      </div>
      {live === null && <p className="muted small">{t('gpu.noSmi')}</p>}
    </Card>
  );
}

const Spec = ({ label, value }: { label: string; value: string }) => <div className="spec"><span>{label}</span><b>{value}</b></div>;

function NpiPanel() {
  const { t, toast, errorText, refreshStatuses, catalog } = useApp();
  const [st, setSt] = useState<{ installed: boolean; state: Record<number, number> | null } | null>(null);
  const [busy, setBusy] = useState(false);
  const hasNv = catalog?.tweaks.some((x) => x.category === 'gpu' && x.actions?.some((a) => a.type === 'nvidia'));
  useEffect(() => { api.gpu.npiStatus().then(setSt); }, []);
  if (!hasNv || !st) return null;
  const read = async () => {
    setBusy(true);
    try {
      if (!st.installed) await api.gpu.npiInstall();
      await api.gpu.nvRefresh();
      setSt(await api.gpu.npiStatus());
      await refreshStatuses();
      toast('success', t('gpu.profileRead'));
    } catch (e) { toast('error', t('toast.operationFailed'), errorText(e)); } finally { setBusy(false); }
  };
  return (
    <div className="callout">
      <Icon name="sliders" size={16} />
      <div style={{ flex: 1 }}>
        <b>{t('gpu.npiTitle')}</b>
        <p>{st.installed ? (st.state ? t('gpu.npiReady') : t('gpu.npiNeedsRead')) : t('gpu.npiMissing')}</p>
      </div>
      <Btn icon={st.installed ? 'refresh' : 'download'} busy={busy} onClick={read}>{st.installed ? t('gpu.readProfile') : t('gpu.installNpi')}</Btn>
    </div>
  );
}

function DriverLibrary() {
  const { t, loc, toast, errorText, confirm, lang } = useApp();
  const [data, setData] = useState<{ current: string | null; history: { version: string; ts: number; from?: string }[]; drivers: DriverRow[] } | null>(null);
  const [progress, setProgress] = useState<Record<string, { got: number; total: number }>>({});
  const [busy, setBusy] = useState<string | null>(null);
  const [selected, setSelected] = useState<Record<string, string>>({});
  const [err, setErr] = useState<string | null>(null);

  const load = () => api.drivers.list().then((d) => { setData(d); setErr(null); }).catch((e) => setErr(errorText(e)));
  useEffect(() => {
    load();
    return window.migu.onDriverProgress((p) => {
      if (p.got !== undefined) setProgress((s) => ({ ...s, [p.id]: { got: p.got!, total: p.total ?? 0 } }));
      if (p.done || p.error) setProgress((s) => { const n = { ...s }; delete n[p.id]; return n; });
    });
  }, []);

  if (err) return <Empty icon="error" title={t('drivers.loadFailed')} body={err} action={<Btn icon="refresh" onClick={load}>{t('common.retry')}</Btn>} />;
  if (!data) return <div className="center-pad"><Spinner size={22} /></div>;
  if (!data.drivers.length) return <Empty icon="download" title={t('drivers.none')} />;

  // Group versions by driver name so users can pick from the version history.
  const families = new Map<string, DriverRow[]>();
  for (const d of data.drivers) families.set(d.name, [...(families.get(d.name) ?? []), d]);
  const dateFmt = (s: string | number) => new Date(s).toLocaleDateString(lang === 'de' ? 'de-DE' : 'en-US', { dateStyle: 'medium' });

  const download = async (d: DriverRow) => {
    setBusy(d.id);
    try { await api.drivers.download(d.id); toast('success', t('drivers.downloaded', { v: d.version })); await load(); }
    catch (e) { toast('error', t('drivers.downloadFailed'), errorText(e)); } finally { setBusy(null); }
  };
  const install = async (d: DriverRow) => {
    const rollback = !!data.current && parseFloat(d.version) < parseFloat(data.current);
    const ok = await confirm({
      title: t(rollback ? 'drivers.rollbackTitle' : 'drivers.installTitle', { v: d.version }),
      body: <div><p>{t('drivers.installBody')}</p><ul className="confirm-list"><li>{t('drivers.installStep1')}</li><li>{t('drivers.installStep2')}</li><li>{t('drivers.installStep3')}</li></ul></div>,
      confirm: t(rollback ? 'drivers.rollback' : 'drivers.install'),
    });
    if (!ok) return;
    setBusy(d.id);
    try {
      const r = await api.drivers.install(d.id);
      if (r.ok) toast('success', t('drivers.installed', { v: d.version }), t('toast.needsReboot'));
      else toast('warning', t('drivers.installUnconfirmed'), t('drivers.activeIs', { v: r.active ?? '?' }));
      await load();
    } catch (e) { toast('error', t('toast.operationFailed'), errorText(e)); } finally { setBusy(null); }
  };

  return (
    <div className="stack">
      <div className="callout">
        <Icon name="shield" size={16} />
        <div><b>{t('drivers.secureTitle')}</b><p>{t('drivers.secureBody')}</p></div>
        <span className="chip">{t('drivers.current')}: <b>{data.current ?? '—'}</b></span>
      </div>
      {[...families.entries()].map(([name, versions]) => {
        const d = versions.find((v) => v.id === selected[name]) ?? versions[0];
        const p = progress[d.id];
        return (
          <Card key={name} className="driver-card">
            <div className="driver-head">
              <div className="driver-icon"><Icon name="gpu" size={20} /></div>
              <div className="driver-title">
                <h3>{d.name} <span className="muted">{d.version}</span></h3>
                <div className="driver-tags">
                  <span className={`chip chip-${d.kind}`}>{t('drivers.kind.' + d.kind)}</span>
                  {d.tier !== 'member' && <TierBadge tier={d.tier} compact />}
                  <span className="chip"><Icon name="clock" size={11} />{dateFmt(d.releaseDate)}</span>
                  {d.sizeBytes ? <span className="chip">{fmtBytes(d.sizeBytes)}</span> : null}
                  <StatusPill status={d.installed ? 'applied' : 'not_applied'} />
                </div>
              </div>
              <div className="driver-actions">
                {versions.length > 1 && (
                  <select className="select" value={d.id} onChange={(e) => setSelected({ ...selected, [name]: e.target.value })}>
                    {versions.map((v) => <option key={v.id} value={v.id}>{v.version} · {dateFmt(v.releaseDate)}{v.installed ? ' ✓' : ''}</option>)}
                  </select>
                )}
                {p ? (
                  <>
                    <div className="progress"><div style={{ width: `${p.total ? (p.got / p.total) * 100 : 5}%` }} /></div>
                    <span className="muted small">{fmtBytes(p.got)}{p.total ? ' / ' + fmtBytes(p.total) : ''}</span>
                    <Btn kind="ghost" icon="close" onClick={() => api.drivers.cancel(d.id)}>{t('common.cancel')}</Btn>
                  </>
                ) : d.installed ? <span className="status-pill st-applied"><span className="dot" />{t('drivers.isInstalled')}</span>
                  : d.downloaded ? (
                    <>
                      <Btn kind="primary" icon="play" busy={busy === d.id} onClick={() => install(d)}>{t(data.current && parseFloat(d.version) < parseFloat(data.current) ? 'drivers.rollback' : 'drivers.install')}</Btn>
                      <Btn kind="ghost" icon="trash" onClick={() => api.drivers.remove(d.id).then(load)} />
                    </>
                  ) : <Btn kind="primary" icon="download" busy={busy === d.id} onClick={() => download(d)}>{t('drivers.download')}</Btn>}
              </div>
            </div>
            <div className="driver-body">
              <p>{loc(d.description)}</p>
              <div className="driver-specs">
                <div><span>{t('drivers.gpus')}</span><b>{d.supportedGpus}</b></div>
                <div><span>{t('drivers.windows')}</span><b>{d.supportedWindows}</b></div>
                <div><span>{t('drivers.signer')}</span><b>{d.signer}</b></div>
              </div>
              <details className="changelog"><summary>{t('drivers.changelog')}</summary><p className="pre">{loc(d.changelog)}</p></details>
            </div>
          </Card>
        );
      })}
      {data.history.length > 0 && (
        <Card title={t('drivers.history')} icon="clock">
          <div className="list compact">
            {data.history.map((h, i) => (
              <div className="list-row" key={i}>
                <div className="list-icon ok"><Icon name="check" size={14} /></div>
                <div className="list-text"><b>{h.version}</b><small>{dateFmt(h.ts)}{h.from ? ` · ${t('drivers.from')} ${h.from}` : ''}</small></div>
              </div>
            ))}
          </div>
        </Card>
      )}
    </div>
  );
}
