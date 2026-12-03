import { useEffect, useState, type ReactNode } from 'react';
import { BrandIcon, Icon } from '../components/Icon';
import { Btn, Card, PageHeader, TierBadge, Toggle, fmtBytes } from '../components/ui';
import { useLinks } from '../components/Social';
import { api } from '../lib/api';
import { useApp } from '../lib/app';
import type { UpdateState } from '../../shared/types';

const Row = ({ title, desc, children }: { title: string; desc?: string; children: ReactNode }) => (
  <div className="set-row"><div><b>{title}</b>{desc && <small>{desc}</small>}</div><div className="set-ctrl">{children}</div></div>
);

export function Settings() {
  const { t, loc, settings, updateSettings, session, setAuth, system, confirm, toast, errorText, content, can, catalog, lang } = useApp();
  const [info, setInfo] = useState<{ version: string; isPackaged: boolean; backend: string } | null>(null);
  const [upd, setUpd] = useState<UpdateState>({ status: 'idle' });
  const [refreshing, setRefreshing] = useState(false);
  const links = useLinks();

  useEffect(() => {
    api.app.info().then(setInfo);
    api.update.state().then(setUpd);
    return window.migu.onUpdate(setUpd);
  }, []);
  if (!settings) return null;

  const refreshRoles = async () => {
    setRefreshing(true);
    try { const s = await api.auth.refresh(); setAuth(s); toast('success', t('settings.rolesRefreshed')); }
    catch (e) { toast('error', t('toast.operationFailed'), errorText(e)); } finally { setRefreshing(false); }
  };
  const signOut = async () => {
    if (await confirm({ title: t('settings.signOutTitle'), body: t('settings.signOutBody'), confirm: t('settings.signOut') })) setAuth(await api.auth.signOut());
  };
  const reset = async () => {
    if (!(await confirm({ title: t('settings.resetTitle'), body: t('settings.resetBody'), danger: true, confirm: t('settings.reset') }))) return;
    await api.settings.reset();
    await updateSettings({});
    toast('success', t('settings.resetDone'));
  };
  const dateFmt = (s: string) => new Date(s).toLocaleDateString(lang === 'de' ? 'de-DE' : 'en-US', { dateStyle: 'medium' });

  return (
    <>
      <PageHeader icon="settings" title={t('nav.settings')} subtitle={t('settings.subtitle')} />
      <div className="settings-grid">
        <Card title={t('settings.general')} icon="globe">
          <Row title={t('settings.language')} desc={t('settings.languageDesc')}>
            <div className="seg">
              <button className={`seg-btn ${settings.language === 'de' ? 'on' : ''}`} onClick={() => updateSettings({ language: 'de' })}>Deutsch</button>
              <button className={`seg-btn ${settings.language === 'en' ? 'on' : ''}`} onClick={() => updateSettings({ language: 'en' })}>English</button>
            </div>
          </Row>
          <Row title={t('settings.animations')} desc={t('settings.animationsDesc')}><Toggle on={settings.animations} onChange={(v) => updateSettings({ animations: v })} /></Row>
          <Row title={t('settings.confirm')} desc={t('settings.confirmDesc')}><Toggle on={settings.confirmActions} onChange={(v) => updateSettings({ confirmActions: v })} /></Row>
          <Row title={t('settings.restorePoint')} desc={t('settings.restorePointDesc')}><Toggle on={settings.createRestorePoint} onChange={(v) => updateSettings({ createRestorePoint: v })} /></Row>
        </Card>

        <Card title={t('settings.account')} icon="user">
          {session && (
            <div className="account">
              <div className="avatar big">{session.user.avatarUrl ? <img src={session.user.avatarUrl} alt="" /> : <Icon name="user" size={22} />}</div>
              <div className="account-meta">
                <b>{session.user.globalName ?? session.user.username}</b>
                <small>@{session.user.username} · ID {session.user.id}</small>
                <div className="hero-meta"><TierBadge tier={session.tier} /><span className="verified-chip"><Icon name="verified" size={13} />{t('auth.verifiedDiscord')}</span></div>
              </div>
            </div>
          )}
          <Row title={t('settings.membership')} desc={t('settings.membershipDesc', { time: session ? new Date(session.verifiedAt).toLocaleTimeString(lang === 'de' ? 'de-DE' : 'en-US') : '—' })}>
            <Btn kind="ghost" icon="refresh" busy={refreshing} onClick={refreshRoles}>{t('settings.refreshRoles')}</Btn>
          </Row>
          <Row title={t('settings.signOut')}><Btn kind="ghost" icon="power" onClick={signOut}>{t('settings.signOut')}</Btn></Row>
        </Card>

        <Card title={t('settings.notifications')} icon="bell">
          <Row title={t('settings.inApp')} desc={t('settings.inAppDesc')}><Toggle on={settings.notifications.inApp} onChange={(v) => updateSettings({ notifications: { ...settings.notifications, inApp: v } })} /></Row>
          <Row title={t('settings.native')} desc={t('settings.nativeDesc')}><Toggle on={settings.notifications.native} onChange={(v) => updateSettings({ notifications: { ...settings.notifications, native: v } })} /></Row>
        </Card>

        <Card title={t('settings.startup')} icon="power">
          <Row title={t('settings.launchAtLogin')} desc={t('settings.launchAtLoginDesc')}><Toggle on={settings.startup.launchAtLogin} onChange={(v) => updateSettings({ startup: { ...settings.startup, launchAtLogin: v } })} /></Row>
          <Row title={t('settings.startMinimized')} desc={t('settings.startMinimizedDesc')}><Toggle on={settings.startup.startMinimized} disabled={!settings.startup.launchAtLogin} onChange={(v) => updateSettings({ startup: { ...settings.startup, startMinimized: v } })} /></Row>
        </Card>

        <Card title={t('settings.updates')} icon="rocket" className="span-2">
          <Row title={t('settings.autoCheck')} desc={t('settings.autoCheckDesc')}><Toggle on={settings.updates.autoCheck} onChange={(v) => updateSettings({ updates: { ...settings.updates, autoCheck: v } })} /></Row>
          <Row title={t('settings.autoDownload')} desc={t('settings.autoDownloadDesc')}><Toggle on={settings.updates.autoDownload} onChange={(v) => updateSettings({ updates: { ...settings.updates, autoDownload: v } })} /></Row>
          <div className="update-box">
            <div>
              <b>{t('settings.updateStatus')}: {t('update.' + upd.status, { v: 'version' in upd ? upd.version : '', p: upd.status === 'downloading' ? upd.percent : 0 })}</b>
              <small>{t('settings.currentVersion', { v: info?.version ?? '' })} · {t('settings.libraryVersion', { v: catalog?.version ?? '—' })}</small>
              {upd.status === 'downloading' && <div className="progress"><div style={{ width: `${upd.percent}%` }} /></div>}
              {upd.status === 'error' && <small className="error-text">{upd.message}</small>}
            </div>
            <div className="row-gap">
              {upd.status === 'available' && !settings.updates.autoDownload && <Btn kind="primary" icon="download" onClick={() => api.update.download()}>{t('settings.download')}</Btn>}
              {upd.status === 'downloaded' && <Btn kind="primary" icon="restart" onClick={() => api.update.install()}>{t('settings.installRestart')}</Btn>}
              <Btn kind="ghost" icon="refresh" busy={upd.status === 'checking'} onClick={() => api.update.check().then(setUpd)}>{t('settings.checkNow')}</Btn>
            </div>
          </div>
          <h5 className="sub-head">{t('settings.versionHistory')}</h5>
          <div className="news">
            {(content?.changelog ?? []).map((c) => (
              <article key={c.version} className="news-item">
                <div className="news-top"><b>v{c.version}</b><span className="muted small">{dateFmt(c.date)}</span></div>
                <p className="pre">{loc(c.notes)}</p>
              </article>
            ))}
          </div>
        </Card>

        <Card title={t('settings.system')} icon="monitor">
          {system && (
            <div className="kv">
              <div><span>{t('hw.windows')}</span><b>{system.os.caption} {system.os.displayVersion}</b></div>
              <div><span>Build</span><b>{system.os.build}.{system.os.ubr} · {system.os.arch}</b></div>
              <div><span>{t('hw.cpu')}</span><b>{system.cpu.name}</b></div>
              <div><span>{t('hw.gpu')}</span><b>{system.gpus.map((g) => g.name).join(', ')}</b></div>
              <div><span>{t('hw.ram')}</span><b>{fmtBytes(system.ram.totalBytes)}</b></div>
              <div><span>{t('bios.board')}</span><b>{system.board.manufacturer} {system.board.product}</b></div>
              <div><span>{t('settings.adminMode')}</span><b>{system.isAdmin ? t('common.yes') : t('settings.adminOnDemand')}</b></div>
            </div>
          )}
        </Card>

        <Card title={t('settings.privacy')} icon="shield">
          <Row title={t('settings.rememberSession')} desc={t('settings.rememberSessionDesc')}><Toggle on={settings.privacy.rememberSession} onChange={(v) => updateSettings({ privacy: { ...settings.privacy, rememberSession: v } })} /></Row>
          <Row title={t('settings.logRetention')} desc={t('settings.logRetentionDesc')}>
            <select className="select" value={settings.privacy.keepLogsDays} onChange={(e) => updateSettings({ privacy: { ...settings.privacy, keepLogsDays: Number(e.target.value) } })}>
              {[30, 90, 365, 0].map((d) => <option key={d} value={d}>{d ? t('settings.days', { n: d }) : t('settings.forever')}</option>)}
            </select>
          </Row>
          <p className="muted small">{t('settings.privacyNote')}</p>
        </Card>

        <Card title={t('settings.support')} icon="support">
          <div className="stack-sm">
            {links && <button className="social-btn discord" onClick={() => api.app.open(links.discord)}><span className="social-logo"><BrandIcon brand="discord" size={18} /></span><span className="social-text"><b>{t('settings.supportDiscord')}</b><small>discord.gg/ZPDD3afJK</small></span><Icon name="external" size={14} /></button>}
            <Btn kind="ghost" icon="folder" onClick={() => api.app.openDataFolder()}>{t('settings.openData')}</Btn>
          </div>
          <p className="muted small">Migu Tweaking Utility v{info?.version} · © 2026 Migu Tweaks</p>
        </Card>

        {can(catalog?.features.devTools ?? 'developer') && (
          <Card title={t('settings.devTools')} icon="code">
            <p className="muted small">{t('settings.devToolsDesc')}</p>
            <div className="kv"><div><span>Backend</span><b className="mono small">{info?.backend}</b></div><div><span>{t('settings.libraryVersion', { v: '' })}</span><b>{catalog?.version}</b></div></div>
            <div className="row-gap">
              <Btn icon="code" onClick={() => api.app.devtools()}>{t('settings.openDevtools')}</Btn>
              <Btn icon="shield" onClick={() => api.restorePoint().then((r) => toast(r.ok ? 'success' : 'warning', r.ok ? t('log.restorePoint') : t('log.restorePointFailed'), r.message)).catch((e) => toast('error', t('toast.operationFailed'), errorText(e)))}>{t('settings.createRestorePoint')}</Btn>
            </div>
          </Card>
        )}

        <Card title={t('settings.resetTitle')} icon="undo">
          <Row title={t('settings.reset')} desc={t('settings.resetDesc')}><Btn kind="danger" icon="undo" onClick={reset}>{t('settings.reset')}</Btn></Row>
        </Card>
      </div>
    </>
  );
}
