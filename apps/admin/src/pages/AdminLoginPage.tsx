import { useEffect, useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { Button, Card, CardDescription } from '@duovita/ui';
import { useLogin } from '../api/queries';
import { useSession } from '../api/queries';
import { ErrorState } from '../components/feedback';
import { PageHeader } from '../components/PageHeader';
import { useDocumentTitle } from '../lib/useDocumentTitle';

const ACCOUNTS = ['admin', 'alice'] as const;
type Account = (typeof ACCOUNTS)[number];

export function AdminLoginPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const session = useSession();
  const login = useLogin();
  const [selected, setSelected] = useState<Account>('admin');
  useDocumentTitle('auth.metaTitle');

  useEffect(() => {
    if (session.data?.isAuthenticated) navigate('/', { replace: true });
  }, [session.data, navigate]);

  function handleSubmit(event: FormEvent): void {
    event.preventDefault();
    login.mutate(selected, { onSuccess: () => navigate('/', { replace: true }) });
  }

  return (
    <div className="mx-auto max-w-xl">
      <PageHeader title={t('auth.title')} subtitle={t('auth.subtitle')} />
      <Card>
        <form onSubmit={handleSubmit} className="space-y-4">
          <fieldset>
            <legend className="text-sm font-semibold text-(--color-ink)">{t('auth.choose')}</legend>
            <div className="mt-3 grid gap-3 sm:grid-cols-2">
              {ACCOUNTS.map((account) => {
                const active = selected === account;
                const role = account === 'admin' ? t('auth.roleAdmin') : t('auth.roleParticipant');
                return (
                  <label
                    key={account}
                    className={
                      active
                        ? 'flex cursor-pointer flex-col gap-1 rounded-(--radius-lg) border-2 border-(--color-brand) bg-(--color-brand-soft) p-4 focus-within:ring-2 focus-within:ring-(--color-focus) focus-within:ring-offset-2'
                        : 'flex cursor-pointer flex-col gap-1 rounded-(--radius-lg) border-2 border-(--color-line) bg-(--color-surface) p-4 hover:border-(--color-ink-muted) focus-within:ring-2 focus-within:ring-(--color-focus) focus-within:ring-offset-2'
                    }
                  >
                    <input
                      type="radio"
                      name="admin-account"
                      value={account}
                      checked={active}
                      onChange={() => setSelected(account)}
                      className="sr-only"
                    />
                    <span className="text-sm font-semibold text-(--color-ink)">{account}</span>
                    <span className="text-xs text-(--color-ink-muted)">{t('auth.roleLabel', { role })}</span>
                  </label>
                );
              })}
            </div>
          </fieldset>
          <CardDescription>{t('auth.note')}</CardDescription>
          {login.isError ? <ErrorState error={login.error} titleKey="auth.failed" /> : null}
          <Button type="submit" size="lg" disabled={login.isPending} className="w-full">
            {login.isPending ? t('auth.loggingIn') : t('auth.loginButton')}
          </Button>
        </form>
      </Card>
    </div>
  );
}
