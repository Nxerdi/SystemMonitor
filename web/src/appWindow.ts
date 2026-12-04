/**
 * Мост к нативной оболочке. Дашборд живёт и в браузере, и в своём окне WebView2;
 * титульную полосу с кнопками показываем только во втором случае.
 *
 * Почему через сообщения, а не `-webkit-app-region: drag`: это возможность Electron,
 * WebView2 её не поддерживает. Перетаскивание за шапку приходится просить у хоста,
 * который отдаёт его системе (и заодно получает Aero Snap даром).
 */

interface WebViewBridge {
  postMessage(message: string): void;
  addEventListener(type: 'message', listener: (e: { data: unknown }) => void): void;
  removeEventListener(type: 'message', listener: (e: { data: unknown }) => void): void;
}

function bridge(): WebViewBridge | null {
  const wv = (window as unknown as { chrome?: { webview?: WebViewBridge } }).chrome?.webview;
  return wv ?? null;
}

/** true — дашборд открыт в окне приложения, а не во вкладке браузера. */
export function isAppWindow(): boolean {
  return bridge() !== null;
}

export type WindowCommand = 'drag' | 'minimize' | 'maximize' | 'close' | 'state';

export function sendWindowCommand(cmd: WindowCommand): void {
  bridge()?.postMessage(`window:${cmd}`);
}

/**
 * Подписка на состояние «развёрнуто/нет», чтобы кнопка показывала верную иконку.
 * Возвращает функцию отписки; в браузере — пустышку.
 */
export function onMaximizedChange(cb: (maximized: boolean) => void): () => void {
  const wv = bridge();
  if (!wv) return () => { /* в браузере состояния окна нет */ };

  const listener = (e: { data: unknown }) => {
    if (typeof e.data !== 'string') return;
    if (e.data === 'window:maximized:1') cb(true);
    else if (e.data === 'window:maximized:0') cb(false);
  };
  wv.addEventListener('message', listener);
  sendWindowCommand('state');   // спросим текущее сразу
  return () => wv.removeEventListener('message', listener);
}

/**
 * Можно ли начинать перетаскивание окна с этого элемента: кнопки, поля и вкладки
 * должны работать как обычно, за них тянуть нельзя.
 */
export function isDragSurface(target: EventTarget | null): boolean {
  if (!(target instanceof Element)) return false;
  return !target.closest('button, a, input, select, textarea, label, [data-no-drag]');
}
