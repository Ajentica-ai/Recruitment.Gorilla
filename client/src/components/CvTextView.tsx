import { useEffect, useMemo, useRef, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { ChevronDown, ChevronUp } from 'lucide-react';
import { getCvText } from '../services/api';
import { splitMatches, wantedTerms } from '../utils/searchTerms';
import LoadingPanel from './common/Loading';
import { Button } from '@/components/ui/button';
import { queryKeys } from '@/queryKeys';

interface CvTextViewProps {
  candidateId: number;
  fileId: number;
  /** The candidates search to mark in the text. */
  search?: string;
}

/** A CV as the plain text the search reads, with the searched terms marked (#14). */
export default function CvTextView({ candidateId, fileId, search = '' }: CvTextViewProps) {
  const { data, isLoading, isError, refetch } = useQuery({
    queryKey: queryKeys.candidates.cvText(candidateId, fileId),
    queryFn: () => getCvText(candidateId, fileId),
    // Each request is recorded as someone reading the CV (#279), so coming back to the tab must not ask again.
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
  });

  const parts = useMemo(() => splitMatches(data?.text ?? '', search), [data?.text, search]);
  const matchCount = parts.filter((p) => p.match).length;
  const searching = wantedTerms(search).length > 0;

  const [current, setCurrent] = useState(0);
  const textRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    // Optional call: jsdom has no scrollIntoView.
    textRef.current?.querySelectorAll('mark')[current]?.scrollIntoView?.({ block: 'center' });
  }, [current, matchCount]);

  if (isLoading) return <LoadingPanel />;
  if (isError)
    return (
      <div className="m-auto flex flex-col items-center gap-3 p-12 text-center text-muted-foreground">
        <p>Couldn't load the text of this CV.</p>
        <Button size="sm" variant="outline" onClick={() => void refetch()}>Try again</Button>
      </div>
    );
  if (!data?.text)
    return (
      <p className="m-auto p-12 text-center text-muted-foreground">
        No text could be read from this file. It may be a scan.
      </p>
    );

  const step = (by: number) => setCurrent((c) => (c + by + matchCount) % matchCount);
  let matchIndex = -1;

  return (
    <div className="flex min-h-0 flex-1 flex-col">
      {searching && (
        <div className="flex shrink-0 items-center gap-2 border-b border-border px-4 py-2 text-[length:var(--text-sm)] text-muted-foreground">
          <span role="status" className="min-w-0 truncate">
            {matchCount === 0
              ? `No matches for ${search} in this CV's text`
              : `Match ${current + 1} of ${matchCount} for ${search}`}
          </span>
          {matchCount > 1 && (
            <span className="ml-auto flex shrink-0 gap-1">
              <Button size="sm" variant="ghost" aria-label="Previous match" onClick={() => step(-1)}>
                <ChevronUp size={14} aria-hidden="true" />
              </Button>
              <Button size="sm" variant="ghost" aria-label="Next match" onClick={() => step(1)}>
                <ChevronDown size={14} aria-hidden="true" />
              </Button>
            </span>
          )}
        </div>
      )}
      <div
        ref={textRef}
        tabIndex={0}
        role="region"
        aria-label="CV text"
        className="min-h-0 flex-1 overflow-auto whitespace-pre-wrap break-words p-6 leading-relaxed outline-none focus-visible:ring-[3px] focus-visible:ring-inset focus-visible:ring-[var(--focus-ring)]"
      >
        {parts.map((p, i) => {
          if (!p.match) return p.text;
          matchIndex += 1;
          return (
            <mark
              key={i}
              aria-current={matchIndex === current || undefined}
              className="rounded-[var(--radius-sm)] bg-[var(--warning-border)] text-foreground aria-[current]:ring-2 aria-[current]:ring-[var(--warning)]"
            >
              {p.text}
            </mark>
          );
        })}
      </div>
    </div>
  );
}
