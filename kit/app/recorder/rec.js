// Recorder - screen capture + computer sound + several microphones mixed, saved as MP4 (H.264/AAC) while recording.
// Made by Yuwan Kavindu.
'use strict';
const $ = s => document.querySelector(s), $$ = s => [...document.querySelectorAll(s)];
const host = window.chrome && window.chrome.webview;
const pending = new Map(); let reqN = 0;
const call = (cmd, a = {}) => host ? new Promise(res => { const req = 'r' + (++reqN); pending.set(req, res); host.postMessage({ cmd, req, ...a }); }) : Promise.resolve({ files: [] });
const tell = (cmd, a = {}) => host && host.postMessage({ cmd, ...a });
const plog = m => tell('log', { msg: String(m) });
addEventListener('error', e => plog('error: ' + e.message + ' @' + e.lineno));
addEventListener('unhandledrejection', e => plog('rejection: ' + (e.reason && (e.reason.stack || e.reason.message) || e.reason)));
if (host) host.addEventListener('message', e => {
  const m = e.data;
  if (m.req && pending.has(m.req)) { const r = pending.get(m.req); pending.delete(m.req); r(m); return; }
  if (m.type === 'init') onInit(m);
  else if (m.type === 'hotkey') { if (m.key === 'toggle') (R.rec ? stop() : start()); else if (R.rec) togglePause(); }
  else if (m.type === 'stopThenClose') stop().then(() => tell('quit'));
  else if (m.type === 'writeError') { const msg = m.message || 'Couldn\'t write the recording to disk.'; toast(msg); stop().then(() => toast(msg)); }
});
let toastT;
function toast(msg, action) {
  const t = $('#toast'); t.innerHTML = ''; t.append(document.createTextNode(msg));
  if (action) { const b = document.createElement('button'); b.textContent = action.label; b.onclick = action.run; t.append(b); }
  t.classList.add('show'); clearTimeout(toastT); toastT = setTimeout(() => t.classList.remove('show'), action ? 8000 : 4000);
}

const QUALITY = { std: { h: 1080, fps: 30, vbr: 8e6 }, high: { h: 1080, fps: 60, vbr: 14e6 }, ultra: { h: 0, fps: 60, vbr: 28e6 } };
const R = { display: null, mics: new Map(), ctx: null, dest: null, sysGain: null, rec: null, chain: Promise.resolve(), t0: 0, paused: 0, pauseAt: 0, timer: 0, muted: false, quality: 'high' };
try { R.quality = localStorage.getItem('pt-rec-quality') || 'high'; } catch {}
const pref = (k, d) => { try { const v = localStorage.getItem('pt-rec-' + k); return v == null ? d : v === '1'; } catch { return d; } };
const setPref = (k, v) => { try { localStorage.setItem('pt-rec-' + k, v ? '1' : '0'); } catch {} };
['sys', 'noise', 'cd', 'shrink'].forEach(k => { const el = $('#' + k); el.checked = pref(k, el.checked); el.onchange = () => { setPref(k, el.checked); if (k === 'noise') refreshMics(true); }; });
$$('#quality button').forEach(b => { b.classList.toggle('on', b.dataset.q === R.quality); b.onclick = () => { R.quality = b.dataset.q; try { localStorage.setItem('pt-rec-quality', R.quality); } catch {} $$('#quality button').forEach(x => x.classList.toggle('on', x === b)); }; });

