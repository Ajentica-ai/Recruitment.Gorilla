/** How far a rubric's weights may be from 100. The server uses the same (EvaluationRubricService). */
export const WEIGHT_TOLERANCE = 0.5;

const round1 = (n: number) => Math.round(n * 10) / 10;

export const totalWeight = (weights: number[]): number => Math.round(weights.reduce((a, b) => a + b, 0) * 100) / 100;

export const weightsAreBalanced = (weights: number[]): boolean =>
  // The epsilon keeps 99.5 on the right side: 33.2 + 33.2 + 33.1 is 99.50000000000001 or 99.49999999999999.
  Math.abs(totalWeight(weights) - 100) <= WEIGHT_TOLERANCE + 1e-9;

/**
 * Scales weights to total exactly 100 with one decimal, keeping their proportions. What rounding leaves over goes to the
 * largest, where it is noticed least. Weights that are all zero become an even split.
 */
export function balanceTo100(weights: number[]): number[] {
  if (weights.length === 0) return [];
  const sum = weights.reduce((a, b) => a + b, 0);
  const scaled = weights.map((w) => round1(sum > 0 ? (w / sum) * 100 : 100 / weights.length));
  const largest = scaled.indexOf(Math.max(...scaled));
  scaled[largest] = round1(scaled[largest] + 100 - scaled.reduce((a, b) => a + b, 0));
  return scaled;
}
