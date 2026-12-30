import { expect, it } from 'vitest';
import { NAV_ROUTES } from '../navRoutes';
import source from './lazyPages.ts?raw';

it('every page in the sidebar can be downloaded ahead (#293)', () => {
  for (const { path } of NAV_ROUTES.filter((route) => !route.hidden)) expect(source, path).toContain(`'${path}': () => import(`);
});
