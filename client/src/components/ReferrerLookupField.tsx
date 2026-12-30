import { useEffect, useRef, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { getReferrer, searchReferrers } from '../services/api';
import type { ReferrerOption } from '../types';
import SearchableDropdown from './SearchableSelect';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Field } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { queryKeys } from '@/queryKeys';

export interface Referrer {
  name: string;
  email: string;
  employeeId: string;
}

const MIN_QUERY = 2;
const DEBOUNCE_MS = 300;
const UNAVAILABLE_HINT = "Employee directory is unavailable. Enter the referrer's details manually.";

/**
 * Whether there is an employee directory to search (#157). An empty query is answered by our own API without asking the
 * directory anything, so ticking "Referred by an employee" costs it no request.
 */
function useDirectoryConfigured(enabled: boolean): boolean {
  const { data } = useQuery({
    queryKey: queryKeys.referrers.directory,
    queryFn: () => searchReferrers(''),
    enabled,
    retry: false,
    staleTime: 5 * 60_000,
  });
  return !!data && data.reason !== 'not_configured';
}

/** The employee behind a stored id, leavers included. Null while loading, or when the directory has no answer. */
// oxlint-disable-next-line react/only-export-components
export function useReferrer(employeeId: string | null | undefined, enabled = true): ReferrerOption | null {
  const configured = useDirectoryConfigured(enabled && !!employeeId);
  const { data } = useQuery({
    queryKey: queryKeys.referrers.detail(employeeId),
    queryFn: () => getReferrer(employeeId!),
    enabled: enabled && configured && !!employeeId,
    retry: false,
    staleTime: 15 * 60_000,
  });
  return data?.items[0] ?? null;
}

function useReferrerSearch(query: string) {
  const [debounced, setDebounced] = useState('');
  useEffect(() => {
    const timer = setTimeout(() => setDebounced(query.trim()), DEBOUNCE_MS);
    return () => clearTimeout(timer);
  }, [query]);

  const enabled = debounced.length >= MIN_QUERY;
  const { data, isError, isFetching } = useQuery({
    queryKey: queryKeys.referrers.search(debounced),
    queryFn: () => searchReferrers(debounced),
    enabled,
    // The answer already says when the directory is down; asking again would only make the recruiter wait.
    retry: false,
    // Not kept: searching the same name again after an outage must ask again, not replay the failure. The server caches.
    gcTime: 0,
  });

  // The last real answer stays on screen while the next one loads, and if the directory goes down in between.
  const [last, setLast] = useState<{ items: ReferrerOption[]; truncated: boolean }>({ items: [], truncated: false });
  useEffect(() => {
    if (data?.available) setLast({ items: data.items, truncated: data.truncated });
  }, [data]);

  return {
    ...last,
    answered: enabled && !!data?.available && debounced === query.trim(),
    down: enabled && (isError || data?.reason === 'unavailable'),
    searching: query.trim().length >= MIN_QUERY && (isFetching || debounced !== query.trim()),
  };
}

/**
 * Who referred a candidate (#157): a search in the employee directory, or three text inputs.
 *
 * The inputs are the fallback for everything: no directory set up (the default, where nothing hints that one exists), a
 * directory that is down, a contractor who is not in it, or a stored referrer it no longer knows. Nothing here can block
 * a save.
 */
