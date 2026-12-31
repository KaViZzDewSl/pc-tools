// Fix: the page. The finding and fixing is done by the program (src\fix); this shows it and asks for it.
const $ = s => document.querySelector(s), esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);
const ICON = { check: '<path d="m5 12 5 5 9-10"/>', bang: '<path d="M12 5v9M12 19v.01"/>', dash: '<path d="M6 12h12"/>' }, svg = n => `<svg class="ic" viewBox="0 0 24 24" aria-hidden="true">${ICON[n]}</svg>`;
const host = window.chrome && window.chrome.webview; let n = 0; const wait = new Map();
const S = { page: 'home', scan: null, scanning: false, busy: false, done: {}, printers: null, net: null, netBusy: false, pc: null, pcBusy: false, pcDone: {}, again: false, tried: new Set() };

function call(cmd, args = {}, progress) { return new Promise(r => { const req = String(++n); wait.set(req, { r, progress }); host ? host.postMessage({ cmd, req, ...args }) : demo(cmd, args, req); }); }
const tell = (cmd, args = {}) => host && host.postMessage({ cmd, ...args });
function hear(m) {
  if (m.type === 'init') { $('#logo').src = m.icon || ''; $('#appname').textContent = m.name || 'Fix'; document.title = m.name || 'Fix'; if (m.primary) document.documentElement.style.setProperty('--p', m.primary); S.kit = m.kit; }
  if (m.type === 'progress') { const w = wait.get(m.forReq); if (w && w.progress) w.progress(m.text, m.part); }
  if (m.type === 'answer' || m.type === 'error') { const w = wait.get(m.req); if (w) { wait.delete(m.req); w.r(m.type === 'error' ? { error: m.message } : m.data || { error: 'No answer. Try again.' }); } }
  if (m.type === 'plugged') plugged();
}
if (host) host.addEventListener('message', e => hear(e.data));

let toastTimer; function toast(t) { $('#toastText').textContent = t; $('#toast').classList.add('show'); clearTimeout(toastTimer); toastTimer = setTimeout(() => $('#toast').classList.remove('show'), 3200); }
const plural = (k, w) => `${k} ${w}${k === 1 ? '' : 's'}`, mark = s => `<span class="st ${s === 'bad' ? 'fail' : s}" aria-hidden="true">${svg(s === 'ok' ? 'check' : s === 'info' ? 'dash' : 'bang')}</span>`;
const open = () => (S.scan?.findings || []).filter(f => !S.done[f.id]?.ok), real = () => open().filter(f => f.state !== 'info');
const skeleton = k => `<div class="cards">${'<div class="skel"><i></i><i></i></div>'.repeat(k)}</div>`;
const outcome = d => d ? `<div class="done ${d.ok ? 'good' : 'bad'}" role="status">${esc(d.message)}${d.link ? `<button class="hyperlink" data-link="${esc(d.link)}">Search for it</button>` : ''}</div>` : '';
const working = `<div class="now" role="status"><span class="caption">Starting</span><div class="bar"><i></i></div></div>`;

