import { useMemo, useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import { Icon } from './Icon';
import { Btn, Card, Empty, LockBadge, StatusPill, Toggle, TierBadge, Spinner } from './ui';
import { useApp } from '../lib/app';
import type { Tweak, TweakCategory, Preset } from '../../shared/types';

export function TweakList({ category, search = '' }: { category: TweakCategory; search?: string }) {
  const { catalog, t, loc } = useApp();
  if (!catalog) return <Empty icon="info" title={t('common.loading')} />;
  const groups = catalog.groups.filter((g) => g.category === category);
  const q = search.trim().toLowerCase();
  const match = (tw: Tweak) => !q || `${loc(tw.title)} ${loc(tw.description)}`.toLowerCase().includes(q);
  const presets = catalog.presets.filter((p) => p.category === category);

  return (
    <div className="stack">
      {presets.length > 0 && !q && <Presets presets={presets} />}
      {groups.map((g, gi) => {
        const tweaks = catalog.tweaks.filter((tw) => tw.category === category && tw.group === g.id && match(tw));
        if (!tweaks.length) return null;
        return <TweakGroupCard key={g.id} title={loc(g.title)} description={loc(g.description)} tweaks={tweaks} delay={gi * 0.03} />;
      })}
      {q && !catalog.tweaks.some((tw) => tw.category === category && match(tw)) && <Empty icon="search" title={t('common.noResults')} />}
    </div>
  );
}

function TweakGroupCard({ title, description, tweaks, delay }: { title: string; description?: string; tweaks: Tweak[]; delay: number }) {
  const { statuses, runTweaks, confirm, t, loc, settings, busyTweaks } = useApp();
  const unlocked = tweaks.filter((tw) => tw.actions);
  const pending = unlocked.filter((tw) => statuses[tw.id] === 'not_applied' || statuses[tw.id] === 'partial');
  const applyAll = async () => {
    if (!pending.length) return;
    const ok = await confirm({
      title: t('tweak.applyGroupTitle', { n: pending.length }),
      body: <ul className="confirm-list">{pending.map((tw) => <li key={tw.id}>{loc(tw.title)}</li>)}</ul>,
      confirm: t('tweak.apply'),
    });
    if (ok) await runTweaks('apply', pending.map((tw) => tw.id));
  };
  return (
    <Card title={title} delay={delay} actions={pending.length > 1 ? <Btn icon="zap" onClick={applyAll} busy={pending.some((p) => busyTweaks.has(p.id))}>{t('tweak.applyAll', { n: pending.length })}</Btn> : undefined}>
      {description && <p className="card-desc">{description}</p>}
      <div className="tweak-rows">
        {tweaks.map((tw) => <TweakRow key={tw.id} tweak={tw} confirmFirst={settings?.confirmActions !== false} />)}
      </div>
    </Card>
  );
}

export function TweakRow({ tweak, confirmFirst }: { tweak: Tweak; confirmFirst: boolean }) {
  const { statuses, runTweaks, busyTweaks, confirm, t, loc, system } = useApp();
  const [open, setOpen] = useState(false);
  const status = tweak.actions ? statuses[tweak.id] ?? 'unknown' : 'locked';
  const busy = busyTweaks.has(tweak.id);
  const tooOld = !!(tweak.minBuild && system && system.os.build < tweak.minBuild);
  const on = status === 'applied';

  const toggle = async (next: boolean) => {
    const needConfirm = confirmFirst || tweak.risk !== 'low' || tweak.requiresRestart === 'reboot';
    if (needConfirm) {
      const ok = await confirm({
        title: next ? t('tweak.confirmApply', { name: loc(tweak.title) }) : t('tweak.confirmRevert', { name: loc(tweak.title) }),
        danger: next && tweak.risk === 'high',
        body: (
          <div className="confirm-tweak">
            <p>{loc(tweak.description)}</p>
            {next && <div className="callout warn"><Icon name="warning" size={15} /><div><b>{t('tweak.consequences')}</b><p>{loc(tweak.consequences)}</p></div></div>}
            {tweak.requiresRestart !== 'none' && <div className="callout"><Icon name="restart" size={15} /><p>{t('restart.' + tweak.requiresRestart)}</p></div>}
            <p className="muted small">{next ? t('tweak.backupNote') : t('tweak.revertNote')}</p>
          </div>
        ),
        confirm: next ? t('tweak.apply') : t('tweak.revert'),
        requireCheck: next && tweak.risk === 'high' ? t('tweak.highRiskAck') : undefined,
      });
      if (!ok) return;
    }
    await runTweaks(next ? 'apply' : 'revert', [tweak.id]);
  };

  return (
    <div className={`tweak-row ${status === 'locked' ? 'locked' : ''} ${open ? 'open' : ''}`}>
      <div className="tweak-main" onClick={() => setOpen(!open)}>
        <div className="tweak-text">
          <div className="tweak-title">
            {loc(tweak.title)}
            {tweak.recommended && <span className="chip chip-rec"><Icon name="star" size={11} />{t('tweak.recommended')}</span>}
            {tweak.experimental && <span className="chip chip-exp">{t('tweak.experimental')}</span>}
            {tweak.risk !== 'low' && <span className={`chip chip-risk-${tweak.risk}`}>{t('risk.' + tweak.risk)}</span>}
            {tweak.requiresRestart !== 'none' && <span className="chip"><Icon name="restart" size={11} />{t('restartShort.' + tweak.requiresRestart)}</span>}
          </div>
          <div className="tweak-desc">{loc(tweak.description)}</div>
        </div>
        <div className="tweak-side" onClick={(e) => e.stopPropagation()}>
          {status === 'locked' ? <LockBadge tier={tweak.tier} /> : (
            <>
              {tweak.tier !== 'member' && <TierBadge tier={tweak.tier} compact />}
              <StatusPill status={status} />
              {status === 'unknown' && !busy && tweak.actions?.some((a) => a.type === 'nvidia')
                ? <span className="muted small">{t('gpu.readFirst')}</span>
                : <Toggle on={on} busy={busy} disabled={status === 'unavailable' || tooOld} onChange={toggle} label={loc(tweak.title)} />}
            </>
          )}
          <button className="icon-btn" onClick={() => setOpen(!open)} aria-label="Details"><Icon name="chevronDown" size={16} style={{ transform: open ? 'rotate(180deg)' : undefined, transition: 'transform .2s' }} /></button>
        </div>
      </div>
      <AnimatePresence initial={false}>
        {open && (
          <motion.div className="tweak-details" initial={{ height: 0, opacity: 0 }} animate={{ height: 'auto', opacity: 1 }} exit={{ height: 0, opacity: 0 }} transition={{ duration: 0.2 }}>
            <div className="tweak-details-inner">
              <div><h5>{t('tweak.whatItDoes')}</h5><p>{loc(tweak.description)}</p></div>
              <div><h5>{t('tweak.consequences')}</h5><p>{loc(tweak.consequences)}</p></div>
              <div className="tweak-meta">
                <span><Icon name="shield" size={13} />{t('risk.' + tweak.risk)}</span>
                <span><Icon name="restart" size={13} />{t('restart.' + tweak.requiresRestart)}</span>
                {tooOld && <span className="warn-text"><Icon name="warning" size={13} />{t('tweak.needsBuild', { build: tweak.minBuild! })}</span>}
                {status === 'partial' && <span className="warn-text"><Icon name="info" size={13} />{t('tweak.partialHint')}</span>}
              </div>
            </div>
          </motion.div>
        )}
      </AnimatePresence>
    </div>
  );
}

function Presets({ presets }: { presets: Preset[] }) {
  const { catalog, statuses, runTweaks, confirm, t, loc, can, busyTweaks } = useApp();
  const byId = useMemo(() => new Map(catalog!.tweaks.map((tw) => [tw.id, tw])), [catalog]);
  const run = async (p: Preset) => {
    const tweaks = p.tweakIds.map((id) => byId.get(id)).filter((tw): tw is Tweak => !!tw && !!tw.actions && statuses[tw.id] !== 'applied' && statuses[tw.id] !== 'unavailable');
    if (!tweaks.length) return;
    const ok = await confirm({
      title: t('preset.confirm', { name: loc(p.title) }),
      body: (
        <div>
          <p>{loc(p.description)}</p>
          <ul className="confirm-list">{tweaks.map((tw) => <li key={tw.id}>{loc(tw.title)} <span className="muted small">— {loc(tw.consequences)}</span></li>)}</ul>
        </div>
      ),
      confirm: t('preset.apply'),
    });
    if (ok) await runTweaks('apply', tweaks.map((tw) => tw.id));
  };
  return (
    <div className="preset-grid">
      {presets.map((p, i) => {
        const locked = !can(p.tier);
        const ids = p.tweakIds.filter((id) => byId.get(id)?.actions);
        const applied = ids.filter((id) => statuses[id] === 'applied').length;
        const busy = ids.some((id) => busyTweaks.has(id));
        return (
          <motion.div key={p.id} className={`preset ${locked ? 'locked' : ''}`} initial={{ opacity: 0, y: 8 }} animate={{ opacity: 1, y: 0 }} transition={{ delay: i * 0.04 }}>
            <div className="preset-top">
              <div className="preset-icon"><Icon name="sliders" size={16} /></div>
              {p.tier !== 'member' && (locked ? <LockBadge tier={p.tier} /> : <TierBadge tier={p.tier} compact />)}
            </div>
            <h4>{loc(p.title)}</h4>
            <p>{loc(p.description)}</p>
            <div className="preset-foot">
              <span className="muted small">{t('preset.progress', { a: applied, n: ids.length || p.tweakIds.length })}</span>
              {!locked && (busy ? <Spinner /> : <Btn kind={applied === ids.length ? 'ghost' : 'primary'} disabled={applied === ids.length} onClick={() => run(p)}>{applied === ids.length ? t('preset.done') : t('preset.apply')}</Btn>)}
            </div>
          </motion.div>
        );
      })}
    </div>
  );
}
