import { createBrowserRouter, Navigate, Outlet, RouterProvider } from 'react-router-dom';
import { ErrorBoundary } from './components/ErrorBoundary';
import { AppHeader } from './components/layout/AppHeader';
import { SkipLink } from './components/layout/SkipLink';
import { LoadingBlock } from './components/feedback/LoadingBlock';
import { useSession } from './api/queries';
import { LoginPage } from './pages/LoginPage';
import { NotFoundPage } from './pages/NotFoundPage';
import { WorldRoomPage } from './pages/WorldRoomPage';
import { WorldsPage } from './pages/WorldsPage';

/** Router state carried to /login so the page can explain why the user was redirected. */
export interface LoginLocationState {
  reason?: 'session-expired';
}

function RequireSession() {
  const session = useSession();

  if (session.isPending) {
    return <LoadingBlock labelKey="app.loading" />;
  }

  if (session.isError || !session.data?.isAuthenticated) {
    // A failed session check (401/network) means the cookie is gone: redirect with a reason
    // instead of silently landing on the login form.
    return <Navigate to="/login" replace state={{ reason: 'session-expired' } satisfies LoginLocationState} />;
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
  const router = createBrowserRouter([
    {
      element: <AppShell />,
      children: [
        { path: '/login', element: <LoginPage /> },
        {
          element: <RequireSession />,
          children: [
            { index: true, element: <WorldsPage /> },
            { path: 'worlds/:worldId', element: <WorldRoomPage /> },
            { path: '*', element: <NotFoundPage /> }
          ]
        }
      ]
    }
  ]);

  return <RouterProvider router={router} />;
}