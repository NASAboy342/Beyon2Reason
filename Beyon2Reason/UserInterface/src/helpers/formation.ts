/**
 * Turns what the person drew into one place for every unit. Pure maths (no DOM), so it is unit-tested; the server pairs the units with the
 * places (see SimulationWorld.IssueFormationOrder), so only the shape is decided here.
 *
 *  - a short stroke (or a click) → a compact block around it,
 *  - an open stroke (a line or a curve) → the units spread evenly along it, in more rows behind it when they do not fit in one,
 *  - a closed stroke (the end comes back to the start) → the units fill the inside, evenly.
 */
export interface Point {
  x: number
  y: number
}

/** Room for one unit, in world units (a little more than the separation radius of the world, so settled units do not push each other). */
export const FORMATION_SPACING = 26
/** A stroke shorter than this many world units is a click. */
const MINIMUM_STROKE_LENGTH = 12

const distance = (first: Point, second: Point): number => Math.hypot(first.x - second.x, first.y - second.y)

export function strokeLength(stroke: Point[]): number {
  let length = 0
  for (let index = 1; index < stroke.length; index++) length += distance(stroke[index - 1]!, stroke[index]!)
  return length
}

/** A loop: long enough to enclose something and ending close to where it started. */
export function isClosedStroke(stroke: Point[], spacing: number = FORMATION_SPACING): boolean {
  if (stroke.length < 4) return false
  const length = strokeLength(stroke)
  return length > spacing * 6 && distance(stroke[0]!, stroke[stroke.length - 1]!) <= Math.max(spacing * 2, length * 0.2)
}

/** `count` places in a compact, centred grid. */
export function blockAround(center: Point, count: number, spacing: number = FORMATION_SPACING): Point[] {
  const columns = Math.max(1, Math.ceil(Math.sqrt(count)))
  const rows = Math.ceil(count / columns)
  const places: Point[] = []
  for (let index = 0; index < count; index++) {
    const column = index % columns
    const row = Math.floor(index / columns)
    const columnsInThisRow = row === rows - 1 ? count - row * columns : columns
    places.push({
      x: center.x + (column - (columnsInThisRow - 1) / 2) * spacing,
      y: center.y + (row - (rows - 1) / 2) * spacing,
    })
  }
  return places
}

/** `count` points evenly spaced along the polyline, both ends included (a single point sits in the middle). */
export function pointsAlongPath(path: Point[], count: number): { point: Point; tangent: Point }[] {
  const total = strokeLength(path)
  const result: { point: Point; tangent: Point }[] = []
  let segmentIndex = 1
  let walked = 0
  for (let index = 0; index < count; index++) {
    const wanted = count === 1 ? total / 2 : (total * index) / (count - 1)
    while (segmentIndex < path.length - 1 && walked + distance(path[segmentIndex - 1]!, path[segmentIndex]!) < wanted) {
      walked += distance(path[segmentIndex - 1]!, path[segmentIndex]!)
      segmentIndex++
    }
    const from = path[segmentIndex - 1]!
    const to = path[segmentIndex]!
    const segment = distance(from, to)
    const fraction = segment > 0 ? Math.min(1, Math.max(0, (wanted - walked) / segment)) : 0
    const tangent = segment > 0 ? { x: (to.x - from.x) / segment, y: (to.y - from.y) / segment } : { x: 1, y: 0 }
    result.push({ point: { x: from.x + (to.x - from.x) * fraction, y: from.y + (to.y - from.y) * fraction }, tangent })
  }
  return result
}

/** A line or curve: one row when the units fit along it with room for each, otherwise several rows, the extra ones on the side of `from`. */
export function spreadAlongStroke(stroke: Point[], count: number, from: Point, spacing: number = FORMATION_SPACING): Point[] {
  const length = strokeLength(stroke)
  const perRow = Math.max(1, Math.min(count, Math.floor(length / spacing) + 1))
  const rows = Math.ceil(count / perRow)

  // which side of the stroke the units come from: the extra rows go there
  const middle = pointsAlongPath(stroke, 1)[0]!
  const normal = { x: -middle.tangent.y, y: middle.tangent.x }
  const side = (from.x - middle.point.x) * normal.x + (from.y - middle.point.y) * normal.y >= 0 ? 1 : -1

  const places: Point[] = []
  for (let row = 0; row < rows; row++) {
    const inThisRow = Math.floor(count / rows) + (row < count % rows ? 1 : 0)
    for (const { point, tangent } of pointsAlongPath(stroke, inThisRow)) {
      places.push({ x: point.x + -tangent.y * side * row * spacing, y: point.y + tangent.x * side * row * spacing })
    }
  }
  return places
}

function isInside(polygon: Point[], point: Point): boolean {
  let inside = false
  for (let index = 0, previous = polygon.length - 1; index < polygon.length; previous = index++) {
    const a = polygon[index]!
    const b = polygon[previous]!
    if (a.y > point.y !== b.y > point.y && point.x < ((b.x - a.x) * (point.y - a.y)) / (b.y - a.y) + a.x) inside = !inside
  }
  return inside
}

