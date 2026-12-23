import { createBrowserRouter, Navigate, Outlet, RouterProvider } from 'react-router-dom';
import { ErrorBoundary } from './components/ErrorBoundary';
import { AppHeader } from './components/layout/AppHeader';
import { SkipLink } from './components/layout/SkipLink';
import { LoadingBlock } from './components/feedback/LoadingBlock';
import { useSession } from './api/queries';
import { isUnauthorized } from './lib/problem';
import { hasSeenSession } from './lib/sessionMarker';
import { LoginPage } from './pages/LoginPage';
import { NotFoundPage } from './pages/NotFoundPage';
import { PairInvitationPage } from './pages/PairInvitationPage';
import { FirstHomeChapterPage } from './pages/FirstHomeChapterPage';
import { ChapterEndedPage } from './pages/ChapterEndedPage';
import { ReminderSettingsPage } from './pages/ReminderSettingsPage';
import { WorldRoomPage } from './pages/WorldRoomPage';
import { WorldsPage } from './pages/WorldsPage';

/** Router state carried to /login so the page can explain why the user was redirected. */
export interface LoginLocationState {
  reason?: 'session-expired';
}

/**
 * True only when a session really existed and the server no longer accepts it. React Query keeps
 * the previous authenticated response next to a failed refetch; the tab marker covers a full reload.
 * A first-time visitor, a network failure or a 5xx is never reported as an expired session.
 */
function sessionEnded(session: ReturnType<typeof useSession>): boolean {
  const hadSession = session.data?.isAuthenticated === true || hasSeenSession();
  const rejected =
    isUnauthorized(session.error) || (session.data !== undefined && !session.data.isAuthenticated);
  return hadSession && rejected;
}

function RequireSession() {
  const session = useSession();

  if (session.isPending) {
    return <LoadingBlock labelKey="app.loading" />;
  }

  if (session.isError || !session.data?.isAuthenticated) {
    // The session cookie is gone or was never there: redirect to the login form, with a reason only
    // when a session actually ended (see sessionEnded), so first-time visitors are not told otherwise.
    return (
      <Navigate
        to="/login"
        replace
        state={sessionEnded(session) ? ({ reason: 'session-expired' } satisfies LoginLocationState) : null}
      />
    );
  }

  return <Outlet />;
}

function AppShell() {
  return (
    <>
      <SkipLink />
      <AppHeader />
      <main id="main" className="mx-auto w-full max-w-6xl flex-1 px-4 py-6 sm:px-6">
        <ErrorBoundary>
          <Outlet />
        </ErrorBoundary>
      </main>
    </>
  );
}

export function AppRouter() {
  // Routes below are declared without the deployment base; `basename` applies it (`/` by default,
  // e.g. `/app/` when built with VITE_BASE_PATH) to every route, link and redirect in the app.
  const router = createBrowserRouter(
    [
      {
        element: <AppShell />,
        children: [
          { path: '/login', element: <LoginPage /> },
          {
            element: <RequireSession />,
            children: [
              { index: true, element: <WorldsPage /> },
              { path: 'worlds/:worldId', element: <WorldRoomPage /> },
              { path: 'pair-invitations/:invitationId', element: <PairInvitationPage /> },
              { path: 'chapters/:chapterId', element: <FirstHomeChapterPage /> },
              { path: 'chapters/:chapterId/ended', element: <ChapterEndedPage /> },
              { path: 'reminders/settings', element: <ReminderSettingsPage /> },
              { path: '*', element: <NotFoundPage /> }
            ]
          }
        ]
      }
    ],
    { basename: import.meta.env.BASE_URL }
  );

  return <RouterProvider router={router} />;
}
