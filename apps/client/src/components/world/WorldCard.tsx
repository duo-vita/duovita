import { useTranslation } from 'react-i18next';
import { Link } from 'react-router-dom';
import type { WorldView } from '@duovita/api-client';
import { Badge, Button, Card, CardDescription, CardTitle } from '@duovita/ui';
import { useChapter } from '../../api/queries';
import { formatDv } from '../../lib/format';

export function WorldCard({ world }: { world: WorldView }) {
  const { t, i18n } = useTranslation();
  const locale = i18n.language;
  const chapter = useChapter(world.worldId);
  const isChapter = chapter.data?.scenarioId === 'first-home';

  return (
    <Card className="flex flex-col gap-3">
      <div className="flex items-start justify-between gap-3">
        <CardTitle className="text-base">{isChapter ? t('chapter.title') : world.worldId}</CardTitle>
        <Badge>{isChapter ? t('worlds.chapter') : t('worlds.version', { version: world.version })}</Badge>
      </div>
      <CardDescription>
        {world.participants
          .map((participant) => participant.displayName[locale === 'ru' ? 'ru' : 'en'] ?? participant.userName)
          .join(' · ')}
      </CardDescription>
      <p className="text-sm text-(--color-ink)">
        {t('world.budget')}: <span className="font-semibold">{formatDv(world.budget, locale)}</span>
      </p>
      <div className="mt-auto">
        <Button asChild>
          <Link to={isChapter ? `/chapters/${world.worldId}` : `/worlds/${world.worldId}`}>
            {t(isChapter ? 'worlds.continueChapter' : 'worlds.open')}
          </Link>
        </Button>
      </div>
    </Card>
  );
}