function draw() {
  document.querySelectorAll('#nav button').forEach(b => b.dataset.p === S.page ? b.setAttribute('aria-current', 'page') : b.removeAttribute('aria-current'));
  const c = real().length; $('#cHome').className = c ? 'badge' : ''; $('#cHome').textContent = c || ''; const p = (S.pc?.issues || []).filter(i => i.sev === 'fail' && !S.pcDone[i.title]?.ok).length; $('#cPc').className = p ? 'badge' : ''; $('#cPc').textContent = p || '';
  $('#page').innerHTML = `<div class="wrap">${({ home, printers, pc })[S.page]()}</div>`;
}
function row(f) {
  const d = S.done[f.id], now = S.busy === f.id;
  return `<div class="issue" data-row="${esc(f.id)}">${mark(d?.ok ? 'ok' : f.state)}<div class="txt"><span class="body-strong">${esc(f.name)}<span class="kind">${esc(f.kind)}</span></span><span class="caption">${d?.ok ? '' : `${esc(f.what)}. ${esc(f.why)}`}</span>
    ${!d?.ok && f.facts?.length ? `<ul class="facts">${f.facts.map(x => `<li>${esc(x)}</li>`).join('')}</ul>` : ''}${now ? working : outcome(d)}</div>
    ${d?.ok ? '' : `<button class="btn" data-fix="${esc(f.id)}" ${S.busy ? 'disabled' : ''}>${d ? 'Try again' : esc(f.label || 'Fix')}</button>`}</div>`;
}
function home() {
  const L = S.scan?.findings || [], left = real().length, fixable = open().filter(f => f.state !== 'info' && f.fix !== 'restart' && !S.done[f.id]);
  const line = S.scanning ? (S.scan ? 'Looking again' : 'Looking at every device and printer') : S.scan?.error ? '' : left ? `${plural(left, 'thing')} ${left === 1 ? 'needs' : 'need'} attention` : `${S.scan?.devices ?? 0} devices checked`;
  const head = `<div class="pagehead"><div><h1 class="title">Drivers and devices</h1><div class="caption" role="status">${line}</div></div><div class="actions head">
    <button class="btn ${fixable.length ? '' : 'accent'}" id="scan" ${S.scanning || S.busy ? 'disabled' : ''}>Scan again</button>${fixable.length ? `<button class="btn accent" id="all" ${S.busy || S.scanning ? 'disabled' : ''}>${S.busy ? 'Fixing' : fixable.length === 1 ? 'Fix it' : `Fix all ${fixable.length}`}</button>` : ''}</div></div>`;
  if (!S.scan) return head + skeleton(3);
  if (S.scan.error) return head + `<div class="infobar critical"><span class="ib-icon" aria-hidden="true">${svg('bang')}</span><div><span class="body-strong">The scan stopped</span>${esc(S.scan.error)}</div></div>`;
  const restart = Object.values(S.done).some(d => d.restart) ? `<div class="infobar"><span class="ib-icon" aria-hidden="true">${svg('bang')}</span><div><span class="body-strong">Restart to finish</span>A new driver starts working after a restart. <button class="hyperlink" id="restart">Restart now</button></div></div>` : '';
  if (!L.length) return head + `<div class="cards"><div class="allgood">${mark('ok')}<div><div class="subtitle">Every device has a working driver</div><div class="caption">Something still not right? Plug it in or turn it on, then scan again. Wi-Fi printers are under Printers.</div></div></div></div>`;
  return head + restart + `<div class="cards">${L.map(row).join('')}</div><p class="caption under">Drivers come from the company's own folder first, then from Microsoft's driver catalogue. Each one is checked against this exact device before it's installed.</p>`;
}
function printers() {
  const P = S.printers, N = S.net, state = s => s === 'Ready' ? 'ok' : s === 'Not plugged in' ? 'info' : 'warn';
  return `<div class="pagehead"><div><h1 class="title">Printers</h1><div class="caption">Find a Wi-Fi printer, add it and get its driver in one go</div></div><div class="actions head"><button class="btn accent" id="look" ${S.netBusy || S.busy ? 'disabled' : ''}>${S.netBusy ? 'Looking' : 'Find printers on this Wi-Fi'}</button></div></div>
    <div class="cards">${S.netBusy ? `<div class="issue" data-row="network"><div class="txt">${working}</div></div>` : N?.error ? `<div class="issue">${mark('bad')}<div class="txt"><span class="caption">${esc(N.error)}</span></div></div>` : N ? (N.found.length ? N.found.map(p => { const id = 'net:' + p.Ip, d = S.done[id], on = p.added || d?.ok; return `<div class="issue" data-row="${esc(id)}">${mark(on ? 'ok' : 'info')}<div class="txt"><span class="body-strong">${esc(p.Name)}</span><span class="caption">${esc(p.Ip)}${on ? '. On this PC' : p.Driverless ? '. Works without a download' : '. Needs its driver'}</span>${S.busy === id ? working : outcome(d)}</div>${on ? '' : `<button class="btn" data-fix="${esc(id)}" ${S.busy ? 'disabled' : ''}>${d ? 'Try again' : 'Add'}</button>`}</div>`; }).join('') : `<div class="issue">${mark('info')}<div class="txt"><span class="body-strong">No printers answered</span><span class="caption">Turn the printer on, connect it to the same Wi-Fi as this PC, then look again. If you know its address, type it below.</span></div></div>`) : ''}
      <form class="addrow" id="byip" ${S.netBusy || N ? '' : 'style="border-top:0"'}><label><span>Add by address</span><input class="textbox" id="ip" inputmode="decimal" autocomplete="off" placeholder="192.168.1.50"></label><button class="btn" ${S.busy || S.netBusy ? 'disabled' : ''}>Add</button></form>${ipRow()}</div>
    <h2 class="sectiontitle">On this PC</h2>${!P ? skeleton(2) : P.error ? `<div class="empty">${esc(P.error)}</div>` : P.printers.length ? `<div class="cards">${P.printers.map(q => { const id = 'queue:' + q.Name, d = S.done[id] || S.done['test:' + q.Name]; return `<div class="issue" data-row="${esc(id)}">${mark(state(q.State))}<div class="txt"><span class="body-strong">${esc(q.Name)}</span><span class="caption">${esc(q.State)}. ${q.Driver && q.Driver !== q.Name ? `Driver: ${esc(q.Driver)}` : ({ usb: 'USB', wsd: 'Wi-Fi', tcp: 'Network' })[q.Kind] || ''}</span>${S.busy === id ? working : outcome(d)}</div><div class="side">${['Driver missing', "Can't be reached"].includes(q.State) ? `<button class="btn" data-fix="${esc(id)}" ${S.busy ? 'disabled' : ''}>Fix</button>` : ''}${q.State === 'Ready' ? `<button class="btn" data-test="${esc(q.Name)}" ${S.busy ? 'disabled' : ''}>Print a test page</button>` : ''}</div></div>`; }).join('')}</div>` : '<div class="cards"><div class="empty">No printer is added to this PC yet.</div></div>'}
    <h2 class="sectiontitle">For the other PCs</h2><div class="cards"><div class="keep"><div class="txt"><span class="body-strong">Keep this PC's printer drivers</span><span class="caption">Copies them to the kit's drivers folder. Other PCs then get them even when Microsoft doesn't have them.</span>${outcome(S.done.keep)}</div><button class="btn" id="keep" ${S.busy ? 'disabled' : ''}>Keep them</button></div></div>`;
}
function ipRow() { const id = 'net:' + S.ip; return S.ip && !(S.net?.found || []).some(p => p.Ip === S.ip) && (S.busy === id || S.done[id]) ? `<div class="issue" data-row="${esc(id)}"><div class="txt"><span class="body-strong">${esc(S.ip)}</span>${S.busy === id ? working : outcome(S.done[id])}</div></div>` : ''; }
function pc() {
  const D = S.pc, head = `<div class="pagehead"><div><h1 class="title">Rest of the PC</h1><div class="caption" role="status">${S.pcBusy ? 'Checking memory, disk, updates, network, sound, security and crashes. Up to a few minutes on a slow PC' : D && !D.error ? (D.issues.length ? `${plural(D.issues.length, 'thing')} found, ${D.passed.length} fine` : 'Nothing wrong was found') : 'Memory, disk, updates, network, sound, security and crashes'}</div></div><div class="actions head"><button class="btn accent" id="check" ${S.pcBusy || S.busy ? 'disabled' : ''}>${D ? 'Check again' : 'Check this PC'}</button></div></div>`;
  if (S.pcBusy) return head + skeleton(4); if (!D) return head; if (D.error) return head + `<div class="infobar critical"><span class="ib-icon" aria-hidden="true">${svg('bang')}</span><div>${esc(D.error)}</div></div>`;
  const list = [].concat(D.issues || []); return head + (list.length ? `<div class="cards">${list.map((i, k) => { const d = S.pcDone[i.title]; return `<div class="issue">${mark(d?.ok ? 'ok' : i.sev === 'fail' ? 'bad' : i.sev)}<div class="txt"><span class="body-strong">${esc(i.title)}</span><span class="caption">${esc(i.detail)}</span>${d?.ok ? '' : `<ul class="steps">${[].concat(i.steps || []).map(s => `<li>${esc(s)}</li>`).join('')}</ul>`}
    ${i.choices ? `<div class="choices">${[].concat(i.choices).map(c => `<div><span>${esc(c.name)}</span>${S.pcDone[c.arg] ? `<span class="caption">${S.pcDone[c.arg].ok ? 'Off' : 'Not changed'}</span>` : `<button class="btn sm" data-off="${esc(c.arg)}" ${S.busy ? 'disabled' : ''}>Turn off</button>`}</div>`).join('')}</div>` : ''}${S.busy === 'pc' + k ? '<div class="done"><span class="spinner"></span> Working on it</div>' : outcome(d)}</div>${i.fix && !d?.ok && !i.fix.startsWith('check:') ? `<button class="btn" data-pc="${k}" ${S.busy ? 'disabled' : ''}>${esc(i.fixLabel || 'Fix')}</button>` : ''}</div>`; }).join('')}</div>` : '')
    + (D.passed?.length ? `<details class="passed"><summary>${D.passed.length} fine</summary><ul>${[].concat(D.passed).map(p => `<li>${svg('check')}<span>${esc(p.title)}</span></li>`).join('')}</ul></details>` : '');
}

