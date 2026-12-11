import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { EvolutionSocket } from '../evoSocket'
import type { SocketStatus } from '../simSocket'

class FakeSocket {
  static instances: FakeSocket[] = []
  static OPEN = 1
  readyState = 0
  binaryType = ''
  sent: string[] = []
  closed = false
  onopen: (() => void) | null = null
  onmessage: ((e: { data: unknown }) => void) | null = null
  onclose: (() => void) | null = null
  onerror: (() => void) | null = null
  constructor(public url: string) {
    FakeSocket.instances.push(this)
  }
  send(data: string) { this.sent.push(data) }
  close() { this.closed = true; this.readyState = 3; this.onclose?.() }
  open() { this.readyState = 1; this.onopen?.() }
}

function setup() {
  const statuses: SocketStatus[] = []
  const binary: ArrayBuffer[] = []
  const errors: string[] = []
  const stats: number[] = []
  const organisms: number[] = []
  const socket = new EvolutionSocket(
    {
      onBinary: (b) => binary.push(b),
      onServerError: (m) => errors.push(m),
      onStatus: (s) => statuses.push(s),
      onStats: (s) => stats.push(s.organisms),
      onOrganism: (d) => organisms.push(d.id),
    },
    'ws://test/evo',
    (url) => new FakeSocket(url) as unknown as WebSocket,
  )
  return { socket, statuses, binary, errors, stats, organisms }
}

describe('EvolutionSocket', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    FakeSocket.instances = []
    vi.stubGlobal('WebSocket', FakeSocket)
  })
  afterEach(() => {
    vi.useRealTimers()
    vi.unstubAllGlobals()
  })

  it('connects on the /evo url and asks for arraybuffers', () => {
    const { socket, statuses } = setup()
    socket.start()
    const ws = FakeSocket.instances[0]!
    expect(ws.url).toBe('ws://test/evo')
    expect(ws.binaryType).toBe('arraybuffer')
    ws.open()
    expect(statuses).toEqual(['connecting', 'live'])
  })

  it('sorts what arrives: binary frames, statistics, the inspected organism, errors; and ignores the rest', () => {
    const { socket, binary, errors, stats, organisms } = setup()
    socket.start()
    const ws = FakeSocket.instances[0]!
    ws.open()
    ws.onmessage!({ data: new ArrayBuffer(8) })
    ws.onmessage!({ data: JSON.stringify({ type: 'evolution', organisms: 42 }) })
    ws.onmessage!({ data: JSON.stringify({ type: 'organism', id: 7, found: true }) })
    ws.onmessage!({ data: JSON.stringify({ type: 'error', message: 'too many sources' }) })
    ws.onmessage!({ data: 'not json' })
    ws.onmessage!({ data: JSON.stringify({ type: 'economy' }) })
    expect(binary).toHaveLength(1)
    expect(stats).toEqual([42])
    expect(organisms).toEqual([7])
    expect(errors).toEqual(['too many sources'])
  })

  it('sends commands as JSON only while open', () => {
    const { socket } = setup()
    expect(socket.send({ type: 'pause' })).toBe(false)
    socket.start()
    const ws = FakeSocket.instances[0]!
    expect(socket.send({ type: 'pause' })).toBe(false) // still connecting
    ws.open()
    expect(socket.send({ type: 'spawn', organism: 'plant', positionX: 1, positionY: 2 })).toBe(true)
    expect(JSON.parse(ws.sent[0]!)).toEqual({ type: 'spawn', organism: 'plant', positionX: 1, positionY: 2 })
  })

  it('reconnects with a growing delay and stops for good when stopped', () => {
    const { socket, statuses } = setup()
    socket.start()
    FakeSocket.instances[0]!.onclose!()
    expect(statuses[statuses.length - 1]).toBe('reconnecting')
    vi.advanceTimersByTime(250)
    expect(FakeSocket.instances).toHaveLength(2)
    FakeSocket.instances[1]!.onclose!()
    vi.advanceTimersByTime(499)
    expect(FakeSocket.instances).toHaveLength(2)
    vi.advanceTimersByTime(1)
    expect(FakeSocket.instances).toHaveLength(3)
    socket.stop()
    expect(statuses[statuses.length - 1]).toBe('closed')
    vi.advanceTimersByTime(10000)
    expect(FakeSocket.instances).toHaveLength(3)
  })
})
