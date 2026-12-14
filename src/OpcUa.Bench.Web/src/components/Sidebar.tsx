import type { KeyboardEvent } from 'react';
import { tabs, type TabId } from '../navigation';
import './Sidebar.css';

type SidebarProps = {
  activeTab: TabId;
  collapsed: boolean;
  lightTheme: boolean;
  onThemeChange: (light: boolean) => void;
  onToggle: () => void;
};

function navigateTabs(event: KeyboardEvent<HTMLAnchorElement>, index: number) {
  if (event.altKey || event.ctrlKey || event.metaKey) return;

  let nextIndex: number;
  switch (event.key) {
    case 'ArrowLeft':
    case 'ArrowUp':
      nextIndex = (index - 1 + tabs.length) % tabs.length;
      break;
    case 'ArrowRight':
    case 'ArrowDown':
      nextIndex = (index + 1) % tabs.length;
      break;
    case 'Home':
      nextIndex = 0;
      break;
    case 'End':
      nextIndex = tabs.length - 1;
      break;
    case ' ':
      nextIndex = index;
      break;
    default:
      return;
  }

  event.preventDefault();
  const nextTab = document.getElementById(`tab-${tabs[nextIndex].id}`);
  nextTab?.focus();
  nextTab?.click();
}

export function Sidebar({ activeTab, collapsed, lightTheme, onThemeChange, onToggle }: SidebarProps) {
  const sidebarAction = collapsed ? 'Раскрыть боковую панель' : 'Скрыть боковую панель';

  return (
    <aside id="app-sidebar" className="sidebar" aria-label="Стенд OpcUa.Bench">
      <a className="brand" href={tabs[0].hash} aria-label="OpcUa.Bench, сигналы">
        <span className="brand-mark" aria-hidden="true"><span className="icon pulse" /></span>
        <span className="sidebar-label">OpcUa<span className="brand-period">.</span>Bench</span>
      </a>

      <div className="navigation" role="tablist" aria-label="Разделы стенда">
        {tabs.map((tab, index) => (
          <a
            key={tab.id}
            id={`tab-${tab.id}`}
            href={tab.hash}
            role="tab"
            aria-controls={`panel-${tab.id}`}
            aria-selected={activeTab === tab.id}
            aria-label={tab.label}
            title={tab.label}
            tabIndex={activeTab === tab.id ? 0 : -1}
            onKeyDown={(event) => navigateTabs(event, index)}
          >
            <span className={`icon ${tab.icon}`} aria-hidden="true" />
            <span className="sidebar-label">{tab.label}</span>
          </a>
        ))}
      </div>

      <div className="sidebar-foot">
        <label className="theme-switch" title="Светлая тема">
          <input
            className="visually-hidden"
            type="checkbox"
            role="switch"
            aria-label="Светлая тема"
            checked={lightTheme}
            onChange={(event) => onThemeChange(event.currentTarget.checked)}
          />
          <span className="theme-track" aria-hidden="true" />
          <span className="icon sun" aria-hidden="true" />
          <span className="sidebar-label">Светлая тема</span>
        </label>
        <button
          className="sidebar-toggle"
          type="button"
          aria-controls="app-sidebar"
          aria-expanded={!collapsed}
          aria-label={sidebarAction}
          title={sidebarAction}
          onClick={onToggle}
        >
          <span className="icon chevron" aria-hidden="true" />
          <span className="sidebar-label">Скрыть</span>
        </button>
      </div>
    </aside>
  );
}
