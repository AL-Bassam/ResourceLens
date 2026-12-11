'use strict';
/* History & analysis page (Phase 3): the live 1-second view of the last 10 minutes (memory only, never recorded),
   the 30-day calendar heatmap, and the long-term watch of up to 10 programs. Also adds the battery card and chart to
   the overview and the "live 1 s" button next to the chart spans. Polls the backend only while the page is visible. */
(() => {
  const ID = 'history';

  Object.assign(I18N.ar, {
    'nav.history': 'السجل والتحليل',
    'title.history': 'السجل والتحليل',
    'hs.sub.live': 'عيّنة كل ثانية لآخر 10 دقائق — في الذاكرة فقط، لا تُكتب في السجل',
    'hs.sub.calendar': 'كل يوم من آخر 30 يوماً بلون حسب المقياس المختار — اضغط يوماً لفتحه في «نظرة عامة»',
    'hs.sub.watch': 'برامج تتابعها لفترة طويلة، خارج مدة الاحتفاظ بالسجل وفي حدود 50 MB',
    'hs.tab.live': 'مباشر · كل ثانية', 'hs.tab.calendar': 'التقويم', 'hs.tab.watch': 'برامج تحت المراقبة',
    'hs.battery': 'البطارية',
    'hs.live.badge': 'مباشر · 1 ث',
    'hs.live.note': 'هذا العرض منفصل عن السجل المحفوظ: عيّنات كل ثانية تبقى في الذاكرة لآخر 10 دقائق ثم تُمحى، ولا يُكتب منها شيء على القرص. السجل المحفوظ يأخذ عيّنة كل {s}. تُؤخذ عيّنات الثانية والنافذة مفتوحة فقط، فيبدأ العرض من لحظة فتحها (إلا إن فعّلت «احتفظ دائماً بآخر 10 دقائق» في الإعدادات). يستمر أثناء إيقاف التسجيل مؤقتاً لأنه لا يحفظ شيئاً.',
    'hs.live.sinceOpen': 'منذ فتح النافذة ({t})', 'hs.live.always': 'محفوظة دائماً، حتى والنافذة مغلقة',
    'hs.set.always': 'احتفظ دائماً بآخر 10 دقائق (عيّنة كل ثانية)',
    'hs.set.alwaysHint': 'عادةً تُؤخذ عيّنات الثانية والنافذة مفتوحة فقط، فيبدأ عرض «مباشر · كل ثانية» من لحظة فتحها. مع هذا الخيار تبقى آخر 10 دقائق جاهزة دائماً، بكلفة نحو ربع بالمئة من نواة معالج واحدة في الخلفية. في الذاكرة فقط، ويُطبَّق فوراً.',
    'hs.live.mem': 'ذاكرة هذا العرض: {b}', 'hs.live.count': '{n} من {max} ثانية',
    'hs.live.off': 'عيّنات الثانية متوقفة — لا يُقرأ شيء كل ثانية.', 'hs.live.start': 'تشغيل عيّنات الثانية', 'hs.live.stop': 'إيقاف عيّنات الثانية',
    'hs.live.tempNote': 'الحرارة تُحدَّث بقدر ما يقرؤها البرنامج أصلاً (مع كل عيّنة محفوظة، أو كل ثانية حين تكون صفحة «الأداء» مفتوحة).',
    'hs.ch.cpuGpu': 'المعالج وكرت الشاشة', 'hs.ch.mem': 'الذاكرة', 'hs.ch.disk': 'القرص', 'hs.ch.net': 'الشبكة', 'hs.ch.temp': 'الحرارة',
    'hs.cal.metric': 'المقياس', 'hs.cal.value': 'القيمة', 'hs.cal.avg': 'المتوسط', 'hs.cal.peak': 'الذروة',
    'hs.cal.hours': 'حسب الساعة', 'hs.cal.events': 'أحداث', 'hs.cal.ev.alerts': 'تنبيهات', 'hs.cal.ev.network': 'أحداث الشبكة', 'hs.cal.ev.rules': 'قواعد العمليات',
    'hs.cal.covered': 'مدة مسجّلة', 'hs.cal.noData': 'لا بيانات', 'hs.cal.click': 'اضغط يوماً لفتحه في «نظرة عامة»', 'hs.cal.query': 'استغرق الاستعلام {ms} ms',
    'hs.m.cpu': 'المعالج', 'hs.m.mem': 'الذاكرة', 'hs.m.gpu': 'كرت الشاشة', 'hs.m.temp': 'حرارة المعالج', 'hs.m.disk': 'القرص', 'hs.m.net': 'الشبكة',
    'hs.w.add': 'إضافة', 'hs.w.name': 'اسم البرنامج (مثل chrome.exe)', 'hs.w.count': '{n} من {max}', 'hs.w.size': 'المساحة المستخدمة: {u} من {c}',
    'hs.w.sizeEst': '(تقديرية)', 'hs.w.empty': 'لا توجد برامج تحت المراقبة — أضف اسم برنامج، أو اضغط بالزر الأيمن على برنامج في «المباشر» واختر «مراقبة طويلة المدى».',
    'hs.w.note': 'تُحفظ عيّنة لكل برنامج مراقَب مع كل عيّنة يسجّلها البرنامج ما دام يعمل، ولا تُحذف بانتهاء مدة الاحتفاظ. عند تجاوز 50 MB تُدمج أقدم البيانات إلى متوسط كل دقيقة، وإن لم يكفِ ذلك تُحذف الأقدم. لا يُكتب شيء أثناء إيقاف التسجيل مؤقتاً.',
    'hs.w.since': 'منذ', 'hs.w.rows': 'عيّنات', 'hs.w.range': 'البيانات', 'hs.w.state': 'الحالة', 'hs.w.active': 'يُراقَب', 'hs.w.stopped': 'متوقف',
    'hs.w.view': 'عرض', 'hs.w.stop': 'إيقاف', 'hs.w.resume': 'استئناف', 'hs.w.delete': 'حذف',
    'hs.w.deleteQ': 'حذف «{n}» وكل بياناته المحفوظة؟', 'hs.w.deleteBody': 'لا يمكن التراجع عن الحذف.',
    'hs.w.added': 'بدأت مراقبة {n}', 'hs.w.menu': 'مراقبة طويلة المدى',
    'hs.w.err.invalid': 'اسم غير صالح — اكتب اسم ملف البرنامج فقط، دون مسار', 'hs.w.err.full': 'يمكن مراقبة 10 برامج على الأكثر — احذف واحداً أولاً',
    'hs.w.err.not-found': 'البرنامج غير موجود في القائمة',
    'hs.w.chart': 'البيانات طويلة المدى: {n}', 'hs.w.cpu': 'المعالج', 'hs.w.mem': 'الذاكرة', 'hs.w.io': 'القرص', 'hs.w.net': 'الشبكة', 'hs.w.gpu': 'كرت الشاشة',
    'hs.w.noData': 'لم يُسجَّل شيء بعد — يُسجَّل البرنامج حين يعمل',
    'hs.batt.charge': 'الشحن', 'hs.batt.power': 'القدرة', 'hs.batt.s0': 'على البطارية', 'hs.batt.s1': 'موصول بالشاحن', 'hs.batt.s2': 'يُشحن',
    'hs.batt.chart': 'البطارية', 'hs.batt.discharge': 'تفريغ', 'hs.batt.charging': 'شحن',
    'span.live1s': 'مباشر · 1 ث',
  });

  Object.assign(I18N.en, {
    'nav.history': 'History & analysis',
    'title.history': 'History & analysis',
    'hs.sub.live': 'One sample a second for the last 10 minutes — in memory only, never written to the history',
    'hs.sub.calendar': 'Each of the last 30 days coloured by the chosen metric — click a day to open it in Overview',
    'hs.sub.watch': 'Programs you follow over the long term, beyond the retention period and within 50 MB',
    'hs.tab.live': 'Live · every second', 'hs.tab.calendar': 'Calendar', 'hs.tab.watch': 'Watched programs',
    'hs.battery': 'Battery',
    'hs.live.badge': 'Live · 1 s',
    'hs.live.note': 'This view is separate from the recorded history: 1-second samples stay in memory for the last 10 minutes and are then dropped; nothing of them is written to disk. The recorded history takes a sample every {s}. 1-second samples are taken only while the window is open, so the view starts when you open it (unless "Always keep the last 10 minutes" is on in Settings). It keeps running while recording is paused, because it stores nothing.',
    'hs.live.sinceOpen': 'since the window was opened ({t})', 'hs.live.always': 'kept at all times, even with the window closed',
    'hs.set.always': 'Always keep the last 10 minutes (1-second samples)',
    'hs.set.alwaysHint': 'Normally 1-second samples are taken only while the window is open, so "Live · 1 s" starts when you open it. With this option the last 10 minutes are always ready, at a cost of about a quarter of a percent of one CPU core in the background. Memory only; applies at once.',
    'hs.live.mem': 'Memory used by this view: {b}', 'hs.live.count': '{n} of {max} seconds',
    'hs.live.off': '1-second sampling is off — nothing is read every second.', 'hs.live.start': 'Turn on 1-second samples', 'hs.live.stop': 'Turn off 1-second samples',
    'hs.live.tempNote': 'Temperatures update as often as the app reads them anyway (with each recorded sample, or every second while the Performance page is open).',
    'hs.ch.cpuGpu': 'CPU and GPU', 'hs.ch.mem': 'Memory', 'hs.ch.disk': 'Disk', 'hs.ch.net': 'Network', 'hs.ch.temp': 'Temperature',
    'hs.cal.metric': 'Metric', 'hs.cal.value': 'Value', 'hs.cal.avg': 'Average', 'hs.cal.peak': 'Peak',
    'hs.cal.hours': 'By hour', 'hs.cal.events': 'Events', 'hs.cal.ev.alerts': 'Alerts', 'hs.cal.ev.network': 'Network events', 'hs.cal.ev.rules': 'Process rules',
    'hs.cal.covered': 'Recorded', 'hs.cal.noData': 'No data', 'hs.cal.click': 'Click a day to open it in Overview', 'hs.cal.query': 'Query took {ms} ms',
    'hs.m.cpu': 'CPU', 'hs.m.mem': 'Memory', 'hs.m.gpu': 'GPU', 'hs.m.temp': 'CPU temperature', 'hs.m.disk': 'Disk', 'hs.m.net': 'Network',
    'hs.w.add': 'Add', 'hs.w.name': 'Program name (e.g. chrome.exe)', 'hs.w.count': '{n} of {max}', 'hs.w.size': 'Space used: {u} of {c}',
    'hs.w.sizeEst': '(estimated)', 'hs.w.empty': 'No watched programs — add a program name, or right-click a program under Live and choose “Watch long-term”.',
    'hs.w.note': 'Each watched program gets a row with every sample the app records while it runs, and the rows are not removed when the retention period ends. Past 50 MB the oldest data is merged into 1-minute averages, and if that is not enough the oldest is dropped. Nothing is written while recording is paused.',
    'hs.w.since': 'Since', 'hs.w.rows': 'Samples', 'hs.w.range': 'Data', 'hs.w.state': 'State', 'hs.w.active': 'Watching', 'hs.w.stopped': 'Stopped',
    'hs.w.view': 'View', 'hs.w.stop': 'Stop', 'hs.w.resume': 'Resume', 'hs.w.delete': 'Delete',
    'hs.w.deleteQ': 'Delete “{n}” and all its saved data?', 'hs.w.deleteBody': 'This cannot be undone.',
    'hs.w.added': 'Now watching {n}', 'hs.w.menu': 'Watch long-term',
    'hs.w.err.invalid': 'Invalid name — type the program’s file name only, without a path', 'hs.w.err.full': 'At most 10 programs can be watched — delete one first',
    'hs.w.err.not-found': 'That program is not in the list',
    'hs.w.chart': 'Long-term data: {n}', 'hs.w.cpu': 'CPU', 'hs.w.mem': 'Memory', 'hs.w.io': 'Disk', 'hs.w.net': 'Network', 'hs.w.gpu': 'GPU',
    'hs.w.noData': 'Nothing recorded yet — the program is recorded while it runs',
    'hs.batt.charge': 'Charge', 'hs.batt.power': 'Power', 'hs.batt.s0': 'On battery', 'hs.batt.s1': 'Plugged in', 'hs.batt.s2': 'Charging',
    'hs.batt.chart': 'Battery', 'hs.batt.discharge': 'Discharging', 'hs.batt.charging': 'Charging',
    'span.live1s': 'Live · 1 s',
  });

  const METRICS = ['cpu', 'mem', 'gpu', 'temp', 'disk', 'net'];
  const S = {
    tab: 'live', timer: null, loadSeq: 0,
    rec: null, // { running, bytes, capacity, t:[], cpu:[], ... } – the 1-second buffer as last read
    cal: null, calMetric: 'cpu', calValue: 'avg',
    watch: null, watchSel: null,
  };
  const tabShown = (k) => shown(ID, k);

  /* ---------------- shell ---------------- */
  function buildShell() {
    const tabs = ['live', 'calendar', 'watch'].filter(tabShown);
    if (!tabs.includes(S.tab)) S.tab = tabs[0] || 'live';
    $(`#page-${ID}`).innerHTML = `
      <div class="hs-bar"><div class="seg" id="hsTabs">${tabs.map((k) =>
        `<button data-v="${k}" class="${S.tab === k ? 'active' : ''}">${t(`hs.tab.${k}`)}</button>`).join('')}</div></div>
      <div id="hsBody"></div>`;
    $$('#hsTabs button').forEach((b) => b.addEventListener('click', () => { if (S.tab !== b.dataset.v) { S.tab = b.dataset.v; load(); } }));
  }

  const tipOpt = (o) => ({ ...o, tooltip: { ...o.tooltip, triggerOn: 'mousemove|click' } });

  /* ---------------- live, 1 second ---------------- */
  function liveShell() {
    $('#hsBody').innerHTML = `
      <div class="card hs-live-head">
        <div><span class="hs-badge">${t('hs.live.badge')}</span> <span class="muted" id="hsLiveMeta"></span></div>
        <button class="btn" id="hsRecentToggle"></button>
      </div>
      <p class="muted hs-note">${esc(t('hs.live.note', { s: fmtInterval(state.settings.intervalSeconds) }))}</p>
      <div class="grid-charts" id="hsLiveCharts">
        <div class="card chart-card"><div class="card-head"><h3>${t('hs.ch.cpuGpu')}</h3></div><div class="chart" id="hs-l-cpu"></div></div>
        <div class="card chart-card"><div class="card-head"><h3>${t('hs.ch.mem')}</h3></div><div class="chart" id="hs-l-mem"></div></div>
        <div class="card chart-card"><div class="card-head"><h3>${t('hs.ch.disk')}</h3></div><div class="chart" id="hs-l-disk"></div></div>
        <div class="card chart-card"><div class="card-head"><h3>${t('hs.ch.net')}</h3></div><div class="chart" id="hs-l-net"></div></div>
        <div class="card chart-card wide"><div class="card-head"><h3>${t('hs.ch.temp')}</h3><span class="muted hs-small">${t('hs.live.tempNote')}</span></div><div class="chart sm" id="hs-l-temp"></div></div>
      </div>`;
    $('#hsRecentToggle').addEventListener('click', async () => {
      const on = !(S.rec?.running);
      const r = await call('history.setRecent', { on });
      if (!r?.ok) { toast(r?.error || 'error'); return; }
      S.rec = null;
      await refreshRecent();
    });
  }

  let alwaysKnown = null; // "always keep the last 10 minutes" as the app last reported it (null: not asked yet)

  // baseOption puts the legend at the bottom without room for it; leave space as app.js does for its legend chart
  const withLegendRoom = (o, opt) => (opt.legend ? { ...o, grid: { ...o.grid, bottom: 30 } } : o);

  async function refreshRecent() {
    const since = S.rec?.running && S.rec.t.length ? S.rec.t[S.rec.t.length - 1] : 0;
    const r = await call('history.recent', { since });
    if (!r?.ok) return;
    if (!r.running) { S.rec = { running: false, t: [] }; renderRecent(); return; }
    const p = r.points;
    alwaysKnown = !!r.always;
    // a restart (window reopened, or turned off and on) emptied the buffer: start the view again from its first sample
    if (!S.rec?.running || !since || S.rec.startedAt !== r.startedAt) {
      if (since && S.rec?.startedAt !== r.startedAt) { S.rec = null; return refreshRecent(); }
      S.rec = { running: true, t: [] };
    }
    const rec = S.rec;
    rec.bytes = r.bytes; rec.capacity = r.capacity; rec.startedAt = r.startedAt; rec.always = r.always;
    const keys = Object.keys(p).filter((k) => k !== 't');
    for (const k of keys) rec[k] ||= [];
    for (let i = 0; i < p.t.length; i++) {
      rec.t.push(p.t[i]);
      for (const k of keys) rec[k].push(p[k].length ? p[k][i] : null);
    }
    const extra = rec.t.length - r.capacity;
    if (extra > 0) { rec.t.splice(0, extra); for (const k of keys) rec[k].splice(0, extra); }
    renderRecent();
  }

  function renderRecent() {
    const rec = S.rec;
    const btn = $('#hsRecentToggle');
    if (!btn) return;
    btn.textContent = t(rec?.running ? 'hs.live.stop' : 'hs.live.start');
    $('#hsLiveMeta').textContent = rec?.running
      ? `${rec.always ? t('hs.live.always') : t('hs.live.sinceOpen', { t: fmtClock(rec.startedAt) })} · ${t('hs.live.count', { n: rec.t.length, max: rec.capacity })} · ${t('hs.live.mem', { b: fmtBytes(rec.bytes) })}`
      : t('hs.live.off');
    $('#hsLiveCharts').classList.toggle('hidden', !rec?.running);
    if (!rec?.running) return;
    const z = (k) => zip(rec.t, rec[k] || []);
    const now = rec.t.length ? rec.t[rec.t.length - 1] : Date.now();
    const x = { min: now - 600e3, max: now };
    const pct = { yFmt: (v) => `${v}%`, yMax: 100, valFmt: fmtPct, bytes: { interval: 25 } };
    const C = (n) => cssVar(n);
    const draw = (id, opt, ser) => {
      const o = withLegendRoom(tipOpt(baseOption(opt)), opt);
      getChart(id).setOption({ ...o, animation: false, xAxis: { ...o.xAxis, ...x, axisLabel: { ...o.xAxis.axisLabel, formatter: (v) => fmtClock(v) } }, series: ser }, true);
    };
    const withLines = (s, metric) => ({ ...s, markLine: thresholdLines(metric) });
    draw('hs-l-cpu', { ...pct, legend: true }, [
      withLines(series(t('s.cpu'), z('cpu'), C('--c-cpu')), 'cpu'),
      series(t('s.gpu'), z('gpu'), C('--c-gpu'), { areaA: 0.12 }),
    ]);
    draw('hs-l-mem', pct, [withLines(series(t('s.memUsed'), z('memPct'), C('--c-mem')), 'mem')]);
    const rb = (...ks) => ({ yFmt: (v) => fmtBytes(v), valFmt: fmtRate, bytes: byteAxis(...ks.map((k) => rec[k] || [])), legend: true });
    draw('hs-l-disk', rb('diskR', 'diskW'), [series(t('kpi.read'), z('diskR'), C('--c-disk-r')), series(t('kpi.write'), z('diskW'), C('--c-disk-w'))]);
    draw('hs-l-net', rb('netRx', 'netTx'), [series('↓', z('netRx'), C('--c-net-rx')), series('↑', z('netTx'), C('--c-net-tx'))]);
    draw('hs-l-temp', { yFmt: (v) => `${v}°`, valFmt: fmtTemp, bytes: { min: 20, max: 110, interval: 15 }, legend: true }, [
      withLines(series(t('s.cpuTemp'), z('cpuTemp'), C('--c-cpu'), { areaA: 0.12 }), 'temp'),
      series(t('s.gpuTemp'), z('gpuTemp'), C('--c-gpu'), { areaA: 0.12 }),
    ]);
  }

  /* ---------------- calendar ---------------- */
  function calShell() {
    $('#hsBody').innerHTML = `
      <div class="hs-tools">
        <div class="tool-group"><span class="muted">${t('hs.cal.metric')}</span><div class="seg" id="hsCalMetric">${METRICS.map((m) =>
          `<button data-v="${m}" class="${S.calMetric === m ? 'active' : ''}">${t(`hs.m.${m}`)}</button>`).join('')}</div></div>
        <div class="tool-group"><span class="muted">${t('hs.cal.value')}</span><div class="seg" id="hsCalValue">${['avg', 'peak'].map((v) =>
          `<button data-v="${v}" class="${S.calValue === v ? 'active' : ''}">${t(`hs.cal.${v}`)}</button>`).join('')}</div></div>
        <span class="muted hs-small" id="hsCalMeta"></span>
      </div>
      <div class="card"><div class="chart hs-cal" id="hs-cal"></div></div>
      <div class="card"><div class="card-head"><h3>${t('hs.cal.hours')}</h3><span class="muted hs-small">${t('hs.cal.click')}</span></div><div class="chart hs-hours" id="hs-hours"></div></div>`;
    $$('#hsCalMetric button').forEach((b) => b.addEventListener('click', () => { S.calMetric = b.dataset.v; load(); }));
    $$('#hsCalValue button').forEach((b) => b.addEventListener('click', () => { S.calValue = b.dataset.v; calShell(); renderCalendar(); }));
  }

  const calFmt = (m) => (m === 'temp' ? fmtTemp : m === 'disk' || m === 'net' ? fmtRate : fmtPct);

  async function loadCalendar() {
    const r = await call('history.calendar', { days: 30, metric: S.calMetric });
    if (!r?.ok) { toast(r?.error || 'error'); return; }
    S.cal = r;
    renderCalendar();
  }

  function openDay(d) {
    if (!d) return;
    state.rangeStack = [];
    state.range = { kind: 'custom', from: d.from, to: Math.min(d.to, Date.now()) };
    showPage('overview');
  }

  function renderCalendar() {
    const r = S.cal;
    if (!r || !$('#hs-cal')) return;
    const m = r.metric, fmt = calFmt(m), key = S.calValue === 'peak' ? 'peak' : 'avg';
    const th = chartTheme();
    $('#hsCalMeta').textContent = t('hs.cal.query', { ms: r.queryMs });
    const byDay = new Map(r.days.map((d) => [d.day, d]));
    const vals = r.days.map((d) => d[key]).filter((v) => v != null);
    const pctLike = m === 'cpu' || m === 'mem' || m === 'gpu';
    const vmax = pctLike ? 100 : m === 'temp' ? Math.max(60, ...vals) : Math.max(1, ...vals);
    const vmin = m === 'temp' ? Math.min(30, ...vals) : 0;
    // intensity of the metric's own colour (a strength, not a verdict: the thresholds colour the numbers in the tooltip)
    const colors = [alpha(metricColor(m), 0.12), metricColor(m)];
    const tip = (d) => {
      if (!d) return '';
      const ev = d.events ? Object.entries(d.events).map(([k, n]) => `<div>${esc(t(`hs.cal.ev.${k}`))}: <b class="num">${n}</b></div>`).join('') : '';
      const lv = (v) => { const l = levelOf(m, v); return l === 2 ? cssVar('--bad') : l === 1 ? cssVar('--warn') : th.text; };
      return `<div style="color:${th.muted};margin-bottom:4px">${esc(fmtDay(d.from))}</div>`
        + (d.avg == null && d.peak == null ? `<div>${t('hs.cal.noData')}</div>`
          : `<div>${t('hs.cal.avg')}: <b style="color:${lv(d.avg)}">${fmt(d.avg)}</b></div><div>${t('hs.cal.peak')}: <b style="color:${lv(d.peak)}">${fmt(d.peak)}</b></div>`
            + `<div>${t('hs.cal.covered')}: <b>${fmtDur(d.covered * 1000)}</b></div>`)
        + ev;
    };
    const first = r.days[0].day, last = r.days[r.days.length - 1].day;
    const cal = getChart('hs-cal');
    cal.setOption({
      textStyle: { fontFamily: th.font },
      tooltip: { confine: true, backgroundColor: th.surface, borderColor: th.border, textStyle: { color: th.text, fontSize: 12 },
        formatter: (p) => tip(byDay.get(p.value[0])) },
      visualMap: { min: vmin, max: vmax, calculable: false, orient: 'horizontal', left: 'center', bottom: 0, inRange: { color: colors },
        textStyle: { color: th.muted }, formatter: (v) => fmt(v), seriesIndex: 0 },
      calendar: {
        range: [first, last], top: 30, left: 40, right: 40, bottom: 50, cellSize: ['auto', 26],
        dayLabel: { color: th.muted, firstDay: lang() === 'ar' ? 6 : 1, nameMap: lang() === 'ar' ? ['أحد', 'إثنين', 'ثلاثاء', 'أربعاء', 'خميس', 'جمعة', 'سبت'] : 'en' },
        monthLabel: { color: th.muted, nameMap: 'en', formatter: (p) => new Intl.DateTimeFormat(locale(), { month: 'long' }).format(new Date(+p.yyyy, +p.M - 1, 1)) },
        yearLabel: { show: false },
        itemStyle: { color: 'transparent', borderColor: th.grid, borderWidth: 1 },
        splitLine: { lineStyle: { color: th.border } },
      },
      series: [
        { type: 'heatmap', coordinateSystem: 'calendar', data: r.days.filter((d) => d[key] != null).map((d) => [d.day, d[key]]) },
        // a dot on days with events: red when an alert fired, the accent colour for network / rule events only
        { type: 'scatter', coordinateSystem: 'calendar', symbol: 'circle', symbolSize: 7, symbolOffset: [0, 8], z: 5,
          itemStyle: { color: (p) => (byDay.get(p.value[0])?.events?.alerts ? cssVar('--bad') : cssVar('--accent')) },
          data: r.days.filter((d) => d.events).map((d) => [d.day, Object.values(d.events).reduce((a, b) => a + b, 0)]) },
      ],
    }, true);
    cal.off('click');
    cal.on('click', (p) => openDay(byDay.get(p.value?.[0])));

    // Day × hour grid of the chosen metric's hourly mean.
    const hours = getChart('hs-hours');
    const data = [];
    r.days.forEach((d, i) => d.hours.forEach((v, h) => { if (v != null) data.push([i, h, v]); }));
    const hvals = data.map((x) => x[2]);
    hours.setOption({
      textStyle: { fontFamily: th.font },
      tooltip: { confine: true, backgroundColor: th.surface, borderColor: th.border, textStyle: { color: th.text, fontSize: 12 },
        formatter: (p) => `${esc(fmtDay(r.days[p.value[0]].from))} · ${String(p.value[1]).padStart(2, '0')}:00<br><b>${fmt(p.value[2])}</b>` },
      grid: { left: 10, right: 14, top: 8, bottom: 50, containLabel: true },
      xAxis: { type: 'category', data: r.days.map((d) => new Intl.DateTimeFormat(locale(), { day: 'numeric', month: 'numeric' }).format(new Date(d.from))),
        axisLabel: { color: th.muted, fontSize: 10 }, axisLine: { lineStyle: { color: th.grid } }, inverse: lang() === 'ar' },
      yAxis: { type: 'category', data: [...Array(24).keys()].map((h) => String(h).padStart(2, '0')), axisLabel: { color: th.muted, fontSize: 10, interval: 2 },
        axisLine: { lineStyle: { color: th.grid } } },
      visualMap: { min: pctLike ? 0 : vmin, max: pctLike ? 100 : Math.max(vmin + 1, ...hvals), show: false, inRange: { color: colors } },
      series: [{ type: 'heatmap', data, itemStyle: { borderColor: th.surface, borderWidth: 1 } }],
    }, true);
    hours.off('click');
    hours.on('click', (p) => {
      const d = r.days[p.value[0]];
      const from = d.from + p.value[1] * 3600e3;
      state.rangeStack = [];
      state.range = { kind: 'custom', from, to: Math.min(from + 3600e3, Date.now()) };
      showPage('overview');
    });
  }

  /* ---------------- long-term watch ---------------- */
  function watchShell() {
    const names = [...new Set((state.live?.processes || []).map((p) => p.name).filter(Boolean))].sort((a, b) => a.localeCompare(b));
    $('#hsBody').innerHTML = `
      <div class="card">
        <div class="hs-tools">
          <input class="input" id="hsWatchName" list="hsWatchNames" maxlength="128" placeholder="${esc(t('hs.w.name'))}">
          <datalist id="hsWatchNames">${names.map((n) => `<option value="${esc(n)}">`).join('')}</datalist>
          <button class="btn primary" id="hsWatchAdd">${t('hs.w.add')}</button>
          <span class="muted hs-small" id="hsWatchMeta"></span>
        </div>
        <div class="hs-cap"><i id="hsWatchCap"></i></div>
        <p class="muted hs-note">${esc(t('hs.w.note'))}</p>
        <div id="hsWatchList"></div>
      </div>
      <div class="card hidden" id="hsWatchChartCard">
        <div class="card-head"><h3 id="hsWatchTitle"></h3></div>
        <div class="grid-charts">
          <div class="card chart-card"><div class="card-head"><h3>${t('hs.w.cpu')} · ${t('hs.w.gpu')}</h3></div><div class="chart sm" id="hs-w-cpu"></div></div>
          <div class="card chart-card"><div class="card-head"><h3>${t('hs.w.mem')}</h3></div><div class="chart sm" id="hs-w-mem"></div></div>
          <div class="card chart-card"><div class="card-head"><h3>${t('hs.w.io')}</h3></div><div class="chart sm" id="hs-w-io"></div></div>
          <div class="card chart-card"><div class="card-head"><h3>${t('hs.w.net')}</h3></div><div class="chart sm" id="hs-w-net"></div></div>
        </div>
      </div>`;
    const add = () => addWatch($('#hsWatchName').value);
    $('#hsWatchAdd').addEventListener('click', add);
    $('#hsWatchName').addEventListener('keydown', (e) => { if (e.key === 'Enter') add(); });
  }

  const watchErr = (code) => (I18N.en[`hs.w.err.${code}`] ? t(`hs.w.err.${code}`) : code || 'error');

  async function addWatch(name) {
    const r = await call('history.watchAdd', { name: String(name || '').trim() });
    if (!r?.ok) { toast(watchErr(r?.error), 4000); return false; }
    toast(t('hs.w.added', { n: name }));
    S.watch = r;
    if (state.page === ID && S.tab === 'watch') { $('#hsWatchName').value = ''; renderWatch(); }
    return true;
  }

  async function loadWatch() {
    const r = await call('history.watchList');
    if (!r?.ok) return;
    S.watch = r;
    renderWatch();
  }

  function renderWatch() {
    const w = S.watch;
    if (!w || !$('#hsWatchList')) return;
    $('#hsWatchMeta').textContent = `${t('hs.w.count', { n: w.items.length, max: w.max })} · ${t('hs.w.size', { u: fmtBytes(w.bytes), c: fmtBytes(w.capBytes, 0) })}${w.measured ? '' : ` ${t('hs.w.sizeEst')}`}`;
    $('#hsWatchCap').style.width = `${Math.min(100, (w.bytes * 100) / w.capBytes)}%`;
    $('#hsWatchAdd').disabled = w.items.length >= w.max;
    if (!w.items.length) { $('#hsWatchList').innerHTML = `<div class="empty">${esc(t('hs.w.empty'))}</div>`; return; }
    const range = (it) => (it.first ? `${fmtTime(it.first, { date: true })} — ${fmtTime(it.last, { date: true })}` : '—');
    $('#hsWatchList').innerHTML = `<table class="tbl hs-wtbl"><thead><tr>
        <th>${t('col.process')}</th><th>${t('hs.w.state')}</th><th>${t('hs.w.since')}</th><th>${t('hs.w.range')}</th><th class="r">${t('hs.w.rows')}</th><th></th></tr></thead><tbody>
      ${w.items.map((it) => `<tr class="${S.watchSel === it.id ? 'sel' : ''}">
        <td><b>${esc(it.name)}</b></td>
        <td><span class="hs-state ${it.active ? 'on' : ''}">${t(it.active ? 'hs.w.active' : 'hs.w.stopped')}</span></td>
        <td class="num">${fmtTime(it.since, { date: true })}</td>
        <td class="num">${range(it)}</td>
        <td class="r num">${fmtNum(it.rows, 0)}</td>
        <td class="hs-act">
          <button class="link" data-act="view" data-id="${it.id}">${t('hs.w.view')}</button>
          <button class="link" data-act="${it.active ? 'stop' : 'resume'}" data-id="${it.id}">${t(it.active ? 'hs.w.stop' : 'hs.w.resume')}</button>
          <button class="link danger" data-act="delete" data-id="${it.id}" data-name="${esc(it.name)}">${t('hs.w.delete')}</button>
        </td></tr>`).join('')}
      </tbody></table>`;
    $$('#hsWatchList [data-act]').forEach((b) => b.addEventListener('click', () => watchAction(b.dataset.act, +b.dataset.id, b.dataset.name)));
    if (S.watchSel && !w.items.some((it) => it.id === S.watchSel)) { S.watchSel = null; $('#hsWatchChartCard').classList.add('hidden'); }
  }

  async function watchAction(act, id, name) {
    let r;
    if (act === 'view') { S.watchSel = id; renderWatch(); await loadWatchSeries(); return; }
    if (act === 'stop' || act === 'resume') r = await call('history.watchSet', { id, active: act === 'resume' });
    if (act === 'delete') {
      if (!await confirmDialog(t('hs.w.deleteQ', { n: name }), t('hs.w.deleteBody'), t('hs.w.delete'))) return;
      r = await call('history.watchDelete', { id });
    }
    if (!r?.ok) { toast(watchErr(r?.error), 4000); return; }
    S.watch = r;
    renderWatch();
  }

  async function loadWatchSeries() {
    const id = S.watchSel;
    const it = S.watch?.items.find((x) => x.id === id);
    if (!it) return;
    const r = await call('history.watchSeries', { id, points: 600 });
    if (!r?.ok || S.watchSel !== id) return;
    S.watchSeries = { id, name: it.name, ...r };
    $('#hsWatchChartCard').classList.remove('hidden');
    $('#hsWatchTitle').textContent = t('hs.w.chart', { n: it.name });
    const empty = !r.t.length;
    const draw = (cid, opt, ser) => {
      const o = withLegendRoom(tipOpt(baseOption(opt)), opt);
      getChart(cid).setOption({ ...o, graphic: empty ? { type: 'text', left: 'center', top: 'middle', style: { text: t('hs.w.noData'), fill: cssVar('--muted') } } : null, series: ser }, true);
    };
    const C = (n) => cssVar(n);
    draw('hs-w-cpu', { yFmt: (v) => `${v}%`, valFmt: fmtPct, legend: true }, [
      { ...series(t('hs.w.cpu'), zip(r.t, r.cpu), C('--c-cpu')), markLine: thresholdLines('cpu') },
      series(t('hs.w.gpu'), zip(r.t, r.gpu), C('--c-gpu'), { areaA: 0.12 }),
    ]);
    draw('hs-w-mem', { yFmt: (v) => fmtBytes(v), valFmt: (v) => fmtBytes(v, 1), bytes: byteAxis(r.mem) }, [series(t('hs.w.mem'), zip(r.t, r.mem), C('--c-mem'))]);
    draw('hs-w-io', { yFmt: (v) => fmtBytes(v), valFmt: fmtRate, bytes: byteAxis(r.io) }, [series(t('hs.w.io'), zip(r.t, r.io), C('--c-disk-r'))]);
    draw('hs-w-net', { yFmt: (v) => fmtBytes(v), valFmt: fmtRate, bytes: byteAxis(r.net) }, [series(t('hs.w.net'), zip(r.t, r.net), C('--c-net-rx'))]);
  }

  /* ---------------- Settings: "always keep the last 10 minutes" (s24) ---------------- */
  // history.json, not AppSettings: applies at once through history.setRecent, outside the Save bar.
  settingsPart('data', () => {
    if (alwaysKnown === null) {
      alwaysKnown = false;
      call('history.recent', { since: Date.now() }).then((r) => {
        if (!r?.ok) return;
        alwaysKnown = !!r.always;
        const i = $('#hsAlways');
        if (i) i.checked = alwaysKnown;
      }).catch(() => {});
    }
    return row(t('hs.set.always'), t('hs.set.alwaysHint'),
      `<label class="switch"><input type="checkbox" id="hsAlways" ${alwaysKnown ? 'checked' : ''}><i></i></label>`);
  }, (host) => {
    const i = $('#hsAlways', host);
    if (!i) return;
    i.addEventListener('change', async () => {
      const want = i.checked;
      const r = await call('history.setRecent', { always: want });
      if (r?.ok) alwaysKnown = !!r.always;
      else { i.checked = !want; toast(t('csv.err.failed'), 3000); }
    });
  });

  /* ---------------- CSV export of the tab being shown (ui/export.js registry) ---------------- */
  const pad2 = (n) => String(n).padStart(2, '0');
  const stampCsv = (ms) => {
    const d = new Date(ms);
    return `${d.getFullYear()}-${pad2(d.getMonth() + 1)}-${pad2(d.getDate())} ${pad2(d.getHours())}:${pad2(d.getMinutes())}:${pad2(d.getSeconds())}`;
  };
  const numCsv = (v) => (typeof v === 'number' && Number.isFinite(v) ? v : null);
  const LIVE_COLS = ['cpu', 'mem', 'memPct', 'gpu', 'diskR', 'diskW', 'netRx', 'netTx', 'cpuTemp', 'gpuTemp'];
  async function historyExport() {
    if (S.tab === 'live') {
      // the 1-second series in memory, as the page holds it
      const rec = S.rec;
      if (!rec?.running) return { name: 'history-live', header: ['time', ...LIVE_COLS], rows: [] };
      const cols = LIVE_COLS.filter((k) => Array.isArray(rec[k]) && rec[k].some((v) => v != null));
      return { name: 'history-live', header: ['time', ...cols], rows: rec.t.map((ts, i) => [stampCsv(ts), ...cols.map((k) => numCsv(rec[k][i]))]) };
    }
    if (S.tab === 'calendar') {
      // one row per day and per hour of the chosen metric: hour "" is the whole day
      const r = S.cal;
      const header = ['date', 'hour', 'metric', 'avg', 'peak', 'recorded_s', 'alerts', 'network_events', 'rule_events'];
      if (!r?.days) return { name: 'history-calendar', header, rows: [] };
      const rows = [];
      for (const d of r.days) {
        if (d.avg == null && !d.events) continue;
        const ev = d.events || {};
        rows.push([d.day, '', r.metric, numCsv(d.avg), numCsv(d.peak), numCsv(d.covered), numCsv(ev.alerts ?? 0), numCsv(ev.network ?? 0), numCsv(ev.rules ?? 0)]);
        (d.hours || []).forEach((v, h) => { if (v != null) rows.push([d.day, h, r.metric, numCsv(v), null, null, null, null, null]); });
      }
      return { name: `history-calendar-${r.metric}`, header, rows };
    }
    // watched programs: the selected program's series, or the list when none is open
    const w = S.watchSeries;
    if (w && w.id === S.watchSel && Array.isArray(w.t)) {
      const cols = Object.keys(w).filter((k) => k !== 't' && Array.isArray(w[k]) && w[k].length === w.t.length);
      return { name: 'history-watch', header: ['time', 'program', ...cols], rows: w.t.map((ts, i) => [stampCsv(ts), w.name, ...cols.map((k) => numCsv(w[k][i]))]) };
    }
    const items = S.watch?.items || [];
    return {
      name: 'history-watch-list', header: ['program', 'active', 'since', 'first', 'last', 'samples'],
      rows: items.map((x) => [x.name, x.active, stampCsv(x.since), x.first ? stampCsv(x.first) : '', x.last ? stampCsv(x.last) : '', numCsv(x.rows)]),
    };
  }
  // export.js loads after this file: register once the page has started (both files run before ON_INIT)
  ON_INIT.push(() => { if (window.CSV_EXPORTERS) window.CSV_EXPORTERS[ID] = historyExport; });

  // Live page / processes: right-click → watch this program long-term.
  PROC_MENU_EXT.push((sel, app) => {
    const name = app?.name || sel.name;
    if (!name || !pageShown(ID) || !tabShown('watch')) return [];
    return [{ key: 'hs-watch', label: t('hs.w.menu'), run: async () => { if (await addWatch(name)) { S.tab = 'watch'; showPage(ID); } } }];
  });

  /* ---------------- page ---------------- */
  function subtitle() { return t(`hs.sub.${S.tab}`); }

  async function load() {
    stop();
    const seq = ++S.loadSeq;
    buildShell();
    updateSubtitle();
    if (S.tab === 'live') {
      liveShell();
      S.rec = null;
      await refreshRecent();
      if (seq === S.loadSeq && state.page === ID) {
        S.timer = setInterval(() => { if (!document.hidden && state.page === ID && S.tab === 'live' && !selectionHold()) refreshRecent().catch(() => {}); }, 1000);
      }
    } else if (S.tab === 'calendar') {
      calShell();
      await loadCalendar();
    } else {
      watchShell();
      await loadWatch();
      if (S.watchSel) await loadWatchSeries();
    }
  }

  function stop() { clearInterval(S.timer); S.timer = null; }

  registerPage(ID, { load, stop, subtitle }, { live: 'hs.tab.live', calendar: 'hs.tab.calendar', watch: 'hs.tab.watch', battery: 'hs.battery' });

  /* ---------------- overview: "live 1 s" next to the chart spans ---------------- */
  // The spans (whole period … 10 min) are views of the recorded history; this button opens the separate 1-second view.
  const origSpanSeg = buildSpanSeg;
  buildSpanSeg = function () {
    origSpanSeg();
    if (!pageShown(ID) || !tabShown('live')) return;
    const b = document.createElement('button');
    b.className = 'hs-span-live';
    b.textContent = t('span.live1s');
    b.title = t('hs.sub.live');
    b.addEventListener('click', () => { S.tab = 'live'; showPage(ID); });
    $('#spanSeg').appendChild(b);
  };

  /* ---------------- overview: battery in the strip, battery chart, threshold colours ---------------- */
  // The battery is one line in the overview's strip (a sixth KPI card would wrap onto a row of its own).
  const hasBattery = () => !!state.init?.hasBattery && tabShown('battery');
  const battHtml = (b) => {
    if (!b) return '';
    const st = b.state == null ? '' : ` · ${esc(t(`hs.batt.s${b.state}`))}`;
    const w = b.rateMw ? ` · <b class="num">${fmtWatt(Math.abs(b.rateMw) / 1000)}</b>` : '';
    return `${t('hs.battery')}: <b class="num">${fmtPct(b.percent)}</b>${st}${w}`;
  };
  const origStrip = renderStrip;
  renderStrip = function (sum) {
    origStrip(sum);
    if (hasBattery()) $('#strip').insertAdjacentHTML('beforeend', `<span class="sep"></span><span id="hsStripBatt">${battHtml(state.live?.battery)}</span>`);
  };
  // KPI colours from the shared thresholds (CPU, memory, GPU); the strip's battery follows the live data.
  const origKpisLive = updateKpisLive;
  updateKpisLive = function () {
    origKpisLive();
    const l = state.live;
    if (state.page !== 'overview' || !l) return;
    const sb = $('#hsStripBatt');
    if (sb) sb.innerHTML = battHtml(l.battery);
    const lv = { cpu: levelOf('cpu', l.cpu), mem: levelOf('mem', l.memTotal ? (l.memUsed * 100) / l.memTotal : null), gpu: levelOf('gpu', l.gpu) };
    for (const [id, level] of Object.entries(lv)) {
      const el = $(`#kpi-${id}`);
      if (!el) continue;
      el.classList.toggle('lvl-md', level === 1);
      el.classList.toggle('lvl-hi', level === 2);
    }
  };

  const origDrawSystem = drawSystemCharts;
  drawSystemCharts = function (sys) {
    origDrawSystem(sys);
    let card = $('#ch-batt-card');
    const any = hasBattery() && (sys.batt || []).some((v) => v != null);
    if (!any) { card?.classList.add('hidden'); return; }
    if (!card) {
      card = document.createElement('div');
      card.className = 'card chart-card wide';
      card.id = 'ch-batt-card';
      card.innerHTML = `<div class="card-head"><h3>${t('hs.batt.chart')}</h3><div class="legend" id="lg-batt"></div></div><div class="chart sm" id="ch-batt"></div>`;
      $('#page-overview .grid-charts').appendChild(card);
      if (!OV_CHARTS.includes('ch-batt')) OV_CHARTS.push('ch-batt');
    }
    card.classList.remove('hidden');
    const cC = cssVar('--c-net-rx'), cP = cssVar('--c-disk-w');
    const watts = sys.battRate.map((v) => (v == null ? null : Math.round(v / 100) / 10));
    const o = tipOpt(baseOption({ yFmt: (v) => `${v}%`, yMax: 100, valFmt: (v) => fmtPct(v), bytes: { interval: 25 }, win: state.win }));
    o.tooltip.formatter = (ps) => {
      const i = ps[0]?.dataIndex;
      if (i == null) return '';
      const st = sys.battState[i];
      return `<div style="color:${cssVar('--muted')}">${fmtFull(sys.t[i], true)}</div>${t('hs.batt.charge')}: <b>${fmtPct(sys.batt[i])}</b>`
        + (watts[i] != null ? `<br>${t('hs.batt.power')}: <b>${fmtWatt(watts[i])}</b>` : '')
        + (st != null ? `<br>${esc(t(`hs.batt.s${st}`))}` : '');
    };
    getChart('ch-batt').setOption({
      ...o,
      yAxis: [o.yAxis, { type: 'value', position: 'right', splitLine: { show: false }, axisLabel: { color: cssVar('--muted'), fontSize: 11, formatter: (v) => `${v} W` } }],
      series: [
        series(t('hs.batt.charge'), zip(sys.t, sys.batt), cC),
        { ...series(t('hs.batt.power'), zip(sys.t, watts), cP, { area: false, width: 1, dashed: true }), yAxisIndex: 1 },
      ],
    }, true);
    legend('#lg-batt', [[t('hs.batt.charge'), cC], [`${t('hs.batt.power')} (− ${t('hs.batt.discharge')} / + ${t('hs.batt.charging')})`, cP]]);
  };
})();
