import { Component, type ErrorInfo, type ReactNode } from 'react';

interface Props {
  children: ReactNode;
  label?: string;
  compact?: boolean;
}

interface State {
  error: Error | null;
}

/**
 * Исключение при отрисовке одного окна не должно превращать в пустой экран весь дашборд:
 * показываем заглушку с кнопкой «Повторить», остальные окна продолжают работать.
 */
export class ErrorBoundary extends Component<Props, State> {
  state: State = { error: null };

  static getDerivedStateFromError(error: Error): State {
    return { error };
  }

  componentDidCatch(error: Error, info: ErrorInfo) {
    console.error('[ui]', this.props.label ?? 'app', error, info.componentStack);
  }

  render() {
    const { error } = this.state;
    if (!error) return this.props.children;
    return (
      <div className="error-boundary" role="alert">
        <b>{this.props.compact ? 'Не удалось отобразить окно' : 'Ошибка интерфейса'}</b>
        <code>{error.message}</code>
        <button type="button" onClick={() => this.setState({ error: null })}>Повторить</button>
      </div>
    );
  }
}
