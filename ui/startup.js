'use strict';
/* Startup apps page (moved out of app.js in 1.6.0; its strings stay in i18n-v3.js). */
(() => {
  let rows = null;

  async function load() {
    rows = await call('startupList');
    render();
  }
  function render() {
    const list = rows || [];
    $('#suCount').innerHTML = t('su.count', { n: N(list.length), e: N(list.filter((r) => r.enabled).length) });
    const needAdmin = list.some((r) => r.needsAdmin) && !state.init.isAdmin;
    $('#suTable').innerHTML = `<table><thead><tr><th>${t('col.name')}</th>${shown('startup', 'publisher') ? `<th>${t('col.publisher')}</th>` : ''}<th>${t('col.status')}</th>${shown('startup', 'source') ? `<th>${t('col.source')}</th>` : ''}<th></th></tr></thead><tbody>
    ${list.map((r) => `<tr data-id="${esc(r.id)}">
      <td><div class="icon-cell">${r.path ? `<img src="fileicon?p=${encodeURIComponent(r.path)}" data-ph="${esc((r.name || '?')[0].toUpperCase())}">` : `<span class="ph">${esc((r.name || '?')[0].toUpperCase())}</span>`}<div><b>${esc(r.descr || r.name)}</b><span title="${esc(r.command)}">${esc(r.path || r.command)}</span></div></div></td>
      ${shown('startup', 'publisher') ? `<td>${esc(r.publisher || '—')}</td>` : ''}
      <td><div class="su-status"><label class="switch" title="${r.enabled ? t('su.enabled') : t('su.disabled')}"><input type="checkbox" data-su="${esc(r.id)}" ${r.enabled ? 'checked' : ''} ${r.needsAdmin && !state.init.isAdmin ? 'disabled' : ''}><i></i></label><span class="muted">${r.enabled ? t('su.enabled') : t('su.disabled')}</span></div></td>
      ${shown('startup', 'source') ? `<td class="muted">${esc(t(`su.src.${r.source}`))}</td>` : ''}
      <td><div class="row-btns">${r.path ? `<button class="mini-btn" data-loc="${esc(r.path)}">${t('pa.openLoc')}</button>` : ''}</div></td>
    </tr>`).join('')}</tbody></table>${needAdmin ? `<div class="note" style="margin:10px">${t('su.adminNote')}</div>` : ''}`;
    $$('#suTable input[data-su]').forEach((el) => el.addEventListener('change', async () => {
      const res = await call('startupSet', { id: el.dataset.su, enabled: el.checked });
      if (!res.ok) { toast(t(`pa.err.${res.error}`), 4000); el.checked = !el.checked; return; }
      await load();
    }));
    $$('#suTable [data-loc]').forEach((b) => b.addEventListener('click', () => call('openFileLocation', { path: b.dataset.loc })));
  }

  registerPage('startup', { load, subtitle: () => '' }, { publisher: 'col.publisher', source: 'col.source' });
})();
