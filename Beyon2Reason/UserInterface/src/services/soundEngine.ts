/**
 * Plays `Voice`s (helpers/sound.ts) with the Web Audio API: oscillators and a noise buffer with short envelopes, no sound files.
 * The AudioContext is only created from `enable()`, which the user's own click or key press calls (browsers and the desktop web view
 * keep audio locked until a gesture). Never throws: no audio is a silent app, not a broken one.
 */
import { MASTER_VOLUME, VoiceLimiter, type Voice } from '@/helpers/sound'

class SoundEngine {
  private context: AudioContext | null = null
  private master: GainNode | null = null
  private noise: AudioBuffer | null = null
  private readonly limiter = new VoiceLimiter()
  /** How many voices were scheduled since the page opened (a readout for tests). */
  scheduled = 0

  /** Call from a user gesture. Returns whether sound can play. */
  async enable(): Promise<boolean> {
    try {
      if (!this.context) {
        const Constructor = window.AudioContext ?? (window as unknown as { webkitAudioContext?: typeof AudioContext }).webkitAudioContext
        if (!Constructor) return false
        this.context = new Constructor()
        this.master = this.context.createGain()
        this.master.gain.value = MASTER_VOLUME
        this.master.connect(this.context.destination)
      }
      if (this.context.state === 'suspended') await this.context.resume()
      return true
    } catch {
      return false
    }
  }

  play(voices: Voice[]): void {
    const context = this.context
    if (!context || !this.master) return
    for (const voice of voices) {
      if (!this.limiter.allow(performance.now())) return
      try {
        this.schedule(context, voice)
        this.scheduled++
      } catch {
        /* a voice that cannot be made is skipped */
      }
    }
  }

  private schedule(context: AudioContext, voice: Voice): void {
    const start = context.currentTime + voice.delay
    const end = start + voice.duration
    const envelope = context.createGain()
    envelope.gain.setValueAtTime(0.0001, start)
    envelope.gain.exponentialRampToValueAtTime(Math.max(0.0002, voice.gain), start + Math.min(0.006, voice.duration / 3))
    envelope.gain.exponentialRampToValueAtTime(0.0001, end)

    let source: AudioScheduledSourceNode
    if (voice.wave === 'noise') {
      const buffer = context.createBufferSource()
      buffer.buffer = this.noiseBuffer(context)
      source = buffer
    } else {
      const oscillator = context.createOscillator()
      oscillator.type = voice.wave
      oscillator.frequency.setValueAtTime(voice.frequency, start)
      if (voice.endFrequency) oscillator.frequency.exponentialRampToValueAtTime(Math.max(1, voice.endFrequency), end)
      source = oscillator
    }

    let last: AudioNode = envelope
    if (context.createStereoPanner) {
      const panner = context.createStereoPanner()
      panner.pan.value = voice.pan
      envelope.connect(panner)
      last = panner
    }
    source.connect(envelope)
    last.connect(this.master!)
    source.start(start)
    source.stop(end + 0.02)
  }

  private noiseBuffer(context: AudioContext): AudioBuffer {
    if (!this.noise) {
      this.noise = context.createBuffer(1, context.sampleRate, context.sampleRate)
      const data = this.noise.getChannelData(0)
      for (let index = 0; index < data.length; index++) data[index] = Math.random() * 2 - 1
    }
    return this.noise
  }
}

export const soundEngine = new SoundEngine()
