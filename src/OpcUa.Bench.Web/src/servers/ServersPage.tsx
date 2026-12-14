import './ServersPage.css';

export function ServersPage({ active }: { active: boolean }) {
  return (
    <section
      id="panel-servers"
      className="workspace servers-workspace"
      role="tabpanel"
      aria-labelledby="tab-servers"
      tabIndex={0}
      hidden={!active}
    >
      <div className="panel">
        <header className="panel-heading"><h1>OPC UA серверы</h1></header>
        <p className="empty-state">Серверы не настроены.</p>
      </div>
    </section>
  );
}