function polygonArea(polygon: Point[]): number {
  let sum = 0
  for (let index = 0, previous = polygon.length - 1; index < polygon.length; previous = index++) {
    sum += polygon[previous]!.x * polygon[index]!.y - polygon[index]!.x * polygon[previous]!.y
  }
  return Math.abs(sum) / 2
}

function hexagonalLattice(polygon: Point[], spacing: number): Point[] {
  const xs = polygon.map((point) => point.x)
  const ys = polygon.map((point) => point.y)
  const rowHeight = spacing * 0.866
  const places: Point[] = []
  let row = 0
  for (let y = Math.min(...ys) + rowHeight / 2; y <= Math.max(...ys); y += rowHeight, row++) {
    for (let x = Math.min(...xs) + spacing / 2 + (row % 2 ? spacing / 2 : 0); x <= Math.max(...xs); x += spacing) {
      if (isInside(polygon, { x, y })) places.push({ x, y })
    }
  }
  return places
}

/** Fills a closed outline evenly with `count` places (the lattice is made as coarse as still gives enough places; the surplus is thinned out evenly). */
export function fillOutline(outline: Point[], count: number, spacing: number = FORMATION_SPACING): Point[] {
  const area = polygonArea(outline)
  if (area < spacing * spacing) return blockAround(centerOf(outline), count, spacing)

  let step = Math.max(spacing, Math.sqrt(area / (count * 0.866)))
  let places = hexagonalLattice(outline, step)
  while (places.length < count && step > spacing) {
    step = Math.max(spacing, step * 0.92)
    places = hexagonalLattice(outline, step)
  }
  if (places.length < count) return blockAround(centerOf(outline), count, spacing) // the outline is too small for that many units: a block instead

  return Array.from({ length: count }, (_, index) => places[Math.floor((index * places.length) / count)]!)
}

export function centerOf(points: Point[]): Point {
  return {
    x: points.reduce((sum, point) => sum + point.x, 0) / points.length,
    y: points.reduce((sum, point) => sum + point.y, 0) / points.length,
  }
}

/** Thins a drawn stroke: drops points closer than `minimumGap` to the last kept one (a dragged pointer reports many). */
export function simplifyStroke(stroke: Point[], minimumGap: number): Point[] {
  const kept: Point[] = []
  for (const point of stroke) {
    if (kept.length === 0 || distance(kept[kept.length - 1]!, point) >= minimumGap) kept.push(point)
  }
  if (stroke.length > 1 && kept[kept.length - 1] !== stroke[stroke.length - 1]) kept.push(stroke[stroke.length - 1]!)
  return kept
}

/**
 * The places for `count` units for a stroke the person drew. `from` is where the units are now (the extra rows of a line go on that side).
 * The places are kept inside the map.
 */
export function formationFromStroke(stroke: Point[], count: number, from: Point, bounds: { width: number; height: number }, spacing: number = FORMATION_SPACING): Point[] {
  if (count <= 0 || stroke.length === 0) return []

  let places: Point[]
  if (stroke.length < 2 || strokeLength(stroke) < MINIMUM_STROKE_LENGTH) places = blockAround(stroke[stroke.length - 1]!, count, spacing)
  else if (isClosedStroke(stroke, spacing)) places = fillOutline(stroke, count, spacing)
  else places = spreadAlongStroke(stroke, count, from, spacing)

  return places.map((place) => ({
    x: Math.min(bounds.width - 1, Math.max(0, place.x)),
    y: Math.min(bounds.height - 1, Math.max(0, place.y)),
  }))
}

/** A straight line of units across the way they come from (the menu's "line formation here"). */
export function lineStroke(center: Point, from: Point, count: number, spacing: number = FORMATION_SPACING): Point[] {
  const towards = { x: center.x - from.x, y: center.y - from.y }
  const length = Math.hypot(towards.x, towards.y) || 1
  const across = { x: -towards.y / length, y: towards.x / length }
  const half = (Math.min(count, 30) * spacing) / 2
  return [
    { x: center.x - across.x * half, y: center.y - across.y * half },
    { x: center.x + across.x * half, y: center.y + across.y * half },
  ]
}

/** A closed ring around `center` that has room for `count` units (the menu's "circle formation here"). */
export function circleStroke(center: Point, count: number, spacing: number = FORMATION_SPACING): Point[] {
  const radius = Math.max(spacing, Math.sqrt((count * spacing * spacing * 0.866) / Math.PI) * 1.15)
  const points: Point[] = []
  for (let step = 0; step <= 24; step++) {
    const angle = (step / 24) * Math.PI * 2
    points.push({ x: center.x + Math.cos(angle) * radius, y: center.y + Math.sin(angle) * radius })
  }
  return points
}
