/**
 * What the candidates search box is looking for, for marking it in a CV's text (#14).
 *
 * The matching rule mirrors CandidateSearch.cs on the server: a word matches from the beginning of a word in the text,
 * and a quoted term, a stopword, or a term of one or two letters or digits only matches a whole word. Change one and
 * change the other. Terms that are excluded (NOT, a leading "-") are never marked.
 */
const STOPWORDS = new Set(
  ('a about an are as at be by com de en for from how i in is it la of on or that the this to was what when where who ' +
    'will with und www').split(' '),
);

export interface SearchTerm {
  text: string;
  isPhrase: boolean;
}

const TOKEN = /"([^"]*)"?|\(|\)|-(?=\S)|[^\s"()]+/g;
const hasLetterOrDigit = (s: string) => /[\p{L}\p{N}]/u.test(s);

/** The terms a search asks for, without the ones it excludes. */
export function wantedTerms(query: string): SearchTerm[] {
  const terms: SearchTerm[] = [];
  // Whether the text at each open parenthesis level is excluded; the last entry is the current level.
  const levels = [false];
  let negate = false;

  for (const m of query.matchAll(TOKEN)) {
    const token = m[0];
    const current = levels[levels.length - 1];
    if (token === '(') {
      levels.push(current !== negate);
      negate = false;
    } else if (token === ')') {
      if (levels.length > 1) levels.pop();
      negate = false;
    } else if (token === 'NOT' || (token === '-' && /\S/.test(query[m.index + 1] ?? ''))) {
      negate = !negate;
    } else if (token === 'AND' || token === 'OR') {
      negate = false;
    } else {
      const isPhrase = m[1] !== undefined;
      const text = (isPhrase ? m[1] : token.replace(/[,;]+$/, '')).trim();
      if (hasLetterOrDigit(text) && current === negate) terms.push({ text, isPhrase });
      negate = false;
    }
  }
  return terms;
}

function termPattern({ text, isPhrase }: SearchTerm): string {
  const body = text
    .split(/\s+/)
    .map((w) => w.replace(/[\\^$.*+?()[\]{}|/-]/g, '\\$&'))
    .join('\\s+');
  const alnum = [...text].filter(hasLetterOrDigit).length;
  const wholeWord = isPhrase || alnum < 3 || STOPWORDS.has(text.toLowerCase());
  return `(?<![\\p{L}\\p{N}])${body}${wholeWord ? '(?![\\p{L}\\p{N}+#])' : '[\\p{L}\\p{N}]*'}`;
}

/** Splits text into plain and matching runs, in order. Joining every `text` gives the input back. */
export function splitMatches(text: string, query: string): { text: string; match: boolean }[] {
  const terms = wantedTerms(query);
  if (terms.length === 0 || !text) return text ? [{ text, match: false }] : [];

  // Longest first, so "java developer" wins over "java" where both start at the same place.
  const pattern = new RegExp(
    terms.map(termPattern).sort((a, b) => b.length - a.length).join('|'),
    'giu',
  );
  const parts: { text: string; match: boolean }[] = [];
  let end = 0;
  for (const m of text.matchAll(pattern)) {
    if (m.index > end) parts.push({ text: text.slice(end, m.index), match: false });
    parts.push({ text: m[0], match: true });
    end = m.index + m[0].length;
  }
  if (end < text.length) parts.push({ text: text.slice(end), match: false });
  return parts;
}

/** The link to a candidate, carrying the search that found them so their CV can open with it marked. */
export const candidateHref = (id: number, search?: string | null): string =>
  `/candidates/${id}${search ? `?q=${encodeURIComponent(search)}` : ''}`;
