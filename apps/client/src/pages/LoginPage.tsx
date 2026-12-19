import { useEffect, useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { Button, Card, CardDescription } from '@duovita/ui';
import { useLogin } from '../api/mutations';
import { useSession } from '../api/queries';
import { ErrorState } from '../components/feedback/ErrorState';
import { PageHeader } from '../components/layout/PageHeader';

const PARTICIPANTS = ['alice', 'bob', 'mallory'] as const;
type Participant = (typeof PARTICIPANTS)[number];

export function LoginPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const session = useSession();
  const login = useLogin();
  const [selected, setSelected] = useState<Participant>('alice');

  useEffect(() => {
    if (session.data?.isAuthenticated) {
      navigate('/', { replace: true });
    }
  }, [session.data, navigate]);

  function handleSubmit(event: FormEvent): void {
    event.preventDefault();
    login.mutate(selected, {
      onSuccess: () => navigate('/', { replace: true })
    });
  }

  return (
    <div className="mx-auto max-w-2xl">
      <PageHeader title={t('auth.title')} subtitle={t('auth.subtitle')} />

      <Card>
        <form onSubmit={handleSubmit} className="space-y-5">
          <fieldset>
            <legend className="text-sm font-semibold text-(--color-ink)">{t('auth.choose')}</legend>
            <p className="mt-1 text-xs text-(--color-ink-muted)">{t('auth.participant')}</p>

            <div className="mt-3 grid gap-3 sm:grid-cols-3">
              {PARTICIPANTS.map((participant) => {
                const active = selected === participant;
                const label = t(`auth.participants.${participant}`);
                return (
                  <label
                    key={participant}
                    className={
                      active
                        ? 'flex cursor-pointer flex-col items-center gap-2 rounded-(--radius-lg) border-2 border-(--color-brand) bg-(--color-brand-soft) p-4 text-center transition-colors'
                        : 'flex cursor-pointer flex-col items-center gap-2 rounded-(--radius-lg) border-2 border-(--color-line) bg-(--color-surface) p-4 text-center transition-colors hover:border-(--color-ink-muted)'
                    }
                  >
                    <input
                      type="radio"
                      name="participant"
                      value={participant}
                      checked={active}
                      onChange={() => setSelected(participant)}
                      className="sr-only"
                    />
                    <span
                      aria-hidden="true"
                      className="flex size-12 items-center justify-center rounded-full bg-(--color-surface-muted) text-lg font-bold text-(--color-ink)"
                    >
                      {label.slice(0, 1).toUpperCase()}
                    </span>
                    <span className="text-sm font-semibold text-(--color-ink)">{label}</span>
                    <span className="text-xs text-(--color-ink-muted)">{participant}</span>
                    <span className="sr-only">{t('auth.loginAs', { name: label })}</span>
                  </label>
                );
              })}
            </div>
          </fieldset>

          <p className="text-xs text-(--color-ink-muted)">{t('auth.outsiderNote')}</p>

          {login.isError ? <ErrorState error={login.error} titleKey="auth.loginFailed" /> : null}

          <Button type="submit" size="lg" disabled={login.isPending} className="w-full sm:w-auto">
            {login.isPending ? t('auth.loggingIn') : t('auth.loginButton')}
          </Button>
        </form>
      </Card>

      <CardDescription className="mt-4">{t('app.demo')}</CardDescription>
    </div>
  );
}
