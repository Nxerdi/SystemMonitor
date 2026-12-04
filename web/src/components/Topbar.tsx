import { CentralAlerts } from './CentralAlerts';
import { useCallback, useState } from 'react';
import { GpuControl } from './GpuControl';
import { isAppWindow, isDragSurface, sendWindowCommand } from '../appWindow';
import type { WidgetType } from '../layout';
import { AddMenu, AlertBell, MachineBar, StatusMenu, WindowControls, WindowSwitch } from './ShellParts';
import { IconDots, IconEdit } from './icons';

interface Props {
  title: string;
  /** на странице есть плитки (у обзора парка нет): добавление и правка доступны только там */
  editable: boolean;
  editing: boolean;
  onToggleEdit: () => void;
  onAdd: (type: WidgetType) => void;
  onReset: () => void;
  onPinAll: (tabId: string | null) => void;
  onOpenSource: (tabId: string) => void;
}

/**
 * Верхняя строка: заголовок страницы, компьютеры, окно времени, плитки, тревоги и состояние. Всегда одна строка — когда не хватает места,
 * элементы схлопываются (контейнерные запросы в styles.css: чипы → список, кнопки → значки), а редкое лежит в меню «⋯».
 * В своём окне она же служит титульной полосой.
 */
export function Topbar({ title, editable, editing, onToggleEdit, onAdd, onReset, onPinAll, onOpenSource }: Props) {
  const appWindow = isAppWindow();
  const [more, setMore] = useState(false);
  const [gpuOpen, setGpuOpen] = useState(false);
  const closeGpu = useCallback(() => setGpuOpen(false), []);

  const dragProps = appWindow
    ? {
        onPointerDown: (e: React.PointerEvent) => {
          if (e.button !== 0 || !isDragSurface(e.target)) return;
          sendWindowCommand('drag');
        },
        onDoubleClick: (e: React.MouseEvent) => {
          if (isDragSurface(e.target)) sendWindowCommand('maximize');
        }
      }
    : {};

  return (
    <header className={`topbar ${appWindow ? 'topbar-titlebar' : ''}`} {...dragProps}>
      <h1 className="topbar-title" title={title}>{title}</h1>
      <MachineBar onPinAll={onPinAll} />
      <span className="topbar-spacer" />
      <WindowSwitch />
      {editable && (
        <>
          <AddMenu onAdd={onAdd} className="btn topbar-add" label="+ Плитка" />
          <button className={`btn topbar-edit ${editing ? 'btn-active' : ''}`} onClick={onToggleEdit} data-no-drag
            title={editing ? 'выйти из режима правки' : 'режим правки: переносить, менять размер, удалять и привязывать плитки'}>
            <IconEdit /><span className="lbl">{editing ? 'готово' : 'правка'}</span>
          </button>
        </>
      )}
      <button className="btn topbar-gpu" data-no-drag onClick={() => setGpuOpen(true)} title="Управление видеокартами: мощность, частоты и охлаждение">GPU<span className="lbl"> · управление</span></button>
      {gpuOpen && <GpuControl onClose={closeGpu} />}
      <CentralAlerts fallback={<AlertBell />} onOpenSource={onOpenSource} />
      <StatusMenu />
      <div className="add-menu" data-no-drag>
        <button className="icon-btn" onClick={() => setMore(o => !o)} title="ещё"><IconDots /></button>
        {more && (
          <>
            <div className="pop-overlay" data-no-drag onClick={() => setMore(false)} />
            <div className="add-popup more-pop" data-no-drag>
              {editable && <button onClick={() => { onToggleEdit(); setMore(false); }}>{editing ? '✓ Выйти из режима правки' : '✎ Режим правки'}</button>}
              {editable && <button onClick={() => { if (confirm('Вернуть раскладку этой страницы по умолчанию?')) onReset(); setMore(false); }}>⟲ Сбросить раскладку</button>}
              {editable && <button onClick={() => { onPinAll(null); setMore(false); }}>Открепить компьютеры на всех карточках</button>}
            </div>
          </>
        )}
      </div>
      {appWindow && <WindowControls />}
    </header>
  );
}
