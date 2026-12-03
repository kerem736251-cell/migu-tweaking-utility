import { useState } from 'react';
import { PageHeader, Btn } from '../components/ui';
import { TweakList } from '../components/TweakList';
import { SearchBox } from './Debloat';
import { useApp } from '../lib/app';

export function WindowsUI() {
  const { t, refreshStatuses, detecting } = useApp();
  const [q, setQ] = useState('');
  return (
    <>
      <PageHeader icon="windows" title={t('nav.windows')} subtitle={t('windows.subtitle')}
        actions={<><SearchBox value={q} onChange={setQ} /><Btn kind="ghost" icon="refresh" busy={detecting} onClick={refreshStatuses}>{t('common.refresh')}</Btn></>} />
      <TweakList category="windows" search={q} />
    </>
  );
}
