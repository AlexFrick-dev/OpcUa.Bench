import './SignalsPage.css';

export function SignalsPage({ active }: { active: boolean }) {
  return (
    <section
      id="panel-signals"
      className="workspace signals-workspace"
      role="tabpanel"
      aria-labelledby="tab-signals"
      tabIndex={0}
      hidden={!active}
    >
      <div className="panel signal-list">
        <header className="panel-heading"><h1>Сигналы</h1></header>
        <div className="signal-tree">Список сигналов пуст.</div>
      </div>
      <div className="panel signal-editor" aria-label="Редактор сигналов">
        <p>Нет выбранного сигнала.</p>
      </div>
    </section>
  );
}
