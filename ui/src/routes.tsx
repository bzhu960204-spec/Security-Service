import type { RouteObject } from 'react-router';
import { AppLayout } from './layout/AppLayout';
import { menuEntries } from './layout/menu';
import { AboutPage } from './pages/about/AboutPage';
import { CompliancePage } from './pages/compliance/CompliancePage';
import { DefenderPage } from './pages/defender/DefenderPage';
import { EventsPage } from './pages/events/EventsPage';
import { NotFoundPage } from './pages/NotFoundPage';
import { PerformancePage } from './pages/performance/PerformancePage';
import { PlaceholderPage } from './pages/PlaceholderPage';
import { SettingsPage } from './pages/settings/SettingsPage';

function pageFor(path: string, label: string) {
  switch (path) {
    case '/about':
      return <AboutPage />;
    case '/compliance':
      return <CompliancePage />;
    case '/defender':
      return <DefenderPage />;
    case '/events':
      return <EventsPage />;
    case '/settings':
      return <SettingsPage />;
    case '/performance':
      return <PerformancePage />;
    default:
      return <PlaceholderPage title={label} />;
  }
}

export const routes: RouteObject[] = [
  {
    path: '/',
    element: <AppLayout />,
    children: [
      ...menuEntries.map((entry) =>
        entry.path === '/'
          ? { index: true, element: pageFor(entry.path, entry.label) }
          : { path: entry.path, element: pageFor(entry.path, entry.label) },
      ),
      { path: '*', element: <NotFoundPage /> },
    ],
  },
];
