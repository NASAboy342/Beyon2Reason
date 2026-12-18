import { backoffMs, buildEvolutionUrl } from '@/helpers/simUrl'
import { parseEvolutionStats, parseOrganismDetail, type EvolutionStats, type OrganismDetail } from '@/helpers/evolutionStats'

export type SocketStatus = 'connecting' | 'live' | 'reconnecting' | 'closed'

/** What the client may send (see Api/EvolutionEndpoints.cs). */
export type EvolutionCommand =
  | { type: 'pause' }
  | { type: 'resume' }
  | { type: 'reset' }
  | { type: 'setSpeed'; speed: number }
  | { type: 'placeSource'; positionX: number; positionY: number }
  | { type: 'removeSource'; positionX: number; positionY: number }
  | { type: 'spawn'; organism: string; positionX: number; positionY: number }
  | { type: 'smite'; positionX: number; positionY: number; radius?: number }
  | { type: 'dropFood'; positionX: number; positionY: number; count?: number }
  | { type: 'inspect'; organismId?: number }

export interface EvolutionSocketHandlers {
  onBinary: (buffer: ArrayBuffer) => void
  onServerError: (message: string) => void
  onStatus: (status: SocketStatus) => void
  onStats?: (stats: EvolutionStats) => void
  onOrganism?: (detail: OrganismDetail) => void
}

/**
 * The /evo WebSocket with automatic reconnect (250 ms, doubling, max 5 s). The only place that opens it.
 * `create` is injectable for tests.
 */
export class EvolutionSocket {
  private socket: WebSocket | null = null
  private timer: ReturnType<typeof setTimeout> | null = null
  private attempt = 0
  private stopped = true

  constructor(
    private readonly handlers: EvolutionSocketHandlers,
    private readonly url: string = buildEvolutionUrl(window.location),
    private readonly create: (url: string) => WebSocket = (u) => new WebSocket(u),
  ) {}

  start(): void {
    if (!this.stopped) return
    this.stopped = false
    this.attempt = 0
    this.handlers.onStatus('connecting')
    this.open()
  }

  stop(): void {
    this.stopped = true
    if (this.timer) clearTimeout(this.timer)
    this.timer = null
    const socket = this.socket
    this.socket = null
    if (socket) {
      socket.onopen = socket.onmessage = socket.onclose = socket.onerror = null
      socket.close()
    }
    this.handlers.onStatus('closed')
  }

  /** False when the socket is not open: the command is dropped, not queued (a stale "pause" must not fire after a reconnect). */
  send(command: EvolutionCommand): boolean {
    if (this.socket?.readyState !== WebSocket.OPEN) return false
    this.socket.send(JSON.stringify(command))
    return true
  }

  private open(): void {
    const socket = this.create(this.url)
    socket.binaryType = 'arraybuffer'
    this.socket = socket
    socket.onopen = () => {
      this.attempt = 0
      this.handlers.onStatus('live')
    }
    socket.onmessage = (event: MessageEvent) => {
      if (event.data instanceof ArrayBuffer) {
        this.handlers.onBinary(event.data)
        return
      }
      if (typeof event.data !== 'string') return
      try {
        const frame = JSON.parse(event.data) as { type?: string; message?: string }
        if (frame.type === 'error') this.handlers.onServerError(frame.message ?? 'Unknown server error.')
        else if (frame.type === 'evolution') {
          const stats = parseEvolutionStats(frame)
          if (stats) this.handlers.onStats?.(stats)
        } else if (frame.type === 'organism') {
          const detail = parseOrganismDetail(frame)
          if (detail) this.handlers.onOrganism?.(detail)
        }
      } catch {
        /* not JSON: ignore */
      }
    }
    socket.onclose = () => {
      if (this.stopped || this.socket !== socket) return
      this.socket = null
      this.handlers.onStatus('reconnecting')
      this.timer = setTimeout(() => this.open(), backoffMs(this.attempt++))
    }
    socket.onerror = () => socket.close() // onclose follows and schedules the retry
  }
}
