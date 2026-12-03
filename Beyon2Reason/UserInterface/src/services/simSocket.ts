import { backoffMs, buildSimUrl } from '@/helpers/simUrl'

export type SocketStatus = 'connecting' | 'live' | 'reconnecting' | 'closed'

/** What the client may send (see Api/SimEndpoints.cs). */
export type SimCommand = { type: 'setCount'; count: number } | { type: 'pause' } | { type: 'resume' } | { type: 'reset' }

export interface SimSocketHandlers {
  onBinary: (buffer: ArrayBuffer) => void
  /** A `{"type":"error"}` text frame from the server. The socket stays open. */
  onServerError: (message: string) => void
  onStatus: (status: SocketStatus) => void
}

/**
 * The /sim WebSocket with automatic reconnect (250 ms, doubling, max 5 s; the counter resets once a connection has worked).
 * The only place that opens a WebSocket. `create` is injectable for tests.
 */
export class SimSocket {
  private socket: WebSocket | null = null
  private timer: ReturnType<typeof setTimeout> | null = null
  private attempt = 0
  private stopped = true

  constructor(
    private readonly handlers: SimSocketHandlers,
    private readonly url: string = buildSimUrl(window.location),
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

  /** False when the socket is not open (the command is dropped, not queued: a stale "pause" must not fire after a reconnect). */
  send(command: SimCommand): boolean {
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
    socket.onmessage = (e: MessageEvent) => {
      if (e.data instanceof ArrayBuffer) {
        this.handlers.onBinary(e.data)
        return
      }
      if (typeof e.data === 'string') {
        try {
          const frame = JSON.parse(e.data) as { type?: string; message?: string }
          if (frame.type === 'error') this.handlers.onServerError(frame.message ?? 'Unknown server error.')
        } catch {
          /* not JSON: ignore */
        }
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
