'use strict';
/* Process management without administrator rights: multi-select with bulk actions, a parent/child tree view, suspend
   and resume, control of a program's windows (with a "drag onto a window" picker), the programs holding a file, a
   Windows Explorer restart, and grouping by user.
   Plugs into app.js through renderLive (wrapped, like renderRec in safety.js), PROC_MENU_EXT and HOST_EVENTS.
   Every process is named to the app by its PID and start time together; the app re-checks both before acting. */
(() => {
  Object.assign(I18N.ar, {
    'pm.view.tree': 'الشجرة',
    'pm.sel': '{n} محدّدة', 'pm.clear': 'إلغاء التحديد', 'pm.end': 'إنهاء', 'pm.prio': 'الأولوية', 'pm.suspend': 'إيقاف مؤقت', 'pm.resume': 'استئناف',
    'pm.group': 'تجميع حسب المستخدم', 'pm.pick': 'تحديد نافذة', 'pm.pickTip': 'اضغط على هذه الأيقونة واسحب المؤشر فوق أي نافذة ثم أفلته: يُحدَّد البرنامج الذي تنتمي إليه',
    'pm.locked': 'من يقفل ملفاً؟', 'pm.lockedTip': 'اختر ملفاً لترى البرامج التي تفتحه الآن', 'pm.restartExp': 'إعادة تشغيل المستكشف',
    'pm.expandAll': 'فتح الكل', 'pm.collapseAll': 'طي الكل', 'pm.more': ' و{n} أخرى',
    'pm.suspendedTag': 'موقوفة مؤقتاً', 'pm.resumeLink': 'استئناف',
    'pm.banner': 'أوقف ResourceLens مؤقتاً {n} من العمليات. تعود إلى العمل بـ«استئناف»، وتُستأنف كلها تلقائياً حين تُغلق ResourceLens.', 'pm.resumeAll': 'استئناف الكل',
    'pm.exited': 'انتهت عملية موقوفة أثناء توقفها: {n}',
    'pm.cfm.end': 'إنهاء {n} من العمليات؟', 'pm.cfm.endBody': 'ستُغلق فوراً دون أن تسأل عن حفظ العمل: {names}.', 'pm.cfm.endBtn': 'إنهاء {n}',
    'pm.cfm.prio': 'تغيير أولوية {n} من العمليات إلى «{p}»؟', 'pm.cfm.prioBody': 'يغيّر ذلك أولوية الجدولة لهذه العمليات حتى تُغلق: {names}.', 'pm.cfm.prioBtn': 'تغيير الأولوية',
    'pm.cfm.suspend': 'إيقاف {n} من العمليات مؤقتاً؟', 'pm.cfm.suspendBody': 'تتجمّد كل خيوطها فلا تستجيب نوافذها حتى تستأنفها: {names}. تُستأنف تلقائياً إذا أُغلق ResourceLens.', 'pm.cfm.suspendBtn': 'إيقاف مؤقت',
    'pm.cfm.resume': 'استئناف {n} من العمليات؟', 'pm.cfm.resumeBody': 'تعمل من جديد: {names}.', 'pm.cfm.resumeBtn': 'استئناف',
    'pm.res.ok': 'تمّ على {n}', 'pm.res.part': 'تمّ على {done} ولم يتمّ على {failed}: {why}', 'pm.res.none': 'لم يتمّ شيء: {why}',
    'pm.err.self': 'هذه ResourceLens نفسها أو إحدى عملياتها، ولا تتصرف فيها.', 'pm.err.critical': 'عملية أساسية في ويندوز: لا يتصرف فيها ResourceLens.',
    'pm.err.session0': 'عملية نظام (الجلسة 0)، لا يتصرف فيها ResourceLens.', 'pm.err.not-yours': 'تخص مستخدماً آخر أو حساب نظام: لا يتصرف فيها ResourceLens.',
    'pm.err.shell': 'من مكوّنات الواجهة أو النظام (مثل المستكشف وDWM)؛ تجميدها يُوقف سطح المكتب، فلا يُوقفها ResourceLens.',
    'pm.err.changed': 'تغيّرت العملية منذ آخر تحديث (رقمها صار لبرنامج آخر). حدّث القائمة.', 'pm.err.not-running': 'العملية لم تعد تعمل.',
    'pm.err.not-suspended': 'ليست من العمليات التي أوقفها ResourceLens.', 'pm.err.access-denied': 'رفض ويندوز الطلب.', 'pm.err.failed': 'تعذّر تنفيذ الطلب.',
    'pm.err.invalid': 'طلب غير صالح.', 'pm.err.window-gone': 'النافذة لم تعد موجودة.', 'pm.err.window-mismatch': 'هذه النافذة لا تنتمي إلى العملية المحددة.',
    'pm.err.no-file': 'الملف غير موجود.', 'pm.err.directory': 'هذا مجلد؛ اختر ملفاً.', 'pm.err.busy': 'هناك إعادة تشغيل جارية.',
    'pm.err.not-confirmed': 'لم يُؤكَّد الطلب.', 'pm.err.not-back': 'لم يعد المستكشف خلال المهلة. افتح مدير المهام (Ctrl+Shift+Esc) ← «تشغيل مهمة جديدة» ← explorer.exe.',
    'pm.err.cancelled': 'أُلغي.', 'pm.err.not-held': 'اضغط على الأيقونة واسحب دون أن ترفع زر الفأرة.', 'pm.err.no-window': 'لم تُفلت فوق نافذة.',
    'pm.win.title': 'نوافذ العملية', 'pm.win.none': 'لا توجد نوافذ ظاهرة لهذه العملية.', 'pm.win.show': 'إظهار', 'pm.win.minimize': 'تصغير', 'pm.win.maximize': 'تكبير',
    'pm.win.restore': 'استعادة', 'pm.win.close': 'إغلاق', 'pm.win.topmost': 'تثبيت فوق الكل', 'pm.win.untopmost': 'إلغاء التثبيت',
    'pm.win.min': 'مصغّرة', 'pm.win.max': 'مكبّرة', 'pm.win.top': 'فوق الكل', 'pm.win.cloaked': 'على سطح مكتب افتراضي آخر',
    'pm.win.note': '«إغلاق» يطلب من البرنامج أن يُغلق نفسه (كزر ×)، فقد يسألك عن حفظ عملك ولا يُنهى قسراً. «إنهاء» في أعلى كل عملية هو الإنهاء القسري.',
    'pm.win.close2': 'إغلاق النافذة', 'pm.win.noShow': 'لم يسمح ويندوز بإحضارها للمقدمة؛ ربما تظهر وامضة في شريط المهام.',
    'pm.pick.hint': 'اسحب فوق النافذة المطلوبة ثم أفلت الزر (Esc للإلغاء)', 'pm.pick.over': 'فوق: {n}', 'pm.pick.refused': 'لا يمكن التحكم بها: {n}',
    'pm.lk.title': 'من يقفل هذا الملف؟', 'pm.lk.none': 'لا يوجد برنامج يقفل هذا الملف الآن.', 'pm.lk.end': 'إنهاء المحدد', 'pm.lk.rescan': 'فحص من جديد',
    'pm.lk.other': 'ملف آخر…', 'pm.lk.hint': 'تُعرض البرامج والخدمات التي يُبلّغ عنها «مدير إعادة التشغيل» (Restart Manager) في ويندوز لهذا الملف وحده. لا تُعدَّد مقابض الملفات ولا تُغلق.',
    'pm.lk.t0': 'برنامج', 'pm.lk.t1': 'برنامج بنافذة', 'pm.lk.t2': 'برنامج', 'pm.lk.t3': 'خدمة', 'pm.lk.t4': 'المستكشف', 'pm.lk.t5': 'برنامج طرفية', 'pm.lk.t1000': 'نظام',
    'pm.lk.cant': 'لا يمكن إنهاؤه',
    'pm.ex.title': 'إعادة تشغيل مستكشف Windows؟', 'pm.ex.body': 'سيختفي شريط المهام وسطح المكتب ونوافذ مستكشف الملفات لثوانٍ ثم تعود. تُغلق نوافذ المستكشف المفتوحة وقد تتوقف عملية نسخ جارية فيها. يُطلب أولاً الإغلاق الهادئ عبر «مدير إعادة التشغيل» (RmShutdown/RmRestart)، وإن لم يعد المستكشف يُنهى القديم ويُشغَّل جديد، ثم يُتحقق من عودته.',
    'pm.ex.go': 'إعادة التشغيل', 'pm.ex.running': 'جارٍ إعادة تشغيل المستكشف…', 'pm.ex.ok': 'عاد المستكشف للعمل',
    'pm.ex.s.restart-manager': 'عبر مدير إعادة التشغيل', 'pm.ex.s.terminate': 'بإنهاء النسخة القديمة', 'pm.ex.s.launch': 'بتشغيل explorer.exe',
    'pm.grp.unknown': 'مستخدم غير معروف (محمي)', 'pm.grp.mine': 'حسابك', 'pm.grp.n': '{n} عملية',
    'pm.menu.windows': 'نوافذ العملية…', 'pm.menu.suspend': 'إيقاف مؤقت (تجميد)', 'pm.menu.resume': 'استئناف', 'pm.menu.noSuspend': 'الإيقاف المؤقت غير متاح لهذه العملية',
    'pm.close': 'إغلاق', 'pm.user': 'المستخدم', 'pm.refresh': 'تحديث',
  });
  Object.assign(I18N.en, {
    'pm.view.tree': 'Tree',
    'pm.sel': '{n} selected', 'pm.clear': 'Clear selection', 'pm.end': 'End', 'pm.prio': 'Priority', 'pm.suspend': 'Suspend', 'pm.resume': 'Resume',
    'pm.group': 'Group by user', 'pm.pick': 'Pick a window', 'pm.pickTip': 'Press this icon and drag the pointer over any window, then let go: the program it belongs to is selected',
    'pm.locked': 'Who locks a file?', 'pm.lockedTip': 'Choose a file to see which programs have it open', 'pm.restartExp': 'Restart Explorer',
    'pm.expandAll': 'Expand all', 'pm.collapseAll': 'Collapse all', 'pm.more': ' and {n} more',
    'pm.suspendedTag': 'suspended', 'pm.resumeLink': 'resume',
    'pm.banner': 'ResourceLens has suspended {n} process(es). Resume them here; all of them are resumed automatically when ResourceLens exits.', 'pm.resumeAll': 'Resume all',
    'pm.exited': 'A suspended process ended while suspended: {n}',
    'pm.cfm.end': 'End {n} processes?', 'pm.cfm.endBody': 'They close immediately, without asking to save work: {names}.', 'pm.cfm.endBtn': 'End {n}',
    'pm.cfm.prio': 'Set the priority of {n} processes to "{p}"?', 'pm.cfm.prioBody': 'This changes the scheduling priority of these processes until they close: {names}.', 'pm.cfm.prioBtn': 'Set priority',
    'pm.cfm.suspend': 'Suspend {n} processes?', 'pm.cfm.suspendBody': 'All their threads freeze and their windows stop responding until you resume them: {names}. They are resumed automatically if ResourceLens exits.', 'pm.cfm.suspendBtn': 'Suspend',
    'pm.cfm.resume': 'Resume {n} processes?', 'pm.cfm.resumeBody': 'They run again: {names}.', 'pm.cfm.resumeBtn': 'Resume',
    'pm.res.ok': 'Done for {n}', 'pm.res.part': 'Done for {done}, not done for {failed}: {why}', 'pm.res.none': 'Nothing was done: {why}',
    'pm.err.self': 'This is ResourceLens itself or one of its processes; it does not act on them.', 'pm.err.critical': 'A core Windows process: ResourceLens does not act on it.',
    'pm.err.session0': 'A system process (session 0): ResourceLens does not act on it.', 'pm.err.not-yours': 'It belongs to another user or a system account: ResourceLens does not act on it.',
    'pm.err.shell': 'Part of the desktop shell or the system (such as Explorer and DWM); freezing it would freeze the desktop, so ResourceLens does not suspend it.',
    'pm.err.changed': 'The process changed since the last refresh (its number now belongs to another program). Refresh the list.', 'pm.err.not-running': 'The process is no longer running.',
    'pm.err.not-suspended': 'ResourceLens did not suspend this process.', 'pm.err.access-denied': 'Windows refused the request.', 'pm.err.failed': 'The request failed.',
    'pm.err.invalid': 'Invalid request.', 'pm.err.window-gone': 'The window no longer exists.', 'pm.err.window-mismatch': 'This window does not belong to the chosen process.',
    'pm.err.no-file': 'The file does not exist.', 'pm.err.directory': 'That is a folder; choose a file.', 'pm.err.busy': 'A restart is already running.',
    'pm.err.not-confirmed': 'The request was not confirmed.', 'pm.err.not-back': 'Explorer did not come back in time. Open Task Manager (Ctrl+Shift+Esc), choose "Run new task", and run explorer.exe.',
    'pm.err.cancelled': 'Cancelled.', 'pm.err.not-held': 'Press the icon and drag without releasing the mouse button.', 'pm.err.no-window': 'You did not release over a window.',
    'pm.win.title': 'Windows of the process', 'pm.win.none': 'This process has no visible windows.', 'pm.win.show': 'Show', 'pm.win.minimize': 'Minimize', 'pm.win.maximize': 'Maximize',
    'pm.win.restore': 'Restore', 'pm.win.close': 'Close', 'pm.win.topmost': 'Always on top', 'pm.win.untopmost': 'Not on top',
    'pm.win.min': 'minimized', 'pm.win.max': 'maximized', 'pm.win.top': 'always on top', 'pm.win.cloaked': 'on another virtual desktop',
    'pm.win.note': '"Close" asks the program to close itself (like the x button), so it may ask to save your work and is not forced to end. "End" at the top of each process is the forced end.',
    'pm.win.close2': 'Close window', 'pm.win.noShow': 'Windows did not let it come to the front; it may flash in the taskbar instead.',
    'pm.pick.hint': 'Drag over the window you want, then release the button (Esc cancels)', 'pm.pick.over': 'Over: {n}', 'pm.pick.refused': 'Cannot be controlled: {n}',
    'pm.lk.title': 'Who locks this file?', 'pm.lk.none': 'No program has this file open right now.', 'pm.lk.end': 'End selected', 'pm.lk.rescan': 'Scan again',
    'pm.lk.other': 'Another file…', 'pm.lk.hint': 'Lists the applications and services Windows Restart Manager reports for this one file. File handles are not enumerated or closed.',
    'pm.lk.t0': 'program', 'pm.lk.t1': 'program with a window', 'pm.lk.t2': 'program', 'pm.lk.t3': 'service', 'pm.lk.t4': 'Explorer', 'pm.lk.t5': 'console program', 'pm.lk.t1000': 'system',
    'pm.lk.cant': 'cannot be ended',
    'pm.ex.title': 'Restart Windows Explorer?', 'pm.ex.body': 'The taskbar, the desktop and File Explorer windows disappear for a few seconds and come back. Open Explorer windows are closed and a file copy running in one may stop. First a graceful shutdown is requested through Restart Manager (RmShutdown/RmRestart); if Explorer does not come back, the old one is ended and a new one started, and its return is verified.',
    'pm.ex.go': 'Restart', 'pm.ex.running': 'Restarting Explorer…', 'pm.ex.ok': 'Explorer is back',
    'pm.ex.s.restart-manager': 'through Restart Manager', 'pm.ex.s.terminate': 'by ending the old one', 'pm.ex.s.launch': 'by starting explorer.exe',
    'pm.grp.unknown': 'Unknown user (protected)', 'pm.grp.mine': 'your account', 'pm.grp.n': '{n} processes',
    'pm.menu.windows': 'Windows of this process…', 'pm.menu.suspend': 'Suspend (freeze)', 'pm.menu.resume': 'Resume', 'pm.menu.noSuspend': 'Suspend is not available for this process',
    'pm.close': 'Close', 'pm.user': 'User', 'pm.refresh': 'Refresh',
  });

  const st = {
    sel: new Set(),            // 'pid:started' of the selected processes (details and tree views)
    anchor: null,
    users: new Map(), usersAt: 0, usersBusy: false, me: '', never: new Set(),
    susp: [], suspJson: '[]', suspAt: 0, suspBusy: false, resumedByUs: new Set(),
    group: false, groupCollapsed: new Set(), treeCollapsed: new Set(),
    pick: { active: false, hover: null, timer: 0 },
    busy: false,
  };
  const sig = { bar: '', banner: '' }; // what the tool bar and the banner show now (repainted only when it changes)
  const PRIOS = ['high', 'above', 'normal', 'below', 'idle'];
  const keyOf = (i) => `${i.pid}:${i.started}`;
  const sep = () => (lang() === 'ar' ? '، ' : ', ');
  const errText = (code) => { const k = `pm.err.${code}`; const s = t(k); return s === k ? t('pm.err.failed') : s; };
  const ICON = {
    pause: '<svg viewBox="0 0 24 24"><path d="M8 5v14M16 5v14" stroke="currentColor" stroke-width="3" stroke-linecap="round"/></svg>',
    cross: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><circle cx="12" cy="12" r="7"/><path d="M12 2v6M12 16v6M2 12h6M16 12h6"/></svg>',
    lock: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><rect x="5" y="11" width="14" height="9" rx="2"/><path d="M8 11V8a4 4 0 0 1 8 0v3"/></svg>',
    restart: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M20 12a8 8 0 1 1-2.5-5.8"/><path d="M20 4v5h-5"/></svg>',
    users: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><circle cx="9" cy="8" r="3.5"/><path d="M2.5 20a6.5 6.5 0 0 1 13 0M16 5a3.5 3.5 0 0 1 0 7M18 14.5a6.5 6.5 0 0 1 3.5 5.5"/></svg>',
    play: '<svg viewBox="0 0 24 24"><path d="M7 4.5v15l12-7.5z" fill="currentColor"/></svg>',
  };

  /* ---------------- data from the live push ---------------- */
  function allInst() {
    const out = [];
    for (const p of state.live?.processes || []) {
      const known = state.procIndex.get(p.nid);
      const descr = known?.descr ?? descrCache.get(p.nid) ?? null;
      for (const i of p.instances || []) out.push({ ...i, nid: p.nid, name: p.name, descr, hasIcon: known ? known.hasIcon : true, path: known?.path });
    }
    return out;
  }
  const instMap = () => new Map(allInst().map((i) => [keyOf(i), i]));
  function selected() {
    const m = instMap(), out = [];
    for (const k of [...st.sel]) { const i = m.get(k); if (i) out.push(i); else st.sel.delete(k); }
    return out;
  }
  const suspKeys = () => new Set(st.susp.map((s) => `${s.pid}:${s.started}`));
  const isSusp = (i) => suspKeys().has(keyOf(i));
  function nameList(items) {
    const names = [...new Set(items.map((i) => appName(i)))];
    return names.slice(0, 8).join(sep()) + (names.length > 8 ? t('pm.more', { n: names.length - 8 }) : '');
  }
  const procRef = (i) => ({ pid: i.pid, started: i.started });

  /* ---------------- owners and the suspended list (small, cached) ---------------- */
  async function refreshUsers() {
    if (st.usersBusy || Date.now() - st.usersAt < 8000) return;
    st.usersBusy = true;
    try {
      const first = st.usersAt === 0;
      const r = await call('proc.users');
      st.users = new Map((r.users || []).map((u) => [`${u.pid}:${u.started}`, u]));
      st.me = r.me || '';
      st.never = new Set((r.neverSuspend || []).map((s) => s.toLowerCase()));
      st.usersAt = Date.now();
      if (first || st.group) renderLive();
    } catch { /* the page keeps working without owners */ } finally { st.usersBusy = false; }
  }
  async function refreshSusp(force) {
    if (st.suspBusy || (!force && Date.now() - st.suspAt < 1500)) return;
    st.suspBusy = true;
    try {
      const r = await call('proc.suspended');
      st.suspAt = Date.now();
      const json = JSON.stringify(r.items || []);
      if (json !== st.suspJson) {
        const now = new Set((r.items || []).map((s) => `${s.pid}:${s.started}`));
        for (const old of st.susp) {
          const k = `${old.pid}:${old.started}`;
          if (!now.has(k) && !st.resumedByUs.has(k)) toast(t('pm.exited', { n: `${old.name} (${old.pid})` }), 5000);
          st.resumedByUs.delete(k);
        }
        st.suspJson = json;
        st.susp = r.items || [];
        renderLive();
      }
    } catch { /* ignore */ } finally { st.suspBusy = false; }
  }
  const userOf = (i) => st.users.get(keyOf(i));
  /** Whether Suspend should be offered for a process (the app decides again, with the reasons). */
  function suspendable(i) {
    const u = userOf(i);
    const base = (i.name || '').replace(/\.exe$/i, '').toLowerCase();
    return !(u && !u.mine) && !st.never.has(base) && base !== 'resourcelens' && i.started > 0;
  }

  /* ---------------- rendering: wraps renderLive ---------------- */
  const baseRender = renderLive;
  renderLive = function () {
    if (state.liveView === 'tree' && !shown('live', 'details')) state.liveView = 'apps';
    if (state.liveView === 'tree') renderTree(); else baseRender();
    if (state.liveView === 'details') decorateDetails();
    renderBar();
    renderBanner();
    if (state.live) { refreshSusp(false); if (state.liveView !== 'apps' || st.group) refreshUsers(); }
  };
  renderLive.fetching = baseRender.fetching;

  function decorateDetails() {
    const table = $('#liveTable table');
    if (!table) return;
    const byPid = new Map(allInst().map((i) => [i.pid, i]));
    const head = $('thead tr', table);
    head.insertAdjacentHTML('afterbegin', '<th class="pm-chk"><input type="checkbox" data-pm="all"></th>');
    const susp = suspKeys();
    const rows = $$('tbody tr[data-pid]', table);
    let cols = head.children.length;
    for (const tr of rows) {
      const i = byPid.get(+tr.dataset.pid);
      tr.insertAdjacentHTML('afterbegin', '<td class="pm-chk"><input type="checkbox" data-pm="row"></td>');
      if (!i) continue;
      const k = keyOf(i);
      tr.dataset.k = k;
      const on = st.sel.has(k);
      tr.classList.toggle('pm-sel', on);
      tr.classList.remove('selected');
      $('input', tr).checked = on;
      if (susp.has(k)) {
        tr.classList.add('pm-susp');
        $('b', tr.children[1])?.insertAdjacentHTML('afterend', suspTag(i));
      }
      const u = userOf(i);
      if (u?.user) tr.title = `${t('pm.user')}: ${u.user}`;
    }
    const all = $('input[data-pm="all"]', head);
    all.checked = rows.length > 0 && rows.every((tr) => st.sel.has(tr.dataset.k));
    if (st.group && st.usersAt) groupRows(table, rows, cols);
  }
  const suspTag = (i) => `<span class="pm-tag">${ICON.pause}${esc(t('pm.suspendedTag'))}<button data-pm-resume="${keyOf(i)}">${esc(t('pm.resumeLink'))}</button></span>`;

  function groupRows(table, rows, cols) {
    const byUser = new Map();
    const map = instMap();
    for (const tr of rows) {
      const i = map.get(tr.dataset.k || '');
      const u = i ? userOf(i) : null;
      const key = u?.user || '';
      if (!byUser.has(key)) byUser.set(key, { mine: !!u?.mine, trs: [], cpu: 0, mem: 0 });
      const g = byUser.get(key);
      g.trs.push(tr);
      if (i) { g.cpu += i.cpu; g.mem += i.mem; }
    }
    const order = [...byUser.entries()].sort((a, b) => (b[1].mine - a[1].mine) || (a[0] === '') - (b[0] === '') || (b[1].cpu - a[1].cpu));
    const body = $('tbody', table);
    for (const [user, g] of order) {
      const open = !st.groupCollapsed.has(user);
      const tr = document.createElement('tr');
      tr.className = `pm-group ${open ? 'open' : ''}`;
      tr.dataset.user = user;
      const label = user ? `${esc(user)}${g.mine ? ` <span class="muted">(${esc(t('pm.grp.mine'))})</span>` : ''}` : esc(t('pm.grp.unknown'));
      tr.innerHTML = `<td colspan="${cols}"><span class="pm-gn"><span class="caret">›</span><bdi>${label}</bdi><span class="pm-gm"><bdi>${esc(t('pm.grp.n', { n: g.trs.length }))}</bdi> · <bdi class="num">${esc(fmtPct(g.cpu))}</bdi> · <bdi class="num">${esc(fmtBytes(g.mem))}</bdi></span></span></td>`;
      body.appendChild(tr);
      for (const r of g.trs) { r.classList.toggle('hidden', !open); body.appendChild(r); }
    }
  }

  /* ---------------- tree view ---------------- */
  function renderTree() {
    const l = state.live;
    const host = $('#liveTable');
    $('#liveNote').textContent = l && !l.perProcessNetwork && state.settings.trackNetwork ? t('live.netAdmin') : '';
    $('#liveView').classList.remove('hidden');
    $('#btnEndTask').classList.toggle('hidden', !shown('live', 'endTask'));
    $$('#liveView button').forEach((b) => b.classList.toggle('active', b.dataset.v === state.liveView));
    $('#btnEndTask').disabled = !state.liveSel;
    if (!l) { host.innerHTML = `<div class="empty">${t('loading')}</div>`; return; }
    if (!state.procRows && !renderLive.fetching) {
      renderLive.fetching = true;
      call('processes', { from: state.boot, to: Date.now(), limit: 1000 }).then((r) => { cacheProcs(r); renderLive(); }).catch(() => {});
    }
    const rows = allInst();
    const byPid = new Map(rows.map((r) => [r.pid, r]));
    const kids = new Map();
    const roots = [];
    for (const r of rows) {
      const par = r.parentPid && r.parentPid !== r.pid ? byPid.get(r.parentPid) : null;
      // the parent must have started before the child, or its number has been reused by another program
      if (par && par.started && r.started && par.started <= r.started) { if (!kids.has(par.pid)) kids.set(par.pid, []); kids.get(par.pid).push(r); } else roots.push(r);
    }
    const q = $('#liveSearch').value.trim().toLowerCase();
    let keep = null;
    if (q) {
      keep = new Set();
      for (const r of rows) {
        if (!(r.name.toLowerCase().includes(q) || (r.descr || '').toLowerCase().includes(q) || String(r.pid) === q)) continue;
        for (let c = r, n = 0; c && n < 64; n++) { keep.add(c.pid); const p = c.parentPid ? byPid.get(c.parentPid) : null; c = p && p.started <= c.started ? p : null; }
      }
    }
    const byCpu = (a, b) => (b.cpu - a.cpu) || (b.mem - a.mem) || a.name.localeCompare(b.name);
    const m = { mem: Math.max(1, ...rows.map((p) => p.mem)), cpu: Math.max(0.01, ...rows.map((p) => p.cpu)) };
    const susp = suspKeys();
    const out = [];
    const seen = new Set();
    const walk = (r, depth) => {
      if (seen.has(r.pid) || (keep && !keep.has(r.pid))) return;
      seen.add(r.pid);
      const k = keyOf(r);
      const ch = (kids.get(r.pid) || []).filter((c) => !keep || keep.has(c.pid)).sort(byCpu);
      const open = !!keep || !st.treeCollapsed.has(k);
      const on = st.sel.has(k);
      const sus = susp.has(k);
      const u = userOf(r);
      out.push(`<tr data-kind="proc" data-nid="${r.nid}" data-pid="${r.pid}" data-k="${k}" class="${on ? 'pm-sel' : ''} ${sus ? 'pm-susp' : ''}"${u?.user ? ` title="${esc(t('pm.user'))}: ${esc(u.user)}"` : ''}>
        <td class="pm-chk"><input type="checkbox" data-pm="row" ${on ? 'checked' : ''}></td>
        <td><div class="pm-tn" style="padding-inline-start:${Math.min(depth, 14) * 18}px">
          ${ch.length ? `<span class="caret ${open ? 'open' : ''}" data-pm-caret="${k}">›</span>` : '<span class="caret"></span>'}
          ${icon(r)}<div class="pm-nm"><b>${esc(appName(r))}${sus ? suspTag(r) : ''}</b><span><bdi class="num">PID ${r.pid}</bdi>${r.detail || r.title ? ` · ${esc(r.detail || r.title)}` : ''}${ch.length && !open ? ` · <span class="pm-kids">+${ch.length}</span>` : ''}</span></div></div></td>
        ${liveCells(r, m)}</tr>`);
      if (open) for (const c of ch) walk(c, depth + 1);
    };
    for (const r of roots.sort(byCpu)) walk(r, 0);
    const cols = liveCols().filter((c) => c.key !== 'name');
    const scroll = host.scrollTop;
    host.innerHTML = `<table><thead><tr><th class="pm-chk"></th><th>${esc(t('col.name'))}</th>${cols.map((c) => `<th class="${c.r ? 'r' : ''}">${esc(t(c.label))}</th>`).join('')}</tr></thead><tbody>${out.join('')}</tbody></table>`;
    host.scrollTop = scroll;
  }

  /* ---------------- tool bar + banner ---------------- */
  function renderBar() {
    const bar = $('#pmBar');
    const procView = state.liveView === 'details' || state.liveView === 'tree';
    const items = procView ? selected() : [];
    const sel = items.length;
    const html = [];
    if (procView && sel) {
      html.push(`<span class="pm-count">${esc(t('pm.sel', { n: sel }))}</span>`);
      html.push(`<button class="btn danger" data-pm-act="end">${esc(t('pm.end'))}</button>`);
      html.push(`<button class="btn" data-pm-act="prio">${esc(t('pm.prio'))} ▾</button>`);
      html.push(`<button class="btn" data-pm-act="suspend">${ICON.pause}${esc(t('pm.suspend'))}</button>`);
      html.push(`<button class="btn" data-pm-act="resume">${ICON.play}${esc(t('pm.resume'))}</button>`);
      html.push(`<button class="btn" data-pm-act="clear">${esc(t('pm.clear'))}</button>`);
      html.push('<span class="pm-div"></span>');
    }
    if (state.liveView === 'tree') {
      html.push(`<button class="btn" data-pm-act="expand">${esc(t('pm.expandAll'))}</button><button class="btn" data-pm-act="collapse">${esc(t('pm.collapseAll'))}</button>`);
    }
    if (state.liveView === 'details') html.push(`<button class="btn ${st.group ? 'on' : ''}" data-pm-act="group">${ICON.users}${esc(t('pm.group'))}</button>`);
    html.push('<span class="pm-sp"></span>');
    if (st.pick.active) html.push(`<span class="pm-pickstat ${st.pick.hover?.error ? 'refused' : ''}">${esc(pickText())}</span>`);
    html.push(`<button class="btn pm-cross" id="pmPick" title="${esc(t('pm.pickTip'))}">${ICON.cross}${esc(t('pm.pick'))}</button>`);
    html.push(`<button class="btn" data-pm-act="locked" title="${esc(t('pm.lockedTip'))}">${ICON.lock}${esc(t('pm.locked'))}</button>`);
    html.push(`<button class="btn" data-pm-act="explorer" ${st.busy ? 'disabled' : ''}>${ICON.restart}${esc(t('pm.restartExp'))}</button>`);
    // app.js shows its own "End task" again on every repaint; with several rows selected the bar's buttons replace it
    if (procView && sel > 1) $('#btnEndTask').classList.add('hidden');
    const next = html.join('');
    if (sig.bar === next) return;
    sig.bar = next;
    bar.innerHTML = next;
  }
  function pickText() {
    const h = st.pick.hover;
    if (!h) return t('pm.pick.hint');
    const n = `${(h.name || '').replace(/\.exe$/i, '') || '?'}${h.title ? ` — ${h.title}` : ''}`;
    return h.error ? t('pm.pick.refused', { n: `${n} (${errText(h.error)})` }) : t('pm.pick.over', { n });
  }

  function renderBanner() {
    const b = $('#pmBanner');
    if (!st.susp.length) { b.classList.add('hidden'); b.innerHTML = ''; sig.banner = ''; return; }
    b.classList.remove('hidden');
    const next = `${ICON.pause}<span>${esc(t('pm.banner', { n: st.susp.length }))}</span>
      ${st.susp.slice(0, 12).map((s) => `<span class="pm-susp-chip">${esc(s.name)} <bdi class="num">${s.pid}</bdi><button class="mini-btn" data-pm-resume="${s.pid}:${s.started}">${esc(t('pm.resumeLink'))}</button></span>`).join('')}
      <button class="btn" data-pm-act="resumeAll">${esc(t('pm.resumeAll'))}</button>`;
    if (sig.banner !== next) { sig.banner = next; b.innerHTML = next; }
  }

  /* ---------------- actions ---------------- */
  const reload = () => { st.suspAt = 0; refreshSusp(true); setTimeout(() => call('live').then((l) => l && onLive(l)).catch(() => {}), 500); };

  function report(res, items) {
    if (!res || res.ok === undefined && !res.results) { toast(errText(res?.error), 5000); return; }
    if (res.error && !res.results) { toast(errText(res.error), 5000); return; }
    const why = () => {
      const bad = (res.results || []).find((r) => !r.ok);
      const who = bad ? items.find((i) => i.pid === bad.pid) : null;
      return `${who ? `${appName(who)} — ` : ''}${errText(bad?.error)}`;
    };
    if (!res.failed) toast(t('pm.res.ok', { n: res.done }));
    else if (res.done) toast(t('pm.res.part', { done: res.done, failed: res.failed, why: why() }), 7000);
    else toast(t('pm.res.none', { why: why() }), 7000);
  }

  async function bulk(action, items, extra = {}) {
    if (!items.length) return;
    const n = items.length, names = nameList(items);
    const [title, body, ok, danger] = {
      end: [t('pm.cfm.end', { n }), t('pm.cfm.endBody', { names }), t('pm.cfm.endBtn', { n }), true],
      priority: [t('pm.cfm.prio', { n, p: t(`prio.${extra.level}`) }), t('pm.cfm.prioBody', { names }), t('pm.cfm.prioBtn'), false],
      suspend: [t('pm.cfm.suspend', { n }), t('pm.cfm.suspendBody', { names }), t('pm.cfm.suspendBtn'), false],
      resume: [t('pm.cfm.resume', { n }), t('pm.cfm.resumeBody', { names }), t('pm.cfm.resumeBtn'), false],
    }[action];
    if (!await confirmDialog(title, body, ok, danger)) return;
    await runBulk(action, items, extra);
  }
  async function runBulk(action, items, extra = {}) {
    if (action === 'resume') for (const i of items) st.resumedByUs.add(keyOf(i));
    let res;
    try { res = await call('proc.bulk', { action, ...extra, items: items.map(procRef) }); } catch (e) { toast(e.message, 5000); return; }
    report(res, items);
    if (action === 'end') for (const r of res.results || []) if (r.ok) for (const i of items) if (i.pid === r.pid) st.sel.delete(keyOf(i));
    reload();
  }
  async function single(action, i) {
    const res = await call(action === 'suspend' ? 'proc.suspend' : 'proc.resume', procRef(i)).catch((e) => ({ ok: false, error: 'failed', detail: e.message }));
    if (action === 'resume') st.resumedByUs.add(keyOf(i));
    if (res?.ok) toast(t('pa.done')); else toast(errText(res?.error), 6000);
    reload();
  }
  async function resumeKey(k) {
    const [pid, started] = k.split(':').map(Number);
    st.resumedByUs.add(k);
    const res = await call('proc.resume', { pid, started }).catch(() => null);
    if (!res?.ok) toast(errText(res?.error), 5000);
    reload();
  }

  function showMenu(x, y, items) {
    const menu = $('#ctx');
    menu.innerHTML = items.map(([k, label, cls]) => k === '-' ? '<hr>' : k === 'label'
      ? `<div class="muted ctx-label">${esc(label)}</div>` : `<button data-k="${k}" class="${cls || ''}">${esc(label)}</button>`).join('');
    menu.classList.remove('hidden');
    const r = menu.getBoundingClientRect();
    menu.style.left = `${Math.max(8, Math.min(x, window.innerWidth - r.width - 8))}px`;
    menu.style.top = `${Math.max(8, Math.min(y, window.innerHeight - r.height - 8))}px`;
    return new Promise((resolve) => {
      $$('button', menu).forEach((b) => b.addEventListener('click', () => { menu.classList.add('hidden'); resolve(b.dataset.k); }));
    });
  }
  async function bulkMenu(x, y) {
    const items = selected();
    if (!items.length) return;
    const k = await showMenu(x, y, [
      ['end', t('pm.cfm.endBtn', { n: items.length }), 'danger'], ['-'],
      ['label', t('pm.prio')], ...PRIOS.map((p) => [`prio:${p}`, t(`prio.${p}`), 'sub']), ['-'],
      ['suspend', t('pm.suspend')], ['resume', t('pm.resume')],
    ]);
    if (k === 'end') bulk('end', items);
    else if (k.startsWith('prio:')) bulk('priority', items, { level: k.slice(5) });
    else bulk(k, items);
  }

  /* ---------------- clicks on the table, the tool bar and the banner ---------------- */
  function rangeSelect(tr) {
    const order = $$('#liveTable tbody tr[data-k]:not(.hidden)').map((r) => r.dataset.k);
    const a = order.indexOf(st.anchor), b = order.indexOf(tr.dataset.k);
    if (a < 0 || b < 0) { st.sel.add(tr.dataset.k); return; }
    for (const k of order.slice(Math.min(a, b), Math.max(a, b) + 1)) st.sel.add(k);
  }
  function currentLiveSel(i) { state.liveSel = { kind: 'proc', nid: i.nid, pid: i.pid, name: i.name }; }

  function onTableClick(e) {
    if (state.liveView !== 'details' && state.liveView !== 'tree') return;
    const resume = e.target.closest('[data-pm-resume]');
    if (resume) { e.stopImmediatePropagation(); resumeKey(resume.dataset.pmResume); return; }
    const grp = e.target.closest('tr.pm-group');
    if (grp) { const u = grp.dataset.user; if (st.groupCollapsed.has(u)) st.groupCollapsed.delete(u); else st.groupCollapsed.add(u); renderLive(); return; }
    if (e.target.closest('input[data-pm="all"]')) {
      const on = e.target.checked;
      for (const tr of $$('#liveTable tbody tr[data-k]:not(.hidden)')) { if (on) st.sel.add(tr.dataset.k); else st.sel.delete(tr.dataset.k); }
      e.stopImmediatePropagation(); renderLive(); return;
    }
    const tr = e.target.closest('tbody tr[data-k]');
    if (!tr) return;
    if (e.target.closest('[data-open]')) return;
    e.stopImmediatePropagation();
    const k = tr.dataset.k;
    const caret = e.target.closest('[data-pm-caret]');
    if (caret) { if (st.treeCollapsed.has(k)) st.treeCollapsed.delete(k); else st.treeCollapsed.add(k); renderLive(); return; }
    if (e.target.closest('input[data-pm="row"]') || e.ctrlKey || e.metaKey) { if (st.sel.has(k)) st.sel.delete(k); else st.sel.add(k); st.anchor = k; }
    else if (e.shiftKey && st.anchor) { rangeSelect(tr); }
    else { st.sel = new Set([k]); st.anchor = k; }
    const i = instMap().get(k);
    if (i) currentLiveSel(i);
    renderLive();
  }
  function onTableMenu(e) {
    if (state.liveView !== 'details' && state.liveView !== 'tree') return;
    const tr = e.target.closest('tbody tr[data-k]');
    if (!tr) return;
    const k = tr.dataset.k;
    if (!st.sel.has(k)) st.sel = new Set([k]);
    st.anchor = k;
    const i = instMap().get(k);
    if (i) currentLiveSel(i);
    if (st.sel.size > 1) { e.preventDefault(); e.stopImmediatePropagation(); renderLive(); bulkMenu(e.clientX, e.clientY); return; }
    if (state.liveView === 'tree') {
      // the tree rows have no handlers of app.js: open the same menu as the details list
      e.preventDefault(); e.stopImmediatePropagation(); renderLive(); showProcMenu(e.clientX, e.clientY, state.liveSel);
    }
  }

  function onBarClick(e) {
    const b = e.target.closest('[data-pm-act]');
    const res = e.target.closest('[data-pm-resume]');
    if (res) { resumeKey(res.dataset.pmResume); return; }
    if (!b) return;
    const act = b.dataset.pmAct;
    const items = selected();
    if (act === 'end') bulk('end', items);
    else if (act === 'suspend') bulk('suspend', items);
    else if (act === 'resume') bulk('resume', items);
    else if (act === 'prio') {
      const r = b.getBoundingClientRect();
      showMenu(lang() === 'ar' ? r.right - 160 : r.left, r.bottom + 4, PRIOS.map((p) => [`prio:${p}`, t(`prio.${p}`)])).then((k) => bulk('priority', items, { level: k.slice(5) }));
    } else if (act === 'clear') { st.sel.clear(); renderLive(); }
    else if (act === 'group') { st.group = !st.group; if (st.group) refreshUsers(); renderLive(); }
    else if (act === 'expand') { st.treeCollapsed.clear(); renderLive(); }
    else if (act === 'collapse') { for (const i of allInst()) st.treeCollapsed.add(keyOf(i)); renderLive(); }
    else if (act === 'resumeAll') { const all = st.susp.map((s) => ({ pid: s.pid, started: s.started, name: s.name })); runBulk('resume', all.map((s) => ({ ...s, key: `${s.pid}:${s.started}` }))); }
    else if (act === 'locked') lockersDialog();
    else if (act === 'explorer') restartExplorer();
  }

  /* ---------------- dialogs ---------------- */
  function openDialog(title, bodyHtml, buttons = '') {
    const scrim = document.createElement('div');
    scrim.className = 'modal-scrim pm-scrim';
    scrim.innerHTML = `<div class="modal pm-modal" role="dialog"><h3></h3><div class="pm-body"></div><div class="btn-row">${buttons}<button class="btn" data-pm-close>${esc(t('pm.close'))}</button></div></div>`;
    $('h3', scrim).textContent = title;
    $('.pm-body', scrim).innerHTML = bodyHtml;
    document.body.appendChild(scrim);
    const d = { el: scrim, timer: 0, onClose: null, body: $('.pm-body', scrim) };
    d.close = () => { clearInterval(d.timer); scrim.remove(); d.onClose?.(); };
    scrim.addEventListener('click', (e) => { if (e.target === scrim || e.target.closest('[data-pm-close]')) d.close(); });
    return d;
  }

  /* windows of one or more processes (also the result of the picker) */
  async function windowsDialog(procs, focusHwnd) {
    const d = openDialog(t('pm.win.title'), '');
    const paint = async () => {
      const blocks = [];
      for (const p of procs) {
        const live = instMap().get(`${p.pid}:${p.started}`);
        const sus = suspKeys().has(`${p.pid}:${p.started}`);
        const res = await call('proc.windows', { pid: p.pid, started: p.started }).catch(() => ({ ok: false, error: 'failed' }));
        const wins = res.ok ? res.windows : [];
        const ph = live ? icon(live) : `<span class="ph">${esc((p.name || '?')[0].toUpperCase())}</span>`;
        const rows = !res.ok ? `<div class="pm-empty">${esc(errText(res.error))}</div>`
          : wins.length ? wins.map((w) => `<div class="pm-win ${w.hwnd === focusHwnd ? 'focus' : ''}">
              <span class="pm-wt" title="${esc(w.title)}">${esc(w.title)}</span>
              <span class="pm-ws">${[w.minimized ? t('pm.win.min') : '', w.maximized ? t('pm.win.max') : '', w.topmost ? t('pm.win.top') : '', w.cloaked ? t('pm.win.cloaked') : ''].filter(Boolean).join(' · ')}</span>
              <span class="pm-wb">${['show', 'minimize', 'maximize', 'restore', 'close', w.topmost ? 'untopmost' : 'topmost'].map((a) =>
                `<button class="mini-btn ${a === 'close' ? 'danger' : ''}" data-pm-w="${a}" data-pid="${p.pid}" data-started="${p.started}" data-h="${w.hwnd}">${esc(t(`pm.win.${a}`))}</button>`).join('')}</span></div>`).join('')
          : `<div class="pm-empty">${esc(t('pm.win.none'))}</div>`;
        blocks.push(`<div class="pm-proc"><div class="pm-proc-h">${ph}<b>${esc(live ? appName(live) : (p.name || '').replace(/\.exe$/i, ''))}</b><bdi class="muted num">PID ${p.pid}</bdi>
            ${sus ? `<span class="pm-tag">${ICON.pause}${esc(t('pm.suspendedTag'))}</span>` : ''}<span class="pm-sp"></span>
            <button class="mini-btn" data-pm-p="${sus ? 'resume' : 'suspend'}" data-pid="${p.pid}" data-started="${p.started}">${esc(sus ? t('pm.resume') : t('pm.suspend'))}</button>
            <button class="mini-btn danger" data-pm-p="end" data-pid="${p.pid}" data-started="${p.started}">${esc(t('pm.end'))}</button></div>${rows}</div>`);
      }
      if (!d.el.isConnected) return;
      d.body.innerHTML = `<p class="pm-hint">${esc(t('pm.win.note'))}</p>${blocks.join('')}`;
    };
    d.body.addEventListener('click', async (e) => {
      const w = e.target.closest('[data-pm-w]');
      const pb = e.target.closest('[data-pm-p]');
      if (w) {
        const res = await call('proc.window', { pid: +w.dataset.pid, started: +w.dataset.started, hwnd: +w.dataset.h, action: w.dataset.pmW }).catch(() => ({ ok: false, error: 'failed' }));
        if (!res.ok) toast(errText(res.error), 5000);
        else if (w.dataset.pmW === 'show' && !res.foreground) toast(t('pm.win.noShow'), 4500);
        setTimeout(paint, 450);
      } else if (pb) {
        const ref = { pid: +pb.dataset.pid, started: +pb.dataset.started };
        const it = { ...ref, name: procs.find((p) => p.pid === ref.pid)?.name || '' };
        if (pb.dataset.pmP === 'end') {
          if (!await confirmDialog(t('pm.cfm.end', { n: 1 }), t('pm.cfm.endBody', { names: `${it.name} (${it.pid})` }), t('pm.cfm.endBtn', { n: 1 }), true)) return;
          await runBulk('end', [{ ...it, key: `${it.pid}:${it.started}` }]);
          d.close();
        } else {
          if (pb.dataset.pmP === 'resume') st.resumedByUs.add(`${ref.pid}:${ref.started}`);
          const res = await call(pb.dataset.pmP === 'suspend' ? 'proc.suspend' : 'proc.resume', ref).catch(() => ({ ok: false, error: 'failed' }));
          if (!res.ok) toast(errText(res.error), 6000);
          await refreshSusp(true);
          paint();
        }
      }
    });
    await paint();
    d.timer = setInterval(paint, 2500);
    return d;
  }

  /* who holds a file */
  async function lockersDialog() {
    let pick;
    try { pick = await call('pickFile'); } catch (e) { toast(e.message, 5000); return; }
    if (!pick?.ok) return;
    const d = openDialog(t('pm.lk.title'), '', `<button class="btn" data-pm-lk="other">${esc(t('pm.lk.other'))}</button><button class="btn" data-pm-lk="rescan">${esc(t('pm.lk.rescan'))}</button><button class="btn danger-solid" data-pm-lk="end" disabled>${esc(t('pm.lk.end'))}</button>`);
    let path = pick.path, list = [];
    const endBtn = $('[data-pm-lk="end"]', d.el);
    const chosen = () => $$('input[data-pm-lk-i]:checked', d.body).map((c) => list[+c.dataset.pmLkI]);
    const paint = async () => {
      d.body.innerHTML = `<p class="pm-hint">${esc(t('pm.lk.hint'))}</p><p class="pm-path">${esc(path)}</p><div class="pm-empty">…</div>`;
      const res = await call('proc.lockers', { path }).catch(() => ({ ok: false, error: 'failed' }));
      if (!d.el.isConnected) return;
      list = res.ok ? res.lockers : [];
      const rows = !res.ok ? `<div class="pm-empty">${esc(errText(res.error))}</div>`
        : list.length ? `<div class="pm-list">${list.map((l, n) => `<label class="pm-lk"><input type="checkbox" data-pm-lk-i="${n}" ${l.canEnd ? '' : 'disabled'}>
            <div class="pm-lt"><b>${esc(l.name || '?')}</b> <bdi class="muted num">PID ${l.pid}</bdi><span>${esc(t(`pm.lk.t${l.type}`) === `pm.lk.t${l.type}` ? '' : t(`pm.lk.t${l.type}`))}${l.canEnd ? '' : ` · ${esc(t('pm.lk.cant'))}: ${esc(errText(l.refused))}`}</span></div></label>`).join('')}</div>`
          : `<div class="pm-empty">${esc(t('pm.lk.none'))}</div>`;
      d.body.innerHTML = `<p class="pm-hint">${esc(t('pm.lk.hint'))}</p><p class="pm-path">${esc(path)}</p>${rows}`;
      endBtn.disabled = true;
    };
    d.body.addEventListener('change', () => { endBtn.disabled = chosen().length === 0; });
    d.el.addEventListener('click', async (e) => {
      const b = e.target.closest('[data-pm-lk]');
      if (!b) return;
      if (b.dataset.pmLk === 'rescan') paint();
      else if (b.dataset.pmLk === 'other') { const r = await call('pickFile').catch(() => null); if (r?.ok) { path = r.path; paint(); } }
      else if (b.dataset.pmLk === 'end') {
        const items = chosen().map((l) => ({ pid: l.pid, started: l.started, name: l.name }));
        const names = [...new Set(items.map((i) => i.name))].slice(0, 8).join(sep());
        if (!await confirmDialog(t('pm.cfm.end', { n: items.length }), t('pm.cfm.endBody', { names }), t('pm.cfm.endBtn', { n: items.length }), true)) return;
        const res = await call('proc.bulk', { action: 'end', items: items.map(procRef) }).catch((er) => ({ ok: false, error: 'failed', detail: er.message }));
        report(res, items);
        setTimeout(() => { paint(); reload(); }, 700);
      }
    });
    await paint();
  }

  async function restartExplorer() {
    if (st.busy) return;
    if (!await confirmDialog(t('pm.ex.title'), t('pm.ex.body'), t('pm.ex.go'), true)) return;
    st.busy = true; renderBar();
    toast(t('pm.ex.running'), 30000);
    let res;
    try { res = await call('proc.restartExplorer', { confirm: true }); } catch (e) { res = { ok: false, error: 'failed', detail: e.message }; }
    st.busy = false; renderBar();
    const steps = (res?.steps || []).map((s) => t(`pm.ex.s.${String(s).split(':')[0]}`)).filter((s, n, a) => a.indexOf(s) === n).join(sep());
    if (res?.ok) toast(`${t('pm.ex.ok')}${steps ? ` (${steps})` : ''}`, 6000);
    else toast(errText(res?.error), 12000);
  }

  /* ---------------- drag onto a window ---------------- */
  function endPick() {
    st.pick.active = false; st.pick.hover = null;
    clearTimeout(st.pick.timer);
    document.body.classList.remove('pm-picking');
    renderBar();
  }
  async function beginPick(e) {
    if (e.button !== 0 || st.pick.active) return;
    e.preventDefault();
    let r;
    try { r = await call('pickWindow', { phase: 'begin' }); } catch { return; }
    if (!r?.ok) { toast(errText(r?.error), 4000); return; }
    st.pick.active = true; st.pick.hover = null;
    document.body.classList.add('pm-picking');
    st.pick.timer = setTimeout(endPick, 35_000);
    renderBar();
  }
  HOST_EVENTS.pickHover = (d) => { if (!st.pick.active) return; st.pick.hover = d; renderBar(); };
  HOST_EVENTS.pickResult = (d) => {
    const wasActive = st.pick.active;
    endPick();
    if (!wasActive || d?.error === 'cancelled') return;
    if (!d?.ok) {
      // released over nothing, or over a program that may not be controlled (the reason is shown with its name)
      const who = (d?.name || '').replace(/\.exe$/i, '');
      toast(d?.pid ? `${who ? `${who}: ` : ''}${errText(d.error)}` : errText(d?.error), 6000);
      return;
    }
    const k = `${d.pid}:${d.started}`;
    if (instMap().has(k) && (state.liveView === 'details' || state.liveView === 'tree')) { st.sel = new Set([k]); st.anchor = k; renderLive(); }
    windowsDialog([{ pid: d.pid, started: d.started, name: d.name }], d.hwnd);
  };

  /* ---------------- context menu entries for one process ---------------- */
  PROC_MENU_EXT.push((sel, app, inst) => {
    if (sel.kind === 'app') {
      const procs = (app?.instances || []).map((i) => ({ pid: i.pid, started: i.started, name: app.name })).filter((p) => p.started);
      return procs.length ? [{ key: 'pm-win', label: t('pm.menu.windows'), run: () => windowsDialog(procs.slice(0, 12)) }] : [];
    }
    if (!inst || !inst.started) return [];
    const full = { ...inst, name: app?.name || sel.name, nid: sel.nid };
    const items = [{ key: 'pm-win', label: t('pm.menu.windows'), run: () => windowsDialog([{ pid: inst.pid, started: inst.started, name: full.name }]) }];
    if (isSusp(inst)) items.push({ key: 'pm-res', label: t('pm.menu.resume'), run: () => single('resume', inst) });
    else if (suspendable(full)) items.push({ key: 'pm-sus', label: t('pm.menu.suspend'), run: () => single('suspend', inst) });
    else items.push({ key: 'pm-nosus', label: t('pm.menu.noSuspend'), cls: 'disabled', run: () => {} });
    return items;
  });

  /* ---------------- wiring ---------------- */
  ON_INIT.push(() => {
    const host = $('#liveTable');
    host.addEventListener('click', onTableClick, true);
    host.addEventListener('contextmenu', onTableMenu, true);
    $('#pmBar').addEventListener('click', onBarClick);
    $('#pmBanner').addEventListener('click', onBarClick);
    $('#pmBar').addEventListener('pointerdown', (e) => { if (e.target.closest('#pmPick')) beginPick(e); });
    $('#pmBar').addEventListener('mousedown', (e) => { if (e.target.closest('#pmPick')) e.preventDefault(); }); // no text selection while dragging
    document.addEventListener('keydown', (e) => {
      if (e.key === 'Escape' && st.pick.active) { call('pickWindow', { phase: 'cancel' }).catch(() => {}); endPick(); return; }
      if (state.page !== 'live' || e.target.closest('input:not([data-pm]), textarea')) return;
      if (e.key === 'Escape' && st.sel.size && !$('.modal-scrim:not(.hidden)')) { st.sel.clear(); renderLive(); return; }
      if (e.key === 'Delete' && st.sel.size > 1 && (state.liveView === 'details' || state.liveView === 'tree')) { e.stopImmediatePropagation(); e.preventDefault(); bulk('end', selected()); }
      else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'a' && (state.liveView === 'details' || state.liveView === 'tree')) {
        e.preventDefault();
        for (const tr of $$('#liveTable tbody tr[data-k]:not(.hidden)')) st.sel.add(tr.dataset.k);
        renderLive();
      }
    }, true);
    renderBar();
  });
})();
