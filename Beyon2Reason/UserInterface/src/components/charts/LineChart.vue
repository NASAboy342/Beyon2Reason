<script setup lang="ts">
/**
 * Reusable multi-series line chart (SVG). Presentational only: data in, nothing out.
 * - Fills its container (ResizeObserver); no scrolling.
 * - Several series, optional dashed series, horizontal reference lines (e.g. "predict zero"), vertical markers (e.g. "best epoch").
 * - Hover: a crosshair and a tooltip with every series' nearest value.
 * - Colours are CSS variables (e.g. `var(--accent)`), so it follows the theme.
 * Documented in "UI templates/components/line-chart/".
 */
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import { formatNumber, linearScale, nearestIndex, niceTicks } from '@/helpers/chart'

export interface ChartPoint {
  x: number
  y: number
}
export interface ChartSeries {
  id: string
  name: string
  color: string
  points: ChartPoint[]
  dashed?: boolean
  width?: number
}
export interface ChartReferenceLine {
  id: string
  y: number
  label: string
  color?: string
}
export interface ChartMarker {
  x: number
  label: string
}

const props = withDefaults(
  defineProps<{
    series: ChartSeries[]
    referenceLines?: ChartReferenceLine[]
    markers?: ChartMarker[]
    xFormat?: (x: number) => string
    yFormat?: (y: number) => string
    emptyText?: string
    /** Draw a small dot on every point when there are at most this many points in a series. */
    dotsUpTo?: number
  }>(),
  { referenceLines: () => [], markers: () => [], xFormat: formatNumber, yFormat: formatNumber, emptyText: 'Nothing to show yet.', dotsUpTo: 60 }
)

const PAD = { left: 60, right: 16, top: 30, bottom: 26 }

const root = ref<HTMLElement>()
const width = ref(600)
const height = ref(260)
let observer: ResizeObserver | undefined
function measure() {
  if (!root.value) return
  width.value = Math.max(root.value.clientWidth, 120)
  height.value = Math.max(root.value.clientHeight, 120)
}
onMounted(() => {
  measure()
  if (root.value) {
    observer = new ResizeObserver(measure)
    observer.observe(root.value)
  }
})
onBeforeUnmount(() => observer?.disconnect())

const plotW = computed(() => width.value - PAD.left - PAD.right)
const plotH = computed(() => height.value - PAD.top - PAD.bottom)
const hasData = computed(() => props.series.some((s) => s.points.length > 0))

const extent = computed(() => {
  let x0 = Infinity, x1 = -Infinity, y0 = Infinity, y1 = -Infinity
  for (const s of props.series)
    for (const p of s.points) {
      if (p.x < x0) x0 = p.x
      if (p.x > x1) x1 = p.x
      if (p.y < y0) y0 = p.y
      if (p.y > y1) y1 = p.y
    }
  for (const r of props.referenceLines) {
    y0 = Math.min(y0, r.y)
    y1 = Math.max(y1, r.y)
  }
  if (!Number.isFinite(x0)) return { x0: 0, x1: 1, y0: 0, y1: 1 }
  if (y0 === y1) { y0 -= 0.5; y1 += 0.5 }
  const pad = (y1 - y0) * 0.08
  if (x0 === x1) x1 = x0 + 1
  return { x0, x1, y0: y0 - pad, y1: y1 + pad }
})

const xOf = computed(() => linearScale(extent.value.x0, extent.value.x1, PAD.left, PAD.left + plotW.value))
const yOf = computed(() => linearScale(extent.value.y0, extent.value.y1, PAD.top + plotH.value, PAD.top))
const xTicks = computed(() => niceTicks(extent.value.x0, extent.value.x1, Math.max(2, Math.floor(plotW.value / 90))))
const yTicks = computed(() => niceTicks(extent.value.y0, extent.value.y1, 5))

const paths = computed(() =>
  props.series.map((s) => ({
    series: s,
    d: s.points.map((p, i) => `${i === 0 ? 'M' : 'L'}${xOf.value(p.x).toFixed(1)} ${yOf.value(p.y).toFixed(1)}`).join(' '),
    dots: s.points.length <= props.dotsUpTo ? s.points.map((p) => ({ x: xOf.value(p.x), y: yOf.value(p.y) })) : []
  }))
)

// ── hover ──
const hoverX = ref<number | null>(null) // data x of the nearest point of the first series that has data
const hoverPx = ref(0)
function onMove(e: MouseEvent) {
  const rect = (e.currentTarget as SVGElement).getBoundingClientRect()
  const px = e.clientX - rect.left
  if (px < PAD.left || px > PAD.left + plotW.value) {
    hoverX.value = null
    return
  }
  const dataX = extent.value.x0 + ((px - PAD.left) / plotW.value) * (extent.value.x1 - extent.value.x0)
  const lead = props.series.find((s) => s.points.length > 0)
  if (!lead) return
  const idx = nearestIndex(lead.points.map((p) => p.x), dataX)
  hoverX.value = idx >= 0 ? lead.points[idx]!.x : null
  hoverPx.value = px
}
const hoverRows = computed(() => {
  if (hoverX.value === null) return []
  return props.series
    .filter((s) => s.points.length > 0)
    .map((s) => {
      const idx = nearestIndex(s.points.map((p) => p.x), hoverX.value as number)
      return { id: s.id, name: s.name, color: s.color, value: s.points[idx]!.y }
    })
})
const tooltipLeft = computed(() => (hoverPx.value > width.value / 2 ? hoverPx.value - 176 : hoverPx.value + 14))
</script>

