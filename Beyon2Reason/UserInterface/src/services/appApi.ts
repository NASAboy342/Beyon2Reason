import { requestJson } from './httpClient'

export interface AppVersion {
  name: string
  version: string
}

export type AppUpdateStatus = 'upToDate' | 'updateAvailable' | 'noRelease' | 'unreachable' | 'failed'

/** Models/AppUpdateCheck: a failed lookup is still an answer (status + message). */
export interface AppUpdateCheck {
  currentVersion: string
  latestVersion?: string
  status: AppUpdateStatus
  releaseUrl?: string
  downloadUrl?: string
  publishedAtUtc?: string
  message: string
}

/** Mirrors Api/ApplicationEndpoints.cs. */
export const appApi = {
  version: () => requestJson<AppVersion>('/api/app/version'),
  checkForUpdate: () => requestJson<AppUpdateCheck>('/api/app/update'),
  /** Opens a page of the app's own GitHub repository in the system browser (the backend refuses any other address). */
  openRelease: (url: string) => requestJson<{ opened: string }>('/api/app/open-release', { method: 'POST', body: JSON.stringify({ url }) }),
}