function onInit(m) {
  const c = m.colors || {}, r = document.documentElement.style;
  if (c.a) r.setProperty('--a', c.a); if (c.b) r.setProperty('--b', c.b); if (c.acc) r.setProperty('--acc', c.acc); if (m.primary) r.setProperty('--p', m.primary);
  setLogo(m); $('#appname').textContent = m.name; $('#heroTitle').textContent = m.name; $('#heroIcon').src = m.icon; document.title = m.name;
  showFiles(m.files || []);
  if (m.test) selfTest();
  plog('caps: displayMedia=' + !!(navigator.mediaDevices && navigator.mediaDevices.getDisplayMedia) + ' mp4=' + (window.MediaRecorder && MediaRecorder.isTypeSupported('video/mp4;codecs=avc1.640033,mp4a.40.2')) + ' webm=' + (window.MediaRecorder && MediaRecorder.isTypeSupported('video/webm;codecs=vp9,opus')));
}
// the header is light now: use the dark-text logo (logo.png next to logo-dark.png) and fall back to the white one on a dark chip
function setLogo(m) {
  const img = $('#logo'), brand = img.parentNode, onDark = () => { img.onerror = null; img.src = m.logo; brand.classList.add('dark'); };
  const light = m.logoLight || (m.logo && /logo-dark\.png/.test(m.logo) ? m.logo.replace('logo-dark.png', 'logo.png') : null);
  brand.classList.remove('dark');
  if (!light || m.logoOnDark) return onDark();
  img.onerror = onDark; img.src = light; if (m.company) img.alt = m.company;
}
if (!host) setTimeout(() => {
  // preview only (no WebView2 host): index.html#demo shows a few made-up recordings, #demo-mini shows the recording bar
  const now = Date.now(), demo = /demo/.test(location.hash) ? [
    { name: 'Screen recording 2 Dec 2026 10.41.mp4', date: now - 36e5, size: 48.2e6 }, { name: 'Payroll walkthrough.mp4', date: now - 864e5, size: 212e6 },
    { name: 'Printer setup for new starters.mp4', date: now - 3 * 864e5, size: 96.4e6 }, { name: 'Screen recording 26 Nov 2026 15.02.mp4', date: now - 6 * 864e5, size: 1.24e9 }
  ].map(f => ({ ...f, url: '', path: '' })) : [];
  onInit({ name: 'Recorder', logo: '../../brand/default/logo-dark.png', icon: '../../brand/default/rec.png', files: demo });
  if (/mini/.test(location.hash)) { document.body.classList.add('mini'); $('#bar').hidden = false; $('#time').textContent = '04:17'; $('#barMeter i').style.width = '55%'; }
}, 0);

