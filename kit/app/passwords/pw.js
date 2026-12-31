// Passwords - app screens (v2: flat, Inter, line icons). Passwords stay in the host (C#) and are only fetched to show, copy or edit one.
// Made by Yuwan Kavindu.
'use strict';
const $ = s => document.querySelector(s), $$ = s => [...document.querySelectorAll(s)];
const host = window.chrome && window.chrome.webview;
const pending = new Map(); let reqN = 0;
const call = (cmd, a = {}) => host ? new Promise(res => { const req = 'r' + (++reqN); pending.set(req, res); host.postMessage({ cmd, req, ...a }); }) : mock(cmd, a);
const tell = (cmd, a = {}) => host ? host.postMessage({ cmd, ...a }) : mock(cmd, a);
const plog = m => host && host.postMessage({ cmd: 'log', msg: String(m) });
addEventListener('error', e => plog('error: ' + e.message + ' @' + e.lineno));
addEventListener('unhandledrejection', e => plog('rejection: ' + (e.reason && (e.reason.stack || e.reason.message) || e.reason)));
if (host) host.addEventListener('message', e => {
  const m = e.data;
  if (m.req && pending.has(m.req)) { const r = pending.get(m.req); pending.delete(m.req); r(m); return; }
  if (m.type === 'init') onInit(m);
  else if (m.type === 'locked') showLock();
  else if (m.type === 'newEntry') { if (S.open) editEntry(null, { url: m.url, title: m.title }); else S.afterUnlock = () => editEntry(null, { url: m.url, title: m.title }); }
});

