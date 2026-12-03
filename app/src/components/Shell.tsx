import { Fragment, useEffect, useState, type ReactNode } from 'react';
import { motion } from 'framer-motion';
import { Icon, Logo } from './Icon';
import { TierBadge } from './ui';
import { api } from '../lib/api';
import { useApp, type Page } from '../lib/app';

export function TitleBar() {
  const [max, setMax] = useState(false);
  useEffect(() => window.migu.onMaximized(setMax), []);
  return (
    <div className="titlebar">
      <div className="titlebar-drag">
        <span className="titlebar-name">MIGU TWEAKING UTILITY</span>
      </div>
      <div className="titlebar-controls">
        <button onClick={() => api.window.minimize()} aria-label="Minimize"><Icon name="minimize" size={14} /></button>
        <button onClick={() => api.window.maximize()} aria-label="Maximize"><Icon name={max ? 'restore' : 'maximize'} size={13} /></button>
        <button className="close" onClick={() => api.window.close()} aria-label="Close"><Icon name="close" size={14} /></button>
      </div>
    </div>
  );
}

const NAV: { id: Page; icon: string; key: string }[] = [
  { id: 'home', icon: 'home', key: 'nav.home' },
  { id: 'bios', icon: 'bios', key: 'nav.bios' },
  { id: 'gpu', icon: 'gpu', key: 'nav.gpu' },
  { id: 'debloat', icon: 'debloat', key: 'nav.debloat' },
  { id: 'windows', icon: 'windows', key: 'nav.windows' },
  { id: 'cleanup', icon: 'cleanup', key: 'nav.cleanup' },
  { id: 'logs', icon: 'logs', key: 'nav.logs' },
  { id: 'settings', icon: 'settings', key: 'nav.settings' },
];

export function Sidebar() {
  const { t, page, go, session } = useApp();
  return (
    <aside className="sidebar">
      <div className="brand">
        <Logo size={38} />
        <div>
          <div className="brand-name">Migu</div>
          <div className="brand-sub">Tweaking Utility</div>
        </div>
      </div>
      <nav className="nav">
        {NAV.map((n, i) => (
          <Fragment key={n.id}>
            {i === 6 && <div className="nav-sep" />}
            <button className={`nav-item ${page === n.id ? 'active' : ''}`} onClick={() => go(n.id)}>
              {page === n.id && <motion.span layoutId="nav-ind" className="nav-ind" transition={{ type: 'spring', stiffness: 520, damping: 42 }} />}
              <Icon name={n.icon} size={18} />
              <span>{t(n.key)}</span>
            </button>
          </Fragment>
        ))}
        <button className={`nav-item nav-community ${page === 'community' ? 'active' : ''}`} onClick={() => go('community')}>
          {page === 'community' && <motion.span layoutId="nav-ind" className="nav-ind" />}
          <Icon name="community" size={18} />
          <span>{t('nav.community')}</span>
        </button>
      </nav>
      {session && (
        <button className="profile" onClick={() => go('settings')}>
          <div className="avatar">
            {session.user.avatarUrl ? <img src={session.user.avatarUrl} alt="" /> : <Icon name="user" size={18} />}
            <span className="avatar-verified" title={t('auth.verified')}><Icon name="check" size={9} stroke={3} /></span>
          </div>
          <div className="profile-meta">
            <div className="profile-name">{session.user.globalName ?? session.user.username}</div>
            <div className="profile-sub"><TierBadge tier={session.tier} /></div>
          </div>
        </button>
      )}
    </aside>
  );
}

export function PageTransition({ id, children }: { id: string; children: ReactNode }) {
  return (
    <motion.div key={id} className="page" initial={{ opacity: 0, y: 10 }} animate={{ opacity: 1, y: 0 }} exit={{ opacity: 0, y: -6 }} transition={{ duration: 0.22, ease: [0.2, 0.7, 0.2, 1] }}>
      {children}
    </motion.div>
  );
}