// ---------------- microphones ----------------
function audioCtx() { if (!R.ctx) { R.ctx = new AudioContext({ sampleRate: 48000 }); R.dest = R.ctx.createMediaStreamDestination(); } if (R.ctx.state === 'suspended') R.ctx.resume(); return R.ctx; }
function meterLoop(an, bar) { const buf = new Float32Array(an.fftSize); const tick = () => { if (!an._live) return; an.getFloatTimeDomainData(buf); let s = 0; for (const v of buf) s += v * v; const db = 20 * Math.log10(Math.sqrt(s / buf.length) + 1e-6); bar.style.width = Math.max(0, Math.min(100, (db + 60) * 1.8)) + '%'; requestAnimationFrame(tick); }; an._live = true; tick(); }
let micsSaved = {}; try { micsSaved = JSON.parse(localStorage.getItem('pt-rec-mics') || '{}'); } catch {}
const saveMics = () => { const o = {}; R.mics.forEach((m, id) => o[id] = { on: m.on, vol: m.vol }); try { localStorage.setItem('pt-rec-mics', JSON.stringify(o)); } catch {} };
async function refreshMics(restart = false) {
  try { const s = await navigator.mediaDevices.getUserMedia({ audio: true }); s.getTracks().forEach(t => t.stop()); } catch (e) { $('#mics').innerHTML = '<p class="muted">No microphone found, or Windows privacy settings block microphones (Settings &gt; Privacy &amp; security &gt; Microphone).</p>'; return; }
  const devs = (await navigator.mediaDevices.enumerateDevices()).filter(d => d.kind === 'audioinput' && d.deviceId !== 'default' && d.deviceId !== 'communications');
  const defLabel = ((await navigator.mediaDevices.enumerateDevices()).find(d => d.kind === 'audioinput' && d.deviceId === 'default') || {}).label || '';
  if (restart) R.mics.forEach(m => closeMic(m));
  for (const [id, m] of R.mics) if (!devs.some(d => d.deviceId === id)) { closeMic(m); R.mics.delete(id); }
  for (const d of devs) if (!R.mics.has(d.deviceId) || restart) {
    const saved = micsSaved[d.deviceId], isDef = defLabel.includes(d.label);
    R.mics.set(d.deviceId, { id: d.deviceId, label: d.label || 'Microphone', on: saved ? saved.on : isDef, vol: saved ? saved.vol : 1, builtin: /realtek|intel|array|internal|built-?in|conexant|cirrus|smart sound/i.test(d.label) });
  }
  if (!R.mics.size) { $('#mics').innerHTML = '<p class="muted">No microphones connected.</p>'; return; }
  $('#mics').innerHTML = '';
  for (const m of R.mics.values()) {
    const el = document.createElement('div'); el.className = 'mic' + (m.on ? ' on' : '');
    el.innerHTML = `<div class="top"><input type="checkbox"><span></span><em class="tag"></em></div><div class="lvl"><div class="meter"><i></i></div><input type="range" min="0" max="2" step="0.05" title="Volume"></div>`;
    el.querySelector('.top span').textContent = m.label.replace(/^Microphone\s*\(|\)$/g, '').replace(/\s*\([0-9a-f]{4}:[0-9a-f]{4}\)/i, '') || m.label;
    el.querySelector('.tag').textContent = m.builtin ? 'Laptop mic' : 'External';
    const cb = el.querySelector('input[type=checkbox]'), vol = el.querySelector('input[type=range]'); cb.checked = m.on; vol.value = m.vol;
    el.onclick = e => { if (e.target === vol) return; if (e.target !== cb) cb.checked = !cb.checked; m.on = cb.checked; el.classList.toggle('on', m.on); saveMics(); m.on ? (m.opening = openMic(m)) : closeMic(m); };
    vol.oninput = () => { m.vol = +vol.value; if (m.gain) m.gain.gain.value = R.muted ? 0 : m.vol; saveMics(); };
    m.bar = el.querySelector('.meter i'); $('#mics').append(el);
    if (m.on) m.opening = openMic(m);
  }
}
async function openMic(m) {
  if (m.stream) return;
  const ns = $('#noise').checked;
  try { m.stream = await navigator.mediaDevices.getUserMedia({ audio: { deviceId: { exact: m.id }, noiseSuppression: ns, echoCancellation: ns, autoGainControl: ns, channelCount: 1, sampleRate: 48000 } }); }
  catch (e) { toast("Couldn't open " + m.label); m.on = false; return; }
  const ctx = audioCtx(); m.src = ctx.createMediaStreamSource(m.stream); m.gain = ctx.createGain(); m.gain.gain.value = R.muted ? 0 : m.vol; m.an = ctx.createAnalyser(); m.an.fftSize = 1024;
  m.src.connect(m.gain); m.gain.connect(m.an); m.gain.connect(R.dest); meterLoop(m.an, m.bar);
}
function closeMic(m) { if (m.an) m.an._live = false; try { m.gain && m.gain.disconnect(); m.src && m.src.disconnect(); } catch {} if (m.stream) m.stream.getTracks().forEach(t => t.stop()); m.stream = m.src = m.gain = m.an = null; if (m.bar) m.bar.style.width = '0'; }
navigator.mediaDevices && navigator.mediaDevices.addEventListener('devicechange', () => { R.ready = refreshMics(); });
R.ready = refreshMics();

