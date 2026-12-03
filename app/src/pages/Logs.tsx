import { useEffect, useMemo, useState } from 'react';
import { Icon } from '../components/Icon';
import { Btn, Card, Empty, PageHeader } from '../components/ui';
import { SearchBox } from './Debloat';
import { api } from '../lib/api';
import { useApp } from '../lib/app';
import type { LogEntry, LogLevel, LogType } from '../../shared/types';

const LEVELS: LogLevel[] = ['success', 'info', 'warning', 'error'];
const TYPES: LogType[] = ['tweak_apply', 'tweak_revert', 'cleanup', 'driver_download', 'driver_install', 'update', 'auth', 'bios', 'gpu', 'apps', 'system', 'error'];

export function Logs() {
  const { t, toast, confirm, lang, logText } = useApp();
  const [logs, setLogs] = useState<LogEntry[]>([]);
  const [q, setQ] = useState('');
  const [levels, setLevels] = useState<Set<LogLevel>>(new Set(LEVELS));
  const [type, setType] = useState<LogType | 'all'>('all');
  const [range, setRange] = useState<'all' | '24h' | '7d' | '30d'>('all');
  const [open, setOpen] = useState<string | null>(null);

  useEffect(() => {
    api.logs.list().then(setLogs);
    return window.migu.onLog((e) => setLogs((l) => [e, ...l]));
  }, []);

  const text = (e: LogEntry) => logText(e);
  const filtered = useMemo(() => {
    const since = range === 'all' ? 0 : Date.now() - { '24h': 1, '7d': 7, '30d': 30 }[range] * 86400_000;
    const qq = q.toLowerCase();
    return logs.filter((e) => levels.has(e.level) && (type === 'all' || e.type === type) && e.ts >= since &&
      (!qq || `${text(e)} ${e.message} ${e.details ?? ''}`.toLowerCase().includes(qq)));
  }, [logs, q, levels, type, range, lang]); // eslint-disable-line

  const exp = async (f: 'json' | 'csv' | 'txt') => {
    const p = await api.logs.export(f, filtered);
    if (p) toast('success', t('logs.exported'), p);
  };
  const clear = async () => {
    if (!(await confirm({ title: t('logs.clearTitle'), body: t('logs.clearBody'), danger: true, confirm: t('logs.clear') }))) return;
    await api.logs.clear(); setLogs([]);
  };
  const counts = Object.fromEntries(LEVELS.map((l) => [l, logs.filter((e) => e.level === l).length]));

  return (
    <>
      <PageHeader icon="logs" title={t('nav.logs')} subtitle={t('logs.subtitle')} actions={
        <>
          <Btn kind="ghost" icon="export" onClick={() => exp('txt')}>TXT</Btn>
          <Btn kind="ghost" icon="export" onClick={() => exp('csv')}>CSV</Btn>
          <Btn kind="ghost" icon="export" onClick={() => exp('json')}>JSON</Btn>
          <Btn kind="ghost" icon="trash" onClick={clear}>{t('logs.clear')}</Btn>
        </>
      } />
      <div className="log-filters">
        <SearchBox value={q} onChange={setQ} placeholder={t('logs.search')} />
        <div className="seg">
          {LEVELS.map((l) => (
            <button key={l} className={`seg-btn lvl-${l} ${levels.has(l) ? 'on' : ''}`} onClick={() => { const n = new Set(levels); n.has(l) ? n.delete(l) : n.add(l); setLevels(n); }}>
              <span className="dot" />{t('level.' + l)} <small>{counts[l]}</small>
            </button>
          ))}
        </div>
        <select className="select" value={type} onChange={(e) => setType(e.target.value as any)}>
          <option value="all">{t('logs.allTypes')}</option>
          {TYPES.map((x) => <option key={x} value={x}>{t('logtype.' + x)}</option>)}
        </select>
        <select className="select" value={range} onChange={(e) => setRange(e.target.value as any)}>
          <option value="all">{t('logs.anyTime')}</option>
          <option value="24h">{t('logs.last24h')}</option>
          <option value="7d">{t('logs.last7d')}</option>
          <option value="30d">{t('logs.last30d')}</option>
        </select>
      </div>
      <Card>
        {filtered.length === 0 ? <Empty icon="logs" title={logs.length ? t('common.noResults') : t('logs.empty')} /> : (
          <div className="log-list">
            {filtered.slice(0, 1000).map((e) => (
              <div key={e.id} className={`log-row lvl-${e.level} ${open === e.id ? 'open' : ''}`} onClick={() => setOpen(open === e.id ? null : e.id)}>
                <span className="log-ico"><Icon name={e.level === 'success' ? 'checkCircle' : e.level === 'error' ? 'error' : e.level === 'warning' ? 'warning' : 'info'} size={15} /></span>
                <span className="log-time mono">{new Date(e.ts).toLocaleString(lang === 'de' ? 'de-DE' : 'en-US')}</span>
                <span className="chip">{t('logtype.' + e.type)}</span>
                <span className="log-msg">{text(e)}</span>
                {e.details && <Icon name="chevronDown" size={14} />}
                {open === e.id && e.details && <pre className="log-details">{e.details}</pre>}
              </div>
            ))}
          </div>
        )}
      </Card>
    </>
  );
}
