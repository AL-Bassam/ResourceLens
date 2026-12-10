'use strict';
/* Settings card for what lives outside the main window: the live tray icon, the hover card, the desktop widget and the
   shortcut that shows the window. Plugs into app.js through settingsPart('cards', …); the switches, sliders and
   segmented controls use the generic bindings of renderSettings (data-k, data-num), the rest is bound here. */
(() => {
  Object.assign(I18N.ar, {
    'bg.title': 'الأيقونة والمراقب والاختصار',
    'bg.desc': 'ما يظهر خارج النافذة الرئيسية: أيقونة منطقة الإشعارات، وبطاقتها، ومراقب سطح المكتب، واختصار إظهار النافذة.',
    'bg.liveIcon': 'أيقونة حيّة في منطقة الإشعارات',
    'bg.liveIconHint': 'تعرض نسبة استخدام المعالج رقماً على الأيقونة وتتحدّث مع كل قراءة، وتتلوّن حين يقترب الاستخدام من حدّ تنبيه المعالج أو يبلغه. إن أُخفيت الأيقونة في القائمة المنسدلة للأسهم فاسحبها إلى الشريط لتراها.',
    'bg.card': 'بطاقة عند تمرير المؤشر على الأيقونة',
    'bg.cardHint': 'المعالج والذاكرة والقرص والشبكة والمعالج الرسومي والحرارة وحالة التسجيل، بدل تلميح النظام.',
    'bg.widget': 'مراقب سطح المكتب',
    'bg.widgetHint': 'لوحة صغيرة مستقلة عن لوحة الألعاب: تُسحب بالفأرة ويُحفظ موضعها لكل شاشة، ولا تأخذ التركيز. زر الفأرة الأيمن عليها يفتح قائمتها، والنقر المزدوج يفتح ResourceLens.',
    'bg.wItems': 'عناصر المراقب', 'bg.wOpacity': 'شفافية الخلفية (التعتيم)', 'bg.wSize': 'حجم الخط',
    'bg.wThrough': 'تمرير النقرات',
    'bg.wThroughHint': 'تمرّ النقرات إلى ما تحته، فلا يمكن سحبه ولا فتح قائمته ما دام الخيار مفعّلاً. أوقفه من هنا لتحريكه.',
    'bg.wTop': 'فوق النوافذ الأخرى', 'bg.wTopHint': 'مغلق: يبقى كنافذة عادية، وقد تغطيه نوافذ أخرى.',
    'bg.hotkey': 'اختصار إظهار النافذة',
    'bg.hotkeyHint': 'لا يوجد اختصار افتراضي. انقر الحقل ثم اضغط التركيبة التي تريدها (Ctrl أو Alt أو Win مع مفتاح). يعمل والنافذة مخفية. إن كانت التركيبة محجوزة لبرنامج آخر يُبلَّغ عنها هنا.',
    'bg.hkPlaceholder': 'انقر هنا ثم اضغط التركيبة', 'bg.hkClear': 'مسح',
    'hk.none': 'لا اختصار معيَّن.', 'hk.ok': 'الاختصار مفعّل.',
    'hk.conflict': 'تعذّر تسجيل هذا الاختصار لأن برنامجاً آخر يستخدمه. اختر تركيبة أخرى.',
    'hk.invalid': 'تركيبة غير صالحة.', 'hk.overlay': 'هذه التركيبة هي اختصار لوحة الألعاب نفسه.',
    'hk.free': 'التركيبة متاحة. احفظ الإعدادات لتفعيلها.', 'hk.needMod': 'استخدم Ctrl أو Alt أو Win مع المفتاح.', 'hk.badKey': 'هذا المفتاح غير مدعوم في الاختصارات.',
    'hk.err': 'تعذّر فحص الاختصار.',
  });
  Object.assign(I18N.en, {
    'bg.title': 'Icon, widget and shortcut',
    'bg.desc': 'What lives outside the main window: the notification-area icon and its card, the desktop widget, and the shortcut that shows the window.',
    'bg.liveIcon': 'Live icon in the notification area',
    'bg.liveIconHint': 'Shows the CPU load as a number on the icon, updated with every reading, and changes colour as the load nears or reaches the CPU alert level. If Windows hides the icon in the overflow flyout, drag it onto the taskbar to see it.',
    'bg.card': 'Card when hovering the icon',
    'bg.cardHint': 'CPU, memory, disk, network, GPU, temperature and the recording state, in place of the system tooltip.',
    'bg.widget': 'Desktop widget',
    'bg.widgetHint': 'A small panel separate from the gaming overlay: drag it with the mouse, its position is remembered per monitor, and it never takes focus. Right-click opens its menu; double-click opens ResourceLens.',
    'bg.wItems': 'Widget items', 'bg.wOpacity': 'Background opacity', 'bg.wSize': 'Text size',
    'bg.wThrough': 'Click-through',
    'bg.wThroughHint': 'Clicks pass to whatever is underneath, so it cannot be dragged and its menu cannot be opened while this is on. Turn it off here to move it.',
    'bg.wTop': 'Above other windows', 'bg.wTopHint': 'Off: it behaves like an ordinary window, and other windows may cover it.',
    'bg.hotkey': 'Shortcut to show the window',
    'bg.hotkeyHint': 'There is no default shortcut. Click the field and press the combination you want (Ctrl, Alt or Win with a key). It works while the window is hidden. If another program already owns the combination, it is reported here.',
    'bg.hkPlaceholder': 'Click here, then press the keys', 'bg.hkClear': 'Clear',
    'hk.none': 'No shortcut set.', 'hk.ok': 'The shortcut is active.',
    'hk.conflict': 'This shortcut could not be registered because another program uses it. Choose another combination.',
    'hk.invalid': 'Not a valid combination.', 'hk.overlay': 'That is the gaming overlay’s own shortcut.',
    'hk.free': 'The combination is available. Save the settings to activate it.', 'hk.needMod': 'Use Ctrl, Alt or Win together with the key.', 'hk.badKey': 'That key is not supported in shortcuts.',
    'hk.err': 'The shortcut could not be checked.',
  });

  const WIDGET_ITEMS = ['cpu', 'cpuTemp', 'cpuClock', 'gpu', 'gpuTemp', 'gpuClock', 'ram', 'vram', 'power', 'net', 'fan', 'time'];
  const NAMED = {
    Space: 'Space', Enter: 'Enter', PageUp: 'PageUp', PageDown: 'PageDown', End: 'End', Home: 'Home',
    ArrowLeft: 'Left', ArrowUp: 'Up', ArrowRight: 'Right', ArrowDown: 'Down', Insert: 'Insert', Delete: 'Delete',
  };

  /** The shortcut a key press describes, as text the app parses ("Ctrl+Alt+R"), or { error } for a press that cannot be one. */
  function specFromEvent(e) {
    const c = e.code || '';
    let key = null;
    if (/^Key[A-Z]$/.test(c)) key = c[3];
    else if (/^Digit[0-9]$/.test(c)) key = c[5];
    else if (/^F([1-9]|1[0-9]|2[0-4])$/.test(c)) key = c;
    else if (NAMED[c]) key = NAMED[c];
    if (!key) return { error: 'hk.badKey' };
    if (!(e.ctrlKey || e.altKey || e.metaKey)) return { error: 'hk.needMod' };
    return { spec: [e.ctrlKey && 'Ctrl', e.altKey && 'Alt', e.shiftKey && 'Shift', e.metaKey && 'Win', key].filter(Boolean).join('+') };
  }

  // What the app says about the saved shortcut, and about the one being edited.
  let saved = null, savedAt = 0, probe = null, probeNote = null;

  function refreshSaved() {
    if (Date.now() - savedAt < 800) return;
    savedAt = Date.now();
    call('hotkeyStatus').then((r) => {
      if (!r || (saved && saved.spec === r.spec && saved.state === r.state)) { saved = r || saved; return; }
      saved = r;
      if (state.page === 'settings') renderSettings();
    }).catch(() => {});
  }

  function hotkeyNote(d) {
    const spec = d.showHotkey || '';
    if (probeNote) return { cls: 'warn', text: t(probeNote) };
    if (probe && probe.spec === spec && spec !== (saved?.spec || '')) {
      return probe.state === 'ok' ? { cls: '', text: t('hk.free') } : { cls: 'warn', text: t(`hk.${probe.state}`) };
    }
    if (spec !== (saved?.spec || '')) return { cls: '', text: t(spec ? 'hk.free' : 'hk.none') };
    const st = saved?.state || (spec ? 'ok' : 'none');
    return { cls: st === 'ok' || st === 'none' ? '' : 'warn', text: t(`hk.${st}`) };
  }

  const itemChecks = (d) => WIDGET_ITEMS.map((k) =>
    `<label class="check"><input type="checkbox" data-wgi="${k}" ${(d.widgetItems || []).includes(k) ? 'checked' : ''} ${d.widgetEnabled ? '' : 'disabled'}>${esc(t(`ov.i.${k}`))}</label>`).join('');

  settingsPart('cards', (d) => {
    refreshSaved();
    const off = !d.widgetEnabled;
    const note = hotkeyNote(d);
    return `
  <div class="card set-card" id="bgCard">
    <h3>${t('bg.title')}</h3><div class="desc">${t('bg.desc')}</div>
    ${row(t('bg.liveIcon'), t('bg.liveIconHint'), sw('liveTrayIcon'))}
    ${row(t('bg.card'), t('bg.cardHint'), sw('trayCard'))}
    ${row(t('bg.widget'), t('bg.widgetHint'), sw('widgetEnabled'))}
    <div class="set-row bg-block ${off ? 'off' : ''}"><div class="lbl"><b>${t('bg.wItems')}</b></div>
      <div class="vis-items">${itemChecks(d)}</div></div>
    ${row(t('bg.wOpacity'), '', slider('widgetOpacity', 10, 100, 5, '%', off))}
    ${row(t('bg.wSize'), '', slider('widgetScale', 60, 200, 10, '%', off))}
    ${row(t('bg.wThrough'), t('bg.wThroughHint'), sw('widgetClickThrough', off))}
    ${row(t('bg.wTop'), t('bg.wTopHint'), sw('widgetOnTop', off))}
    <div class="set-row bg-block">
      <div class="lbl"><b>${t('bg.hotkey')}</b><span>${t('bg.hotkeyHint')}</span></div>
      <div class="bg-hk">
        <input class="input bg-hk-input" id="bgHotkey" readonly dir="ltr" spellcheck="false" autocomplete="off" value="${esc(d.showHotkey || '')}" placeholder="${esc(t('bg.hkPlaceholder'))}">
        <button class="btn" id="bgHkClear" ${d.showHotkey ? '' : 'disabled'}>${t('bg.hkClear')}</button>
      </div>
    </div>
    <div class="note ${note.cls}" id="bgHkNote">${esc(note.text)}</div>
  </div>`;
  }, (host, d) => {
    $$('input[data-wgi]', host).forEach((el) => el.addEventListener('change', () => {
      const set = new Set(d.widgetItems || []);
      if (el.checked) set.add(el.dataset.wgi); else set.delete(el.dataset.wgi);
      d.widgetItems = WIDGET_ITEMS.filter((k) => set.has(k));
      renderSettings();
    }));
    const input = $('#bgHotkey', host);
    input?.addEventListener('keydown', async (e) => {
      if (e.key === 'Tab') return; // keep keyboard navigation working
      e.preventDefault();
      if (['Control', 'Alt', 'Shift', 'Meta', 'OS'].includes(e.key)) return;
      if (e.key === 'Escape') { input.blur(); return; }
      if (e.key === 'Backspace' && !e.ctrlKey && !e.altKey && !e.metaKey) { d.showHotkey = ''; probe = null; probeNote = null; renderSettings(); return; }
      const r = specFromEvent(e);
      if (r.error) { probeNote = r.error; $('#bgHkNote', host).className = 'note warn'; $('#bgHkNote', host).textContent = t(r.error); return; }
      probeNote = null;
      d.showHotkey = r.spec;
      probe = null;
      try { probe = { spec: r.spec, state: (await call('hotkeyCheck', { spec: r.spec }))?.state || 'invalid' }; }
      catch { probeNote = 'hk.err'; }
      renderSettings();
    });
    $('#bgHkClear', host)?.addEventListener('click', () => { d.showHotkey = ''; probe = null; probeNote = null; renderSettings(); });
  });
})();
