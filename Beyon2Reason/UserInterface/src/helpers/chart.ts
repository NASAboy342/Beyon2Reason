/** Pure helpers of <LineChart>: tick marks, scales, nearest-point lookup. */

/** "Nice" tick values covering [min, max]: round numbers (1, 2, 5 × 10ⁿ) about `count` of them. */
export function niceTicks(min: number, max: number, count = 5): number[] {
  if (!Number.isFinite(min) || !Number.isFinite(max)) return []
  if (min === max) {
    const pad = Math.abs(min) > 0 ? Math.abs(min) * 0.1 : 1
    min -= pad
    max += pad
  }
  const rough = (max - min) / Math.max(count - 1, 1)
  const magnitude = 10 ** Math.floor(Math.log10(rough))
  const residual = rough / magnitude
  // the usual "nice number" thresholds: round the step to 1, 2, 5 or 10 × a power of ten
  const step = (residual < 1.5 ? 1 : residual < 3 ? 2 : residual < 7 ? 5 : 10) * magnitude
  const first = Math.ceil(min / step - 1e-9) * step
  const ticks: number[] = []
  for (let v = first; v <= max + step * 1e-9; v += step) ticks.push(Math.abs(v) < step * 1e-9 ? 0 : Number(v.toPrecision(12)))
  return ticks
}

/** Maps a value from the domain to the range linearly. */
export const linearScale = (d0: number, d1: number, r0: number, r1: number) => (v: number) =>
  d1 === d0 ? (r0 + r1) / 2 : r0 + ((v - d0) / (d1 - d0)) * (r1 - r0)

/** Index of the entry of the ascending list `xs` closest to `x` (-1 for an empty list). */
export function nearestIndex(xs: number[], x: number): number {
  if (xs.length === 0) return -1
  let lo = 0
  let hi = xs.length - 1
  while (lo < hi) {
    const mid = (lo + hi) >> 1
    if (xs[mid]! < x) lo = mid + 1
    else hi = mid
  }
  return lo > 0 && Math.abs(xs[lo - 1]! - x) <= Math.abs(xs[lo]! - x) ? lo - 1 : lo
}

/** A short number for an axis or tooltip: enough digits to tell neighbours apart, no trailing noise. */
export function formatNumber(v: number): string {
  if (!Number.isFinite(v)) return '—'
  if (v === 0) return '0'
  const a = Math.abs(v)
  if (a >= 1000) return v.toLocaleString('en-US', { maximumFractionDigits: 0 })
  if (a >= 100) return v.toFixed(1)
  if (a >= 1) return v.toFixed(2)
  if (a >= 0.01) return v.toFixed(3)
  if (a >= 0.0001) return v.toFixed(5)
  return v.toExponential(1)
}
