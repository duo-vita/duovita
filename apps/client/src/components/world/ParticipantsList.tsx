import { useTranslation } from 'react-i18next';
import type { WorldView } from '@duovita/api-client';
import { Badge } from '@duovita/ui';

interface ParticipantsListProps {
  world: WorldView;
  currentUser: string;
}

export function ParticipantsList({ world, currentUser }: ParticipantsListProps) {
  const { t, i18n } = useTranslation();
  const locale = i18n.language;

  return (
    <ul className="flex flex-wrap gap-2">
      {world.participants.map((participant) => {
        const displayName = participant.displayName[locale === 'ru' ? 'ru' : 'en'] ?? participant.userName;
        const isCurrentUser = participant.userName === currentUser;
        return (
          <li key={participant.userName}>
            <Badge tone={isCurrentUser ? 'brand' : 'neutral'} title={displayName}>
              {displayName}
              <span className="font-normal">· {isCurrentUser ? t('world.you') : t('world.partner')}</span>
            </Badge>
          </li>
        );
      })}
    </ul>
  );
}
