import { useTranslation } from 'react-i18next';
import { createBrowserRouter, Navigate, Outlet, RouterProvider } from 'react-router-dom';
import { useSession } from './api/queries';
import { AppHeader } from './components/AppHeader';
import { LoadingBlock } from './components/feedback';
import { AdminDashboardPage } from './pages/AdminDashboardPage';
import { AdminLoginPage } from './pages/AdminLoginPage';
import { ForbiddenPage } from './pages/ForbiddenPage';
import { NotFoundPage } from './pages/NotFoundPage';
import { ReportsPage } from './pages/ReportsPage';
import { RouteErrorPage } from './pages/RouteErrorPage';

function RequireAdmin() {
  const session = useSession();

  if (session.isPending) return <LoadingBlock />;
  if (session.isError || !session.data?.isAuthenticated) return <Navigate to="/login" replace />;

  // Synthetic role check: the session must claim the admin role, otherwise show a clear 403 state.
  if (!session.data.roles.includes('admin')) return <ForbiddenPage />;

  return <Outlet />;
}

function AppShell() {
  const { t } = useTranslation();
  return (
	<>
	  <a
		href="#main"
		className="sr-only focus:not-sr-only focus:absolute focus:left-4 focus:top-4 focus:z-50 focus:rounded-(--radius-md) focus:bg-(--color-brand) focus:px-4 focus:py-2 focus:text-sm focus:font-semibold focus:text-white"
	  >
		{t('app.skipToContent')}
	  </a>
	  <AppHeader />
	  <main id="main" className="mx-auto w-full max-w-6xl flex-1 px-4 py-6 sm:px-6">
		<Outlet />
	  </main>
	</>
  );
}

export function AppRouter() {
  const router = createBrowserRouter([
	{
	  element: <AppShell />,
	  errorElement: <RouteErrorPage />,
	  children: [
		{ path: '/login', element: <AdminLoginPage /> },
		{
			element: <RequireAdmin />,
			children: [
			{ index: true, element: <AdminDashboardPage /> },
			{ path: 'reports', element: <ReportsPage /> }
			]
		},
		{ path: '*', element: <NotFoundPage /> }
	  ]
	}
  ]);

  return <RouterProvider router={router} />;
}
