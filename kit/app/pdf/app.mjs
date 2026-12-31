// PDF - editor. pdf.js renders, pdf-lib writes. Edits live as overlay objects in "view space"
// (pdf.js viewport at scale 1 with the page's rotation) and are written into the PDF on save.
// Made by Yuwan Kavindu.
import * as pdfjsLib from './lib/pdf.min.mjs';
pdfjsLib.GlobalWorkerOptions.workerSrc = './lib/pdf.worker.min.mjs';
const { PDFDocument, StandardFonts, rgb, degrees, LineCapStyle, BlendMode } = window.PDFLib;

const $ = (s, r = document) => r.querySelector(s), $$ = (s, r = document) => [...r.querySelectorAll(s)];
const P = {
  home: 'M3 10.5 12 3l9 7.5V21h-6v-6H9v6H3z', open: 'M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z',
  save: 'M5 3h11l3 3v13a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M7 3v5h8V3 M7 21v-7h10v7', saveas: 'M12 3v12 M7 10l5 5 5-5 M5 21h14',
  print: 'M6 9V3h12v6 M6 18H4a1 1 0 0 1-1-1v-6a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v6a1 1 0 0 1-1 1h-2 M6 14h12v7H6z',
  undo: 'M9 14 4 9l5-5 M4 9h10.5a5.5 5.5 0 0 1 0 11H11', redo: 'M15 14l5-5-5-5 M20 9H9.5a5.5 5.5 0 0 0 0 11H13',
  search: 'M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14z M21 21l-4.35-4.35', minus: 'M5 12h14', plus: 'M12 5v14 M5 12h14',
  trash: 'M3 6h18 M8 6V4h8v2 M6 6l1 14a2 2 0 0 0 2 2h6a2 2 0 0 0 2-2l1-14 M10 11v6 M14 11v6',
  merge: 'M8 3h7l4 4v10a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M12.5 8v6 M9.5 11h6', blank: 'M6 3h8l4 4v12a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M14 3v4h4',
  rotate: 'M21 12a9 9 0 1 1-3-6.7L21 8 M21 3v5h-5', extract: 'M14 3h7v7 M10 14 21 3 M19 14v5a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2h5',
  select: 'M5 3l14 8-6 2-3 6z', edit: 'M4 6V4h12v2 M10 4v15 M7.5 19h5 M18 9v11 M16 9h4 M16 20h4', text: 'M5 6V4h14v2 M12 4v16 M9 20h6',
  hl: 'M15 5l4 4-8 8H7v-4z M4 21h16 M13 7l4 4', white: 'M7 21h10 M5.5 14.5l7-7a2 2 0 0 1 2.8 0l3.2 3.2a2 2 0 0 1 0 2.8L13 19H8.5l-3-3a1.1 1.1 0 0 1 0-1.5z',
  ink: 'M12 20h9 M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4z', rect: 'M4 5h16v14H4z', image: 'M4 4h16v16H4z M8.5 10a1.5 1.5 0 1 0 0-3 1.5 1.5 0 0 0 0 3z M20 15l-5-5L5 20',
  sign: 'M3 17c3-1 4-9 7-9 2 0-1 9 2 9 2 0 3-4 5-4 1 0 1 3 4 3 M3 21h18', date: 'M4 5h16v16H4z M4 10h16 M8 3v4 M16 3v4', check: 'M5 12l5 5 9-11',
  word: 'M6 3h8l4 4v12a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M7.5 11l1.5 6 3-5 3 5 1.5-6', images: 'M3 5h14v12H3z M7 21h14V9 M3 14l4-4 4 4',
  split: 'M6 9a3 3 0 1 0 0-6 3 3 0 0 0 0 6z M6 21a3 3 0 1 0 0-6 3 3 0 0 0 0 6z M20 4 8.1 15.9 M14.5 14.5 20 20 M8.1 8.1 12 12',
  txt: 'M6 3h8l4 4v12a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M8 12h8 M8 16h6 M8 8h3', grid: 'M4 4h7v7H4z M13 4h7v7h-7z M4 13h7v7H4z M13 13h7v7h-7z',
  x: 'M6 6l12 12 M18 6 6 18', convert: 'M4 7h13l-3-3 M20 17H7l3 3', pdf: 'M6 3h8l4 4v12a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M14 3v4h4 M8 13h8 M8 17h5'
};
const ic = n => `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="${P[n] || ''}"/></svg>`;
const fillIcons = (r = document) => $$('i[data-i]', r).forEach(i => { i.innerHTML = ic(i.dataset.i); });

// ---------------- host bridge (falls back to plain browser features for previews) ----------------
const host = window.chrome && window.chrome.webview;
const pending = new Map(); let reqN = 0;
function call(cmd, args = {}) {
  if (!host) return mock(cmd, args);
  return new Promise(res => { const req = 'r' + (++reqN); pending.set(req, res); host.postMessage({ cmd, req, ...args }); });
}
const tell = (cmd, args = {}) => host && host.postMessage({ cmd, ...args });
const plog = msg => tell('log', { msg: String(msg) });
addEventListener('error', e => plog('error: ' + e.message + ' @' + e.lineno));
addEventListener('unhandledrejection', e => plog('rejection: ' + (e.reason && (e.reason.stack || e.reason.message) || e.reason)));
if (host) host.addEventListener('message', e => {
  const m = e.data;
  if (m.req && pending.has(m.req)) { const r = pending.get(m.req); pending.delete(m.req); r(m); return; }
  if (m.type === 'init') onInit(m);
  else if (m.type === 'saveThenClose') save().then(ok => ok && tell('quit'));
  else if (m.type === 'error') toast(m.message);
});
async function mock(cmd, a) {
  if (cmd === 'open') return new Promise(res => {
    const inp = document.createElement('input'); inp.type = 'file'; inp.multiple = !!a.multi;
    inp.accept = a.kind === 'images' ? 'image/*' : a.kind === 'office' ? '.docx,.doc,.xlsx,.xls,.pptx,.ppt' : '.pdf';
    inp.onchange = () => res({ files: [...inp.files].map(f => ({ name: f.name, url: URL.createObjectURL(f), ext: '.' + f.name.split('.').pop().toLowerCase() })) });
    inp.click();
  });
  if (cmd === 'save' || cmd === 'saveTo') { const b = Uint8Array.from(atob(a.data), c => c.charCodeAt(0)); const l = document.createElement('a'); l.href = URL.createObjectURL(new Blob([b])); l.download = (a.name || 'document').replace(/\.[^.]+$/, '') + (a.ext || '.pdf'); l.click(); return { path: l.download, name: l.download }; }
  if (cmd === 'saveMany') { for (const f of a.files) await mock('save', { data: f.data, name: f.name, ext: '' }); return { path: 'Downloads', folder: true }; }
  if (cmd === 'convert') return { error: 'Conversions with Microsoft Office work in the installed app.' };
  return {};
}

// ---------------- helpers ----------------
const toB64 = u8 => { let s = ''; for (let i = 0; i < u8.length; i += 0x8000) s += String.fromCharCode.apply(null, u8.subarray(i, i + 0x8000)); return btoa(s); };
const hex2rgb = h => { const n = parseInt((h || '#000').slice(1), 16); return rgb(((n >> 16) & 255) / 255, ((n >> 8) & 255) / 255, (n & 255) / 255); };
const uid = () => Math.random().toString(36).slice(2, 10);
const sleep = ms => new Promise(r => setTimeout(r, ms));
const clamp = (v, a, b) => Math.max(a, Math.min(b, v));
let toastT;
function toast(msg, action) {
  const t = $('#toast'); t.innerHTML = ''; t.append(document.createTextNode(msg));
  if (action) { const b = document.createElement('button'); b.textContent = action.label; b.onclick = () => { action.run(); t.classList.remove('show'); }; t.append(b); }
  t.classList.add('show'); clearTimeout(toastT); toastT = setTimeout(() => t.classList.remove('show'), action ? 7000 : 3800);
}
function busy(msg) { $('#busyMsg').textContent = msg || 'Working...'; $('#busy').hidden = !msg; }
const FONT_CSS = { Helvetica: 'Arial, Helvetica, sans-serif', Times: '"Times New Roman", Times, serif', Courier: '"Courier New", Courier, monospace' };

// ---------------- state ----------------
const S = { tool: 'select', zoom: 1, fit: true, doc: null, sel: null, undo: [], redo: [], sigs: [], place: null, brand: {}, office: true, selPages: new Set(), cur: 0 };
const pageCache = new Map();   // "s:i" -> pdf.js page
const textCache = new Map();   // "s:i:rot" -> runs
function getPage(p) { const k = p.s + ':' + p.i; if (!pageCache.has(k)) pageCache.set(k, S.doc.sources[p.s].pdf.getPage(p.i + 1)); return pageCache.get(k); }
const rotOf = p => (p.base + p.rot) % 360;

// ---------------- init / branding ----------------
function onInit(m) {
  S.brand = m; S.office = m.office !== false;
  const c = m.colors || {}, r = document.documentElement.style;
  if (c.a) r.setProperty('--a', c.a); if (c.b) r.setProperty('--b', c.b); if (c.acc) r.setProperty('--acc', c.acc); if (m.primary) r.setProperty('--p', m.primary);
  setLogo(m); $('#appname').textContent = m.name; document.title = m.name;
  $('#heroIcon').src = m.icon; $('#heroTitle').textContent = m.name;
  if (m.file) openFiles([m.file]).then(() => m.test && selfTest());
}
if (!host) window.DGPDF = { S, onInit, getPage, sampleRun, build, openFiles, removeBackground: (...a) => removeBackground(...a), runsOf, editAt, setTool, addAnnot: (...a) => addAnnot(...a) };
// the header is light now: use the dark-text logo (logo.png next to logo-dark.png) and fall back to the white one on a dark chip
function setLogo(m) {
  const img = $('#logo'), brand = img.parentNode, onDark = () => { img.onerror = null; img.src = m.logo; brand.classList.add('dark'); };
  const light = m.logoLight || (m.logo && /logo-dark\.png/.test(m.logo) ? m.logo.replace('logo-dark.png', 'logo.png') : null);
  brand.classList.remove('dark');
  if (!light || m.logoOnDark) return onDark();
  img.onerror = onDark; img.src = light; if (m.company) img.alt = m.company;
}
if (!host) setTimeout(() => onInit({ name: 'PDF', logo: '../../brand/default/logo-dark.png', icon: '../../brand/default/pdf.png' }), 0);
// preview only (no WebView2 host): index.html#demo opens a made-up 3-page document so the editor can be looked at
if (!host && /demo/.test(location.hash)) setTimeout(async () => {
  const d = await PDFDocument.create(), f = await d.embedFont(StandardFonts.Helvetica), fb = await d.embedFont(StandardFonts.HelveticaBold), ink = rgb(.08, .09, .11), mute = rgb(.35, .37, .42);
  for (let n = 1; n <= 3; n++) {
    const pg = d.addPage([595.28, 841.89]);
    pg.drawText('PC Tools', { x: 56, y: 780, size: 11, font: fb, color: rgb(.17, .44, .82) });
    pg.drawText(n === 1 ? 'Office equipment request' : 'Section ' + n, { x: 56, y: 730, size: 24, font: fb, color: ink });
    pg.drawText('Reference REF-2026-0' + (40 + n) + '   -   2 December 2026', { x: 56, y: 706, size: 10, font: f, color: mute });
    pg.drawLine({ start: { x: 56, y: 690 }, end: { x: 539, y: 690 }, thickness: .6, color: rgb(.85, .86, .88) });
    const lines = ['Please arrange the items below for the new starter in the finance team.', 'All items go to the Colombo office, second floor, desk F-12.', '', '1.  Laptop, 16 GB memory, with charger and bag', '2.  27-inch monitor and HDMI cable', '3.  Keyboard and mouse', '4.  Headset for calls', '', 'Requested by: Nimal Perera', 'Approved by: ______________________'];
    lines.forEach((t, k) => t && pg.drawText(t, { x: 56, y: 660 - k * 20, size: 11.5, font: f, color: ink }));
    pg.drawRectangle({ x: 56, y: 330, width: 483, height: 90, borderColor: rgb(.85, .86, .88), borderWidth: .8 });
    pg.drawText('Notes', { x: 70, y: 398, size: 10, font: fb, color: mute });
    pg.drawText('Page ' + n + ' of 3', { x: 495, y: 40, size: 9, font: f, color: mute });
  }
  const bytes = await d.save();
  await openFiles([{ name: 'Equipment request.pdf', url: URL.createObjectURL(new Blob([bytes], { type: 'application/pdf' })) }]);
  if (/sign/.test(location.hash)) newSignature();
  if (/tool/.test(location.hash)) setTool('text');
}, 50);

