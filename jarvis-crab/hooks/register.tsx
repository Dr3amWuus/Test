import { atom, read, update } from 'claude-code'
import type { EngineInterface, Register } from 'claude-code'
import type { Hud, Mood } from '../types'
import { SCENES } from './scene'

const PANE = 'jarvis-crab'
const START: Hud = { frame: 0, mood: 'idle', tool: '', log: [], tools: 0, turns: 0 }
const hud = atom({ plugin: 'jarvis-crab', key: 'hud' } as const, START, { shape: 'hud-2' })
// Separate from hud so the backdrop redraws only when the mood changes, not every frame
const scene = atom({ plugin: 'jarvis-crab', key: 'scene' } as const, 'idle' as Mood, { shape: 'scene-1' })

// 8-bit crab sprites: two frames per mood
const CRAB: Record<Mood, string[][]> = {
  idle: [
    ['  (\\/)   (\\/)  ', '   \\_\\___/_/   ', '   / o   o \\   ', '  (  \\___/  )  ', '  /|/|   |\\|\\  '],
    ['  (\\/)   (\\/)  ', '   \\_\\___/_/   ', '   / -   - \\   ', '  (  \\___/  )  ', '  \\|\\|   |/|/  '],
  ],
  thinking: [
    ['  (\\/)   (\\/) ?', '   \\_\\___/_/   ', '   / o   O \\   ', '  (   ~~~   )  ', '  /|/|   |\\|\\  '],
    ['  (\\/)   (\\/)? ', '   \\_\\___/_/   ', '   / O   o \\   ', '  (   ~~~   )  ', '  /|/|   |\\|\\  '],
  ],
  working: [
    [' (\\/)     (\\/) ', '   \\\\_____//   ', '   / >   < \\   ', '  (  \\===/  )  ', '  /|/|   |\\|\\  '],
    ['   (\\/) (\\/)   ', '    \\\\___//    ', '   / >   < \\   ', '  (  \\===/  )  ', '  \\|\\|   |/|/  '],
  ],
  happy: [
    ['  (\\/)   (\\/) <3', '   \\_\\___/_/   ', '   / ^   ^ \\   ', '  (  \\___/  )  ', '  /|/|   |\\|\\  '],
    [' \\(\\/) (\\/)/<3', '   \\_\\___/_/   ', '   / ^   ^ \\   ', '  (  \\___/  )  ', '  \\|\\|   |/|/  '],
  ],
  waiting: [
    ['  (\\/)   (\\/)  ', '   \\_\\___/_/   ', '   / o   o \\ ! ', '  (   ___   )  ', '  /|/|   |\\|\\  '],
    ['  (\\/)   (\\/)  ', '   \\_\\___/_/ ! ', '   / o   o \\   ', '  (   ___   )  ', '  /|/|   |\\|\\  '],
  ],
}
const LABEL: Record<Mood, string> = {
  idle: 'BEREIT', happy: 'JUHU!', thinking: 'DENKE NACH', working: 'ARBEITE', waiting: 'BRAUCHE DICH',
}
const COLOR: Record<Mood, string> = {
  idle: '#38bdf8', happy: '#f472b6', thinking: '#a78bfa', working: '#f97316', waiting: '#facc15',
}
const SPIN = ['◐', '◓', '◑', '◒']

type Dollar = EngineInterface
async function setMood($: Dollar, mood: Mood, extra: Partial<Hud> = {}): Promise<void> {
  await update($, hud, (h): Hud => ({ ...h, ...extra, mood }))
  await update($, scene, () => mood)
}
let happyUntil = 0

