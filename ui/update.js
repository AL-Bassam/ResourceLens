'use strict';
/* The update-notice row of the Privacy card (Settings): an off-by-default switch, a one-line explanation of the single
   request it makes, the result of the last check, a "Check now" button (works only while the switch is saved as on) and,
   when a newer release exists, a button that opens its release page in the default browser. Nothing is downloaded.
   Plugs into app.js through settingsPart('privacy', …), which safety.js places inside the Privacy card. */
(() => {
  Object.assign(I18N.ar, {
    'upd.title': 'إشعار بالإصدارات الجديدة',
    'upd.hint': 'مغلق افتراضياً. عند تفعيله يسأل ResourceLens موقع GitHub (api.github.com) عن آخر إصدار عند التشغيل ثم مرة كل 7 أيام على الأكثر، فيعرف GitHub عنوان IP لديك وأن البرنامج سأل. لا يُنزَّل ولا يُشغَّل أي ملف: يُفتح فقط رابط صفحة الإصدار في متصفحك بنقرة منك.',
    'upd.check': 'افحص الآن',
    'upd.open': 'افتح صفحة الإصدار',
    'upd.needSave': 'يسري المفتاح بعد «حفظ».',
    'upd.off': 'الفحص مغلق: لا يُرسل ResourceLens أي طلب.',
    'upd.none': 'لم يُفحص بعد.',
    'upd.busy': 'جارٍ الفحص…',
    'upd.newer': 'الإصدار {v} متاح (لديك {c}).',
    'upd.same': 'أنت على أحدث إصدار ({c}).',
    'upd.older': 'إصدارك ({c}) أحدث من آخر إصدار منشور.',
    'upd.ignored': 'آخر إصدار على GitHub ليس إصداراً نهائياً، فلم يُعرض.',
    'upd.malformed': 'جواب GitHub غير مفهوم، فتُرك.',
    'upd.failed': 'تعذّر الفحص (لا اتصال، أو GitHub غير متاح، أو جواب غير مقبول).',
    'upd.last': 'آخر فحص: {d}',
    'upd.opened': 'فُتحت صفحة الإصدار في المتصفح',
  });
  Object.assign(I18N.en, {
    'upd.title': 'New-version notice',
    'upd.hint': 'Off by default. When on, ResourceLens asks GitHub (api.github.com) for the latest release at start and then at most once every 7 days, so GitHub learns your IP address and that the app checked. Nothing is downloaded or run: you can only open the release page in your browser, by clicking.',
    'upd.check': 'Check now',
    'upd.open': 'Open the release page',
    'upd.needSave': 'The switch takes effect after Save.',
    'upd.off': 'The check is off: ResourceLens sends no request.',
    'upd.none': 'Not checked yet.',
    'upd.busy': 'Checking…',
    'upd.newer': 'Version {v} is available (you have {c}).',
    'upd.same': 'You have the latest version ({c}).',
    'upd.older': 'Your version ({c}) is newer than the latest published release.',
    'upd.ignored': 'The latest release on GitHub is not a final release, so it is not offered.',
    'upd.malformed': 'GitHub\'s answer was not understood, so it was ignored.',
    'upd.failed': 'The check failed (no connection, GitHub unavailable, or an unacceptable answer).',
    'upd.last': 'Last check: {d}',
    'upd.opened': 'The release page was opened in your browser',
  });

  let last = null; // the newest answer of updateState / updateCheckNow

  const when = (ms) => (ms > 0 ? new Date(ms).toLocaleString(state.settings?.language === 'ar' ? 'ar' : 'en') : '');

  function statusText(r) {
    if (!r) return '';
    const sub = (key) => t(key).replace('{v}', r.version).replace('{c}', r.current);
    if (r.busy) return sub('upd.busy');
    let text = sub(`upd.${r.status}`);
    if (r.enabled && r.lastCheck > 0 && r.status !== 'off') text += ` ${t('upd.last').replace('{d}', when(r.lastCheck))}`;
    return text;
  }

  function paint(host) {
    const box = $('#updStatus', host || document);
    if (!box) return;
    box.textContent = statusText(last);
    const open = $('#updOpen', host || document);
    if (open) open.classList.toggle('hidden', !(last && last.enabled && last.status === 'newer'));
  }

  settingsPart('privacy', (d) => {
    const saved = !!state.settings?.updateCheck;
    const usable = saved && !!d.updateCheck;
    return `<div id="updRow">${row(t('upd.title'), t('upd.hint'), sw('updateCheck'))}
    <div class="set-row pv-block" id="updActions">
      <div class="lbl"><span id="updStatus" aria-live="polite">${esc(statusText(last))}</span>${d.updateCheck && !saved ? `<span>${t('upd.needSave')}</span>` : ''}</div>
      <div class="btn-row">
        <button class="btn" id="updCheck" ${usable ? '' : 'disabled'}>${t('upd.check')}</button>
        <button class="btn primary hidden" id="updOpen">${t('upd.open')}</button>
      </div>
    </div></div>`;
  }, (host, d) => {
    call('updateState').then((r) => { last = r; paint(host); }).catch(() => {});
    $('#updCheck', host)?.addEventListener('click', async (e) => {
      const b = e.currentTarget;
      b.disabled = true;
      last = { ...(last || {}), busy: true, enabled: true, status: 'none' };
      paint(host);
      try { last = await call('updateCheckNow'); } catch (err) { toast(err.message); last = null; }
      paint(host);
      b.disabled = !(state.settings?.updateCheck && state.draft?.updateCheck);
    });
    $('#updOpen', host)?.addEventListener('click', async () => {
      try { const r = await call('updateOpen'); if (r?.ok) toast(t('upd.opened')); } catch (err) { toast(err.message); }
    });
  });
})();
