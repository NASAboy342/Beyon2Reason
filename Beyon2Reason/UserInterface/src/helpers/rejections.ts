/** An "orderRejected" text frame: which command, and why the world dropped it (camelCase reason from OrderRejection). */
export interface OrderRejected {
  command: string
  reason: string
}

const TEXT: Record<string, string> = {
  notOnFreeMetalSpot: 'A metal extractor must go on a free metal spot.',
  noBuilderCanDoIt: 'None of the selected units can do that.',
  noUnitCanMove: 'None of the selected units can move.',
  unitDoesNotExist: 'That unit no longer exists.',
  targetIsNotUnderConstruction: 'That building is already finished.',
  notAFactory: 'The selected unit is not a factory.',
  factoryCannotBuildThat: 'This factory cannot build that.',
  invalidCount: 'The number of units must be at least 1.',
  queueIsFull: 'The production queue is full.',
  unknownUnitType: 'Unknown unit type.',
  outsideWorld: 'That is outside the map.',
}

export function parseOrderRejected(value: unknown): OrderRejected | null {
  if (typeof value !== 'object' || value === null) return null
  const frame = value as { type?: unknown; command?: unknown; reason?: unknown }
  if (frame.type !== 'orderRejected' || typeof frame.command !== 'string' || typeof frame.reason !== 'string') return null
  return { command: frame.command, reason: frame.reason }
}

export const rejectionText = (rejection: OrderRejected): string => TEXT[rejection.reason] ?? `The order was not accepted (${rejection.reason}).`
