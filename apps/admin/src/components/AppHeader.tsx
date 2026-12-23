import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router-dom';
import { NavLink } from 'react-router-dom';
import { useLogout, useSession } from '../api/queries';
import { useAdminPreferencesStore } from '../stores/preferencesStore';
import { LocaleSwitch } from './LocaleSwitch';
import { ThemeToggle } from './ThemeToggle';

function NavLinkLabel({ to, label }: { to: string; label: string }) {
	return (
	<NavLink
		to={to}
		end={to === '/'}
		className={({ isActive }) =>
		`inline-flex h-10 items-center rounded-(--radius-md) px-3 text-sm font-medium focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) ${
			isActive ? 'bg-(--color-brand-soft) text-(--color-brand-ink)' : 'text-(--color-ink-muted) hover:bg-(--color-surface-muted)'
		}`
		}
	>
		{label}
	</NavLink>
	);
}

export function AppHeader() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const session = useSession();
  const logout = useLogout();
  const locale = useAdminPreferencesStore((state) => state.locale);
  const setLocale = useAdminPreferencesStore((state) => state.setLocale);
  const isAuthenticated = session.data?.isAuthenticated === true;

  return (
	<header className="border-b border-(--color-line) bg-(--color-surface)">
	  <div className="mx-auto flex w-full max-w-6xl flex-wrap items-center gap-3 px-4 py-3 sm:px-6">
		<button
		  type="button"
		  onClick={() => navigate('/')}
		  className="rounded-(--radius-sm) text-lg font-bold tracking-tight text-(--color-ink) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)"
		>
		  {t('app.name')}
		</button>
		<span className="hidden text-sm text-(--color-ink-muted) sm:inline">{t('app.subtitle')}</span>
		<nav aria-label={t('app.name')} className="flex items-center gap-1">
			<NavLinkLabel to="/" label={t('worlds.title')} />
			<NavLinkLabel to="/reports" label={t('reports.title')} />
		</nav>
		<div className="ml-auto flex items-center gap-2">
		  <LocaleSwitch value={locale} onChange={(next) => void setLocale(next)} />
		  <ThemeToggle />
		  {isAuthenticated ? (
			<button
			  type="button"
			  onClick={() => logout.mutate(undefined, { onSuccess: () => navigate('/login') })}
			  disabled={logout.isPending}
			  className="inline-flex h-10 items-center rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) px-3 text-sm font-medium text-(--color-ink) hover:bg-(--color-surface-muted) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) disabled:opacity-60"
			>
			  {t('app.signOut')}
			</button>
		  ) : null}
		</div>
	  </div>
	</header>
  );
}
