/** The "production" text frame of the server (Models/FactoryProductionReport.cs): what the factories of your team are making. */
export interface QueuedRun {
  unitTypeIdentifier: string
  count: number
}

export interface FactoryReport {
  /** The factory's index in the snapshot. */
  unitIndex: number
  team: number
  /** The unit being built now. */
  currentUnitTypeIdentifier: string | null
  /** 0 to 1 */
  progress: number
  /** Seconds until the current unit is out at the speed it is built now; null when it is not moving at all. */
  secondsLeft: number | null
  /** The team cannot pay for the work this moment: the factory is slowed down. */
  isWaitingForResources: boolean
  /** The whole queue in order, the current unit included. */
  queue: QueuedRun[]
}

export interface ProductionFrame {
  tick: number
  factories: FactoryReport[]
}

/** A frame that is not shaped like a production report is ignored (null). */
export function parseProductionFrame(value: unknown): ProductionFrame | null {
  if (typeof value !== 'object' || value === null) return null
  const frame = value as { type?: unknown; tick?: unknown; factories?: unknown }
  if (frame.type !== 'production' || typeof frame.tick !== 'number' || !Array.isArray(frame.factories)) return null

  const factories: FactoryReport[] = []
  for (const entry of frame.factories as Record<string, unknown>[]) {
    if (typeof entry !== 'object' || entry === null) return null
    if (typeof entry.unitIndex !== 'number' || typeof entry.progress !== 'number' || !Array.isArray(entry.queue)) return null
    factories.push({
      unitIndex: entry.unitIndex,
      team: typeof entry.team === 'number' ? entry.team : 0,
      currentUnitTypeIdentifier: typeof entry.currentUnitTypeIdentifier === 'string' ? entry.currentUnitTypeIdentifier : null,
      progress: Math.min(1, Math.max(0, entry.progress)),
      secondsLeft: typeof entry.secondsLeft === 'number' ? entry.secondsLeft : null,
      isWaitingForResources: entry.isWaitingForResources === true,
      queue: (entry.queue as { unitTypeIdentifier?: unknown; count?: unknown }[])
        .filter((run) => typeof run.unitTypeIdentifier === 'string' && typeof run.count === 'number')
        .map((run) => ({ unitTypeIdentifier: run.unitTypeIdentifier as string, count: run.count as number })),
    })
  }
  return { tick: frame.tick, factories }
}

export const reportOfFactory = (frame: ProductionFrame | null, unitIndex: number): FactoryReport | null =>
  frame?.factories.find((factory) => factory.unitIndex === unitIndex) ?? null

/** Every unit still to come, the current one included. */
export const queuedUnitCount = (report: FactoryReport): number => report.queue.reduce((sum, run) => sum + run.count, 0)

/** 9.2 → "10 s", 75 → "1:15", null → "–". Rounded up: it says 1 s until it is really out. */
export function formatEta(seconds: number | null): string {
  if (seconds === null || !Number.isFinite(seconds)) return '–'
  const whole = Math.max(1, Math.ceil(seconds))
  if (whole < 60) return `${whole} s`
  return `${Math.floor(whole / 60)}:${String(whole % 60).padStart(2, '0')}`
}

/** The text next to the progress bar: "42 %", rounded down so 99.6 % does not claim to be done. */
export const formatProgress = (progress: number): string => `${Math.floor(Math.min(1, Math.max(0, progress)) * 100)} %`
