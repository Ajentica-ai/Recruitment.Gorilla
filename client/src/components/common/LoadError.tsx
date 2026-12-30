import { Button } from '@/components/ui/button';
import EmptyState from './EmptyState';

/**
 * A list that could not be loaded, with a way to try again (#287). Show it for a query's `isLoadingError`, which is a failure
 * with nothing to show: after a failed refresh the list from before is still there and more use than this.
 */
export default function LoadError({ what, onRetry }: { what: string; onRetry: () => void }) {
  return (
    <EmptyState
      variant="error"
      title={`Couldn't load ${what}`}
      description="The request failed. This does not mean there are none."
      action={
        <Button variant="outline" onClick={onRetry}>
          Try again
        </Button>
      }
    />
  );
}
