'use strict';
// RigCheck Hub – mobile web app (no framework, no build step).
const $ = s => document.querySelector(s);
const view = $('#view');
const S = { tab: 'pcs', pc: null, ws: null, workshop: null, wsDetail: null, wsQuery: '', wsLoaded: 0, overview: null, detail: null, reports: null, bench: null, offlineSeconds: 45, needLogin: false, lastOk: 0, busy: false,
  form: { mode: 'preset', preset: 'standard', test: 'cpu', minutes: 30, customer: '', notes: '' }, formOpen: false };
const VERDICT = { green: ['good', 'IN ORDNUNG'], yellow: ['warn', 'HINWEISE'], red: ['bad', 'FEHLER'], grey: ['idle', 'ABGEBROCHEN'] };
const COL = { cpu: '#d6722a', gpu: '#4c9bf5' };

const esc = v => String(v ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const num = (v, d = 0) => v == null || !isFinite(v) ? '–' : Number(v).toLocaleString('de-DE', { minimumFractionDigits: d, maximumFractionDigits: d });
const dur = sec => {
  sec = Math.max(0, Math.round(sec || 0));
  const h = Math.floor(sec / 3600), m = Math.floor(sec % 3600 / 60);
  return h > 0 ? `${h} h ${String(m).padStart(2, '0')} min` : m > 0 ? `${m} min` : `${sec} s`;
};
const mx = (a, b) => typeof b === 'number' && b > a ? b : a;
const time = t => new Date(t).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' });
const dateTime = t => new Date(t).toLocaleString('de-DE', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });
const ago = s => s < 10 ? 'gerade eben' : s < 90 ? `vor ${Math.round(s)} s` : s < 5400 ? `vor ${Math.round(s / 60)} min` : s < 172800 ? `vor ${Math.round(s / 3600)} h` : `vor ${Math.round(s / 86400)} Tagen`;

async function api(path, opts = {}) {
  const r = await fetch(path, { credentials: 'same-origin', headers: { 'Content-Type': 'application/json' }, ...opts });
  if (r.status === 401) { S.needLogin = true; throw new Error('login'); }
  if (!r.ok) throw new Error('HTTP ' + r.status);
  const ct = r.headers.get('content-type') || '';
  return ct.includes('json') ? r.json() : null;
}

// ------------------------------------------------------------------ status helpers
function pcState(p) {
  const st = p.status, run = st.run, off = p.secondsAgo > S.offlineSeconds;
  if (run && run.running) {
    if (off) return { cls: 'bad', label: 'KEINE MELDUNG', bar: 'bad' };
    return { cls: 'run', label: run.inPause ? 'PAUSE' : 'LÄUFT', bar: '' };
  }
  if (run) {
    const r = VERDICT[run.verdict] || { passed: ['good', 'STABIL'], notes: ['good', 'STABIL'], failed: ['bad', 'FEHLER'], aborted: ['warn', 'ABGEBROCHEN'] }[run.result] || ['idle', 'BEREIT'];
    return { cls: r[0], label: r[1] + (off ? ' · OFFLINE' : ''), bar: r[0] === 'idle' ? '' : r[0] };
  }
  return { cls: 'idle', label: off ? 'OFFLINE' : 'BEREIT', bar: '' };
}

function onlineLine(p) {
  const st = p.status, on = p.secondsAgo <= S.offlineSeconds, ip = (st.ips || [])[0];
  const busy = st.run && st.run.running;
  return `<span class="dot ${on ? 'on' : 'off'}"></span>${on ? (busy ? 'Online · testet' : 'Online · bereit') : 'Offline · ' + ago(p.secondsAgo)}${ip ? ` · <span class="ip">${esc(ip)}</span>` : ''}`;
}

function findingsBlock(list, compact) {
  if (!list || !list.length) return '';
  const icon = { ok: ['✓', 'f-ok'], info: ['i', 'f-info'], warning: ['!', 'f-warn'], critical: ['✕', 'f-crit'] };
  const order = { critical: 0, warning: 1, info: 2, ok: 3 };
  const sorted = [...list].sort((a, b) => order[a.severity] - order[b.severity]);
  const row = f => `<div class="fd"><span class="fi ${icon[f.severity][1]}">${icon[f.severity][0]}</span><div><div class="ft">${esc(f.title)}</div>${!compact && f.detail ? `<div class="fx">${esc(f.detail)}</div>` : ''}</div></div>`;
  if (compact) return `<div class="fl">${sorted.map(row).join('')}</div>`;
  const main = sorted.filter(f => f.severity !== 'ok'), ok = sorted.filter(f => f.severity === 'ok');
  return `${main.map(row).join('')}${ok.length ? `<details class="oks"><summary>${ok.length} Prüfpunkte in Ordnung</summary>${ok.map(row).join('')}</details>` : ''}`;
}

function stepLine(run) {
  if (!run) return '';
  if (run.running) {
    const n = run.steps.length, i = Math.min(run.stepIndex + 1, n);
    const what = run.inPause ? 'Abkühlpause' : esc(run.stepName || run.title);
    return run.isCompleteCheck && n > 1 ? `<b>Schritt ${i}/${n}</b> · ${what}` : `<b>${esc(run.title)}</b>`;
  }
  return `<b>${esc(run.title)}</b> <span class="muted">· ${esc(run.verdictText || run.resultText)}</span>`;
}

function progressBlock(run, state) {
  if (!run) return '';
  const pct = Math.round((run.running ? run.progress : 1) * 100);
  const left = run.running ? (run.remainingSec > 0 ? `noch ca. ${dur(run.remainingSec)}` : 'läuft …') : run.endTime ? `beendet ${time(run.endTime)}` : '';
  return `<div class="bar ${state.bar}"><i style="width:${pct}%"></i></div>
    <div class="meta"><span>${run.running ? pct + ' %' : ''} ${run.running ? '· seit ' + dur(run.elapsedSec) : 'Dauer ' + dur(run.elapsedSec)}</span><span>${left}</span></div>`;
}

