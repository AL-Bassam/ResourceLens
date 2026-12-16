'use strict';
/* Windows services page: start / stop / restart, startup type, filters by status, startup type and account.
   Moved out of app.js in 1.6.0; the older strings stay in i18n-v3.js and safety.js. API: services, serviceControl,
   sys.serviceStartType, sys.serviceDependents. The app decides what is offered; the page only shows it. */
(() => {
  Object.assign(I18N.ar, {
    'sv.f.type': 'نوع البدء', 'sv.f.account': 'الحساب', 'sv.f.allTypes': 'كل أنواع البدء', 'sv.f.allAccounts': 'كل الحسابات',
    'sv.f.driver': 'إقلاع / نظام', 'sv.a.system': 'LocalSystem (النظام)', 'sv.a.local': 'LocalService (خدمة محلية)',
    'sv.a.network': 'NetworkService (خدمة شبكة)', 'sv.a.other': 'حساب آخر', 'col.account': 'الحساب',
    'sv.change': 'تغيير', 'sv.changeTitle': 'تغيير نوع بدء خدمة «{n}» إلى «{t}»؟',
    'sv.changeBody': '{n}\n\nسيسألك ويندوز عن إذن المسؤول لهذا التغيير إن لزم. يمكنك إعادته كما كان من هنا في أي وقت.',
    'sv.disableBody': '{n}\n\nلن تعمل هذه الخدمة بعد الآن حتى تعيد تفعيلها، ولا عند بدء الجهاز.',
    'sv.dependents': 'خدمات تعتمد عليها ولن تعمل بدونها: {d}', 'sv.noDependents': 'لا تعتمد عليها خدمات أخرى.',
    'sv.typeChanged': 'تغيّر نوع البدء', 'sv.elevated': 'سيسألك ويندوز عن إذن المسؤول لهذا التغيير',
    'sv.nt.kernel-start': 'خدمة تبدأ مع نواة النظام (إقلاع / نظام)، ولا يغيّر ResourceLens نوع بدئها.',
    'sv.nt.exposes': 'هذه الخدمة تفتح الجهاز للشبكة أو للتحكم عن بُعد: لا يجعلها ResourceLens تبدأ تلقائياً أو تُفعَّل، ويمكنك جعلها يدوية أو تعطيلها.',
    'sv.nt.noDisable': 'لا يعطّلها ResourceLens:',
    'sv.nt.locked': 'نوع البدء ثابت',
  });
  Object.assign(I18N.en, {
    'sv.f.type': 'Startup type', 'sv.f.account': 'Account', 'sv.f.allTypes': 'All startup types', 'sv.f.allAccounts': 'All accounts',
    'sv.f.driver': 'Boot / System', 'sv.a.system': 'LocalSystem', 'sv.a.local': 'LocalService',
    'sv.a.network': 'NetworkService', 'sv.a.other': 'Other account', 'col.account': 'Account',
    'sv.change': 'Change', 'sv.changeTitle': 'Change the startup type of “{n}” to “{t}”?',
    'sv.changeBody': '{n}\n\nWindows will ask for administrator permission for this change if needed. You can set it back here at any time.',
    'sv.disableBody': '{n}\n\nThe service will no longer run, not even at startup, until you enable it again.',
    'sv.dependents': 'Services that depend on it and will not run without it: {d}', 'sv.noDependents': 'No other services depend on it.',
    'sv.typeChanged': 'Startup type changed', 'sv.elevated': 'Windows will ask for administrator permission for this change',
    'sv.nt.kernel-start': 'This service starts with the kernel (boot / system); ResourceLens does not change its startup type.',
    'sv.nt.exposes': 'This service opens the PC to the network or to remote control: ResourceLens does not make it start automatically or enable it. You can set it to manual or disable it.',
    'sv.nt.noDisable': 'ResourceLens does not disable it:',
    'sv.nt.locked': 'Startup type fixed',
  });

  const LOCK_SVG = '<svg viewBox="0 0 24 24" aria-hidden="true"><rect x="5" y="11" width="14" height="9" rx="2" fill="none" stroke="currentColor" stroke-width="2"/><path d="M8 11V8a4 4 0 0 1 8 0v3" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"/></svg>';
  const SHIELD = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3 5 6v5c0 4.4 3 8.3 7 9.5 4-1.2 7-5.1 7-9.5V6l-7-3Z" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round"/></svg>';
  const TYPES = ['auto', 'auto-delayed', 'manual', 'disabled'];
  let rows = null;
  let filter = 'all', typeFilter = '', accountFilter = '';
  let busy = false;

  /** The well-known service accounts by their short name; anything else (a user or a virtual account) is "other". */
  function accountKind(a) {
    if (!a) return '';
    const s = a.toLowerCase().replace(/^\.\\|^nt authority\\/, '');
    return s === 'localsystem' ? 'system' : s === 'localservice' ? 'local' : s === 'networkservice' ? 'network' : 'other';
  }
  const typeOf = (r) => (r.startType === 'boot' || r.startType === 'system' ? 'driver' : r.startType);
  const reasonText = (why, target) => (why === 'kernel-start' || why === 'exposes' ? t(`sv.nt.${why}`)
    : target === 'disabled' && !['per-user', 'not-win32', 'invalid'].includes(why) ? `${t('sv.nt.noDisable')} ${t(`sv.no.${why}`)}` : t(`sv.no.${why}`));

  function fillFilters() {
    const sel = (id, opts, v) => { $(id).innerHTML = opts.map(([k, l]) => `<option value="${k}" ${k === v ? 'selected' : ''}>${esc(l)}</option>`).join(''); };
    sel('#svType', [['', t('sv.f.allTypes')], ...TYPES.map((k) => [k, t(`sv.t.${k}`)]), ['driver', t('sv.f.driver')]], typeFilter);
    sel('#svAccount', [['', t('sv.f.allAccounts')], ...['system', 'local', 'network', 'other'].map((k) => [k, t(`sv.a.${k}`)])], accountFilter);
    $('#svType').title = t('sv.f.type');
    $('#svAccount').title = t('sv.f.account');
  }

  async function load() {
    rows = await call('services');
    render();
  }
  function render() {
    const list0 = rows || [];
    fillFilters();
    $$('#svFilter button').forEach((b) => b.classList.toggle('active', b.dataset.v === filter));
    $('#svCount').innerHTML = t('sv.count', { n: N(list0.length), r: N(list0.filter((r) => r.status === 'running').length) });
    $('#svAdmin').innerHTML = state.init.isAdmin ? '' : `<div class="note">${t('sv.adminTip')}</div>`;
    const locked = (why) => `<span class="sv-locked" title="${esc(t(`sv.no.${why}`))}">${LOCK_SVG}${esc(t('sv.locked'))}</span>`;
    const svBtn = (r, a) => `<button class="mini-btn" data-sv="${a}" data-n="${esc(r.name)}" data-d="${esc(r.display)}">${t(`sv.${a}`)}</button>`;
    const elev = state.init.isAdmin ? '' : `<span class="sv-elev" title="${esc(t('sv.elevated'))}">${SHIELD}</span>`;
    const startCell = (r) => {
      const offered = (r.startTypes || []).filter((k) => k !== r.startType);
      const label = `<span>${esc(t(`sv.t.${r.startType}`))}</span>`;
      if (offered.length) return `<span class="sv-st">${label}<button class="mini-btn" data-st="${esc(r.name)}" data-csv-skip>${elev}${t('sv.change')}</button></span>`;
      const why = r.noStartType;
      return `<span class="sv-st">${label}${why ? `<span class="sv-locked" data-csv-skip title="${esc(reasonText(why, 'disabled'))}">${LOCK_SVG}</span>` : ''}</span>`;
    };
    const q = $('#svSearch').value.trim().toLowerCase();
    const list = list0.filter((r) => (filter === 'all' || (filter === 'running' ? r.status === 'running' : r.status !== 'running'))
      && (!typeFilter || typeOf(r) === typeFilter)
      && (!accountFilter || accountKind(r.account) === accountFilter)
      && (!q || r.name.toLowerCase().includes(q) || r.display.toLowerCase().includes(q) || (r.descr || '').toLowerCase().includes(q)));
    const stColor = { running: 'var(--good)', stopped: 'var(--muted)', starting: 'var(--warn)', stopping: 'var(--warn)', paused: 'var(--warn)' };
    const scroll = $('#svTable').scrollTop;
    $('#svTable').innerHTML = `<table><thead><tr><th>${t('col.name')}</th>${shown('services', 'descr') ? `<th>${t('col.display')}</th>` : ''}${shown('services', 'pid') ? `<th class="r">${t('col.pid')}</th>` : ''}<th>${t('col.status')}</th>${shown('services', 'startType') ? `<th>${t('col.startType')}</th>` : ''}${shown('services', 'account') ? `<th>${t('col.account')}</th>` : ''}<th></th></tr></thead><tbody>
    ${list.map((r) => `<tr>
      <td><b>${esc(r.display)}</b><div class="muted num" style="font-size:11.5px">${esc(r.name)}</div></td>
      ${shown('services', 'descr') ? `<td class="wrap">${esc(r.descr || '')}</td>` : ''}
      ${shown('services', 'pid') ? `<td class="r num">${r.pid ?? '—'}</td>` : ''}
      <td><span class="st-badge" style="--sc:${stColor[r.status] || 'var(--muted)'}">${esc(t(`sv.st.${r.status}`))}</span></td>
      ${shown('services', 'startType') ? `<td class="muted">${startCell(r)}</td>` : ''}
      ${shown('services', 'account') ? `<td class="muted sv-acct" title="${esc(r.account || '')}">${esc(r.account || '—')}</td>` : ''}
      <td><div class="row-btns">
        ${r.status === 'running' ? (r.canStop ? svBtn(r, 'stop') + (r.canStart ? svBtn(r, 'restart') : '') : locked(r.noStop))
          : r.status === 'stopped' ? (r.canStart ? svBtn(r, 'start') : r.noStart === 'disabled' ? '' : locked(r.noStart)) : ''}
      </div></td>
    </tr>`).join('')}</tbody></table>`;
    $('#svTable').scrollTop = scroll;
    if (busy) $$('#svTable [data-sv], #svTable [data-st]').forEach((x) => { x.disabled = true; });
    $$('#svTable [data-sv]').forEach((b) => b.addEventListener('click', async () => {
      const a = b.dataset.sv;
      const ok = await confirmDialog(t('sv.confirm', { a: t(`sv.${a}`), n: b.dataset.d }), b.dataset.n, t(`sv.${a}`), a !== 'start');
      if (!ok) return;
      busy = true; // one request (and one Windows prompt) at a time
      $$('#svTable [data-sv], #svTable [data-st]').forEach((x) => { x.disabled = true; });
      try {
        const res = await call('serviceControl', { name: b.dataset.n, action: a });
        if (res.ok) toast(t('pa.done'));
        else if (res.error === 'uac-cancelled') toast(t('pa.err.uac-cancelled'));
        else if (res.error === 'protected') toast(t(`sv.no.${res.detail || 'protected'}`), 6000);
        else toast(res.error === 'failed' && res.detail ? `${t('pa.err.failed')} (${res.detail})` : t(`pa.err.${res.error}`), 6000);
      } finally { busy = false; }
      await load();
    }));
    $$('#svTable [data-st]').forEach((b) => b.addEventListener('click', (e) => {
      e.stopPropagation();
      const r = list0.find((x) => x.name === b.dataset.st);
      if (r) startTypeMenu(b, r);
    }));
  }

  function startTypeMenu(anchor, r) {
    const menu = $('#ctx');
    menu.innerHTML = TYPES.filter((k) => k === r.startType || (r.startTypes || []).includes(k))
      .map((k) => `<button data-k="${k}" class="${k === r.startType ? 'current' : ''} ${k === 'disabled' ? 'danger' : ''}" ${k === r.startType ? 'disabled' : ''}><span>${esc(t(`sv.t.${k}`))}</span>${k === r.startType ? '<span class="ctx-tick">✓</span>' : ''}</button>`).join('');
    $$('button[data-k]', menu).forEach((b) => b.addEventListener('click', () => { menu.classList.add('hidden'); changeStartType(r, b.dataset.k); }));
    menu.classList.remove('hidden');
    const a = anchor.getBoundingClientRect(), m = menu.getBoundingClientRect();
    menu.style.left = `${Math.max(8, Math.min(a.left, window.innerWidth - m.width - 8))}px`;
    menu.style.top = `${Math.max(8, Math.min(a.bottom + 4, window.innerHeight - m.height - 8))}px`;
  }

  async function changeStartType(r, type) {
    let body = t('sv.changeBody', { n: r.name });
    if (type === 'disabled') {
      const dep = await call('sys.serviceDependents', { name: r.name });
      body = t('sv.disableBody', { n: r.name }) + '\n\n' + (dep.ok ? (dep.dependents.length ? t('sv.dependents', { d: dep.dependents.join(t('tk.sep')) }) : t('sv.noDependents')) : '');
    }
    const ok = await confirmDialog(t('sv.changeTitle', { n: r.display, t: t(`sv.t.${type}`) }), body.trim(), t('sv.change'), type === 'disabled');
    if (!ok) return;
    busy = true;
    $$('#svTable [data-sv], #svTable [data-st]').forEach((x) => { x.disabled = true; });
    try {
      const res = await call('sys.serviceStartType', { name: r.name, type });
      if (res.ok) toast(t('sv.typeChanged'));
      else if (res.error === 'uac-cancelled') toast(t('pa.err.uac-cancelled'));
      else if (res.error === 'protected') toast(reasonText(res.detail || 'protected', type), 6000);
      else toast(res.error === 'failed' && res.detail ? `${t('pa.err.failed')} (${res.detail})` : t(`pa.err.${res.error}`), 6000);
    } finally { busy = false; }
    await load();
  }

  $$('#svFilter button').forEach((b) => b.addEventListener('click', () => { filter = b.dataset.v; render(); }));
  $('#svType').addEventListener('change', (e) => { typeFilter = e.target.value; render(); });
  $('#svAccount').addEventListener('change', (e) => { accountFilter = e.target.value; render(); });
  $('#svSearch').addEventListener('input', () => render());

  registerPage('services', { load, subtitle: () => '' }, { descr: 'col.display', pid: 'col.pid', startType: 'col.startType', account: 'col.account' });
})();
