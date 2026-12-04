import React from 'react';
import ReactDOM from 'react-dom/client';
import App from './App';
import { ErrorBoundary } from './components/ErrorBoundary';
import { initTheme } from './theme';
import './styles.css';

// Тему ставим ДО первой отрисовки. Из эффекта в App поздно: эффекты детей
// выполняются раньше родительских, графики uPlot успевали создаться с палитрой
// midnight и оставались циановыми в любой теме до ручного переключения.
async function start() {
  // Seed a new browser with the migrated dashboard; keep its later edits local.
  try {
    if (!localStorage.getItem('sm.grid.v2') && !localStorage.getItem('sm.central.seeded')) {
      const response = await fetch('/api/central/ui-defaults', { signal: AbortSignal.timeout(2500) });
      if (response.ok && response.headers.get('content-type')?.includes('application/json')) {
        const defaults = await response.json() as Record<string, unknown>;
        for (const key of ['sm.grid.v2', 'sm.theme', 'sm.palette', 'sm.page', 'sm.rail.open']) {
          if (typeof defaults[key] === 'string' && localStorage.getItem(key) === null) localStorage.setItem(key, defaults[key] as string);
        }
        localStorage.setItem('sm.central.seeded', '1');
      }
    }
  } catch { /* The regular local dashboard also works without a central server. */ }
  initTheme();

// прозрачный фон нужен раньше первой отрисовки: html/body/#root красят фон
// темы (см. styles.css), а оверлей — это дырка в окне, не страница
if (new URLSearchParams(location.search).get('overlay') === '1') {
  document.documentElement.classList.add('overlay-page');
}

ReactDOM.createRoot(document.getElementById('root')!).render(
  <React.StrictMode>
    <ErrorBoundary label="root">
      <App />
    </ErrorBoundary>
  </React.StrictMode>
);
}
void start();
