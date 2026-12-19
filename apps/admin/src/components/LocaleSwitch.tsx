import { useTranslation } from 'react-i18next';
import type { Locale } from '../i18n';

const LABELS: Record<Locale, string> = { ru: 'RU', en: 'EN' };

export function LocaleSwitch({ value, onChange }: { value: Locale; onChange: (locale: Locale) => void }) {
  const { t } = useTranslation();
  return (
    <div className="flex items-center gap-1 rounded-full border border-(--color-line) bg-(--color-surface-muted) p-1">
      <span id="admin-locale-label" className="sr-only">
        {t('app.languageLabel')}
      </span>
      {(['ru', 'en'] as const).map((locale) => {
        const active = locale === value;
        return (
          <button
            key={locale}
            type="button"
            aria-pressed={active}
            aria-describedby="admin-locale-label"
            onClick={() => onChange(locale)}
            className={
              active
                ? 'min-h-10 rounded-full bg-(--color-brand) px-3 text-xs font-semibold text-white focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)'
                : 'min-h-10 rounded-full px-3 text-xs font-semibold text-(--color-ink-muted) hover:text-(--color-ink) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)'
            }
          >
            {LABELS[locale]}
            <span className="sr-only"> — {t(`app.languageNames.${locale}`)}</span>
          </button>
        );
      })}
    </div>
  );
}
