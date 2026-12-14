import { Sidebar } from './components/Sidebar';
import { usePreference } from './hooks/usePreference';
import { useActiveTab } from './navigation';
import { ServersPage } from './servers/ServersPage';
import { SignalsPage } from './signals/SignalsPage';

export function App() {
  const activeTab = useActiveTab();
  const [theme, setTheme] = usePreference('opcua-bench.theme', 'dark', ['dark', 'light']);
  const [sidebar, setSidebar] = usePreference('opcua-bench.sidebar', 'expanded', ['expanded', 'collapsed']);
  const collapsed = sidebar === 'collapsed';

  return (
    <div className="layout" data-theme={theme} data-collapsed={collapsed}>
      <Sidebar
        activeTab={activeTab}
        collapsed={collapsed}
        lightTheme={theme === 'light'}
        onThemeChange={(light) => setTheme(light ? 'light' : 'dark')}
        onToggle={() => setSidebar(collapsed ? 'expanded' : 'collapsed')}
      />
      <main>
        <SignalsPage active={activeTab === 'signals'} />
        <ServersPage active={activeTab === 'servers'} />
      </main>
    </div>
  );
}
