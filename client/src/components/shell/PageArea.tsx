import { Suspense } from 'react';
import { Outlet } from 'react-router-dom';
import { Button } from '@/components/ui/button';
import EmptyState from '../common/EmptyState';
import { SkeletonRows } from '../common/Loading';

/** Where the current page shows, inside the sidebar and topbar. Pages download on first use (#293). */
export default function PageArea() {
  return (
    <Suspense fallback={<SkeletonRows rows={6} label="Loading page" />}>
      <Outlet />
    </Suspense>
  );
}

/**
 * Instead of a page that could not be shown. The usual reason is a tab left open across a deploy: the file it asks for is
 * gone, and only loading the app again gets the new names.
 */
export function PageError() {
  return (
    <EmptyState
      page
      variant="error"
      title="This page couldn't be shown"
      description="The app may have been updated since you opened it, or the connection failed. Reload to try again."
      action={<Button onClick={() => window.location.reload()}>Reload</Button>}
    />
  );
}
