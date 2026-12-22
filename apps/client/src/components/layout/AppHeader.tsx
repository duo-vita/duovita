import { useTranslation } from 'react-i18next';
import { useLocation, useNavigate } from 'react-router-dom';
import { LogOut } from 'lucide-react';
import { useSession } from '../../api/queries';
import { useLogout } from '../../api/mutations';
import { usePreferencesStore } from '../../stores/preferencesStore';
import { LocaleSwitch } from './LocaleSwitch';
import { ThemeToggle } from './ThemeToggle';
import type { Locale } from '../../i18n';

export function AppHeader() {
  const { t, i18n } = useTranslation();
  const navigate = useNavigate();
  const location = useLocation();
  const session = useSession();
  const logout = useLogout();
  const locale = usePreferencesStore((state) => state.locale);
  const setLocale = usePreferencesStore((state) => state.setLocale);

  const isLoginPage = location.pathname === '/login';
  const isAuthenticated = session.data?.isAuthenticated === true;
  const userName = session.data?.userName ?? '';
  // Synthetic demo accounts have localized display names; anything else keeps its user name.
  const displayName = i18n.exists(`auth.participants.${userName}`) ? t(`auth.participants.${userName}`) : userName;

  return (
    <header className="border-b border-(--color-line) bg-(--color-surface)">
      <div className="mx-auto flex w-full max-w-6xl flex-wrap items-center gap-3 px-4 py-3 sm:px-6">
        <button
          type="button"
          onClick={() => navigate('/')}
          className="inline-flex min-h-11 items-center rounded-(--radius-sm) px-2 text-lg font-bold tracking-tight text-(--color-ink) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)"
        >
          {t('app.name')}
        </button>
        <span
          className="inline-flex items-center gap-1 rounded-full border border-(--color-brand) bg-(--color-brand-soft) px-2 py-0.5 text-xs font-bold text-(--color-brand-ink)"
          title={t('auth.adultsOnly')}
        >
          <span aria-hidden="true">18+</span>
          <span className="sr-only">{t('auth.adultsOnly')}</span>
        </span>
        <span className="hidden text-sm text-(--color-ink-muted) sm:inline">{t('app.demo')}</span>

        <div className="ml-auto flex min-w-0 flex-wrap items-center justify-end gap-2">
          <LocaleSwitch value={locale} onChange={(next: Locale) => void setLocale(next)} />
          <ThemeToggle />
          {isAuthenticated && !isLoginPage ? (
            <>
              <span className="hidden text-sm text-(--color-ink-muted) md:inline">
                {t('auth.signedInAs', { name: displayName })}
              </span>
              <button
                type="button"
                onClick={() => logout.mutate(undefined, { onSuccess: () => navigate('/login') })}
                className="inline-flex min-h-11 items-center gap-2 rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) px-3 text-sm font-medium text-(--color-ink) hover:bg-(--color-surface-muted) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) disabled:opacity-60"
                disabled={logout.isPending}
              >
                <LogOut aria-hidden="true" className="size-4" />
                {t('auth.logout')}
              </button>
            </>
          ) : null}
        </div>
      </div>
    </header>
  );
}
