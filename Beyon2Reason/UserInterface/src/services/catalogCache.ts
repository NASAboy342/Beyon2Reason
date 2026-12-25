import { creatureApi, type DesignCatalog } from './creatureApi'

let pending: Promise<DesignCatalog> | null = null

/** The dot catalog (rules of the dots), fetched once per run of the app and shared by everything that needs it. A failed fetch is tried again next time. */
export function loadCatalog(): Promise<DesignCatalog> {
  pending ??= creatureApi.catalog().catch((caught) => {
    pending = null
    throw caught
  })
  return pending
}
