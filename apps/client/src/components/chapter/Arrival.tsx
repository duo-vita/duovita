import { useTranslation } from 'react-i18next';
import { Button, Card, CardDescription, CardTitle } from '@duovita/ui';

interface ArrivalProps {
	readonly isReadOnly: boolean;
	readonly onChoose: () => void;
	readonly onExploreRoom: () => void;
	readonly onBrowseCatalog: () => void;
}

export function Arrival({ isReadOnly, onChoose, onExploreRoom, onBrowseCatalog }: ArrivalProps) {
	const { t } = useTranslation();

	return (
		<Card>
			<CardTitle>{t('chapter.arrival.title')}</CardTitle>
			<CardDescription>{t('chapter.arrival.narrator')}</CardDescription>
			<div className="mt-4 grid gap-2">
				<Button className="w-full" onClick={onChoose} disabled={isReadOnly}>
					{t('chapter.arrival.choose')}
				</Button>
				<Button className="w-full" variant="secondary" onClick={onExploreRoom}>
					{t('chapter.arrival.exploreRoom')}
				</Button>
				<Button className="w-full" variant="secondary" onClick={onBrowseCatalog}>
					{t('chapter.arrival.browseCatalog')}
				</Button>
			</div>
		</Card>
	);
}
