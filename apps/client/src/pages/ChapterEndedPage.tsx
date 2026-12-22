import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router-dom';
import { Button, Card, CardDescription, CardTitle } from '@duovita/ui';

export function ChapterEndedPage() {
	const { t } = useTranslation();
	const navigate = useNavigate();
	return (
		<Card className="mx-auto max-w-xl">
			<CardTitle>{t('chapter.ended.title')}</CardTitle>
			<CardDescription>{t('chapter.ended.body')}</CardDescription>
			<div className="mt-4">
				<Button onClick={() => navigate('/', { replace: true })}>{t('chapter.ended.home')}</Button>
			</div>
		</Card>
	);
}
