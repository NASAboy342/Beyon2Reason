import { backoffMs, buildSimUrl } from '@/helpers/simUrl'
import { parseEconomyFrame, type EconomyFrame } from '@/helpers/economy'
import { parseOrderRejected, type OrderRejected } from '@/helpers/rejections'
import { parseFogFrame, type FogFrame } from '@/helpers/fog'
import { parseProductionFrame, type ProductionFrame } from '@/helpers/production'

export type SocketStatus = 'connecting' | 'live' | 'reconnecting' | 'closed'

/** What the client may send (see Api/SimulationEndpoints.cs). */
export type SimCommand =
  | { type: 'setCount'; count: number }
  | { type: 'pause' }
  | { type: 'resume' }
  | { type: 'reset' }
  | { type: 'startGame'; opponentAi?: boolean; fogOfWar?: boolean }
  | { type: 'stopGame' }
  | { type: 'move'; unitIndices?: number[]; destinationX: number; destinationY: number }
  | { type: 'moveFormation'; unitIndices: number[]; formationPoints: number[] }
  | { type: 'build'; unitIndices?: number[]; unitTypeIdentifier: string; destinationX: number; destinationY: number }
  | { type: 'assist'; unitIndices?: number[]; targetUnitIndex: number }
  | { type: 'produce'; factoryIndex: number; unitTypeIdentifier: string; count: number }
  | { type: 'spawnArmies'; count: number }

export interface SimSocketHandlers {
  onBinary: (buffer: ArrayBuffer) => void
  /** A `{"type":"error"}` text frame from the server. The socket stays open. */
  onServerError: (message: string) => void
  onStatus: (status: SocketStatus) => void
  /** A game's economy report (about 4 per second). */
  onEconomy?: (frame: EconomyFrame) => void
  /** The world dropped an order (nobody could build that, not on a metal spot, ...). */
  onOrderRejected?: (rejection: OrderRejected) => void
  /** What the viewer's team knows of the map (once a second, in a game with fog of war). */
  onFog?: (frame: FogFrame | null) => void
  /** What your factories are making (about 4 per second in a game). */
  onProduction?: (frame: ProductionFrame) => void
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
          else if (frame.type === 'economy') {
            const economy = parseEconomyFrame(frame)
            if (economy) this.handlers.onEconomy?.(economy)
          } else if (frame.type === 'fog') {
            // {"type":"fog","enabled":false}: the game runs without fog, so any fog still on screen goes away
            const fog = parseFogFrame(frame)
            if (fog) this.handlers.onFog?.(fog)
            else if ((frame as { enabled?: unknown }).enabled === false) this.handlers.onFog?.(null)
          } else if (frame.type === 'production') {
            const production = parseProductionFrame(frame)
            if (production) this.handlers.onProduction?.(production)
          } else if (frame.type === 'orderRejected') {
            const rejection = parseOrderRejected(frame)
            if (rejection) this.handlers.onOrderRejected?.(rejection)
          }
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
