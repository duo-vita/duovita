import { Moon, Sun } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import { useAdminPreferencesStore } from '../stores/preferencesStore';

export function ThemeToggle() {
  const { t } = useTranslation();
  const theme = useAdminPreferencesStore((state) => state.theme);
  const setTheme = useAdminPreferencesStore((state) => state.setTheme);
  const isDark = theme === 'dark';

  return (
    <button
      type="button"
      onClick={() => void setTheme(isDark ? 'light' : 'dark')}
      aria-pressed={isDark}
      aria-label={isDark ? t('app.themeLight') : t('app.themeDark')}
      title={isDark ? t('app.themeLight') : t('app.themeDark')}
      className="inline-flex size-11 items-center justify-center rounded-full border border-(--color-line) bg-(--color-surface) text-(--color-ink) hover:bg-(--color-surface-muted) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)"
    >
      {isDark ? <Sun aria-hidden="true" className="size-4" /> : <Moon aria-hidden="true" className="size-4" />}
    </button>
  );
}
