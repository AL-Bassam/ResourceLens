'use strict';
/* Safety and privacy: pausing the recording, apps whose window titles are never recorded, the ACPI temperature source,
   the backups taken before a history-file update, the elevated logon task an earlier version left, and the texts for
   what the app refuses to do to a service.
   Plugs into app.js through ON_INIT, HOST_EVENTS, settingsPart() and renderRec. */
(() => {
  Object.assign(I18N.ar, {
    'pz.pause': 'إيقاف التسجيل مؤقتاً', 'pz.resume': 'استئناف التسجيل', 'pz.resumeNow': 'استئناف التسجيل الآن', 'pz.resumed': 'استُؤنف التسجيل',
    'pz.pauseFor': 'إيقاف التسجيل مؤقتاً', 'pz.15m': '15 دقيقة', 'pz.1h': 'ساعة', 'pz.restart': 'حتى إعادة تشغيل البرنامج', 'pz.manual': 'حتى أستأنفه',
    'pz.until': 'التسجيل متوقف حتى {t}', 'pz.untilRestart': 'التسجيل متوقف حتى إعادة تشغيل البرنامج', 'pz.untilManual': 'التسجيل متوقف حتى تستأنفه',
    'pz.title': 'إيقاف التسجيل مؤقتاً',
    'pz.hint': 'أثناء الإيقاف لا يُحفظ شيء في السجل: لا عينات ولا عمليات ولا عناوين نوافذ ولا أحداث. العرض المباشر والتنبيهات وقواعد العمليات تستمر. يُطبَّق فوراً دون «حفظ».',
    'pv.title': 'الخصوصية', 'pv.desc': 'تحكّم فيما يُحفظ في السجل. كل البيانات تبقى على جهازك.',
    'pv.exclude': 'تطبيقات لا تُسجَّل عناوين نوافذها',
    'pv.excludeHint': 'مثل مدير كلمات المرور أو تطبيق البنك. يبقى استهلاك التطبيق مسجَّلاً، لكن عنوان نافذته لا يُقرأ ولا يُحفظ.',
    'pv.add': 'إضافة', 'pv.placeholder': 'اسم الملف التنفيذي، مثل KeePass.exe', 'pv.remove': 'إزالة من القائمة', 'pv.empty': 'لا توجد تطبيقات مستثناة.',
    'pv.badName': 'اكتب اسم ملف تنفيذي صحيحاً، مثل KeePass.exe', 'pv.exists': 'التطبيق موجود في القائمة', 'pv.full': 'القائمة ممتلئة ({n} تطبيقاً)',
    'pv.note': 'العناوين التي سُجّلت قبل إضافة التطبيق تبقى في السجل إلى أن تنقضي مدة الاحتفاظ أو تحذف السجل.',
    'pv.titlesOff': 'تسجيل عناوين النوافذ مغلق لكل التطبيقات، فلا حاجة إلى القائمة الآن.',
    'acpi.title': 'حرارة المعالج من منطقة ACPI الحرارية',
    'acpi.hint': 'مصدر تقريبي لحرارة المعالج يقدّمه البرنامج الثابت للجهاز. قراءته على الأجهزة المحمولة تُوقظ متحكم اللوحة مع كل عينة، ولذلك يُغلق تلقائياً حين توجد بطارية.',
    'acpi.autoOff': 'تلقائي على هذا الجهاز = مغلق (فيه بطارية).', 'acpi.autoOn': 'تلقائي على هذا الجهاز = مفعّل (لا بطارية فيه).',
    'acpi.auto': 'تلقائي', 'acpi.on': 'مفعّل', 'acpi.off': 'مغلق',
    'acpi.noticeTitle': 'حرارة المعالج لم تعد تُقرأ',
    'acpi.noticeBody': 'في هذا الإصدار أصبحت قراءة منطقة ACPI الحرارية مغلقة افتراضياً على الأجهزة التي فيها بطارية، لأن قراءتها تُوقظ متحكم اللوحة مع كل عينة. على هذا الجهاز كانت هي المصدر الوحيد لحرارة المعالج، فلن تُسجَّل حرارته ما لم تُعد تفعيلها. يمكنك تغيير ذلك لاحقاً من الإعدادات ← المقاييس.',
    'acpi.turnOn': 'إعادة تفعيل القراءة', 'acpi.keepOff': 'إبقاؤها مغلقة', 'acpi.enabled': 'أُعيد تفعيل قراءة منطقة ACPI الحرارية',
    'at.noticeTitle': 'مهمة بدء قديمة بصلاحيات المسؤول',
    'at.noticeBody': 'أزال هذا الإصدار خيار «البدء مع Windows كمسؤول». المهمة التي أنشأها إصدار سابق ما زالت مسجّلة: عند كل تسجيل دخول تشغّل ResourceLens بصلاحيات المسؤول دون أن يسألك Windows، من مجلد يستطيع أي برنامج يعمل بحسابك أن يغيّر ما فيه. ننصح بإزالتها (يطلب Windows موافقة المسؤول مرة واحدة). يبقى التشغيل التلقائي العادي، ويمكنك تشغيل ResourceLens كمسؤول يدوياً متى احتجت تسجيل الشبكة لكل عملية.',
    'at.later': 'ليس الآن',
    'at.title': 'مهمة البدء القديمة بصلاحيات المسؤول ما زالت مسجّلة',
    'at.hint': 'أنشأها إصدار سابق لخيار «البدء مع Windows كمسؤول» الذي أُزيل. ما دامت موجودة يبدأ ResourceLens بصلاحيات المسؤول عند كل تسجيل دخول دون سؤال. إزالتها تحتاج موافقة المسؤول مرة واحدة.',
    'at.remove': 'إزالة مهمة البدء القديمة', 'at.removed': 'أُزيلت مهمة البدء القديمة',
    'at.notOurs': 'مهمة البدء المسجّلة باسم ResourceLens ليست المهمة التي أنشأها ResourceLens لحسابك (أو تعذّر التحقق منها)، فلم يغيّرها.',
    'bk.title': 'نسخ احتياطية من السجل',
    'bk.hint': 'تُؤخذ تلقائياً قبل أي تحديث لبنية ملف السجل، ويُحتفظ بأحدث {n} منها فقط. يمكنك حذفها لتوفير المساحة.',
    'bk.delete': 'حذف', 'bk.confirm': 'حذف هذه النسخة الاحتياطية نهائياً؟', 'bk.deleted': 'حُذفت النسخة الاحتياطية', 'bk.version': 'بنية الإصدار {v}',
    'sv.locked': 'محمية',
    'sv.no.protected': 'خدمة يحميها ويندوز نفسه (مكافحة البرمجيات الخبيثة أو خدمة نظام محمية)، ولا يوقفها ResourceLens.',
    'sv.no.critical': 'خدمة أساسية في ويندوز: إيقافها يعطّل الجلسة أو تسجيل الدخول أو النظام، ولا يوقفها ResourceLens.',
    'sv.no.security': 'خدمة أمنية (الجدار الناري، الحماية من الفيروسات، BitLocker، ‏IPsec، بيانات الاعتماد أو سجل الأحداث)، ولا يوقفها ResourceLens.',
    'sv.no.servicing': 'خدمة تحديث أو نسخ احتياطي أو توقيت (Windows Update، المثبّت، النسخ الاحتياطي ولقطات الظل، ضبط الوقت): إيقافها أثناء عملها قد يترك تحديثاً أو نسخة احتياطية ناقصة، فلا يوقفها ResourceLens.',
    'sv.no.unverified': 'تعذّر التحقق من العملية التي تعمل فيها هذه الخدمة، فلا يوقفها ResourceLens.',
    'sv.no.per-user': 'خدمة خاصة بكل مستخدم على حدة، ولا يتحكم بها ResourceLens.',
    'sv.no.not-win32': 'ليست خدمة عادية (تعريف جهاز)، ولا يتحكم بها ResourceLens.',
    'sv.no.disabled': 'الخدمة معطّلة، وتشغيلها يتطلب تغيير نوع بدئها أولاً.',
    'sv.no.exposes': 'تشغيل هذه الخدمة يفتح الجهاز للشبكة أو للتحكم عن بُعد، ولا يشغّلها ResourceLens.',
    'sv.no.not-stoppable': 'هذه الخدمة لا تقبل الإيقاف.', 'sv.no.invalid': 'اسم الخدمة غير مقبول.',
    'pa.err.invalid': 'طلب غير صالح.', 'pa.err.protected': 'هذا الهدف محمي ولا يتصرف فيه ResourceLens.', 'pa.err.not-found': 'الخدمة لم تعد موجودة.',
    'pa.err.timeout': 'أُرسل الطلب، لكن الخدمة لم تصل إلى الحالة المطلوبة في الوقت المحدد.',
    'pa.err.busy': 'هناك طلب صلاحيات آخر ما زال مفتوحاً. أجب عنه أولاً.',
    'pa.err.other-user': 'تمت الموافقة بحساب مستخدم آخر، فرُفض الإجراء لأنه يخص حسابك أنت. استخدم حساباً له صلاحيات المسؤول.',
    'pa.err.dependents': 'خدمات أخرى تعمل وتعتمد على هذه الخدمة. أوقفها أولاً.', 'pa.err.disabled': 'الخدمة معطّلة.',
    'pa.err.uac-cancelled': 'أُلغي طلب صلاحيات المسؤول، ولم يتغير شيء.',
  });
  Object.assign(I18N.en, {
    'pz.pause': 'Pause recording', 'pz.resume': 'Resume recording', 'pz.resumeNow': 'Resume recording now', 'pz.resumed': 'Recording resumed',
    'pz.pauseFor': 'Pause recording', 'pz.15m': '15 minutes', 'pz.1h': '1 hour', 'pz.restart': 'Until the app restarts', 'pz.manual': 'Until I resume it',
    'pz.until': 'Recording paused until {t}', 'pz.untilRestart': 'Recording paused until the app restarts', 'pz.untilManual': 'Recording paused until you resume it',
    'pz.title': 'Pause recording',
    'pz.hint': 'While paused nothing is written to the history: no samples, processes, window titles or events. The live view, alerts and process rules keep working. Applies at once, without Save.',
    'pv.title': 'Privacy', 'pv.desc': 'Control what is kept in the history. All data stays on your PC.',
    'pv.exclude': 'Apps whose window titles are never recorded',
    'pv.excludeHint': 'A password manager or a banking app, for example. The app’s usage is still recorded, but its window title is neither read nor stored.',
    'pv.add': 'Add', 'pv.placeholder': 'Executable name, e.g. KeePass.exe', 'pv.remove': 'Remove from the list', 'pv.empty': 'No apps are excluded.',
    'pv.badName': 'Enter a valid executable name, e.g. KeePass.exe', 'pv.exists': 'The app is already in the list', 'pv.full': 'The list is full ({n} apps)',
    'pv.note': 'Titles recorded before an app was added stay in the history until the retention period ends or you delete the history.',
    'pv.titlesOff': 'Window titles are not recorded for any app, so the list is not needed right now.',
    'acpi.title': 'CPU temperature from the ACPI thermal zone',
    'acpi.hint': 'A rough CPU temperature provided by the PC’s firmware. On laptops every read wakes the embedded controller, so it is switched off automatically where there is a battery.',
    'acpi.autoOff': 'Automatic on this PC = off (it has a battery).', 'acpi.autoOn': 'Automatic on this PC = on (no battery).',
    'acpi.auto': 'Automatic', 'acpi.on': 'On', 'acpi.off': 'Off',
    'acpi.noticeTitle': 'CPU temperature is no longer read',
    'acpi.noticeBody': 'In this version, reading the ACPI thermal zone is off by default on PCs with a battery, because every read wakes the embedded controller. On this PC it was the only source of the CPU temperature, so that temperature is no longer recorded unless you turn it back on. You can change this later in Settings → Metrics.',
    'acpi.turnOn': 'Turn it back on', 'acpi.keepOff': 'Keep it off', 'acpi.enabled': 'Reading the ACPI thermal zone is on again',
    'at.noticeTitle': 'Old administrator start-up task',
    'at.noticeBody': 'This version removes the “start with Windows as administrator” option. The task an earlier version created is still registered: at every sign-in it starts ResourceLens with administrator rights without Windows asking you, from a folder any program running under your account can change. We recommend removing it (Windows asks for administrator approval once). Normal automatic start stays on, and you can still run ResourceLens as administrator by hand when you need per-process network data.',
    'at.later': 'Not now',
    'at.title': 'The old administrator start-up task is still registered',
    'at.hint': 'An earlier version created it for the “start with Windows as administrator” option, which has been removed. While it exists, ResourceLens starts with administrator rights at every sign-in without asking. Removing it needs administrator approval once.',
    'at.remove': 'Remove the old elevated startup task', 'at.removed': 'The old start-up task was removed',
    'at.notOurs': 'The start-up task named ResourceLens is not the one ResourceLens created for your account (or it could not be verified), so it was left as it is.',
    'bk.title': 'History backups',
    'bk.hint': 'Made automatically before any update to the structure of the history file; only the newest {n} are kept. You can delete them to free space.',
    'bk.delete': 'Delete', 'bk.confirm': 'Permanently delete this backup?', 'bk.deleted': 'Backup deleted', 'bk.version': 'schema version {v}',
    'sv.locked': 'Protected',
    'sv.no.protected': 'Windows itself protects this service (anti-malware or a protected system service); ResourceLens does not stop it.',
    'sv.no.critical': 'A core Windows service: stopping it breaks the session, sign-in or the system. ResourceLens does not stop it.',
    'sv.no.security': 'A security service (firewall, anti-malware, BitLocker, IPsec, credentials or the event log); ResourceLens does not stop it.',
    'sv.no.servicing': 'An update, backup or time service (Windows Update, the installer, backup and shadow copies, time sync): stopping it mid-work can leave an update or a backup half done, so ResourceLens does not stop it.',
    'sv.no.unverified': 'The process this service runs in could not be verified, so ResourceLens does not stop it.',
    'sv.no.per-user': 'A per-user service; ResourceLens does not control it.',
    'sv.no.not-win32': 'Not an ordinary service (a device driver); ResourceLens does not control it.',
    'sv.no.disabled': 'The service is disabled; starting it would first need its startup type changed.',
    'sv.no.exposes': 'Starting this service opens the PC to the network or to remote control; ResourceLens does not start it.',
    'sv.no.not-stoppable': 'This service does not accept a stop request.', 'sv.no.invalid': 'The service name is not accepted.',
    'pa.err.invalid': 'Invalid request.', 'pa.err.protected': 'This target is protected; ResourceLens does not act on it.', 'pa.err.not-found': 'The service no longer exists.',
    'pa.err.timeout': 'The request was sent, but the service did not reach the requested state in time.',
    'pa.err.busy': 'Another permission prompt is still open. Answer it first.',
    'pa.err.other-user': 'The prompt was approved with another user’s account, so the action was refused: it concerns your own account. Use an account that has administrator rights.',
    'pa.err.dependents': 'Other running services depend on this one. Stop them first.', 'pa.err.disabled': 'The service is disabled.',
    'pa.err.uac-cancelled': 'The administrator request was cancelled; nothing was changed.',
  });

  const PAUSE_SVG = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M8 5v14M16 5v14" fill="none" stroke="currentColor" stroke-width="2.6" stroke-linecap="round"/></svg>';
  const PLAY_SVG = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M8 5l11 7-11 7z" fill="currentColor"/></svg>';
  const MAX_EXCLUDED = 200;

  /* ================= Pause recording ================= */
  const pause = () => state.pause || { paused: false };
  function pauseText() {
    const p = pause();
    if (!p.paused) return '';
    if (p.mode === 'timed') return t('pz.until', { t: fmtClock(p.until, false) });
    return t(p.mode === 'restart' ? 'pz.untilRestart' : 'pz.untilManual');
  }

  // The sidebar line, its button and the badge in the top bar all follow the pause state.
  const recordingLine = renderRec;
  function paintPause() {
    const p = pause();
    $('#recBox').classList.toggle('paused', !!p.paused);
    if (p.paused) $('#recText').textContent = pauseText(); else recordingLine();
    const btn = $('#btnPause');
    btn.innerHTML = p.paused ? PLAY_SVG : PAUSE_SVG;
    btn.title = t(p.paused ? 'pz.resume' : 'pz.pause');
    btn.setAttribute('aria-label', btn.title);
    const badge = $('#pauseBadge');
    badge.classList.toggle('hidden', !p.paused);
    badge.innerHTML = p.paused ? `${PAUSE_SVG}<span>${esc(pauseText())}</span>` : '';
    badge.title = t('pz.resume');
  }
  let checkedTs = 0;
  renderRec = () => {
    paintPause();
    // The app pushes every change; where it cannot (the browser preview) the live data gives it away. Ask once per sample.
    const l = state.live;
    if (!state.pause || !l || l.ts === checkedTs || !!l.paused === !!pause().paused) return;
    checkedTs = l.ts;
    call('pauseState').then((p) => { if (p) { state.pause = p; paintPause(); } }).catch(() => {});
  };

  async function setPause(mode) {
    let res;
    try { res = await call('pauseSet', { mode }); } catch (e) { toast(e.message, 4000); return; }
    if (!res?.ok) { toast(t('pa.err.failed'), 4000); return; }
    state.pause = res.pause;
    renderRec();
    toast(res.pause.paused ? pauseText() : t('pz.resumed'), 3500);
    if (state.page === 'settings') renderSettings();
  }

  const PAUSE_MODES = [['15m', 'pz.15m'], ['1h', 'pz.1h'], ['restart', 'pz.restart'], ['manual', 'pz.manual']];

  function pauseMenu(anchor) {
    const menu = $('#ctx');
    menu.innerHTML = pause().paused
      ? `<button data-k="resume">${esc(t('pz.resumeNow'))}</button>`
      : `<div class="muted ctx-label">${esc(t('pz.pauseFor'))}</div>` + PAUSE_MODES.map(([k, label]) => `<button data-k="${k}">${esc(t(label))}</button>`).join('');
    menu.classList.remove('hidden');
    const a = anchor.getBoundingClientRect(), r = menu.getBoundingClientRect();
    const top = a.top - r.height - 6 >= 8 ? a.top - r.height - 6 : a.bottom + 6;
    menu.style.left = `${Math.max(8, Math.min(a.left, window.innerWidth - r.width - 8))}px`;
    menu.style.top = `${Math.max(8, Math.min(top, window.innerHeight - r.height - 8))}px`;
    $$('button', menu).forEach((b) => b.addEventListener('click', () => { menu.classList.add('hidden'); setPause(b.dataset.k); }));
  }

  HOST_EVENTS.pause = (p) => {
    state.pause = p;
    renderRec();
    if (state.page === 'settings') renderSettings();
  };

  /* ================= ACPI thermal zone: the one-time notice ================= */
  let noticeOpen = false;
  function acpiNotice() {
    if (noticeOpen) return;
    noticeOpen = true;
    $('#mdTitle').textContent = t('acpi.noticeTitle');
    $('#mdBody').textContent = t('acpi.noticeBody');
    $('#mdBtns').innerHTML = `<button class="btn" data-r="0">${esc(t('acpi.keepOff'))}</button><button class="btn primary" data-r="1">${esc(t('acpi.turnOn'))}</button>`;
    const m = $('#modal');
    m.classList.remove('hidden');
    const done = async (enable) => {
      m.classList.add('hidden');
      noticeOpen = false;
      try {
        const res = await call('acpiNoticeAnswer', { enable });
        if (res?.settings) { state.settings = res.settings; state.draft = null; if (state.page === 'settings') renderSettings(); }
        if (enable) toast(t('acpi.enabled'), 4000);
      } catch (e) { toast(e.message, 4000); }
    };
    $$('#mdBtns button').forEach((b) => b.addEventListener('click', () => done(b.dataset.r === '1')));
    m.onclick = (e) => { if (e.target === m) done(false); };
  }
  HOST_EVENTS.acpiNotice = acpiNotice;

  ON_INIT.push((init) => {
    state.pause = init.pause || { paused: false };
    // stopPropagation: the page closes the menu on any click that reaches the document
    $('#btnPause').addEventListener('click', (e) => { e.stopPropagation(); pauseMenu(e.currentTarget); });
    $('#pauseBadge').addEventListener('click', (e) => { e.stopPropagation(); pauseMenu(e.currentTarget); });
    if (init.acpiNotice) acpiNotice();
  });

  /* ================= Settings: ACPI source ================= */
  settingsPart('sensors', (d, init) => {
    const v = d.acpiThermal === true ? 'on' : d.acpiThermal === false ? 'off' : 'auto';
    return row(t('acpi.title'), `${t('acpi.hint')} ${t(init.hasBattery ? 'acpi.autoOff' : 'acpi.autoOn')}`,
      `<div class="seg" id="acpiSeg">${['auto', 'on', 'off'].map((o) => `<button data-acpi="${o}" class="${v === o ? 'active' : ''}" ${d.trackSensors ? '' : 'disabled'}>${t(`acpi.${o}`)}</button>`).join('')}</div>`);
  }, (host, d) => {
    $$('#acpiSeg button', host).forEach((b) => b.addEventListener('click', () => {
      d.acpiThermal = b.dataset.acpi === 'on' ? true : b.dataset.acpi === 'off' ? false : null;
      renderSettings();
    }));
  });

  /* ================= Settings: privacy card ================= */
  let knownApps = null; // apps that have had a window (from the history) — suggestions for the list

  /** "C:\Apps\KeePass.exe" / " keepass " -> "KeePass.exe" / "keepass.exe"; null when it cannot be a process name. */
  function exeName(text) {
    let name = String(text || '').trim().replace(/^"+|"+$/g, '').trim();
    name = name.slice(Math.max(name.lastIndexOf('\\'), name.lastIndexOf('/')) + 1);
    if (!name || name.length > 100 || /[<>:"/\\|?*\u0000-\u001f]/.test(name)) return null;
    return name.includes('.') ? name : `${name}.exe`;
  }
  function suggestions(excluded) {
    const have = new Set(excluded.map((n) => n.toLowerCase()));
    const seen = new Set();
    const out = [];
    for (const a of [...(state.live?.processes || []), ...(knownApps || [])]) {
      const key = (a.name || '').toLowerCase();
      if (!key || have.has(key) || seen.has(key)) continue;
      seen.add(key);
      out.push(`<option value="${esc(a.name)}">${esc(a.descr || '')}</option>`);
    }
    return out.join('');
  }

  settingsPart('cards', (d) => {
    const p = pause();
    const list = d.titleExcludedApps || [];
    if (knownApps === null) {
      knownApps = [];
      call('knownApps').then((r) => { knownApps = r || []; const dl = $('#pvKnown'); if (dl) dl.innerHTML = suggestions(state.draft?.titleExcludedApps || []); }).catch(() => {});
    }
    return `
  <div class="card set-card" id="privacyCard">
    <h3>${t('pv.title')}</h3><div class="desc">${t('pv.desc')}</div>
    <div class="set-row pv-block">
      <div class="lbl"><b>${t('pz.title')}</b><span>${t('pz.hint')}</span></div>
      ${p.paused
        ? `<div class="pz-now"><b class="pz-state">${esc(pauseText())}</b><button class="btn primary" data-pause="resume">${t('pz.resumeNow')}</button></div>`
        : `<div class="seg">${PAUSE_MODES.map(([k, label]) => `<button data-pause="${k}">${t(label)}</button>`).join('')}</div>`}
    </div>
    ${row(t('set.titles'), t('set.titlesHint'), sw('recordWindowTitles'))}
    <div class="set-row pv-block ${d.recordWindowTitles ? '' : 'off'}">
      <div class="lbl"><b>${t('pv.exclude')}</b><span>${t(d.recordWindowTitles ? 'pv.excludeHint' : 'pv.titlesOff')}</span></div>
      <div class="pv-list">${list.length
        ? list.map((n) => `<span class="pv-chip"><span dir="ltr">${esc(n)}</span><button data-rm="${esc(n)}" title="${esc(t('pv.remove'))}" aria-label="${esc(t('pv.remove'))}">×</button></span>`).join('')
        : `<span class="muted">${t('pv.empty')}</span>`}</div>
      <div class="pv-add">
        <input class="input" id="pvApp" list="pvKnown" spellcheck="false" autocomplete="off" placeholder="${esc(t('pv.placeholder'))}">
        <datalist id="pvKnown">${suggestions(list)}</datalist>
        <button class="btn" id="pvAdd">${t('pv.add')}</button>
      </div>
    </div>
    <div class="note">${t('pv.note')}</div>
    ${settingsSlot('privacy')}
  </div>`;
  }, (host, d) => {
    $$('[data-pause]', host).forEach((b) => b.addEventListener('click', () => setPause(b.dataset.pause)));
    $$('[data-rm]', host).forEach((b) => b.addEventListener('click', () => {
      d.titleExcludedApps = (d.titleExcludedApps || []).filter((n) => n !== b.dataset.rm);
      renderSettings();
    }));
    const add = () => {
      const list = d.titleExcludedApps || [];
      const name = exeName($('#pvApp', host).value);
      if (!name) { toast(t('pv.badName'), 3500); return; }
      if (list.some((n) => n.toLowerCase() === name.toLowerCase())) { toast(t('pv.exists')); return; }
      if (list.length >= MAX_EXCLUDED) { toast(t('pv.full', { n: MAX_EXCLUDED }), 3500); return; }
      d.titleExcludedApps = [...list, name];
      renderSettings();
    };
    $('#pvAdd', host)?.addEventListener('click', add);
    $('#pvApp', host)?.addEventListener('keydown', (e) => { if (e.key === 'Enter') add(); });
  });

  /* ================= The elevated logon task an earlier version left ================= */
  // "Start with Windows as administrator" is gone. A task 1.4.x created for it is offered for removal: once in a
  // notice, and in Settings for as long as it exists. Only the user's click asks for administrator rights.
  let legacyTask = false, taskAskedAt = 0;
  async function removeLegacyTask() {
    let res;
    try { res = await call('legacyTaskRemove'); } catch (e) { toast(e.message, 4000); return; }
    legacyTask = !!res?.exists;
    if (res?.ok) toast(t('at.removed'), 3500);
    else if (res?.error === 'uac-cancelled') toast(t('set.uacCancelled'), 4000);
    else if (res?.error === 'other-user') toast(t('pa.err.other-user'), 6000);
    else if (res?.error === 'not-ours') toast(t('at.notOurs'), 6000);
    else toast(t('set.taskFailed'), 4000);
    if (state.page === 'settings') renderSettings();
  }
  function legacyTaskNotice() {
    if (noticeOpen) return;
    noticeOpen = true;
    $('#mdTitle').textContent = t('at.noticeTitle');
    $('#mdBody').textContent = t('at.noticeBody');
    $('#mdBtns').innerHTML = `<button class="btn" data-r="0">${esc(t('at.later'))}</button><button class="btn primary" data-r="1">${esc(t('at.remove'))}</button>`;
    const m = $('#modal');
    m.classList.remove('hidden');
    const done = (remove) => {
      m.classList.add('hidden');
      noticeOpen = false;
      if (remove) removeLegacyTask();
      else call('legacyTaskDismiss').catch(() => {});
    };
    $$('#mdBtns button').forEach((b) => b.addEventListener('click', () => done(b.dataset.r === '1')));
    m.onclick = (e) => { if (e.target === m) done(false); };
  }
  HOST_EVENTS.legacyTaskNotice = legacyTaskNotice;
  ON_INIT.push((init) => { if (init.legacyTaskNotice) legacyTaskNotice(); });

  settingsPart('startup', () => {
    if (Date.now() - taskAskedAt > 10000) {
      taskAskedAt = Date.now();
      call('legacyTask').then((r) => {
        const v = !!r?.exists;
        if (v !== legacyTask) { legacyTask = v; if (state.page === 'settings') renderSettings(); }
      }).catch(() => {});
    }
    if (!legacyTask) return '';
    return `
    <div class="set-row">
      <div class="lbl"><b>${t('at.title')}</b><span>${t('at.hint')}</span></div>
      <button class="mini-btn" id="atRemove">${t('at.remove')}</button>
    </div>`;
  }, (host) => {
    $('#atRemove', host)?.addEventListener('click', removeLegacyTask);
  });

  /* ================= Settings: backups of the history file ================= */
  let backups = null, backupsAsked = false;

  /** "20261209-140501" (local time, from the file name) -> a readable date. */
  function stampText(stamp) {
    const m = /^(\d{4})(\d{2})(\d{2})-(\d{2})(\d{2})(\d{2})$/.exec(stamp || '');
    return m ? fmtTime(new Date(+m[1], +m[2] - 1, +m[3], +m[4], +m[5], +m[6]).getTime(), { date: true }) : (stamp || '');
  }

  settingsPart('data', () => {
    if (!backupsAsked) {
      backupsAsked = true;
      call('backupInfo').then((r) => { backups = r; if (r?.files?.length && state.page === 'settings') renderSettings(); }).catch(() => {});
    }
    if (!backups?.files?.length) return '';
    return `
    <div class="set-row pv-block">
      <div class="lbl"><b>${t('bk.title')}</b><span>${t('bk.hint', { n: backups.keep })}</span></div>
      <div class="bk-list">${backups.files.map((f) => `<div class="bk-item">
        <div><b class="num" dir="ltr">${esc(f.file)}</b><span class="muted">${esc(stampText(f.stamp))} · <span class="num">${fmtBytes(f.size)}</span> · ${esc(t('bk.version', { v: f.version }))}</span></div>
        <button class="mini-btn" data-bk="${esc(f.file)}">${t('bk.delete')}</button>
      </div>`).join('')}</div>
    </div>`;
  }, (host) => {
    $$('[data-bk]', host).forEach((b) => b.addEventListener('click', async () => {
      if (!(await confirmDialog(t('bk.confirm'), b.dataset.bk, t('bk.delete')))) return;
      try {
        const res = await call('backupDelete', { file: b.dataset.bk });
        backups = res.backups;
        toast(res.ok ? t('bk.deleted') : t('pa.err.failed'), 3500);
      } catch (e) { toast(e.message, 4000); }
      renderSettings();
    }));
  });
})();
