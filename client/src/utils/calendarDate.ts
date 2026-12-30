/**
 * Shows a calendar day the API sends as `YYYY-MM-DD` (an offer's start or expiry). Such a day has no time and no timezone,
 * so it must read the same everywhere. `new Date('2026-11-20')` is midnight UTC, which is still the 19th west of it (#283).
 */
export function formatCalendarDate(day: string): string {
  const [year, month, date] = day.slice(0, 10).split('-').map(Number);
  return new Date(year, month - 1, date).toLocaleDateString(undefined, { month: 'short', day: 'numeric', year: 'numeric' });
}
