import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { SimSocket, type SocketStatus } from '../simSocket'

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
  const socket = new SimSocket(
    { onBinary: (b) => binary.push(b), onServerError: (m) => errors.push(m), onStatus: (s) => statuses.push(s) },
    'ws://test/sim',
    (url) => new FakeSocket(url) as unknown as WebSocket,
  )
  return { socket, statuses, binary, errors }
}

describe('SimSocket', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    FakeSocket.instances = []
    vi.stubGlobal('WebSocket', FakeSocket)
  })
  afterEach(() => {
    vi.useRealTimers()
    vi.unstubAllGlobals()
  })

  it('connects, becomes live and asks for arraybuffers', () => {
    const { socket, statuses } = setup()
    socket.start()
    expect(statuses).toEqual(['connecting'])
    const ws = FakeSocket.instances[0]!
    expect(ws.url).toBe('ws://test/sim')
    expect(ws.binaryType).toBe('arraybuffer')
    ws.open()
    expect(statuses).toEqual(['connecting', 'live'])
  })

  it('hands binary frames on and turns an error text frame into a message', () => {
    const { socket, binary, errors } = setup()
    socket.start()
    const ws = FakeSocket.instances[0]!
    ws.open()
    const buf = new ArrayBuffer(8)
    ws.onmessage?.({ data: buf })
    ws.onmessage?.({ data: '{"type":"error","message":"count must be between 0 and 1000000."}' })
    ws.onmessage?.({ data: 'not json' })
    ws.onmessage?.({ data: '{"type":"other"}' })
    expect(binary).toEqual([buf])
    expect(errors).toEqual(['count must be between 0 and 1000000.'])
  })

  it('sends commands as JSON only while open', () => {
    const { socket } = setup()
    socket.start()
    const ws = FakeSocket.instances[0]!
    expect(socket.send({ type: 'pause' })).toBe(false) // still connecting: dropped, not queued
    ws.open()
    expect(socket.send({ type: 'setCount', count: 5000 })).toBe(true)
    expect(JSON.parse(ws.sent[0]!)).toEqual({ type: 'setCount', count: 5000 })
  })

  it('reconnects with a growing delay after a drop, and starts over once connected', () => {
    const { socket, statuses } = setup()
    socket.start()
    FakeSocket.instances[0]!.open()
    FakeSocket.instances[0]!.onclose?.() // dropped
    expect(statuses[statuses.length - 1]).toBe('reconnecting')
    expect(FakeSocket.instances).toHaveLength(1)
    vi.advanceTimersByTime(249)
    expect(FakeSocket.instances).toHaveLength(1)
    vi.advanceTimersByTime(1)
    expect(FakeSocket.instances).toHaveLength(2) // after 250 ms

    FakeSocket.instances[1]!.onclose?.() // second attempt fails before opening
    vi.advanceTimersByTime(499)
    expect(FakeSocket.instances).toHaveLength(2)
    vi.advanceTimersByTime(1)
    expect(FakeSocket.instances).toHaveLength(3) // after 500 ms

    FakeSocket.instances[2]!.open()
    expect(statuses[statuses.length - 1]).toBe('live')
    FakeSocket.instances[2]!.onclose?.()
    vi.advanceTimersByTime(250)
    expect(FakeSocket.instances).toHaveLength(4) // back to 250 ms
  })

  it('stop() closes for good: no reconnect, status closed', () => {
    const { socket, statuses } = setup()
    socket.start()
    const ws = FakeSocket.instances[0]!
    ws.open()
    socket.stop()
    expect(ws.closed).toBe(true)
    expect(statuses[statuses.length - 1]).toBe('closed')
    vi.advanceTimersByTime(10_000)
    expect(FakeSocket.instances).toHaveLength(1)
    expect(socket.send({ type: 'reset' })).toBe(false)
  })

  it('an error event closes the socket so the retry logic runs', () => {
    const { socket, statuses } = setup()
    socket.start()
    FakeSocket.instances[0]!.onerror?.()
    expect(statuses[statuses.length - 1]).toBe('reconnecting')
  })

  it('hands economy reports and order rejections to their own handlers', () => {
    const economies: unknown[] = []
    const rejections: unknown[] = []
    const socket = new SimSocket(
      { onBinary: () => {}, onServerError: () => {}, onStatus: () => {}, onEconomy: (f) => economies.push(f), onOrderRejected: (r) => rejections.push(r) },
      'ws://test/sim',
      (url) => new FakeSocket(url) as unknown as WebSocket,
    )
    socket.start()
    const ws = FakeSocket.instances[0]!
    ws.open()
    const team = { team: 0, metal: 1, energy: 2, metalStorage: 3, energyStorage: 4, metalIncomePerSecond: 5, energyIncomePerSecond: 6, energyUpkeepPerSecond: 7, kills: 8, dominance: 9, respawnSecondsLeft: 10, metalSpotsHeld: 11 }
    ws.onmessage?.({ data: JSON.stringify({ type: 'economy', tick: 8, teams: [team] }) })
    ws.onmessage?.({ data: JSON.stringify({ type: 'orderRejected', command: 'build', reason: 'queueIsFull' }) })
    ws.onmessage?.({ data: JSON.stringify({ type: 'economy', tick: 'bad', teams: [] }) }) // malformed: ignored
    expect(economies).toHaveLength(1)
    expect(rejections).toEqual([{ command: 'build', reason: 'queueIsFull' }])
  })

  it('hands a fog frame on, and tells the handler when the game has no fog', () => {
    const fogs: unknown[] = []
    const socket = new SimSocket(
      { onBinary: () => {}, onServerError: () => {}, onStatus: () => {}, onFog: (f) => fogs.push(f) },
      'ws://test/sim',
      (url) => new FakeSocket(url) as unknown as WebSocket,
    )
    socket.start()
    const ws = FakeSocket.instances[0]!
    ws.open()
    ws.onmessage?.({ data: JSON.stringify({ type: 'fog', viewerTeam: 0, columns: 2, rows: 2, cells: 'Bg==' }) }) // cells 2, 1, 0, 0
    ws.onmessage?.({ data: JSON.stringify({ type: 'fog', enabled: false }) })
    ws.onmessage?.({ data: JSON.stringify({ type: 'fog', viewerTeam: 0, columns: 2, rows: 2, cells: '***' }) }) // malformed: ignored
    expect(fogs).toHaveLength(2)
    expect(fogs[1]).toBeNull()
    expect([...((fogs[0] as { cells: Uint8Array }).cells)]).toEqual([2, 1, 0, 0])
  })

  it('works without the optional handlers (the demo view does not use them)', () => {
    const { socket } = setup()
    socket.start()
    const ws = FakeSocket.instances[0]!
    ws.open()
    expect(() => ws.onmessage?.({ data: JSON.stringify({ type: 'economy', tick: 1, teams: [] }) })).not.toThrow()
  })

  it('sends the game commands as JSON', () => {
    const { socket } = setup()
    socket.start()
    const ws = FakeSocket.instances[0]!
    ws.open()
    expect(socket.send({ type: 'startGame' })).toBe(true)
    expect(socket.send({ type: 'move', unitIndices: [0], destinationX: 1, destinationY: 2 })).toBe(true)
    expect(ws.sent.map((text) => JSON.parse(text))).toEqual([{ type: 'startGame' }, { type: 'move', unitIndices: [0], destinationX: 1, destinationY: 2 }])
  })
})
