import { describe, it, expect } from 'vitest';
import { candidateHref, splitMatches, wantedTerms } from './searchTerms';

const texts = (q: string) => wantedTerms(q).map((t) => t.text);
const marked = (text: string, q: string) => splitMatches(text, q).filter((p) => p.match).map((p) => p.text);

describe('wantedTerms', () => {
  it.each([
    ['react node', ['react', 'node']],
    ['react AND (vue OR angular)', ['react', 'vue', 'angular']],
    ['java NOT spring', ['java']],
    ['java -spring', ['java']],
    ['java -(spring OR hibernate) kotlin', ['java', 'kotlin']],
    ['-(java -spring)', ['spring']],
    ['"machine learning" python', ['machine learning', 'python']],
    ['-"team lead" qa', ['qa']],
    ['full-stack', ['full-stack']],
    ['react - vue', ['react', 'vue']],
    ['react, node;', ['react', 'node']],
    ['OR & ()', []],
    ['', []],
  ])('%s', (query, expected) => expect(texts(query)).toEqual(expected));
});

describe('splitMatches', () => {
  it('marks whole words from their beginning, ignoring case', () => {
    expect(marked('Developer, developing; redeveloped', 'develop')).toEqual(['Developer', 'developing']);
  });

  it('matches short and symbol terms only as whole words', () => {
    expect(marked('Go, Google, Django, go', 'Go')).toEqual(['Go', 'go']);
    expect(marked('C, C++ and C#', 'C')).toEqual(['C']);
    expect(marked('C, C++ and C#', 'c++ C#')).toEqual(['C++', 'C#']);
    expect(marked('Node.js and nodexjs', 'node.js')).toEqual(['Node.js']);
  });

  it('finds a phrase across a line break', () => {
    expect(marked('Machine\n  learning, machine', '"machine learning"')).toEqual(['Machine\n  learning']);
  });

  it('never marks an excluded term', () => {
    expect(marked('Java and Spring', 'java -spring')).toEqual(['Java']);
  });

  it('gives the text back unchanged when joined, whatever the search holds', () => {
    const text = 'a (b) [c] \\ $1 C++ – ডেভেলপার';
    for (const q of ['(', '[c', '\\', '$1', 'a|b', 'ডেভেলপার', 'x*'])
      expect(splitMatches(text, q).map((p) => p.text).join('')).toBe(text);
    expect(marked(text, 'ডেভেলপার')).toEqual(['ডেভেলপার']);
  });
});

it('candidateHref carries the search only when there is one', () => {
  expect(candidateHref(5)).toBe('/candidates/5');
  expect(candidateHref(5, 'C# "tech lead"')).toBe('/candidates/5?q=C%23%20%22tech%20lead%22');
});
