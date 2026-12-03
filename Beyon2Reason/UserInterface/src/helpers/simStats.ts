/**
 * Rolling statistics over one-second windows, without allocating: counters are summed and, once a window is over, turned into
 * rates (frames/s, snapshots/s, bytes/s, mean server tick). Values stay put between windows, so a readout updated at 4 Hz is steady.
 */
export class StatsTracker {
  fps = 0
  snapshotsPerSec = 0
  bytesPerSec = 0
  /** Mean of the server's reported tick durations in the last window, ms. */
  serverTickMs = 0

  private windowStart = -1
  private frames = 0
  private snapshots = 0
  private bytes = 0
  private tickMicros = 0

  recordFrame(nowMs: number): void {
    this.frames++
    this.roll(nowMs)
  }

  recordSnapshot(nowMs: number, byteLength: number, lastTickMicros: number): void {
    this.snapshots++
    this.bytes += byteLength
    this.tickMicros += lastTickMicros
    this.roll(nowMs)
  }

  /** Call from a timer so rates fall to zero when nothing arrives any more. */
  refresh(nowMs: number): void {
    this.roll(nowMs)
  }

  private roll(nowMs: number): void {
    if (this.windowStart < 0) {
      this.windowStart = nowMs
      return
    }
    const elapsed = nowMs - this.windowStart
    if (elapsed < 1000) return
    const seconds = elapsed / 1000
    this.fps = this.frames / seconds
    this.snapshotsPerSec = this.snapshots / seconds
    this.bytesPerSec = this.bytes / seconds
    if (this.snapshots > 0) this.serverTickMs = this.tickMicros / this.snapshots / 1000
    this.frames = this.snapshots = this.bytes = this.tickMicros = 0
    this.windowStart = nowMs
  }
}

/** Share of the tick budget the server spent, in percent (100 = exactly the time between two ticks). */
export function budgetPercent(serverTickMs: number, tickRateHz: number): number {
  if (tickRateHz <= 0) return 0
  return (serverTickMs / (1000 / tickRateHz)) * 100
}

export const megabytesPerSec = (bytesPerSec: number): number => bytesPerSec / (1024 * 1024)
