'use strict';
/* The MCP server row of the Privacy card (Settings): an off-by-default switch for `ResourceLens.exe --mcp`, and, when
   it is on, what the server shows, what it never shows, and the command line an AI client is given.
   Plugs into app.js through settingsPart('privacy', …), which safety.js places inside the Privacy card. */
(() => {
  Object.assign(I18N.ar, {
    'mcp.title': 'خادم MCP للقراءة فقط',
    'mcp.hint': 'يتيح لتطبيق ذكاء اصطناعي تشغّله أنت (مثل Claude) أن يسأل ResourceLens عن استهلاك جهازك. مغلق افتراضياً. يعمل على جهازك فقط: لا يفتح منفذاً ولا يتصل بالإنترنت.',
    'mcp.shows': 'ما يُتاح له',
    'mcp.show1': 'نظرة عامة: آخر قياس ومتوسطات الفترة وقممها (المعالج، الذاكرة، القرص، مجاميع بايتات الشبكة، كرت الشاشة، الحرارة، الطاقة، البطارية).',
    'mcp.show2': 'أكثر التطبيقات استهلاكاً في فترة (أسماء الملفات التنفيذية ووصفها فقط) واتجاه نمو ذاكرتها.',
    'mcp.show3': 'سلاسل زمنية للنظام، وأحداث التنبيه (ذاكرة أو معالج أو حرارة) مع أكثر التطبيقات استهلاكاً وقتها.',
    'mcp.show4': 'قائمة الخدمات وعناصر بدء التشغيل (الاسم والوصف والحالة واسم الملف). للعرض فقط: لا يستطيع تشغيل شيء ولا إيقافه ولا تغييره.',
    'mcp.never': 'ما لا يُتاح له أبداً',
    'mcp.never1': 'عناوين النوافذ.',
    'mcp.never2': 'سطور أوامر العمليات.',
    'mcp.never3': 'العناوين الشبكية: لا عناوين IP ولا أسماء مضيفين ولا اتصالات.',
    'mcp.never4': 'المسارات الكاملة للملفات (اسم الملف فقط)، ومجلد بياناتك.',
    'mcp.cmd': 'سطر التشغيل لإعطائه لتطبيق الذكاء الاصطناعي (يشغّله التطبيق بنفسه عند الحاجة، ولا يلزم أن يكون ResourceLens مفتوحاً):',
    'mcp.copy': 'نسخ سطر التشغيل',
    'mcp.copied': 'نُسخ سطر التشغيل',
    'mcp.save': 'يسري المفتاح بعد «حفظ». وهو يقرأ سجلك المحفوظ فقط، فلا يرى إلا ما سجّله ResourceLens بإعداداتك الحالية.',
  });
  Object.assign(I18N.en, {
    'mcp.title': 'Read-only MCP server',
    'mcp.hint': 'Lets an AI app you run (such as Claude) ask ResourceLens about your PC\'s resource use. Off by default. Local only: no port is opened and nothing goes to the internet.',
    'mcp.shows': 'What it can show',
    'mcp.show1': 'An overview: the latest reading and the averages and peaks of a period (CPU, memory, disk, network byte totals, GPU, temperature, power, battery).',
    'mcp.show2': 'The applications that used the most in a period (executable file names and descriptions only) and how their memory is trending.',
    'mcp.show3': 'System time series, and alert events (memory, CPU or temperature) with the applications using the most at that time.',
    'mcp.show4': 'The list of services and startup items (name, description, state, file name). Listing only: it cannot start, stop or change anything.',
    'mcp.never': 'What it can never show',
    'mcp.never1': 'Window titles.',
    'mcp.never2': 'Process command lines.',
    'mcp.never3': 'Network addresses: no IP addresses, no host names, no connections.',
    'mcp.never4': 'Full file paths (file names only), and your data folder.',
    'mcp.cmd': 'The command line to give your AI app (the app starts it itself when needed; ResourceLens does not have to be open):',
    'mcp.copy': 'Copy the command line',
    'mcp.copied': 'Command line copied',
    'mcp.save': 'The switch takes effect after Save. It reads your saved history only, so it sees just what ResourceLens recorded with your current settings.',
  });

  /** The command as typed in a terminal or an MCP client's config: the installed exe, quoted, then the switch. */
  const mcpCommand = (init) => `"${init?.exePath || 'ResourceLens.exe'}" --mcp`;

  settingsPart('privacy', (d, init) => {
    const rowHtml = row(t('mcp.title'), t('mcp.hint'), sw('mcpEnabled'));
    if (!d.mcpEnabled) return `<div id="mcpRow">${rowHtml}</div>`;
    const li = (keys) => keys.map((k) => `<li>${t(k)}</li>`).join('');
    return `<div id="mcpRow">${rowHtml}
    <div class="note mcp-note" id="mcpNote">
      <b>${t('mcp.shows')}</b>
      <ul>${li(['mcp.show1', 'mcp.show2', 'mcp.show3', 'mcp.show4'])}</ul>
      <b>${t('mcp.never')}</b>
      <ul class="mcp-never">${li(['mcp.never1', 'mcp.never2', 'mcp.never3', 'mcp.never4'])}</ul>
      <div class="mcp-cmd-label">${t('mcp.cmd')}</div>
      <div class="cmdline" id="mcpCmd">${esc(mcpCommand(init))}</div>
      <div class="btn-row" style="margin-top:8px"><button class="btn" id="mcpCopy">${t('mcp.copy')}</button></div>
      <div class="mcp-save">${t('mcp.save')}</div>
    </div></div>`;
  }, (host, d) => {
    $('#mcpCopy', host)?.addEventListener('click', async () => {
      try { await navigator.clipboard.writeText(mcpCommand(state.init)); toast(t('mcp.copied')); } catch (e) { toast(e.message); }
    });
  });
})();