// ---------------- doing things
function progress(id) { return (t, part) => { const r = [...document.querySelectorAll('[data-row]')].find(x => x.dataset.row === id); if (!r) return; const c = r.querySelector('.now .caption'), b = r.querySelector('.now .bar i'); if (c) c.textContent = t; if (b) b.style.transform = `scaleX(${Math.max(.03, Math.min(1, part || 0))})`; }; }
async function fix(id) { S.busy = id; delete S.done[id]; draw(); const d = await call('fix', { id }, progress(id)); S.done[id] = d.error ? { ok: false, message: d.error } : d; S.busy = false; draw(); return S.done[id]; }
async function fixAll(list) { let ok = 0; for (const f of list) if ((await fix(f.id)).ok) ok++; if (list.length > 1) toast(`${ok} of ${list.length} fixed`); after(); }
async function scan(quiet) {
  if (S.scanning || S.busy) { S.again = true; return; } S.scanning = true; if (!quiet) S.done = {}; draw();
  const old = S.scan?.findings || [], now = await call('scan'); S.scanning = false;
  // what was fixed stays on the list, ticked
  if (now.findings) { now.findings.forEach(f => { if (S.done[f.id]?.ok) delete S.done[f.id]; }); now.findings.push(...old.filter(f => S.done[f.id]?.ok && !now.findings.some(x => x.id === f.id))); } S.scan = now; if (S.page === 'printers') await loadPrinters(); draw(); after();
}
function after() { if (S.again && !S.busy && !S.scanning) { S.again = false; plugged(); } }
// something was plugged in or pulled out
async function plugged() {
  if (S.busy || S.scanning || S.netBusy) { S.again = true; return; } const before = new Set((S.scan?.findings || []).map(f => f.id)); await scan(true);
  const fresh = (S.scan.findings || []).filter(f => !before.has(f.id) && f.state === 'bad' && ['driver', 'usbprinter'].includes(f.fix) && !S.tried.has(f.id)); fresh.forEach(f => S.tried.add(f.id));   // each one once: a device that keeps failing doesn't loop
  if (fresh.length && $('#auto').checked) { toast(`New: ${fresh[0].name}`); if (S.page !== 'home') { S.page = 'home'; } await fixAll(fresh); scan(true); }
}
async function loadPrinters() { S.printers = await call('printers'); if (S.page === 'printers') { const ip = $('#ip')?.value, f = document.activeElement?.id === 'ip'; draw(); if (ip) $('#ip').value = ip; if (f) $('#ip').focus(); } }
async function look() { S.netBusy = true; draw(); S.net = await call('network', {}, progress('network')); S.netBusy = false; draw(); after(); }
async function checkPc() { S.pcBusy = true; S.pcDone = {}; draw(); S.pc = await call('doctor'); if (!S.pc.error) { S.pc.issues = [].concat(S.pc.issues || []); S.pc.passed = [].concat(S.pc.passed || []); } S.pcBusy = false; draw(); }
async function pcFix(i, k) { if (i.fix.startsWith('open:')) return tell('open', { tool: i.fix.slice(5) }); if (i.fix === 'restart') return restart(); S.busy = 'pc' + k; draw(); const d = await call('doctor', { fix: i.fix, arg: i.arg }); S.pcDone[i.title] = d.error ? { ok: false, message: d.error } : d; S.busy = false; draw(); }
function restart() { tell('restart'); toast('Restarting in 30 seconds. Save your work.'); }

