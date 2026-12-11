import type { Mood } from '../types'

// Pixel helpers: each string row is one pixel row, '.' is empty.
const px = (rows: string[], x0: number, y0: number, colors: Record<string, string>): string => {
  let out = ''
  rows.forEach((row, y) => {
    for (let x = 0; x < row.length; x++) {
      const fill = colors[row[x] ?? '.']
      if (fill) out += `<rect x="${x0 + x}" y="${y0 + y}" width="1" height="1" fill="${fill}"/>`
    }
  })
  return out
}

const C = { R: '#f0553a', D: '#9e2a17', L: '#ff8a5c', W: '#ffffff', K: '#111827', P: '#ff9eb5', H: '#ff4d8d', B: '#7dd3fc' }

const CLAW_L = ['R..R', 'R..R', 'RRRR', '.RR.', '..R.', '..RR']
const CLAW_R = ['R..R', 'R..R', 'RRRR', '.RR.', '.R..', 'RR..']
const BODY = [
  '....RRRRRRRRRRRR....',
  '..RRLLRRRRRRRRRRRR..',
  '..RRRRRRRRRRRRRRRR..',
  '...RRRRRRRRRRRRRR...',
  '....RRRRRRRRRRRR....',
]
const LEGS = ['...R.R.R....R.R.R...', '..R.R.R......R.R.R..']
const EYES = ['WW...WW', 'WW...WW', '.R....R', '.R....R', '.R....R']

const MOUTH: Record<Mood, string[]> = {
  idle: ['.D..D.', '..DD..'],
  happy: ['D....D', '.DDDD.'],
  thinking: ['......', '.D.DD.'],
  working: ['......', '.DDDD.'],
  waiting: ['..DD..', '..DD..'],
}
// Pupil offset inside each 2x2 eye: where the crab looks.
const LOOK: Record<Mood, [number, number]> = {
  idle: [1, 1], happy: [0, 0], thinking: [1, 0], working: [0, 1], waiting: [0, 0],
}
const LABEL: Record<Mood, string> = {
  idle: 'BEREIT', happy: 'JUHU!', thinking: 'DENKE NACH', working: 'ARBEITE', waiting: 'BRAUCHE DICH',
}
const TINT: Record<Mood, string> = {
  idle: '#38bdf8', happy: '#f472b6', thinking: '#a78bfa', working: '#fb923c', waiting: '#facc15',
}

const HEART = ['H.H', 'HHH', '.H.']

const SPEED: Record<Mood, { bob: string; claw: string; angle: number }> = {
  idle: { bob: '1.6s', claw: '2.4s', angle: 8 },
  happy: { bob: '0.5s', claw: '0.4s', angle: 25 },
  thinking: { bob: '2.2s', claw: '1.4s', angle: 6 },
  working: { bob: '0.6s', claw: '0.35s', angle: 18 },
  waiting: { bob: '1s', claw: '0.8s', angle: 12 },
}

