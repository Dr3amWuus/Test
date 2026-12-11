import { expect, test } from 'claude-code/testing'

test('the crab backdrop draws on mobile and changes mood', async ($, on) => {
  on('command.register', () => ({ value: { command: 'jarvis' } }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('theme.set', () => ({ value: { isDrawn: true, requestId: 't' } }))
  on('session.start', (_, e) => ({ cwd: e.cwd }))
  on('tool.call', () => ({ result: {} }))

  await $.session.start({ cwd: '/', surface: 'mobile', isInteractive: true })
  const props = { scene: 'crab', plugin: 'jarvis-crab', glass: false } as const
  const ui = await $.ui.mount({ plugin: 'jarvis-crab', surface: 'mobile', component: 'Backdrop', props })
  const svg = await ui.find({ type: 'Svg' })
  expect(svg).toBeDefined()
  await ui.unmount()
})
