import { useEffect, useState } from 'react';
import { BrandIcon, Icon } from './Icon';
import { api } from '../lib/api';
import { useApp } from '../lib/app';

type Links = { discord: string; ownerX: string; developerX: string };
let cached: Links | null = null;
export function useLinks() {
  const [links, setLinks] = useState<Links | null>(cached);
  useEffect(() => { if (!cached) api.app.info().then((i) => { cached = i.links; setLinks(i.links); }); }, []);
  return links;
}

/** Discord + both X accounts as branded buttons, used on Home and Community. */
export function SocialButtons({ large }: { large?: boolean }) {
  const { t } = useApp();
  const links = useLinks();
  if (!links) return null;
  return (
    <div className={`social ${large ? 'large' : ''}`}>
      <button className="social-btn discord" onClick={() => api.app.open(links.discord)}>
        <span className="social-logo"><BrandIcon brand="discord" size={large ? 24 : 20} /></span>
        <span className="social-text"><b>{t('social.discord')}</b><small>discord.gg/ZPDD3afJK</small></span>
        <Icon name="external" size={14} />
      </button>
      <button className="social-btn x" onClick={() => api.app.open(links.ownerX)}>
        <span className="social-logo"><BrandIcon brand="x" size={large ? 22 : 18} /></span>
        <span className="social-text"><b>@migufnr9</b><small>{t('social.owner')}</small></span>
        <Icon name="external" size={14} />
      </button>
      <button className="social-btn x" onClick={() => api.app.open(links.developerX)}>
        <span className="social-logo"><BrandIcon brand="x" size={large ? 22 : 18} /></span>
        <span className="social-text"><b>@quantixfnr</b><small>{t('social.developer')}</small></span>
        <Icon name="external" size={14} />
      </button>
    </div>
  );
}