document.addEventListener('click', async e => {
  const b = e.target.closest('button'); if (!b || b.disabled) return; const D = b.dataset;
  if (D.p) { S.page = D.p; draw(); $('#page').scrollTop = 0; if (D.p === 'printers' && !S.busy) loadPrinters(); return; }
  if (D.link) return tell('link', { url: D.link });
  if (D.fix) { const f = (S.scan?.findings || []).find(x => x.id === D.fix); if (f?.fix === 'restart') return restart(); const d = await fix(D.fix); if (S.page === 'printers') loadPrinters(); if (d.ok) scan(true); else after(); return; }
  if (D.test) { S.busy = 'queue:' + D.test; draw(); const d = await call('test', { id: D.test }); S.done['test:' + D.test] = d.error ? { ok: false, message: d.error } : d; S.busy = false; draw(); return; }
  if (D.pc) return pcFix(S.pc.issues[+D.pc], +D.pc);
  if (D.off) { S.busy = 'off'; draw(); const d = await call('doctor', { fix: 'startup', arg: D.off }); S.pcDone[D.off] = d; S.busy = false; draw(); return; }
  switch (b.id) { case 'scan': return scan(); case 'restart': return restart(); case 'look': return look(); case 'check': return checkPc();
    case 'all': return fixAll(open().filter(f => f.state !== 'info' && f.fix !== 'restart' && !S.done[f.id]));
    case 'keep': { S.busy = 'keep'; draw(); const d = await call('keep'); S.busy = false; if (!d.cancelled) S.done.keep = d.error ? { ok: false, message: d.error } : d; draw(); } }
});
document.addEventListener('submit', async e => { e.preventDefault(); const ip = $('#ip').value.trim(); if (!ip) return $('#ip').focus(); S.ip = ip; const d = await fix('net:' + ip); if (d.ok) loadPrinters(); else $('#ip').value = ip; });

