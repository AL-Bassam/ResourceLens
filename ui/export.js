'use strict';
/* Export the page being shown to a CSV file ("CSV" button in the header).
   Every page has an exporter that returns { name, header[], rows[][] }; C# validates it, asks where to save, and writes
   UTF-8 with a BOM and formula-safe cells (CsvExport.cs). Chart pages export the raw numbers behind the charts;
   table pages export the table as it is displayed (the columns the user has not hidden, in the current sort order,
   with the text shown on screen); Settings exports the settings as name/value pairs. */
(() => {
  Object.assign(I18N.ar, {
    'csv.btn': 'CSV', 'csv.title': 'تصدير هذه الصفحة إلى ملف CSV', 'csv.none': 'لا يوجد في هذه الصفحة ما يُصدَّر.',
    'csv.saved': 'حُفظ {n} صفاً في الملف', 'csv.empty': 'لا توجد بيانات في هذه الصفحة بعد.',
    'csv.err.invalid': 'تعذّر تجهيز الجدول للتصدير.', 'csv.err.too-big': 'الجدول أكبر من الحد المسموح للتصدير.',
    'csv.err.write-failed': 'تعذّرت كتابة الملف. اختر مكاناً آخر.', 'csv.err.failed': 'فشل التصدير.',
    'csv.time': 'الوقت', 'csv.section': 'القسم', 'csv.app': 'التطبيق', 'csv.value': 'القيمة', 'csv.key': 'الإعداد',
  });
  Object.assign(I18N.en, {
    'csv.btn': 'CSV', 'csv.title': 'Export this page to a CSV file', 'csv.none': 'There is nothing to export on this page.',
    'csv.saved': 'Saved {n} rows to the file', 'csv.empty': 'There is no data on this page yet.',
    'csv.err.invalid': 'The table could not be prepared for export.', 'csv.err.too-big': 'The table is larger than the export limit.',
    'csv.err.write-failed': 'The file could not be written. Choose another place.', 'csv.err.failed': 'Export failed.',
    'csv.time': 'Time', 'csv.section': 'Section', 'csv.app': 'App', 'csv.value': 'Value', 'csv.key': 'Setting',
  });

  const pad = (n) => String(n).padStart(2, '0');
  /** Local date-time in a form every spreadsheet reads: 2026-12-10 14:05:09. */
  const stamp = (ms) => {
    const d = new Date(ms);
    return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())} ${pad(d.getHours())}:${pad(d.getMinutes())}:${pad(d.getSeconds())}`;
  };
  /** Text as shown, without the invisible direction marks the page adds around numbers. */
  const clean = (s) => String(s ?? '').replace(/[‎‏؜‪-‮⁦-⁩]/g, '').replace(/\s*\n\s*/g, ' — ').replace(/[ \t]+/g, ' ').trim();
  const num = (v) => (typeof v === 'number' && Number.isFinite(v) ? v : null);

  /** Parts of a cell that are controls or decoration, not its value: buttons ("Details"), the expand caret, the
      instance-count badge, icon letters, form controls. */
  const NOT_VALUE = 'button, input, select, textarea, img, svg, .caret, .cnt, .ph, .switch, .mini-btn, [data-csv-skip]';
  /** The text of a cell as shown, without its controls. The copy is laid out off-screen so innerText keeps the line
      breaks between the name and its sub-line (a detached copy would run them together). */
  function cellText(cell, stage) {
    if (!cell.querySelector(NOT_VALUE)) return clean(cell.innerText);
    // Same table, row and cell classes around the copy, so the page's styles (block sub-lines) apply to it too.
    const table = cell.closest('table');
    const row = cell.parentElement;
    const tbl = document.createElement('table');
    tbl.className = table?.className || '';
    const section = document.createElement(row?.parentElement?.tagName === 'THEAD' ? 'thead' : 'tbody');
    const tr = document.createElement('tr');
    tr.className = row?.className || '';
    const copy = cell.cloneNode(true);
    copy.removeAttribute('id');
    copy.querySelectorAll('[id]').forEach((el) => el.removeAttribute('id'));
    copy.querySelectorAll(NOT_VALUE).forEach((el) => el.remove());
    tr.appendChild(copy);
    section.appendChild(tr);
    tbl.appendChild(section);
    stage.replaceChildren(tbl);
    return clean(copy.innerText);
  }

  /** The visible table with the most rows on the page, as { header, rows }. Columns with no heading and no text (checkboxes, buttons) are dropped. */
  function scrapeTable(page) {
    const tables = $$(`#page-${page} table`).filter((tb) => tb.tBodies.length && tb.querySelector('tbody tr'));
    if (!tables.length) return null;
    const tb = tables.reduce((a, b) => (b.querySelectorAll('tbody tr').length > a.querySelectorAll('tbody tr').length ? b : a));
    const stage = document.createElement('div');
    stage.setAttribute('aria-hidden', 'true');
    stage.style.cssText = 'position:fixed;left:-100000px;top:0;width:2000px;opacity:0;pointer-events:none'; // not visibility:hidden: innerText skips hidden text
    stage.dir = document.documentElement.dir;
    document.body.appendChild(stage);
    try {
      return scrapeInto(tb, stage);
    } finally { stage.remove(); }
  }
  function scrapeInto(tb, stage) {
    const heads = [...tb.querySelectorAll('thead tr:last-child th')].map((th) => cellText(th, stage));
    const body = [...tb.querySelectorAll('tbody tr')].filter((tr) => !tr.classList.contains('hidden') && tr.cells.length);
    const grid = body.map((tr) => [...tr.cells].map((td) => cellText(td, stage)));
    const width = Math.max(heads.length, ...grid.map((r) => r.length));
    const keep = [];
    for (let i = 0; i < width; i++) if (heads[i] || grid.some((r) => r[i])) keep.push(i);
    if (!keep.length) return null;
    return {
      header: keep.map((i) => heads[i] || `#${i + 1}`),
      rows: grid.filter((r) => r.some(Boolean)).map((r) => keep.map((i) => r[i] ?? '')),
    };
  }
  const tableExporter = (page) => async () => {
    const tb = scrapeTable(page);
    return tb ? { name: page, ...tb } : null;
  };

  const SYS_COLS = ['cpu', 'cpuMax', 'mem', 'memMax', 'memTotal', 'commit', 'commitLimit', 'diskR', 'diskW', 'netRx', 'netTx', 'gpu', 'gpuMax',
    'cpuTemp', 'cpuTempMax', 'gpuTemp', 'gpuTempMax', 'cpuMhz', 'gpuMhz', 'pkgPower', 'gpuPower', 'gpuDed', 'gpuShared', 'fan'];
  /** The system series behind the overview charts, for the chosen range (bucketed by the app, up to 2000 rows). */
  async function overviewExport() {
    const r = currentRange();
    const s = await call('system', { from: r.from, to: r.to, points: 2000 });
    const cols = SYS_COLS.filter((k) => Array.isArray(s[k]) && s[k].some((v) => v != null));
    return { name: 'overview', header: ['time', ...cols], rows: (s.t || []).map((ts, i) => [stamp(ts), ...cols.map((k) => num(s[k][i]))]) };
  }
  /** The last minutes of 1-second readings behind the performance page. */
  async function perfExport() {
    const p = state.perfData;
    if (!p?.times?.length) return null;
    const keys = Object.keys(p.history || {}).filter((k) => Array.isArray(p.history[k]));
    return { name: 'performance', header: ['time', ...keys], rows: p.times.map((ts, i) => [stamp(ts), ...keys.map((k) => num(p.history[k][i]))]) };
  }
  /** Top lists and alert events for the chosen range. */
  async function insightsExport() {
    const r = currentRange();
    const [ins, events] = await Promise.all([call('insights', r), call('events', r)]);
    const rows = [];
    const add = (sec, list, key) => { for (const p of list || []) rows.push([sec, p.name ?? p.app ?? '', num(p[key])]); };
    add('cpu', ins.topCpu, 'cpu');
    add('disk', ins.topDisk, 'io');
    add('net', ins.topNet, 'net');
    for (const e of events || []) rows.push([`alert-${e.kind}`, stamp(e.ts), num(e.value)]);
    return { name: 'insights', header: [t('csv.section'), t('csv.app'), t('csv.value')], rows };
  }
  function settingsExport() {
    const s = state.settings || {};
    const flat = (v) => (v == null ? '' : Array.isArray(v) ? v.join(';') : typeof v === 'object' ? JSON.stringify(v) : v);
    return { name: 'settings', header: [t('csv.key'), t('csv.value')], rows: Object.keys(s).sort().map((k) => [k, flat(s[k])]) };
  }

  // page -> () => Promise<{ name, header, rows } | null>. Other files may add their own (EXPORTERS.myPage = …).
  const EXPORTERS = {
    overview: overviewExport, perf: perfExport, insights: insightsExport, settings: async () => settingsExport(),
    moments: tableExporter('moments'), live: tableExporter('live'), processes: tableExporter('processes'),
    startup: tableExporter('startup'), services: tableExporter('services'), network: tableExporter('network'),
    rules: tableExporter('rules'), counters: tableExporter('counters'),
  };
  window.CSV_EXPORTERS = EXPORTERS;

  let busy = false;
  async function exportNow() {
    if (busy) return;
    busy = true;
    try {
      const fn = EXPORTERS[state.page];
      const table = fn ? await fn() : null;
      if (!table || !table.rows.length) { toast(t(table ? 'csv.empty' : 'csv.none'), 3500); return; }
      const res = await call('exportPageCsv', { name: table.name, header: table.header, rows: table.rows });
      if (res?.cancelled) return;
      if (res?.ok) toast(t('csv.saved', { n: res.rows }), 3500);
      else toast(t(`csv.err.${res?.error || 'failed'}`) || t('csv.err.failed'), 4500);
    } catch (e) {
      console.error(e);
      toast(t('csv.err.failed'), 4000);
    } finally { busy = false; }
  }

  function wire() {
    const b = $('#btnCsv');
    if (!b) return;
    b.addEventListener('click', exportNow);
    sync();
  }
  function sync() {
    const b = $('#btnCsv');
    if (!b) return;
    b.title = t('csv.title');
    $('#csvLabel').textContent = t('csv.btn');
    b.classList.toggle('hidden', !EXPORTERS[state.page]);
  }

  // Keep the button's label and visibility in step with the page and the language.
  const baseShow = showPage;
  showPage = (page) => { baseShow(page); sync(); };
  const baseApplyI18n = applyI18n;
  applyI18n = () => { baseApplyI18n(); sync(); };
  ON_INIT.push(wire);
})();
