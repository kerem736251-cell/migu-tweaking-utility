import { useState } from 'react';
import { motion } from 'framer-motion';
import { BrandIcon, Icon, Logo } from '../components/Icon';
import { Btn, Spinner } from '../components/ui';
import { api } from '../lib/api';
import { useApp } from '../lib/app';

export function Login() {
  const { auth, setAuth, t, errorText, updateSettings, lang } = useApp();
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<string | null>(null);

  const signIn = async () => {
    setBusy(true); setErr(null);
    try { setAuth(await api.auth.signIn()); }
    catch (e: any) { if (e.code !== 'CANCELLED') setErr(errorText(e)); }
    finally { setBusy(false); }
  };
  const recheck = async () => {
    setBusy(true); setErr(null);
    try { setAuth(await api.auth.refresh()); } catch (e) { setErr(errorText(e)); } finally { setBusy(false); }
  };

  return (
    <div className="login">
      <div className="login-glow" />
      <motion.div className="login-card" initial={{ opacity: 0, y: 16 }} animate={{ opacity: 1, y: 0 }} transition={{ duration: 0.4 }}>
        <Logo size={72} />
        <h1>Migu Tweaking Utility</h1>
        <p className="muted">{t('login.subtitle')}</p>

        {auth.status === 'not_member' ? (
          <div className="login-block">
            <div className="callout warn"><Icon name="lock" size={16} /><div><b>{t('login.notMemberTitle', { name: auth.user.globalName ?? auth.user.username })}</b><p>{t('login.notMemberBody')}</p></div></div>
            <button className="btn discord big" onClick={() => api.app.open(auth.invite)}><BrandIcon brand="discord" size={20} />{t('login.joinDiscord')}</button>
            <Btn kind="ghost" icon="refresh" busy={busy} onClick={recheck}>{t('login.recheck')}</Btn>
            <button className="link" onClick={() => api.auth.signOut().then(setAuth)}>{t('login.otherAccount')}</button>
          </div>
        ) : (
          <div className="login-block">
            <button className="btn discord big" disabled={busy} onClick={signIn}>
              {busy ? <Spinner size={18} /> : <BrandIcon brand="discord" size={20} />}
              {busy ? t('login.waiting') : t('login.signIn')}
            </button>
            {busy && <button className="link" onClick={() => api.auth.cancel()}>{t('common.cancel')}</button>}
            {auth.status === 'error' && !err && <p className="error-text">{t('login.verifyFailed')} {auth.message}</p>}
            {err && <p className="error-text">{err}</p>}
            <ul className="login-points">
              <li><Icon name="shield" size={15} />{t('login.point1')}</li>
              <li><Icon name="verified" size={15} />{t('login.point2')}</li>
              <li><Icon name="lock" size={15} />{t('login.point3')}</li>
            </ul>
          </div>
        )}
        <div className="login-lang">
          <button className={lang === 'en' ? 'active' : ''} onClick={() => updateSettings({ language: 'en' })}>English</button>
          <button className={lang === 'de' ? 'active' : ''} onClick={() => updateSettings({ language: 'de' })}>Deutsch</button>
        </div>
      </motion.div>
    </div>
  );
}
