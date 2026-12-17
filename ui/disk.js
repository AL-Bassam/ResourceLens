'use strict';
/* Disks page (phase 6): one card per physical disk with its model, size, bus and controller driver, and — only when the
   user presses "Read health" — the disk's own health report: the NVMe SMART / Health log (02h) or the ATA SMART
   attributes. Nothing is read when the page opens, nothing is retried, nothing is recorded. Which disks may be asked is
   decided by the app at the moment of the read (Windows' own driver, from Microsoft); the page only shows the outcome.
   API: disk.list, disk.health {disk}. */
(() => {
  const ID = 'disk';

  Object.assign(I18N.ar, {
    'nav.disk': 'الأقراص', 'title.disk': 'الأقراص',
    'dk.sub': 'صحة الأقراص كما يُبلغ عنها القرص نفسه — تُقرأ فقط حين تضغط «قراءة الصحة»',
    'dk.note': 'تُقرأ الصحة فقط من الأقراص التي يديرها مشغّل مدمج في Windows من Microsoft (stornvme أو storahci أو atapi)، وبأوامر قراءة فقط. لا يُكتب شيء على القرص، ولا تُحفظ القراءة في السجل، ولا تُكرَّر تلقائياً.',
    'dk.read': 'قراءة الصحة', 'dk.readAgain': 'قراءة مجدداً', 'dk.retry': 'إعادة المحاولة', 'dk.reading': 'جارٍ القراءة…',
    'dk.size': 'الحجم', 'dk.bus': 'الناقل', 'dk.driver': 'المشغّل', 'dk.volumes': 'الأقسام', 'dk.kind': 'النوع',
    'dk.ssd': 'SSD', 'dk.hdd': 'قرص دوّار (HDD)', 'dk.number': 'القرص {n}',
    'dk.readAt': 'قُرئت {t}', 'dk.empty': 'لم يُعثر على أقراص.',
    'dk.v.good': 'سليم', 'dk.v.warn': 'تحذير', 'dk.v.bad': 'حرج',
    'dk.vt.good': 'لا يُبلغ القرص عن أي مشكلة.',
    'dk.vt.warn': 'القرص يعمل، لكن فيه ما يستحق المتابعة.',
    'dk.vt.bad': 'القرص يُبلغ عن مشكلة حرجة: انسخ بياناتك المهمة احتياطياً.',
    'dk.unsupported': 'غير مدعوم: مشغّل هذا القرص ({d}) ليس من مشغلات Windows المدمجة، ولم يُرسَل إليه أي استعلام.',
    'dk.unknownDriver': 'غير مدعوم: تعذّر التعرف على مشغّل هذا القرص، ولم يُرسَل إليه أي استعلام.',
    'dk.diskFilter': 'غير مدعوم: على هذا القرص برنامج تشغيل وسيط ليس من Windows ({d})، فلم يُرسَل إليه استعلام صحة.',
    'dk.err.disk-filter': 'على هذا القرص برنامج تشغيل وسيط ليس من Windows، فلم يُرسَل استعلام',
    'dk.err.driver-changed': 'تغيّر مشغّل هذا القرص أثناء القراءة، فلم يُرسَل استعلام',
    'dk.notInTree': 'لم يُعثر على هذا القرص في شجرة الأجهزة، ولم يُرسَل إليه أي استعلام.',
    'dk.needsAdmin': 'قراءة صحة أقراص SATA تحتاج تشغيل ResourceLens بصلاحيات المسؤول، ولا يطلبها البرنامج لهذه القراءة.',
    'dk.failed': 'تعذّرت القراءة: {e}',
    'dk.err.invalid': 'رقم قرص غير صالح',
    'dk.err.not-found': 'لم يُعثر على القرص (ربما فُصل)',
    'dk.err.ambiguous': 'أكثر من جهاز يحمل رقم هذا القرص، فلم يُرسَل استعلام',
    'dk.err.vendor-driver': 'مشغّل هذا القرص ليس من مشغلات Windows المدمجة، فلم يُرسَل إليه استعلام',
    'dk.err.unknown-driver': 'تعذّر التعرف على مشغّل هذا القرص، فلم يُرسَل إليه استعلام',
    'dk.err.bus': 'ناقل القرص لا يوافق مشغّله، فلم يُرسَل استعلام',
    'dk.err.needs-admin': 'تحتاج القراءة صلاحيات المسؤول',
    'dk.err.open-failed': 'تعذّر فتح القرص',
    'dk.err.busy': 'قراءة أخرى جارية — انتظر حتى تنتهي',
    'dk.err.timeout': 'لم يُجب القرص خلال 15 ثانية',
    'dk.err.query-failed': 'رفض القرص أو مشغّله الاستعلام',
    'dk.err.bad-answer': 'جاء الرد بشكل غير متوقع فلم يُعرض',
    'dk.err.smart-off': 'خاصية SMART غير مفعّلة أو غير مدعومة في هذا القرص',
    'dk.k.temp': 'الحرارة', 'dk.k.used': 'العمر المستهلك', 'dk.k.spare': 'المساحة الاحتياطية', 'dk.k.poh': 'ساعات التشغيل',
    'dk.k.cycles': 'مرات التشغيل', 'dk.k.written': 'البيانات المكتوبة', 'dk.k.readData': 'البيانات المقروءة',
    'dk.k.unsafe': 'إيقاف غير آمن', 'dk.k.media': 'أخطاء الوسائط', 'dk.k.errlog': 'سجلات الأخطاء',
    'dk.k.realloc': 'قطاعات مُعاد تخصيصها', 'dk.k.pending': 'قطاعات معلّقة', 'dk.k.uncorrectable': 'قطاعات غير قابلة للتصحيح',
    'dk.spareOf': 'الحد الأدنى', 'dk.u.hours': 'ساعة', 'dk.u.min': 'دقيقة', 'dk.u.times': 'مرة',
    'dk.cw.title': 'تحذيرات حرجة من القرص:',
    'dk.cw.0': 'المساحة الاحتياطية تحت حدّها الأدنى', 'dk.cw.1': 'الحرارة تجاوزت حدّها',
    'dk.cw.2': 'تراجعت موثوقية القرص (أخطاء وسائط أو أخطاء داخلية)', 'dk.cw.3': 'القرص في وضع القراءة فقط',
    'dk.cw.4': 'فشلت ذاكرة النسخ الاحتياطي', 'dk.cw.5': 'منطقة الذاكرة الدائمة للقراءة فقط',
    'dk.checksum': 'مجموع التحقق في صفحة SMART غير صحيح: قد تكون القيم غير دقيقة.',
    'dk.raw': 'كل القيم', 'dk.rawShort': 'جدول كل القيم',
    'dk.col.field': 'الحقل', 'dk.col.value': 'القيمة',
    'dk.f.criticalWarning': 'بايت التحذير الحرج', 'dk.f.temperature': 'الحرارة المركّبة', 'dk.f.spare': 'المساحة الاحتياطية المتاحة',
    'dk.f.spareThreshold': 'حدّ المساحة الاحتياطية', 'dk.f.used': 'نسبة العمر المستهلك', 'dk.f.unitsRead': 'وحدات البيانات المقروءة',
    'dk.f.unitsWritten': 'وحدات البيانات المكتوبة', 'dk.f.hostReads': 'أوامر القراءة', 'dk.f.hostWrites': 'أوامر الكتابة',
    'dk.f.busy': 'وقت انشغال المتحكم', 'dk.f.cycles': 'مرات التشغيل', 'dk.f.poh': 'ساعات التشغيل', 'dk.f.unsafe': 'مرات الإيقاف غير الآمن',
    'dk.f.media': 'أخطاء الوسائط وسلامة البيانات', 'dk.f.errlog': 'عدد سجلات الأخطاء', 'dk.f.warnTemp': 'وقت الحرارة فوق حدّ التحذير',
    'dk.f.critTemp': 'وقت الحرارة فوق الحدّ الحرج', 'dk.f.sensor': 'حساس الحرارة {n}', 'dk.f.unit': '(الوحدة = 512 000 بايت)',
    'dk.a.id': 'المعرّف', 'dk.a.name': 'الخاصية', 'dk.a.current': 'الحالية', 'dk.a.worst': 'الأسوأ', 'dk.a.thr': 'الحد',
    'dk.a.raw': 'القيمة الخام', 'dk.a.type': 'النوع', 'dk.a.prefail': 'تنبئ بالعطل', 'dk.a.oldage': 'تقادم', 'dk.a.failing': 'بلغت حدّها',
    'dk.a.model': 'الطراز', 'dk.a.firmware': 'البرنامج الثابت', 'dk.a.unknown': 'خاصية خاصة بالشركة المصنّعة',
    'dk.csv.disk': 'القرص', 'dk.csv.model': 'الطراز',
  });
  Object.assign(I18N.en, {
    'nav.disk': 'Disks', 'title.disk': 'Disks',
    'dk.sub': 'Disk health as the disk itself reports it — read only when you press “Read health”',
    'dk.note': 'Health is read only from disks run by a Microsoft driver built into Windows (stornvme, storahci or atapi), with read-only commands. Nothing is written to the disk, the reading is not saved to the history, and it is never repeated on its own.',
    'dk.read': 'Read health', 'dk.readAgain': 'Read again', 'dk.retry': 'Try again', 'dk.reading': 'Reading…',
    'dk.size': 'Size', 'dk.bus': 'Bus', 'dk.driver': 'Driver', 'dk.volumes': 'Volumes', 'dk.kind': 'Type',
    'dk.ssd': 'SSD', 'dk.hdd': 'Hard disk (HDD)', 'dk.number': 'Disk {n}',
    'dk.readAt': 'Read {t}', 'dk.empty': 'No disks found.',
    'dk.v.good': 'Healthy', 'dk.v.warn': 'Warning', 'dk.v.bad': 'Critical',
    'dk.vt.good': 'The disk reports no problem.',
    'dk.vt.warn': 'The disk works, but something is worth watching.',
    'dk.vt.bad': 'The disk reports a critical problem: back up your important data.',
    'dk.unsupported': 'Not supported: this disk’s driver ({d}) is not one built into Windows, and no query was sent to it.',
    'dk.unknownDriver': 'Not supported: this disk’s driver could not be identified, and no query was sent to it.',
    'dk.diskFilter': 'Not supported: a non-Windows filter driver sits on this disk ({d}), so no health query was sent to it.',
    'dk.err.disk-filter': 'A non-Windows filter driver sits on this disk, so nothing was sent',
    'dk.err.driver-changed': 'This disk’s driver changed during the read, so nothing was sent',
    'dk.notInTree': 'This disk was not found in the device tree, and no query was sent to it.',
    'dk.needsAdmin': 'Reading the health of SATA disks needs ResourceLens to run as administrator; the app does not ask for it for this reading.',
    'dk.failed': 'The reading failed: {e}',
    'dk.err.invalid': 'Invalid disk number',
    'dk.err.not-found': 'The disk was not found (it may have been removed)',
    'dk.err.ambiguous': 'More than one device has this disk’s number, so nothing was sent',
    'dk.err.vendor-driver': 'This disk’s driver is not one built into Windows, so nothing was sent to it',
    'dk.err.unknown-driver': 'This disk’s driver could not be identified, so nothing was sent to it',
    'dk.err.bus': 'The disk’s bus does not match its driver, so nothing was sent',
    'dk.err.needs-admin': 'The reading needs administrator rights',
    'dk.err.open-failed': 'The disk could not be opened',
    'dk.err.busy': 'Another reading is in progress — wait for it to finish',
    'dk.err.timeout': 'The disk did not answer within 15 seconds',
    'dk.err.query-failed': 'The disk or its driver refused the query',
    'dk.err.bad-answer': 'The answer was not in the expected form, so it is not shown',
    'dk.err.smart-off': 'SMART is off or not supported on this disk',
    'dk.k.temp': 'Temperature', 'dk.k.used': 'Life used', 'dk.k.spare': 'Available spare', 'dk.k.poh': 'Power-on hours',
    'dk.k.cycles': 'Power cycles', 'dk.k.written': 'Data written', 'dk.k.readData': 'Data read',
    'dk.k.unsafe': 'Unsafe shutdowns', 'dk.k.media': 'Media errors', 'dk.k.errlog': 'Error log entries',
    'dk.k.realloc': 'Reallocated sectors', 'dk.k.pending': 'Pending sectors', 'dk.k.uncorrectable': 'Uncorrectable sectors',
    'dk.spareOf': 'threshold', 'dk.u.hours': 'h', 'dk.u.min': 'min', 'dk.u.times': '',
    'dk.cw.title': 'Critical warnings from the disk:',
    'dk.cw.0': 'Available spare below its threshold', 'dk.cw.1': 'Temperature beyond its threshold',
    'dk.cw.2': 'Reliability degraded (media or internal errors)', 'dk.cw.3': 'The disk is in read-only mode',
    'dk.cw.4': 'Volatile memory backup failed', 'dk.cw.5': 'Persistent memory region is read-only',
    'dk.checksum': 'The SMART page checksum is wrong: the values may not be accurate.',
    'dk.raw': 'All values', 'dk.rawShort': 'All-values table',
    'dk.col.field': 'Field', 'dk.col.value': 'Value',
    'dk.f.criticalWarning': 'Critical warning byte', 'dk.f.temperature': 'Composite temperature', 'dk.f.spare': 'Available spare',
    'dk.f.spareThreshold': 'Available spare threshold', 'dk.f.used': 'Percentage used', 'dk.f.unitsRead': 'Data units read',
    'dk.f.unitsWritten': 'Data units written', 'dk.f.hostReads': 'Host read commands', 'dk.f.hostWrites': 'Host write commands',
    'dk.f.busy': 'Controller busy time', 'dk.f.cycles': 'Power cycles', 'dk.f.poh': 'Power-on hours', 'dk.f.unsafe': 'Unsafe shutdowns',
    'dk.f.media': 'Media and data integrity errors', 'dk.f.errlog': 'Error information log entries', 'dk.f.warnTemp': 'Time above the warning temperature',
    'dk.f.critTemp': 'Time above the critical temperature', 'dk.f.sensor': 'Temperature sensor {n}', 'dk.f.unit': '(unit = 512,000 bytes)',
    'dk.a.id': 'ID', 'dk.a.name': 'Attribute', 'dk.a.current': 'Current', 'dk.a.worst': 'Worst', 'dk.a.thr': 'Threshold',
    'dk.a.raw': 'Raw value', 'dk.a.type': 'Type', 'dk.a.prefail': 'Pre-failure', 'dk.a.oldage': 'Old age', 'dk.a.failing': 'At threshold',
    'dk.a.model': 'Model', 'dk.a.firmware': 'Firmware', 'dk.a.unknown': 'Vendor-specific attribute',
    'dk.csv.disk': 'Disk', 'dk.csv.model': 'Model',
  });

  /** Common ATA SMART attribute names [ar, en]; any other id is vendor-specific. */
  const ATA_NAMES = {
    1: ['معدّل أخطاء القراءة', 'Raw read error rate'], 2: ['أداء الإنتاجية', 'Throughput performance'], 3: ['زمن بدء الدوران', 'Spin-up time'],
    4: ['مرات البدء والتوقف', 'Start/stop count'], 5: ['قطاعات مُعاد تخصيصها', 'Reallocated sectors'], 7: ['معدّل أخطاء البحث', 'Seek error rate'],
    8: ['أداء زمن البحث', 'Seek time performance'], 9: ['ساعات التشغيل', 'Power-on hours'], 10: ['محاولات إعادة الدوران', 'Spin retry count'],
    11: ['محاولات المعايرة', 'Calibration retry count'], 12: ['مرات التشغيل', 'Power cycle count'], 170: ['الكتل الاحتياطية المتاحة', 'Available reserved space'],
    171: ['أخطاء البرمجة', 'Program fail count'], 172: ['أخطاء المسح', 'Erase fail count'], 173: ['متوسط مرات المسح', 'Wear leveling count'],
    174: ['انقطاع كهرباء غير متوقع', 'Unexpected power loss count'], 177: ['تسوية التآكل', 'Wear range delta'], 179: ['الكتل الاحتياطية المستخدمة', 'Used reserved block count'],
    181: ['أخطاء البرمجة', 'Program fail count'], 182: ['أخطاء المسح', 'Erase fail count'], 183: ['تخفيض سرعة SATA', 'SATA downshift errors'],
    184: ['أخطاء من طرف لطرف', 'End-to-end errors'], 187: ['أخطاء غير قابلة للتصحيح مُبلَّغ عنها', 'Reported uncorrectable errors'],
    188: ['انتهاء مهلة الأوامر', 'Command timeout'], 189: ['كتابة عالية', 'High fly writes'], 190: ['حرارة تدفق الهواء', 'Airflow temperature'],
    191: ['أخطاء الصدمات', 'G-sense error rate'], 192: ['إيقاف طارئ', 'Power-off retract count'], 193: ['دورات التحميل', 'Load cycle count'],
    194: ['الحرارة', 'Temperature'], 195: ['تصحيح الأخطاء بالعتاد', 'Hardware ECC recovered'], 196: ['أحداث إعادة التخصيص', 'Reallocation events'],
    197: ['قطاعات معلّقة', 'Current pending sectors'], 198: ['قطاعات غير قابلة للتصحيح', 'Offline uncorrectable'], 199: ['أخطاء CRC في الكابل', 'UDMA CRC errors'],
    200: ['أخطاء الكتابة', 'Write error rate'], 202: ['العمر المتبقي', 'Percent lifetime remaining'], 230: ['العمر المتبقي', 'Life curve status'],
    231: ['العمر المتبقي', 'SSD life left'], 232: ['الاحتياطي المتاح', 'Available reserved space'], 233: ['مؤشر التآكل', 'Media wearout indicator'],
    235: ['انقطاع كهرباء', 'Power loss protection'], 241: ['إجمالي الكتابة', 'Total LBAs written'], 242: ['إجمالي القراءة', 'Total LBAs read'],
  };
  const ataName = (id) => (ATA_NAMES[id] ? ATA_NAMES[id][lang() === 'ar' ? 0 : 1] : t('dk.a.unknown'));

  const DISK_SVG = '<svg viewBox="0 0 24 24" aria-hidden="true"><rect x="3" y="5" width="18" height="14" rx="2.5" fill="none" stroke="currentColor" stroke-width="2"/><path d="M7 15h.01M11 15h6" stroke="currentColor" stroke-width="2" stroke-linecap="round"/></svg>';
  const VERDICT_CLS = { good: 'ok', warn: 'warn', bad: 'bad' };

  let disks = null;     // last disk.list answer
  let reading = null;   // disk number being read, or null

  const num = (v, d = 0) => N(esc(fmtNum(v, d)));
  const withUnit = (v, unit, d = 0) => (v == null ? '—' : `${num(v, d)}${unit ? ` <small class="dk-unit">${esc(unit)}</small>` : ''}`);

  async function load() {
    disks = await call('disk.list');
    render();
  }

  function render() {
    const host = $(`#page-${ID}`);
    const list = disks?.disks || [];
    host.innerHTML = `<div class="note dk-note">${esc(t('dk.note'))}</div>
      ${list.length ? list.map(card).join('') : `<div class="card"><div class="empty">${esc(t('dk.empty'))}</div></div>`}`;
    $$('[data-dk-read]', host).forEach((b) => b.addEventListener('click', () => readHealth(Number(b.dataset.dkRead))));
  }

  function card(d) {
    const name = d.model || t('dk.number', { n: d.number });
    const facts = [
      [t('dk.size'), d.size ? N(esc(fmtBytes(d.size))) : '—'],
      [t('dk.bus'), esc(d.bus || '—')],
      [t('dk.kind'), d.ssd == null ? '—' : esc(t(d.ssd ? 'dk.ssd' : 'dk.hdd'))],
      [t('dk.driver'), d.driver ? `<span class="path">${esc(d.driver)}${d.provider ? ` · ${esc(d.provider)}` : ''}</span>` : '—'],
      ...(d.volumes?.length ? [[t('dk.volumes'), `<span class="path">${esc(d.volumes.join(' '))}</span>`]] : []),
    ];
    const h = d.health;
    const busy = reading === d.number;
    let action = '';
    if (d.queryable && !d.needsAdmin) {
      const label = busy ? t('dk.reading') : !h ? t('dk.read') : h.ok ? t('dk.readAgain') : t('dk.retry');
      action = `<button class="btn ${h?.ok ? '' : 'primary'}" data-dk-read="${d.number}" ${reading != null ? 'disabled' : ''}>${esc(label)}</button>`;
    }
    const badge = h?.ok ? `<span class="badge ${VERDICT_CLS[h.verdict] || 'info'} dk-verdict">${esc(t(`dk.v.${h.verdict}`))}</span>` : '';
    let body;
    if (!d.queryable) {
      body = `<div class="note">${esc(d.reason === 'vendor-driver' ? t('dk.unsupported', { d: d.driver }) : d.reason === 'disk-filter' ? t('dk.diskFilter', { d: d.stack || '' }) : d.reason === 'not-found' ? t('dk.notInTree') : t('dk.unknownDriver'))}</div>`;
    } else if (d.needsAdmin) {
      body = `<div class="note">${esc(t('dk.needsAdmin'))}</div>`;
    } else if (!h) {
      body = '';
    } else if (!h.ok) {
      const why = t(`dk.err.${h.error}`) === `dk.err.${h.error}` ? h.error : t(`dk.err.${h.error}`);
      body = `<div class="note warn dk-error">${esc(t('dk.failed', { e: why }))} <span class="path">${esc([h.error, h.detail].filter(Boolean).join(' · '))}</span></div>`;
    } else {
      body = h.protocol === 'nvme' ? nvmeBody(h) : ataBody(h);
    }
    const when = h ? `<div class="muted dk-when">${esc(t('dk.readAt', { t: fmtTime(h.at, { seconds: true }) }))}</div>` : '';
    return `<div class="card dk-card" data-disk="${d.number}">
      <div class="dk-head">
        <div class="dk-title">${DISK_SVG}<div><b>${esc(name)}</b><div class="muted">${esc(t('dk.number', { n: d.number }))}</div></div></div>
        <div class="dk-actions">${badge}${action}</div>
      </div>
      <div class="kv dk-kv">${facts.map(([k, v]) => `<span>${esc(k)}</span><b>${v}</b>`).join('')}</div>
      ${body}
      ${when}
    </div>`;
  }

  function verdictLine(h) {
    return `<div class="dk-vline dk-${esc(h.verdict)}">${esc(t(`dk.vt.${h.verdict}`))}</div>`;
  }

  /** NVMe: the key fields as small tiles, the critical-warning bits spelled out, and every field in a folded table. */
  function nvmeBody(h) {
    const x = h.nvme;
    const bits = [0, 1, 2, 3, 4, 5].filter((b) => x.criticalWarning & (1 << b));
    const tiles = [
      [t('dk.k.temp'), x.temperatureC == null ? '—' : N(esc(fmtTemp(x.temperatureC))), ''],
      [t('dk.k.used'), N(esc(`${fmtNum(x.percentageUsed, 0)}%`)), x.percentageUsed >= 90 ? 'dk-warn-text' : ''],
      [t('dk.k.spare'), `${N(esc(`${fmtNum(x.availableSpare, 0)}%`))} <small class="dk-sub">${esc(t('dk.spareOf'))} ${N(esc(`${fmtNum(x.spareThreshold, 0)}%`))}</small>`, x.availableSpare < x.spareThreshold ? 'dk-bad-text' : ''],
      [t('dk.k.poh'), withUnit(x.powerOnHours, t('dk.u.hours')), ''],
      [t('dk.k.cycles'), withUnit(x.powerCycles, t('dk.u.times')), ''],
      [t('dk.k.written'), N(esc(fmtBytes(x.bytesWritten))), ''],
      [t('dk.k.readData'), N(esc(fmtBytes(x.bytesRead))), ''],
      [t('dk.k.unsafe'), num(x.unsafeShutdowns), ''],
      [t('dk.k.media'), num(x.mediaErrors), x.mediaErrors > 0 ? 'dk-warn-text' : ''],
      [t('dk.k.errlog'), num(x.errorLogEntries), ''],
    ];
    const rows = [
      [t('dk.f.criticalWarning'), N(`0x${x.criticalWarning.toString(16).toUpperCase().padStart(2, '0')}`)],
      [t('dk.f.temperature'), x.temperatureC == null ? '—' : N(esc(fmtTemp(x.temperatureC)))],
      [t('dk.f.spare'), N(`${esc(fmtNum(x.availableSpare, 0))}%`)],
      [t('dk.f.spareThreshold'), N(`${esc(fmtNum(x.spareThreshold, 0))}%`)],
      [t('dk.f.used'), N(`${esc(fmtNum(x.percentageUsed, 0))}%`)],
      [`${t('dk.f.unitsRead')} ${t('dk.f.unit')}`, `${num(x.dataUnitsRead)} (${N(esc(fmtBytes(x.bytesRead)))})`],
      [`${t('dk.f.unitsWritten')} ${t('dk.f.unit')}`, `${num(x.dataUnitsWritten)} (${N(esc(fmtBytes(x.bytesWritten)))})`],
      [t('dk.f.hostReads'), num(x.hostReadCommands)],
      [t('dk.f.hostWrites'), num(x.hostWriteCommands)],
      [t('dk.f.busy'), withUnit(x.busyMinutes, t('dk.u.min'))],
      [t('dk.f.cycles'), num(x.powerCycles)],
      [t('dk.f.poh'), withUnit(x.powerOnHours, t('dk.u.hours'))],
      [t('dk.f.unsafe'), num(x.unsafeShutdowns)],
      [t('dk.f.media'), num(x.mediaErrors)],
      [t('dk.f.errlog'), num(x.errorLogEntries)],
      [t('dk.f.warnTemp'), withUnit(x.warningTempMinutes, t('dk.u.min'))],
      [t('dk.f.critTemp'), withUnit(x.criticalTempMinutes, t('dk.u.min'))],
      ...(x.sensorsC || []).map((c, i) => (c == null ? null : [t('dk.f.sensor', { n: i + 1 }), N(esc(fmtTemp(c)))])).filter(Boolean),
    ];
    return `${verdictLine(h)}
      ${bits.length ? `<div class="note warn dk-bits"><b>${esc(t('dk.cw.title'))}</b><ul>${bits.map((b) => `<li>${esc(t(`dk.cw.${b}`))}</li>`).join('')}</ul></div>` : ''}
      <div class="mini-kpis dk-kpis">${tiles.map(([k, v, cls]) => `<div class="mini"><span>${esc(k)}</span><b class="${cls}">${v}</b></div>`).join('')}</div>
      ${shown(ID, 'raw') ? `<details class="dk-raw"><summary>${esc(t('dk.raw'))}</summary><div class="table-wrap"><table><thead><tr><th>${esc(t('dk.col.field'))}</th><th class="r">${esc(t('dk.col.value'))}</th></tr></thead><tbody>
        ${rows.map(([k, v]) => `<tr><td>${esc(k)}</td><td class="r">${v}</td></tr>`).join('')}</tbody></table></div></details>` : ''}`;
  }

  /** ATA: temperature, hours, cycles and the three sector counts as tiles, the attribute table folded. */
  function ataBody(h) {
    const a = h.ata;
    const attr = (id) => a.attributes.find((x) => x.id === id);
    const raw = (id) => attr(id)?.raw;
    const tiles = [
      [t('dk.k.temp'), a.temperatureC == null ? '—' : N(esc(fmtTemp(a.temperatureC))), ''],
      [t('dk.k.poh'), withUnit(raw(9), t('dk.u.hours')), ''],
      [t('dk.k.cycles'), withUnit(raw(12), t('dk.u.times')), ''],
      [t('dk.k.realloc'), raw(5) == null ? '—' : num(raw(5)), raw(5) > 0 ? 'dk-warn-text' : ''],
      [t('dk.k.pending'), raw(197) == null ? '—' : num(raw(197)), raw(197) > 0 ? 'dk-warn-text' : ''],
      [t('dk.k.uncorrectable'), raw(198) == null ? '—' : num(raw(198)), raw(198) > 0 ? 'dk-warn-text' : ''],
    ];
    return `${verdictLine(h)}
      ${a.checksumOk ? '' : `<div class="note warn">${esc(t('dk.checksum'))}</div>`}
      <div class="kv dk-kv">${a.model ? `<span>${esc(t('dk.a.model'))}</span><b>${esc(a.model)}</b>` : ''}${a.firmware ? `<span>${esc(t('dk.a.firmware'))}</span><b>${esc(a.firmware)}</b>` : ''}</div>
      <div class="mini-kpis dk-kpis">${tiles.map(([k, v, cls]) => `<div class="mini"><span>${esc(k)}</span><b class="${cls}">${v}</b></div>`).join('')}</div>
      ${shown(ID, 'raw') ? `<details class="dk-raw"><summary>${esc(t('dk.raw'))}</summary><div class="table-wrap"><table><thead><tr>
        <th class="r">${esc(t('dk.a.id'))}</th><th>${esc(t('dk.a.name'))}</th><th class="r">${esc(t('dk.a.current'))}</th><th class="r">${esc(t('dk.a.worst'))}</th>
        <th class="r">${esc(t('dk.a.thr'))}</th><th class="r">${esc(t('dk.a.raw'))}</th><th>${esc(t('dk.a.type'))}</th></tr></thead><tbody>
        ${a.attributes.map((x) => `<tr class="${x.failing ? 'dk-failing' : ''}"><td class="r">${N(x.id)}</td><td>${esc(ataName(x.id))}</td><td class="r">${N(x.current)}</td><td class="r">${N(x.worst)}</td>
          <td class="r">${N(x.threshold)}</td><td class="r">${num(x.raw)}</td><td>${esc(t(x.prefail ? 'dk.a.prefail' : 'dk.a.oldage'))}${x.failing ? ` · <b class="dk-bad-text">${esc(t('dk.a.failing'))}</b>` : ''}</td></tr>`).join('')}
      </tbody></table></div></details>` : ''}`;
  }

  async function readHealth(n) {
    if (reading != null) return;
    reading = n;
    render();
    let res;
    try { res = await call('disk.health', { disk: n }); } catch (e) { res = { ok: false, error: 'query-failed', detail: e.message, at: Date.now() }; }
    reading = null;
    const d = disks?.disks?.find((x) => x.number === n);
    if (d) d.health = res;
    if (state.page === ID) render();
    if (!res.ok) toast(t(`dk.err.${res.error}`), 5000);
  }

  /** CSV: one row per value shown — disk, model, field, value. */
  async function diskExport() {
    if (!disks) disks = await call('disk.list');
    const rows = [];
    const strip = (html) => { const el = document.createElement('div'); el.innerHTML = html; return el.textContent.trim(); };
    for (const d of disks.disks || []) {
      const add = (k, v) => rows.push([d.number, d.model || '', k, v]);
      add(t('dk.bus'), d.bus || '');
      add(t('dk.size'), d.size || '');
      add(t('dk.driver'), [d.driver, d.provider].filter(Boolean).join(' · '));
      const h = d.health;
      if (!d.queryable) add(t('dk.read'), d.reason || '');
      else if (!h) continue;
      else if (!h.ok) add(t('dk.read'), [h.error, h.detail].filter(Boolean).join(' · '));
      else {
        add(t('dk.read'), t(`dk.v.${h.verdict}`));
        const host = document.createElement('div');
        host.innerHTML = h.protocol === 'nvme' ? nvmeBody(h) : ataBody(h);
        for (const tile of $$('.mini', host)) add(strip(tile.querySelector('span').innerHTML), strip(tile.querySelector('b').innerHTML));
      }
    }
    return { name: 'disks', header: [t('dk.csv.disk'), t('dk.csv.model'), t('dk.col.field'), t('dk.col.value')], rows };
  }
  ON_INIT.push(() => { if (window.CSV_EXPORTERS) window.CSV_EXPORTERS[ID] = diskExport; });

  registerPage(ID, { load, subtitle: () => t('dk.sub') }, { raw: 'dk.rawShort' });
})();