// ---------------- screen ----------------
async function pickSource() {
  const q = QUALITY[R.quality];
  const video = { frameRate: { ideal: q.fps, max: q.fps }, cursor: 'always' };
  if (q.h) video.height = { ideal: q.h, max: q.h };
  let s;
  try {
    s = await navigator.mediaDevices.getDisplayMedia({ video, audio: $('#sys').checked ? { echoCancellation: false, noiseSuppression: false, autoGainControl: false, suppressLocalAudioPlayback: false } : false,
      systemAudio: 'include', selfBrowserSurface: 'exclude', surfaceSwitching: 'include', monitorTypeSurfaces: 'include' });
  } catch (e) { if (e.name !== 'NotAllowedError' && e.name !== 'AbortError') toast("Couldn't start screen capture: " + e.message); return false; }
  dropSource();
  R.display = s;
  const vt = s.getVideoTracks()[0], st = vt.getSettings();
  try { vt.contentHint = 'detail'; } catch {}
  $('#pv').srcObject = new MediaStream([vt]); $('#pv').play().catch(() => {});
  $('#preview').classList.add('live'); $('#srcbar').hidden = false;
  const kind = st.displaySurface === 'monitor' ? 'Whole screen' : st.displaySurface === 'window' ? 'Window' : 'Tab';
  $('#srcName').textContent = `${kind}${vt.label && st.displaySurface !== 'monitor' ? ': ' + vt.label : ''} · ${st.width}×${st.height}`;
  if ($('#sys').checked && !s.getAudioTracks().length) toast(st.displaySurface === 'window' ? 'Computer sound can only be recorded with the whole screen. Pick "Entire screen" for sound.' : 'Computer sound is off: tick "Share system audio" in the picker.');
  vt.onended = () => { if (R.rec) stop(); else dropSource(); };
  return true;
}
function dropSource() {
  if (R.display) R.display.getTracks().forEach(t => t.stop());
  R.display = null; if (R.sysSrc) { try { R.sysSrc.disconnect(); } catch {} R.sysSrc = null; }
  $('#pv').srcObject = null; $('#preview').classList.remove('live'); $('#srcbar').hidden = true;
}
$('#pick').onclick = pickSource; $('#change').onclick = pickSource;

