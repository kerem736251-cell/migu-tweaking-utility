import type { ReactNode } from 'react';
import { motion } from 'framer-motion';
import { Icon } from './Icon';
import { useApp } from '../lib/app';
import type { Tier, TweakStatus } from '../../shared/types';

export const TIER_ICON: Record<Tier, string> = { member: 'member', booster: 'boost', vip: 'crown', developer: 'code' };

export function Spinner({ size = 16 }: { size?: number }) {
  return <span className="spinner" style={{ width: size, height: size }} />;
}

export function Toggle({ on, onChange, disabled, busy, label }: { on: boolean; onChange: (v: boolean) => void; disabled?: boolean; busy?: boolean; label?: string }) {
  return (
    <button role="switch" aria-checked={on} aria-label={label} className={`toggle ${on ? 'on' : ''} ${busy ? 'busy' : ''}`} disabled={disabled || busy} onClick={() => onChange(!on)}>
      <span className="toggle-knob">{busy && <Spinner size={10} />}</span>
    </button>
  );
}

export function TierBadge({ tier, compact }: { tier: Tier; compact?: boolean }) {
  const { t } = useApp();
  return (
    <span className={`tier-badge tier-${tier}`}>
      <Icon name={TIER_ICON[tier]} size={12} stroke={1.8} />
      {!compact && t('tier.' + tier)}
    </span>
  );
}

export function LockBadge({ tier }: { tier: Tier }) {
  const { t } = useApp();
  return (
    <span className="lock-badge" title={t('lock.requires', { role: t('tier.' + tier) })}>
      <Icon name="lock" size={12} stroke={1.8} />
      {t('tier.' + tier)}
    </span>
  );
}

export function StatusPill({ status }: { status: TweakStatus }) {
  const { t } = useApp();
  return <span className={`status-pill st-${status}`}><span className="dot" />{t('status.' + status)}</span>;
}

export function PageHeader({ icon, title, subtitle, actions }: { icon: string; title: string; subtitle?: string; actions?: ReactNode }) {
  return (
    <div className="page-header">
      <div className="page-title">
        <div className="page-icon"><Icon name={icon} size={20} /></div>
        <div>
          <h1>{title}</h1>
          {subtitle && <p>{subtitle}</p>}
        </div>
      </div>
      {actions && <div className="page-actions">{actions}</div>}
    </div>
  );
}

export function Card({ children, className = '', title, icon, actions, delay = 0 }: { children: ReactNode; className?: string; title?: string; icon?: string; actions?: ReactNode; delay?: number }) {
  return (
    <motion.section className={`card ${className}`} initial={{ opacity: 0, y: 8 }} animate={{ opacity: 1, y: 0 }} transition={{ duration: 0.28, delay }}>
      {(title || actions) && (
        <header className="card-head">
          <div className="card-title">{icon && <Icon name={icon} size={16} />}<span>{title}</span></div>
          {actions && <div className="card-actions">{actions}</div>}
        </header>
      )}
      {children}
    </motion.section>
  );
}

export function Tabs<T extends string>({ tabs, value, onChange }: { tabs: { id: T; label: string; icon?: string; locked?: Tier }[]; value: T; onChange: (v: T) => void }) {
  return (
    <div className="tabs">
      {tabs.map((tab) => (
        <button key={tab.id} className={`tab ${value === tab.id ? 'active' : ''}`} onClick={() => onChange(tab.id)}>
          {tab.icon && <Icon name={tab.icon} size={15} />}
          {tab.label}
          {tab.locked && <Icon name="lock" size={12} />}
          {value === tab.id && <motion.span layoutId="tab-ind" className="tab-ind" transition={{ type: 'spring', stiffness: 500, damping: 40 }} />}
        </button>
      ))}
    </div>
  );
}

export function Empty({ icon = 'info', title, body, action }: { icon?: string; title: string; body?: string; action?: ReactNode }) {
  return (
    <div className="empty">
      <div className="empty-icon"><Icon name={icon} size={22} /></div>
      <h4>{title}</h4>
      {body && <p>{body}</p>}
      {action}
    </div>
  );
}

export function LockedPanel({ tier, feature }: { tier: Tier; feature: string }) {
  const { t } = useApp();
  return (
    <div className="locked-panel">
      <div className="locked-icon"><Icon name="lock" size={22} /></div>
      <h3>{t('lock.title', { feature })}</h3>
      <p>{t('lock.body', { role: t('tier.' + tier) })}</p>
      <TierBadge tier={tier} />
    </div>
  );
}

export const fmtBytes = (b: number) => {
  if (!b) return '0 B';
  const u = ['B', 'KB', 'MB', 'GB', 'TB'];
  const i = Math.min(u.length - 1, Math.floor(Math.log(b) / Math.log(1024)));
  return `${(b / 1024 ** i).toFixed(i >= 2 ? 1 : 0)} ${u[i]}`;
};

export const Btn = ({ children, icon, kind = 'secondary', busy, ...rest }: { children?: ReactNode; icon?: string; kind?: 'primary' | 'secondary' | 'ghost' | 'danger'; busy?: boolean } & React.ButtonHTMLAttributes<HTMLButtonElement>) => (
  <button className={`btn ${kind}`} disabled={busy || rest.disabled} {...rest}>
    {busy ? <Spinner size={14} /> : icon ? <Icon name={icon} size={15} /> : null}
    {children}
  </button>
);
