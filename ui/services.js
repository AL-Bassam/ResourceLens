'use strict';
/* Windows services page (moved out of app.js in 1.6.0; its strings stay in i18n-v3.js and safety.js). */
(() => {
  const LOCK_SVG = '<svg viewBox="0 0 24 24" aria-hidden="true"><rect x="5" y="11" width="14" height="9" rx="2" fill="none" stroke="currentColor" stroke-width="2"/><path d="M8 11V8a4 4 0 0 1 8 0v3" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"/></svg>';
  let rows = null;
  let filter = 'all';

  async function load() {
    rows = await call('services');
    render();
  }
  function render() {
    const list0 = rows || [];
    $$('#svFilter button').forEach((b) => b.classList.toggle('active', b.dataset.v === filter));
    $('#svCount').innerHTML = t('sv.count', { n: N(list0.length), r: N(list0.filter((r) => r.status === 'running').length) });
    $('#svAdmin').innerHTML = state.init.isAdmin ? '' : `<div class="note">${t('sv.adminTip')}</div>`;
    // What ResourceLens does not offer for a service, and why (the app decides; the page only shows it).
    const locked = (why) => `<span class="sv-locked" title="${esc(t(`sv.no.${why}`))}">${LOCK_SVG}${esc(t('sv.locked'))}</span>`;
    const svBtn = (r, a) => `<button class="mini-btn" data-sv="${a}" data-n="${esc(r.name)}" data-d="${esc(r.display)}">${t(`sv.${a}`)}</button>`;
    const q = $('#svSearch').value.trim().toLowerCase();
    const list = list0.filter((r) => (filter === 'all' || (filter === 'running' ? r.status === 'running' : r.status !== 'running'))
      && (!q || r.name.toLowerCase().includes(q) || r.display.toLowerCase().includes(q) || (r.descr || '').toLowerCase().includes(q)));
    const stColor = { running: 'var(--good)', stopped: 'var(--muted)', starting: 'var(--warn)', stopping: 'var(--warn)', paused: 'var(--warn)' };
    const scroll = $('#svTable').scrollTop;
    $('#svTable').innerHTML = `<table><thead><tr><th>${t('col.name')}</th>${shown('services', 'descr') ? `<th>${t('col.display')}</th>` : ''}${shown('services', 'pid') ? `<th class="r">${t('col.pid')}</th>` : ''}<th>${t('col.status')}</th>${shown('services', 'startType') ? `<th>${t('col.startType')}</th>` : ''}<th></th></tr></thead><tbody>
    ${list.map((r) => `<tr>
      <td><b>${esc(r.display)}</b><div class="muted num" style="font-size:11.5px">${esc(r.name)}</div></td>
      ${shown('services', 'descr') ? `<td class="wrap">${esc(r.descr || '')}</td>` : ''}
      ${shown('services', 'pid') ? `<td class="r num">${r.pid ?? '—'}</td>` : ''}
      <td><span class="st-badge" style="--sc:${stColor[r.status] || 'var(--muted)'}">${esc(t(`sv.st.${r.status}`))}</span></td>
      ${shown('services', 'startType') ? `<td class="muted">${esc(t(`sv.t.${r.startType}`))}</td>` : ''}
      <td><div class="row-btns">
        ${r.status === 'running' ? (r.canStop ? svBtn(r, 'stop') + (r.canStart ? svBtn(r, 'restart') : '') : locked(r.noStop))
          : r.status === 'stopped' ? (r.canStart ? svBtn(r, 'start') : r.noStart === 'disabled' ? '' : locked(r.noStart)) : ''}
      </div></td>
    </tr>`).join('')}</tbody></table>`;
    $('#svTable').scrollTop = scroll;
    $$('#svTable [data-sv]').forEach((b) => b.addEventListener('click', async () => {
      const a = b.dataset.sv;
      const ok = await confirmDialog(t('sv.confirm', { a: t(`sv.${a}`), n: b.dataset.d }), b.dataset.n, t(`sv.${a}`), a !== 'start');
      if (!ok) return;
      $$('#svTable [data-sv]').forEach((x) => { x.disabled = true; }); // one request (and one Windows prompt) at a time
      const res = await call('serviceControl', { name: b.dataset.n, action: a });
      if (res.ok) toast(t('pa.done'));
      else if (res.error === 'uac-cancelled') toast(t('pa.err.uac-cancelled'));
      else if (res.error === 'protected') toast(t(`sv.no.${res.detail || 'protected'}`), 6000);
      else toast(res.error === 'failed' && res.detail ? `${t('pa.err.failed')} (${res.detail})` : t(`pa.err.${res.error}`), 6000);
      await load();
    }));
  }

  $$('#svFilter button').forEach((b) => b.addEventListener('click', () => { filter = b.dataset.v; render(); }));
  $('#svSearch').addEventListener('input', () => render());

  registerPage('services', { load, subtitle: () => '' }, { descr: 'col.display', pid: 'col.pid', startType: 'col.startType' });
})();