// ------------------------------------------------------------------ sparkline & chart
function spark(points, key, color) {
  const v = points.map(p => p[key]).filter(x => x != null);
  if (v.length < 2) return '<svg></svg>';
  let lo = Math.min(...v), hi = Math.max(...v);
  if (hi - lo < 5) { const m = (hi + lo) / 2; lo = m - 2.5; hi = m + 2.5; }
  const W = 100, H = 26, n = points.length;
  let d = '', pen = false;
  points.forEach((p, i) => {
    const y = p[key];
    if (y == null) { pen = false; return; }
    const X = (i / (n - 1)) * W, Y = H - 2 - ((y - lo) / (hi - lo)) * (H - 4);
    d += (pen ? 'L' : 'M') + X.toFixed(1) + ' ' + Y.toFixed(1); pen = true;
  });
  return `<svg viewBox="0 0 ${W} ${H}" preserveAspectRatio="none" aria-hidden="true"><path d="${d}" fill="none" stroke="${color}" stroke-width="2" vector-effect="non-scaling-stroke" stroke-linejoin="round"/></svg>`;
}

const charts = {};
// "Nice" axis: 4 intervals with a step of 1/2/2.5/5 × 10^n, starting at 0 when values are small.
function scale(vals) {
  let lo = Math.min(...vals), hi = Math.max(...vals);
  const raw = Math.max(5, (hi - lo) * 1.15) / 4, mag = Math.pow(10, Math.floor(Math.log10(raw)));
  const step = [1, 2, 2.5, 5, 10].map(m => m * mag).find(v => v >= raw);
  lo = Math.max(0, Math.floor((lo - step * 0.3) / step) * step);
  while (lo + step * 4 < hi + step * 0.15) lo += step;
  return { lo, hi: lo + step * 4, step };
}
function chart(id, title, unit, series, points, markers) {
  charts[id] = { unit, series, points, markers };
  const legend = series.length > 1 ? `<div class="legend">${series.map(s => `<span><i class="sw" style="background:${s.color}"></i>${esc(s.name)}</span>`).join('')}</div>` : '';
  return `<h2>${esc(title)} (${esc(unit)})</h2><div class="card chart">${legend}<div id="${id}">${drawChart(id, 640)}</div></div>`;
}

function drawChart(id, W) {
  const { unit, series, points } = charts[id];
  const H = 170, L = 34, R = 10, T = 10, B = 22;
  const vals = points.flatMap(p => series.map(s => p[s.key])).filter(v => v != null);
  if (points.length < 2 || vals.length < 2) return `<div class="empty" style="padding:30px">Noch keine Messwerte</div>`;
  const { lo, hi, step } = scale(vals);
  const t0 = points[0].t, t1 = points[points.length - 1].t;
  const x = t => L + (t - t0) / Math.max(1, t1 - t0) * (W - L - R);
  const y = v => T + (1 - (v - lo) / (hi - lo)) * (H - T - B);
  let g = '';
  for (let i = 0; i <= 4; i++) {
    const v = lo + i * step, Y = y(v).toFixed(1);
    g += `<line x1="${L}" x2="${W - R}" y1="${Y}" y2="${Y}" stroke="#262b35" stroke-width="1"/><text x="${L - 6}" y="${+Y + 4}" text-anchor="end" fill="#8b93a1" font-size="11">${num(v)}</text>`;
  }
  g += `<text x="${L}" y="${H - 5}" fill="#8b93a1" font-size="11">${time(t0)}</text><text x="${W - R}" y="${H - 5}" text-anchor="end" fill="#8b93a1" font-size="11">${time(t1)}</text>`;
  for (const s of series) {
    let d = '', pen = false;
    for (const p of points) {
      const v = p[s.key];
      if (v == null) { pen = false; continue; }
      d += (pen ? 'L' : 'M') + x(p.t).toFixed(1) + ' ' + y(v).toFixed(1); pen = true;
    }
    g += `<path d="${d}" fill="none" stroke="${s.color}" stroke-width="2" stroke-linejoin="round" stroke-linecap="round"/>`;
  }
  g += `<g class="hover" visibility="hidden"><line y1="${T}" y2="${H - B}" stroke="#8b93a1" stroke-width="1" stroke-dasharray="3 3"/>${series.map(s => `<circle r="4.5" fill="${s.color}" stroke="#171b23" stroke-width="2"/>`).join('')}</g>`;
  g += `<rect x="${L}" y="0" width="${W - L - R}" height="${H}" fill="transparent" data-chart="${id}" data-w="${W}"/>`;
  return `<svg viewBox="0 0 ${W} ${H}" style="height:${H}px">${g}</svg>`;
}

function chartHover(e) {
  const rect = e.target.closest('rect[data-chart]');
  const tip = $('#tip');
  if (!rect) { tip.hidden = true; document.querySelectorAll('.hover').forEach(h => h.setAttribute('visibility', 'hidden')); return; }
  const c = charts[rect.dataset.chart], svg = rect.ownerSVGElement, W = +rect.dataset.w;
  const box = svg.getBoundingClientRect(), px = (e.clientX - box.left) * W / box.width;
  const pts = c.points, L = 34, R = 10, H = 170, T = 10, B = 22;
  const t0 = pts[0].t, t1 = pts[pts.length - 1].t, t = t0 + (px - L) / (W - L - R) * (t1 - t0);
  let best = 0; pts.forEach((p, i) => { if (Math.abs(p.t - t) < Math.abs(pts[best].t - t)) best = i; });
  const p = pts[best], X = L + (p.t - t0) / Math.max(1, t1 - t0) * (W - L - R);
  const vals = pts.flatMap(q => c.series.map(s => q[s.key])).filter(v => v != null);
  const { lo, hi } = scale(vals);
  const hov = svg.querySelector('.hover'); hov.setAttribute('visibility', 'visible');
  hov.querySelector('line').setAttribute('x1', X); hov.querySelector('line').setAttribute('x2', X);
  hov.querySelectorAll('circle').forEach((ci, i) => {
    const v = p[c.series[i].key];
    ci.setAttribute('visibility', v == null ? 'hidden' : 'visible');
    if (v != null) { ci.setAttribute('cx', X); ci.setAttribute('cy', T + (1 - (v - lo) / (hi - lo)) * (H - T - B)); }
  });
  tip.innerHTML = `<b>${time(p.t)}</b><br>` + c.series.map(s => `<span class="sw" style="background:${s.color}"></span> ${esc(s.name)}: <b>${num(p[s.key])} ${esc(c.unit)}</b>`).join('<br>');
  tip.hidden = false;
  const tx = Math.min(window.innerWidth - tip.offsetWidth - 8, e.clientX + 14);
  tip.style.left = Math.max(8, tx) + 'px'; tip.style.top = Math.max(8, e.clientY - tip.offsetHeight - 14) + 'px';
}
['pointermove', 'pointerdown'].forEach(ev => document.addEventListener(ev, chartHover));
document.addEventListener('pointerleave', () => { $('#tip').hidden = true; });

