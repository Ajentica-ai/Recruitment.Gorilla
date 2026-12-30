import { expect, it } from 'vitest';
import { queryKeys } from './queryKeys';

const sources = import.meta.glob<string>(['./**/*.{ts,tsx}', '!./**/*.test.*', '!./queryKeys.ts'], { query: '?raw', import: 'default', eager: true });

it('no file writes a query key out by hand (#288)', () => {
  const byHand = Object.entries(sources)
    .filter(([, code]) => /queryKey:\s*\[|(?:set|get)QueryData(?:<[^>]*>)?\(\s*\[/.test(code))
    .map(([file]) => file);
  expect(Object.keys(sources).length).toBeGreaterThan(100);
  expect(byHand).toEqual([]);
});

it('no two entries share a key by accident', () => {
  const keys: string[] = [];
  const walk = (node: unknown) => {
    if (Array.isArray(node)) keys.push(JSON.stringify(node));
    else if (typeof node === 'function') keys.push(JSON.stringify(node('1', '2', '3', '4')));
    else Object.values(node as object).forEach(walk);
  };
  walk(queryKeys);
  expect(keys.filter((key, i) => keys.indexOf(key) !== i)).toEqual([]);
});
