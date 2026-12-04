export const COUNT_PRESETS = [1_000, 10_000, 50_000, 100_000, 250_000, 500_000, 1_000_000] as const

/** 1000 → "1k", 1 000 000 → "1M", 250 000 → "250k". */
export function formatCount(n: number): string {
  if (n >= 1_000_000 && n % 1_000_000 === 0) return `${n / 1_000_000}M`
  if (n >= 1000 && n % 1000 === 0) return `${n / 1000}k`
  return String(n)
}

/** Units per side for the stress-test armies of the game. */
export const ARMY_PRESETS = [1_000, 5_000, 20_000, 50_000]
