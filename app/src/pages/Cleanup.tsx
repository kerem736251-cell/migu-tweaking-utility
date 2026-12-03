import { useEffect, useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import { Icon } from '../components/Icon';
import { Btn, Card, PageHeader, Spinner, fmtBytes } from '../components/ui';
import { api } from '../lib/api';
import { useApp } from '../lib/app';
import type { CleanupCategoryId, CleanupScan, SystemInfo } from '../../shared/types';

const CATS: { id: CleanupCategoryId; icon: string; group: 'system' | 'cache' | 'personal' }[] = [
  { id: 'userTemp', icon: 'folder', group: 'system' },
  { id: 'winTemp', icon: 'folder', group: 'system' },
  { id: 'wuCache', icon: 'download', group: 'system' },
  { id: 'doCache', icon: 'globe', group: 'system' },
  { id: 'crashDumps', icon: 'error', group: 'system' },
  { id: 'winLogs', icon: 'logs', group: 'system' },
  { id: 'dxShader', icon: 'gpu', group: 'cache' },
  { id: 'nvShader', icon: 'gpu', group: 'cache' },
  { id: 'amdShader', icon: 'gpu', group: 'cache' },
  { id: 'thumbCache', icon: 'eye', group: 'cache' },
  { id: 'browserCache', icon: 'globe', group: 'cache' },
  { id: 'recycleBin', icon: 'trash', group: 'personal' },
];
const DEFAULT_SEL: CleanupCategoryId[] = ['userTemp', 'winTemp', 'dxShader', 'nvShader', 'amdShader', 'crashDumps'];

export function Cleanup() {
  const { t, toast, errorText, confirm, system } = useApp();
  const [sel, setSel] = useState<Set<CleanupCategoryId>>(new Set(DEFAULT_SEL));
  const [scans, setScans] = useState<Partial<Record<CleanupCategoryId, CleanupScan>>>({});
  const [scanning, setScanning] = useState(false);
  const [cleaning, setCleaning] = useState(false);
  const [preview, setPreview] = useState<CleanupScan | null>(null);
  const [dism, setDism] = useState(false);
  const [sys, setSys] = useState<SystemInfo | null>(system);

  const scan = async (ids: CleanupCategoryId[] = CATS.map((c) => c.id)) => {
    setScanning(true);
    try {
      const r = await api.cleanup.scan(ids);
      setScans((s) => ({ ...s, ...Object.fromEntries(r.map((x) => [x.id, x])) }));
    } catch (e) { toast('error', t('toast.operationFailed'), errorText(e)); } finally { setScanning(false); }
  };
  useEffect(() => { scan(); }, []);

  const selected = [...sel].filter((id) => scans[id] && (scans[id]!.bytes > 0 || id === 'doCache'));
  const total = selected.reduce((s, id) => s + (scans[id]?.bytes ?? 0), 0);
  const recommendations = CATS.filter((c) => c.group !== 'personal' && (scans[c.id]?.bytes ?? 0) > 200 * 1048576)
    .sort((a, b) => (scans[b.id]?.bytes ?? 0) - (scans[a.id]?.bytes ?? 0));

  const clean = async () => {
    const hasBin = selected.includes('recycleBin');
    const ok = await confirm({
      title: t('cleanup.confirmTitle', { size: fmtBytes(total) }), danger: hasBin,
      body: (
        <div>
          <p>{t('cleanup.confirmBody')}</p>
          <ul className="confirm-list">
            {selected.map((id) => <li key={id}><b>{t('cleanup.cat.' + id)}</b> — {fmtBytes(scans[id]!.bytes)}{scans[id]!.files ? ` · ${scans[id]!.files} ${t('cleanup.files')}` : ''}</li>)}
          </ul>
          {selected.some((id) => scans[id]?.admin) && <p className="muted small"><Icon name="shield" size={12} /> {t('cleanup.adminNote')}</p>}
        </div>
      ),
      requireCheck: hasBin ? t('cleanup.binAck') : undefined,
      confirm: t('cleanup.clean'),
    });
    if (!ok) return;
    setCleaning(true);
    try {
      const r = await api.cleanup.clean(selected);
      const freed = r.reduce((s, x) => s + x.freedBytes, 0);
      const errs = r.filter((x) => x.error);
      toast(errs.length ? 'warning' : 'success', t('cleanup.done', { size: fmtBytes(freed) }),
        [t('cleanup.doneDetail', { d: r.reduce((s, x) => s + x.deleted, 0), s: r.reduce((s, x) => s + x.skipped, 0) }), ...errs.map((e) => `${t('cleanup.cat.' + e.id)}: ${e.error}`)].join('\n'));
      await scan(selected);
      setSys(await api.system(true));
    } catch (e) { toast('error', t('toast.operationFailed'), errorText(e)); } finally { setCleaning(false); }
  };

  const runDism = async () => {
    const ok = await confirm({ title: t('cleanup.dismTitle'), body: t('cleanup.dismBody'), confirm: t('common.start') });
    if (!ok) return;
    setDism(true);
    try { await api.cleanup.component(); toast('success', t('cleanup.dismDone')); setSys(await api.system(true)); }
    catch (e) { toast('error', t('toast.operationFailed'), errorText(e)); } finally { setDism(false); }
  };

  return (
    <>
      <PageHeader icon="cleanup" title={t('nav.cleanup')} subtitle={t('cleanup.subtitle')} actions={
        <>
          <Btn kind="ghost" icon="refresh" busy={scanning} onClick={() => scan()}>{t('cleanup.rescan')}</Btn>
          <Btn kind="primary" icon="cleanup" busy={cleaning} disabled={!selected.length || scanning} onClick={clean}>{t('cleanup.cleanSelected', { size: fmtBytes(total) })}</Btn>
        </>
      } />

      <div className="cleanup-top">
        <Card title={t('cleanup.storage')} icon="storage">
          <div className="drives">
            {(sys?.drives ?? []).map((d) => {
              const used = d.totalBytes - d.freeBytes;
              const pct = d.totalBytes ? (used / d.totalBytes) * 100 : 0;
              return (
                <div key={d.name} className="drive">
                  <div className="drive-top"><b>{d.name}</b><span className="muted small">{t('cleanup.free', { free: fmtBytes(d.freeBytes), total: fmtBytes(d.totalBytes) })}</span></div>
                  <div className={`progress ${pct > 90 ? 'danger' : ''}`}><div style={{ width: `${pct}%` }} /></div>
                </div>
              );
            })}
          </div>
          <div className="row-between">
            <div><b>{t('cleanup.dism')}</b><p className="muted small">{t('cleanup.dismDesc')}</p></div>
            <Btn icon="layers" busy={dism} onClick={runDism}>{dism ? t('cleanup.dismRunning') : t('common.start')}</Btn>
          </div>
        </Card>
        <Card title={t('cleanup.recommendations')} icon="star">
          {recommendations.length === 0 ? <p className="muted">{scanning ? t('cleanup.scanning') : t('cleanup.noRecs')}</p> : (
            <div className="list compact">
              {recommendations.slice(0, 4).map((c) => (
                <div key={c.id} className="list-row">
                  <div className="list-icon"><Icon name={c.icon} size={14} /></div>
                  <div className="list-text"><b>{t('cleanup.cat.' + c.id)}</b><small>{t('cleanup.recText', { size: fmtBytes(scans[c.id]!.bytes) })}</small></div>
                  {!sel.has(c.id) && <Btn kind="ghost" icon="plus" onClick={() => setSel(new Set([...sel, c.id]))}>{t('cleanup.select')}</Btn>}
                </div>
              ))}
            </div>
          )}
        </Card>
      </div>

      {(['system', 'cache', 'personal'] as const).map((g) => (
        <Card key={g} title={t('cleanup.group.' + g)}>
          <div className="clean-grid">
            {CATS.filter((c) => c.group === g).map((c) => {
              const s = scans[c.id];
              const on = sel.has(c.id);
              return (
                <div key={c.id} className={`clean-item ${on ? 'on' : ''}`}>
                  <label className="clean-check">
                    <input type="checkbox" checked={on} onChange={(e) => { const n = new Set(sel); e.target.checked ? n.add(c.id) : n.delete(c.id); setSel(n); }} />
                    <div className="clean-icon"><Icon name={c.icon} size={16} /></div>
                    <div className="clean-text">
                      <b>{t('cleanup.cat.' + c.id)}{s?.admin && <Icon name="shield" size={12} />}</b>
                      <small>{t('cleanup.desc.' + c.id)}</small>
                    </div>
                  </label>
                  <div className="clean-side">
                    {!s ? <Spinner size={14} /> : <b className="clean-size">{fmtBytes(s.bytes)}</b>}
                    {s && s.files > 0 && <button className="link small" onClick={() => setPreview(s)}>{t('cleanup.preview', { n: s.files })}</button>}
                    {s?.partial && <span className="muted small" title={t('cleanup.partial')}><Icon name="info" size={12} /></span>}
                  </div>
                </div>
              );
            })}
          </div>
        </Card>
      ))}

      <AnimatePresence>
        {preview && (
          <motion.div className="modal-backdrop" initial={{ opacity: 0 }} animate={{ opacity: 1 }} exit={{ opacity: 0 }} onMouseDown={() => setPreview(null)}>
            <motion.div className="modal wide" initial={{ y: 12, opacity: 0 }} animate={{ y: 0, opacity: 1 }} exit={{ y: 8, opacity: 0 }} onMouseDown={(e) => e.stopPropagation()}>
              <div className="modal-head"><div className="modal-icon"><Icon name="eye" size={18} /></div><h3>{t('cleanup.previewTitle', { name: t('cleanup.cat.' + preview.id) })}</h3></div>
              <p className="muted small">{t('cleanup.previewInfo', { n: preview.files, size: fmtBytes(preview.bytes), shown: preview.preview.length })}</p>
              <p className="muted small mono">{preview.roots.join(' · ')}</p>
              <div className="file-list">
                {preview.preview.map((f, i) => <div key={i} className="file-row"><span className="mono">{f.path}</span><b>{fmtBytes(f.bytes)}</b></div>)}
              </div>
              <div className="modal-actions"><button className="btn secondary" onClick={() => setPreview(null)}>{t('common.close')}</button></div>
            </motion.div>
          </motion.div>
        )}
      </AnimatePresence>
    </>
  );
}
