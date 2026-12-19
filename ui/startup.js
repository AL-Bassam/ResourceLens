'use strict';
/* Startup page: startup apps (switch on/off, delete the user's own entries and restore them), scheduled tasks
   outside Windows' own folder (read-only), and the deleted entries kept for restoring.
   Moved out of app.js in 1.6.0; the older strings stay in i18n-v3.js. API: startupList / startupSet, sys.*. */
(() => {
  Object.assign(I18N.ar, {
    'su.tab.apps': 'البرامج', 'su.tab.tasks': 'المهام المجدولة', 'su.tab.deleted': 'المحذوفة',
    'su.delete': 'حذف', 'su.deleteTitle': 'حذف «{n}» من بدء التشغيل؟',
    'su.deleteBody': 'سيُحذف هذا العنصر من بدء التشغيل الخاص بحسابك:\n{p}\n\nيحتفظ ResourceLens بنسخة منه في مجلد بياناته، ويمكنك استعادته من تبويب «المحذوفة». البرنامج نفسه لا يُحذف.',
    'su.deleted': 'حُذف العنصر من بدء التشغيل. يمكنك استعادته من تبويب «المحذوفة».',
    'su.cantDelete': 'يُحذف من هنا ما يخص حسابك فقط (مفتاح Run للمستخدم الحالي ومجلد بدء التشغيل الخاص بك). عناصر «كل المستخدمين» تُعطَّل فقط، وعنصر ResourceLens نفسه يُدار من الإعدادات.',
    'su.elevated': 'سيسألك ويندوز عن إذن المسؤول لهذا التغيير',
    'su.restore': 'استعادة', 'su.forget': 'إزالة من القائمة', 'su.restored': 'أُعيد العنصر إلى بدء التشغيل',
    'su.forgetTitle': 'إزالة «{n}» من قائمة المحذوفة؟', 'su.forgetBody': 'لن يمكن استعادته بعد ذلك. لا يغيّر هذا شيئاً في بدء التشغيل.',
    'su.deletedNote': 'العناصر التي حذفتها من بدء التشغيل الخاص بحسابك. تُحفظ أحدث {n} منها في مجلد بيانات ResourceLens، و«استعادة» تعيد العنصر إلى مكانه نفسه.',
    'su.deletedEmpty': 'لا توجد عناصر محذوفة.', 'su.deletedAt': 'حُذف', 'su.size': 'الحجم', 'su.what': 'العنصر',
    'su.deletedCount': '{n} عنصر محذوف',
    'su.err.own': 'عنصر ResourceLens نفسه يُدار من الإعدادات (البدء مع ويندوز).',
    'su.err.exists': 'يوجد الآن عنصر بالاسم نفسه في بدء التشغيل، فلم يُستبدل. احذفه أو أعد تسميته أولاً.',
    'su.err.too-large': 'الملف أكبر من أن يُحفظ نسخة منه للاستعادة (أكثر من 1 MB)، فلم يُحذف.',
    'su.err.unsupported': 'نوع هذا العنصر في السجل غير مألوف، فلم يُحذف.',
    'su.err.not-found': 'العنصر لم يعد موجوداً.', 'su.err.invalid': 'عنصر غير مقبول.',
    'su.err.elevated': 'ResourceLens يعمل الآن كمسؤول، فلا يحذف عناصر بدء التشغيل الخاصة بك ولا يستعيدها: مكانها وسجل المحذوفات يكتبهما أي برنامج بحسابك، وقد يُوجَّه الحذف أو الاستعادة إلى مجلد للنظام. افتح ResourceLens بلا صلاحيات المسؤول ثم أعد المحاولة؛ هذه العناصر لا تحتاج صلاحيات المسؤول.',
    'su.err.file-type': 'نوع هذا الملف لا يوضع عادةً في مجلد بدء التشغيل، فلا يحذفه ResourceLens ولا يستعيده. الأنواع المقبولة: lnk وurl وexe وbat وcmd وvbs.',
    'su.err.redirected': 'مجلد بدء التشغيل ليس في مكانه المعتاد داخل ملفك الشخصي (موجَّه إلى مكان آخر أو عبر رابط)، أو العنصر رابط، فلم يُغيَّر شيء.',
    'tk.note': 'المهام المجدولة التي تشغّل برامج تلقائياً، عدا مهام ويندوز نفسه (مجلد \\Microsoft). للعرض فقط: تُعدَّل أو تُحذف من «برنامج جدولة المهام» في ويندوز. المهام التي لا يسمح ويندوز لحسابك بقراءتها لا تظهر.',
    'tk.count': '{n} مهمة · {e} مفعّلة', 'tk.empty': 'لا توجد مهام مجدولة خارج مهام ويندوز.',
    'tk.unavailable': 'تعذّرت قراءة المهام المجدولة من ويندوز.', 'tk.truncated': 'القائمة طويلة جداً، فعُرض جزء منها فقط.',
    'tk.col.triggers': 'متى تعمل', 'tk.col.last': 'آخر تشغيل', 'tk.col.next': 'التشغيل التالي', 'tk.col.author': 'المنشئ',
    'tk.st.ready': 'جاهزة', 'tk.st.running': 'تعمل الآن', 'tk.st.disabled': 'معطّلة', 'tk.st.queued': 'في الانتظار', 'tk.st.unknown': 'غير معروفة',
    'tk.tr.event': 'عند حدث', 'tk.tr.time': 'مرة واحدة', 'tk.tr.daily': 'يومياً', 'tk.tr.weekly': 'أسبوعياً', 'tk.tr.monthly': 'شهرياً',
    'tk.tr.idle': 'عند الخمول', 'tk.tr.registration': 'عند الإنشاء', 'tk.tr.boot': 'عند بدء الجهاز', 'tk.tr.logon': 'عند تسجيل الدخول',
    'tk.tr.session': 'عند تغيّر الجلسة', 'tk.tr.other': 'أخرى', 'tk.tr.none': 'يدوياً فقط',
    'tk.sep': '، ', 'tk.ok': 'نجحت', 'tk.never': 'لم تعمل بعد', 'tk.com': 'إجراء COM',
  });
  Object.assign(I18N.en, {
    'su.tab.apps': 'Apps', 'su.tab.tasks': 'Scheduled tasks', 'su.tab.deleted': 'Deleted',
    'su.delete': 'Delete', 'su.deleteTitle': 'Delete “{n}” from startup?',
    'su.deleteBody': 'This item will be removed from your account’s startup:\n{p}\n\nResourceLens keeps a copy in its data folder, and you can restore it from the “Deleted” tab. The program itself is not deleted.',
    'su.deleted': 'Removed from startup. You can restore it from the “Deleted” tab.',
    'su.cantDelete': 'Only your own items can be deleted here (the current user’s Run key and your Startup folder). “All users” items can only be disabled, and ResourceLens’s own item is managed in Settings.',
    'su.elevated': 'Windows will ask for administrator permission for this change',
    'su.restore': 'Restore', 'su.forget': 'Remove from list', 'su.restored': 'The item is back in startup',
    'su.forgetTitle': 'Remove “{n}” from the deleted list?', 'su.forgetBody': 'It can no longer be restored afterwards. Nothing changes in startup.',
    'su.deletedNote': 'Items you deleted from your account’s startup. The newest {n} are kept in ResourceLens’s data folder, and Restore puts an item back in the same place.',
    'su.deletedEmpty': 'No deleted items.', 'su.deletedAt': 'Deleted', 'su.size': 'Size', 'su.what': 'Item',
    'su.deletedCount': '{n} deleted items',
    'su.err.own': 'ResourceLens’s own item is managed in Settings (Start with Windows).',
    'su.err.exists': 'An item with the same name is in startup now, so it was not replaced. Delete or rename that one first.',
    'su.err.too-large': 'The file is too large to keep a copy for restoring (over 1 MB), so it was not deleted.',
    'su.err.unsupported': 'This item’s registry type is unusual, so it was not deleted.',
    'su.err.not-found': 'The item no longer exists.', 'su.err.invalid': 'Item not accepted.',
    'su.err.elevated': 'ResourceLens is running as administrator, so it does not delete or restore your own startup items: where they live and the list of deleted items can be changed by any program running as you, and could point the delete or restore at a system folder. Open ResourceLens without administrator rights and try again; these items do not need administrator rights.',
    'su.err.file-type': 'This type of file does not normally belong in the Startup folder, so ResourceLens does not delete or restore it. Accepted types: .lnk, .url, .exe, .bat, .cmd and .vbs.',
    'su.err.redirected': 'The Startup folder is not in its usual place inside your profile (it is redirected elsewhere or reached through a link), or the item is a link, so nothing was changed.',
    'tk.note': 'Scheduled tasks that start programs automatically, except Windows’ own (the \\Microsoft folder). View only: change or delete them in Windows Task Scheduler. Tasks Windows does not let your account read are not shown.',
    'tk.count': '{n} tasks · {e} enabled', 'tk.empty': 'No scheduled tasks besides Windows’ own.',
    'tk.unavailable': 'The scheduled tasks could not be read from Windows.', 'tk.truncated': 'The list is very long; only part of it is shown.',
    'tk.col.triggers': 'When it runs', 'tk.col.last': 'Last run', 'tk.col.next': 'Next run', 'tk.col.author': 'Author',
    'tk.st.ready': 'Ready', 'tk.st.running': 'Running', 'tk.st.disabled': 'Disabled', 'tk.st.queued': 'Queued', 'tk.st.unknown': 'Unknown',
    'tk.tr.event': 'On an event', 'tk.tr.time': 'Once', 'tk.tr.daily': 'Daily', 'tk.tr.weekly': 'Weekly', 'tk.tr.monthly': 'Monthly',
    'tk.tr.idle': 'When idle', 'tk.tr.registration': 'When created', 'tk.tr.boot': 'At startup', 'tk.tr.logon': 'At sign-in',
    'tk.tr.session': 'On a session change', 'tk.tr.other': 'Other', 'tk.tr.none': 'Manually only',
    'tk.sep': ', ', 'tk.ok': 'Succeeded', 'tk.never': 'Has not run yet', 'tk.com': 'COM action',
  });

  const SHIELD = '<svg class="su-shield" viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3 5 6v5c0 4.4 3 8.3 7 9.5 4-1.2 7-5.1 7-9.5V6l-7-3Z" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round"/></svg>';
  const MAX_KEPT = 30;
  let tab = 'apps';
  let rows = null, tasks = null, deleted = null;

  const err = (e) => t(I18N.en[`su.err.${e}`] ? `su.err.${e}` : `pa.err.${e || 'failed'}`);
  const icon = (path, name) => path
    ? `<img src="fileicon?p=${encodeURIComponent(path)}" data-ph="${esc((name || '?')[0].toUpperCase())}">`
    : `<span class="ph">${esc((name || '?')[0].toUpperCase())}</span>`;

  async function load() {
    if (tab === 'apps') rows = await call('startupList');
    else if (tab === 'tasks') tasks = await call('sys.tasks');
    // The deleted list is small and its count is shown on every tab.
    deleted = await call('sys.startupDeleted');
    render();
  }

  function render() {
    $$('#suTabs button').forEach((b) => {
      b.classList.toggle('active', b.dataset.v === tab);
      if (b.dataset.v === 'deleted') b.innerHTML = `${esc(t('su.tab.deleted'))}${deleted?.length ? ` <span class="cnt">${deleted.length}</span>` : ''}`;
    });
    if (tab === 'apps') renderApps();
    else if (tab === 'tasks') renderTasks();
    else renderDeleted();
  }

  function renderApps() {
    const list = rows || [];
    $('#suNote').textContent = t('su.note');
    $('#suCount').innerHTML = t('su.count', { n: N(list.length), e: N(list.filter((r) => r.enabled).length) });
    const needAdmin = list.some((r) => r.needsAdmin) && !state.init.isAdmin;
    $('#suTable').innerHTML = `<table><thead><tr><th>${t('col.name')}</th>${shown('startup', 'publisher') ? `<th>${t('col.publisher')}</th>` : ''}<th>${t('col.status')}</th>${shown('startup', 'source') ? `<th>${t('col.source')}</th>` : ''}<th></th></tr></thead><tbody>
    ${list.map((r) => `<tr data-id="${esc(r.id)}">
      <td><div class="icon-cell">${icon(r.path, r.name)}<div><b>${esc(r.descr || r.name)}</b><span title="${esc(r.command)}">${esc(r.path || r.command)}</span></div></div></td>
      ${shown('startup', 'publisher') ? `<td>${esc(r.publisher || '—')}</td>` : ''}
      <td><div class="su-status"><label class="switch" title="${r.needsAdmin && !state.init.isAdmin ? esc(t('su.elevated')) : r.enabled ? t('su.enabled') : t('su.disabled')}"><input type="checkbox" data-su="${esc(r.id)}" ${r.enabled ? 'checked' : ''}><i></i></label><span class="muted">${r.enabled ? t('su.enabled') : t('su.disabled')}</span>${r.needsAdmin && !state.init.isAdmin ? `<span class="su-elev" title="${esc(t('su.elevated'))}">${SHIELD}</span>` : ''}</div></td>
      ${shown('startup', 'source') ? `<td class="muted">${esc(t(`su.src.${r.source}`))}</td>` : ''}
      <td><div class="row-btns">${r.path ? `<button class="mini-btn" data-loc="${esc(r.path)}">${t('pa.openLoc')}</button>` : ''}${r.canDelete
        ? `<button class="mini-btn su-del" data-del="${esc(r.id)}">${t('su.delete')}</button>`
        : `<button class="mini-btn" disabled title="${esc(t('su.cantDelete'))}">${t('su.delete')}</button>`}</div></td>
    </tr>`).join('')}</tbody></table>${needAdmin ? `<div class="note" style="margin:10px">${t('su.adminNote')}</div>` : ''}`;
    $$('#suTable input[data-su]').forEach((el) => el.addEventListener('change', async () => {
      $$('#suTable input[data-su]').forEach((x) => { x.disabled = true; }); // one request (and one Windows prompt) at a time
      const res = await call('startupSet', { id: el.dataset.su, enabled: el.checked });
      if (!res.ok) toast(res.error === 'failed' && res.detail ? `${t('pa.err.failed')} (${res.detail})` : err(res.error), 5000);
      await load();
    }));
    $$('#suTable [data-loc]').forEach((b) => b.addEventListener('click', () => call('openFileLocation', { path: b.dataset.loc })));
    $$('#suTable [data-del]').forEach((b) => b.addEventListener('click', async () => {
      const r = list.find((x) => x.id === b.dataset.del);
      if (!r) return;
      const ok = await confirmDialog(t('su.deleteTitle', { n: r.descr || r.name }), t('su.deleteBody', { p: r.source === 'folder' ? (r.path ? `${r.name} → ${r.path}` : r.name) : r.command || r.name }), t('su.delete'));
      if (!ok) return;
      const res = await call('sys.startupDelete', { id: r.id });
      if (res.ok) toast(t('su.deleted'), 4000);
      else toast(res.error === 'failed' && res.detail ? `${t('pa.err.failed')} (${res.detail})` : err(res.error), 6000);
      await load();
    }));
  }

  function result(code) {
    if (code == null) return '';
    if (code === 0) return t('tk.ok');
    const u = code >>> 0;
    if (u === 0x41303) return t('tk.never');
    if (u === 0x41301) return t('tk.st.running');
    return `0x${u.toString(16).toUpperCase()}`;
  }

  function renderTasks() {
    const res = tasks || { ok: true, tasks: [] };
    const list = res.tasks || [];
    $('#suNote').textContent = t('tk.note');
    $('#suCount').innerHTML = t('tk.count', { n: N(list.length), e: N(list.filter((r) => r.enabled).length) });
    if (!res.ok) { $('#suTable').innerHTML = `<div class="empty">${t('tk.unavailable')}</div>`; return; }
    if (!list.length) { $('#suTable').innerHTML = `<div class="empty">${t('tk.empty')}</div>`; return; }
    const stColor = { running: 'var(--good)', ready: 'var(--good)', disabled: 'var(--muted)', queued: 'var(--warn)', unknown: 'var(--muted)' };
    $('#suTable').innerHTML = `<table><thead><tr><th>${t('col.name')}</th><th>${t('col.status')}</th><th>${t('tk.col.triggers')}</th><th>${t('tk.col.last')}</th><th>${t('tk.col.next')}</th><th>${t('tk.col.author')}</th><th></th></tr></thead><tbody>
    ${list.map((r) => `<tr>
      <td><div class="icon-cell">${icon(r.path, r.name)}<div><b>${esc(r.name)}</b><span title="${esc(r.command || '')}">${esc(r.folder)}${r.command ? ` · ${esc(r.command === 'com' ? t('tk.com') : r.command)}` : ''}</span></div></div></td>
      <td><span class="st-badge" style="--sc:${stColor[r.state] || 'var(--muted)'}">${esc(t(`tk.st.${r.state}`))}</span></td>
      <td class="muted">${esc(r.triggers?.length ? r.triggers.map((k) => t(`tk.tr.${k}`)).join(t('tk.sep')) : t('tk.tr.none'))}</td>
      <td class="num">${r.lastRun ? esc(fmtTime(r.lastRun, { date: true })) : '—'}<div class="muted" style="font-size:11.5px">${esc(result(r.lastResult))}</div></td>
      <td class="num">${r.nextRun ? esc(fmtTime(r.nextRun, { date: true })) : '—'}</td>
      <td class="muted">${esc(r.author || '—')}</td>
      <td><div class="row-btns">${r.path ? `<button class="mini-btn" data-loc="${esc(r.path)}">${t('pa.openLoc')}</button>` : ''}</div></td>
    </tr>`).join('')}</tbody></table>${res.truncated ? `<div class="note" style="margin:10px">${t('tk.truncated')}</div>` : ''}`;
    $$('#suTable [data-loc]').forEach((b) => b.addEventListener('click', () => call('openFileLocation', { path: b.dataset.loc })));
  }

  function renderDeleted() {
    const list = deleted || [];
    $('#suNote').textContent = t('su.deletedNote', { n: MAX_KEPT });
    $('#suCount').innerHTML = t('su.deletedCount', { n: N(list.length) });
    if (!list.length) { $('#suTable').innerHTML = `<div class="empty">${t('su.deletedEmpty')}</div>`; return; }
    $('#suTable').innerHTML = `<table><thead><tr><th>${t('su.what')}</th><th>${t('col.source')}</th><th>${t('su.deletedAt')}</th><th></th></tr></thead><tbody>
    ${list.map((r) => `<tr>
      <td><b>${esc(r.name)}</b><div class="muted path" title="${esc(r.command || r.file)}">${esc(r.command || r.file)}${r.size != null ? ` · ${fmtBytes(r.size)}` : ''}</div></td>
      <td class="muted">${esc(t(`su.src.${r.source}`))}</td>
      <td class="num">${esc(fmtTime(r.deletedAt, { date: true }))}</td>
      <td><div class="row-btns"><button class="mini-btn" data-restore="${esc(r.key)}">${t('su.restore')}</button><button class="mini-btn" data-forget="${esc(r.key)}" data-n="${esc(r.name)}">${t('su.forget')}</button></div></td>
    </tr>`).join('')}</tbody></table>`;
    $$('#suTable [data-restore]').forEach((b) => b.addEventListener('click', async () => {
      const res = await call('sys.startupRestore', { key: b.dataset.restore });
      if (res.ok) toast(t('su.restored'));
      else toast(res.error === 'failed' && res.detail ? `${t('pa.err.failed')} (${res.detail})` : err(res.error), 6000);
      await load();
    }));
    $$('#suTable [data-forget]').forEach((b) => b.addEventListener('click', async () => {
      if (!await confirmDialog(t('su.forgetTitle', { n: b.dataset.n }), t('su.forgetBody'), t('su.forget'))) return;
      const res = await call('sys.startupForget', { key: b.dataset.forget });
      if (!res.ok) toast(err(res.error), 4000);
      await load();
    }));
  }

  $$('#suTabs button').forEach((b) => b.addEventListener('click', () => { tab = b.dataset.v; render(); load(); }));

  registerPage('startup', { load, subtitle: () => '' }, { publisher: 'col.publisher', source: 'col.source' });
})();