// in a browser, without the program: made-up answers, to look at the page
function demo(cmd, a, req) {
  const good = location.hash === '#good', ans = (data, ms = 300) => setTimeout(() => hear({ type: 'answer', req, data }), ms);
  if (cmd === 'scan') return ans({ devices: 182, findings: good ? [] : [
    { id: 'dev:1', kind: 'Printer', name: 'EPSON L3250 Series', what: 'Driver missing', why: 'No driver is installed.', state: 'bad', fix: 'driver', label: 'Fix', facts: ['Epson', 'USBPRINT\\EPSONL3250_SeriesC41B'] },
    { id: 'dev:2', kind: 'Graphics', name: 'Microsoft Basic Display Adapter', what: 'Slow display driver', why: "Running on Windows' plain display driver, so it's slow and may not find a second screen.", state: 'warn', fix: 'driver', label: 'Fix', facts: ['NVIDIA', 'PCI\\VEN_10DE&DEV_1D16&SUBSYS_0A021028'] },
    { id: 'queue:LBP6030w', kind: 'Printer', name: 'LBP6030w/6018w', what: "Can't be reached", why: "Windows lost this Wi-Fi printer. It's off, on another network, or has a new address.", state: 'warn', fix: 'queue', label: 'Find it', facts: [] }] });
  if (cmd === 'fix') { const t = ['Looking for the driver', 'Downloading 2 of 6 MB', 'Installing the driver']; t.forEach((x, i) => setTimeout(() => hear({ type: 'progress', forReq: req, text: x, part: (i + 1) / 3 }), 250 * i + 50)); return ans(a.id === 'dev:2' ? { ok: false, message: 'No safe driver was found for this exact device. Get it from the maker, then scan again.', link: 'https://www.google.com/' } : { ok: true, message: 'Working. The driver came from Microsoft\'s catalogue.' }, 1000); }
  if (cmd === 'printers') return ans({ printers: [{ Name: 'POSPrinter POS80', Driver: 'POSPrinter POS80', State: 'Ready', Kind: 'usb' }, { Name: 'LBP6030w/6018w', Driver: 'Canon LBP6030/6040/6018L XPS', State: "Can't be reached", Kind: 'wsd' }] });
  if (cmd === 'network') return ans({ found: [{ Ip: '192.168.1.40', Name: 'HP LaserJet Pro M404dn', Driverless: true, added: false }, { Ip: '192.168.1.52', Name: 'Brother HL-L2350DW series', Driverless: false, added: true }] }, 600);
  if (cmd === 'doctor') return ans({ issues: [{ area: 'uptime', sev: 'warn', title: 'Not restarted for 14 days', detail: "Shut down doesn't fully restart Windows.", steps: ['Save your work, then restart.'], fix: 'restart', fixLabel: 'Restart now' }], passed: [{ title: 'The disk is healthy' }, { title: 'Virus protection is on' }] }, 500);
  ans({ ok: true, message: 'Done.' });
}
if (!host) hear({ type: 'init', name: 'Fix', icon: '../../brand/default/fix.png' });
tell('init'); scan();
