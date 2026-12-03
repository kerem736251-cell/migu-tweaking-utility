import { AnimatePresence, MotionConfig } from 'framer-motion';
import { AppProvider, useApp } from './lib/app';
import { PageTransition, Sidebar, TitleBar } from './components/Shell';
import { Logo } from './components/Icon';
import { Login } from './pages/Login';
import { Home } from './pages/Home';
import { Bios } from './pages/Bios';
import { Gpu } from './pages/Gpu';
import { Debloat } from './pages/Debloat';
import { WindowsUI } from './pages/WindowsUI';
import { Cleanup } from './pages/Cleanup';
import { Logs } from './pages/Logs';
import { Settings } from './pages/Settings';
import { Community } from './pages/Community';

const PAGES = { home: Home, bios: Bios, gpu: Gpu, debloat: Debloat, windows: WindowsUI, cleanup: Cleanup, logs: Logs, settings: Settings, community: Community };

function Root() {
  const { auth, page, settings } = useApp();
  const Page = PAGES[page];
  return (
    <MotionConfig reducedMotion={settings?.animations === false ? 'always' : 'never'}>
      <div className="app">
        <TitleBar />
        {auth.status === 'pending' || !settings ? (
          <div className="splash"><Logo size={64} /><span className="spinner" style={{ width: 20, height: 20 }} /></div>
        ) : auth.status !== 'signed_in' ? (
          <Login />
        ) : (
          <div className="layout">
            <Sidebar />
            <main className="content">
              <AnimatePresence mode="wait">
                <PageTransition id={page}><Page /></PageTransition>
              </AnimatePresence>
            </main>
          </div>
        )}
      </div>
    </MotionConfig>
  );
}

export function App() {
  return <AppProvider><Root /></AppProvider>;
}
