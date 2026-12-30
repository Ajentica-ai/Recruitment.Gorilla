/** Splits a domain name over two lines at the space nearest its middle, so eight labels fit around the chart. */
export function twoLines(name: string): string[] {
  if (name.length <= 14) return [name];
  const spaces = [...name.matchAll(/ /g)].map((m) => m.index);
  if (spaces.length === 0) return [name];
  const at = spaces.reduce((best, i) => (Math.abs(i - name.length / 2) < Math.abs(best - name.length / 2) ? i : best));
  return [name.slice(0, at), name.slice(at + 1)];
}
