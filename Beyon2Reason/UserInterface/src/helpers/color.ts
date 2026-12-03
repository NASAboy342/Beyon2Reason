/** Reads a CSS colour (as returned by getComputedStyle for our tokens: #rgb, #rrggbb or rgb()/rgba()) into 0..1 floats. */
export function parseCssColor(value: string, fallback: [number, number, number] = [0.5, 0.5, 0.5]): [number, number, number] {
  const v = value.trim().toLowerCase()
  if (v.startsWith('#')) {
    const hex = v.length === 4 ? v.slice(1).replace(/./g, (c) => c + c) : v.slice(1, 7)
    if (/^[0-9a-f]{6}$/.test(hex)) {
      return [parseInt(hex.slice(0, 2), 16) / 255, parseInt(hex.slice(2, 4), 16) / 255, parseInt(hex.slice(4, 6), 16) / 255]
    }
    return fallback
  }
  const m = /^rgba?\(\s*([\d.]+)[\s,]+([\d.]+)[\s,]+([\d.]+)/.exec(v)
  if (m) return [Number(m[1]) / 255, Number(m[2]) / 255, Number(m[3]) / 255]
  return fallback
}
