import { Component, type ErrorInfo, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, AlertTitle, Button } from '@duovita/ui';

interface ErrorBoundaryProps {
  children: ReactNode;
  labels: { title: string; body: string; action: string };
}

interface ErrorBoundaryState {
  hasError: boolean;
}

class ErrorBoundaryInner extends Component<ErrorBoundaryProps, ErrorBoundaryState> {
  override state: ErrorBoundaryState = { hasError: false };

  static getDerivedStateFromError(): ErrorBoundaryState {
    return { hasError: true };
  }

  override componentDidCatch(error: Error, info: ErrorInfo): void {
    console.error('DuoVita UI error', error, info.componentStack);
  }

  override render() {
    if (!this.state.hasError) return this.props.children;
    const { labels } = this.props;
    return (
      <Alert tone="danger">
        <AlertTitle>{labels.title}</AlertTitle>
        <AlertDescription>{labels.body}</AlertDescription>
        <div className="mt-3">
          <Button onClick={() => window.location.reload()}>{labels.action}</Button>
        </div>
      </Alert>
    );
  }
}

/** Last-resort boundary: keeps a rendering failure from blanking the whole app. */
export function ErrorBoundary({ children }: { children: ReactNode }) {
  const { t } = useTranslation();
  return (
    <ErrorBoundaryInner
      labels={{
        title: t('errors.title'),
        body: t('errors.boundaryBody'),
        action: t('app.reload')
      }}
    >
      {children}
    </ErrorBoundaryInner>
  );
}