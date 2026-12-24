/** Small pure helpers of the About / update check. */

/** The repository's own page ("https://github.com/owner/repo") from any address inside it, or null. */
export function repositoryPageFrom(address: string | undefined | null): string | null {
  const match = /^https:\/\/github\.com\/([^/\s]+)\/([^/\s?#]+)/i.exec(address ?? '')
  return match ? `https://github.com/${match[1]}/${match[2]}` : null
}

/** "20 December 2026" from an ISO time, in the reader's language; empty when there is none. */
export function formatPublished(isoTime: string | undefined | null, locale?: string): string {
  if (!isoTime) return ''
  const date = new Date(isoTime)
  return Number.isNaN(date.getTime()) ? '' : date.toLocaleDateString(locale, { year: 'numeric', month: 'long', day: 'numeric' })
}
