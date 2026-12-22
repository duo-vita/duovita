import { useMemo, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, AlertTitle, Badge, Button, Card, CardDescription, CardTitle } from '@duovita/ui';
import { ArrowDown, ArrowLeft, ArrowRight, ArrowUp, Hand } from 'lucide-react';
import { useApartmentGame } from '../../game/useApartmentGame';
import type { Direction, GameBridge } from '../../game/types';
import { TASK_IDS, useGameStore, type TaskId } from '../../stores/gameStore';

const TASK_KEY: Record<TaskId, string> = {
  plant: 'world.tasks.plant',
  dishes: 'world.tasks.dishes',
  sofa: 'world.tasks.sofa'
};

function prefersReducedMotion(): boolean {
  if (typeof window === 'undefined' || !window.matchMedia) return false;
  return window.matchMedia('(prefers-reduced-motion: reduce)').matches;
}

interface ApartmentGameProps {
  readonly mode?: 'world' | 'chapter';
  readonly chapterInventory?: readonly string[];
}

export function ApartmentGame({ mode = 'world', chapterInventory = [] }: ApartmentGameProps) {
  const { t } = useTranslation();
  const tasks = useGameStore((state) => state.tasks);
  const completedCount = useGameStore((state) => state.completedCount);
  const lastCompleted = useGameStore((state) => state.lastCompleted);
  const status = useGameStore((state) => state.status);
  const completeTask = useGameStore((state) => state.completeTask);
  const setPetPosition = useGameStore((state) => state.setPetPosition);
  const setStatus = useGameStore((state) => state.setStatus);

  const reducedMotion = useMemo(() => prefersReducedMotion(), []);

  const bridge = useMemo<GameBridge>(
    () => ({
      translate: (key, options) => t(key, options ?? {}),
      onTaskCompleted: (id) => completeTask(id),
      onPetMoved: (x, y) => setPetPosition({ x, y }),
      onReady: () => setStatus('ready'),
      onError: () => setStatus('error'),
      reducedMotion,
      mode,
      chapterInventory
    }),
    [t, completeTask, setPetPosition, setStatus, reducedMotion, mode, chapterInventory]
  );

  const { containerRef, apiRef } = useApartmentGame(bridge);

  function move(direction: Direction): void {
    apiRef.current?.move(direction);
  }

  if (mode === 'chapter') {
    return (
      <div className="relative aspect-video w-full">
        <div
          ref={containerRef}
          role="img"
          aria-label={t('chapter.room.sceneLabel')}
          className="absolute inset-0 overflow-hidden bg-[#1d1813]"
        />
        {status === 'error' ? (
          <div className="absolute inset-0 flex items-center justify-center p-4">
            <Alert tone="danger">
              <AlertTitle>{t('chapter.room.sceneUnavailable')}</AlertTitle>
            </Alert>
          </div>
        ) : null}
      </div>
    );
  }

  return (
    <Card>
      <div className="flex flex-wrap items-center justify-between gap-2">
        <CardTitle>{t('world.tasksTitle')}</CardTitle>
        <Badge tone={completedCount === TASK_IDS.length ? 'success' : 'neutral'}>
          {t('world.tasksDone', { done: completedCount, total: TASK_IDS.length })}
        </Badge>
      </div>
      <CardDescription>{t('world.tasksHint')}</CardDescription>

      <p aria-live="polite" className="sr-only">
        {lastCompleted ? t('world.taskCompleted', { task: t(TASK_KEY[lastCompleted]) }) : ''}
      </p>

      <div
        ref={containerRef}
        role="application"
        tabIndex={0}
        aria-label={t('world.sceneLabel')}
        aria-describedby="apartment-instructions"
        className="mt-4 aspect-video w-full overflow-hidden rounded-(--radius-md) border border-(--color-line) bg-[#1d1813] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) focus-visible:ring-offset-2 focus-visible:ring-offset-(--color-canvas)"
      />
      <p id="apartment-instructions" className="sr-only">
        {t('world.tasksHint')}
      </p>

      {status === 'error' ? (
        <Alert tone="danger" className="mt-3">
          <AlertTitle>{t('world.gameUnavailable')}</AlertTitle>
        </Alert>
      ) : null}

      <div className="mt-3 flex flex-wrap items-center gap-2" role="group" aria-label={t('world.controls')}>
        <ControlButton label={t('world.up')} onPress={() => move('up')}>
          <ArrowUp aria-hidden="true" className="size-4" />
        </ControlButton>
        <ControlButton label={t('world.left')} onPress={() => move('left')}>
          <ArrowLeft aria-hidden="true" className="size-4" />
        </ControlButton>
        <ControlButton label={t('world.down')} onPress={() => move('down')}>
          <ArrowDown aria-hidden="true" className="size-4" />
        </ControlButton>
        <ControlButton label={t('world.right')} onPress={() => move('right')}>
          <ArrowRight aria-hidden="true" className="size-4" />
        </ControlButton>
        <ControlButton label={t('world.interact')} onPress={() => apiRef.current?.interact()}>
          <Hand aria-hidden="true" className="size-4" />
        </ControlButton>
      </div>

      <ul className="mt-4 space-y-2" aria-label={t('world.tasksTitle')}>
        {TASK_IDS.map((id) => {
          const done = tasks[id];
          return (
            <li key={id} className="flex items-center justify-between gap-3 text-sm">
              <span className={done ? 'text-(--color-ink-muted) line-through' : 'text-(--color-ink)'}>
                {t(TASK_KEY[id])}
              </span>
              {done ? (
                <Badge tone="success">{t('purchases.status.confirmed')}</Badge>
              ) : (
                <Button
                  size="sm"
                  variant="secondary"
                  onClick={() => completeTask(id)}
                  aria-label={t('world.taskCompleteNamed', { task: t(TASK_KEY[id]) })}
                >
                  {t('world.taskComplete')}
                </Button>
              )}
            </li>
          );
        })}
      </ul>
    </Card>
  );
}

function ControlButton({
  label,
  onPress,
  children
}: {
  label: string;
  onPress: () => void;
  children: ReactNode;
}) {
  return (
    <button
      type="button"
      aria-label={label}
      title={label}
      onClick={onPress}
      className="inline-flex size-11 items-center justify-center rounded-full border border-(--color-line) bg-(--color-surface) text-(--color-ink) hover:bg-(--color-surface-muted) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) active:scale-95"
    >
      {children}
    </button>
  );
}