<template>
  <div ref="root" class="relative h-full min-h-[120px] w-full select-none" data-testid="line-chart">
    <svg :width="width" :height="height" class="block" role="img" aria-label="Line chart" @mousemove="onMove" @mouseleave="hoverX = null">
      <!-- grid + y labels -->
      <g v-for="t in yTicks" :key="'y' + t">
        <line :x1="PAD.left" :x2="PAD.left + plotW" :y1="yOf(t)" :y2="yOf(t)" stroke="var(--border-subtle)" />
        <text :x="PAD.left - 8" :y="yOf(t) + 4" font-size="10" text-anchor="end" fill="var(--muted)">{{ yFormat(t) }}</text>
      </g>
      <!-- x labels -->
      <text v-for="t in xTicks" :key="'x' + t" :x="xOf(t)" :y="height - 8" font-size="10" text-anchor="middle" fill="var(--muted-strong)">{{ xFormat(t) }}</text>

      <!-- vertical markers -->
      <g v-for="m in markers" :key="'m' + m.x" data-testid="line-chart-marker">
        <line :x1="xOf(m.x)" :x2="xOf(m.x)" :y1="PAD.top" :y2="PAD.top + plotH" stroke="var(--success)" stroke-dasharray="3 3" opacity="0.8" />
        <text :x="xOf(m.x)" :y="PAD.top - 6" font-size="10" text-anchor="middle" fill="var(--success)">{{ m.label }}</text>
      </g>

      <!-- reference lines -->
      <g v-for="r in referenceLines" :key="r.id" :data-testid="`line-chart-ref-${r.id}`">
        <line :x1="PAD.left" :x2="PAD.left + plotW" :y1="yOf(r.y)" :y2="yOf(r.y)" :stroke="r.color ?? 'var(--muted-strong)'" stroke-dasharray="5 4" />
        <text :x="PAD.left + plotW - 4" :y="yOf(r.y) - 4" font-size="10" text-anchor="end" :fill="r.color ?? 'var(--muted-strong)'">{{ r.label }}</text>
      </g>

      <!-- series -->
      <g v-for="p in paths" :key="p.series.id">
        <path
          :d="p.d"
          fill="none"
          :stroke="p.series.color"
          :stroke-width="p.series.width ?? 2"
          :stroke-dasharray="p.series.dashed ? '5 4' : undefined"
          stroke-linejoin="round"
          stroke-linecap="round"
          :data-testid="`line-chart-series-${p.series.id}`"
          :data-points="p.series.points.length"
        />
        <circle v-for="(d, i) in p.dots" :key="i" :cx="d.x" :cy="d.y" r="2.5" :fill="p.series.color" />
      </g>

      <line v-if="hoverX !== null" :x1="xOf(hoverX)" :x2="xOf(hoverX)" :y1="PAD.top" :y2="PAD.top + plotH" stroke="var(--muted-strong)" stroke-dasharray="2 3" pointer-events="none" />
    </svg>

    <!-- legend (not interactive) -->
    <div v-if="hasData" class="pointer-events-none absolute left-14 top-0 flex flex-wrap gap-x-4 text-[11px] text-text-secondary" data-testid="line-chart-legend">
      <span v-for="s in series" :key="s.id" class="flex items-center gap-1.5">
        <svg width="16" height="8" aria-hidden="true"><line x1="0" x2="16" y1="4" y2="4" :stroke="s.color" stroke-width="2" :stroke-dasharray="s.dashed ? '4 3' : undefined" /></svg>
        {{ s.name }}
      </span>
    </div>

    <div v-if="hoverRows.length" class="pointer-events-none absolute top-8 w-44 rounded-lg border border-border bg-surface-raised p-2 text-xs shadow-card" :style="{ left: tooltipLeft + 'px' }" data-testid="line-chart-tooltip">
      <div class="mb-1 font-semibold text-text">{{ xFormat(hoverX as number) }}</div>
      <div v-for="r in hoverRows" :key="r.id" class="flex items-center justify-between gap-2 text-text-secondary">
        <span class="flex items-center gap-1.5"><span class="inline-block h-2 w-2 rounded-full" :style="{ background: r.color }" />{{ r.name }}</span>
        <span class="tabular-nums text-text">{{ yFormat(r.value) }}</span>
      </div>
    </div>

    <div v-if="!hasData" class="absolute inset-0 flex flex-col items-center justify-center gap-2 text-sm text-muted" data-testid="line-chart-empty">
      <AppIcon name="chart-line" :size="28" class="text-muted-strong" />
      {{ emptyText }}
    </div>
  </div>
</template>
