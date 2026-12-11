export type Mood = 'idle' | 'happy' | 'thinking' | 'working' | 'waiting'
export type Hud = { frame: number; mood: Mood; tool: string; log: string[]; tools: number; turns: number }

declare module 'claude-code' {
  interface PluginState {
    'jarvis-crab': { hud: Shaped<Hud>; scene: Shaped<Mood> }
  }
}
