import { BrandIcon, Icon } from '../components/Icon';
import { Card, Empty, PageHeader } from '../components/ui';
import { SocialButtons, useLinks } from '../components/Social';
import { api } from '../lib/api';
import { useApp } from '../lib/app';

export function Community() {
  const { t, loc, content, lang } = useApp();
  const links = useLinks();
  const dateFmt = (s: string) => new Date(s).toLocaleDateString(lang === 'de' ? 'de-DE' : 'en-US', { dateStyle: 'long' });
  const sections = [
    { kind: 'announcement', title: t('community.announcements'), icon: 'megaphone' },
    { kind: 'dev', title: t('community.devUpdates'), icon: 'code' },
    { kind: 'feature', title: t('community.features'), icon: 'rocket' },
  ] as const;
  return (
    <>
      <PageHeader icon="community" title={t('nav.community')} subtitle={t('community.subtitle')} />
      <div className="discord-hero">
        <div className="discord-hero-logo"><BrandIcon brand="discord" size={44} /></div>
        <div className="discord-hero-text">
          <p className="eyebrow">{t('community.primary')}</p>
          <h2>{t('community.discordTitle')}</h2>
          <p>{t('community.discordBody')}</p>
        </div>
        {links && <button className="btn discord big" onClick={() => api.app.open(links.discord)}><BrandIcon brand="discord" size={20} />{t('community.join')}</button>}
      </div>
      <SocialButtons large />
      <div className="home-grid">
        {sections.map((s) => {
          const items = (content?.announcements ?? []).filter((a) => a.kind === s.kind || (s.kind === 'announcement' && a.kind === 'update'));
          return (
            <Card key={s.kind} title={s.title} icon={s.icon}>
              {!items.length ? <Empty icon={s.icon} title={t('community.nothing')} /> : (
                <div className="news">
                  {items.slice(0, 5).map((a) => (
                    <article key={a.id} className="news-item">
                      <div className="news-top"><span className="muted small">{dateFmt(a.date)}</span></div>
                      <h4>{loc(a.title)}</h4>
                      <p>{loc(a.body)}</p>
                    </article>
                  ))}
                </div>
              )}
            </Card>
          );
        })}
      </div>
      <Card title={t('community.support')} icon="support">
        <div className="row-between">
          <p className="muted">{t('community.supportBody')}</p>
          {links && <button className="btn secondary" onClick={() => api.app.open(links.discord)}><Icon name="support" size={15} />{t('community.openTicket')}</button>}
        </div>
      </Card>
    </>
  );
}