// ---------------- recording ----------------
function mime() {
  for (const t of ['video/mp4;codecs=avc1.640033,mp4a.40.2', 'video/mp4;codecs=avc1.42E01F,mp4a.40.2', 'video/mp4;codecs=avc1,mp4a', 'video/mp4', 'video/webm;codecs=vp9,opus', 'video/webm;codecs=vp8,opus', 'video/webm'])
    if (MediaRecorder.isTypeSupported(t)) return t;
  return '';
}
async function countdown() { if (!$('#cd').checked) return; const c = $('#count'); c.hidden = false; for (const n of [3, 2, 1]) { c.textContent = n; await new Promise(r => setTimeout(r, 900)); } c.hidden = true; }
async function start() {
  if (R.rec || R.starting) return; R.starting = true;
  try {
    if (!R.display && !(await pickSource())) return;
    await R.ready; await Promise.all([...R.mics.values()].filter(m => m.on).map(m => m.opening));
    const ctx = audioCtx();
    const at = R.display.getAudioTracks()[0];
    if (at && !R.sysSrc) { R.sysSrc = ctx.createMediaStreamSource(new MediaStream([at])); R.sysSrc.connect(R.dest); }
    const anyMic = [...R.mics.values()].some(m => m.on && m.stream);
    const tracks = [R.display.getVideoTracks()[0]];
    if (at || anyMic) tracks.push(R.dest.stream.getAudioTracks()[0]);
    const type = mime(), q = QUALITY[R.quality];
    await countdown();
    const rec = new MediaRecorder(new MediaStream(tracks), { mimeType: type, videoBitsPerSecond: q.vbr, audioBitsPerSecond: 192000 });
    const ext = type.includes('mp4') ? '.mp4' : '.webm';
    const b = await call('begin', { ext }); if (!b.path) throw new Error(b.error || 'could not create the file');
    R.chain = Promise.resolve();
    rec.ondataavailable = e => { if (!e.data || !e.data.size) return; const blob = e.data; R.chain = R.chain.then(() => new Promise(res => { const fr = new FileReader(); fr.onload = () => { tell('chunk', { data: fr.result.slice(fr.result.indexOf(';base64,') + 8) }); res(); }; fr.onerror = () => res(); fr.readAsDataURL(blob); })); };
    rec.onerror = e => { plog('recorder error ' + (e.error && e.error.message)); toast('Recording error: ' + (e.error && e.error.message)); stop(); };
    R.rec = rec; R.t0 = performance.now(); R.paused = 0; R.pauseAt = 0; document.body.classList.remove('paused');
    rec.start(1000);
    tell('recording', { value: true });
    $('#rec').classList.add('on'); $('#recLabel').textContent = 'Stop recording';
    R.timer = setInterval(tick, 250); tick();
    if ($('#shrink').checked) { document.body.classList.add('mini'); $('#bar').hidden = false; tell('mini', { on: true }); }
    barMeter();
  } catch (e) { toast("Couldn't start recording: " + e.message); plog('start: ' + (e.stack || e)); }
  finally { R.starting = false; }
}
function tick() { if (!R.rec) return; const ms = (R.pauseAt || performance.now()) - R.t0 - R.paused, s = Math.floor(ms / 1000), h = Math.floor(s / 3600); $('#time').textContent = (h ? h + ':' : '') + String(Math.floor(s / 60) % 60).padStart(2, '0') + ':' + String(s % 60).padStart(2, '0'); $('#recLabel').textContent = 'Stop recording · ' + $('#time').textContent; }
function togglePause() {
  if (!R.rec) return;
  if (R.rec.state === 'recording') { R.rec.pause(); R.pauseAt = performance.now(); document.body.classList.add('paused'); }
  else if (R.rec.state === 'paused') { R.rec.resume(); R.paused += performance.now() - R.pauseAt; R.pauseAt = 0; document.body.classList.remove('paused'); }
}
async function stop() {
  if (!R.rec) return;
  const rec = R.rec; R.rec = null; clearInterval(R.timer);
  await new Promise(res => { rec.onstop = res; try { rec.stop(); } catch { res(); } });
  await R.chain;
  const r = await call('end');
  tell('recording', { value: false });
  document.body.classList.remove('mini', 'paused'); $('#bar').hidden = true; tell('mini', { on: false });
  $('#rec').classList.remove('on'); $('#recLabel').textContent = 'Start recording';
  dropSource();
  showFiles(r.files || []);
  if (r.path) toast('Saved ' + r.name, { label: 'Show in folder', run: () => tell('launch', { path: r.path, reveal: true }) });
}
$('#rec').onclick = () => R.rec ? stop() : start();
$('#bStop').onclick = () => stop();
$('#bPause').onclick = togglePause;
$('#bMic').onclick = () => { R.muted = !R.muted; $('#bMic').classList.toggle('off', R.muted); R.mics.forEach(m => { if (m.gain) m.gain.gain.value = R.muted ? 0 : m.vol; }); };
$('#grab').onmousedown = e => { if (e.button === 0) tell('drag'); };
function barMeter() {
  const ctx = audioCtx(); if (!R.barAn) { R.barAn = ctx.createAnalyser(); R.barAn.fftSize = 1024; }
  try { R.dest.stream && ctx.createMediaStreamSource(R.dest.stream).connect(R.barAn); } catch {}
  meterLoop(R.barAn, $('#barMeter i'));
}

