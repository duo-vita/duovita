import { useTranslation } from 'react-i18next';
import type { Locale } from '../../i18n';

interface LocaleSwitchProps {
  value: Locale;
  onChange: (locale: Locale) => void;
}

const LOCALE_LABELS: Record<Locale, string> = { ru: 'RU', en: 'EN' };

export function LocaleSwitch({ value, onChange }: LocaleSwitchProps) {
  const { t } = useTranslation();

  return (
    <div className="flex items-center gap-1 rounded-full border border-(--color-line) bg-(--color-surface-muted) p-1">
      <span id="locale-switch-label" className="sr-only">
        {t('app.languageLabel')}
      </span>
      {(['ru', 'en'] as const).map((locale) => {
        const active = locale === value;
        return (
          <button
            key={locale}
            type="button"
            aria-pressed={active}
            aria-describedby="locale-switch-label"
            onClick={() => onChange(locale)}
            className={
              active
                ? 'min-h-11 min-w-11 rounded-full bg-(--color-brand) px-3 text-xs font-semibold text-white focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)'
                : 'min-h-11 min-w-11 rounded-full px-3 text-xs font-semibold text-(--color-ink-muted) hover:text-(--color-ink) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)'
            }
          >
            {LOCALE_LABELS[locale]}
            <span className="sr-only"> — {t(`app.languageNames.${locale}`)}</span>
          </button>
        );
      })}
    </div>
  );
}
