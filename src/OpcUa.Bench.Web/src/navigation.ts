import { useSyncExternalStore } from 'react';

export const tabs = [
  { id: 'signals', hash: '#signal-kinds', label: 'Сигналы', icon: 'pulse' },
  { id: 'servers', hash: '#opc-ua-server', label: 'OPC UA серверы', icon: 'server' },
] as const;

export type TabId = (typeof tabs)[number]['id'];

function subscribe(onChange: () => void) {
  window.addEventListener('hashchange', onChange);
  return () => window.removeEventListener('hashchange', onChange);
}

function getActiveTab(): TabId {
  return tabs.find((tab) => tab.hash === window.location.hash)?.id ?? tabs[0].id;
}

export function useActiveTab() {
  return useSyncExternalStore(subscribe, getActiveTab);
}
