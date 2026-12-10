'use strict';
/* Coloured thresholds (Phase 3). The one definition is src/Thresholds.cs: red is the user's alert threshold (Settings),
   yellow starts a fixed margin below it, GPU uses the CPU values. This file only reads the margins from the app
   (history.thresholds) and colours with them; until they arrive nothing is coloured. Loaded after app.js. */
const THRESH = { margins: null };

/** { warn, bad } for 'cpu' | 'gpu' | 'mem' | 'temp', or null (no threshold, or margins not loaded yet). */
function thresholdsOf(metric) {
  const m = THRESH.margins, s = state.settings;
  if (!m || !s) return null;
  const k = metric === 'gpu' ? 'cpu' : metric;
  const bad = k === 'cpu' ? s.alertCpuPercent : k === 'mem' ? s.alertMemoryPercent : k === 'temp' ? s.alertTempC : null;
  return bad == null || m[k] == null ? null : { warn: bad - m[k], bad };
}
/** 0 = normal, 1 = yellow, 2 = red, -1 = no value / no threshold. */
function levelOf(metric, v) {
  if (v == null || isNaN(v)) return -1;
  const th = thresholdsOf(metric);
  if (!th) return -1;
  return v >= th.bad ? 2 : v >= th.warn ? 1 : 0;
}
/** CSS class for a level: prefix-hi (red), prefix-md (yellow), '' otherwise ('heat' matches the tables' classes). */
function levelClass(metric, v, prefix = 'lvl') {
  const l = levelOf(metric, v);
  return l === 2 ? `${prefix}-hi` : l === 1 ? `${prefix}-md` : '';
}
/** ECharts markLines for a chart of the metric: dashed yellow and red lines at the boundaries. */
function thresholdLines(metric) {
  const th = thresholdsOf(metric);
  if (!th) return undefined;
  const line = (y, color) => ({ yAxis: y, lineStyle: { color, type: 'dashed', width: 1, opacity: 0.7 }, label: { show: false } });
  return { silent: true, symbol: 'none', data: [line(th.warn, cssVar('--warn')), line(th.bad, cssVar('--bad'))] };
}

ON_INIT.push(() => {
  call('history.thresholds').then((r) => {
    if (!r?.ok) return;
    THRESH.margins = r.margins;
    if (state.page === 'overview') updateKpisLive();
  }).catch(() => { /* module missing: nothing coloured */ });
});