export default function ReferrerLookupField({
  value,
  onChange,
  errors = {},
}: {
  value: Referrer;
  onChange: (next: Referrer) => void;
  errors?: { name?: string; email?: string };
}) {
  const configured = useDirectoryConfigured(true);
  const [query, setQuery] = useState('');
  const [picked, setPicked] = useState<ReferrerOption | null>(null);
  const [manual, setManual] = useState(false);
  const search = useReferrerSearch(query);

  const stored = useReferrer(value.employeeId || null, picked?.employeeId !== value.employeeId);
  const employee = picked?.employeeId === value.employeeId ? picked : stored;

  // Going down with nothing on screen hands over to the inputs, keeping what was typed as the name.
  const wentDown = configured && search.down && search.items.length === 0;
  const latest = useRef({ value, query, onChange });
  latest.current = { value, query, onChange };
  useEffect(() => {
    if (!wentDown) return;
    const { value: v, query: q, onChange: change } = latest.current;
    setManual(true);
    if (!v.name && q.trim()) change({ ...v, name: q.trim() });
  }, [wentDown]);

  const enterManually = () => {
    setManual(true);
    setPicked(null);
    onChange({ name: value.name || query.trim(), email: value.email, employeeId: '' });
  };
  const startSearch = () => {
    setManual(false);
    setPicked(null);
    setQuery('');
    onChange({ name: '', email: '', employeeId: '' });
  };

  const hasDetails = !!(value.name || value.email || value.employeeId);

  if (configured && !manual && employee && value.employeeId) {
    return (
      <div className="flex flex-wrap items-center gap-3 rounded-[var(--radius-lg)] border border-border bg-surface-muted p-3">
        <div className="min-w-0 flex-1 basis-48">
          <p className="flex flex-wrap items-center gap-2 font-medium">
            <span className="break-words">{value.name}</span>
            {!employee.isActive && <Badge variant="neutral">No longer at Ajentica</Badge>}
          </p>
          <p className="break-words text-[length:var(--text-sm)] text-muted-foreground">
            {[value.email, value.employeeId, employee.jobTitle].filter(Boolean).join(' · ')}
          </p>
        </div>
        <Button type="button" size="sm" variant="outline" onClick={startSearch}>Change</Button>
        <Button type="button" size="sm" variant="ghost" onClick={enterManually}>Enter manually</Button>
      </div>
    );
  }

  if (configured && !manual && !hasDetails) {
    const error = errors.name || errors.email;
    return (
      <Field
        label="Referrer"
        required
        error={error ? 'Pick the employee, or enter their details manually.' : undefined}
        help={
          search.down
            ? UNAVAILABLE_HINT
            : search.truncated
              ? `Showing the first ${search.items.length}. Keep typing to narrow it down.`
              : 'Search by name, email or employee ID.'
        }
      >
        {(p) => (
          <div className="flex flex-wrap items-start gap-2">
            <SearchableDropdown<string>
              id={p.id}
              className="min-w-0 flex-1 basis-60"
              isInvalid={!!p['aria-invalid']}
              options={
                query.trim().length < MIN_QUERY
                  ? []
                  : search.items.map((e) => ({
                      id: e.employeeId,
                      name: e.fullName,
                      subtitle: [e.workEmail, e.jobTitle, e.department].filter(Boolean).join(' · '),
                    }))
              }
              value={null}
              onChange={(id: string | null) => {
                const chosen = search.items.find((e) => e.employeeId === id);
                if (!chosen) return;
                setPicked(chosen);
                onChange({ name: chosen.fullName, email: chosen.workEmail, employeeId: chosen.employeeId });
              }}
              onQueryChange={setQuery}
              disableClientFilter
              loading={search.searching}
              clearable={false}
              placeholder="Search employees…"
              emptyMessage={search.answered ? 'No matching employee' : 'Type at least 2 characters'}
            />
            <Button type="button" variant="ghost" onClick={enterManually}>Enter manually</Button>
          </div>
        )}
      </Field>
    );
  }

  const set = (patch: Partial<Referrer>) => {
    if (configured) setManual(true); // Typing decides: a late answer must not swap the inputs away.
    onChange({ ...value, ...patch });
  };

  return (
    <div className="flex flex-col gap-3">
      <div className="grid gap-4 md:grid-cols-3">
        <Field label="Referrer name" required error={errors.name}>
          {(p) => <Input {...p} value={value.name} onChange={(e) => set({ name: e.target.value })} />}
        </Field>
        <Field label="Referrer email" required error={errors.email}>
          {(p) => <Input {...p} type="email" value={value.email} onChange={(e) => set({ email: e.target.value })} />}
        </Field>
        <Field label="Employee ID">
          {(p) => <Input {...p} maxLength={100} placeholder="Optional" value={value.employeeId} onChange={(e) => set({ employeeId: e.target.value })} />}
        </Field>
      </div>
      {configured && (
        <div className="flex flex-wrap items-center gap-2 text-[length:var(--text-sm)] text-muted-foreground">
          {search.down && <span role="status">{UNAVAILABLE_HINT}</span>}
          <Button type="button" size="sm" variant="ghost" onClick={startSearch}>Search employees instead</Button>
        </div>
      )}
    </div>
  );
}
