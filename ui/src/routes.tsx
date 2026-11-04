import type { RouteObject } from 'react-router';
import { AppLayout } from './layout/AppLayout';
import { menuEntries } from './layout/menu';
import { AboutPage } from './pages/about/AboutPage';
import { NotFoundPage } from './pages/NotFoundPage';
import { PlaceholderPage } from './pages/PlaceholderPage';

export const routes: RouteObject[] = [
  {
    path: '/',
    element: <AppLayout />,
    children: [
      ...menuEntries.map((entry) =>
        entry.path === '/about'
          ? { path: entry.path, element: <AboutPage /> }
          : entry.path === '/'
            ? { index: true, element: <PlaceholderPage title={entry.label} /> }
            : { path: entry.path, element: <PlaceholderPage title={entry.label} /> },
      ),
      { path: '*', element: <NotFoundPage /> },
    ],
  },
];