// ---------------- recordings list ----------------
const fmtSize = n => n > 1e9 ? (n / 1e9).toFixed(1) + ' GB' : (n / 1e6).toFixed(n > 1e8 ? 0 : 1) + ' MB';
const ICON = { folder: 'M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z', del: 'M3 6h18 M8 6V4h8v2 M6 6l1 14a2 2 0 0 0 2 2h6a2 2 0 0 0 2-2l1-14', ren: 'M12 20h9 M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4z' };
function showFiles(files) {
  const box = $('#files'); box.innerHTML = '';
  if (!files.length) { box.innerHTML = '<div class="nofiles">Your recordings will show here. They are saved in Videos.</div>'; return; }
  for (const f of files) {
    const d = new Date(f.date), el = document.createElement('div'); el.className = 'file';
    el.innerHTML = `<div class="th"><video preload="metadata" muted></video></div><div class="meta"><div><b></b><small></small></div>
      <button data-a="ren" title="Rename"><svg viewBox="0 0 24 24"><path d="${ICON.ren}"/></svg></button><button data-a="folder" title="Show in folder"><svg viewBox="0 0 24 24"><path d="${ICON.folder}"/></svg></button><button data-a="del" class="del" title="Delete"><svg viewBox="0 0 24 24"><path d="${ICON.del}"/></svg></button></div>`;
    el.querySelector('video').src = f.url + '#t=1';
    el.querySelector('b').textContent = f.name.replace(/\.(mp4|webm)$/, ''); el.querySelector('b').title = f.name;
    el.querySelector('small').textContent = d.toLocaleDateString('en-GB', { day: 'numeric', month: 'short' }) + ' · ' + fmtSize(f.size);
    el.querySelector('.th').onclick = () => { $('#pvid').src = f.url; $('#pname').textContent = f.name; $('#player').hidden = false; $('#pvid').play().catch(() => {}); };
    el.querySelector('[data-a=folder]').onclick = () => tell('launch', { path: f.path, reveal: true });
    el.querySelector('[data-a=del]').onclick = async () => { const r = await call('delete', { path: f.path }); showFiles(r.files || []); toast('Moved to the Recycle Bin'); };
    el.querySelector('[data-a=ren]').onclick = async () => {
      const b = el.querySelector('b'); b.contentEditable = 'true'; b.focus(); getSelection().selectAllChildren(b);
      const done = async ok => { b.contentEditable = 'false'; b.onblur = b.onkeydown = null; const n = b.textContent.trim(); if (!ok || !n || n === f.name.replace(/\.(mp4|webm)$/, '')) { b.textContent = f.name.replace(/\.(mp4|webm)$/, ''); return; } const r = await call('rename', { path: f.path, name: n }); if (r.error) toast(r.error); showFiles(r.files || []); };
      b.onkeydown = e => { if (e.key === 'Enter') { e.preventDefault(); done(true); } if (e.key === 'Escape') done(false); };
      b.onblur = () => done(true);
    };
    box.append(el);
  }
}
$('#folder').onclick = () => tell('launch', {});
$('#pclose').onclick = () => { $('#pvid').pause(); $('#pvid').src = ''; $('#player').hidden = true; };
addEventListener('keydown', e => { if (e.key === 'Escape' && !$('#player').hidden) $('#pclose').click(); });
if (host) host.postMessage({ cmd: 'init' });
addEventListener('pointerdown', () => { if (R.ctx && R.ctx.state === 'suspended') R.ctx.resume(); });

// self-test (PT_RECTEST=1): records an animated test pattern through the normal path for 4 seconds
async function selfTest() {
  const c = document.createElement('canvas'); c.width = 1280; c.height = 720; const g = c.getContext('2d'); let f = 0;
  const draw = () => { g.fillStyle = `hsl(${f % 360},60%,40%)`; g.fillRect(0, 0, 1280, 720); g.fillStyle = '#fff'; g.font = 'bold 90px Segoe UI'; g.fillText('Recorder test ' + f, 80, 380); f += 2; if (R.display) requestAnimationFrame(draw); };
  R.display = c.captureStream(30); draw(); $('#cd').checked = false; $('#shrink').checked = false;
  await start(); await new Promise(r => setTimeout(r, 4000)); await stop();
  plog('selftest done');
}