function resizeCharts() {
  for (const id in charts) {
    const el = document.getElementById(id);
    if (el) el.innerHTML = drawChart(id, Math.max(280, Math.round(el.clientWidth)));
  }
}
window.addEventListener('resize', resizeCharts);

// ------------------------------------------------------------------ views
function renderLogin(msg = '') {
  // The form is built only once: rebuilding it (e.g. on every refresh) would wipe the typed password and close the keyboard.
  const existing = $('#login');
  if (existing) {
    if (msg) { existing.querySelector('.err').textContent = msg; const pw = $('#pw'); pw.value = ''; pw.focus(); }
    return;
  }
  view.innerHTML = `<form class="login" id="login">
    <img src="icon-192.png" width="72" height="72" alt="">
    <h1 style="margin:14px 0 4px;font-size:22px">RigCheck Hub</h1>
    <div class="sub">Bitte Passwort eingeben</div>
    <input type="password" id="pw" autocomplete="current-password" placeholder="Passwort" autofocus>
    <div class="err">${esc(msg)}</div>
    <button class="btn start" style="width:100%">Anmelden</button></form>`;
  $('#tabs').hidden = true;
  $('#login').onsubmit = async e => {
    e.preventDefault();
    const btn = e.target.querySelector('button'); btn.disabled = true;
    try {
      const r = await fetch('api/login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ password: $('#pw').value }) });
      if (r.ok) { S.needLogin = false; $('#tabs').hidden = false; view.innerHTML = ''; refresh(); return; }
      renderLogin('Falsches Passwort.');
    } catch { renderLogin('Server nicht erreichbar.'); }
    btn.disabled = false;
  };
}

function tile(label, value, unit, extra = '', sparkSvg = '', cls = '', color = '') {
  return `<div class="tile"><div class="k">${color ? `<i class="sw" style="background:${color}"></i>` : ''}${label}</div>
    <div class="v ${cls}">${value}<small>${unit}</small></div>${extra ? `<div class="x">${extra}</div>` : ''}${sparkSvg}</div>`;
}

function renderList() {
  const o = S.overview;
  if (!o) { view.innerHTML = '<div class="empty">Lade …</div>'; return; }
  if (o.pcs.length === 0) {
    view.innerHTML = `<div class="empty"><b>Noch kein PC verbunden</b>
      In RigCheck rechts unten bei <i>Fernüberwachung (Handy)</i> diese Adresse und den Token eintragen:<br><br>
      <code>${esc(location.origin)}</code><br><br>Den Token findest du unter „Mehr“.</div>`;
    return;
  }
  view.innerHTML = o.pcs.map(p => {
    const st = p.status, run = st.run, state = pcState(p);
    // offline: no current values – only what is known from the last test (max, errors)
    const live = p.secondsAgo <= S.offlineSeconds, s = live ? st.sensors : {};
    const errors = run ? run.errors : 0;
    return `<div class="card pc" data-pc="${esc(p.id)}">
      <div class="row"><div class="grow"><div class="name">${esc(st.pcName)}</div>
        <div class="sub">${onlineLine(p)}</div>${st.customer ? `<div class="sub">${esc(st.customer)}</div>` : ''}</div>
        <span class="badge ${state.cls}">${state.label}</span></div>
      ${run ? `<div class="step">${stepLine(run)}</div>${progressBlock(run, state)}` : ''}
      ${run && !run.running ? findingsBlock(run.findings, true) : ''}
      <div class="tiles">
        ${tile('CPU', num(s.cpuTemp), live ? '°C' : '', run?.cpuTempMax != null ? `max ${num(mx(run.cpuTempMax, run.running && s.cpuTemp))} °C` : live ? '' : 'offline', live ? spark(p.spark, 'ct', COL.cpu) : '', '', COL.cpu)}
        ${tile('GPU', num(s.gpuTemp), live ? '°C' : '', run?.gpuTempMax != null ? `max ${num(mx(run.gpuTempMax, run.running && s.gpuTemp))} °C` : live ? '' : 'offline', live ? spark(p.spark, 'gt', COL.gpu) : '', '', COL.gpu)}
        ${tile('Fehler', num(errors), '', run ? (errors > 0 ? 'Achtung!' : 'keine') : '', '', errors > 0 ? 'bad' : '')}
      </div></div>`;
  }).join('');
}

function renderDetail() {
  const d = S.detail;
  if (!d) { view.innerHTML = '<div class="empty">Lade …</div>'; return; }
  const st = d.status, run = st.run, sys = st.system || {};
  const p = { status: st, secondsAgo: d.secondsAgo }, state = pcState(p);
  const online = d.secondsAgo <= S.offlineSeconds, running = run?.running;
  // offline: no current values (they would only be the last ones sent)
  const s = online ? st.sensors : {};
  const u = unit => online ? unit : '';
  const pts = d.history.map(h => ({ t: h.t, ct: h.ct, gt: h.gt, cp: h.cp, gp: h.gp }));
  const hasGpu = pts.some(q => q.gt != null) || s.gpuTemp != null;
  const tempSeries = [{ key: 'ct', name: 'CPU', color: COL.cpu }].concat(hasGpu ? [{ key: 'gt', name: 'GPU', color: COL.gpu }] : []);
  const powSeries = [{ key: 'cp', name: 'CPU', color: COL.cpu }].concat(pts.some(q => q.gp != null) ? [{ key: 'gp', name: 'GPU', color: COL.gpu }] : []);
  for (const k in charts) delete charts[k];

  let cmd = '';
  if (d.pendingCommand) cmd = `<div class="note">Befehl „${d.pendingCommand === 'stop' ? 'Stopp' : 'Start'}“ wird beim nächsten Kontakt übermittelt …</div>`;
  else if (running) cmd = `<div class="btns"><button class="btn stop" data-cmd="stop" ${online ? '' : 'disabled'}>■ Test stoppen</button></div>`;
  else if (online) cmd = startForm(st);

  const steps = run && run.steps.length > 1 ? `<h2>Testschritte</h2><div class="card"><ul class="steps">${run.steps.map((x, i) => {
    const cls = x.failed ? 'fail' : x.state;
    const icon = x.failed ? '!' : x.state === 'done' ? '✓' : x.state === 'running' ? '▶' : x.state === 'skipped' ? '–' : i + 1;
    const peaks = [x.cpuTempMax != null ? `CPU ${num(x.cpuTempMax)}°` : '', x.gpuTempMax != null ? `GPU ${num(x.gpuTempMax)}°` : ''].filter(Boolean).join(' · ');
    const right = x.state === 'skipped' ? 'übersprungen' : x.errors > 0 ? `<span style="color:#fca5a5">${x.errors} Fehler</span>` : peaks || (x.state === 'pending' ? dur(x.plannedSec) : '');
    return `<li><span class="ic ${cls}">${icon}</span><span class="grow ${x.state === 'running' ? 'cur' : ''}">${esc(x.name)}</span><span class="peak">${right}</span></li>`;
  }).join('')}</ul></div>` : '';

  const reports = d.reports.length ? `<h2>Berichte</h2><div class="card" style="padding:4px 14px">${d.reports.map(repRow).join('')}</div>` : '';

  view.innerHTML = `
    <div class="card">
      <div class="row"><div class="grow"><div class="name">${esc(st.pcName)}</div>
        <div class="sub">${onlineLine(d)}</div><div class="sub">${esc(st.customer || 'Kein Kunde eingetragen')}</div></div>
        <span class="badge ${state.cls}">${state.label}</span></div>
      ${run ? `<div class="step">${stepLine(run)}</div>${progressBlock(run, state)}` : '<div class="step muted">Kein Test gelaufen.</div>'}
      ${st.sensorHint ? `<div class="note">${esc(st.sensorHint)}</div>` : ''}
      ${!online && running ? `<div class="note" style="color:#fca5a5;border-color:rgba(239,68,68,.45);background:rgba(239,68,68,.1)">Der PC meldet sich seit ${dur(d.secondsAgo)} nicht mehr – Absturz, Neustart oder Netzwerkproblem?</div>` : ''}
    </div>
    ${cmd}
    ${run && run.findings && run.findings.length ? `<h2>Bewertung</h2><div class="card verdict v-${esc(run.verdict || 'grey')}"><div class="vt">${esc(run.verdictText || run.resultText)}</div>${findingsBlock(run.findings, false)}</div>` : ''}
    <h2>Live-Werte</h2>
    <div class="card">${online ? '' : `<div class="note" style="margin:0 0 10px">PC ist offline – keine aktuellen Werte. Letzter Kontakt vor ${dur(d.secondsAgo)}${d.lastSeen ? ` (${new Date(d.lastSeen).toLocaleString('de-DE', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' })} Uhr)` : ''}.</div>`}
    <div class="tiles six" style="margin-top:0">
      ${tile('CPU-Temp.', num(s.cpuTemp), u('°C'), run?.cpuTempMax != null ? `max ${num(mx(run.cpuTempMax, run.running && s.cpuTemp))} °C` : '', '', '', COL.cpu)}
      ${tile('CPU-Leistung', num(s.cpuPower), u('W'), s.cpuClock ? num(s.cpuClock) + ' MHz' : '')}
      ${tile('CPU-Last', num(s.cpuLoad), u('%'), s.ramLoad != null ? `RAM ${num(s.ramLoad)} %` : '')}
      ${tile('GPU-Temp.', num(s.gpuTemp), u('°C'), s.gpuHotspot != null ? `Hotspot ${num(s.gpuHotspot)}` : run?.gpuTempMax != null ? `max ${num(run.gpuTempMax)} °C` : '', '', '', COL.gpu)}
      ${tile('GPU-Leistung', num(s.gpuPower), u('W'), s.gpuLoad != null ? `Last ${num(s.gpuLoad)} %` : '')}
      ${tile('Fehler', num(run?.errors ?? 0), '', '', '', (run?.errors ?? 0) > 0 ? 'bad' : '')}
    </div></div>
    ${chart('c-temp', online ? 'Temperaturen' : 'Temperaturen – bis zum letzten Kontakt', '°C', tempSeries, pts)}
    ${chart('c-pow', online ? 'Leistungsaufnahme' : 'Leistungsaufnahme – bis zum letzten Kontakt', 'W', powSeries, pts)}
    ${steps}
    ${st.log?.length ? `<h2>Protokoll</h2><div class="card" style="padding:8px"><div class="log" id="log">${esc(st.log.join('\n'))}</div></div>` : ''}
    ${reports}
    <h2>System</h2>
    <div class="card"><dl class="kv">
      <dt>CPU</dt><dd>${esc(sys.cpu || '–')}</dd><dt>GPU</dt><dd>${esc(sys.gpu || '–')}</dd>
      <dt>RAM</dt><dd>${esc(sys.ram || '–')}</dd><dt>Mainboard</dt><dd>${esc(sys.board || '–')}</dd>
      <dt>System</dt><dd>${esc(sys.os || '–')}</dd><dt>IP-Adressen</dt><dd>${esc((st.ips || []).join(', ') || d.remoteIp || '–')}</dd>
      <dt>RigCheck</dt><dd>${esc(st.appVersion)}</dd>
    </dl><button class="danger" data-remove="${esc(d.id)}">PC aus der Liste entfernen</button></div>`;
  resizeCharts();
  const log = $('#log'); if (log) log.scrollTop = log.scrollHeight;
}

function startForm(st) {
  const caps = st.caps, f = S.form;
  if (!caps) return `<div class="btns"><button class="btn start" data-start="1">▶ Komplettcheck starten</button></div>`;
  if (!S.formOpen) return `<div class="btns"><button class="btn start" data-open="1">▶ Test starten …</button></div>`;
  if (!caps.tests.some(t => t.key === f.test)) f.test = caps.tests[0]?.key;
  const t = caps.tests.find(x => x.key === f.test);
  const presets = caps.presets.map(p => `<button type="button" class="seg ${f.mode === 'preset' && f.preset === p.key ? 'on' : ''}" data-preset="${p.key}">
      <b>${esc(p.label)}</b><small>ca. ${dur(p.seconds)}</small></button>`).join('');
  return `<div class="card form">
    <div class="flabel">Kunde / Auftrag</div>
    <input id="f-customer" value="${esc(f.customer)}" placeholder="z. B. Müller – Auftrag 4711" autocomplete="off">
    <div class="flabel">Was soll getestet werden?</div>
    <div class="segs">${presets}<button type="button" class="seg ${f.mode === 'single' ? 'on' : ''}" data-single="1"><b>Einzeltest</b><small>ein Test</small></button></div>
    ${f.mode === 'single' ? `<div class="row" style="gap:10px;margin-top:10px">
      <select id="f-test" class="grow">${caps.tests.map(x => `<option value="${x.key}" ${x.key === f.test ? 'selected' : ''}>${esc(x.label)}</option>`).join('')}</select>
      ${t && t.timed ? `<input id="f-min" type="number" min="1" max="1440" value="${f.minutes}" style="width:76px"><span class="sub">Min.</span>` : '<span class="sub">automatisch</span>'}
    </div>${t?.description ? `<div class="sub" style="white-space:normal;margin-top:6px">${esc(t.description)}</div>` : ''}` : ''}
    <div class="flabel">Notizen (optional)</div>
    <textarea id="f-notes" rows="2" placeholder="z. B. Kunde meldet Abstürze beim Spielen">${esc(f.notes)}</textarea>
    <div class="btns" style="margin-top:12px"><button class="btn" data-close="1" style="flex:0 0 auto;padding:14px 18px">Abbrechen</button>
      <button class="btn start" data-start="1">▶ Starten</button></div>
    ${caps.gpu ? `<div class="sub" style="margin-top:8px">Grafikkarte: ${esc(caps.gpu)}</div>` : ''}
  </div>`;
}

function readForm() {
  const f = S.form, v = id => document.getElementById(id);
  if (v('f-customer')) f.customer = v('f-customer').value;
  if (v('f-notes')) f.notes = v('f-notes').value;
  if (v('f-test')) f.test = v('f-test').value;
  if (v('f-min')) f.minutes = Math.max(1, Math.min(1440, parseInt(v('f-min').value) || 30));
}

function repRow(r) {
  const res = VERDICT[r.result] || { passed: ['good', 'STABIL'], notes: ['good', 'STABIL'], failed: ['bad', 'FEHLER'], aborted: ['warn', 'ABGEBR.'] }[r.result];
  return `<a class="rep" href="reports/${encodeURIComponent(r.file)}" target="_blank" rel="noopener">
    <span class="pdf">PDF</span><span class="grow"><div class="name" style="font-size:14.5px">${esc(r.customer || r.pcName)}</div>
    <div class="sub">${esc(r.pcName)} · ${dateTime(r.time)}${r.paperless ? ' · Paperless: ' + esc(r.paperless) : ''}</div></span>
    ${res ? `<span class="badge ${res[0]}">${res[1]}</span>` : ''}</a>`;
}

function renderReports() {
  const r = S.reports;
  if (!r) { view.innerHTML = '<div class="empty">Lade …</div>'; return; }
  view.innerHTML = r.length === 0
    ? `<div class="empty"><b>Noch keine Berichte</b>Berichte erscheinen hier automatisch, sobald RigCheck nach einem Test das PDF erstellt.</div>`
    : `<div class="card" style="padding:4px 14px">${r.map(repRow).join('')}</div>`;
}

function renderMore() {
  view.innerHTML = `
    <h2>PC verbinden</h2>
    <div class="card"><div class="sub" style="white-space:normal">In RigCheck rechts unten unter <b>Fernüberwachung (Handy)</b> eintragen:</div>
      <dl class="kv" style="margin-top:10px"><dt>Server-Adresse</dt><dd><code>${esc(location.origin)}</code></dd>
      <dt>Token</dt><dd>steht in der Hub-Konfiguration (<code>.env</code> → <code>HUB_TOKEN</code>)</dd></dl></div>
    <h2>Benachrichtigungen</h2>
    <div class="card"><div class="sub" style="white-space:normal">Push-Nachricht bei Testende, erstem Fehler und wenn ein PC während des Tests nicht mehr antwortet.</div>
      <div class="btns" style="margin-top:10px"><button class="btn small" id="testnotify">Testnachricht senden</button></div><div class="sub" id="notifyres" style="margin-top:8px"></div></div>
    <h2>Vergleichswerte (Benchmarks)</h2>
    <div class="card" id="bench"><div class="sub">Lade …</div></div>
    <h2>Als App installieren</h2>
    <div class="card"><div class="sub" style="white-space:normal">iPhone: Teilen → <b>Zum Home-Bildschirm</b>. Android/Chrome: Menü ⋮ → <b>App installieren</b>.</div></div>`;
  api('api/benchmarks').then(list => {
    const el = $('#bench'); if (!el) return;
    el.innerHTML = !list.length ? '<div class="sub" style="white-space:normal">Noch keine Messungen. Jeder Komplettcheck speichert die Benchmark-Werte – ab der zweiten gleichen CPU/GPU vergleicht RigCheck automatisch und warnt bei deutlich zu wenig Leistung.</div>'
      : `<table class="bt"><tr><th>Modell</th><th class="n">Anzahl</th><th class="n">Ø</th><th class="n">Beste</th></tr>${list.map(b => `<tr><td>${esc(b.model)}<div class="sub">${b.kind === 'cpu' ? 'CPU · RigCheck-Punkte' : b.kind.startsWith('cinebench') ? ('Cinebench ' + b.kind.slice(10).toUpperCase() + ' · Multi-Core').replace('  ', ' ') : 'GPU · GFLOPS'}</div></td><td class="n">${b.count}</td><td class="n">${num(b.median)}</td><td class="n">${num(b.best)}</td></tr>`).join('')}</table>`;
  }).catch(() => {});
  $('#testnotify').onclick = async () => {
    $('#notifyres').textContent = 'Sende …';
    try { const r = await api('api/test-notification', { method: 'POST' }); $('#notifyres').textContent = r.result; }
    catch { $('#notifyres').textContent = 'Fehler beim Senden.'; }
  };
}


// ------------------------------------------------------------------ workshop ("Werkstatt"): every tested PC with history and parts
const METRICS = [
  ['cpu.temp.max', 'CPU-Temperatur max.', '°C', false], ['cpu.temp.avg', 'CPU-Temp. Ø unter Last', '°C', false], ['cpu.temp.idle', 'CPU-Temp. Leerlauf', '°C', false],
  ['cpu.clock.avg', 'CPU-Takt Ø', 'MHz', true], ['cpu.power.max', 'CPU-Leistung max.', 'W', null], ['cpu.throttle', 'CPU Throttling', '%', false],
  ['gpu.temp.max', 'GPU-Temperatur max.', '°C', false], ['gpu.hotspot.max', 'GPU-Hotspot max.', '°C', false], ['gpu.clock.avg', 'GPU-Takt Ø', 'MHz', true],
  ['gpu.power.max', 'GPU-Leistung max.', 'W', null], ['gpu.throttle', 'GPU Throttling', '%', false],
  ['bench.cb.multi', 'Cinebench Multi', 'Pkt.', true], ['bench.cb.single', 'Cinebench Single', 'Pkt.', true], ['bench.cpu', 'CPU-Benchmark', 'Pkt.', true],
  ['bench.gpu', 'GPU-Rechenleistung', 'GFLOPS', true], ['bench.3d', 'GPU 3D-Last', 'FPS', true],
  ['disk.read', 'Datenträger Lesen', 'MB/s', true], ['disk.write', 'Datenträger Schreiben', 'MB/s', true],
  ['errors', 'Rechen-/Speicherfehler', '', false], ['whea', 'Hardwarefehler (WHEA)', '', false],
];
const date = t => new Date(t).toLocaleDateString('de-DE', { day: '2-digit', month: '2-digit', year: 'numeric' });
const vBadge = v => { const b = VERDICT[v] || VERDICT.grey; return `<span class="badge ${b[0]}">${b[1]}</span>`; };

function wsMatches(p, q) {
  return q.split(/\s+/).filter(Boolean).every(w => p.search.includes(w));
}

function renderWorkshop() {
  if (!$('#wsq')) {
    view.innerHTML = `<div class="search"><input id="wsq" type="search" placeholder="Suchen: Kunde, PC, Seriennummer, Grafikkarte …" autocomplete="off" value="${esc(S.wsQuery)}"></div>
      <div class="sub" id="wscount" style="margin:0 4px 10px"></div><div id="wslist"></div>`;
    $('#wsq').addEventListener('input', e => { S.wsQuery = e.target.value; renderWorkshopList(); });
  }
  renderWorkshopList();
}

function renderWorkshopList() {
  const list = S.workshop, el = $('#wslist');
  if (!el) return;
  if (!list) { el.innerHTML = '<div class="empty">Lade …</div>'; return; }
  if (!list.length) {
    el.innerHTML = `<div class="empty"><b>Noch keine Tests in der Werkstatt</b>Jeder fertige Test eines verbundenen PCs landet hier automatisch – mit Kunde, Ergebnis, Messwerten und Teileliste mit Seriennummern.
      Ältere Tests aus dem Ordner „Verlauf“ (USB-Stick) werden beim nächsten Verbinden nachgeladen.</div>`;
    $('#wscount').textContent = '';
    return;
  }
  const q = S.wsQuery.trim().toLowerCase();
  const hits = q ? list.filter(p => wsMatches(p, q)) : list;
  $('#wscount').textContent = q ? `${hits.length} von ${list.length} PCs` : `${list.length} PCs · ${list.reduce((a, p) => a + p.runCount, 0)} Tests`;
  el.innerHTML = hits.length === 0 ? '<div class="empty">Nichts gefunden.</div>' : hits.map(p => {
    const l = p.last, sys = p.system || {}, m = l.metrics || {};
    const vals = [m['cpu.temp.max'] != null ? `CPU max ${num(m['cpu.temp.max'])} °C` : '', m['gpu.temp.max'] != null ? `GPU max ${num(m['gpu.temp.max'])} °C` : '',
      m['bench.cb.multi'] != null ? `Cinebench ${num(m['bench.cb.multi'])}` : ''].filter(Boolean).join(' · ');
    return `<div class="card pc" data-ws="${esc(p.pcId)}">
      <div class="row"><div class="grow"><div class="name">${esc(p.customer || p.pcName)}</div>
        <div class="sub">${esc(p.customer ? p.pcName + ' · ' : '')}${esc([sys.cpu, sys.gpu].filter(Boolean).join(' · '))}</div></div>${vBadge(l.verdict)}</div>
      <div class="sub" style="margin-top:8px">Zuletzt ${dateTime(l.start)} · ${esc(l.completeCheck ? 'Komplettcheck' : l.title)}${p.runCount > 1 ? ` · ${p.runCount} Tests seit ${date(p.first)}` : ''}</div>
      ${vals ? `<div class="sub">${vals}</div>` : ''}
      ${p.customers.length > 1 ? `<div class="sub">Kunden: ${esc(p.customers.join(', '))}</div>` : ''}
    </div>`;
  }).join('');
}

function delta(key, cur, prev) {
  const d = METRICS.find(x => x[0] === key);
  if (!d || prev == null || cur == null || d[3] == null) return '';
  const diff = cur - prev;
  if (Math.abs(diff) < (d[2] === '°C' || d[2] === '%' || d[2] === '' ? 1 : Math.abs(prev) * 0.02)) return '<span class="dl">=</span>';
  const better = d[3] ? diff > 0 : diff < 0;
  const txt = d[2] === '°C' || d[2] === '' || d[2] === '%' ? `${diff > 0 ? '+' : '−'}${num(Math.abs(diff))}` : `${diff > 0 ? '+' : '−'}${num(Math.abs(diff / prev * 100))} %`;
  return `<span class="dl ${better ? 'up' : 'down'}">${txt}</span>`;
}

function renderWorkshopPc() {
  const d = S.wsDetail;
  if (!d) { view.innerHTML = '<div class="empty">Lade …</div>'; return; }
  const sys = d.system || {};
  const kv = [['CPU', sys.cpu], ['Grafikkarte', sys.gpu], ['Arbeitsspeicher', sys.ram], ['Mainboard', sys.board], ['Windows', sys.os]].filter(x => x[1]);
  const runs = d.runs.map((r, i) => {
    const prev = d.runs.slice(i + 1).find(x => x.completeCheck === r.completeCheck) || d.runs[i + 1];
    const mets = METRICS.filter(x => r.metrics[x[0]] != null && !(['errors', 'whea'].includes(x[0]) && r.metrics[x[0]] === 0 && !(prev && prev.metrics[x[0]] > 0)));
    return `<div class="card run v-${esc(r.verdict)} verdict">
      <div class="row"><div class="grow"><div class="name" style="font-size:15.5px">${esc(r.completeCheck ? 'Komplettcheck' : r.title)}</div>
        <div class="sub">${dateTime(r.start)} · ${dur((new Date(r.end) - new Date(r.start)) / 1000)}${r.customer ? ' · ' + esc(r.customer) : ''}</div></div>${vBadge(r.verdict)}</div>
      ${r.verdictText ? `<div class="sub" style="white-space:normal;margin-top:6px">${esc(r.verdictText)}</div>` : ''}
      ${r.findings && r.findings.length ? findingsBlock(r.findings.filter(f => f.severity !== 'info').slice(0, 4), true) : ''}
      ${r.reports.length ? `<div class="btns" style="margin-top:10px;flex-wrap:wrap">${r.reports.map(f => `<a class="btn small" href="reports/${encodeURIComponent(f)}" target="_blank" rel="noopener">PDF-Bericht</a>`).join('')}</div>` : ''}
      <details class="more"><summary>Messwerte${prev ? ` (Änderung zum ${date(prev.start)})` : ''}, Testschritte</summary>
        <table class="bt">${mets.map(x => `<tr><td>${esc(x[1])}</td><td class="n">${num(r.metrics[x[0]])} ${esc(x[2])}</td><td class="n">${prev ? delta(x[0], r.metrics[x[0]], prev.metrics[x[0]]) : ''}</td></tr>`).join('')}</table>
        ${r.steps.length ? `<ul class="steps" style="margin-top:8px">${r.steps.map(s => `<li><span class="ic ${s.failed ? 'fail' : 'done'}">${s.failed ? '✕' : '✓'}</span><span class="grow">${esc(s.name)}<div class="sub">${esc(s.result || '')}</div></span><span class="peak">${s.cpuTempMax != null ? `CPU ${num(s.cpuTempMax)} °C` : ''}${s.gpuTempMax != null ? `<br>GPU ${num(s.gpuTempMax)} °C` : ''}</span></li>`).join('')}</ul>` : ''}
        ${r.findings && r.findings.length ? `<div style="margin-top:8px">${findingsBlock(r.findings, false)}</div>` : ''}
      </details></div>`;
  }).join('');
  view.innerHTML = `
    <div class="card"><div class="name">${esc(d.customers[0] || d.pcName)}</div>
      <div class="sub">${esc(d.pcName)}${d.customers.length > 1 ? ' · früher: ' + esc(d.customers.slice(1).join(', ')) : ''}</div>
      ${kv.length ? `<dl class="kv" style="margin-top:10px">${kv.map(x => `<dt>${x[0]}</dt><dd>${esc(x[1])}</dd>`).join('')}</dl>` : ''}</div>
    <h2>Testverlauf (${d.runs.length})</h2>${runs}
    ${d.parts.length ? `<h2>Teileliste mit Seriennummern</h2><div class="card">
      <table class="bt parts">${d.parts.map(p => `<tr><td><div class="sub">${esc(p.kind)}</div>${esc(p.model)}${p.details ? `<div class="sub" style="white-space:normal">${esc(p.details)}</div>` : ''}</td><td class="sn">${esc(p.serial || '–')}</td></tr>`).join('')}</table>
      <div class="btns" style="margin-top:10px"><button class="btn small" data-copyparts>Kopieren</button><span class="sub" style="align-self:center">Stand ${date(d.partsDate)}</span></div></div>` : ''}
    <button class="danger" data-wsremove="${esc(d.pcId)}">PC mit allen Tests aus der Werkstatt löschen</button>`;
}

function render() {
  if (S.needLogin) return renderLogin();
  $('#back').hidden = !S.pc && !S.ws;
  document.querySelectorAll('.tabs button').forEach(b => b.classList.toggle('on', b.dataset.tab === S.tab));
  if (S.pc) return renderDetail();
  if (S.ws) return renderWorkshopPc();
  if (S.tab === 'workshop') return renderWorkshop();
  if (S.tab === 'reports') return renderReports();
  if (S.tab === 'more') return renderMore();
  renderList();
}

// ------------------------------------------------------------------ data
async function refresh() {
  // not logged in: no polling (the login form must stay untouched while typing)
  if (S.busy || S.needLogin) return;
  S.busy = true;
  try {
    const o = await api('api/overview');
    S.overview = o; S.offlineSeconds = o.offlineSeconds; S.lastOk = Date.now();
    $('#hubname').textContent = o.hubName === 'RigCheck Hub' ? 'Hub' : o.hubName;
    if (S.pc) S.detail = await api('api/pcs/' + encodeURIComponent(S.pc)).catch(e => { if (e.message === 'HTTP 404') { go(null); } return null; });
    if (S.tab === 'reports' && !S.pc) S.reports = await api('api/reports');
    // workshop data changes rarely: reload every 30 s and only redraw when something changed (keeps open details / scroll position)
    if (S.tab === 'workshop' && !S.pc) {
      if (Date.now() - S.wsLoaded < 30000 && (S.ws ? S.wsDetail : S.workshop)) return;
      S.wsLoaded = Date.now();
      const data = S.ws ? await api('api/workshop/' + encodeURIComponent(S.ws)).catch(() => null) : await api('api/workshop');
      const key = JSON.stringify(data);
      if (key === S.wsKey && (S.ws ? S.wsDetail : S.workshop)) return;
      S.wsKey = key;
      if (S.ws) S.wsDetail = data; else S.workshop = data;
    }
    const typing = S.formOpen && document.activeElement && ['INPUT', 'TEXTAREA', 'SELECT'].includes(document.activeElement.tagName);
    if (S.formOpen && !typing) readForm();
    if ((S.tab !== 'more' || !view.innerHTML) && !typing) render();
  } catch (e) {
    if (S.needLogin) render();
  } finally { S.busy = false; updateConn(); }
}

function updateConn() {
  const ok = Date.now() - S.lastOk < 10000, c = $('#conn');
  c.classList.toggle('off', !ok);
  c.textContent = ok ? 'live' : 'getrennt';
}

function go(pc) {
  if (pc !== S.pc) S.formOpen = false;
  S.pc = pc; S.detail = null;
  if (!pc && S.ws) { S.ws = null; S.wsDetail = null; S.wsLoaded = 0; }
  history.replaceState(null, '', pc ? '#pc=' + encodeURIComponent(pc) : '#' + S.tab);
  render(); refresh(); window.scrollTo(0, 0);
}

function goWs(id) {
  S.ws = id; S.wsDetail = null; S.wsLoaded = 0; S.wsKey = null;
  history.replaceState(null, '', id ? '#ws=' + encodeURIComponent(id) : '#workshop');
  render(); refresh(); window.scrollTo(0, 0);
}

view.addEventListener('click', async e => {
  const pc = e.target.closest('[data-pc]');
  if (pc) return go(pc.dataset.pc);
  const wsc = e.target.closest('[data-ws]');
  if (wsc) return goWs(wsc.dataset.ws);
  if (e.target.closest('[data-copyparts]') && S.wsDetail) {
    const t = S.wsDetail.parts.map(p => [p.kind, p.model, p.serial || '', p.details || ''].join('\t')).join('\n');
    try { await navigator.clipboard.writeText('Komponente\tModell\tSeriennummer\tDetails\n' + t); e.target.textContent = 'Kopiert ✓'; } catch { alert(t); }
    return;
  }
  const wsr = e.target.closest('[data-wsremove]');
  if (wsr && confirm('Diesen PC mit allen gespeicherten Tests aus der Werkstatt löschen? Berichte (PDF) bleiben erhalten.')) {
    await api('api/workshop/' + encodeURIComponent(wsr.dataset.wsremove), { method: 'DELETE' }).catch(() => {});
    S.workshop = null; return goWs(null);
  }
  if (e.target.closest('[data-open]')) { S.formOpen = true; return render(); }
  if (e.target.closest('[data-close]')) { readForm(); S.formOpen = false; return render(); }
  const pr = e.target.closest('[data-preset]');
  if (pr) { readForm(); S.form.mode = 'preset'; S.form.preset = pr.dataset.preset; return render(); }
  if (e.target.closest('[data-single]')) {
    readForm(); S.form.mode = 'single';
    const t = S.detail?.status?.caps?.tests?.find(x => x.key === S.form.test); if (t?.timed) S.form.minutes = Math.round(t.seconds / 60);
    return render();
  }
  const go2 = e.target.closest('[data-start]');
  if (go2) {
    readForm();
    const f = S.form, caps = S.detail?.status?.caps;
    let what;
    const body = { type: 'start', customer: f.customer, notes: f.notes };
    if (!caps) { what = 'Komplettcheck (wie am PC eingestellt)'; body.preset = 'custom'; }
    else if (f.mode === 'single') {
      const t = caps.tests.find(x => x.key === f.test); body.test = f.test; if (t?.timed) body.minutes = f.minutes;
      what = `${t?.label}${t?.timed ? ` (${f.minutes} Min.)` : ''}`;
    } else { const p = caps.presets.find(x => x.key === f.preset); body.preset = f.preset; what = `Komplettcheck „${p?.label}“ (ca. ${dur(p?.seconds)})`; }
    if (!confirm(`${what} auf „${S.detail.status.pcName}“ starten?`)) return;
    go2.disabled = true;
    try { await api(`api/pcs/${encodeURIComponent(S.pc)}/command`, { method: 'POST', body: JSON.stringify(body) }); S.formOpen = false; S.form.notes = ''; }
    catch { alert('Befehl konnte nicht gesendet werden.'); }
    return refresh();
  }
  const cmd = e.target.closest('[data-cmd]');
  if (cmd) {
    const t = cmd.dataset.cmd;
    const q = 'Test auf diesem PC wirklich stoppen?';
    if (!confirm(q)) return;
    cmd.disabled = true;
    await api(`api/pcs/${encodeURIComponent(S.pc)}/command`, { method: 'POST', body: JSON.stringify({ type: t }) }).catch(() => alert('Befehl konnte nicht gesendet werden.'));
    refresh();
  }
  const rm = e.target.closest('[data-remove]');
  if (rm && confirm('PC aus der Liste entfernen? Er erscheint wieder, sobald er sich meldet.')) {
    await api('api/pcs/' + encodeURIComponent(rm.dataset.remove), { method: 'DELETE' }).catch(() => {});
    go(null);
  }
});
$('#back').onclick = () => S.pc ? go(null) : goWs(null);
document.querySelectorAll('.tabs button').forEach(b => b.onclick = () => { S.tab = b.dataset.tab; S.ws = null; S.wsDetail = null; S.wsLoaded = 0; go(null); });

const h = location.hash;
if (h.startsWith('#pc=')) S.pc = decodeURIComponent(h.slice(4));
else if (h.startsWith('#ws=')) { S.tab = 'workshop'; S.ws = decodeURIComponent(h.slice(4)); }
else if (['#reports', '#more', '#workshop'].includes(h)) S.tab = h.slice(1);
render(); refresh();
setInterval(refresh, 3000);
setInterval(updateConn, 2000);
document.addEventListener('visibilitychange', () => { if (!document.hidden) refresh(); });
if ('serviceWorker' in navigator) navigator.serviceWorker.register('sw.js').catch(() => {});
