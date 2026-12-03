import { useEffect, useMemo, useState } from 'react';
import { Icon } from '../components/Icon';
import { Btn, Card, Empty, LockedPanel, LockBadge, PageHeader, Spinner, StatusPill, Tabs, TierBadge } from '../components/ui';
import { SearchBox } from './Debloat';
import { api, type BiosDump, type BiosSetting, type BiosStatus } from '../lib/api';
import { useApp } from '../lib/app';
import type { BiosTweak } from '../../shared/types';

type Tab = 'tweaks' | 'all' | 'backups';

export function Bios() {
  const { t, catalog, can, system } = useApp();
  const gate = catalog?.features.bios ?? 'vip';
  if (!can(gate)) return (<><PageHeader icon="bios" title={t('nav.bios')} subtitle={t('bios.subtitle')} /><LockedPanel tier={gate} feature={t('nav.bios')} /></>);
  return <BiosInner amiLikely={/american megatrends|ami/i.test(system?.board.biosVendor ?? '')} />;
}

function BiosInner({ amiLikely }: { amiLikely: boolean }) {
  const { t, loc, catalog, can, toast, errorText, confirm, system, lang } = useApp();
  const [status, setStatus] = useState<BiosStatus | null>(null);
  const [dump, setDump] = useState<BiosDump | null>(null);
  const [reading, setReading] = useState(false);
  const [applying, setApplying] = useState(false);
  const [tab, setTab] = useState<Tab>('tweaks');
  const [pendingRaw, setPendingRaw] = useState<Record<number, string>>({});
  const [q, setQ] = useState('');
  const [needsRestart, setNeedsRestart] = useState(false);
  const rawAllowed = can(catalog?.features.biosRawEditor ?? 'developer');

  useEffect(() => { api.bios.status().then((s) => { setStatus(s); setDump(s.dump); }).catch((e) => toast('error', t('toast.operationFailed'), errorText(e))); }, []);

  const choose = async () => { try { const s = await api.bios.choose(); setStatus({ ...s, dump }); } catch (e) { toast('error', t('toast.operationFailed'), errorText(e)); } };
  const read = async () => {
    setReading(true);
    try { setDump(await api.bios.read()); setStatus(await api.bios.status()); toast('success', t('bios.readOk')); }
    catch (e) { toast('error', t('bios.readFailed'), errorText(e)); } finally { setReading(false); }
  };

  const matches = useMemo(() => {
    if (!dump) return [] as { tw: BiosTweak; setting?: BiosSetting; target?: string; current?: string; applied: boolean }[];
    return (catalog?.bios ?? []).map((tw) => {
      const re = new RegExp(tw.questionPattern, 'i');
      const optRe = new RegExp(tw.targetOptionPattern, 'i');
      const setting = dump.settings.find((s) => re.test(s.question) && s.options.some((o) => optRe.test(o.label)));
      const target = setting?.options.find((o) => optRe.test(o.label))?.value;
      const current = setting?.options.find((o) => o.current)?.value;
      return { tw, setting, target, current, applied: !!setting && current === target };
    });
  }, [dump, catalog]);

  const apply = async (changes: { index: number; option?: string; numeric?: string }[], raw: boolean, names: string[]) => {
    const ok = await confirm({
      title: t('bios.applyTitle', { n: changes.length }), danger: true,
      body: (
        <div>
          <ul className="confirm-list">{names.map((n, i) => <li key={i}>{n}</li>)}</ul>
          <div className="callout warn"><Icon name="warning" size={15} /><p>{t('bios.applyWarning')}</p></div>
          <p className="muted small">{t('bios.backupNote')}</p>
        </div>
      ),
      requireCheck: t('bios.ack'),
      confirm: t('bios.apply'),
    });
    if (!ok) return;
    setApplying(true);
    try {
      const r = await api.bios.apply(changes, raw);
      setDump(r.dump);
      setPendingRaw({});
      setNeedsRestart(true);
      if (r.ok) toast('success', t('bios.applied', { n: changes.length }), t('toast.needsReboot'));
      else toast('error', t('bios.notConfirmed'), r.results.filter((x) => !x.ok).map((x) => x.question).join(', ') + (r.output ? '\n' + r.output.slice(-300) : ''));
      setStatus(await api.bios.status());
    } catch (e) { toast('error', t('toast.operationFailed'), errorText(e)); } finally { setApplying(false); }
  };

  const restore = async (file: string) => {
    const ok = await confirm({ title: t('bios.restoreTitle'), body: t('bios.restoreBody', { file }), danger: true, requireCheck: t('bios.ack'), confirm: t('bios.restore') });
    if (!ok) return;
    setApplying(true);
    try {
      const r = await api.bios.restore(file);
      if (r.dump) setDump(r.dump);
      setNeedsRestart(true);
      toast(r.ok ? 'success' : 'error', r.ok ? t('bios.restored') : t('bios.restoreFailed'), r.ok ? t('toast.needsReboot') : r.output.slice(-300));
    } catch (e) { toast('error', t('toast.operationFailed'), errorText(e)); } finally { setApplying(false); }
  };

  const dateFmt = (ts: number) => new Date(ts).toLocaleString(lang === 'de' ? 'de-DE' : 'en-US', { dateStyle: 'medium', timeStyle: 'short' });
  const pendingTweaks = matches.filter((m) => m.setting && !m.applied && can(m.tw.tier));

  return (
    <>
      <PageHeader icon="bios" title={t('nav.bios')} subtitle={t('bios.subtitle')} actions={status?.configured && <Btn kind="primary" icon="refresh" busy={reading} onClick={read}>{dump ? t('bios.reread') : t('bios.read')}</Btn>} />

      {needsRestart && <div className="callout warn"><Icon name="restart" size={16} /><div><b>{t('bios.restartTitle')}</b><p>{t('bios.restartBody')}</p></div></div>}

      <div className="bios-top">
        <Card title={t('bios.compat')} icon="shield">
          <div className="kv">
            <div><span>{t('bios.board')}</span><b>{system ? `${system.board.manufacturer} ${system.board.product}` : '—'}</b></div>
            <div><span>{t('bios.vendor')}</span><b>{system?.board.biosVendor || '—'}</b></div>
            <div><span>{t('bios.version')}</span><b>{system?.board.biosVersion || '—'}</b></div>
            <div><span>{t('bios.engine')}</span><b>AMI SCEWIN</b></div>
          </div>
          <div className={`callout ${amiLikely ? '' : 'warn'}`}>
            <Icon name={amiLikely ? 'checkCircle' : 'warning'} size={15} />
            <p>{amiLikely ? t('bios.amiYes') : t('bios.amiNo')}</p>
          </div>
        </Card>
        <Card title={t('bios.scewin')} icon="folder">
          {!status ? <Spinner /> : status.configured ? (
            <>
              <div className="kv">
                <div><span>{t('bios.location')}</span><b className="mono small">{status.dir}</b></div>
                <div><span>{t('bios.drivers')}</span><b>{status.drivers.length ? status.drivers.join(', ') : t('bios.driversMissing')}</b></div>
                <div><span>{t('bios.lastRead')}</span><b>{dump ? dateFmt(dump.readAt) : t('bios.never')}</b></div>
                <div><span>{t('bios.settingsFound')}</span><b>{dump?.settings.length ?? '—'}</b></div>
              </div>
              <Btn kind="ghost" icon="folder" onClick={choose}>{t('bios.change')}</Btn>
            </>
          ) : (
            <div className="stack-sm">
              <p className="muted">{t('bios.setupBody')}</p>
              <Btn kind="primary" icon="folder" onClick={choose}>{t('bios.select')}</Btn>
            </div>
          )}
        </Card>
      </div>

      {!dump ? (status?.configured && <Empty icon="bios" title={t('bios.readFirstTitle')} body={t('bios.readFirstBody')} action={<Btn kind="primary" icon="refresh" busy={reading} onClick={read}>{t('bios.read')}</Btn>} />) : (
        <>
          <Tabs value={tab} onChange={setTab} tabs={[
            { id: 'tweaks', label: t('bios.tabTweaks'), icon: 'zap' },
            { id: 'all', label: t('bios.tabAll'), icon: 'sliders', locked: rawAllowed ? undefined : catalog?.features.biosRawEditor },
            { id: 'backups', label: t('bios.tabBackups'), icon: 'undo' },
          ]} />

          {tab === 'tweaks' && (
            <Card title={t('bios.tweaksTitle')} icon="zap" actions={pendingTweaks.length > 0 && (
              <Btn kind="primary" icon="zap" busy={applying} onClick={() => apply(pendingTweaks.map((m) => ({ index: m.setting!.index, option: m.target! })), false, pendingTweaks.map((m) => `${loc(m.tw.title)} → ${m.setting!.options.find((o) => o.value === m.target)?.label}`))}>
                {t('bios.applyAll', { n: pendingTweaks.length })}
              </Btn>
            )}>
              <div className="tweak-rows">
                {matches.map(({ tw, setting, target, current, applied }) => {
                  const locked = !can(tw.tier);
                  const cur = setting?.options.find((o) => o.value === current)?.label;
                  const tgt = setting?.options.find((o) => o.value === target)?.label;
                  return (
                    <div key={tw.id} className={`tweak-row ${locked ? 'locked' : ''}`}>
                      <div className="tweak-main">
                        <div className="tweak-text">
                          <div className="tweak-title">{loc(tw.title)}{tw.recommended && <span className="chip chip-rec"><Icon name="star" size={11} />{t('tweak.recommended')}</span>}<span className="chip"><Icon name="restart" size={11} />{t('restartShort.reboot')}</span></div>
                          <div className="tweak-desc">{loc(tw.description)}</div>
                          <div className="tweak-desc"><b>{t('tweak.consequences')}:</b> {loc(tw.consequences)}</div>
                          {setting && <div className="bios-q mono">{setting.question}: {cur} → {tgt}</div>}
                        </div>
                        <div className="tweak-side">
                          {locked ? <LockBadge tier={tw.tier} /> : !setting ? <StatusPill status="unavailable" /> : (
                            <>
                              {tw.tier !== 'member' && <TierBadge tier={tw.tier} compact />}
                              <StatusPill status={applied ? 'applied' : 'not_applied'} />
                              {!applied && <Btn busy={applying} onClick={() => apply([{ index: setting.index, option: target! }], false, [`${loc(tw.title)} → ${tgt}`])}>{t('tweak.apply')}</Btn>}
                            </>
                          )}
                        </div>
                      </div>
                    </div>
                  );
                })}
              </div>
            </Card>
          )}

          {tab === 'all' && (!rawAllowed ? <LockedPanel tier={catalog?.features.biosRawEditor ?? 'developer'} feature={t('bios.tabAll')} /> : (
            <Card title={t('bios.allTitle', { n: dump.settings.length })} icon="sliders" actions={
              <>
                <SearchBox value={q} onChange={setQ} />
                <Btn kind="primary" disabled={!Object.keys(pendingRaw).length} busy={applying} onClick={() => {
                  const ch = Object.entries(pendingRaw).map(([i, v]) => {
                    const s = dump.settings.find((x) => x.index === Number(i))!;
                    return s.numeric ? { index: s.index, numeric: v } : { index: s.index, option: v };
                  });
                  apply(ch, true, ch.map((c) => { const s = dump.settings.find((x) => x.index === c.index)!; return `${s.question} → ${c.option ? s.options.find((o) => o.value === c.option)?.label : c.numeric}`; }));
                }}>{t('bios.applyChanges', { n: Object.keys(pendingRaw).length })}</Btn>
              </>
            }>
              <div className="callout warn"><Icon name="warning" size={15} /><p>{t('bios.rawWarning')}</p></div>
              <div className="table">
                {dump.settings.filter((s) => !q || s.question.toLowerCase().includes(q.toLowerCase())).slice(0, 400).map((s) => {
                  const cur = s.options.find((o) => o.current)?.value ?? s.numeric?.value ?? '';
                  const val = pendingRaw[s.index] ?? cur;
                  return (
                    <div key={s.index} className={`table-row ${pendingRaw[s.index] !== undefined ? 'changed' : ''}`}>
                      <div className="table-main"><b>{s.question}</b><small className="mono">Token {s.token} · Offset {s.offset} · {t('bios.default')}: {s.biosDefault}</small>{s.help && <small className="muted">{s.help}</small>}</div>
                      {s.options.length ? (
                        <select className="select" value={val} onChange={(e) => setPendingRaw((p) => { const n = { ...p }; if (e.target.value === cur) delete n[s.index]; else n[s.index] = e.target.value; return n; })}>
                          {s.options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
                        </select>
                      ) : s.numeric ? (
                        <input className="input small" value={val} onChange={(e) => setPendingRaw((p) => { const n = { ...p }; if (e.target.value === cur) delete n[s.index]; else n[s.index] = e.target.value; return n; })} />
                      ) : <span className="muted small">—</span>}
                    </div>
                  );
                })}
              </div>
            </Card>
          ))}

          {tab === 'backups' && (
            <Card title={t('bios.backupsTitle')} icon="undo">
              <p className="card-desc">{t('bios.backupsDesc')}</p>
              <div className="table">
                {(status?.backups ?? []).map((b) => (
                  <div key={b.file} className="table-row">
                    <div className="list-icon"><Icon name={b.original ? 'shield' : 'clock'} size={14} /></div>
                    <div className="table-main"><b>{dateFmt(b.ts)}{b.original && <span className="chip chip-rec">{t('bios.original')}</span>}</b><small className="mono">{b.file}</small></div>
                    <Btn kind="ghost" icon="undo" busy={applying} onClick={() => restore(b.file)}>{t('bios.restore')}</Btn>
                  </div>
                ))}
              </div>
            </Card>
          )}
        </>
      )}
    </>
  );
}