// ---------------- tools ----------------
const TOOLS = [
  ['select', 'select', 'Select', 'Select, move and resize (V)'], ['edit', 'edit', 'Edit text', 'Click any text in the PDF to change it (E)'],
  ['text', 'text', 'Add text', 'Type anywhere on the page (T)'], '|',
  ['hl', 'hl', 'Highlight', 'Drag over text to highlight (H)'], ['white', 'white', 'Cover', 'White-out: hide something on the page (W)'],
  ['ink', 'ink', 'Draw', 'Draw freehand (D)'], ['rect', 'rect', 'Box', 'Draw a box (B)'], '|',
  ['sign', 'sign', 'Sign', 'Add your signature (S)'], ['image', 'image', 'Image', 'Add a picture or stamp'], ['date', 'date', 'Date', "Add today's date"], ['check', 'check', 'Tick', 'Add a tick mark']
];
$('#tools').innerHTML = TOOLS.map(t => t === '|' ? '<span class="sep"></span>' : `<button data-tool="${t[0]}" data-tip="${t[3]}">${ic(t[1])}<span>${t[2]}</span></button>`).join('');
$('#tools').addEventListener('click', e => { const b = e.target.closest('[data-tool]'); if (b) setTool(b.dataset.tool); });
const DEF = { text: { color: '#111111', size: 12 }, hl: { color: '#FFE14D' }, white: { color: '#FFFFFF' }, ink: { color: '#1A3E9A', width: 2 }, rect: { color: '#E5322D', width: 2 } };
function setTool(t) {
  if (t === 'sign') { sideTab('sign'); if (!S.sigs.length) return newSignature(); t = S.place ? 'place' : 'select'; if (t === 'select') toast('Pick a signature on the left, then click the page.'); }
  if (t === 'image') { $('#pickImage').click(); return; }
  if (t !== 'place') S.place = null;
  S.tool = t; select(null);
  $$('#tools [data-tool]').forEach(b => b.classList.toggle('on', b.dataset.tool === (t === 'place' ? 'sign' : t)));
  $$('.layer').forEach(l => l.className = 'layer t-' + t);
  $$('.sig').forEach(s => s.classList.toggle('on', S.place && s.dataset.id === S.place.id));
  showProps();
}
function showProps() {
  const a = S.sel && S.sel.a, t = a ? a.type : S.tool;
  const want = new Set();
  if (t === 'text' || t === 'date' || t === 'check' || t === 'edit') want.add('text').add('color');
  if (t === 'hl' || t === 'white') want.add('color');
  if (t === 'ink' || t === 'rect') want.add('color').add('width');
  if (a) want.add('sel');
  $$('.prop').forEach(p => p.classList.toggle('show', want.has(p.dataset.for)));
  const d = a || DEF[t === 'date' || t === 'check' || t === 'edit' ? 'text' : t] || {};
  if (d.color) $('#pColor').value = d.color;
  if (d.size) $('#pSize').value = Math.round(d.size * 10) / 10;
  if (d.width) $('#pWidth').value = d.width;
  $('#pFont').value = (a && a.font) || 'Helvetica';
  $('#pBold').classList.toggle('on', !!(a && a.bold));
}
function propChange(k, v) {
  const a = S.sel && S.sel.a;
  if (!a) { const key = S.tool === 'date' || S.tool === 'check' || S.tool === 'edit' ? 'text' : S.tool; if (DEF[key]) DEF[key][k] = v; return; }
  snap(); a[k] = v; drawAnnot(S.sel.p, a); dirty();
}
$('#pColor').addEventListener('input', e => propChange('color', e.target.value));
$('#pSize').addEventListener('change', e => propChange('size', clamp(+e.target.value || 12, 4, 200)));
$('#pWidth').addEventListener('input', e => propChange('width', +e.target.value));
$('#pFont').addEventListener('change', e => propChange('font', e.target.value));
$('#pBold').addEventListener('click', () => { const v = !$('#pBold').classList.contains('on'); $('#pBold').classList.toggle('on', v); propChange('bold', v); });
$('#pDelete').addEventListener('click', () => deleteSel());

// ---------------- opening ----------------
const fromB64 = b => { const s = atob(b), u = new Uint8Array(s.length); for (let i = 0; i < s.length; i++) u[i] = s.charCodeAt(i); return u; };
async function fetchBytes(f) { if (typeof f === 'object') { if (f.data) return fromB64(f.data); f = f.url; } return new Uint8Array(await (await fetch(f)).arrayBuffer()); }
async function loadPdf(bytes) {
  let password;
  for (;;) {
    try {
      const task = pdfjsLib.getDocument({ data: bytes.slice(), password, cMapUrl: './lib/cmaps/', cMapPacked: true, standardFontDataUrl: './lib/standard_fonts/', isEvalSupported: false });
      return await task.promise;
    } catch (e) {
      if (e && e.name === 'PasswordException') { password = await ask('This PDF is password-protected', 'Password', '', 'password'); if (password == null) throw new Error('cancelled'); continue; }
      throw e;
    }
  }
}
async function addSource(bytes) {
  const pdf = await loadPdf(bytes);
  let encrypted = false; try { encrypted = !!(await pdf.getMetadata()).info.IsEncrypted; } catch {}
  S.doc.sources.push({ bytes, pdf, encrypted });
  return S.doc.sources.length - 1;
}
async function pagesOf(s) {
  const src = S.doc.sources[s], out = [];
  for (let i = 0; i < src.pdf.numPages; i++) {
    const pg = await src.pdf.getPage(i + 1); pageCache.set(s + ':' + i, Promise.resolve(pg));
    const vp = pg.getViewport({ scale: 1 });
    out.push({ key: uid(), s, i, base: pg.rotate || 0, rot: 0, w: vp.width, h: vp.height, annots: [] });
  }
  return out;
}
async function openFiles(files) {
  if (!files || !files.length) return;
  const f = files[0];
  if (S.doc && S.doc.dirty && !(await confirmBox('Open another file?', 'Your changes to ' + S.doc.name + " haven't been saved.", 'Open without saving'))) return;
  busy('Opening ' + f.name);
  try {
    if (/\.(png|jpe?g|bmp|gif|webp)$/i.test(f.name)) { busy(); return imagesToPdf(files); }
    const bytes = await fetchBytes(f);
    pageCache.clear(); textCache.clear();
    S.doc = { name: f.name, path: f.path || null, sources: [], pages: [], form: {}, dirty: false };
    S.undo = []; S.redo = []; S.selPages.clear();
    await addSource(bytes);
    S.doc.pages = await pagesOf(0);
    for (const g of files.slice(1)) { const s = await addSource(await fetchBytes(g)); S.doc.pages.push(...await pagesOf(s)); S.doc.dirty = files.length > 1; }
    document.body.classList.remove('nodoc', 'showhome');
    S.fit = true; fitZoom(); layout(); renderThumbs(); buildForms(); updateTitle(); setTool('select');
    if (f.path) addRecent(f);
    if (S.doc.sources[0].encrypted) toast('This PDF is password-protected. You can read and print it; saving changes may not work.');
  } catch (e) { plog('open: ' + (e.stack || e)); if (e.message !== 'cancelled') toast("Couldn't open " + f.name + ': ' + e.message); }
  busy();
}
async function pickAndOpen(kind = 'pdf', multi = false) { const r = await call('open', { kind, multi }); if (r.files && r.files.length) await openFiles(r.files); return r.files || []; }

// drag & drop anywhere
let dragN = 0;
addEventListener('dragenter', e => { if (e.dataTransfer.types.includes('Files')) { dragN++; $('#drop').hidden = false; } });
addEventListener('dragleave', () => { if (--dragN <= 0) { dragN = 0; $('#drop').hidden = true; } });
addEventListener('dragover', e => e.preventDefault());
addEventListener('drop', e => {
  e.preventDefault(); dragN = 0; $('#drop').hidden = true;
  const fs = [...e.dataTransfer.files]; if (!fs.length) return;
  const items = fs.map(f => ({ name: f.name, url: URL.createObjectURL(f) }));
  if (S.doc && fs.every(f => /\.pdf$/i.test(f.name)) && e.target.closest('#side')) return appendPdfs(items);
  openFiles(items);
});

// ---------------- layout & rendering ----------------
const viewer = $('#viewer'), pagesEl = $('#pages');
function fitZoom() {
  if (!S.doc) return;
  const maxW = Math.max(...S.doc.pages.map(p => p.w), 100);
  S.zoom = clamp((viewer.clientWidth - 64) / maxW, 0.25, 2.5);
  if (S.zoom > 1.25) S.zoom = 1.25;
  $('#zoomVal').textContent = Math.round(S.zoom * 100) + '%';
}
const io = new IntersectionObserver(es => es.forEach(e => { if (e.isIntersecting) renderPage(e.target._p); }), { root: viewer, rootMargin: '900px 0px' });
function layout() {
  io.disconnect(); pagesEl.innerHTML = '';
  S.doc.pages.forEach((p, k) => {
    const el = document.createElement('div'); el.className = 'page'; el._p = p; p.el = el; p.rz = 0;
    el.style.width = p.w * S.zoom + 'px'; el.style.height = p.h * S.zoom + 'px';
    el.innerHTML = `<canvas class="base"></canvas><div class="layer t-${S.tool}"></div><span class="pnum">${k + 1}</span>`;
    pagesEl.append(el); io.observe(el);
    p.annots.forEach(a => drawAnnot(p, a));
  });
  if (S.find.q) drawFindHits();
}
async function renderPage(p) {
  if (!p.el || p.rz === S.zoom) return;
  p.rz = S.zoom;
  const pg = await getPage(p), dpr = devicePixelRatio || 1;
  const vp = pg.getViewport({ scale: S.zoom * dpr, rotation: rotOf(p) });
  const c = document.createElement('canvas'); c.className = 'base'; c.width = Math.floor(vp.width); c.height = Math.floor(vp.height);
  if (p.task) try { p.task.cancel(); } catch {}
  const src = S.doc.sources[p.s];
  p.task = pg.render({ canvasContext: c.getContext('2d'), viewport: vp, annotationMode: pdfjsLib.AnnotationMode.ENABLE_STORAGE, annotationStorage: src.pdf.annotationStorage });
  try { await p.task.promise; const old = $('canvas.base', p.el); old ? old.replaceWith(c) : p.el.prepend(c); }
  catch (e) { if (e && e.name !== 'RenderingCancelledException') console.warn(e); p.rz = 0; }
}
function setZoom(z, keep = true) {
  if (!S.doc) return;
  const ratio = viewer.scrollTop / Math.max(1, viewer.scrollHeight);
  S.zoom = clamp(z, 0.25, 4); S.fit = false; $('#zoomVal').textContent = Math.round(S.zoom * 100) + '%';
  S.doc.pages.forEach(p => { if (!p.el) return; p.el.style.width = p.w * S.zoom + 'px'; p.el.style.height = p.h * S.zoom + 'px'; p.rz = 0; p.annots.forEach(a => drawAnnot(p, a)); });
  if (S.find.q) drawFindHits();
  if (keep) viewer.scrollTop = ratio * viewer.scrollHeight;
  io.disconnect(); S.doc.pages.forEach(p => io.observe(p.el));
}
addEventListener('resize', () => { if (S.doc && S.fit) { fitZoom(); setZoom(S.zoom); S.fit = true; } });
viewer.addEventListener('wheel', e => { if (e.ctrlKey) { e.preventDefault(); setZoom(S.zoom * (e.deltaY < 0 ? 1.1 : 1 / 1.1)); } }, { passive: false });
viewer.addEventListener('scroll', () => {
  if (!S.doc) return;
  const mid = viewer.scrollTop + viewer.clientHeight / 3;
  let k = S.doc.pages.findIndex(p => p.el && p.el.offsetTop + p.el.offsetHeight > mid); if (k < 0) k = S.doc.pages.length - 1;
  if (k !== S.cur) { S.cur = k; $$('.thumb').forEach((t, i) => t.classList.toggle('cur', i === k)); const t = $$('.thumb')[k]; if (t) t.scrollIntoView({ block: 'nearest' }); }
});