const esc = s => String(s == null ? '' : s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
// line icons (24px grid, stroke drawn by .ic in pw.css)
const G = {
  copy: '<rect x="9" y="9" width="11" height="11" rx="2"/><path d="M5 15H4a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1h10a1 1 0 0 1 1 1v1"/>',
  view: '<path d="M2 12s3.6-7 10-7 10 7 10 7-3.6 7-10 7S2 12 2 12Z"/><circle cx="12" cy="12" r="3"/>',
  hide: '<path d="M10.6 5.1A10 10 0 0 1 12 5c6.4 0 10 7 10 7a17 17 0 0 1-2.2 3.1M6.6 6.6C3.7 8.4 2 12 2 12s3.6 7 10 7a9.7 9.7 0 0 0 5.4-1.6M3 3l18 18M9.9 9.9a3 3 0 0 0 4.2 4.2"/>',
  open: '<path d="M14 4h6v6M20 4l-9 9M18 14v5a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1h5"/>',
  edit: '<path d="M12 20h9"/><path d="M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4Z"/>',
  del: '<path d="M4 7h16M10 11v6M14 11v6M6 7l1 13h10l1-13M9 7V4h6v3"/>',
  restore: '<path d="M3 12a9 9 0 1 0 3-6.7L3 8"/><path d="M3 3v5h5"/>',
  person: '<circle cx="12" cy="8" r="4"/><path d="M4 21a8 8 0 0 1 16 0"/>',
  key: '<circle cx="8" cy="15" r="4"/><path d="m10.8 12.2 8.2-8.2M16 7l3 3M14 9l2 2"/>',
  code: '<circle cx="12" cy="13" r="8"/><path d="M12 9v4l2.5 2M10 2h4"/>',
  globe: '<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18"/>',
  note: '<path d="M14 3H6a1 1 0 0 0-1 1v16a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1V8Z"/><path d="M14 3v5h5M9 13h6M9 17h4"/>',
  warn: '<path d="M12 3 2 20h20Z"/><path d="M12 10v4M12 17h.01"/>',
  error: '<path d="M6 6l12 12M18 6 6 18"/>',
  add: '<path d="M12 5v14M5 12h14"/>',
  check: '<path d="m5 12 5 5 9-10"/>',
  shield: '<path d="M12 3 4.5 6v5.5c0 4.6 3.2 8.4 7.5 9.5 4.3-1.1 7.5-4.9 7.5-9.5V6Z"/>',
  import: '<path d="M12 3v12M7 10l5 5 5-5M4 17v2a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1v-2"/>',
  save: '<path d="M5 3h11l3 3v14a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1Z"/><path d="M8 3v5h7M8 21v-7h8v7"/>'
};
const fi = n => `<svg class="ic" viewBox="0 0 24 24" aria-hidden="true">${G[n]}</svg>`;
let toastT;
function toast(msg) { $('#toastText').textContent = msg; $('#toast').classList.add('show'); clearTimeout(toastT); toastT = setTimeout(() => $('#toast').classList.remove('show'), 2800); }
const S = { open: false, items: [], view: 'all', sel: null, q: '', hello: 'Available', hotkey: 'Ctrl+Alt+L', autoLock: 5, name: 'Passwords', codes: {}, revealed: null, afterUnlock: null };
const COLORS = ['#2C6FD0', '#0D8A5F', '#7A4DDB', '#C77700', '#C2185B', '#0B8CA8', '#5C6B7A', '#D84315'];
const colorOf = t => { let h = 0; for (const c of (t || '?').toLowerCase()) h = (h * 31 + c.charCodeAt(0)) | 0; return COLORS[Math.abs(h) % COLORS.length]; };
const tile = (t, lg) => `<span class="tile${lg ? ' lg' : ''}" style="--c:${colorOf(t)}" aria-hidden="true">${esc((t || '?').trim().charAt(0).toUpperCase() || '?')}</span>`;
const VIEWS = { all: 'All passwords', codes: 'Verification codes', security: 'Security', deleted: 'Recently deleted' };

// ---------------- start, lock, unlock ----------------
function onInit(m) {
  if (m.primary) document.documentElement.style.setProperty('--p', m.primary);
  S.name = m.name; S.hello = m.hello; S.hotkey = m.hotkey || S.hotkey; S.autoLock = m.autoLock || 5;
  document.title = m.name; $('#appname').textContent = m.name; $('#logo').src = $('#lockIcon').src = $('#recIcon').src = m.icon;
  $('#hk1').textContent = S.hotkey;
  if (m.state === 'open') return openApp(m.items);
  showLock(!m.hasVault);
  if (!m.noAuto && m.hasVault && S.hello === 'Available') setTimeout(() => unlock('hello'), 250);   // like Face ID: asks straight away
}
function showLock(first) {
  S.open = false; S.items = []; S.revealed = null; $('#detail').innerHTML = ''; $('#list').innerHTML = '';
  document.body.classList.add('locked'); $('#signin').hidden = false; $('#recoverCard').hidden = true; closeModal();
  const hello = S.hello === 'Available';
  $('#lockTitle').textContent = first ? `Set up ${S.name}` : `${S.name} is locked`;
  $('#lockText').textContent = first ? 'One safe place for all your passwords, in every browser. It unlocks the same way you unlock Windows.' :
    hello ? 'Use your PIN, fingerprint or face, the same way you unlock Windows.' : 'Enter your Windows password to continue.';
  $('#unlockBtn span').textContent = first ? 'Get started' : 'Unlock';
  $('#pwBtn').hidden = !hello; $('#helloNote').hidden = hello;
  setTimeout(() => $('#unlockBtn').focus(), 50);
}
async function unlock(method) {
  $('#unlockBtn').disabled = true;
  const r = await call('unlock', { method });
  $('#unlockBtn').disabled = false;
  if (!r.state) return;
  if (r.state === 'recover') return showRecover();
  openApp(r.items, r.autoLock);
  if (r.state === 'new') showRecoveryKey(r.recoveryKey, true);
}
function showRecover() { $('#signin').hidden = true; $('#recoverCard').hidden = false; $('#recErr').textContent = ''; setTimeout(() => $('#recKey').focus(), 50); }
$('#unlockBtn').onclick = () => unlock(S.hello === 'Available' ? 'hello' : 'password');
$('#pwBtn').onclick = () => unlock('password');
$('#helloSet').onclick = () => tell('helloSettings');
$('#recBtn').onclick = async () => {
  const r = await call('recover', { key: $('#recKey').value });
  if (r.error) { $('#recErr').textContent = r.error; $('#recKey').focus(); return; }
  $('#recKey').value = ''; openApp(r.items, r.autoLock); toast('Your passwords are back');
};
$('#recKey').onkeydown = e => { if (e.key === 'Enter') $('#recBtn').click(); };
$('#recFile').onclick = () => pickFile('.ptpw', async f => {
  const r = await call('recover', { key: $('#recKey').value, file: f.data });
  if (r.error) { $('#recErr').textContent = r.error; return; }
  openApp(r.items, r.autoLock); toast('Your passwords are back');
});
$('#recFresh').onclick = () => confirmBox('Start with no passwords?', "Your old passwords stay in their files (renamed .old), but they can't be opened without the recovery key. You'll get a new recovery key.", 'Start empty', async () => {
  const r = await call('startFresh'); if (r.error) { $('#recErr').textContent = r.error; return; } openApp(r.items, r.autoLock); showRecoveryKey(r.recoveryKey, true);
}, true);
function openApp(items, autoLock) {
  S.open = true; S.items = items || []; if (autoLock) S.autoLock = autoLock;
  document.body.classList.remove('locked'); setView(S.view);
  if (S.afterUnlock) { const f = S.afterUnlock; S.afterUnlock = null; f(); }
}
$('#lockBtn').onclick = () => { tell('lock'); showLock(); };

// ---------------- navigation + list ----------------
const live = () => S.items.filter(i => !i.deleted);
const issues = i => !i.deleted && (i.strength === 0 || i.reused);
function setView(v) {
  S.view = v; $$('#nav .navitem').forEach(b => b.dataset.v === v ? b.setAttribute('aria-current', 'page') : b.removeAttribute('aria-current'));
  $('#listTitle').textContent = VIEWS[v]; $('#addBtn').hidden = v === 'deleted';
  renderCounts(); renderList();
  const first = visible()[0];
  if (v === 'codes') renderCodes(); else if (S.sel && visible().some(i => i.id === S.sel)) select(S.sel); else if (first) select(first.id); else renderEmpty();
}
$$('#nav .navitem').forEach(b => b.onclick = () => setView(b.dataset.v));
function renderCounts() {
  $('#cAll').textContent = live().length || ''; $('#cCodes').textContent = live().filter(i => i.hasTotp).length || '';
  const n = S.items.filter(issues).length; $('#cSec').textContent = n || ''; $('#cSec').className = n ? 'badge' : '';
  $('#cSec').setAttribute('aria-label', n ? n + ' passwords need attention' : '');
  $('#cDel').textContent = S.items.filter(i => i.deleted).length || '';
}
function visible() {
  const q = S.q.trim().toLowerCase();
  let l = S.view === 'deleted' ? S.items.filter(i => i.deleted) : S.view === 'codes' ? live().filter(i => i.hasTotp) : S.view === 'security' ? S.items.filter(issues) : live();
  if (q) l = l.filter(i => [i.title, i.username, i.url, i.notes].some(x => (x || '').toLowerCase().includes(q)));
  return l;
}
function renderList() {
  const l = visible(), box = $('#list'); box.innerHTML = '';
  $('#listCount').textContent = l.length ? `${l.length} item${l.length === 1 ? '' : 's'}` : '';
  if (!l.length) { box.innerHTML = `<div class="empty">${S.q ? 'No results for "' + esc(S.q) + '"' : S.view === 'security' ? 'No weak or reused passwords. Nicely done.' : S.view === 'deleted' ? 'Nothing here. Deleted passwords stay for 30 days.' : S.view === 'codes' ? 'No verification codes yet. Add a setup key to a password to see its code here.' : 'No passwords yet.'}</div>`; return; }
  let letter = '';
  for (const i of l) {
    const L = (i.title || '?').charAt(0).toUpperCase();
    if (S.view === 'all' && !S.q && L !== letter) { letter = L; box.insertAdjacentHTML('beforeend', `<div class="group" aria-hidden="true">${esc(/[A-Z]/.test(L) ? L : '#')}</div>`); }
    const b = document.createElement('button'); b.className = 'row'; b.dataset.id = i.id; b.setAttribute('role', 'option'); b.setAttribute('aria-selected', String(i.id === S.sel));
    b.innerHTML = `${tile(i.title)}<span class="txt"><span>${esc(i.title)}</span><span class="caption">${esc(i.username || i.site || '')}</span></span>${issues(i) && S.view !== 'deleted' ? '<span class="dot" title="Weak or reused password" aria-label="Needs attention"></span>' : ''}`;
    b.onclick = () => select(i.id); box.append(b);
  }
}
$('#list').addEventListener('keydown', e => {   // arrow keys move through the list, like a ListView
  if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return;
  const rows = $$('#list .row'), i = rows.indexOf(document.activeElement); if (i < 0) return;
  e.preventDefault(); const n = rows[Math.max(0, Math.min(rows.length - 1, i + (e.key === 'ArrowDown' ? 1 : -1)))]; n.focus(); n.click();
});
$('#q').oninput = e => { S.q = e.target.value; renderList(); if (S.view === 'codes') renderCodes(); };

// ---------------- detail ----------------
function renderEmpty() {
  if (S.view !== 'all' || live().length) { $('#detail').innerHTML = ''; return; }
  $('#detail').innerHTML = `<div class="welcome enter"><img src="${esc($('#lockIcon').src)}" alt="">
    <h2 class="title">Save your first password</h2><p>Keep every login in one place and fill it in Chrome, Edge, Firefox or any app with one shortcut.</p>
    <div class="actions"><button class="btn accent" id="wAdd">${fi('add')}Add a password</button><button class="btn" id="wImp">${fi('import')}Import from a browser</button></div>
    <div class="steps">
      <div class="card"><span class="num">1</span><span>Open a login page in any browser and click the user name box.</span></div>
      <div class="card"><span class="num">2</span><span>Press <kbd>${esc(S.hotkey)}</kbd>. Unlock with your PIN or fingerprint if Windows asks.</span></div>
      <div class="card"><span class="num">3</span><span>Pick the account. ${esc(S.name)} types the user name and password for you.</span></div></div></div>`;
  $('#wAdd').onclick = () => editEntry(null); $('#wImp').onclick = () => openSettings('import');
}
const fmtDate = ms => ms ? new Date(ms).toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric' }) : '';
function select(id) {
  S.sel = id; S.revealed = null; $$('#list .row').forEach(b => b.setAttribute('aria-selected', String(b.dataset.id === id)));
  const i = S.items.find(x => x.id === id); if (!i) return renderEmpty();
  const url = i.url && !/^https?:\/\//i.test(i.url) && i.url.includes('.') ? 'https://' + i.url : i.url;
  const why = [i.strength === 0 ? 'This password is easy to guess.' : '', i.reused ? 'It\'s also used on another site, so one leak puts both accounts at risk.' : ''].filter(Boolean);
  $('#detail').innerHTML = `<div class="enter">
    <div class="dhead">${tile(i.title, true)}<div class="txt"><h2 class="title">${esc(i.title)}</h2><div class="secondary">${esc(i.site || (i.url ? '' : 'App login'))}</div></div>
      <div class="toolbar">${i.deleted ? `<button class="btn accent" id="restore">${fi('restore')}Restore</button><button class="btn danger" id="purge">${fi('del')}Delete now</button>` : `<button class="btn" id="edit">${fi('edit')}Edit</button><button class="btn icon" id="del" aria-label="Delete" title="Delete">${fi('del')}</button>`}</div></div>
    ${why.length && !i.deleted ? `<div class="infobar ${i.reused ? 'critical' : 'caution'}" role="alert"><span class="ib-icon" aria-hidden="true">${i.reused ? fi('error') : '!'}</span><div><span class="body-strong">Change this password</span>${why.map(esc).join(' ')}</div></div>` : ''}
    <div class="cards">
      <div class="card">${fi('person')}<span class="k">User name</span><span class="v">${esc(i.username) || '<span class="secondary">None</span>'}</span><span class="acts">${i.username ? `<button class="icon-btn" data-copy="username" aria-label="Copy user name" title="Copy">${fi('copy')}</button>` : ''}</span></div>
      <div class="card">${fi('key')}<span class="k">Password</span><span class="v secret" id="pwv">••••••••••</span><span class="acts"><button class="icon-btn" id="rev" aria-label="Show password" title="Show">${fi('view')}</button><button class="icon-btn" data-copy="password" aria-label="Copy password" title="Copy">${fi('copy')}</button></span></div>
      ${i.hasTotp ? `<div class="card">${fi('code')}<span class="k">Verification code</span><span class="v code" id="codev">--- ---</span><svg class="ring" viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="9" stroke="var(--divider)"/><circle id="ringc" cx="12" cy="12" r="9" stroke="var(--accent)" stroke-dasharray="56.5" stroke-dashoffset="0" stroke-linecap="round" transform="rotate(-90 12 12)"/></svg><span class="acts"><button class="icon-btn" data-copy="code" aria-label="Copy code" title="Copy">${fi('copy')}</button></span></div>` : ''}
    </div>
    ${i.url || i.notes ? `<div class="sectiontitle">More</div><div class="cards">
      ${i.url ? `<div class="card">${fi('globe')}<span class="k">Website</span><span class="v">${esc(i.url)}</span><span class="acts"><button class="icon-btn" id="siteOpen" aria-label="Open website" title="Open">${fi('open')}</button></span></div>` : ''}
      ${i.notes ? `<div class="card">${fi('note')}<span class="k">Notes</span><span class="v notes">${esc(i.notes)}</span></div>` : ''}</div>` : ''}
    <div class="meta caption">${i.deleted ? 'Deleted ' + fmtDate(i.deleted) + '. It will be removed for good after 30 days.' : 'Changed ' + fmtDate(i.updated) + (i.created ? ' · Added ' + fmtDate(i.created) : '')}</div></div>`;
  $$('[data-copy]').forEach(b => b.onclick = async () => { const r = await call('copy', { id, field: b.dataset.copy }); if (r.ok) toast({ username: 'User name', password: 'Password', code: 'Code' }[b.dataset.copy] + ' copied. It clears in 30 seconds.'); });
  const hidePw = () => { S.revealed = null; if ($('#pwv')) { $('#pwv').textContent = '••••••••••'; $('#pwv').classList.add('secret'); $('#rev').innerHTML = fi('view'); $('#rev').setAttribute('aria-label', 'Show password'); } };
  $('#rev').onclick = async () => {
    if (S.revealed === id) return hidePw();
    const r = await call('get', { id }); if (!r.entry || S.sel !== id) return;
    S.revealed = id; $('#pwv').textContent = r.entry.password; $('#pwv').classList.remove('secret'); $('#rev').innerHTML = fi('hide'); $('#rev').setAttribute('aria-label', 'Hide password');
    setTimeout(() => { if (S.revealed === id) hidePw(); }, 20000);
  };
  if ($('#siteOpen')) $('#siteOpen').onclick = () => tell('openUrl', { url });
  if ($('#edit')) { $('#edit').onclick = () => editEntry(id); $('#del').onclick = async () => { const r = await call('delete', { id }); S.items = r.items; toast('Moved to Recently deleted'); S.sel = null; setView(S.view); }; }
  if ($('#restore')) { $('#restore').onclick = async () => { const r = await call('restore', { id }); S.items = r.items; toast('Restored'); setView('deleted'); }; $('#purge').onclick = () => confirmBox('Delete this password for good?', "You won't be able to get it back.", 'Delete', async () => { const r = await call('purge', { id }); S.items = r.items; S.sel = null; setView('deleted'); }, true); }
  if (i.hasTotp) refreshCodes();
}

// ---------------- verification codes ----------------
let codeTimer = null, ringT = null;
async function refreshCodes() {
  const r = await call('codes'); S.codes = {}; (r.codes || []).forEach(c => S.codes[c.id] = c); paintCodes();
  clearTimeout(codeTimer);
  const next = Math.min(30, ...Object.values(S.codes).map(c => c.remain));
  codeTimer = setTimeout(() => { if (S.open && (S.view === 'codes' || (S.items.find(i => i.id === S.sel) || {}).hasTotp)) refreshCodes(); }, Math.max(1, next) * 1000 + 150);
  tickRings();
}
const fmtCode = c => c ? (c.length === 6 ? c.slice(0, 3) + ' ' + c.slice(3) : c.length === 8 ? c.slice(0, 4) + ' ' + c.slice(4) : c) : '--- ---';
function paintCodes() {
  const c = S.codes[S.sel]; if ($('#codev') && c) $('#codev').textContent = fmtCode(c.code);
  $$('.codecard').forEach(el => { const x = S.codes[el.dataset.id]; if (x) el.querySelector('.code').textContent = fmtCode(x.code); });
}
function tickRings() {
  clearInterval(ringT); const start = Date.now();
  ringT = setInterval(() => {
    const gone = (Date.now() - start) / 1000, c = S.codes[S.sel];
    if (c && $('#ringc')) $('#ringc').setAttribute('stroke-dashoffset', String(56.5 * (1 - Math.max(0, c.remain - gone) / 30)));
    $$('.codecard').forEach(card => { const x = S.codes[card.dataset.id], s = card.querySelector('.sec'); if (x && s) s.textContent = Math.max(0, Math.ceil(x.remain - gone)) + 's'; });
  }, 250);
}
function renderCodes() {
  const l = visible();
  $('#detail').innerHTML = l.length ? `<div class="enter"><h2 class="title">Verification codes</h2><p class="secondary" style="margin:4px 0 20px">Select a code to copy it. Codes change every 30 seconds.</p>
    <div class="codes">${l.map(i => `<button class="codecard" data-id="${i.id}" aria-label="Copy code for ${esc(i.title)}">${tile(i.title)}<span class="txt"><span class="body-strong">${esc(i.title)}</span><span class="caption">${esc(i.username || '')}</span><span class="code">--- ---</span></span><span class="sec caption"></span></button>`).join('')}</div></div>` : '';
  $$('.codecard').forEach(c => c.onclick = async () => { const r = await call('copy', { id: c.dataset.id, field: 'code' }); if (r.ok) toast('Code copied'); });
  if (l.length) refreshCodes();
}

// ---------------- add / edit ----------------
function genPassword() {   // like iPhone: abcdef-ghijkl-mnopqr with one capital and one digit
  const A = 'abcdefghijkmnopqrstuvwxyz', r = n => { const b = new Uint32Array(1); crypto.getRandomValues(b); return b[0] % n; };
  const s = [0, 1, 2].map(() => Array.from({ length: 6 }, () => A[r(A.length)]).join('')).join('-').split('');
  const letters = s.map((c, i) => c !== '-' ? i : -1).filter(i => i >= 0), up = letters[r(letters.length)]; s[up] = s[up].toUpperCase();
  let dg; do { dg = letters[r(letters.length)]; } while (dg === up); s[dg] = String(r(10));
  return s.join('');
}
function strengthOf(p) {   // on-screen meter only; the app re-checks when saving
  if (!p) return -1; if (/^(123456|password|qwerty|111111|abc123)/i.test(p) || new Set(p).size <= 3) return 0;
  let pool = 0; if (/[a-z]/.test(p)) pool += 26; if (/[A-Z]/.test(p)) pool += 26; if (/\d/.test(p)) pool += 10; if (/[^a-z0-9]/i.test(p)) pool += 33;
  const bits = p.length * Math.log2(Math.max(pool, 10)) - (/(19|20)\d\d/.test(p) ? 15 : 0); return bits < 45 ? 0 : bits < 70 ? 1 : 2;
}
async function editEntry(id, prefill) {
  let e = { title: '', url: '', username: '', password: '', notes: '', totp: '' };
  if (id) { const r = await call('get', { id }); if (!r.entry) return; e = r.entry; }
  if (prefill) Object.assign(e, prefill);
  if (S.view !== 'all') { S.view = 'all'; $$('#nav .navitem').forEach(b => b.dataset.v === 'all' ? b.setAttribute('aria-current', 'page') : b.removeAttribute('aria-current')); $('#listTitle').textContent = VIEWS.all; renderList(); }
  $('#detail').innerHTML = `<div class="enter">
    <div class="dhead">${tile(e.title || '+', true)}<div class="txt"><h2 class="title">${id ? 'Edit password' : 'New password'}</h2><div class="secondary">Saved on this PC only, encrypted with your Windows account.</div></div></div>
    <div class="cards form">
      <div class="card"><label class="field-label" for="fTitle">Title</label><input id="fTitle" class="textbox" placeholder="For example: Gmail, Intranet, IRD" value="${esc(e.title)}"></div>
      <div class="card"><label class="field-label" for="fUrl">Website</label><input id="fUrl" class="textbox" placeholder="https://" value="${esc(e.url)}" spellcheck="false"><p class="helper">Leave empty for a desktop app. Its title is matched to the window instead.</p></div>
      <div class="card"><label class="field-label" for="fUser">User name</label><input id="fUser" class="textbox" placeholder="Email or user name" value="${esc(e.username)}" spellcheck="false" autocomplete="off"></div>
      <div class="card"><label class="field-label" for="fPass">Password</label><div class="row2"><input id="fPass" class="textbox mono" value="${esc(e.password)}" spellcheck="false" autocomplete="off"><button class="btn" id="fGen">${fi('key')}Suggest strong</button></div><div class="meter" aria-hidden="true"><i id="fMeter"></i></div><p class="helper" id="fStr"></p></div>
    </div>
    <div class="sectiontitle">Optional</div>
    <div class="cards form">
      <div class="card"><label class="field-label" for="fTotp">Verification code setup key</label><input id="fTotp" class="textbox mono" placeholder="Key or otpauth:// link from the site's 2-step settings" value="${esc(e.totp)}" spellcheck="false"></div>
      <div class="card"><label class="field-label" for="fNotes">Notes</label><textarea id="fNotes" class="textbox" placeholder="Security questions, PINs, account numbers">${esc(e.notes)}</textarea></div>
    </div>
    <p class="error" id="fErr" role="alert"></p>
    <div class="actions"><button class="btn accent" id="fSave">${fi('save')}Save</button><button class="btn" id="fCancel">Cancel</button></div></div>`;
  const meter = () => { const s = strengthOf($('#fPass').value), m = $('#fMeter'); m.style.width = ['20%', '60%', '100%'][s] || '0'; m.style.background = ['var(--critical-fg)', 'var(--caution-fg)', 'var(--success-fg)'][s] || ''; $('#fStr').textContent = ['Weak: easy to guess', 'Fair', 'Strong'][s] || ''; };
  $('#fPass').oninput = meter; meter();
  $('#fGen').onclick = () => { $('#fPass').value = genPassword(); meter(); };
  $('#fUrl').onblur = () => { if (!$('#fTitle').value.trim()) { try { const u = new URL(/^https?:/.test($('#fUrl').value) ? $('#fUrl').value : 'https://' + $('#fUrl').value); $('#fTitle').value = u.hostname.replace(/^www\./, ''); } catch {} } };
  $('#fCancel').onclick = () => (id ? select(id) : S.sel ? select(S.sel) : renderEmpty());
  $('#fSave').onclick = async () => {
    const v = { id, title: $('#fTitle').value.trim(), url: $('#fUrl').value.trim(), username: $('#fUser').value.trim(), password: $('#fPass').value, totp: $('#fTotp').value.trim(), notes: $('#fNotes').value };
    if (!v.password && !v.username) { $('#fErr').textContent = 'Enter at least a user name or a password.'; $('#fUser').focus(); return; }
    const r = await call('save', v); if (r.error) { $('#fErr').textContent = r.error; return; }
    S.items = r.items; S.sel = r.id; toast('Saved'); setView('all');
  };
  ($('#fTitle').value ? $('#fUser').value ? $('#fPass') : $('#fUser') : $('#fTitle')).focus();
}
$('#addBtn').onclick = () => editEntry(null);

// ---------------- dialogs (ContentDialog) ----------------
let lastFocus = null;
function openModal(html, sticky) {
  lastFocus = document.activeElement; $('#box').innerHTML = html; $('#box').dataset.sticky = sticky ? '1' : ''; $('#modal').hidden = false;
  const f = $('#box').querySelector('input, select, .btn.accent, .btn'); if (f) setTimeout(() => f.focus(), 30);
}
function closeModal() { $('#modal').hidden = true; $('#box').innerHTML = ''; if (lastFocus && lastFocus.focus) lastFocus.focus(); }
$('#modal').addEventListener('keydown', e => {   // keep Tab inside the dialog
  if (e.key !== 'Tab') return; const f = $$('#box button:not([disabled]), #box input, #box select, #box summary'); if (!f.length) return;
  const i = f.indexOf(document.activeElement); if (e.shiftKey && i <= 0) { e.preventDefault(); f[f.length - 1].focus(); } else if (!e.shiftKey && i === f.length - 1) { e.preventDefault(); f[0].focus(); }
});
const dialog = (title, body, foot) => `<div class="dbody"><h2 class="subtitle" id="dlgTitle">${esc(title)}</h2>${body}</div><div class="dfoot">${foot}</div>`;
function confirmBox(title, text, ok, run, danger) {
  openModal(dialog(title, `<p>${esc(text)}</p>`, `<button class="btn accent" id="cYes">${esc(ok)}</button><button class="btn" id="cNo">Cancel</button>`));
  $('#cNo').onclick = closeModal; $('#cYes').onclick = () => { closeModal(); run(); };
}
function showRecoveryKey(key, first) {
  openModal(dialog(first ? 'Save your recovery key' : 'Recovery key',
    `<p>If this PC is reinstalled or your Windows password is reset, this key brings your passwords back. Keep it away from this PC, for example in your phone's notes or on paper.</p>
     <div class="keybox" aria-label="Recovery key">${esc(key)}</div>
     <p class="caption">A copy of your passwords, locked with this key, is kept in Documents &gt; Passwords, so the backup before a reinstall takes it along.</p>
     ${first ? '<label class="check"><input type="checkbox" id="kOk"> I\'ve saved my recovery key</label>' : ''}`,
    `<button class="btn accent" id="kDone" ${first ? 'disabled' : ''}>${first ? 'Continue' : 'Close'}</button>`), first);
  if (first) $('#kOk').onchange = e => { $('#kDone').disabled = !e.target.checked; };
  $('#kDone').onclick = closeModal;
}
function pickFile(accept, then) {
  const i = $('#fileIn'); i.accept = accept; i.value = '';
  i.onchange = () => { const f = i.files[0]; if (!f) return; const fr = new FileReader(); fr.onload = () => then({ name: f.name, data: fr.result.slice(fr.result.indexOf(',') + 1) }); fr.readAsDataURL(f); };
  i.click();
}
function askPassword(title, text, ok, then, twice) {
  openModal(dialog(title, `<p>${esc(text)}</p>
    <label class="field-label" for="b1">Password</label><input class="textbox" type="password" id="b1">
    ${twice ? '<label class="field-label" for="b2" style="margin-top:12px">Confirm password</label><input class="textbox" type="password" id="b2">' : ''}
    <p class="error" id="bErr" role="alert"></p>`, `<button class="btn accent" id="bYes">${esc(ok)}</button><button class="btn" id="bNo">Cancel</button>`));
  $('#bNo').onclick = closeModal;
  const go = () => {
    const a = $('#b1').value;
    if (twice && a.length < 8) return $('#bErr').textContent = 'Use at least 8 characters.';
    if (twice && a !== $('#b2').value) return $('#bErr').textContent = "The passwords don't match.";
    closeModal(); then(a);
  };
  $('#bYes').onclick = go; $$('#box input').forEach(i => i.onkeydown = e => { if (e.key === 'Enter') go(); });
}
function openSettings(focus) {
  openModal(dialog('Settings', `
    <div class="setting"><span class="body-strong">Lock automatically</span><span class="caption">${esc(S.name)} also locks whenever you lock Windows.</span>
      <select class="textbox" id="sLock" aria-label="Lock automatically">${[1, 5, 15, 30, 60].map(n => `<option value="${n}" ${n === S.autoLock ? 'selected' : ''}>After ${n} minute${n > 1 ? 's' : ''} without use</option>`).join('')}</select></div>
    <div class="setting"><span class="body-strong">Import passwords</span><span class="caption">From Chrome, Edge, Firefox or another app (CSV), or a ${esc(S.name)} backup (.ptpw).</span>
      <div class="actions"><button class="btn" id="sImpBtn">${fi('import')}Choose file</button></div>
      <details><summary>How to export from Chrome or Edge</summary><ol>
        <li>Chrome: Settings &gt; Autofill and passwords &gt; Google Password Manager &gt; Settings &gt; Export passwords.</li>
        <li>Edge: Settings &gt; Profiles &gt; Passwords &gt; ... &gt; Export passwords.</li>
        <li>Firefox: Passwords &gt; ... &gt; Export passwords.</li>
        <li>After importing, delete the CSV file. It isn't encrypted.</li></ol></details></div>
    <div class="setting"><span class="body-strong">Back up or move to another PC</span><span class="caption">The backup file is locked with a password you choose.</span>
      <div class="actions"><button class="btn" id="sExp">${fi('save')}Save a backup</button><button class="hyperlink" id="sCsv">Export as CSV</button></div></div>
    <div class="setting"><span class="body-strong">Recovery key</span><span class="caption">Brings your passwords back after a reinstall or a Windows password reset.</span>
      <div class="actions"><button class="btn" id="sKey">Show recovery key</button><button class="hyperlink" id="sCopy">Show the recovery copy</button></div></div>
    <div class="setting"><span class="body-strong">Windows Hello</span><span class="caption">${S.hello === 'Available' ? 'On. You unlock with your PIN, fingerprint or face.' : "Not set up, so you'll be asked for your Windows password. A PIN or fingerprint is quicker."}</span>
      <div class="actions"><button class="btn" id="sHello">Sign-in options</button></div></div>`,
    `<button class="btn accent" id="sDone">Close</button>`));
  $('#sLock').onchange = e => { S.autoLock = +e.target.value; call('settings', { autoLock: S.autoLock }); };
  $('#sDone').onclick = closeModal; $('#sHello').onclick = () => tell('helloSettings');
  $('#sKey').onclick = async () => { const r = await call('recoveryKey'); if (r.key) showRecoveryKey(r.key, false); };
  $('#sCopy').onclick = async () => { const r = await call('recoveryKey'); tell('reveal', { path: r.path }); };
  $('#sImpBtn').onclick = () => pickFile('.csv,.ptpw', f => {
    const run = async password => {
      const r = await call('import', { name: f.name, data: f.data, password });
      if (r.error) return toast(r.error);
      S.items = r.items; closeModal(); setView('all');
      toast(`Imported ${r.added} password${r.added === 1 ? '' : 's'}${r.skipped ? `, ${r.skipped} already here` : ''}`);
    };
    if (/\.ptpw$/i.test(f.name)) askPassword('Open backup', 'Enter the backup password, or the recovery key it was made with.', 'Import', run); else run();
  });
  $('#sExp').onclick = () => askPassword('Save a backup', "Choose a password for the backup file. You'll need it to open the backup on another PC.", 'Save', async pw => {
    const r = await call('export', { kind: 'ptpw', password: pw }); if (r.path) toast(`Backup saved (${r.count} passwords)`);
  }, true);
  $('#sCsv').onclick = () => confirmBox('Export as CSV?', "A CSV file isn't encrypted: anyone who opens it sees every password. Use it only to move to another password app, then delete it.", 'Export', async () => { const r = await call('export', { kind: 'csv' }); if (r.path) toast('Exported ' + r.count + ' passwords'); });
  if (focus === 'import') setTimeout(() => $('#sImpBtn').focus(), 40);
}
$('#settingsBtn').onclick = () => openSettings();

addEventListener('keydown', e => {
  if (e.key === 'Escape' && !$('#modal').hidden) { if (!$('#box').dataset.sticky) closeModal(); return; }
  if (!S.open || !$('#modal').hidden) return;
  const k = e.key.toLowerCase();
  if (e.ctrlKey && k === 'f') { e.preventDefault(); $('#q').focus(); $('#q').select(); }
  else if (e.ctrlKey && k === 'n') { e.preventDefault(); editEntry(null); }
  else if (e.ctrlKey && k === 'l') { e.preventDefault(); $('#lockBtn').click(); }
});

// ---------------- preview without the app (browser only) ----------------
function mock(cmd, a) {
  const M = window.__mock || (window.__mock = { items: [
    { id: '1', title: 'Intranet', url: 'https://hub.demo.test', username: 'sample.user@demo.test', strength: 2, reused: false, hasTotp: true, updated: Date.now() - 864e5 * 3, created: Date.now() - 864e5 * 90, site: 'hub.demo.test' },
    { id: '2', title: 'Google', url: 'https://accounts.google.com', username: 'sample.user@demo.test', strength: 2, reused: false, hasTotp: true, updated: Date.now() - 864e5 * 10, created: Date.now() - 864e5 * 200, site: 'google.com' },
    { id: '3', title: 'AnyDesk', url: '', username: 'it-support', strength: 0, reused: true, hasTotp: false, updated: Date.now() - 864e5 * 400, site: null, notes: 'Office PCs address book' },
    { id: '4', title: 'Canva', url: 'https://www.canva.com', username: 'design.team@demo.test', strength: 2, reused: false, hasTotp: false, updated: Date.now() - 864e5 * 2, site: 'canva.com' },
    { id: '5', title: 'IRD e-Services', url: 'https://eservices.ird.gov.lk', username: 'TIN 000000', strength: 1, reused: true, hasTotp: false, updated: Date.now() - 864e5 * 30, site: 'ird.gov.lk' },
    { id: '6', title: 'Microsoft 365', url: 'https://www.office.com', username: 'sample.user@demo.test', strength: 2, reused: false, hasTotp: false, updated: Date.now() - 864e5 * 5, site: 'office.com' },
    { id: '7', title: 'Vonage', url: 'https://app.vonage.com', username: 'sample-user', strength: 1, reused: false, hasTotp: false, updated: Date.now() - 864e5 * 50, site: 'vonage.com' }].sort((x, y) => x.title.localeCompare(y.title)) });
  const r = { list: { items: M.items }, get: { entry: Object.assign({ password: 'demo-not-a-real-password', totp: '' }, M.items.find(i => i.id === a.id)) },
    codes: { codes: [{ id: '1', code: '482913', remain: 18 }, { id: '2', code: '907153', remain: 18 }] }, copy: { ok: true }, unlock: { state: 'open', items: M.items, autoLock: 5 }, recoveryKey: { key: 'DEMO0-DEMO0-DEMO0-DEMO0-DEMO0' } }[cmd];
  return Promise.resolve(Object.assign({}, r));
}
if (!host) setTimeout(async () => {   // browser preview only: #open, #codes, #security, #deleted, #edit, #settings, #key, #restore, #new
  onInit({ name: 'Passwords', icon: '../../brand/default/pw.png', primary: '#2C6FD0', hello: 'Available', hotkey: 'Ctrl+Alt+L', hasVault: !/new/.test(location.hash), noAuto: true });
  const h = location.hash.slice(1); if (!h) return;
  if (h === 'restore') return showRecover();
  if (h === 'new') return;
  await unlock('hello');
  if (VIEWS[h]) setView(h); else if (h === 'edit') editEntry(S.sel); else if (h === 'settings') openSettings(); else if (h === 'key') showRecoveryKey('DEMO0-DEMO0-DEMO0-DEMO0-DEMO0', true);
}, 0);
if (host) host.postMessage({ cmd: 'init' });
