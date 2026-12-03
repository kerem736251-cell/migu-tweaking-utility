import { useEffect, useMemo, useState } from 'react';
import { motion } from 'framer-motion';
import { Icon } from '../components/Icon';
import { Btn, Card, Empty, TierBadge, LockBadge, Spinner, fmtBytes, TIER_ICON } from '../components/ui';
import { SocialButtons } from '../components/Social';
import { api } from '../lib/api';
import { useApp, type Page } from '../lib/app';
import { hasTier, TIERS, type LogEntry, type Tier } from '../../shared/types';

const QUICK: { id: Page; icon: string }[] = [
  { id: 'bios', icon: 'bios' }, { id: 'gpu', icon: 'gpu' }, { id: 'debloat', icon: 'debloat' },
  { id: 'windows', icon: 'windows' }, { id: 'cleanup', icon: 'cleanup' },
];

export function Home() {
  const { t, loc, session, system, catalog, content, statuses, go, runTweaks, busyTweaks, confirm, lang, logText } = useApp();
  const [logs, setLogs] = useState<LogEntry[]>([]);
  const [history, setHistory] = useState<{ id: string; action: 'apply' | 'revert'; ts: number }[]>([]);
  const [version, setVersion] = useState('');

  useEffect(() => {
    api.logs.list().then((l) => setLogs(l.slice(0, 6)));
    api.history().then((h) => setHistory(h.recentTweaks.slice(0, 5)));
    api.app.info().then((i) => setVersion(i.version));
    return window.migu.onLog((e) => setLogs((l) => [e, ...l].slice(0, 6)));
  }, [statuses]);

  const recommended = useMemo(() => (catalog?.tweaks ?? [])
    .filter((tw) => tw.recommended && tw.actions && (statuses[tw.id] === 'not_applied' || statuses[tw.id] === 'partial'))
    .slice(0, 5), [catalog, statuses]);
  const tweakName = (id: string) => loc(catalog?.tweaks.find((x) => x.id === id)?.title) || id;
  const dateFmt = (ts: number | string) => new Date(ts).toLocaleString(lang === 'de' ? 'de-DE' : 'en-US', { dateStyle: 'medium', timeStyle: 'short' });
  const hour = new Date().getHours();
  const greet = t(hour < 12 ? 'home.morning' : hour < 18 ? 'home.afternoon' : 'home.evening');
  const nvGpu = system?.gpus.find((g) => g.vendor === 'nvidia') ?? system?.gpus[0];

  const applyRecommended = async () => {
    const ok = await confirm({
      title: t('home.applyRecommendedTitle', { n: recommended.length }),
      body: <ul className="confirm-list">{recommended.map((tw) => <li key={tw.id}>{loc(tw.title)} <span className="muted small">— {loc(tw.consequences)}</span></li>)}</ul>,
      confirm: t('tweak.apply'),
    });
    if (ok) await runTweaks('apply', recommended.map((r) => r.id));
  };

  if (!session) return null;
  const tierFeatures = (tier: Tier) => t('home.featuresOf.' + tier);

  return (
    <div className="home">
      <motion.div className="hero" initial={{ opacity: 0, y: 10 }} animate={{ opacity: 1, y: 0 }}>
        <div className="hero-left">
          <div className="hero-avatar">
            {session.user.avatarUrl ? <img src={session.user.avatarUrl} alt="" /> : <Icon name="user" size={28} />}
          </div>
          <div>
            <p className="eyebrow">{greet}</p>
            <h1>{t('home.welcome', { name: session.user.globalName ?? session.user.username })}</h1>
            <div className="hero-meta">
              <TierBadge tier={session.tier} />
              <span className="verified-chip"><Icon name="verified" size={14} />{t('auth.verifiedDiscord')}</span>
              <span className="muted small">@{session.user.username}</span>
            </div>
          </div>
        </div>
        <div className="hero-right">
          <div className="hero-stat"><span>{t('home.appVersion')}</span><b>v{version}</b></div>
          <div className="hero-stat"><span>{t('home.library')}</span><b>{catalog?.version ?? '—'}</b></div>
        </div>
      </motion.div>

      <div className="hw-grid">
        <HwTile icon="cpu" label={t('hw.cpu')} value={system?.cpu.name} sub={system ? t('hw.cores', { c: system.cpu.cores, t: system.cpu.threads }) : undefined} />
        <HwTile icon="gpu" label={t('hw.gpu')} value={nvGpu?.name} sub={nvGpu ? `${fmtBytes(nvGpu.vramBytes)}${nvGpu.nvidiaDriver ? ' · ' + t('hw.driver') + ' ' + nvGpu.nvidiaDriver : ''}` : undefined} />
        <HwTile icon="ram" label={t('hw.ram')} value={system ? fmtBytes(system.ram.totalBytes) : undefined} sub={system ? `${system.ram.modules} × ${t('hw.modules')}${system.ram.speedMhz ? ' · ' + system.ram.speedMhz + ' MT/s' : ''}` : undefined} />
        <HwTile icon="windows" label={t('hw.windows')} value={system?.os.caption} sub={system ? `${system.os.displayVersion} · Build ${system.os.build}.${system.os.ubr}` : undefined} />
      </div>

      <div className="quick-grid">
        {QUICK.map((q, i) => (
          <motion.button key={q.id} className="quick" onClick={() => go(q.id)} initial={{ opacity: 0, y: 8 }} animate={{ opacity: 1, y: 0 }} transition={{ delay: 0.05 + i * 0.04 }}>
            <div className="quick-icon"><Icon name={q.icon} size={22} /></div>
            <div className="quick-text"><b>{t('nav.' + q.id)}</b><small>{t('quick.' + q.id)}</small></div>
            <Icon name="chevronRight" size={16} className="quick-arrow" />
          </motion.button>
        ))}
      </div>

      <div className="home-grid">
        <Card title={t('home.recommended')} icon="star" className="span-2" actions={recommended.length > 0 && <Btn kind="primary" icon="zap" onClick={applyRecommended} busy={recommended.some((r) => busyTweaks.has(r.id))}>{t('home.applyAll')}</Btn>}>
          {recommended.length === 0 ? <Empty icon="checkCircle" title={t('home.allSet')} body={t('home.allSetBody')} /> : (
            <div className="list">
              {recommended.map((tw) => (
                <div className="list-row" key={tw.id}>
                  <div className="list-icon"><Icon name={tw.category === 'gpu' ? 'gpu' : tw.category === 'debloat' ? 'debloat' : 'windows'} size={16} /></div>
                  <div className="list-text"><b>{loc(tw.title)}</b><small>{loc(tw.description)}</small></div>
                  <Btn kind="ghost" onClick={() => go(tw.category)}>{t('common.view')}</Btn>
                </div>
              ))}
            </div>
          )}
        </Card>

        <Card title={t('home.community')} icon="community">
          <SocialButtons />
        </Card>

        <Card title={t('home.recentTweaks')} icon="clock">
          {history.length === 0 ? <Empty icon="sliders" title={t('home.noTweaks')} /> : (
            <div className="list compact">
              {history.map((h, i) => (
                <div className="list-row" key={i}>
                  <div className={`list-icon ${h.action === 'apply' ? 'ok' : ''}`}><Icon name={h.action === 'apply' ? 'check' : 'undo'} size={14} /></div>
                  <div className="list-text"><b>{tweakName(h.id)}</b><small>{t(h.action === 'apply' ? 'home.applied' : 'home.reverted')} · {dateFmt(h.ts)}</small></div>
                </div>
              ))}
            </div>
          )}
        </Card>

        <Card title={t('home.recentOps')} icon="logs" actions={<Btn kind="ghost" onClick={() => go('logs')}>{t('common.viewAll')}</Btn>}>
          {logs.length === 0 ? <Empty icon="logs" title={t('logs.empty')} /> : (
            <div className="list compact">
              {logs.map((l) => (
                <div className="list-row" key={l.id}>
                  <div className={`list-icon lvl-${l.level}`}><Icon name={l.level === 'success' ? 'check' : l.level === 'error' ? 'error' : l.level === 'warning' ? 'warning' : 'info'} size={14} /></div>
                  <div className="list-text"><b>{logText(l)}</b><small>{dateFmt(l.ts)}</small></div>
                </div>
              ))}
            </div>
          )}
        </Card>

        <Card title={t('home.announcements')} icon="megaphone">
          {!content?.announcements.length ? <Empty icon="megaphone" title={t('home.noAnnouncements')} /> : (
            <div className="news">
              {content.announcements.slice(0, 3).map((a) => (
                <article key={a.id} className="news-item">
                  <div className="news-top"><span className={`chip chip-${a.kind}`}>{t('news.' + a.kind)}</span><span className="muted small">{dateFmt(a.date)}</span></div>
                  <h4>{loc(a.title)}</h4>
                  <p>{loc(a.body)}</p>
                </article>
              ))}
            </div>
          )}
        </Card>

        <Card title={t('home.updates')} icon="rocket">
          {!content?.changelog.length ? <Empty icon="rocket" title={t('home.noUpdates')} /> : (
            <div className="news">
              {content.changelog.slice(0, 3).map((c) => (
                <article key={c.version} className="news-item">
                  <div className="news-top"><b>v{c.version}</b><span className="muted small">{dateFmt(c.date)}</span></div>
                  <p className="pre">{loc(c.notes)}</p>
                </article>
              ))}
            </div>
          )}
        </Card>

        <Card title={t('home.exclusive')} icon="crown" className="span-3">
          <div className="tier-grid">
            {TIERS.map((tier) => {
              const unlocked = hasTier(session.tier, tier);
              return (
                <div key={tier} className={`tier-card ${unlocked ? 'unlocked' : ''} ${session.tier === tier ? 'current' : ''}`}>
                  <div className="tier-card-top">
                    <div className="tier-icon"><Icon name={TIER_ICON[tier]} size={18} /></div>
                    {unlocked ? <span className="chip chip-ok"><Icon name="check" size={11} />{t('home.unlocked')}</span> : <LockBadge tier={tier} />}
                  </div>
                  <h4>{t('tier.' + tier)}</h4>
                  <p>{tierFeatures(tier)}</p>
                  <small className="muted">{t('home.tweakCount', { n: catalog?.tweaks.filter((x) => x.tier === tier).length ?? 0 })}</small>
                </div>
              );
            })}
          </div>
        </Card>
      </div>
    </div>
  );
}

function HwTile({ icon, label, value, sub }: { icon: string; label: string; value?: string; sub?: string }) {
  return (
    <div className="hw-tile">
      <div className="hw-icon"><Icon name={icon} size={18} /></div>
      <div className="hw-text">
        <span>{label}</span>
        {value ? <b title={value}>{value}</b> : <Spinner size={14} />}
        {sub && <small>{sub}</small>}
      </div>
    </div>
  );
}