function build(mood: Mood): string {
  const s = SPEED[mood]
  const tint = TINT[mood]
  const [lx, ly] = LOOK[mood]
  const happyJump = mood === 'happy' ? '-4' : '-1'

  const extras: string[] = []
  if (mood === 'thinking') {
    extras.push(
      `<g class="think"><circle cx="31" cy="9" r="1" fill="#e5e7eb"/><circle cx="33.5" cy="6" r="1.5" fill="#e5e7eb"/>` +
        `<rect x="31" y="0" width="9" height="5" rx="2" fill="#e5e7eb"/>` +
        `<rect class="d1" x="32.5" y="2" width="1" height="1" fill="#6d28d9"/>` +
        `<rect class="d2" x="35" y="2" width="1" height="1" fill="#6d28d9"/>` +
        `<rect class="d3" x="37.5" y="2" width="1" height="1" fill="#6d28d9"/></g>`,
    )
  }
  if (mood === 'happy') {
    extras.push(`<g class="h1">${px(HEART, 6, 6, C)}</g><g class="h2">${px(HEART, 31, 5, C)}</g><g class="h3">${px(HEART, 19, 2, C)}</g>`)
  }
  if (mood === 'working') {
    extras.push(`<g class="spark"><rect x="7" y="7" width="1" height="1" fill="#fde047"/><rect x="32" y="7" width="1" height="1" fill="#fde047"/><rect x="6" y="9" width="1" height="1" fill="#fde047"/><rect x="33" y="9" width="1" height="1" fill="#fde047"/></g>`)
  }
  if (mood === 'idle') {
    extras.push(`<g class="arrow" fill="${tint}"><rect x="19" y="34.5" width="3" height="1"/><rect x="20" y="35.5" width="1" height="1"/></g>`)
  }
  if (mood === 'waiting') {
    extras.push(`<g class="alert" fill="#facc15"><rect x="33" y="3" width="1.5" height="4"/><rect x="33" y="8" width="1.5" height="1.5"/></g>`)
  }

  const pupils =
    `<rect x="${14 + lx}" y="${10 + ly}" width="1" height="1" fill="${C.K}"/>` +
    `<rect x="${19 + lx}" y="${10 + ly}" width="1" height="1" fill="${C.K}"/>`
  const cheeks = mood === 'idle' || mood === 'happy'
    ? `<rect x="14" y="18" width="1" height="1" fill="${C.P}"/><rect x="25" y="18" width="1" height="1" fill="${C.P}"/>`
    : ''

  const style = `
.ring{transform-box:fill-box;transform-origin:center;animation:spin 24s linear infinite}
.ring2{transform-box:fill-box;transform-origin:center;animation:spin 40s linear infinite reverse}
.crab{animation:bob ${s.bob} steps(2) infinite}
.cl{transform-box:fill-box;transform-origin:100% 100%;animation:cl ${s.claw} steps(2) infinite}
.cr{transform-box:fill-box;transform-origin:0% 100%;animation:cr ${s.claw} steps(2) infinite}
.eyes{transform-box:fill-box;transform-origin:center;animation:blink 4s steps(1) infinite}
.legs{animation:legs ${s.bob} steps(1) infinite}
.d1{animation:dot 1.5s steps(1) infinite}
.d2{animation:dot 1.5s steps(1) 0.5s infinite}
.d3{animation:dot 1.5s steps(1) 1s infinite}
.h1,.h2,.h3{animation:float 2s linear infinite}
.h2{animation-delay:0.7s}
.h3{animation-delay:1.3s}
.spark{animation:spark 0.8s steps(1) infinite}
.arrow{animation:arrow 1.2s steps(2) infinite}
.alert{animation:spark 1s steps(1) infinite}
.label{animation:pulse 3s ease-in-out infinite}
@keyframes spin{to{transform:rotate(360deg)}}
@keyframes bob{0%{transform:translateY(0)}50%{transform:translateY(${happyJump}px)}100%{transform:translateY(0)}}
@keyframes cl{0%{transform:rotate(0deg)}50%{transform:rotate(-${s.angle}deg)}100%{transform:rotate(0deg)}}
@keyframes cr{0%{transform:rotate(0deg)}50%{transform:rotate(${s.angle}deg)}100%{transform:rotate(0deg)}}
@keyframes blink{0%{transform:scaleY(1)}94%{transform:scaleY(0.15)}98%{transform:scaleY(1)}}
@keyframes legs{0%{transform:translateX(0)}50%{transform:translateX(0.5px)}}
@keyframes dot{0%{opacity:0.15}33%{opacity:1}}
@keyframes float{0%{transform:translateY(0);opacity:1}100%{transform:translateY(-8px);opacity:0}}
@keyframes spark{0%{opacity:1}50%{opacity:0.2}}
@keyframes arrow{0%{transform:translateY(0)}50%{transform:translateY(1px)}100%{transform:translateY(0)}}
@keyframes pulse{0%{opacity:0.6}50%{opacity:1}100%{opacity:0.6}}`

  return `<svg xmlns="http://www.w3.org/2000/svg" width="100%" height="100%" preserveAspectRatio="none">
<style>${style}</style>
<defs><linearGradient id="bg" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#0b1426"/><stop offset="1" stop-color="#050912"/></linearGradient>
<pattern id="grid" width="24" height="24" patternUnits="userSpaceOnUse"><path d="M24 0H0V24" fill="none" stroke="#38bdf8" stroke-opacity="0.07"/></pattern></defs>
<rect width="100%" height="100%" fill="url(#bg)"/>
<rect width="100%" height="100%" fill="url(#grid)"/>
<svg x="36%" y="5%" width="62%" height="34%" viewBox="2 -1 36 37" preserveAspectRatio="xMidYMid meet" shape-rendering="crispEdges">
<circle class="ring" cx="20" cy="18" r="17" fill="none" stroke="${tint}" stroke-opacity="0.45" stroke-width="0.6" stroke-dasharray="6 3 1 3"/>
<circle class="ring2" cx="20" cy="18" r="14.5" fill="none" stroke="${tint}" stroke-opacity="0.25" stroke-width="0.4" stroke-dasharray="2 2"/>
${extras.join('')}
<g class="crab">
<g class="cl">${px(CLAW_L, 9, 10, C)}</g>
<g class="cr">${px(CLAW_R, 27, 10, C)}</g>
<g class="eyes">${px(EYES, 14, 10, C)}${pupils}</g>
${px(BODY, 10, 15, C)}
${cheeks}
${px(MOUTH[mood], 17, 17, C)}
<g class="legs">${px(LEGS, 10, 20, C)}</g>
</g>
<text class="label" x="20" y="33" text-anchor="middle" font-family="monospace" font-size="3.2" font-weight="bold" fill="${tint}" letter-spacing="0.4">${LABEL[mood]}</text>
</svg>
</svg>`
}

const MOODS: Mood[] = ['idle', 'happy', 'thinking', 'working', 'waiting']
export const SCENES: Record<Mood, string> = Object.fromEntries(MOODS.map(m => [m, build(m)])) as Record<Mood, string>