// ---------------- annotations (overlay objects) ----------------
function drawAnnot(p, a) {
  if (!p.el) return;
  const z = S.zoom, layer = $('.layer', p.el);
  let el = a.el && a.el.isConnected && a.el.parentNode === layer ? a.el : null;
  if (!el) {
    el = document.createElement('div'); el.className = 'an ' + a.type; el._a = a; el._p = p; a.el = el; layer.append(el);
    if (a.type === 'text') {
      el.spellcheck = false;
      el.addEventListener('input', () => { a.text = el.innerText.replace(/\n$/, ''); measure(a); dirty(); });
      el.addEventListener('blur', () => {
        el.contentEditable = 'false';
        if (a.orig != null && a.text === a.orig) {   // clicked a line but changed nothing: put the page back as it was
          const pair = p.annots.find(x => x.id === a.pairId);
          p.annots = p.annots.filter(x => x !== a && x !== pair); a.el && a.el.remove(); pair && pair.el && pair.el.remove();
          if (S.undo.length === a.revert.undoLen + 1) S.undo.pop();
          if (S.sel && S.sel.a === a) select(null); dirty(a.revert.wasDirty); return;
        }
        delete a.orig;
        if (!a.text.trim()) removeAnnot(p, a, false); else drawAnnot(p, a);
      });
      el.addEventListener('dblclick', () => editText(a));
    }
    if (a.type === 'image') el.innerHTML = `<img src="${a.src}" alt="">`;
    el.insertAdjacentHTML('beforeend', '<span class="grip"></span>');
  }
  el.style.left = a.x * z + 'px'; el.style.top = a.y * z + 'px';
  if (a.type === 'text') {
    if (el.contentEditable !== 'true') { el.textContent = a.text; el.insertAdjacentHTML('beforeend', '<span class="grip" contenteditable="false"></span>'); }
    Object.assign(el.style, { fontFamily: FONT_CSS[a.font || 'Helvetica'], fontSize: a.size * z + 'px', color: a.color, fontWeight: a.bold ? 700 : 400, lineHeight: String(a.lh || 1.2), width: '', height: '' });
    requestAnimationFrame(() => measure(a));
    return;
  }
  el.style.width = a.w * z + 'px'; el.style.height = a.h * z + 'px';
  if (a.type === 'hl') Object.assign(el.style, { background: a.color, opacity: 0.4, mixBlendMode: 'multiply' });
  if (a.type === 'white') el.style.background = a.color;
  if (a.type === 'rect') el.style.border = `${a.width * z}px solid ${a.color}`;
  if (a.type === 'ink') {
    const pts = a.pts.map(([x, y]) => `${x * z},${y * z}`).join(' ');
    let svg = el.querySelector('svg'); if (!svg) { svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg'); el.prepend(svg); }
    svg.innerHTML = `<polyline points="${pts}" fill="none" stroke="${a.color}" stroke-width="${a.width * z}" stroke-linecap="round" stroke-linejoin="round"/>`;
  }
}
function measure(a) { if (a.el && a.type === 'text') { a.w = a.el.offsetWidth / S.zoom; a.h = a.el.offsetHeight / S.zoom; } }
function editText(a) {
  const el = a.el; if (!el) return;
  el.querySelectorAll('.grip').forEach(g => g.remove());
  el.contentEditable = 'true'; el.focus();
  const r = document.createRange(); r.selectNodeContents(el); const s = getSelection(); s.removeAllRanges(); s.addRange(r);
}
function addAnnot(p, a, sel = true) { snap(); a.id = uid(); p.annots.push(a); drawAnnot(p, a); dirty(); if (sel) select(p, a); return a; }
function removeAnnot(p, a, undoable = true) { if (undoable) snap(); p.annots = p.annots.filter(x => x !== a); if (a.el) a.el.remove(); if (S.sel && S.sel.a === a) select(null); dirty(); }
function deleteSel() { if (S.sel) removeAnnot(S.sel.p, S.sel.a); }
function select(p, a) {
  $$('.an.sel').forEach(e => e.classList.remove('sel'));
  S.sel = a ? { p, a } : null;
  if (a && a.el) a.el.classList.add('sel');
  showProps();
}

// pointer handling on page layers
pagesEl.addEventListener('pointerdown', async e => {
  const layer = e.target.closest('.layer'), pageEl = e.target.closest('.page'); if (!pageEl) return;
  const p = pageEl._p, z = S.zoom, r = pageEl.getBoundingClientRect();
  const pt = ev => [(ev.clientX - r.left) / z, (ev.clientY - r.top) / z];
  const [x, y] = pt(e);
  const anEl = e.target.closest('.an');
  if (anEl && (S.tool === 'select' || S.tool === 'edit' || S.tool === 'text')) {
    const a = anEl._a;
    if (anEl.contentEditable === 'true') return;   // typing
    select(p, a); e.preventDefault();
    const grip = e.target.classList.contains('grip'), sx = a.x, sy = a.y, sw = a.w, sh = a.h, ss = a.size, before = state(); let moved = false;
    const mv = ev => {
      const [nx, ny] = pt(ev), dx = nx - x, dy = ny - y; if (Math.abs(dx) + Math.abs(dy) > 0.5) moved = true;
      if (grip) {
        if (a.type === 'text') a.size = clamp(ss * (1 + dy / Math.max(sh, 5)), 4, 200);
        else if (a.type === 'image') { a.w = Math.max(10, sw + dx); a.h = a.w * sh / sw; }
        else if (a.type === 'ink') { const k = Math.max(10, sw + dx) / sw; a.pts = a.pts0.map(([px, py]) => [px * k, py * k]); a.w = sw * k; a.h = sh * k; }
        else { a.w = Math.max(4, sw + dx); a.h = Math.max(4, sh + dy); }
      } else { a.x = sx + dx; a.y = sy + dy; }
      drawAnnot(p, a);
    };
    if (a.type === 'ink') a.pts0 = a.pts.map(q => [...q]);
    const up = () => { removeEventListener('pointermove', mv); removeEventListener('pointerup', up); if (moved) { pushUndo(before); dirty(); showProps(); } };
    addEventListener('pointermove', mv); addEventListener('pointerup', up);
    return;
  }
  if (!layer) return;
  const t = S.tool;
  if (t === 'select') {
    select(null);
    e.preventDefault();
    if (runAt(await runsOf(p), x, y)) { hideHover(); return editAt(p, x, y); }
    return;
  }
  e.preventDefault();
  if (t === 'text' || t === 'date' || t === 'check') {
    const d = DEF.text, size = t === 'check' ? Math.max(d.size, 16) : d.size;
    const text = t === 'date' ? new Date().toLocaleDateString('en-GB') : t === 'check' ? '✓' : '';
    const a = addAnnot(p, { type: 'text', x, y: y - size * 0.6, text, size, color: d.color, font: $('#pFont').value, bold: $('#pBold').classList.contains('on') });
    if (t === 'text') setTimeout(() => editText(a), 0);
    return;
  }
  if (t === 'place' && S.place) {
    const img = await loadImg(S.place.url), w = S.place.kind === 'image' ? Math.min(240, img.width / 2) : 170, h = w * img.height / img.width;
    addAnnot(p, { type: 'image', x: x - w / 2, y: y - h / 2, w, h, src: S.place.url });
    S.place = null; setTool('select'); select(p, p.annots[p.annots.length - 1]);
    return;
  }
  if (t === 'edit') return editAt(p, x, y);
  if (t === 'hl' || t === 'white' || t === 'rect') {
    const box = document.createElement('div'); box.className = 'drawbox'; layer.append(box); let a = [x, y, 0, 0];
    const mv = ev => { const [nx, ny] = pt(ev); a = [Math.min(x, nx), Math.min(y, ny), Math.abs(nx - x), Math.abs(ny - y)]; Object.assign(box.style, { left: a[0] * z + 'px', top: a[1] * z + 'px', width: a[2] * z + 'px', height: a[3] * z + 'px' }); };
    const up = () => {
      removeEventListener('pointermove', mv); removeEventListener('pointerup', up); box.remove();
      if (a[2] < 3 && a[3] < 3) { if (t === 'hl') return highlightRunAt(p, x, y); return; }
      addAnnot(p, { type: t, x: a[0], y: a[1], w: a[2], h: a[3], color: DEF[t].color, width: DEF[t].width || 2 }, false);
    };
    addEventListener('pointermove', mv); addEventListener('pointerup', up);
    return;
  }
  if (t === 'ink') {
    const pts = [[x, y]], svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    Object.assign(svg.style, { position: 'absolute', inset: 0, width: '100%', height: '100%', pointerEvents: 'none', overflow: 'visible' }); layer.append(svg);
    const d = DEF.ink;
    const draw = () => svg.innerHTML = `<polyline points="${pts.map(q => q[0] * z + ',' + q[1] * z).join(' ')}" fill="none" stroke="${d.color}" stroke-width="${d.width * z}" stroke-linecap="round" stroke-linejoin="round"/>`;
    const mv = ev => { (ev.getCoalescedEvents ? ev.getCoalescedEvents() : [ev]).forEach(c => pts.push(pt(c))); draw(); };
    const up = () => {
      removeEventListener('pointermove', mv); removeEventListener('pointerup', up); svg.remove();
      if (pts.length < 2) return;
      const xs = pts.map(q => q[0]), ys = pts.map(q => q[1]), x0 = Math.min(...xs), y0 = Math.min(...ys);
      addAnnot(p, { type: 'ink', x: x0, y: y0, w: Math.max(1, Math.max(...xs) - x0), h: Math.max(1, Math.max(...ys) - y0), pts: simplify(pts).map(q => [q[0] - x0, q[1] - y0]), color: d.color, width: d.width }, false);
    };
    addEventListener('pointermove', mv); addEventListener('pointerup', up);
  }
});
// dashed box under the mouse over PDF text (Select and Edit text tools)
let hoverEl = null, hoverRaf = 0;
function hideHover() { if (hoverEl) { hoverEl.remove(); hoverEl = null; } }
pagesEl.addEventListener('pointermove', e => {
  if (hoverRaf || e.buttons) return;
  hoverRaf = requestAnimationFrame(async () => {
    hoverRaf = 0;
    const pageEl = e.target.closest && e.target.closest('.page'), layer = pageEl && pageEl.querySelector('.layer');
    if (!pageEl || !(S.tool === 'select' || S.tool === 'edit') || e.target.closest('.an')) { hideHover(); if (layer) layer.style.cursor = ''; return; }
    const p = pageEl._p, r0 = pageEl.getBoundingClientRect(), x = (e.clientX - r0.left) / S.zoom, y = (e.clientY - r0.top) / S.zoom;
    const r = runAt(await runsOf(p), x, y);
    if (!r) { hideHover(); layer.style.cursor = ''; return; }
    if (!hoverEl || hoverEl.parentNode !== layer) { hideHover(); hoverEl = document.createElement('div'); hoverEl.className = 'hover-run'; layer.append(hoverEl); }
    Object.assign(hoverEl.style, { left: (r.x - 2) * S.zoom + 'px', top: (r.base - r.size * 1.0) * S.zoom + 'px', width: (r.w + 4) * S.zoom + 'px', height: (r.last - r.base + r.size * 1.3) * S.zoom + 'px' });
    layer.style.cursor = 'text';
  });
});
pagesEl.addEventListener('pointerleave', hideHover);
function simplify(pts, tol = 0.35) { const out = [pts[0]]; for (const q of pts.slice(1)) { const l = out[out.length - 1]; if (Math.hypot(q[0] - l[0], q[1] - l[1]) > tol) out.push(q); } if (out.length === 1) out.push(pts[pts.length - 1]); return out; }

// ---------------- text in the PDF: runs, edit text, click-to-highlight ----------------
function runsOf(p) {
  const k = p.s + ':' + p.i + ':' + rotOf(p);
  if (!textCache.has(k)) textCache.set(k, readRuns(p).catch(e => { plog('runs: ' + e); textCache.delete(k); return []; }));
  return textCache.get(k);
}
// pages that are pictures (scans, 'print as image'): read the words with the OCR built into Windows
async function ocrItems(p) {
  if (!host) return [];
  toast('Reading the text on this page...');
  const pg = await getPage(p), k = 4, vp = pg.getViewport({ scale: k, rotation: rotOf(p) }), c = document.createElement('canvas');
  c.width = Math.floor(vp.width); c.height = Math.floor(vp.height); const g = c.getContext('2d'); g.fillStyle = '#fff'; g.fillRect(0, 0, c.width, c.height);
  await pg.render({ canvasContext: g, viewport: vp }).promise;
  const r = await call('ocr', { data: c.toDataURL('image/png').split(',')[1] }), res = r.result || {};
  if (res.error || r.error) { toast(res.error || r.error); return []; }
  const items = [];
  for (const l of res.lines || []) {
    const ws = l.words || []; if (!ws.length) continue;
    // word boxes hug the letters: with a descender (g j p q y) the box is about 0.93 of the font size, without one about 0.72 and it ends on the baseline
    const top = Math.min(...ws.map(w => w.y)), hm = Math.max(...ws.map(w => w.h)), desc = /[gjpqy,;()\[\]]/.test(l.text), caps = /[A-Zbdfhklt0-9]/.test(l.text);
    const size = hm / k / (desc ? 0.98 : caps ? 0.8 : 0.58), base = (desc ? top + hm * 0.77 : top + hm) / k;
    for (const w of ws) items.push({ str: w.t, x: w.x / k, base, w: w.w / k, size, font: 'Helvetica', bold: false, ocr: true });
  }
  plog('ocr page ' + (p.i + 1) + ': ' + items.length + ' words (' + res.lang + ')');
  $('#toast').classList.remove('show');
  return items;
}
async function readRuns(p) {
  const pg = await getPage(p), vp = pg.getViewport({ scale: 1, rotation: rotOf(p) }), tc = await pg.getTextContent();
  try { await pg.getOperatorList(); } catch {}   // loads the page's fonts so their real names (…-Bold) can be read
  const items = [];
  for (const it of tc.items) {
    if (!it.str || !it.str.trim()) continue;
    const m = pdfjsLib.Util.transform(vp.transform, it.transform), size = Math.hypot(m[2], m[3]);
    if (size < 1 || Math.abs(m[1]) > size * 0.05) continue;   // only text that reads left-to-right on screen
    const fam = (tc.styles[it.fontName] || {}).fontFamily || '';
    let bold = false; try { bold = /bold|black|heavy|semibold|demi/i.test(pg.commonObjs.get(it.fontName).name); } catch {}
    items.push({ str: it.str, x: m[4], base: m[5], w: it.width * (vp.scale || 1), size, font: /serif/i.test(fam) && !/sans/i.test(fam) ? 'Times' : /mono/i.test(fam) ? 'Courier' : 'Helvetica', bold });
  }
  if (items.length < 3) items.push(...await ocrItems(p));
  items.sort((a, b) => a.base - b.base || a.x - b.x);
  const runs = [];
  for (const it of items) {
    const r = runs.find(r => Math.abs(r.base - it.base) < r.size * 0.3 && it.x - (r.x + r.w) < r.size * 1.2 && it.x - (r.x + r.w) > -r.size * 0.5);
    if (r) { const gap = it.x - (r.x + r.w); r.str += ((gap > r.size * 0.15 || (it.ocr && gap > 0)) && !/\s$/.test(r.str) && !/^\s/.test(it.str) ? ' ' : '') + it.str; r.w = Math.max(r.w, it.x + it.w - r.x); r.items.push(it); }
    else runs.push({ ...it, items: [it] });
  }
  // lines that belong together (a 2-line table cell, a paragraph) become one block: same left edge, same size, close together
  runs.sort((a, b) => a.base - b.base || a.x - b.x);
  const blocks = [];
  for (const r of runs) {
    const b = blocks.find(b => b.font === r.font && Math.abs(b.x - r.x) < b.size * 0.7 && Math.abs(b.size - r.size) < b.size * 0.22
      && r.base - b.last > b.size * 0.95 && r.base - b.last < b.size * 1.8 && (b.lines.length < 2 || Math.abs((r.base - b.last) - b.step) < b.size * 0.25)
      && !runs.some(o => o !== r && !b.lines.includes(o) && o.base > b.last + 0.5 && o.base < r.base - 0.5 && o.x < r.x + r.w && o.x + o.w > r.x));
    if (b) { if (b.lines.length === 1) b.step = r.base - b.last; b.lines.push(r); b.last = r.base; b.str += '\n' + r.str; b.w = Math.max(b.x + b.w, r.x + r.w) - Math.min(b.x, r.x); b.x = Math.min(b.x, r.x); }
    else blocks.push({ ...r, lines: [r], last: r.base, step: 0 });
  }
  for (const b of blocks) b.lh = b.lines.length > 1 ? b.step / b.size : 1.2;
  return blocks;
}
// the block under the point; if none, the nearest one within about one letter height (so near-misses still work)
function runAt(runs, x, y) {
  const inside = runs.find(r => x >= r.x - 2 && x <= r.x + r.w + 2 && y >= r.base - r.size * 1.05 && y <= r.last + r.size * 0.35);
  if (inside) return inside;
  let best = null, bd = Infinity;
  for (const r of runs) {
    const dx = Math.max(r.x - x, 0, x - (r.x + r.w)), dy = Math.max(r.base - r.size - y, 0, y - (r.last + r.size * 0.35)), d = Math.hypot(dx, dy);
    if (d < r.size * 0.9 && d < bd) { bd = d; best = r; }
  }
  return best;
}
// one line inside a block (for highlighting and find)
const lineAt = (b, y) => b.lines.reduce((m, l) => Math.abs(l.base - b.size * 0.35 - y) < Math.abs(m.base - b.size * 0.35 - y) ? l : m, b.lines[0]);
// first baseline below the top of a text box, for a font size of 1 and a given line height (font ascent/descent)
const MET = { Helvetica: [0.905, 0.212], Times: [0.891, 0.216], Courier: [0.833, 0.300] };
const baseOf = (font, lh = 1.2) => { const [A, D] = MET[font || 'Helvetica'] || MET.Helvetica; return (lh - (A + D)) / 2 + A; };
// renders just this line of text at high resolution and reads its colours and stroke weight from the pixels
async function sampleRun(p, r) {
  const pg = await getPage(p), k = clamp(48 / r.size, 2, 10), vp = pg.getViewport({ scale: k, rotation: rotOf(p) });
  const X = Math.floor((r.x - 3) * k), Y = Math.floor((r.base - r.size * 1.1) * k), W = Math.ceil((r.w + 6) * k), H = Math.ceil(r.size * 1.5 * k);
  const c = document.createElement('canvas'); c.width = Math.max(1, W); c.height = Math.max(1, H);
  const g = c.getContext('2d', { willReadFrequently: true });
  try { await pg.render({ canvasContext: g, viewport: vp, transform: [1, 0, 0, 1, -X, -Y], annotationMode: pdfjsLib.AnnotationMode.DISABLE }).promise; } catch { return { bg: '#FFFFFF', ink: '#111111', bold: r.bold }; }
  const d = g.getImageData(0, 0, c.width, c.height).data, lum = i => 0.299 * d[i] + 0.587 * d[i + 1] + 0.114 * d[i + 2];
  const border = []; let dark = [17, 17, 17], dl = 999;
  for (let yy = 0; yy < c.height; yy++) for (let xx = 0; xx < c.width; xx++) {
    const i = (yy * c.width + xx) * 4, l = lum(i);
    if (yy < 2 || yy >= c.height - 2 || xx < 2 || xx >= c.width - 2) border.push([l, d[i], d[i + 1], d[i + 2]]);
    if (l < dl) { dl = l; dark = [d[i], d[i + 1], d[i + 2]]; }
  }
  border.sort((a, b) => b[0] - a[0]); const m = border[Math.floor(border.length * 0.3)] || [255, 255, 255, 255];
  // stem width: median length of dark runs across the letters' middle band, relative to the font size
  const mid = (m[0] + dl) / 2, widths = [], y0 = Math.floor(r.size * 0.55 * k), y1 = Math.floor(r.size * 0.95 * k);
  for (let yy = y0; yy < Math.min(c.height, y1); yy += 2) { let n = 0; for (let xx = 0; xx < c.width; xx++) { if (lum((yy * c.width + xx) * 4) < mid) n++; else if (n) { widths.push(n); n = 0; } } }
  // ink colour: a typical dark pixel, not the single darkest one (anti-aliasing and scans vary)
  const inks = []; for (let i = 0; i < d.length; i += 4 * 3) { const l = lum(i); if (l < dl + (mid - dl) * 0.5) inks.push([l, d[i], d[i + 1], d[i + 2]]); }
  inks.sort((a, b) => a[0] - b[0]); if (inks.length > 4) dark = inks[Math.floor(inks.length * 0.4)].slice(1);
  widths.sort((a, b) => a - b); const stem = widths.length ? widths[Math.floor(widths.length / 2)] / (r.size * k) : 0;
  const h = v => v.map(n => Math.round(n).toString(16).padStart(2, '0')).join('');
  return { bg: '#' + h(m.slice(1)), ink: '#' + h(dark), stem, bold: r.bold || stem > 0.135 };
}async function editAt(p, x, y) {
  const r = runAt(await runsOf(p), x, y);
  if (!r) { toast(S.doc.sources[p.s].pdf && textCache.size ? 'No text found there. Click right on a word, or use Cover and Add text.' : 'Click on a line of text to change it. To add new text, use Add text.'); return; }
  const col = await sampleRun(p, r.lines[0]), size = Math.round(r.size * 10) / 10, lh = Math.round(r.lh * 1000) / 1000;
  const wasDirty = S.doc.dirty, undoLen = S.undo.length;
  snap();
  const w = { id: uid(), type: 'white', x: r.x - 1.5, y: r.base - r.size * 0.98, w: r.w + 3, h: r.last - r.base + r.size * 1.25, color: col.bg, auto: true };
  const t = { id: uid(), type: 'text', x: r.x, y: r.base - size * baseOf(r.font, lh), text: r.str, size, lh, color: col.ink, font: r.font, bold: col.bold };
  t.orig = r.str; t.pairId = w.id; t.revert = { wasDirty, undoLen };
  p.annots.push(w, t); drawAnnot(p, w); drawAnnot(p, t); dirty(); select(p, t);
  setTimeout(() => editText(t), 0);
}
async function highlightRunAt(p, x, y) {
  const b = runAt(await runsOf(p), x, y); if (!b) return;
  const r = lineAt(b, y);
  addAnnot(p, { type: 'hl', x: r.x - 1, y: r.base - r.size * 0.95, w: r.w + 2, h: r.size * 1.2, color: DEF.hl.color }, false);
}

// ---------------- find ----------------
S.find = { q: '', hits: [], i: -1 };
let findT;
$('#findBox').addEventListener('input', e => { clearTimeout(findT); findT = setTimeout(() => runFind(e.target.value), 250); });
$('#findBox').addEventListener('keydown', e => { if (e.key === 'Enter') { e.preventDefault(); stepFind(e.shiftKey ? -1 : 1); } if (e.key === 'Escape') { e.target.value = ''; runFind(''); } });
async function runFind(q) {
  S.find = { q: q.trim().toLowerCase(), hits: [], i: -1 };
  if (S.find.q.length >= 2) for (const p of S.doc.pages) for (const r of (await runsOf(p)).flatMap(b => b.lines)) {
    const s = r.str.toLowerCase(); let i = s.indexOf(S.find.q);
    while (i >= 0) { const cw = r.w / Math.max(1, r.str.length); S.find.hits.push({ p, x: r.x + cw * i, y: r.base - r.size * 0.95, w: cw * S.find.q.length, h: r.size * 1.2 }); i = s.indexOf(S.find.q, i + 1); }
  }
  drawFindHits(); $('#findCount').textContent = S.find.q.length >= 2 ? (S.find.hits.length ? '' : '0') : '';
  if (S.find.hits.length) stepFind(1);
}
function drawFindHits() {
  $$('.findhit').forEach(e => e.remove());
  S.find.hits.forEach((h, k) => { if (!h.p.el) return; const d = document.createElement('div'); d.className = 'findhit' + (k === S.find.i ? ' cur' : ''); Object.assign(d.style, { left: h.x * S.zoom + 'px', top: h.y * S.zoom + 'px', width: h.w * S.zoom + 'px', height: h.h * S.zoom + 'px' }); $('.layer', h.p.el).append(d); h.el = d; });
}
function stepFind(dir) {
  const H = S.find.hits; if (!H.length) return;
  S.find.i = (S.find.i + dir + H.length) % H.length; drawFindHits();
  const h = H[S.find.i]; $('#findCount').textContent = `${S.find.i + 1}/${H.length}`;
  viewer.scrollTo({ top: h.p.el.offsetTop + h.y * S.zoom - viewer.clientHeight / 3, behavior: 'smooth' });
}

// ---------------- undo ----------------
function state() { return JSON.stringify({ pages: S.doc.pages.map(p => ({ key: p.key, s: p.s, i: p.i, base: p.base, rot: p.rot, w: p.w, h: p.h, annots: p.annots.map(({ el, pts0, pair, ...a }) => a) })), form: S.doc.form }); }
function pushUndo(st) { S.undo.push(st); if (S.undo.length > 60) S.undo.shift(); S.redo = []; }
function snap() { if (S.doc) pushUndo(state()); }
function restore(st) { const o = JSON.parse(st); S.doc.pages = o.pages; S.doc.form = o.form || {}; select(null); layout(); renderThumbs(); dirty(); }
function undo() { if (!S.undo.length) return; S.redo.push(state()); restore(S.undo.pop()); }
function redo() { if (!S.redo.length) return; S.undo.push(state()); restore(S.redo.pop()); }
function dirty(v = true) { if (!S.doc) return; S.doc.dirty = v; updateTitle(); tell('dirty', { value: v }); }
function updateTitle() { $('#docTitle').innerHTML = ''; if (!S.doc) return; $('#docTitle').append(document.createTextNode(S.doc.name)); if (S.doc.dirty) $('#docTitle').insertAdjacentHTML('beforeend', '<span class="dot" title="Not saved"></span>'); tell('title', { doc: S.doc.name }); }

// ---------------- thumbnails & page tools ----------------
const tio = new IntersectionObserver(es => es.forEach(async e => {
  if (!e.isIntersecting || e.target._done) return; e.target._done = true;
  const p = e.target._p, pg = await getPage(p), vp = pg.getViewport({ scale: 150 / p.w * (devicePixelRatio || 1), rotation: rotOf(p) }), c = $('canvas', e.target);
  c.width = vp.width; c.height = vp.height;
  try { await pg.render({ canvasContext: c.getContext('2d'), viewport: vp }).promise; } catch {}
}), { root: $('#panel-pages'), rootMargin: '400px 0px' });
function renderThumbs() {
  tio.disconnect(); const box = $('#thumbs'); box.innerHTML = '';
  S.doc.pages.forEach((p, k) => {
    const t = document.createElement('div'); t.className = 'thumb' + (S.selPages.has(p.key) ? ' sel' : '') + (k === S.cur ? ' cur' : ''); t._p = p; t.draggable = true;
    t.innerHTML = `<canvas style="aspect-ratio:${p.w}/${p.h}"></canvas><div class="n">${k + 1}</div><span class="ck">${ic('check')}</span>`;
    t.onclick = e => {
      if (e.target.closest('.ck') || e.ctrlKey) { S.selPages.has(p.key) ? S.selPages.delete(p.key) : S.selPages.add(p.key); t.classList.toggle('sel'); return; }
      viewer.scrollTo({ top: p.el.offsetTop - 16, behavior: 'smooth' });
    };
    t.ondragstart = e => { e.dataTransfer.setData('text/dg-page', String(k)); e.dataTransfer.effectAllowed = 'move'; };
    t.ondragover = e => { if (e.dataTransfer.types.includes('text/dg-page')) { e.preventDefault(); t.classList.add('dragover'); } };
    t.ondragleave = () => t.classList.remove('dragover');
    t.ondrop = e => { const from = +e.dataTransfer.getData('text/dg-page'); t.classList.remove('dragover'); if (isNaN(from) || from === k) return; e.preventDefault(); e.stopPropagation(); snap(); const [m] = S.doc.pages.splice(from, 1); S.doc.pages.splice(from < k ? k - 1 : k, 0, m); layout(); renderThumbs(); dirty(); };
    box.append(t); tio.observe(t);
  });
}
function selectedPages() { const s = S.doc.pages.filter(p => S.selPages.has(p.key)); return s.length ? s : [S.doc.pages[S.cur]]; }
function rotatePages(list) {
  snap();
  for (const p of list) {
    const W = p.w, H = p.h;
    p.annots.forEach(a => { const cx = a.x + (a.w || 0) / 2, cy = a.y + (a.h || 0) / 2; a.x = H - cy - (a.w || 0) / 2; a.y = cx - (a.h || 0) / 2; });
    p.rot = (p.rot + 90) % 360; p.w = H; p.h = W;
  }
  layout(); renderThumbs(); dirty();
}
async function appendPdfs(files, at) {
  busy('Adding pages');
  try {
    snap(); const add = [];
    for (const f of files) { const s = await addSource(f.bytes || await fetchBytes(f)); add.push(...await pagesOf(s)); }
    S.doc.pages.splice(at == null ? S.doc.pages.length : at, 0, ...add); layout(); renderThumbs(); dirty();
    toast(`Added ${add.length} page${add.length === 1 ? '' : 's'}`);
  } catch (e) { toast("Couldn't add: " + e.message); }
  busy();
}
async function blankPage() {
  const ref = S.doc.pages[S.cur] || { w: 595.28, h: 841.89 };
  const d = await PDFDocument.create(); d.addPage([ref.w, ref.h]);
  await appendPdfs([{ bytes: await d.save() }], S.cur + 1);
}

// ---------------- forms ----------------
async function buildForms() {
  const box = $('#formFields'); box.innerHTML = ''; S.fields = null;
  let objs = null; try { objs = await S.doc.sources[0].pdf.getFieldObjects(); } catch {}
  const names = objs ? Object.keys(objs).filter(n => objs[n].some(f => ['text', 'checkbox', 'radiobutton', 'combobox', 'listbox'].includes(f.type) && f.editable !== false)) : [];
  $('#formsTab').style.display = names.length ? '' : 'none';
  if (!names.length) return;
  S.fields = objs; sideTab('forms');
  box.insertAdjacentHTML('beforeend', `<p class="hint" style="margin-top:0">This PDF has ${names.length} form field${names.length > 1 ? 's' : ''}. Fill them in here; they show on the page as you type.</p>`);
  const storage = S.doc.sources[0].pdf.annotationStorage;
  const refresh = () => { S.doc.pages.filter(p => p.s === 0).forEach(p => { p.rz = 0; renderPage(p); }); dirty(); };
  for (const n of names) {
    const ws = objs[n], f = ws[0], label = n.replace(/[._]/g, ' ');
    if (f.type === 'text') {
      const l = document.createElement('label'); l.innerHTML = `<span></span><input type="text">`; l.firstChild.textContent = label;
      const i = l.querySelector('input'); i.value = S.doc.form[n] ?? f.value ?? '';
      i.oninput = () => { S.doc.form[n] = i.value; ws.forEach(w => storage.setValue(w.id, { value: i.value })); clearTimeout(i._t); i._t = setTimeout(refresh, 300); };
      box.append(l);
    } else if (f.type === 'checkbox') {
      const l = document.createElement('label'); l.className = 'chk'; l.innerHTML = '<input type="checkbox"><span></span>'; l.lastChild.textContent = label;
      const i = l.querySelector('input'); i.checked = S.doc.form[n] ?? (f.value && f.value !== 'Off');
      i.onchange = () => { S.doc.form[n] = i.checked; ws.forEach(w => storage.setValue(w.id, { value: i.checked })); refresh(); };
      box.append(l);
    } else if (f.type === 'radiobutton') {
      const g = document.createElement('div'); g.className = 'field'; g.innerHTML = '<span></span>'; g.firstChild.textContent = label;
      ws.forEach(w => { const l = document.createElement('label'); l.className = 'chk'; l.innerHTML = `<input type="radio" name="rf-${n}"><span></span>`; l.lastChild.textContent = w.buttonValue || w.exportValues || 'Option'; const i = l.querySelector('input'); i.checked = (S.doc.form[n] ?? f.value) === w.buttonValue; i.onchange = () => { S.doc.form[n] = w.buttonValue; ws.forEach(o => storage.setValue(o.id, { value: o === w })); refresh(); }; g.append(l); });
      box.append(g);
    } else {
      const l = document.createElement('label'); l.innerHTML = '<span></span><select></select>'; l.firstChild.textContent = label;
      const s = l.querySelector('select'); (f.items || []).forEach(o => { const op = document.createElement('option'); op.value = o.exportValue ?? o.displayValue; op.textContent = o.displayValue ?? o.exportValue; s.append(op); });
      s.value = S.doc.form[n] ?? f.value ?? ''; s.onchange = () => { S.doc.form[n] = s.value; ws.forEach(w => storage.setValue(w.id, { value: s.value })); refresh(); };
      box.append(l);
    }
  }
}
function fillForm(lib, values) {
  let form; try { form = lib.getForm(); } catch { return false; }
  let any = false;
  for (const [n, v] of Object.entries(values)) {
    try {
      const f = form.getField(n), t = f.constructor.name;
      if (t === 'PDFTextField') f.setText(String(v)); else if (t === 'PDFCheckBox') v ? f.check() : f.uncheck();
      else if (t === 'PDFRadioGroup') f.select(String(v)); else if (t === 'PDFDropdown' || t === 'PDFOptionList') f.select(String(v));
      any = true;
    } catch (e) { console.warn('field', n, e); }
  }
  return any;
}

// ---------------- building the PDF ----------------
const imgCache = new Map();
async function build(list = S.doc.pages) {
  const libs = [];
  const lib = async s => libs[s] || (libs[s] = await PDFDocument.load(S.doc.sources[s].bytes, { ignoreEncryption: true, updateMetadata: false }));
  const filled = Object.keys(S.doc.form || {}).length ? fillForm(await lib(0), S.doc.form) : false;
  const n0 = S.doc.sources[0].pdf.numPages;
  const identity = list === S.doc.pages && list.length === n0 && list.every((p, k) => p.s === 0 && p.i === k);
  let out, outPages;
  if (identity) { out = await lib(0); outPages = out.getPages(); }
  else {
    if (filled) try { (await lib(0)).getForm().flatten(); } catch {}
    out = await PDFDocument.create(); const bySrc = new Map();
    list.forEach((p, k) => { if (!bySrc.has(p.s)) bySrc.set(p.s, []); bySrc.get(p.s).push(k); });
    outPages = new Array(list.length);
    for (const [s, ks] of bySrc) { const copied = await out.copyPages(await lib(s), ks.map(k => list[k].i)); ks.forEach((k, j) => outPages[k] = copied[j]); }
    outPages.forEach(pg => out.addPage(pg));
  }
  const fonts = {}, font = async (f, b) => { const k = (f || 'Helvetica') + (b ? 'B' : ''); if (!fonts[k]) { const SF = { Helvetica: b ? StandardFonts.HelveticaBold : StandardFonts.Helvetica, Times: b ? StandardFonts.TimesRomanBold : StandardFonts.TimesRoman, Courier: b ? StandardFonts.CourierBold : StandardFonts.Courier }; fonts[k] = await out.embedFont(SF[f || 'Helvetica']); } return fonts[k]; };
  const pngs = new Map(), png = async url => { if (!pngs.has(url)) pngs.set(url, await out.embedPng(url)); return pngs.get(url); };
  for (let k = 0; k < list.length; k++) {
    const p = list[k], page = outPages[k], R = rotOf(p);
    page.setRotation(degrees(R));
    if (!p.annots.length) continue;
    const vp = (await getPage(p)).getViewport({ scale: 1, rotation: R });
    const T = (x, y) => vp.convertToPdfPoint(x, y);
    const [ox, oy] = T(0, 0), [ux, uy] = T(1, 0), ang = degrees(Math.atan2(uy - oy, ux - ox) * 180 / Math.PI);
    const at = (x, y) => { const [px, py] = T(x, y); return { x: px, y: py }; };
    for (const a of p.annots) {
      if (a.type === 'hl') page.drawRectangle({ ...at(a.x, a.y + a.h), width: a.w, height: a.h, rotate: ang, color: hex2rgb(a.color), opacity: 0.4, ...(BlendMode ? { blendMode: BlendMode.Multiply } : {}) });
      else if (a.type === 'white') page.drawRectangle({ ...at(a.x, a.y + a.h), width: a.w, height: a.h, rotate: ang, color: hex2rgb(a.color) });
      else if (a.type === 'rect') page.drawRectangle({ ...at(a.x + a.width / 2, a.y + a.h - a.width / 2), width: a.w - a.width, height: a.h - a.width, rotate: ang, borderColor: hex2rgb(a.color), borderWidth: a.width });
      else if (a.type === 'image') page.drawImage(await png(await toPng(a.src)), { ...at(a.x, a.y + a.h), width: a.w, height: a.h, rotate: ang });
      else if (a.type === 'ink') {
        for (let i = 1; i < a.pts.length; i++) page.drawLine({ start: at(a.x + a.pts[i - 1][0], a.y + a.pts[i - 1][1]), end: at(a.x + a.pts[i][0], a.y + a.pts[i][1]), thickness: a.width, color: hex2rgb(a.color), ...(LineCapStyle ? { lineCap: LineCapStyle.Round } : {}) });
      } else if (a.type === 'text' && a.text) {
        const f = await font(a.font, a.bold), lines = a.text.split('\n');
        let ok = true; try { lines.forEach(l => f.encodeText(l)); } catch { ok = false; }
        if (ok) lines.forEach((l, i) => page.drawText(l, { ...at(a.x, a.y + a.size * (baseOf(a.font, a.lh) + (a.lh || 1.2) * i)), size: a.size, font: f, color: hex2rgb(a.color), rotate: ang }));
        else { const url = textToPng(a); page.drawImage(await png(url), { ...at(a.x, a.y + a.h), width: a.w, height: a.h, rotate: ang }); }   // Sinhala, Tamil, emoji...: drawn as an image
      }
    }
  }
  out.setProducer(S.brand.name || 'PDF'); out.setModificationDate(new Date());
  return out.save();
}
function textToPng(a) {
  const k = 4, c = document.createElement('canvas'); c.width = Math.ceil(a.w * k); c.height = Math.ceil(a.h * k);
  const g = c.getContext('2d'); g.fillStyle = a.color; g.font = `${a.bold ? 'bold ' : ''}${a.size * k}px ${FONT_CSS[a.font || 'Helvetica']}`; g.textBaseline = 'alphabetic';
  a.text.split('\n').forEach((l, i) => g.fillText(l, 0, a.size * k * (baseOf(a.font, a.lh) + (a.lh || 1.2) * i)));
  return c.toDataURL('image/png');
}
async function toPng(url) { if (url.startsWith('data:image/png')) return url; const im = await loadImg(url), c = document.createElement('canvas'); c.width = im.width; c.height = im.height; c.getContext('2d').drawImage(im, 0, 0); return c.toDataURL('image/png'); }
const loadImg = url => new Promise((res, rej) => { const i = new Image(); i.onload = () => res(i); i.onerror = rej; i.src = url; });

async function save(as = false) {
  if (!S.doc) return false;
  if (document.activeElement && document.activeElement.isContentEditable) document.activeElement.blur();
  busy('Saving');
  try {
    const bytes = await build(), data = toB64(bytes);
    const r = (!as && S.doc.path && /\.pdf$/i.test(S.doc.path)) ? await call('saveTo', { path: S.doc.path, data }) : await call('save', { data, name: S.doc.name, ext: '.pdf' });
    busy();
    if (r.error) { toast("Couldn't save: " + r.error); return false; }
    if (!r.path) return false;
    if (!as || !S.doc.path) { S.doc.path = r.path; S.doc.name = r.name || S.doc.name; addRecent({ name: S.doc.name, path: r.path }); }
    dirty(false); toast('Saved ' + (r.name || ''), { label: 'Show in folder', run: () => tell('launch', { path: r.path, reveal: true }) });
    return true;
  } catch (e) { busy(); toast("Couldn't save: " + e.message); return false; }
}

// ---------------- print ----------------
async function print() {
  busy('Preparing to print');
  try {
    const pdf = await loadPdf(await build()), area = $('#printArea'); area.innerHTML = '';
    for (let i = 1; i <= pdf.numPages; i++) {
      const pg = await pdf.getPage(i), vp = pg.getViewport({ scale: 2 }), c = document.createElement('canvas'); c.width = vp.width; c.height = vp.height;
      await pg.render({ canvasContext: c.getContext('2d'), viewport: vp }).promise;
      const im = new Image(); im.src = c.toDataURL('image/jpeg', 0.92); area.append(im);
    }
    await Promise.all($$('img', area).map(i => i.decode().catch(() => {})));
    busy(); window.print(); area.innerHTML = '';
  } catch (e) { busy(); toast("Couldn't print: " + e.message); }
}

// ---------------- conversions & page tools ----------------
async function ensureDoc(why) { if (S.doc) return true; toast('Choose a PDF to ' + why); return (await pickAndOpen('pdf')).length > 0; }
async function pdfToWord() {
  if (!(await ensureDoc('turn into a Word document'))) return;
  if (!S.office) return toast('PDF to Word needs Microsoft Word on this PC.');
  busy('Converting to Word (this can take a minute)');
  const r = await call('convert', { to: 'docx', ext: '.pdf', name: S.doc.name, data: toB64(await build()) }); busy();
  if (r.error) return toast(r.error);
  if (r.path) toast('Saved ' + r.name, { label: 'Open in Word', run: () => tell('launch', { path: r.path }) });
}
async function officeToPdf() {
  const r = await call('open', { kind: 'office', multi: false }); const f = (r.files || [])[0]; if (!f) return;
  busy('Making a PDF from ' + f.name);
  const c = await call('convert', { to: 'pdf', path: f.path, url: f.url, ext: f.ext, name: f.name, data: host ? undefined : '' }); busy();
  if (c.error) return toast(c.error);
  if (c.path) { await openFiles([{ name: c.name, path: c.path, data: c.data }]); toast('Saved ' + c.name); }
}
async function imagesToPdf(files) {
  if (!files) { const r = await call('open', { kind: 'images', multi: true }); files = r.files || []; } if (!files.length) return;
  busy('Making a PDF from ' + files.length + ' image' + (files.length > 1 ? 's' : ''));
  try {
    const d = await PDFDocument.create();
    for (const f of files) {
      const im = await loadImg(f.url), max = 2400, k = Math.min(1, max / Math.max(im.width, im.height)), c = document.createElement('canvas');
      c.width = Math.round(im.width * k); c.height = Math.round(im.height * k); const g = c.getContext('2d'); g.fillStyle = '#fff'; g.fillRect(0, 0, c.width, c.height); g.drawImage(im, 0, 0, c.width, c.height);
      const jpg = await d.embedJpg(c.toDataURL('image/jpeg', 0.9)), land = c.width > c.height, [W, H] = land ? [841.89, 595.28] : [595.28, 841.89], m = 24;
      const s = Math.min((W - 2 * m) / c.width, (H - 2 * m) / c.height), w = c.width * s, h = c.height * s, pg = d.addPage([W, H]);
      pg.drawImage(jpg, { x: (W - w) / 2, y: (H - h) / 2, width: w, height: h });
    }
    const bytes = await d.save(), name = files.length === 1 ? files[0].name.replace(/\.[^.]+$/, '') + '.pdf' : 'Images.pdf';
    busy(); await openFiles([{ name, url: URL.createObjectURL(new Blob([bytes], { type: 'application/pdf' })) }]); dirty(true);
    toast('Done. Save it with Ctrl+S.');
  } catch (e) { busy(); toast("Couldn't make the PDF: " + e.message); }
}
async function mergePdfs() {
  const r = await call('open', { kind: 'pdf', multi: true }); const fs = r.files || []; if (!fs.length) return;
  if (!S.doc) { await openFiles(fs); if (fs.length > 1) { S.doc.name = 'Combined.pdf'; S.doc.path = null; dirty(true); } return; }
  appendPdfs(fs);
}
async function extractPages(list, name) {
  busy('Making the new PDF');
  try { const data = toB64(await build(list)); busy(); const r = await call('save', { data, name, ext: '.pdf' }); if (r.path) toast('Saved ' + r.name, { label: 'Open', run: () => tell('launch', { path: r.path }) }); }
  catch (e) { busy(); toast(e.message); }
}
async function splitPdf() {
  if (!(await ensureDoc('split'))) return;
  const n = S.doc.pages.length, base = S.doc.name.replace(/\.pdf$/i, '');
  const v = await formBox('Split PDF', `<div class="field"><span>How?</span>
    <label class="choice"><input type="radio" name="sp" value="each" checked> Every page as its own PDF (${n} files)</label>
    <label class="choice"><input type="radio" name="sp" value="ranges"> By page ranges, one file each</label>
    <input class="txt" id="spR" placeholder="e.g. 1-3, 4-6, 7" style="margin-top:6px"></div>`, 'Split', b => ({ mode: $('input[name=sp]:checked', b).value, ranges: $('#spR', b).value }));
  if (!v) return;
  let groups = [];
  if (v.mode === 'each') groups = S.doc.pages.map((p, k) => [k]);
  else for (const part of v.ranges.split(/[,;]+/)) { const m = part.trim().match(/^(\d+)\s*(?:-\s*(\d+))?$/); if (!m) continue; const a = clamp(+m[1], 1, n), b = clamp(+(m[2] || m[1]), 1, n); const g = []; for (let i = Math.min(a, b); i <= Math.max(a, b); i++) g.push(i - 1); groups.push(g); }
  if (!groups.length) return toast('Type the page ranges, e.g. 1-3, 4-6');
  busy('Splitting');
  try {
    const files = [];
    for (const g of groups) files.push({ name: `${base} - ${g.length > 1 ? 'pages ' + (g[0] + 1) + '-' + (g[g.length - 1] + 1) : 'page ' + (g[0] + 1)}.pdf`, data: toB64(await build(g.map(k => S.doc.pages[k]))) });
    busy(); const r = await call('saveMany', { files }); if (r.path) toast(`Saved ${files.length} files`, { label: 'Open folder', run: () => tell('launch', { path: r.path }) });
  } catch (e) { busy(); toast(e.message); }
}
async function pdfToImages() {
  if (!(await ensureDoc('turn into pictures'))) return;
  busy('Making pictures');
  try {
    const pdf = await loadPdf(await build()), base = S.doc.name.replace(/\.pdf$/i, ''), files = [];
    for (let i = 1; i <= pdf.numPages; i++) {
      busy(`Making pictures (${i} of ${pdf.numPages})`);
      const pg = await pdf.getPage(i), vp = pg.getViewport({ scale: 200 / 72 }), c = document.createElement('canvas'); c.width = vp.width; c.height = vp.height;
      const g = c.getContext('2d'); g.fillStyle = '#fff'; g.fillRect(0, 0, c.width, c.height); await pg.render({ canvasContext: g, viewport: vp }).promise;
      files.push({ name: `${base} - page ${i}.png`, data: c.toDataURL('image/png').split(',')[1] });
    }
    busy(); const r = await call('saveMany', { files }); if (r.path) toast(`Saved ${files.length} pictures`, { label: 'Open folder', run: () => tell('launch', { path: r.path }) });
  } catch (e) { busy(); toast(e.message); }
}
async function pdfToText() {
  if (!(await ensureDoc('copy the text from'))) return;
  const parts = [];
  for (const [k, p] of S.doc.pages.entries()) { const pg = await getPage(p), tc = await pg.getTextContent(); parts.push(`--- Page ${k + 1} ---\n` + tc.items.map(i => i.str + (i.hasEOL ? '\n' : '')).join('')); }
  const data = toB64(new TextEncoder().encode('﻿' + parts.join('\n\n')));
  const r = await call('save', { data, name: S.doc.name.replace(/\.pdf$/i, ''), ext: '.txt' }); if (r.path) toast('Saved ' + r.name, { label: 'Open', run: () => tell('launch', { path: r.path }) });
}

// ---------------- signatures ----------------
try { S.sigs = JSON.parse(localStorage.getItem('pt-pdf-signatures') || '[]'); } catch { S.sigs = []; }
const saveSigs = () => { try { localStorage.setItem('pt-pdf-signatures', JSON.stringify(S.sigs)); } catch { toast("Couldn't keep the signature for next time (storage full)."); } };
function renderSigs() {
  $('#sigList').innerHTML = S.sigs.length ? '' : '<p class="hint">No signatures yet.</p>';
  S.sigs.forEach(s => {
    const d = document.createElement('div'); d.className = 'sig' + (S.place && S.place.id === s.id ? ' on' : ''); d.dataset.id = s.id;
    d.innerHTML = `<img src="${s.url}" alt="signature"><button class="x" data-tip="Delete">${ic('trash')}</button>`;
    d.onclick = e => {
      if (e.target.closest('.x')) { S.sigs = S.sigs.filter(x => x !== s); saveSigs(); renderSigs(); return; }
      S.place = { id: s.id, url: s.url, kind: 'sig' }; setTool('place'); toast('Click on the page where the signature goes.');
    };
    $('#sigList').append(d);
  });
}
renderSigs();
function trimCanvas(c, pad = 10) {
  const g = c.getContext('2d', { willReadFrequently: true }), d = g.getImageData(0, 0, c.width, c.height).data;
  let x0 = c.width, y0 = c.height, x1 = -1, y1 = -1;
  for (let y = 0; y < c.height; y++) for (let x = 0; x < c.width; x++) if (d[(y * c.width + x) * 4 + 3] > 20) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
  if (x1 < 0) return null;
  x0 = Math.max(0, x0 - pad); y0 = Math.max(0, y0 - pad); x1 = Math.min(c.width - 1, x1 + pad); y1 = Math.min(c.height - 1, y1 + pad);
  const o = document.createElement('canvas'); o.width = x1 - x0 + 1; o.height = y1 - y0 + 1; o.getContext('2d').drawImage(c, -x0, -y0); return o;
}
// photo of a signature on paper -> transparent PNG: estimate the paper's light level across the photo (handles shadows),
// make paper transparent and ink solid, drop specks, pick one ink colour, crop.
function removeBackground(img, strength = 0.5, ink = 'auto') {
  const k = Math.min(1, 1800 / Math.max(img.width, img.height)), w = Math.round(img.width * k), h = Math.round(img.height * k);
  const c = document.createElement('canvas'); c.width = w; c.height = h; const g = c.getContext('2d', { willReadFrequently: true }); g.drawImage(img, 0, 0, w, h);
  const id = g.getImageData(0, 0, w, h), d = id.data, N = w * h, L = new Float32Array(N);
  for (let i = 0; i < N; i++) L[i] = 0.299 * d[i * 4] + 0.587 * d[i * 4 + 1] + 0.114 * d[i * 4 + 2];
  // paper level: bright value per block (90th percentile), smoothed, then bilinear
  const B = Math.max(10, Math.round(Math.max(w, h) / 36)), bw = Math.ceil(w / B), bh = Math.ceil(h / B), grid = new Float32Array(bw * bh);
  for (let by = 0; by < bh; by++) for (let bx = 0; bx < bw; bx++) {
    const v = []; for (let y = by * B; y < Math.min(h, by * B + B); y += 2) for (let x = bx * B; x < Math.min(w, bx * B + B); x += 2) v.push(L[y * w + x]);
    v.sort((a, b) => a - b); grid[by * bw + bx] = v[Math.floor(v.length * 0.9)] || 255;
  }
  const g2 = new Float32Array(bw * bh);
  for (let by = 0; by < bh; by++) for (let bx = 0; bx < bw; bx++) { let m = 0; for (let dy = -1; dy <= 1; dy++) for (let dx = -1; dx <= 1; dx++) { const yy = clamp(by + dy, 0, bh - 1), xx = clamp(bx + dx, 0, bw - 1); m = Math.max(m, grid[yy * bw + xx]); } g2[by * bw + bx] = m; }
  const g3 = new Float32Array(bw * bh);
  for (let by = 0; by < bh; by++) for (let bx = 0; bx < bw; bx++) { let s = 0, n = 0; for (let dy = -1; dy <= 1; dy++) for (let dx = -1; dx <= 1; dx++) { const yy = by + dy, xx = bx + dx; if (yy < 0 || xx < 0 || yy >= bh || xx >= bw) continue; s += g2[yy * bw + xx]; n++; } g3[by * bw + bx] = s / n; }
  const bg = (x, y) => { const fx = clamp(x / B - 0.5, 0, bw - 1), fy = clamp(y / B - 0.5, 0, bh - 1), x0 = Math.floor(fx), y0 = Math.floor(fy), x1 = Math.min(bw - 1, x0 + 1), y1 = Math.min(bh - 1, y0 + 1), tx = fx - x0, ty = fy - y0;
    return (g3[y0 * bw + x0] * (1 - tx) + g3[y0 * bw + x1] * tx) * (1 - ty) + (g3[y1 * bw + x0] * (1 - tx) + g3[y1 * bw + x1] * tx) * ty; };
  const hi = 0.93 - 0.13 * strength, lo = hi - 0.32, A = new Float32Array(N);
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { const i = y * w + x, n = L[i] / Math.max(40, bg(x, y)); A[i] = clamp((hi - n) / (hi - lo), 0, 1); }
  // remove specks (small blobs)
  const lab = new Int32Array(N).fill(-1), minArea = Math.max(8, N * 0.00004 * (1 + 2 * strength)), stack = [];
  for (let s = 0; s < N; s++) {
    if (A[s] < 0.25 || lab[s] !== -1) continue;
    const comp = []; stack.push(s); lab[s] = s;
    while (stack.length) { const i = stack.pop(); comp.push(i); const x = i % w, y = (i / w) | 0;
      for (const j of [x > 0 ? i - 1 : -1, x < w - 1 ? i + 1 : -1, y > 0 ? i - w : -1, y < h - 1 ? i + w : -1]) if (j >= 0 && lab[j] === -1 && A[j] >= 0.25) { lab[j] = s; stack.push(j); } }
    if (comp.length < minArea) comp.forEach(i => { A[i] = 0; });
  }
  for (let i = 0; i < N; i++) if (A[i] < 0.25 && A[i] > 0) { const x = i % w, y = (i / w) | 0; let near = false; for (const j of [i - 1, i + 1, i - w, i + w]) if (j >= 0 && j < N && A[j] >= 0.25) near = true; if (!near) A[i] = 0; }
  // ink colour
  let col = ink === 'black' ? [20, 20, 24] : ink === 'blue' ? [24, 52, 150] : null;
  if (!col) { let r = 0, gg = 0, b = 0, n = 0; for (let i = 0; i < N; i++) if (A[i] > 0.85) { r += d[i * 4]; gg += d[i * 4 + 1]; b += d[i * 4 + 2]; n++; }
    col = n ? [r / n, gg / n, b / n] : [20, 20, 24];
    const mx = Math.max(...col), mn = Math.min(...col), sat = mx - mn;   // deepen: photos make ink look grey
    col = sat > 25 ? col.map(v => clamp((v - mn) * 1.5 + mn * 0.55, 0, 255)) : col.map(v => v * 0.45); }
  for (let i = 0; i < N; i++) { d[i * 4] = col[0]; d[i * 4 + 1] = col[1]; d[i * 4 + 2] = col[2]; d[i * 4 + 3] = Math.round(Math.pow(A[i], 0.8) * 255); }
  g.putImageData(id, 0, 0);
  return trimCanvas(c, 14) || c;
}
const hasFont = f => { const g = document.createElement('canvas').getContext('2d'), w = fb => { g.font = `72px "${f}", ${fb}`; return g.measureText('Signature Wg').width; }, m = fb => { g.font = `72px ${fb}`; return g.measureText('Signature Wg').width; }; return w('monospace') !== m('monospace') || w('serif') !== m('serif'); };
const SIG_FONTS = ['Segoe Script', 'Ink Free', 'Lucida Handwriting', 'Brush Script MT', 'Segoe Print', 'Freestyle Script', 'Edwardian Script ITC', 'Mistral'].filter(f => f === 'Segoe Script' || hasFont(f)).slice(0, 6);
function newSignature() {
  const name = S.brand.user && S.brand.user !== 'User' ? S.brand.user : '';
  openModal(`<header><h2>New signature</h2><button data-x>${ic('x')}</button></header><div class="body">
    <div class="seg"><button data-m="draw" class="on">Draw</button><button data-m="type">Type</button><button data-m="photo">From a photo</button></div>
    <div data-pane="draw"><canvas class="pad" id="sigPad"></canvas>
      <div class="row"><label>Colour</label><button class="swatch on" data-c="#16181D" style="background:#16181D"></button><button class="swatch" data-c="#1A3E9A" style="background:#1A3E9A"></button><button class="swatch" data-c="#0B6B3A" style="background:#0B6B3A"></button>
      <span style="flex:1"></span><button class="ghost" id="padClear">Clear</button></div></div>
    <div data-pane="type" hidden><input class="txt" id="sigName" placeholder="Your name" value=""><div class="fonts" id="sigFonts"></div></div>
    <div data-pane="photo" hidden>
      <div class="checker" id="photoOut"><div style="text-align:center;color:var(--mute)"><p>Sign on white paper, take a photo, and choose it here.<br>The background is removed automatically.</p><button class="primary" id="photoPick">Choose photo</button></div></div>
      <div class="row" id="photoCtl" hidden><label>Clean-up <input type="range" id="phStr" min="0" max="1" step="0.05" value="0.5"></label>
        <label>Ink</label><button class="swatch on" data-ink="auto" style="background:conic-gradient(#16181D 0 50%,#1A3E9A 0)" title="As in the photo"></button><button class="swatch" data-ink="black" style="background:#16181D"></button><button class="swatch" data-ink="blue" style="background:#1A3E9A"></button>
        <span style="flex:1"></span><button class="ghost" id="photoPick2">Another photo</button></div>
    </div></div>
    <div class="foot"><button class="ghost" data-x>Cancel</button><button class="primary" id="sigSave">Save signature</button></div>`);
  const box = $('#modalBox'); let mode = 'draw', color = '#16181D', font = SIG_FONTS[0], photo = null, photoInk = 'auto', photoOut = null;
  $$('.seg button', box).forEach(b => b.onclick = () => { mode = b.dataset.m; $$('.seg button', box).forEach(x => x.classList.toggle('on', x === b)); $$('[data-pane]', box).forEach(p => p.hidden = p.dataset.pane !== mode); if (mode === 'type') $('#sigName').focus(); });
  // draw
  const pad = $('#sigPad'), dpr = devicePixelRatio || 1; pad.width = pad.clientWidth * dpr; pad.height = pad.clientHeight * dpr;
  const pg = pad.getContext('2d'); pg.lineCap = pg.lineJoin = 'round'; let strokes = 0, last = null, mid = null;
  pad.onpointerdown = e => { pad.setPointerCapture(e.pointerId); const r = pad.getBoundingClientRect(); last = [(e.clientX - r.left) * dpr, (e.clientY - r.top) * dpr]; mid = last; strokes++; };
  pad.onpointermove = e => {
    if (!last) return; const r = pad.getBoundingClientRect();
    for (const ev of (e.getCoalescedEvents ? e.getCoalescedEvents() : [e])) {
      const q = [(ev.clientX - r.left) * dpr, (ev.clientY - r.top) * dpr], m = [(last[0] + q[0]) / 2, (last[1] + q[1]) / 2];
      pg.strokeStyle = color; pg.lineWidth = (ev.pressure && ev.pointerType === 'pen' ? 1.5 + ev.pressure * 3.5 : 3.2) * dpr;
      pg.beginPath(); pg.moveTo(mid[0], mid[1]); pg.quadraticCurveTo(last[0], last[1], m[0], m[1]); pg.stroke(); last = q; mid = m;
    }
  };
  pad.onpointerup = () => { last = null; };
  $('#padClear').onclick = () => { pg.clearRect(0, 0, pad.width, pad.height); strokes = 0; };
  $$('[data-c]', box).forEach(b => b.onclick = () => { color = b.dataset.c; $$('[data-c]', box).forEach(x => x.classList.toggle('on', x === b)); });
  // type
  const nameIn = $('#sigName'); nameIn.value = name;
  const drawFonts = () => { $('#sigFonts').innerHTML = SIG_FONTS.map(f => `<button data-f="${f}" class="${f === font ? 'on' : ''}" style="font-family:'${f}';color:${color}"></button>`).join(''); $$('#sigFonts button').forEach(b => { b.textContent = nameIn.value || 'Your name'; b.onclick = () => { font = b.dataset.f; drawFonts(); }; }); };
  nameIn.oninput = drawFonts; drawFonts();
  // photo
  const runPhoto = () => { if (!photo) return; photoOut = removeBackground(photo, +$('#phStr').value, photoInk); const o = $('#photoOut'); o.innerHTML = ''; o.append(photoOut); $('#photoCtl').hidden = false; };
  const pickPhoto = () => { const i = document.createElement('input'); i.type = 'file'; i.accept = 'image/*'; i.onchange = async () => { if (!i.files[0]) return; $('#photoOut').innerHTML = '<div class="spin"></div>'; photo = await loadImg(URL.createObjectURL(i.files[0])); setTimeout(runPhoto, 30); }; i.click(); };
  $('#photoPick').onclick = pickPhoto; $('#photoPick2').onclick = pickPhoto;
  let phT; $('#phStr').oninput = () => { clearTimeout(phT); phT = setTimeout(runPhoto, 120); };
  $$('[data-ink]', box).forEach(b => b.onclick = () => { photoInk = b.dataset.ink; $$('[data-ink]', box).forEach(x => x.classList.toggle('on', x === b)); runPhoto(); });
  $('#sigSave').onclick = () => {
    let out = null;
    if (mode === 'draw') { if (!strokes) return toast('Draw your signature first.'); out = trimCanvas(pad, 12); }
    if (mode === 'type') { const t = nameIn.value.trim(); if (!t) return toast('Type your name first.'); const c = document.createElement('canvas'); c.width = 1600; c.height = 360; const g = c.getContext('2d'); g.font = `150px "${font}"`; g.fillStyle = color; g.textBaseline = 'middle'; g.fillText(t, 40, 190); out = trimCanvas(c, 16); }
    if (mode === 'photo') { if (!photoOut) return toast('Choose a photo of your signature first.'); out = photoOut; }
    if (!out) return;
    const k = Math.min(1, 900 / out.width), c = document.createElement('canvas'); c.width = Math.round(out.width * k); c.height = Math.round(out.height * k); c.getContext('2d').drawImage(out, 0, 0, c.width, c.height);
    const s = { id: uid(), url: c.toDataURL('image/png') }; S.sigs.unshift(s); saveSigs(); renderSigs(); closeModal();
    if (S.doc) { S.place = { id: s.id, url: s.url, kind: 'sig' }; setTool('place'); toast('Click on the page where the signature goes.'); }
  };
}
$('#pickImage').addEventListener('change', async e => {
  const f = e.target.files[0]; e.target.value = ''; if (!f) return;
  const im = await loadImg(URL.createObjectURL(f)), k = Math.min(1, 2000 / Math.max(im.width, im.height)), c = document.createElement('canvas');
  c.width = Math.round(im.width * k); c.height = Math.round(im.height * k); c.getContext('2d').drawImage(im, 0, 0, c.width, c.height);
  S.place = { id: 'img', url: c.toDataURL('image/png'), kind: 'image' }; setTool('place'); toast('Click on the page where the picture goes.');
});

// ---------------- dialogs ----------------
function openModal(html) { $('#modalBox').innerHTML = html; $('#modal').hidden = false; $$('[data-x]', $('#modalBox')).forEach(b => b.onclick = closeModal); }
function closeModal() { $('#modal').hidden = true; $('#modalBox').innerHTML = ''; }
function formBox(title, body, ok, read) {
  return new Promise(res => {
    openModal(`<header><h2></h2><button data-x>${ic('x')}</button></header><div class="body">${body}</div><div class="foot"><button class="ghost" data-x>Cancel</button><button class="primary" id="fbOk"></button></div>`);
    $('#modalBox h2').textContent = title; $('#fbOk').textContent = ok;
    $$('[data-x]', $('#modalBox')).forEach(b => b.onclick = () => { closeModal(); res(null); });
    $('#fbOk').onclick = () => { const v = read($('#modalBox')); closeModal(); res(v); };
  });
}
const ask = (title, label, value = '', type = 'text') => formBox(title, `<div class="field"><span>${label}</span><input class="txt" id="askIn" type="${type}"></div>`, 'OK', b => $('#askIn', b).value).then(v => v);
const esc = s => String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
const confirmBox = (title, msg, ok) => formBox(title, `<p style="margin:0;color:var(--mute)">${esc(msg)}</p>`, ok, () => true).then(v => !!v);

// ---------------- side tabs, home, buttons, keys ----------------
function sideTab(t) { $$('.tabs button').forEach(b => b.classList.toggle('on', b.dataset.tab === t)); $$('.panel').forEach(p => p.classList.toggle('on', p.id === 'panel-' + t)); }
$$('.tabs button').forEach(b => b.onclick = () => sideTab(b.dataset.tab));
const HOME = [
  ['open', 'open', 'Open a PDF', 'Read, zoom, search and print', '#2C6FD0', () => pickAndOpen()],
  ['edit', 'edit', 'Edit PDF', 'Change text, add text, pictures and boxes', '#7A4DDB', async () => { if (S.doc || (await pickAndOpen()).length) { document.body.classList.remove('showhome'); setTool('edit'); } }],
  ['sign', 'sign', 'Fill & sign', 'Sign with a drawing, your typed name or a photo', '#0E8A5F', async () => { if (S.doc || (await pickAndOpen()).length) { document.body.classList.remove('showhome'); setTool('sign'); } }],
  ['word', 'word', 'PDF to Word', 'Turn a PDF into an editable Word file', '#2B579A', pdfToWord],
  ['convert', 'convert', 'Word, Excel, PowerPoint to PDF', 'Make a PDF from an Office file', '#D24726', officeToPdf],
  ['images', 'images', 'Pictures to PDF', 'Photos or scans into one PDF', '#E08A00', () => imagesToPdf()],
  ['merge', 'merge', 'Combine PDFs', 'Join several PDFs into one', '#0B8CA8', mergePdfs],
  ['split', 'split', 'Split PDF', 'Every page, or page ranges, as separate files', '#C2185B', splitPdf],
  ['grid', 'grid', 'Organise pages', 'Reorder, rotate, delete, add pages', '#5C6BC0', async () => { if (S.doc || (await pickAndOpen()).length) { document.body.classList.remove('showhome'); sideTab('pages'); } }],
  ['image', 'image', 'PDF to pictures', 'Save each page as a PNG picture', '#00897B', pdfToImages],
  ['txt', 'txt', 'PDF to text', 'Copy all the text out of a PDF', '#546E7A', pdfToText]
];
$('#toolGrid').innerHTML = HOME.map((h, k) => `<button class="card" data-h="${k}"><span class="ic" style="background:${h[4]}">${ic(h[1])}</span><span><b>${h[2]}</b><span>${h[3]}</span></span></button>`).join('');
$('#toolGrid').onclick = e => { const b = e.target.closest('[data-h]'); if (b) HOME[+b.dataset.h][5](); };
function addRecent(f) { if (!f.path) return; let r = []; try { r = JSON.parse(localStorage.getItem('pt-pdf-recent') || '[]'); } catch {} r = [{ name: f.name, path: f.path, t: Date.now() }, ...r.filter(x => x.path !== f.path)].slice(0, 8); try { localStorage.setItem('pt-pdf-recent', JSON.stringify(r)); } catch {} showRecent(); }
function showRecent() {
  let r = []; try { r = JSON.parse(localStorage.getItem('pt-pdf-recent') || '[]'); } catch {}
  $('#recentWrap').hidden = !r.length; $('#recent').innerHTML = '';
  r.forEach(f => { const b = document.createElement('button'); b.innerHTML = `${ic('pdf')}<span><span></span><small></small></span>`; b.querySelector('span span').textContent = f.name; b.querySelector('small').textContent = f.path; b.onclick = async () => { const x = await call('openPath', { path: f.path }); if (x.error || !x.file) return toast("That file isn't there any more."); openFiles([x.file]); }; $('#recent').append(b); });
}
showRecent();
const ACT = {
  home: () => { if (S.doc) document.body.classList.toggle('showhome'); }, open: () => pickAndOpen(), save: () => save(), saveas: () => save(true), print,
  undo, redo, zoomin: () => setZoom(S.zoom * 1.2), zoomout: () => setZoom(S.zoom / 1.2), fit: () => { S.fit = true; fitZoom(); setZoom(S.zoom); S.fit = true; },
  addpdf: async () => { const r = await call('open', { kind: 'pdf', multi: true }); if (r.files && r.files.length) appendPdfs(r.files); },
  blank: blankPage, rotsel: () => rotatePages(selectedPages()),
  delsel: () => { const l = selectedPages(); if (l.length >= S.doc.pages.length) return toast("A PDF needs at least one page."); snap(); S.doc.pages = S.doc.pages.filter(p => !l.includes(p)); S.selPages.clear(); layout(); renderThumbs(); dirty(); },
  extract: () => extractPages(selectedPages(), S.doc.name.replace(/\.pdf$/i, '') + ' (pages)'), newsig: newSignature
};
document.addEventListener('click', e => { const b = e.target.closest('[data-act]'); if (b && ACT[b.dataset.act]) ACT[b.dataset.act](); });
document.addEventListener('keydown', e => {
  const typing = e.target.isContentEditable || /INPUT|SELECT|TEXTAREA/.test(e.target.tagName);
  const k = e.key.toLowerCase();
  if (e.ctrlKey && k === 'o') { e.preventDefault(); pickAndOpen(); }
  else if (e.ctrlKey && k === 's') { e.preventDefault(); save(e.shiftKey); }
  else if (e.ctrlKey && k === 'p') { e.preventDefault(); if (S.doc) print(); }
  else if (e.ctrlKey && k === 'f') { e.preventDefault(); $('#findBox').focus(); $('#findBox').select(); }
  else if (typing) { if (e.key === 'Escape') e.target.blur(); return; }
  else if (e.ctrlKey && k === 'z') { e.preventDefault(); undo(); }
  else if (e.ctrlKey && (k === 'y' || (e.shiftKey && k === 'z'))) { e.preventDefault(); redo(); }
  else if (e.ctrlKey && (k === '=' || k === '+')) { e.preventDefault(); setZoom(S.zoom * 1.2); }
  else if (e.ctrlKey && k === '-') { e.preventDefault(); setZoom(S.zoom / 1.2); }
  else if ((e.key === 'Delete' || e.key === 'Backspace') && S.sel) { e.preventDefault(); deleteSel(); }
  else if (e.key === 'Escape') { if (!$('#modal').hidden) closeModal(); else setTool('select'); }
  else if (S.doc && !e.ctrlKey) { const map = { v: 'select', e: 'edit', t: 'text', h: 'hl', w: 'white', d: 'ink', b: 'rect', s: 'sign' }; if (map[k]) setTool(map[k]); }
});
// tooltips
const tip = document.createElement('div'); tip.id = 'tip'; tip.hidden = true; document.body.append(tip);
document.addEventListener('mouseover', e => { const t = e.target.closest('[data-tip]'); if (!t) { tip.hidden = true; return; } tip.textContent = t.dataset.tip; tip.hidden = false; const r = t.getBoundingClientRect(); tip.style.left = clamp(r.left + r.width / 2 - tip.offsetWidth / 2, 6, innerWidth - tip.offsetWidth - 6) + 'px'; tip.style.top = (r.bottom + 8 > innerHeight - 30 ? r.top - 30 : r.bottom + 8) + 'px'; });
fillIcons();
if (host) host.postMessage({ cmd: 'init' });

// DGL_PDFTEST=1: reads page 1 (OCR if it's a picture) and edits the second line, for checking without clicks
async function selfTest() {
  const p = S.doc.pages[0], runs = await runsOf(p);
  plog('selftest runs: ' + runs.length + '\n' + runs.map(r => `${r.x.toFixed(0)},${r.base.toFixed(0)} s${r.size.toFixed(1)} L${r.lines.length} [${r.str.replace(/\n/g, ' / ')}]`).join('\n'));
  const r = runs.find(r => /chini/i.test(r.str)) || runs[1]; if (!r) return;
  p.el.scrollIntoView(); await sleep(500);
  viewer.scrollTop = p.el.offsetTop + r.base * S.zoom - 200; await sleep(800);
  await editAt(p, r.x + 2, r.base - r.size * 0.4); await sleep(300);
  const a = S.sel && S.sel.a; if (a) { a.text = 'EDITED ' + a.text; document.activeElement.blur(); }
  plog('selftest edited: ' + (a && a.text) + ' bold=' + (a && a.bold) + ' size=' + (a && a.size));
  const r2 = runs.find(r => r.lines.length > 1 && /Earlier months: 4 \(Oct/.test(r.str));   // second edit in a row, a 2-line block
  if (r2) { await editAt(p, r2.x + 2, r2.base - r2.size * 0.4); await sleep(300); const b = S.sel && S.sel.a; if (b) { b.text = b.text.replace('4 (Oct 1', '5 (Nov 2, Oct 1'); document.activeElement.blur(); }
    plog('selftest edited 2: ' + (b && JSON.stringify(b.text)) + ' lh=' + (b && b.lh) + ' annots=' + p.annots.length + ' undo=' + S.undo.length); }
}