export const register: Register = on => {
  on('session.start', async ($, e, next) => {
    await $.command.register({ name: 'jarvis', description: 'Open the Jarvis crab HUD' })
    void $.ui.open({ id: PANE, title: 'J.A.R.V.I.S. 🦀' })
    try {
      await $.theme.set({ backdrop: { scene: 'crab', glass: { blur: 0, tint: '#060b16', opacity: 0.35 } }, overrideColorScheme: 'dark' })
    } catch {
      // Surfaces without themes (terminal) simply skip the backdrop
    }
    $.clock.every(500, () => update($, hud, (h): Hud => ({ ...h, frame: (h.frame + 1) % 1000 })))
    return next(e)
  })

  on('command.run', { command: 'jarvis' }, async $ => {
    await $.ui.open({ id: PANE, title: 'J.A.R.V.I.S. 🦀' })
    return { text: 'HUD online.' }
  })

  on('session.state', async ($, e, next) => {
    const mood: Mood = e.status === 'busy' ? 'thinking' : e.status === 'waiting' ? 'waiting' : 'idle'
    // Stay happy for a moment after finishing, then go back to waiting for input
    if (mood === 'idle' && (await $.clock.now()) < happyUntil) return next(e)
    await setMood($, mood)
    return next(e)
  })

  on('turn.start', async ($, e, next) => {
    happyUntil = 0
    await update($, hud, (h): Hud => ({ ...h, turns: h.turns + 1 }))
    await setMood($, 'thinking')
    return next(e)
  })

  on('tool.call', async ($, e, next) => {
    const time = new Date().toTimeString().slice(0, 8)
    await update($, hud, (h): Hud => ({
      ...h, tool: e.tool, tools: h.tools + 1,
      log: [...h.log, `${time}  ${e.tool}`].slice(-6),
    }))
    await setMood($, 'working')
    const ran = await next(e)
    await setMood($, 'thinking', { tool: '' })
    return ran
  })

  on('turn.complete', async ($, e, next) => {
    happyUntil = (await $.clock.now()) + 4000
    await setMood($, 'happy', { tool: '' })
    $.clock.after(4100, async () => {
      if ((await read($, scene)) === 'happy') await setMood($, 'idle')
    })
    return next(e)
  })

  on('ui.render', { component: 'Backdrop' }, async ($, e, next) => {
    if (e.props.plugin !== 'jarvis-crab' || e.props.scene !== 'crab') return next(e)
    if (e.surface !== 'desktop' && e.surface !== 'mobile') return next(e)
    const { Svg } = $.ui.resolve(e)
    const mood = await read($, scene)
    return <Svg source={SCENES[mood]} alt="Eine animierte Pixel-Krabbe" />
  })

  on('ui.render', { component: 'AbovePrompt' }, async ($, e, next) => {
    if (e.props.hasSurvey) return next(e)
    const { Box, Text } = $.ui.resolve(e)
    const h = await read($, hud)
    const f = h.frame % 2
    const MINI: Record<Mood, string[]> = {
      idle: ['(\\/)(°,,,°)(\\/)', '(\\/)(-,,,-)(\\/)'],
      happy: ['\\(\\/)(^,,,^)(\\/)/ <3', '(\\/)(^,,,^)(\\/) <3'],
      thinking: ['(\\/)(°,,,o)(\\/) ?', '(\\/)(o,,,°)(\\/)?'],
      working: ['(\\/)(>,,,<)(\\/)', ' \\/ (>,,,<) \\/ '],
      waiting: ['(\\/)(°,,,°)(\\/) !', '(\\/)(°,,,°)(\\/)!'],
    }
    const c = COLOR[h.mood]
    return (
      <Box mono>
        <Text color="#ef4444">{MINI[h.mood][f] ?? ""}</Text>
        <Text color={c} bold>  {SPIN[h.frame % 4]} {LABEL[h.mood]}</Text>
        {h.tool !== '' && <Text color={c}>: {h.tool}</Text>}
      </Box>
    )
  })

  on('ui.render', { component: 'Pane', requestId: PANE }, async ($, e) => {
    const { Box, Text } = $.ui.resolve(e)
    const h = await read($, hud)
    const c = COLOR[h.mood]
    const sprite = CRAB[h.mood][h.frame % 2] ?? []
    const bar = '▰'.repeat(h.frame % 11) + '▱'.repeat(10 - (h.frame % 11))
    const pulse = h.frame % 2 ? '●' : '○'

    return (
      <Box flexDirection="column" mono>
        <Text color="#38bdf8" bold>╔═══ J.A.R.V.I.S. ═══╗</Text>
        <Text color="#0ea5e9">  {pulse} SYSTEM ONLINE {SPIN[h.frame % 4]}</Text>
        <Text> </Text>
        {sprite.map(line => <Text color="#ef4444">{line}</Text>)}
        <Text> </Text>
        <Text color={c} bold>  ▸ {LABEL[h.mood]}{h.tool ? `: ${h.tool}` : ''}</Text>
        <Text color={c}>  {h.mood === 'idle' ? '▱▱▱▱▱▱▱▱▱▱' : bar}</Text>
        <Text> </Text>
        <Text color="#38bdf8">╠═══ TELEMETRIE ═══╣</Text>
        <Text dimColor>  Turns: {String(h.turns)}   Tools: {String(h.tools)}</Text>
        <Text> </Text>
        <Text color="#38bdf8">╠═══ LOG ═══════════╣</Text>
        {h.log.length === 0 && <Text dimColor>  (noch nichts passiert)</Text>}
        {h.log.map(l => <Text color="#22d3ee">  › {l}</Text>)}
        <Text color="#38bdf8">╚═══════════════════╝</Text>
      </Box>
    )
  })
}
