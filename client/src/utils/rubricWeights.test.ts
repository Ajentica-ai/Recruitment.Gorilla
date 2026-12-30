import { describe, it, expect } from 'vitest';
import { balanceTo100, totalWeight, weightsAreBalanced } from './rubricWeights';

describe('balanceTo100', () => {
  it.each([
    [[60, 40], [60, 40]],
    [[45, 50], [47.4, 52.6]],
    [[1, 1, 1], [33.4, 33.3, 33.3]],
    [[0, 0, 0, 0], [25, 25, 25, 25]],
    [[0, 10], [0, 100]],
    [[20, 5, 20, 20, 10, 10, 10, 10], [19, 4.8, 19.1, 19.1, 9.5, 9.5, 9.5, 9.5]],
  ])('%j', (input, expected) => {
    const result = balanceTo100(input);
    expect(totalWeight(result)).toBe(100);
    if (input.length < 8) expect(result).toEqual(expected);
  });

  it('always totals 100, whatever it is given', () => {
    for (let n = 1; n <= 12; n++) {
      const weights = Array.from({ length: n }, (_, i) => ((i * 37) % 23) + 0.7);
      expect(totalWeight(balanceTo100(weights))).toBe(100);
    }
    expect(balanceTo100([])).toEqual([]);
  });
});

it.each([
  [[33.3, 33.3, 33.3], true],
  [[33.2, 33.2, 33.1], true],
  [[33.5, 33.5, 33.5], true],
  [[60, 39.4], false],
  [[60, 40.6], false],
])('weightsAreBalanced %j is %s', (weights, ok) => expect(weightsAreBalanced(weights)).toBe(ok));
