import { useTranslation } from 'react-i18next';
import type { WorldHubStatus } from '@duovita/api-client';

const STATUS_KEY: Record<WorldHubStatus, string> = {
  connected: 'world.liveOn',
  connecting: 'world.liveConnecting',
  reconnecting: 'world.liveReconnecting',
  disconnected: 'world.liveOff'
};

export function LiveStatus({ status }: { status: WorldHubStatus }) {
  const { t } = useTranslation();
  const online = status === 'connected';
  return (
    <span
      role="status"
      className="inline-flex items-center gap-2 text-xs font-medium text-(--color-ink-muted)"
    >
      <span
        aria-hidden="true"
        className={
          online
            ? 'size-2 rounded-full bg-(--color-success)'
            : 'size-2 rounded-full border border-(--color-line) bg-(--color-surface-muted)'
        }
      />
      {t(STATUS_KEY[status])}
    </span>
  );
}
