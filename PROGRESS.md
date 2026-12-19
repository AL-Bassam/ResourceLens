# PROGRESS.md — سجل التقدم

> يُحدَّث بعد كل مرحلة. كل رقم هنا نتيجة أمر نُفِّذ فعلاً، والأمر مذكور معه. ما لم يُنفَّذ مكتوب عنه «غير مُتحقَّق».
> بيانات المستخدم خاصة: لا يظهر هنا إلا أحجام وأعداد.

## 2026-12-20 — المرحلة 9-اتساق — اتساق التوثيق والنصوص

فُحصت الوثائق والنصوص مقابل الكود عند `e79f152` (والإصدار يبقى 1.6.0). **نصوص وتوثيق فقط؛ لم يُغيَّر كود C#.**

### 1. فحص i18n (سكربت Node، لا بالعين)

- يقرأ السكربت كل كتل `Object.assign(I18N.ar|en, {…})` في `ui/*.js` و`i18n.js` و`i18n-v3.js`، ويجمع كل `t('…')` و`data-i18n` و`data-i18n-ph` وكل `t(\`prefix.${x}\`)` الديناميكي (بالبادئة).
- النتيجة: **1401 مفتاحاً في كل من العربية والإنجليزية** (1375 في `v1.6.0`)، **963 مفتاحاً مستعملاً حرفياً**، 0 ناقص قبل الإصلاح وبعده، 0 مفتاح في لغة دون الأخرى، ولا فرق في متغيرات `{n}` بين اللغتين.
- المفاتيح المضافة بعد `v1.6.0` (26) كلها مستعملة: `upd.*` عبر `sub(\`upd.${status}\`)`، و`su.err.elevated|file-type|redirected` عبر `su.err.${e}`، و`pa.err.not-yours` و`pa.err.session0` و`net.err.security` و`rl.refused*` و`rl.pb.refused` و`rl.ev.refused`. لا مفاتيح يتيمة جديدة.
- لا نص إنجليزي ثابت يستحق الترجمة في ما أُضيف منذ `v1.6.0` (الباقي: `aria-label="close"` في `index.html` قديم ولا يظهر للمستخدم).
- **أُصلح:** عبارة عربية ركيكة في `rl.refused` («تُخطّيت {n} عملية») صارت «جرى تخطّي {n} عملية…».

### 2. ما صُحِّح في الوثائق

- `README.md` و`README.en.md`: الخصوصية صارت تعدّ الاتصالات الثلاثة صراحة (DNS العكسي: مفعّل افتراضياً ويُطفأ؛ إشعار الإصدارات: مغلق افتراضياً؛ «البحث على الإنترنت»: نقرة منك تفتح المتصفح على Bing ولا يتصل البرنامج بنفسه)؛ أُضيف الإشعار إلى قائمة المزايا؛ أُضيفت القيود الأمنية عند التشغيل كمسؤول (عمليات حسابك فقط، رفض حظر برامج الحماية، رفض حذف عناصر البدء واستعادتها مرفوعاً، عدم فتح ملفات الشبكة). الملفان متطابقان في المزايا والمتطلبات والخصوصية.
- `CHANGELOG.md` و`CHANGELOG.ar.md`: المداخل نفسها في 1.7.0 و1.6.0 و1.5.0 (8 و17 و23 بنداً في كل لغة). أُضيف إلى 1.7.0 تفصيل التوقيع على مرحلتين و`-PublishOnly`/`-AppExe`. تطابقت البنود مع `git log v1.6.0..HEAD` (المرحلة 8، التوقيع على مرحلتين، H1، M1، M2، M3، L1).
- `ARCHITECTURE.md` 6.4: أُضيفت إعدادات `ReverseDns=true` و`McpEnabled=false` و`UpdateCheck=false` و`UpdateLastCheck` و`UpdateNotifiedTag`. جدول عمليات المساعد ورموز الخروج (0 و10–16 و20 و`0x10000`) مطابقان لـ `ElevatedHelper.cs` (9 صفوف، `smart.read` مذكورة «لم يُبنَ»).
- `RULES.md`: القاعدة 1.7 كانت تقول إن `CHANGELOG.md` إنجليزي فقط؛ صُحِّحت. والقاعدة 6.7 تذكر الآن «البحث على الإنترنت» وأنه ليس طلباً من التطبيق.
- `PRD.md` القسم 6 كان عنوانه «القرار المعلّق» وفيه «لا يُكتب كود قبل الجواب»؛ صُحِّح إلى «حُسم في 2026-12-17» مع إحالة صحيحة إلى `ARCHITECTURE.md` القسم 17.
- `docs/DEVELOPMENT.md`: «ARM64 below» صارت «above»؛ وأُضيفت إلى الجدول ملفات `UpdateChecker.cs` و`TrayUpdate.cs` و`ui/update.js` و`ModProcPolicy.cs` و`SelfTestSecurity.cs` و`SelfTestUpdate.cs`. مفاتيح `--check` و`--selftest` و`--selftest-admin` و`--mcp` (رمز الخروج 3 مغلقاً) موصوفة كما تسلك.
- `CODE_SIGNING_POLICY.md`: أسماء المتغيرات الستة وطلبا التوقيع مطابقة لـ `build.yml` وللسطر في README؛ أُضيف في الخصوصية أن DNS العكسي يُطفأ وأن «البحث على الإنترنت» يفتح المتصفح بنقرتك فقط.
- `TASKS.md`: تاريخ آخر تحديث، وت9.3 مُعلَّمة. المراحل 8 و9.1 و9.2 كانت صحيحة. لم تُعلَّم مهام الإصدار (الوسم والنشر).
- الإحالات: كل «القسم X.Y» في الوثائق صحيح؛ إحالات «RULES.md 6.7/6.4» ترقيم بنود القسم 6 وليست عناوين.

### 3. الاختبارات (على نسخ جديدة من `%TEMP%\rl-baseline-data`، بلا rules/network/counters.json، وحُذفت بعدها)

- `build-setup.ps1`: 0 أخطاء، 0 تحذيرات (`publish\ResourceLens.exe` 51.9 MB، المثبّت 21.3 MB).
- `--selftest`: RESULT OK، رمز الخروج 0.
- `--check` (أول مرة): 6 أسطر FAIL من العلّة المعروفة (صورتا الإعدادات «timed out» وعرض الثانية الواحدة)، و`errors: []`. **أُعيد مرة واحدة على نسخة جديدة: 0 FAIL، 555 ok، و`errors: []`.**

---

## 2026-12-18 — المرحلة 9-أمني — المراجعة الأمنية النهائية

> وكيل مستقل (Opus 5.5) على الفرع `worktree-agent-aac786432eee485a1`، كان على `afa857e` فتقدّم إلى `9919450` بـ `git merge --ff-only 9919450`. راجع الكود كله مقابل `RULES.md` (3 و4 و6) و`PRD.md` و`ARCHITECTURE.md`. لم يُدفع شيء، ولم يُلمس `main` ولا الوسوم ولا الإصدار (1.6.0)، ولا أمر `gh` يغيّر حالة (قراءة فقط: مطابقة SHA الإجراءات بوسومها). لا مكتبات جديدة، ولا شيء من Argus. لم يُطلب UAC ولم يعمل شيء مرفوعاً. كل تشغيل على نسخة جديدة من `%TEMP%\rl-baseline-data` (بلا `rules.json`/`network.json`/`counters.json`) في `%TEMP%\rl9sec-*` مع `RESOURCELENS_DATADIR`، ومخرجات `--check` في مجلد مؤقت خارج المستودع؛ حُذفت كلها. `%LOCALAPPDATA%\ResourceLens` والنسخة المثبتة العاملة لم تُمَسّا.

### 1. النتيجة

**ملاحظة عالية واحدة (H1) وأُصلحت** في `134a1db`: في الفئة ج (التطبيق كله مرفوع) كان «إنهاء العملية/الشجرة/المهمة» من الجدول الرئيسي، وإغلاق القواعد («ممنوع» و«حد النسخ»)، يصلان إلى عمليات مستخدمين آخرين وحسابات النظام والجلسة 0 والعمليات الحرجة، لأن .NET نفسها تفعّل `SeDebugPrivilege` في كل عملية مرفوعة. أربع ملاحظات متوسطة وتسع منخفضة؛ **M1 وM2 وM3 وL1 أُصلحت في 2026-12-20** (القسم 7)، والباقي (L2–L9) مفتوح. س23: **منخفضة** (التقييم والإصلاح المقترح في القسم 4).

### 2. الملاحظات

| # | الدرجة | الموضع | السيناريو | الحالة |
|---|---|---|---|---|
| H1 | HIGH | `src/TaskManager.cs:40–68` عند `9919450` (`ProcessControl.Kill`/`KillApp`)؛ `src/ModRulesNative.cs:171–178` (`RulesOs.Kill`) يناديها `src/ModRules.cs:257` و`:296` | المُنشئ الساكن لـ `System.Diagnostics.ProcessManager` يفعّل `SeDebugPrivilege` على رمز العملية (تحققتُ من IL في `System.Diagnostics.Process.dll` 10.0.13 وفي النسخة المقلّمة داخل الحزمة؛ أي `Process.GetProcessById`/`GetProcesses` يشغّله). في عملية مرفوعة ينجح `OpenProcess(PROCESS_TERMINATE)` إذن على كل عملية غير محمية (PPL)، وهذه المسارات لم تفحص إلا الاسم وPID ≤ 4: لا مالك ولا جلسة 0 ولا `IsProcessCritical`. فالمستخدم المرفوع ينهي عمليات مستخدم آخر أو خدمة أو عملية حرجة غير مذكورة بالاسم (توقف النظام)، والقواعد تفعل ذلك **تلقائياً** من `rules.json` الذي يكتبه أي برنامج بحساب المستخدم (مثلاً «ممنوع: Sysmon64.exe» أو مضاد فيروسات غير محمي). يخالف `RULES.md` 4 و`PRD.md` 5.7. وحده `ProcPolicy` (المرحلة 2) كان يفحص المالك | **أُصلحت في `134a1db`**: `ProcPolicy.OwnerRefusal` (العلم الحرج، الجلسة 0، مستخدم الرمز) يُفحص على المقبض نفسه قبل `TerminateProcess` في `ProcessControl.Kill`/`KillApp` و`RulesOs.Kill`؛ الشجرة تُبنى بـ PID الأب ووقت البدء ويُفحص كل فرع وحده، وشجرة فيها ResourceLens تُرفض؛ نصّا خطأ جديدان في الواجهة؛ 7 فحوص جديدة في `--selftest` |
| M1 | MEDIUM | `src/TaskManager.cs:156–197` (`SetPriority`، `SetEfficiency`)؛ `src/ModRulesNative.cs:77–169` (`Open`، `Apply`، `Restrain`، `Restore`)؛ `src/ModRules.cs:265`؛ `src/ModRulesBalance.cs` | للسبب نفسه تغيّر النسخة المرفوعة الأولوية والأنوية وEcoQoS وأولوية الإدخال لعمليات مستخدمين آخرين وخدمات النظام، ومنها القواعد وProBalance تلقائياً من `rules.json`. ليست في قائمة «لا يُبنى» (وكانت قدرة موثقة في 1.4.2، `ARCHITECTURE.md` القسم 8)، لكنها تخالف `ProcPolicy` وتسمح بإضعاف خدمة أمنية غير محمية (أولوية خاملة، نواة واحدة) | **أُصلحت في `1defe0b`** (اختبارات `cbabd2e`): `ProcPolicy.OwnerRefusalCached` (العلم الحرج كل مرة، والجلسة ومستخدم الرمز مرة لكل PID ووقت بدء) في `RulesOs.Open` لكل تغيير من القواعد وProBalance، و`ProcessControl.OpenToChange` للأولوية ووضع الكفاءة في الجدول الرئيسي؛ النتيجة `Refused` تظهر «متخطّاة» في نتيجة القاعدة والجدول والنشاط ولوحة ProBalance، وسطر واحد في `errors.log` لكل ميزة وبرنامج. `LeaveDebugMode` لم يُستعمل (القسم 7) |
| M2 | MEDIUM | `src/ModNetFirewall.cs:16–24` (`Protected`، `IsProtected`) | `firewall.block` يقبل حظر شبكة برامج الحماية: `MsSense.exe` و`SenseIR.exe` و`NisSrv.exe` و`MpDefenderCoreService.exe` و`SecurityHealthService.exe` و`smartscreen.exe` وأي مضاد فيروسات/EDR من طرف ثالث و`Sysmon64.exe`. لا يتسق مع فئة «security» في `ServicePolicy` ولا مع `ProcPolicy.NotSuspended`، وطلب UAC الموقَّع يزيد قيمة إساءة الاستعمال | **أُصلحت في `5df9fa6`**: قائمة ثابتة بأسماء برامج حماية Microsoft (مطابقة الاسم كاملاً) ومنتجات Security Center عبر `SecurityProducts`، على المسار كما أُعطي وكما يُحل (`IconUtil.FinalPath`)، في `HelperBlock` نفسه (رمز 13، وفي التشغيل الجاف قبل UAC) وفي `Block` والصفحة (`net.err.security`) |
| M3 | MEDIUM | `src/ModSysStartup.cs:145–151` (حذف) و`:182–205` (استعادة)؛ `src/TaskManager.cs:355` (`UserStartupFolder`) | في الفئة ج: مجلد Startup من `HKCU\…\User Shell Folders` (يكتبه أي برنامج بحساب المستخدم)، و«استعادة» تكتب ملفاً جديداً باسم وبايتات من `startup-deleted.json` (مجلد البيانات) فيه، و`FileNameOk` يقبل `x.dll`. أي إن برنامجاً بالحساب نفسه يجهّز مدخلاً ويوجّه المجلد إلى `System32`، فإن نقر المستخدم «استعادة» في النسخة المرفوعة كُتب الملف بحقوق المسؤول. يحتاج نقرة وتشغيلاً مرفوعاً (من الصنف الموثَّق في `ARCHITECTURE.md` 9.3) | **أُصلحت في `c752b1f`**: الحذف والاستعادة مرفوضان والتطبيق مرفوع (`su.err.elevated`)؛ ملفات المجلد من `.lnk` `.url` `.exe` `.bat` `.cmd` `.vbs` فقط؛ المجلد من `SHGetKnownFolderPath(FOLDERID_Startup)` محلياً وداخل ملف المستخدم وبلا نقطة إعادة توجيه ومساره النهائي هو نفسه، والملف المستعاد يُفحص على مقبضه |
| L1 | LOW | `src/TaskManager.cs:235`، `:252–256` (`StartupApps.List`) | `File.Exists` و`FileVersionInfo` على مسار من قيمة Run أو هدف اختصار: مسار UNC يفتح اتصال SMB/WebDAV (مع NTLM) عند فتح صفحة بدء التشغيل؛ مخرج شبكي خارج قائمة `RULES.md` 6.7. Task Manager يفعل مثله، وإنشاء المدخل يحتاج كتابة في Run أو Startup | **أُصلحت في `869737e`**: `IconUtil.IsLocalFile` يرفض أيضاً محركات الشبكة المعيَّنة (`GetDriveType`)، وكل موضع يلمس مساراً من النظام أو من بيانات المستخدم يمر به (القائمة في القسم 7) |
| L2 | LOW | `src/ModRulesNative.cs:270` (`cmd.exe`)؛ `src/MainForm.cs:336`، `:344` (`explorer.exe`) | اسم مجرد يخالف `RULES.md` 6.4؛ `cmd.exe` بلا مسار يُبحث عنه أولاً في مجلد التطبيق (يكتبه المستخدم). مسار احتياطي فقط | مفتوحة |
| L3 | LOW | `src/Api.cs:73`؛ `src/UpdateChecker.cs:249`؛ `src/MainForm.cs:90`؛ `src/ModProc.cs:333` | في الفئة ج يُفتح المتصفح الافتراضي مرفوعاً («بحث على الإنترنت»، صفحة الإصدار، رابط WebView2)، ويُعاد تشغيل Explorer برمز المسؤول (يعتمد على خفض Explorer لنفسه) | مفتوحة |
| L4 | LOW | `src/Collector.cs:480–484`؛ `src/Store.cs:252–261`؛ `src/ProcessDetails.cs:198–212` | في الفئة ج تُقرأ أسطر أوامر عمليات المستخدمين الآخرين والخدمات وتُحفظ في `history.db` للمستخدم بعد `Redact`؛ و`Redact` لا يغطي `-pSECRET` و`/password:x` و`-u user:pass` و`user:pass@host` | مفتوحة |
| L5 | LOW | `src/HardwareInfo.cs:206–209` (المؤجلة من 6-م) | إزاحتا البائع والمنتج من رد المشغّل تُستعملان بلا فحص مقابل الحجم المُعاد أو 1024، و`PtrToStringAnsi` يقرأ حتى صفر. الثقة هنا في مشغّل نواة | مفتوحة |
| L6 | LOW | `src/AppCheckSys.cs:85` | `TcpListener` على loopback بمنفذ 0 مبني في Release؛ يعمل ثوانيَ مع `--check` فقط (المرفوض مرفوعاً) | مفتوحة |
| L7 | LOW (وظيفية) | `src/ModRules.cs:288–301` (`EnforceLimit`) | حد النسخ يعدّ نسخ المستخدمين الآخرين، فقد يغلق نسخة المستخدم الأحدث وعدد نسخه ضمن الحد. بعد H1 لا تُغلق نسخ الآخرين | مفتوحة |
| L8 | LOW | `.github/workflows/build.yml:104` | `GH_TOKEN` (مع `contents: write`) في بيئة وظيفة release كلها، ومنها خطوات تشغّل `build-setup.ps1`؛ يكفي في خطوة المسودة. الكود من الوسم نفسه | مفتوحة |
| L9 | LOW | `ResourceLens.csproj:30`؛ استيراد `VERSION.dll` المؤجَّل في المضيف | س23 (القسم 4)، ومعها: المضيف يستورد `VERSION.dll` تحميلاً مؤجلاً، وليس من KnownDLLs، فيُبحث عنه أولاً في مجلد التثبيت الذي يكتبه المستخدم (هل يُحمَّل فعلاً «غير مُتحقَّق»). و62 مجلد فك قديم في `%TEMP%\.net\ResourceLens` هنا لا يحذفها شيء ولا المزيل | مفتوحة |

### 3. ما فُحص ووُجد سليماً

- **كل `Process.Start`** (19 في التطبيق والمثبّت، و`Win32_Process.Create` في `setup/Sandbox.cs` بالوسائط نفسها): الأدوات بمسار مطلق من `Environment.SystemDirectory` أو `Windows` (`netsh`، `schtasks`، `cmd` للمزيل، `taskkill`، `explorer` في المثبّت)، عدا L2؛ `runas` في ثلاثة مواضع فقط (`ElevatedClient` بـ `ArgumentList`، `Program.RestartElevated`، `taskkill` في المثبّت لنسخة قديمة بمسارها)، كلها `Environment.ProcessPath` أو System32.
- **المساعد المرفوع:** جدول مغلق من 9 عمليات، عدد معاملات مطابق، فحص نصي (≤ 512، بلا محارف تحكم ولا `"`)، رفع، `IsDesktopUser` يفشل مغلقاً، ساعة 50 ثانية، رموز الخروج؛ التشغيل الجاف قبل UAC، وطلب واحد في كل مرة، وسجل التدقيق. `ServicePolicy`/`ServiceOps`: من قائمة SCM نفسها وعلى المقبض نفسه، والإزاحات صحيحة على 64 بت، ولا حذف خدمة. `tcp.close`: نص صارم، الصف موجود، المالك وجلسته، IPv4 فقط. `netsh`: المُحقِّقات تمنع كسر الاقتباس. `autostart.unregister` يحذف المهمة القديمة بعد التحقق منها فقط.
- **لا مقبس مستمع ولا خادم HTTP ولا pipe ولا خدمة ولا مهمة مجدولة** في Release (`DevServer` كله داخل `#if DEBUG`؛ المستمع الوحيد L6). **MCP:** stdio فقط، مغلق افتراضياً، القاعدة `Mode=ReadOnly` و`query_only` و`immutable` حين التطبيق مغلق، لا شبكة ولا كتابة.
- **المخارج الشبكية:** DNS العكسي (`getnameinfo` فقط، بلا حلّ أمامي، طابور وذاكرة محدودان، بلا loopback/link-local/multicast، المخزن 1025 = NI_MAXHOST)؛ فحص الإصدارات (عنوان مثبَّت، تحويلان كحد أقصى على المضيف نفسه، بلا كوكيز ولا فك ضغط، 256 KB، 10 ثوانٍ، لا تنزيل ولا تشغيل، وصفحة الإصدار بعد التحقق من عنوانها)؛ «بحث على الإنترنت» بنقرة وبـ `Uri.EscapeDataString`؛ WebView2 بلا SmartScreen ولا تحديث مكوّنات. المخرج الوحيد الآخر: L1.
- **WebView2:** المضيف الافتراضي، `IsOwnPage`، إلغاء التنقل وتنقل الإطارات، رفض النوافذ والتنزيلات والأذونات، CSP، فحص مصدر الرسائل؛ وفحص آلي لـ 992 إدخالاً في قوالب الواجهة: ما يأتي من النظام يمر بـ `esc()`.
- **البيانات المخزنة:** `startup-deleted.json` يُتحقق منه عند كل قراءة (المفتاح، المصدر، الاسم، الحجم، `CreateNew`، داخل المجلد، بلا استبدال)؛ `ProcessDetails.Redact` مطبّق على كل سطر أوامر يُعرض أو يُخزَّن (الحدود في L4).
- **المثبّت:** `asInvoker`، مجلد المستخدم، المثبّت المرفوع يشغّل التطبيق عبر `%WINDIR%\explorer.exe`، والمزيل يحذف بـ `cmd` من System32.
- **CI:** كل `uses` مثبّت بـ SHA كامل يطابق وسمه (تحققتُ بـ `gh api` للقراءة: checkout v7.0.1، setup-dotnet v6.1.0، upload-artifact v7.0.2، download-artifact v8.0.2، signpath v3.3)؛ الصلاحيات الافتراضية `contents: read`؛ `persist-credentials: false`؛ اسم الوسم عبر متغير بيئة؛ `pull_request` لا `pull_request_target` فلا أسرار لطلبات الفروع؛ التوقيع في وظيفة الوسم فقط والإصدار مسودة.
- **P/Invoke الجديدة منذ 1.4.2** (15 ملفاً): `ModProcNative` (`RM_UNIQUE_PROCESS` بكلمتين، `THREADENTRY32`، طول SID ≤ 68، المخازن)، `TcpClose`، `ServiceControl`، `ElevatedStart`، `ModNetTables`. **إصلاحات 6-م موجودة:** M1 (`StackProblem`/`disk-filter`)، L1 (`driver-changed`)، L4 (فتح القفل)، L9 (−60…200 °C).

### 4. س23 — التقييم والإصلاح المقترح

- **التجربة** (على مجلد الفك الخاص بهذا البناء فقط، ثم حُذف): أُلحقت 16 بايتاً بـ `WebView2Loader.dll` وحُذف `e_sqlite3.dll`، ثم شُغّل `ResourceLens.exe --mcp` (يخرج فوراً لأن MCP مغلق). النتيجة: المضيف **أعاد الملف المحذوف فقط** وأبقى الملف المعدَّل كما هو (البصمة نفسها بعد التشغيل). أي إن مجلد الفك يُعاد استعماله بلا تحقق من المحتوى.
- **الخطر الفعلي: منخفض.** `%TEMP%` لكل مستخدم، فلا يصل إليه مستخدم آخر، ولا ينطبق على رفع بحساب مسؤول آخر (TEMP الخاص به). المساعد `--elevated-op` لا يحمّل SQLite ولا WebView2. الخطر الباقي: برنامج يعمل بحساب المستخدم يزرع مكتبة فتُحمَّل في النسخة المرفوعة كلها (الفئة ج) بينما يعرض UAC الناشر الموقَّع. هذا الصنف نفسه الموثَّق في `ARCHITECTURE.md` 9.3 (`HKCU\Environment` و`CORECLR_PROFILER` يصلان إلى أي عملية .NET يرفعها المستخدم)، فلا يضيف قدرة جديدة، لكنه يُضعف معنى التوقيع.
- **الإصلاح المقترح (لا يُنفَّذ هنا لأنها ليست عالية):** في `Program.Main` قبل أي استعمال لـ SQLite أو WebView2، `NativeLibrary.SetDllImportResolver` لمجمّعَي `SQLitePCLRaw.provider.e_sqlite3` و`Microsoft.Web.WebView2.Core`: المسار من `AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES")`، يُفتح الملف بـ `FileShare.Read` (بلا كتابة ولا حذف)، تُحسب SHA-256 وتُقارن ببصمة تُولَّد وقت البناء من حزمة NuGet، ثم `NativeLibrary.Load` والمقبض ما زال مفتوحاً، ثم مقارنة معرّف الملف المحمَّل (`FileIdInfo`) بالمقبض؛ عدم التطابق يرفض التحميل برسالة. بديلان: `IncludeNativeLibrariesForSelfExtract=false` مع المكتبتين بجانب الملف التنفيذي وتوقيع `e_sqlite3.dll` (والفحص نفسه ما زال لازماً لأن مجلد التثبيت يكتبه المستخدم)، أو `winsqlite3.dll` من System32 بدل `e_sqlite3` (تبديل حزمة يحتاج قرار المستخدم؛ يبقى `WebView2Loader.dll`).

### 5. الأوامر والنتائج

| # | الأمر | النتيجة |
|---|---|---|
| 1 | `build-setup.ps1` عند `9919450` | 0 أخطاء، 0 تحذيرات (MSB3277 المعروف)؛ التطبيق 51.7 MB، المثبّت 21.3 MB |
| 2 | `--selftest` عند `9919450` | **RESULT OK**؛ process management 95 |
| 3 | `build-setup.ps1` بعد `134a1db` | 0 أخطاء، 0 تحذيرات؛ التطبيق 51.8 MB، المثبّت 21.3 MB |
| 4 | `--selftest` بعد `134a1db` | **RESULT OK**، رمز 0، 11 مجموعة؛ `process management: ok (102 checks passed)`؛ لا عمليات اختبار باقية |
| 5 | `--check` بعد `134a1db` (المحاولة 1) | 380 ثانية؛ 6 FAIL: مهلتا لقطة (`check-settings*.png`) وأربعة أسطر لعرض الثانية الواحدة؛ `errors: []` |
| 6 | `--check` بعد `134a1db` (إعادة واحدة على نسخة جديدة، كما تقضي التعليمات) | 341 ثانية؛ **0 FAIL**، 555 سطر ok، `errors: []` و29 مخططاً |
| 7 | IL لـ `System.Diagnostics.Process.dll` (10.0.13 والمقلّمة في `obj\…\linked`) بقارئ metadata مؤقت خارج المستودع | `ProcessManager::.cctor` ← `LookupPrivilegeValue` + `AdjustTokenPrivileges` مع النص `SeDebugPrivilege` |
| 8 | قراءة واردات PE للمضيف | `KERNEL32` و`ADVAPI32` و`ole32` و`OLEAUT32` و`USER32` و`SHELL32` و`api-ms-win-crt-*`؛ مؤجَّل: `VERSION.dll` و`api-ms-win-core-winrt-l1-1-0` |

### 6. «غير مُتحقَّق»

| البند | لماذا |
|---|---|
| سلوك H1 بعد الإصلاح في نسخة مرفوعة، ومع حساب مستخدم آخر أو مسؤول آخر | لا موافقة UAC ولا حساب ثانٍ؛ المتحقَّق: عمليات المستخدم نفسه، ورفض الجلسة 0، وأن الامتياز يُفعَّل (من IL لا من تشغيل) |
| أي عملية على هذا الجهاز تحمل العلم الحرج | 160 عملية لا تُفتح للاستعلام بلا رفع |
| تحميل `VERSION.dll` فعلاً وقت التشغيل (L9) | لم يُراقَب التحميل |
| حركة WebView2 الخلفية (تشخيص Edge) | لم تُقَس |
| GitHub Actions وSignPath وARM64 | لم تعمل هنا |

### 7. 2026-12-20 — إصلاح M1 وM2 وM3 وL1

> وكيل (Opus 5.5) على الفرع `worktree-agent-a4c3b507b0e4a2ff9`، تقدّم من `afa857e` إلى `906672d` بـ `git merge --ff-only`. لم يُدفع شيء، ولم يُلمس `main` ولا الوسوم ولا الإصدار (1.6.0). لا مكتبات جديدة، ولا شيء من Argus. لم يُطلب UAC ولم يعمل شيء مرفوعاً. كل تشغيل على نسخة جديدة من `%TEMP%\rl-baseline-data` (بلا `rules.json`/`network.json`/`counters.json`) في `%TEMP%\rl9fix-*` مع `RESOURCELENS_DATADIR`، ومخرجات `--check` في مجلد مؤقت خارج المستودع؛ حُذفت كلها، ولم تبقَ مجلدات `rl-sec9-*` التي ينشئها الاختبار. لم تُمَسّ عناصر بدء التشغيل الحقيقية ولا قواعد الجدار الناري ولا `%LOCALAPPDATA%\ResourceLens`.

**الإيداعات:** `1defe0b` (M1)، `869737e` (L1)، `5df9fa6` (M2)، `c752b1f` (M3)، `cbabd2e` (الاختبارات).

**مواضع حارس المسار المحلي (L1)** — كل ما يفتح ملفاً من مسار يأتي من النظام أو من بيانات المستخدم:
- `IconUtil.IsLocalFile` نفسه (يرفض الآن محرك الشبكة المعيَّن وحرفاً غير موجود، عبر `GetDriveType` بلا إدخال وإخراج)؛ فيغطي كل من يناديه: `IconUtil.Png` (أيقونات العمليات)، و`MainForm` («فتح موقع الملف» و`pickFile`)، و`ModProc.Lockers`.
- `StartupApps.List`: مجلد Startup لا يُقرأ إن لم يكن محلياً، وتفاصيل الملف (`File.Exists`/`FileVersionInfo`) لمسار محلي فقط. وأداة MCP لبدء التشغيل تمر بها.
- `StartupApps.SetMachine` (مجلد Startup المشترك).
- `ServicesInfo.Describe` ← `LocalIndirect`: نص `@ملف,-رقم` لا يُحمَّل من مشاركة، واسم ملف مجرد يُثبَّت على System32.
- `Collector.ResolveName` (الإصدار والوصف لبرنامج يعمل من مشاركة).
- `ModNet.ExePath` (مسار من السجل) و`ModNetFirewall.HelperBlock`/`Block` (رمز 11).
- `StartupFolder` و`IconUtil.FinalPath` لا يفتحان مساراً غير محلي.
- **المتبقي:** رابط رمزي محلي يشير إلى مسار UNC لا يُكشف قبل فتحه (يحتاج إنشاؤه رفعاً أو وضع المطوّر).

**`Process.LeaveDebugMode()` لم يُستعمل:** كل مسار تغيير صار يفحص المالك على مقبضه، فإسقاط الامتياز لا يضيف حماية للتغيير، وسيُفقد النسخة المرفوعة قراءة أسطر أوامر ومسارات عمليات الحسابات الأخرى (L4 يقرر ذلك لاحقاً). ولا يمكن التحقق هنا مرفوعاً من أثره على ETW لكل عملية وحساسات Lenovo (المتوقع أنهما يحتاجان حقوق المسؤول لا `SeDebugPrivilege`: «غير مُتحقَّق»).

| # | الأمر | النتيجة |
|---|---|---|
| 1 | `build-setup.ps1` بعد الإصلاحات | رمز 0؛ 0 أخطاء، 0 تحذيرات؛ التطبيق 51.9 MB، المثبّت 21.3 MB (v1.6.0) |
| 2 | `--selftest` (المحاولة 1) | RESULT FAIL: استثناء في تنظيف مجلد اختبار M3 (`Directory.Delete` التكراري يتعثر بالوصلة). خطأ في الاختبار لا في الكود؛ أُصلح بحذف الوصلات أولاً كروابط. المجلد المتبقي حُذف |
| 3 | `--selftest` على نسخة جديدة بعد الإصلاح وإعادة البناء | **RESULT OK**، رمز 0، 15 مجموعة؛ الجديدة: M1 ‏26، M2 ‏28، M3 ‏34، L1 ‏23 (111 فحصاً)؛ `process management` ‏102 كما كانت؛ لا مجلدات اختبار باقية |
| 4 | `--check` على نسخة جديدة | 352 ثانية، رمز 0؛ **0 FAIL**، 556 سطر ok، `errors: []` و29 مخططاً (من المحاولة الأولى) |

| «غير مُتحقَّق» | لماذا |
|---|---|
| السلوك المرفوع: رفض M1 بامتياز التنقيح، رمز 13 من مساعد مرفوع حقيقي لـ M2، ورفض M3 مرفوعاً | يحتاج موافقة UAC؛ فحوصها في `--selftest-admin` (`CheckSecurity9Elevated`) تنتظر المستخدم. غير المرفوع: التشغيل الجاف للمساعد أعاد 13 و14، والرفض على عملية في الجلسة 0 بلا تغيير |
| عملية مستخدم آخر حقيقية | لا حساب ثانٍ؛ المتحقَّق جدول القرار ورفض الجلسة 0 |
| محرك شبكة معيَّن حقيقي | لا محرك معيَّن على هذا الجهاز؛ المتحقَّق قرار `GetDriveType` وحرف غير موجود |
| منتج حماية من طرف ثالث مسجَّل في Security Center | المتحقَّق قائمة اصطناعية تمر بالدالة نفسها |
| أثر `LeaveDebugMode` لو استُعمل | لم يُستعمل (أعلاه) |
| GitHub Actions | لم تعمل هنا |

## 2026-12-17 — تمديد المرحلة 8: التوقيع على مرحلتين (البرنامج والمثبّت)

> وكيل (Sonnet 5.5) على فرع `worktree-agent-a9d4e19bdf391a6aa` من `26209ce`. لم يُدفع شيء ولم يُلمس `main` ولا الوسوم ولا الإصدار (يبقى 1.6.0). لم يتغير أي كود تطبيق. لم يُستعمل `%LOCALAPPDATA%\ResourceLens`، ولم تُنسخ `rules.json` و`network.json` و`counters.json`، وحُذفت المجلدات المؤقتة. **قرار المستخدم:** تُوقَّع `ResourceLens.exe` و`ResourceLens-Setup.exe` معاً.

### ما بُني (**غير مُتحقَّق** كل ما يخص GitHub وSignPath)
- `build-setup.ps1`: وسيطان اختياريان. `-AppExe <مسار>` يتخطى `dotnet publish` ويبني الحمولة من الملف المعطى بعد التحقق أنه موجود وصورة PE بآلة x64 (ويرفض نصاً أو مجلداً أو ترويسة PE فاسدة أو آلة ARM64). `-PublishOnly` ينشر ويتوقف (تستعمله المرحلة 1 بدل تكرار أمر النشر في YAML). بلا وسائط: السلوك كما كان، والمثبّت الناتج **متطابق بايتاً ببايت** مع ناتج `-AppExe publish\ResourceLens.exe` (SHA-256 نفسه). `build-setup-arm64.ps1` **لم يُعدَّل** (خارج مسار الإصدار الموقَّع، وفيه فحص آلة ARM64 خاص به).
- `.github/workflows/build.yml` (وظيفة release): بشرط `SIGNING_CONFIGURED` (السر + 5 متغيرات بينها المتغير الجديد `SIGNPATH_APP_ARTIFACT_CONFIGURATION_SLUG`): النشر ← رفع `publish/ResourceLens.exe` (`app-for-signing`) ← طلب توقيع 1 ← فحص التوقيع ← بناء المثبّت بـ `-AppExe` ← رفع `dist/ResourceLens-Setup.exe` (`setup-for-signing`) ← طلب توقيع 2 ← فحص التوقيع ← `prepare-release.ps1` ← مسودة. بدون الإعدادات: المسار القديم بلا تغيير (تنزيل `setup-unsigned`). الإجراءات بالـ SHA نفسه كما كانت (فُحص آلياً: 11 استعمالاً، 0 غير مثبّت). مخرجات ومدخلات إجراء SignPath قُرئت من `action.yml` عند الـ SHA المثبَّت. أُضيف `actions: read` لوظيفة release لأن SignPath تقرر أن الإجراء يحتاج `actions: read` و`contents: read` لقراءة الـ artifact (لم تكن موجودة قبلاً). `overwrite: true` على الرفعين لتعمل إعادة تشغيل الوظيفة بعد موافقة فائتة. مهلة الوظيفة 330 دقيقة (طلبان بانتظار حتى ساعتين لكل منهما). متغير اختياري `SIGNPATH_EXPECTED_SIGNER` والافتراضي `SignPath Foundation`، يمر عبر متغير بيئة لا نص السكربت.
- `.github/scripts/check-signature.ps1` (جديد): يفشل ما لم يكن التوقيع `Valid` وموضوع شهادة الموقِّع يحوي النص المتوقع.
- `.github/scripts/prepare-release.ps1`: عند التوقيع (`-Signed` و`-SignedApp` معاً، ويرفض أحدهما بلا الآخر): يفحص المثبّت والبرنامج الموقَّعين، **ويستخرج الحمولة من داخل المثبّت** (gzip مضمَّن في موارد المثبّت المُدارة؛ تُوجد بالبحث عن ترويسة gzip وطول من 4 بايت قبلها ثم فك الضغط والتحقق من `MZ`) ويشترط أن يطابق SHA-256 البرنامج الموقَّع وأن يحمل التوقيع نفسه؛ وتسجّل ملاحظات الإصدار SHA-256 للبرنامج وسطر الحالة لكل ملف. يعمل في Windows PowerShell 5.1 وفي pwsh.
- وثائق: `CODE_SIGNING_POLICY.md` (الملفان، طلبان بموافقتين، قائمة المستخدم، مثالا Artifact Configuration مقروءان من بنية SignPath الموثقة)، `ARCHITECTURE.md` 17 و18، `TASKS.md` ت8.2، `docs/DEVELOPMENT.md`، `CHANGELOG.md` و`CHANGELOG.ar.md` (سطر 1.7.0).

### س23 — معالَجة جزئياً، وتبقى مفتوحة
- **ما تغيّر:** `ResourceLens.exe` المكتوب على القرص عند التثبيت صار موقَّعاً (الحمولة هي الملف الموقَّع نفسه)؛ فاستبدال الملف التنفيذي المثبَّت يُفقده التوقيع، ويظهر طلب UAC بـ«ناشر غير معروف».
- **ما لم يتغير:** `e_sqlite3.dll` و`WebView2Loader.dll` المفكوكتان إلى `%TEMP%\.net` عند كل تشغيل **غير مشمولتين بالتوقيع** (ملفات طرف ثالث؛ المشروع لا يوقّع إلا ما يبنيه)، فمكتبة مزروعة هناك لا تظهر بعد. س23 تبقى مفتوحة لهذا الجزء (مثلاً: التحقق من توقيعهما/بصمتهما قبل تحميلهما، أو نقل مجلد الفك إلى مسار لا يكتبه غير المستخدم).

### على المستخدم
1. في SignPath: **إعدادا Artifact Configuration** (واحد للبرنامج `ResourceLens.exe` وواحد للمثبّت `ResourceLens-Setup.exe`، كل منهما zip بملف PE واحد؛ مثالاهما في `CODE_SIGNING_POLICY.md`)، مع المشروع وسياسة التوقيع (موافقة يدوية) وربط GitHub.com والمستودع.
2. في GitHub: السر `SIGNPATH_API_TOKEN`؛ المتغيرات `SIGNPATH_ORGANIZATION_ID` و`SIGNPATH_PROJECT_SLUG` و`SIGNPATH_SIGNING_POLICY_SLUG` و`SIGNPATH_ARTIFACT_CONFIGURATION_SLUG` (المثبّت) و**الجديد** `SIGNPATH_APP_ARTIFACT_CONFIGURATION_SLUG` (البرنامج)؛ واختيارياً `SIGNPATH_EXPECTED_SIGNER`. **تغيير عن قبل:** `SIGNPATH_ARTIFACT_CONFIGURATION_SLUG` صار شرطاً للتوقيع (كان اختيارياً) لأن الإعداد الافتراضي لا يصلح لملفين.
3. عند كل إصدار: **موافقتان** متتاليتان في SignPath (البرنامج ثم المثبّت، كل منهما خلال ساعتين)، ثم قراءة المسودة ونشرها يدوياً.

### الاختبارات (المحلية فقط)
| # | الأمر | النتيجة |
|---|---|---|
| 1 | `build-setup.ps1` بلا وسائط | 0 أخطاء، 0 تحذيرات؛ التطبيق 51.7 MB، المثبّت 21.3 MB (22,286,848 بايت)، SHA-256 ‏`915AEDDF…9B0D` |
| 2 | `build-setup.ps1 -AppExe publish\ResourceLens.exe` (غير موقَّع هنا) | 0 أخطاء؛ المثبّت **نفسه بايتاً ببايت** (`915AEDDF…9B0D`) |
| 3 | فك `dist\payload\ResourceLens.exe.gz` | ملف مطابق بايتاً للمدخل (SHA-256 ‏`D98398E6…9042` للاثنين) |
| 4 | `-AppExe` بملف مختلف (البرنامج + 16 بايتاً في النهاية) | مثبّت مختلف (`3D67AFDA…0532`)، أي أن الحمولة تتبع المدخل؛ ورفض: ملف غير موجود، نص، مجلد، ترويسة PE فاسدة، آلة ARM64 (`0xAA64`)، و`-AppExe` مع `-PublishOnly` (6 حالات، رمز خروج 1) |
| 5 | `-PublishOnly` | ينشر ويتوقف (0 أخطاء) |
| 6 | `prepare-release.ps1` بنسخة مؤقتة من السكربتات **ومدقق توقيع بديل** (لا شهادة SignPath هنا) | المسار الموقَّع: يستخرج الحمولة من مثبّت حقيقي ويطابق البرنامج ويكتب الملاحظات والـ `.sha256`؛ برنامج لا يطابق الحمولة ← يفشل برسالة واضحة؛ `-Signed` بلا `-SignedApp` ← يفشل؛ وسم مخالف ← يفشل؛ المسار غير الموقَّع كما كان (مثبّت متطابق بايتاً) |
| 7 | `check-signature.ps1` الحقيقي | ملف موقَّع من مايكروسوفت (`dotnet.exe`): ينجح بالنص `Microsoft`، ويفشل بـ`SignPath Foundation` (موقِّع غير متوقع)، ويفشل على `ResourceLens.exe` غير الموقَّع (`NotSigned`) |
| 8 | محلل PowerShell (`Parser.ParseFile`) على 5 سكربتات وكل نصوص `run:` (9) | 0 أخطاء |
| 9 | js-yaml (من حزمة vercel العامة، لم يُثبَّت شيء) على `build.yml` | يُقرأ؛ وظيفتان (7 و13 خطوة)؛ كل `uses` (11) مثبّت بـ SHA من 40 خانة؛ كل `steps.<id>` المشار إليه موجود |
| 10 | `--selftest` بنسخة جديدة من `rl-baseline-data` | **RESULT OK**، رمز الخروج 0، 11 مجموعة |

### غير مُتحقَّق
كل ما يخص GitHub وSignPath: تشغيل الـ workflow أصلاً؛ شكل الـ zip الذي يرفعه `upload-artifact` لملف واحد (جذر الأرشيف `ResourceLens.exe` مباشرة، وهو الافتراض الذي يقوم عليه `<pe-file path>`)؛ بنية ما يُنتج من `output-artifact-directory` (يُفترض ملف الـ PE في جذر المجلد)؛ قبول Artifact Configuration والسياسة وربط المستودع؛ موضوع الشهادة الفعلي (افتراض أنه يحوي «SignPath Foundation»)؛ كفاية `actions: read`؛ تعبير `SIGNING_CONFIGURED` بستة شروط؛ سلوك `overwrite: true` عند إعادة التشغيل؛ استخراج الحمولة في pwsh 7 على المشغّل (اختُبر في Windows PowerShell 5.1 فقط، والمنطق لا يعتمد على تحميل تجميعات)؛ وفحص `check-signature.ps1` على توقيع SignPath حقيقي (جُرِّب على توقيع مايكروسوفت فقط).

---

## 2026-12-17 — دمج المرحلة 8 والتحقق منها (المنسّق)

- دُمجت (`07eabba`) بلا تعارض، وحُذفت نسخة الوكيل فور الدمج.
- البناء: 0 أخطاء و0 تحذيرات؛ التطبيق 51.7 MB، والمثبت 21.3 MB.
- `--check` على نسخة جديدة من `rl-baseline-data`: 555 ok، و`errors: []`، ولا سطر FAIL. (العدّ غير الحساس لحالة الأحرف أعطى «FAIL=1» لأن وصف فحص ناجح يحوي كلمة «failed»: `status failed: ok`؛ العدّ الحساس للأحرف: 0.) فحوص التحديث: مغلق افتراضياً، و«Check now» والمفتاح مغلق لا يسأل شيئاً، و0 طلبات والمفتاح مغلق.
- `--selftest`: `update: ok (131 checks passed)` بلا طلب حقيقي، و mcp 79، والمرحلة 5 86، والأقراص 223، و RESULT OK.
- قرار معلّق على المستخدم: توقيع `ResourceLens.exe` نفسه (س23) إضافة إلى المثبت.

---

## 2026-12-17 — المرحلة 8: التوزيع (Actions، التوقيع، ARM64، إشعار الإصدارات)

> وكيل المرحلة 8 (Sonnet 5.5) على الفرع `worktree-agent-adc84a8c241d418c0` من `b38600b`. لم يُدفع شيء، ولم يُلمس `main` ولا الوسوم ولا رقم الإصدار (يبقى 1.6.0). لم يُقرأ شيء من Argus. لم يُستعمل `%LOCALAPPDATA%\ResourceLens`، ولم تُنسخ `rules.json` و`network.json` و`counters.json`، وحُذفت المجلدات المؤقتة.

### ما بُني
| البند | الكود/الوثيقة | الحالة |
|---|---|---|
| ت8.3 ARM64 | `build-setup-arm64.ps1`؛ `Sensors.Adl.Supported` عند `Sensors.cs` (إنشاء ADL) | بُني ونُشر على x64؛ **غير مُختبر** على ARM64 |
| ت8.1 Actions | `.github/workflows/build.yml`، `.github/scripts/run-selftest.ps1`، `prepare-release.ps1`، `.github/selftest-runner-allow.txt` | **غير مُتحقَّق** (لم يعمل) |
| ت8.2 التوقيع | `CODE_SIGNING_POLICY.md`، خطوة SignPath في وظيفة الإصدار | **غير مُتحقَّق** كله |
| ت8.4 الإشعار | `UpdateChecker.cs`، `TrayUpdate.cs`، `AppSettingsUpdate.cs`، `ui/update.js`، `Api.cs` (3 دوال)، `SelfTestUpdate.cs`، `AppCheckUpdate.cs` | مبني ومُختبر؛ المسار الحي بطلب واحد |
| وثائق | `RULES.md` 6.7 و1، `ARCHITECTURE.md` 17 و18، `README.md`/`README.en.md`، `docs/DEVELOPMENT.md`، `CHANGELOG.md`/`CHANGELOG.ar.md` (`## 1.7.0`)، `TASKS.md` | — |

### ت8.3 — المكتبات الأصلية لـ ARM64 (من ناتج `dotnet publish -r win-arm64`، وآلة PE من الترويسة)
| الحزمة | مكتبة أصلية | win-arm64 | الدليل |
|---|---|---|---|
| `Microsoft.Web.WebView2` 1.0.3485.44 | `WebView2Loader.dll` | **نعم** (146,496 بايت) | `runtimes/win-arm64/native`؛ آلة PE ‏`0xAA64` |
| `SQLitePCLRaw.bundle_e_sqlite3` 3.0.5 (عبر `lib.e_sqlite3`) | `e_sqlite3.dll` | **نعم** (1,816,064 بايت) | في `bin/Release/net10.0-windows/win-arm64/`؛ آلة `0xAA64` |
| `Microsoft.Data.Sqlite` 10.0.13 | لا (مُدارة؛ تستعمل e_sqlite3) | — | لا `runtimes` أصلية |
| `System.Management` 10.0.0 | لا (مُدارة؛ `runtimes/win` مُدارة) | — | فقط `lib/net10.0` |

- `build-setup-arm64.ps1`: 0 أخطاء؛ `publish-arm64\ResourceLens.exe` ‏56.8 MB (صورة ARM64 بآلة `0xAA64`، ‏R2R، مقلَّص)؛ `dist\ResourceLens-Setup-arm64.exe` ‏20.2 MB (21,225,472 بايت). **المثبّت**: مشروع `setup/` نفسه (AnyCPU على .NET 4.8) بحمولة ARM64 عبر `-p:PayloadPath` الموجود أصلاً، فلا تغيير في `setup/`؛ يبقى يشترط Windows 11 على ARM. نتج مثبّت ARM64 بلا تعديل كبير.
- AMD ADL: `Adl.Supported` = المعمارية ليست ARM64/ARM، والاختبار في `--selftest` (المجموعة `update`، سطرا ADL). إزاحات الهياكل الثابتة (`ProcessScanner` وغيره) مكتوبة لـ x64؛ نموذج LLP64 نفسه في ARM64 فنفترضها صحيحة، **غير مُتحقَّق** إلا على جهاز ARM.
- «غير مُختبر / untested» في `README.md` و`README.en.md` و`CHANGELOG` و`docs/DEVELOPMENT.md`.

### ت8.1 — سير العمل (ملخص)
- المحفّزات: دفع (كل فرع + وسوم `v*`)، طلب سحب، يدوي. `permissions: contents: read` عاماً؛ `contents: write` في وظيفة **release** وحدها (وسم `v*` فقط).
- **build** (`windows-latest`): `checkout` ← `setup-dotnet` 10.0.x ← `build-setup.ps1` ← SHA-256 ← `--selftest` (مجلد بيانات فارغ، تسامح فقط مع ما في ملف السماح، وملخص بما تُخطّي) ← رفع `selftest-report` و`setup-unsigned`.
- **release**: يتحقق الوسم = `<Version>` ← SignPath إن وُجدت الأسرار ← `prepare-release.ps1` (فحص صحة التوقيع إن جرى، SHA-256، ملاحظات) ← `gh release create --draft --verify-tag`. لا نشر تلقائي.
- الإجراءات المثبَّتة (SHA الإيداع الكامل من `git ls-remote`، كلها وسوم خفيفة فالـ SHA هو الإيداع): `actions/checkout` ‏`3d3c42e5aac5ba805825da76410c181273ba90b1` (v7.0.1)؛ `actions/setup-dotnet` ‏`0f4a354dd5547a28c70b7853dbd95d5b67886e73` (v6.1.0)؛ `actions/upload-artifact` ‏`cf430e030ddbb5b0abf93d22962f4752f3646cd9` (v7.0.2)؛ `actions/download-artifact` ‏`9000827ccba6bdab643e8b6fd33ac0654aef8333` (v8.0.2)؛ **الوحيد غير الرسمي** `signpath/github-action-submit-signing-request` ‏`f6fab66967157cd0cb21458b70a4dcf0d0c273eb` (v3.3): إجراء SignPath نفسها، لا بديل عنه دون استدعاء REST يدوي، ولا يعمل إلا بوجود أسرارها. أسماء مدخلاته قُرئت من `action.yml` عند ذلك الـ SHA.
- التحقق المحلي: محلل js-yaml (مثبَّت أصلاً ضمن حزم npm العامة للجهاز، لم يُثبَّت شيء) يقرأ الملف؛ فحص آلي أن كل `uses` مثبّت بـ SHA من 40 خانة؛ `Parser.ParseFile` لـ PowerShell على الملفات الثلاثة وعلى كل نص `run:` = 0 أخطاء؛ `prepare-release.ps1` شُغّل على المثبّت المبني (يرفض وسماً مخالفاً للإصدار، وينتج `.sha256` بصيغة `sha256sum`)؛ `run-selftest.ps1` شُغّل بمتغيرات تحاكي المشغّل (RESULT OK، مجموعات 11، المتخطّى: فحص تسرب MCP لغياب `history.db`). **غير مُتحقَّق**: كل ما يتعلق بـ GitHub نفسه (صلاحيات، `windows-latest` و.NET 10، `gh`، السلوك الدقيق لـ artifacts المتعددة الملفات، وما يفشل في `--selftest` على مشغّل بلا عتاد: ملف السماح فارغ عمداً).

### ت8.2 — ما على المستخدم (لا شيء منه نُفِّذ)
1. التقديم إلى SignPath Foundation (برنامج المصدر المفتوح) بمستودع `AL-Bassam/ResourceLens` وملف `CODE_SIGNING_POLICY.md`، وتأكيد أسماء الأدوار فيه (المؤلفون/المراجعون/المعتمِدون: «AL-Bassam» مكان محجوز).
2. تفعيل المصادقة الثنائية على GitHub وعلى SignPath لكل صاحب دور.
3. في SignPath: إنشاء المشروع بـ slug، و**Artifact Configuration** لملف zip يحوي `ResourceLens-Setup.exe` (مثلاً `<zip-file><pe-file path="ResourceLens-Setup.exe"><authenticode-sign/></pe-file></zip-file>`)، وسياسة توقيع للإصدارات تشترط **موافقة يدوية**، وربط المصدر (Trusted Build System: GitHub) بالمستودع.
4. في المستودع (Settings ← Secrets and variables ← Actions): السر `SIGNPATH_API_TOKEN`؛ والمتغيرات `SIGNPATH_ORGANIZATION_ID` و`SIGNPATH_PROJECT_SLUG` و`SIGNPATH_SIGNING_POLICY_SLUG` (و`SIGNPATH_ARTIFACT_CONFIGURATION_SLUG` إن لزم).
5. عند كل إصدار: دفع الوسم، ثم **الموافقة على طلب التوقيع** في SignPath خلال ساعتين (وإلا تعاد الوظيفة)، ثم قراءة المسودة ونشرها يدوياً.
6. قرار معلّق: توقيع `ResourceLens.exe` نفسه (لا المثبّت فقط) يحتاج مرحلتين وتقسيم `build-setup.ps1`؛ بدونه تبقى س23 قائمة.

### ت8.4 — تصميم الإشعار (التفاصيل في `ARCHITECTURE.md` 17)
- `UpdateCheck` مغلق افتراضياً؛ طلب GET واحد إلى `https://api.github.com/repos/AL-Bassam/ResourceLens/releases/latest` عند البدء (بعد 45 ثانية) ثم مرة كل 7 أيام؛ يُسجَّل وقت المحاولة قبل الطلب؛ «افحص الآن» بفاصل 30 ثانية ويعمل والمفتاح محفوظ مفعّلاً.
- الأمان: مضيف واحد، تحويلات حتى 2 لنفس المضيف فقط، مهلة 10 ث، سقف 256 KB، بلا كوكيز/اعتماد/جسم، `User-Agent: ResourceLens/<الإصدار>`، كل فشل صامت؛ `html_url` يُفتح فقط إن بدأ بـ `https://github.com/AL-Bassam/ResourceLens/releases/` وإلا يُبنى من الوسم؛ الصفحة لا ترسل عنواناً؛ لا تنزيل ولا تشغيل. `Process.Start` الجديد الوحيد: `UpdateChecker.OpenReleasePage` (للمراجعة في 9-أمني).
- حماية الاختبار: في مجلد بيانات اختبار لا يصل الطلب للشبكة إلا بـ `RESOURCELENS_UPDATE_LIVE=1`.
- **طلبات حية: 1 فقط** (تشغيل `--check` بمجلد بيانات فارغ مؤقت و`RESOURCELENS_UPDATE_LIVE=1`، فاستدعى «افحص الآن» مرة؛ عدّاد البرنامج `1 sent`): الجواب `{"status":"same","version":"1.6.0","current":"1.6.0"}`، أي أن المسار الحي (TLS، الترويسات، السقف، القراءة) يعمل مع الإصدار المنشور الحالي. **لم تُختبر حياً**: حالة `newer` على الشبكة (تغطيها العيّنات الثابتة)، والبالون وفتح المتصفح (لم يُشغَّلا آلياً حتى لا يُفتح المتصفح للمستخدم): «غير مُتحقَّق».

### ت8.5 — معايير الإنجاز (الكود عند الالتزام `475ef92`؛ لا تغيير فيه بعده، والتغيير اللاحق وثائق فقط)
| # | الأمر | النتيجة |
|---|---|---|
| 1 | `powershell -ExecutionPolicy Bypass -File build-setup.ps1` | 0 أخطاء، 0 تحذيرات (عدا MSB3277 المعروف)؛ `publish\ResourceLens.exe` ‏51.7 MB؛ `dist\ResourceLens-Setup.exe` ‏21.3 MB؛ SHA-256 ‏`bb21d05b222f423bd3055fe147f08ce41367bb1a56b0683149237e7866b0a1b2` |
| 2 | `ResourceLens.exe --check=…` على نسخة جديدة من `rl-baseline-data` (بلا rules/network/counters) | **0 FAIL**، 555 سطر ok، سطر `ui:` فيه `"errors":[]` و29 مخططاً؛ ترحيل v4→v5 مع نسخة احتياطية؛ سطور `update` كلها ok (الجسر والواجهة؛ 0 طلب والمفتاح مغلق). لم يلزم تكرار. |
| 3 | `--selftest` على نسخة جديدة من `rl-baseline-data` | **RESULT OK**، رمز الخروج 0؛ `update: ok (131 checks passed)`؛ بقية المجموعات: inputs 55، pause 18، elevated helper 150، schema backup 45، process management 95، history 77، background 93، mcp 79، phase 5 helper operations 86، phase 6 disk health 223 |
| 4 | `--bench` | **لم يُنفَّذ**: لا تغيير على مسار العينة؛ المؤقت الجديد يعمل كل 10 دقائق ويقرأ إعداداً. «غير مُتحقَّق» بقياس |
| 5 | ترقية من 1.4.2 | مغطاة بـ `--check` على `rl-baseline-data` (المخطط 4 ← 5). مفاتيح الإعدادات الجديدة الثلاثة (`updateCheck=false`, `updateLastCheck=0`, `updateNotifiedTag=""`) تُقرأ افتراضية من ملف قديم (اختبار في `--selftest` و`--check`) |
| 6 | التوثيق | هذا القسم و`TASKS.md` |

- الوثائق الجديدة والمعدَّلة: انظر الجدول أعلاه. حُذفت كل المجلدات المؤقتة (`rl-st-*`، `rl-w8-*`، `rl-live-*`، `rl-ci-*`، `rl-w8s-*`) وتقارير `%TEMP%` الخاصة.

### غير مُتحقَّق (ملخص)
GitHub Actions كله؛ SignPath كله؛ ARM64 (لم يُشغَّل)؛ حالة `newer` حياً، والبالون، وفتح المتصفح؛ `--bench`؛ ما يفشل في `--selftest` على مشغّل GitHub.

---

## 2026-12-17 — اختبار الترقية ورفع الإصدار إلى 1.6.0

- **الترقية من 1.5.0:** بُني 1.5.0 من الوسم `v1.5.0` (`git archive` خارج OneDrive ثم `dotnet publish`؛ النسخة 1.5.0، 50.1 MB). شُغّل `--check` لـ 1.5.0 على نسخة جديدة من `rl-baseline-data` (ترحيل v4→v5 مع نسخة احتياطية، 355 ok، 0 FAIL)، ثم `--check` لـ 1.6.0 على المجلد نفسه: `schema: v5 -> v5, backup none`، و526 ok، و0 FAIL، و`errors: []`. التقويم يرى الخمسة عشر يوماً نفسها. `--selftest` على المجلد نفسه: RESULT OK.
- **الإعدادات:** مفاتيح 1.5.0 السبعة والأربعون كلها باقية بلا تغيير في أي قيمة؛ أُضيف مفتاحان: `mcpEnabled` = false و`reverseDns` = true.
- **الترقية من 1.4.2:** مغطاة بكل `--check` على `rl-baseline-data` (بيانات 1.4.2، المخطط 4): ترحيل v4→v5 مع نسخة احتياطية.
- **المخطط:** لا تغيير بين 1.5.0 و1.6.0 (`src/Store.cs` أضاف واجهة قراءة فقط).
- **رفع الإصدار:** `ResourceLens.csproj` → 1.6.0؛ عنوان `## 1.6.0` في `CHANGELOG.md` و`CHANGELOG.ar.md` مع سطر ملخص وسطر عن المرشّحات (6-م M1)؛ صحة الأقراص وخادم MCP في قسمي الميزات والخصوصية في `README.md` و`README.en.md`.
- حُذفت مجلدات الاختبار ونسخة 1.5.0 المبنية بعد الاختبار.
- **البناء النهائي** `1.6.0+94f5a1f`: 0 أخطاء و0 تحذيرات؛ التطبيق 51.5 MB؛ المثبت 22,190,592 بايت، SHA-256 `462D0E2D3EE6DDB6EA948EAAF027D3336E294EAD4123437316CAEF41E231A7AC`. `--check` على نسخة جديدة: 526 ok، 0 FAIL، `errors: []`. `--selftest`: RESULT OK. **نُشر بموافقة المستخدم:** `main` ← `afa857e` (تقديم مباشر من `d87d87f`)، الوسم `v1.6.0`، إصدار GitHub «ResourceLens 1.6.0» Latest؛ بصمة الملف على GitHub `sha256:462d0e2d…a7ac` تطابق المحلية (22,190,592 بايت).

---

## 2026-12-17 — `--selftest-admin` للمرحلة 5 (مرفوعاً فعلاً)

- شغّله المنسّق من البناء المدموج (`1fd6cf5`) بـ `Start-Process -Verb RunAs`؛ وافق المستخدم على طلب UAC بنفسه. الأمر: `ResourceLens.exe --selftest-admin --test-service=wmiApSrv`.
- النتيجة: رمز الخروج 0، و`elevated helper (elevated): ok (20 checks passed)`، و`phase 5 helper operations (elevated): ok (33 checks passed)`، و RESULT OK.
- ما نُفِّذ فعلاً: `service.starttype` لـ wmiApSrv بالأنواع الأربعة ثم إعادته إلى «يدوي» (رفض RpcSs → 13)؛ `firewall.block`/`unblock` لـ finger.exe (رفض svchost.exe → 13)؛ `startup.set` لعنصر HKLM ولاختصار كل المستخدمين (عنصر غير موجود → 14)؛ `tcp.close` لاتصال loopback فتحه الاختبار (0) ورفض اتصال لعملية أخرى (13).
- التحقق بعده: wmiApSrv «Manual» و«Running» كما كان؛ لا قيم `ResourceLensTest*` في HKLM Run ولا StartupApproved، ولا ملفات في مجلد Startup لكل المستخدمين، ولا قواعد جدار حماية لـ finger.exe.
- «غير مُتحقَّق» باقٍ: الرمز 16 لـ `tcp.close` بحساب مدير آخر (لا حساب ثانٍ)، ومسارات الواجهة عبر نافذة UAC حقيقية وإلغاؤها.

---

## الحالة الآن

| البند | القيمة |
|---|---|
| التاريخ | 2026-12-20 |
| الإصدار في المستودع | **1.7.0** منشور (`main` = `cdb588d`، الوسم `v1.7.0`، إصدار GitHub Latest، SHA-256 `68B72563…E1DD`) |
| المرحلة | 0–7 منتهية مع 6-م؛ `--selftest-admin` للمرحلة 5 نجح مرفوعاً؛ المرحلة 8 وتجهيز التوقيع و9-أمني مدموجة (مساران Actions والتوقيع «غير مُتحقَّق»)؛ 9-اتساق منجزة على فرع الوكيل |
| كود التطبيق | معدَّل في المراحل 1–7؛ **المخطط 5** (لا تغيير منذ 1.5.0) |
| التالي | الخطة اكتملت (1.5.0 و1.6.0 و1.7.0 منشورة). مفتوح: دفع إصلاح سير العمل (`1efd869`) إلى `main`، ثم التقديم إلى SignPath. س23، وس22، وس17، والملاحظات المنخفضة L2–L9 |

---

## 2026-12-17 — المرحلة 6-م — مراجعة مستقلة

> وكيل لم يرَ عمل المرحلة 6 ولا محادثتها: قرأ `TASKS.md` و`PRD.md` و`ARCHITECTURE.md` (القسم 16) و`RULES.md` والكود، وكوّن ملاحظاته قبل قراءة قسم المرحلة 6 أدناه ثم قارن. الفرع `worktree-agent-a0558aea89b1d6089`، كان على `d87d87f` فتقدّم بـ `git merge --ff-only b7e222a`. لم يُرفع شيء ولم يُدمج ولم يُغيَّر رقم الإصدار. لا مكتبات جديدة، ولا شيء من Argus.
> لم يُرسَل أي IOCTL لقرص إلا عبر كود التطبيق نفسه (`--selftest` و`--check`)، ولا أمر ATA (لا متحكم SATA، والجلسة غير مرفوعة: `IsInRole(Administrator)` = False). التشغيل على نسخ جديدة من `%TEMP%\rl-baseline-data` بلا `rules.json`/`network.json`/`counters.json` في `%TEMP%\rl-6m-*` مع `RESOURCELENS_DATADIR`؛ مخرجات `--check` في مجلد مؤقت خارج المستودع حُذف بعد القراءة. `%LOCALAPPDATA%\ResourceLens` والنسخة المثبتة لم تُمَسّا.
> قرار المستخدم (2026-12-17، س25 في فرع المنسّق): صحة SATA تُقرأ فقط حين يعمل ResourceLens نفسه مرفوعاً، ولا عملية `smart.read` ولا pipe. فغيابهما ليس ملاحظة هنا.

### 1. النتيجة

**لا ملاحظة عالية (HIGH).** لم أجد مساراً يصل به استعلام صحة إلى قرص خارج القاعدة: كل إرسال يمر بـ `DiskIo.Open` (`src/ModDiskNative.cs:151–187`) الذي يعيد حلّ القرص من شجرة الأجهزة عند كل قراءة، ويطبّق `DiskDriverFilter` قبل أي `CreateFileW` بحق وصول، ويفتح **مسار الواجهة نفسه** الذي فُحص أبوه، ثم يتحقق على المقبض من الرقم والناقل. الأوامر مقفلة: صفحة NVMe 02h فقط، وثلاثة أوامر ATA للقراءة فقط باتجاه data-in. **لم يُصلَح شيء ولا commit كود**؛ الملاحظات المتوسطة والمنخفضة أدناه مفتوحة للمنسّق.

### 2. الملاحظات

| # | الدرجة | الموضع | السيناريو | الحالة |
|---|---|---|---|---|
| M1 | MEDIUM | `src/ModDiskNative.cs:293–297` (`ControllerDriver`)، `:161–170`؛ الإرسال على مقبض القرص `:171`، `:211`، `:246` | القاعدة تفحص **أب** القرص فقط (خدمة المتحكم ومزوّدها). أما كومة القرص نفسه التي يمر بها الـ IOCTL قبل `stornvme`/`storahci` فلا تُفحص: مشغّل وظيفته (المتوقع `disk` من Microsoft) ومرشّحاته العليا والدنيا (على الجهاز وعلى فئة الأقراص). جهاز عليه مرشّح قرص من طرف ثالث (تشفير القرص كاملاً، برامج تخزين مؤقت مثل PrimoCache أو RAPID، برامج نسخ احتياطي) يمرّر استعلام البروتوكول أو `IOCTL_ATA_PASS_THROUGH` عبر كود المصنّع. القاعدة كما كُتبت (`ARCHITECTURE.md` 16) متحققة حرفياً، و`StorageDeviceProperty` يصل هذه المرشّحات منذ 1.x، فلذلك ليست عالية. على جهاز الاختبار (بقراءة PnP فقط): خدمة القرص `disk`، لا مرشّحات على الجهاز، ومرشّحا الفئة `partmgr` (عليا) و`EhStorClass` (دنيا) من Microsoft، فلا أثر هنا. **المقترح:** اشتراط `DEVPKEY_Device_Service` للقرص = `disk` ومزوّد Microsoft، ورفض القرص إن كان في `DEVPKEY_Device_UpperFilters`/`LowerFilters` له أو في مرشّحات فئة الأقراص اسم خارج قائمة صغيرة (`partmgr`، `EhStorClass`) | **أُصلحت (المنسّق)** |
| L1 | LOW | `src/ModDiskNative.cs:161–171` ثم `:182–185`؛ `:196`، `:224` | **فحص ثم فتح:** المشغّل يُقرأ قبل `CreateFileW` ولا يُعاد بعده؛ بعد الفتح يُفحص الرقم والناقل فقط. وإعادة الفحص في المُرسِلَين تعيد تقييم النصين المحفوظين في `Target`، لا شجرة الأجهزة. السيناريو: مدير يثبّت مشغّل مصنّع للمتحكم في الميكروثواني بين الفحص والفتح، وعقدة القرص الجديدة بمسار الواجهة نفسه. غير عملي. المقترح: قراءة `ControllerDriver` مرة ثانية بعد الفتح (المقبض مربوط بالكومة التي فُتح عليها، فالفحص بعده يغلق النافذة) | **أُصلحت (المنسّق)** |
| L2 | LOW | `src/ModDiskNative.cs:293–297` | `atapi`: أب قرص IDE هو **قناة** IDE (خدمتها `atapi`)، والمتحكم تحتها (`pciide`/`intelide` أو مشغّل متحكم IDE من مصنّع) لا يُفحص. عتاد قديم فقط | مفتوحة |
| L3 | LOW | `src/ModDiskParse.cs:19–25` | الاسم والمزوّد نصّان من حزمة المشغّل؛ حزمة تُسمّي خدمتها `stornvme` ومزوّدها `Microsoft` بملف آخر تمر (تثبيتها يحتاج مديراً). تقوية ممكنة: `DEVPKEY_Device_DriverInfPath` ∈ {`stornvme.inf`، `mshdc.inf`} (على هذا الجهاز: `stornvme.inf`) | مفتوحة |
| L4 | LOW | `src/ModDisk.cs:97–110` | `_busy = true` قبل `thread.Start()`، والإعادة إلى `false` في `finally` الخيط فقط. إن رمى `new Thread`/`Start` (نفاد ذاكرة) يبقى `busy` حتى إعادة التشغيل، وكل قراءة بعدها «قراءة أخرى جارية» | **أُصلحت (المنسّق)** |
| L5 | LOW | `src/ModDisk.cs:112–116` | قراءة لا تعود: الصفحة تأخذ `timeout` بعد 15 ثانية، والخيط يبقى داخل المشغّل، و`busy` يبقى حتى يعود (كما وُثِّق). لا `CancelSynchronousIo` عند انتهاء المهلة. عند الخروج قد تبقى العملية حيّة بلا نافذة حتى يتخلى مدير الإدخال/الإخراج عن الطلب («غير مُتحقَّق»: لا طريقة آمنة لمحاكاة مشغّل عالق). الخيط والدرج غير متأثرين: الجسر يشغّل كل استعلام بـ `Task.Run` (`src/MainForm.cs:274`) | مفتوحة |
| L6 | LOW | `src/ModDisk.cs:57–59` | `disk.list` بلا بوابة ولا مهلة: يفتح كل واجهة قرص ويرسل `IOCTL_STORAGE_GET_DEVICE_NUMBER`، ثم `HardwareInfo.Disks` (مخزّن 5 دقائق)، متزامناً على خيط من المجمّع. قرص عالق يُعلّق تحميل الصفحة (لا الواجهة)، وكل فتح للصفحة يحجز خيطاً. ليست استعلامات صحة | مفتوحة |
| L7 | LOW | `src/SelfTestDisk.cs:148–150` | `--selftest` ينادي `DiskIo.ReadHealth` مباشرة بلا بوابة `busy`، وبعد مهلة 20 ثانية ينتقل إلى القرص التالي والقراءة الأولى ما زالت جارية، فقد يكون استعلامان معاً. للأقراص المسموحة فقط؛ و`--selftest` يُرفض مرفوعاً (`docs/DEVELOPMENT.md`)، فلا ATA فيه أبداً | مفتوحة |
| L8 | LOW | `ui/disk.js:22–24`، `:30–31`، `:75–77`، `:82–84`؛ `PRD.md` م6.1 | النص يقول للمستخدم «لم يُرسَل إليه أي استعلام»، لكن كل قرص، ومنه المرفوض، يُفتح بلا حقوق ويُسأل رقمه (`src/ModDiskNative.cs:73`، `:155`)، ويرسل له `HardwareInfo.Disks` استعلامات التعداد (منذ 1.x). المقصود «أي استعلام صحة»؛ المقترح تعديل النص بهذا | مفتوحة |
| L9 | LOW | `src/ModDiskParse.cs:106` | حرارة NVMe بلا حد معقول: 0xFFFF K تُعرض 65262 °C (من التجربة أدناه)؛ ATA محدود 1–119. عرض فقط | **أُصلحت (المنسّق)** |
| L10 | LOW (وظيفية) | `src/ModDiskNative.cs:122–125` | قرص يرفض READ THRESHOLDS (D1h، أمر قديم في ACS) يُسقط القراءة كلها `query-failed` مع أن READ DATA نجح. «غير مُتحقَّق» على عتاد | مفتوحة |
| — | خارج النطاق (قديم) | `src/HardwareInfo.cs:206–209` | `disk.list` يستعمل `HardwareInfo.Disks` كما هو: إزاحتا البائع والمنتج من الواصف تُستعملان بلا فحص مقابل المخزن (1024) أو الحجم المُعاد، و`PtrToStringAnsi` يقرأ حتى صفر في مخزن غير مُصفَّر. للمراجعة 9-أمني | مفتوحة |

ملاحظتان بلا إجراء: سجل الجهاز في أمر ATA ثابت `0xA0` (`src/ModDiskNative.cs:244`)، والمتوقع أن يضع مشغّل المنفذ الهدف بنفسه («غير مُتحقَّق»)، وأي خطأ هنا يبقى قراءة لقرص مسموح. وسُلّم حقوق NVMe قد يرسل الأمر نفسه ثلاث مرات إن أجاب كل مرة `ERROR_ACCESS_DENIED` (`:94–103`)، وهل يعني هذا الرد دائماً «رُفض قبل القرص» «غير مُتحقَّق»؛ محدود وللقراءة فقط.

### 3. أجوبة أسئلة المراجعة (بالدليل)

1. **الفلترة.** `DiskDriverFilter.Protocol` (`src/ModDiskParse.cs:19–51`): النص كله، وطيّ ASCII A–Z فقط، `null` و`""` مرفوضان، والمزوّد `Microsoft` بالضبط (بطيّ ASCII نفسه). لا مطابقة ببادئة أو جزء. الأب: `CM_Get_Parent` لعقدة الواجهة (`:295`)؛ USB (`UASPStor`/`USBSTOR`)، مساحات التخزين (`spaceport`)، الأقراص الافتراضية، RST/RAID، Hyper-V كلها أبٌ مرفوض. تبديل رقم أو فصل قرص: الفتح على مسار الواجهة المفحوصة، ثم الرقم على المقبض (`:182–184`)؛ رقم لواجهتين = `ambiguous` (`:157`). مدخل الصفحة: `Number` (`src/ModDisk.cs:49–51`) رقم JSON صحيح 0–15 وإلا `-1` ← `invalid`. نقاط الدخول: `DiskIo.List`/`ReadHealth` فقط عامّتان، والبقية خاصة (`--selftest` يتحقق بالانعكاس)؛ `DevServer` في Debug فقط؛ لا أداة MCP للأقراص؛ المساعد لم يُعدَّل منذ المرحلة 5 (`git log -- src/ElevatedHelper.cs`)، والوحدات لا تُنشأ في المساعد ولا في `--mcp`. الثغرة الوحيدة في المعنى: M1.
2. **الأوامر.** لكل واجهة قرص (كل المشغّلات): فتح بحق 0 و`IOCTL_STORAGE_GET_DEVICE_NUMBER` (0x2D1080، خارج 12). للمسموح فقط: `IOCTL_STORAGE_QUERY_PROPERTY` (0x2D1400) بـ `StorageDeviceProperty` لفحص الناقل؛ NVMe: الخاصية نفسها بـ `StorageDeviceProtocolSpecificProperty` (50)، `ProtocolTypeNvme` (3)، `NVMeDataTypeLogPage` (2)، الصفحة 0x02 ثابتة، الإزاحة 0، الطول 512 (`:201–209`)؛ رقم الـ namespace يختاره `stornvme` ولا حقل له في البنية. ATA: `IOCTL_ATA_PASS_THROUGH` (0x4D02C) بـ ECh/00، B0h/D0h، B0h/D1h فقط (`:225–226`)، `AtaFlags` = 0x03 (`DRDY_REQUIRED | DATA_IN`)، LBA mid/high = 4Fh/C2h، 512 بايتاً، مهلة 10 ثوانٍ. لا أمر مصنّع، ولا كتابة، ولا اختبار ذاتي.
3. **المخازن.** طابقتُ مع ترويسات Windows: `STORAGE_PROPERTY_QUERY` (البيانات عند +8)، `STORAGE_PROTOCOL_SPECIFIC_DATA` (40)، `STORAGE_PROTOCOL_DATA_DESCRIPTOR` (`Version`/`Size` = 48)، `ATA_PASS_THROUGH_EX` على x64 (48؛ `DataBufferOffset` ULONG_PTR عند +24 بعد حشو 4، `CurrentTaskFile` عند +40)، `STORAGE_DEVICE_NUMBER` (12)، `BusType` عند +28، `SP_DEVICE_INTERFACE_DATA`/`SP_DEVINFO_DATA` (32)، `cbSize` = 8، رموز الـ IOCTL الثلاثة و`DEVPKEY` الاثنان. `Unwrap` لا يقبل إلا الإزاحة 40 فعلياً والطول ≥ 512 داخل المُعاد. **تجربة خارج المستودع** (`ModDiskParse.cs` منسوخاً كما هو، بلا وصول لأي جهاز): كل استبدال لحرف واحد (U+0000–U+FFFF) في الأسماء الثلاثة وفي `microsoft`، وإدخال وحذف حرف: لا قبول إلا لاختلاف حالة ASCII؛ 2,000,000 رد NVMe عشوائي (23,155 اجتازت `Unwrap` وحُلّلت) و300,000 ثلاثية صفحات ATA: لا استثناء ولا قيمة خارج المدى؛ صفحة كلها 0xFF: عدّاد 3.4×10³⁸ يُسلسَل في JSON بلا مشكلة (لا NaN ولا لا نهاية).
4. **المهلات والخيوط.** الجسر يشغّل `disk.health` بـ `Task.Run` (`src/MainForm.cs:274`)، والقراءة في خيط خلفي خاص ينتظره 15 ثانية (`src/ModDisk.cs:104–116`): لا تعليق لخيط الواجهة ولا الدرج. خيط قراءة واحد على الأكثر في التطبيق (`busy`)، فلا تسرّب خيوط مع النقر المتكرر. المقابض كلها في `using`/`Dispose`، و`SetupDiDestroyDeviceInfoList` في `finally`، و`NativeMemory.Free` في `finally`. الثغرات: L4، L5، L6، L7.
5. **الحقوق.** التعداد والفحص بحق 0؛ NVMe: 0 ← `FILE_READ_ATTRIBUTES` ← `GENERIC_READ` عند `ERROR_ACCESS_DENIED` فقط؛ `GENERIC_WRITE` في موضع واحد (`src/ModDiskNative.cs:109`، ATA)، وتعريف `IOCTL_ATA_PASS_THROUGH` نفسه (`FILE_READ_ACCESS | FILE_WRITE_ACCESS`) يشترطه؛ لا `WriteFile` ولا IOCTL كتابة.
6. **الفشل.** كل مسار يعيد رمزاً (`invalid`، `not-found`، `ambiguous`، `vendor-driver`، `unknown-driver`، `open-failed`، `needs-admin`، `bus`، `query-failed`، `smart-off`، `bad-answer`، `timeout`، `busy`)، والاستثناء في الخيط ← `query-failed` (`src/ModDisk.cs:107`، `:117–121`). لا حلقة إعادة؛ الإعادة نقرة من المستخدم.
7. **الخصوصية.** الرقم التسلسلي يُقرأ مع IDENTIFY ولا يخرج من `Shape` (`src/ModDisk.cs:173–185`)؛ صفحة NVMe 02h بلا معرّفات؛ مسار الواجهة (فيه معرّف الجهاز) لا يُسجَّل ولا يُرسل. السجل: المشغّل والبروتوكول والحق والنتيجة والمحاولات (`:125`). CSV: الرقم والطراز والمشغّل والقيم (`ui/disk.js:287–308`). لا أداة MCP، ولا اتصال شبكي، ولا شيء على القرص غير سطر السجل.
8. **بلا تلقائية.** فتح الصفحة = `disk.list` فقط (`ui/disk.js:146–149`)؛ التحديث الدوري لصفحات أخرى فقط (`ui/app.js:2197–2200`)؛ لا `OnSample`/`OnMaintain`/مؤقت/درج يلمس `DiskIo` (بحث في `src/`). الاستثناء المقصود: `--selftest` و`--check` حين يشغّلهما المستخدم.

### 4. الأوامر والنتائج

- **البناء** — `powershell -ExecutionPolicy Bypass -File build-setup.ps1`: `Build succeeded`، 0 أخطاء (التحذير MSB3277 كما في خط الأساس)؛ `publish\ResourceLens.exe` ‏51.5 MB، و`dist\ResourceLens-Setup.exe` ‏21.2 MB (v1.5.0).
- **`--selftest`** — `$env:RESOURCELENS_DATADIR=%TEMP%\rl-6m-review; publish\ResourceLens.exe --selftest`: رمز 0، `RESULT OK`، و`phase 6 disk health: ok (206 checks passed); disk 0: stornvme, read with access none`.
- **`--check`** — `$env:RESOURCELENS_DATADIR=%TEMP%\rl-6m-check; publish\ResourceLens.exe --check=<مجلد مؤقت خارج المستودع>\report.txt`: رمز 0 في 348 ثانية؛ 540 سطراً، **526 `ok` و0 `FAIL`**؛ `ui: {"errors":[],"charts":29,…}`. أسطر الأقراص: `disks: 0 NVMe on stornvme queryable=True`، الرفض الخمسة ← `invalid`، `check disk 0: health read (nvme, access none, 10 ms)`، و`opening the page sends no health read: ok`، والزر معطّل أثناء القراءة، وقراءة واحدة لكل نقرة، والقائمة المصطنعة (`iaStorVD`، SATA بلا رفع، مهلة). (المحاولة الأولى قُطعت مع انقطاع الجلسة؛ حُذفت مخرجاتها الجزئية وأُعيد التشغيل على نسخة جديدة.)
- **شجرة الأجهزة على جهاز الاختبار** (`Get-PnpDeviceProperty`، قراءة PnP بلا إدخال/إخراج للقرص): قرص واحد، خدمته `disk`، بلا مرشّحات على الجهاز؛ أبوه `stornvme` / `Microsoft` / `stornvme.inf`؛ مرشّحا فئة الأقراص `partmgr` و`EhStorClass`.

### 5. المقارنة مع قسم المرحلة 6 (بعد تكوين الملاحظات)

ما ذكره المنفّذ يطابق ما وجدتُه: جدول الـ IOCTL (القسم 4 أدناه) صحيح ودقيق، و`GET_DEVICE_NUMBER` لكل قرص مذكور ومعلّل، والمهلة بلا إلغاء مذكورة. ما لم يُذكر هناك: M1 (كومة القرص ومرشّحاتها)، L1 (لا إعادة قراءة للمشغّل بعد الفتح؛ وإعادة الفحص في المُرسِلَين على القيم المحفوظة لا على الشجرة)، L2، L3، L4، L6–L10.

### 6. «غير مُتحقَّق»

| البند | لماذا |
|---|---|
| أي مسار ATA على عتاد، و`ATA_PASS_THROUGH_EX` كما يعيده المشغّل | لا متحكم SATA، والجلسة غير مرفوعة؛ ولم يُرسَل أي أمر ATA عمداً |
| سلوك مشغّل عالق (L5)، وبقاء العملية عند الخروج | لا طريقة آمنة لمحاكاته |
| مرشّحات أقراص من طرف ثالث (M1) وقرص خلف مشغّل مصنّع على عتاد حقيقي | لا عتاد ولا برامج كهذه على جهاز الاختبار |
| عدة أقراص، فصل قرص أثناء القراءة، تبديل مشغّل المتحكم أثناءها (L1) | قرص واحد ثابت |

---

### إصلاح المنسّق بعد 6-م (2026-12-17)

- **M1:** `DiskDriverFilter.StackProblem` (`src/ModDiskParse.cs`) قاعدة نقية: مشغّل عقدة القرص يجب أن يكون `disk` من Microsoft، وكل مرشِّح على العقدة (UpperFilters/LowerFilters، `DEVPKEY_Device_*Filters`) وعلى فئة الأقراص (`Control\Class\{4d36e967-…}`) يجب أن يكون `partmgr` أو `EhStorClass` (مقارنة ASCII كاملة). ما تعذّرت قراءته يُرفض. تُطبَّق في `DiskIo.Open` قبل `CreateFileW` (السبب `disk-filter`، والتفصيل اسم المرشِّح)، وفي `DiskIo.List` فتصير الصفحة «غير مدعوم» مع اسم المرشِّح.
- **L1:** بعد الفتح يُعاد قراءة مشغّل المتحكم وحزمة القرص من شجرة الأجهزة؛ أي اختلاف يغلق المقبض بلا استعلام (`driver-changed`).
- **L4:** إن فشل `thread.Start()` يُفتح القفل `_busy` قبل إعادة الاستثناء.
- **L9:** حرارة NVMe خارج −60…200 °C لا تُعرض.
- اختبارات جديدة في `--selftest` (17 فحصاً): مرشِّحات مسموحة بأي حالة أحرف، سبعة مرشِّحات مرفوضة (منها `partmgr2` و`xpartmgr` والنص الفارغ)، ستة مشغّلات قرص مرفوضة، القائمة غير المقروءة، و0xFFFF K.
- النتيجة: البناء 0 أخطاء و0 تحذيرات. `--selftest`: `phase 6 disk health: ok (223 checks passed); disk 0: stornvme, read with access none` و RESULT OK. `--check` على نسخة جديدة: 526 سطر ok، 0 FAIL، `errors: []`، و«disk 0: health read (nvme, access none, 11 ms): ok»؛ أي أن قراءة المرشِّحات تعمل على هذا الجهاز ولا ترفض قرصه.
- «غير مُتحقَّق»: قرص عليه مرشِّح طرف ثالث حقيقي، وجهاز فيه مرشِّح Microsoft آخر للأقراص (يُرفض حينها احتياطاً). بقية الملاحظات (L2، L3، L5–L8، L10) مفتوحة.

## 2026-12-17 — المرحلة 6: صحة الأقراص (SMART / NVMe)

> الفرع `worktree-agent-a105abff4e2dbfc33`، كان على `d87d87f` فتقدّم بـ `git merge --ff-only d6f1d78` (تقدّم سريع). الكود: `e51f07d` (القاعدة والمحلّلات و`DiskIo`)، `40fa149` (الوحدة والصفحة)، `5dedb9b` (الفحوص)، `a39f2ee` (إصلاح عرض الخانات بعد النظر في الصور)؛ الوثائق في الـ commit التالي. لم يُرفع شيء ولم يُدمج، ولم يُغيَّر رقم الإصدار (1.5.0). لا مكتبات جديدة، ولا WMI في الكود، ولا اتصال شبكي، ولا شيء من مشروع Argus.
> كل تشغيل على نسخة جديدة من `%TEMP%\rl-baseline-data` (بلا `rules.json` و`network.json` و`counters.json`) في `%TEMP%\rl-p6-*` مع `RESOURCELENS_DATADIR`، وحُذفت بعد القراءة، ومخرجات `--check` في مجلد مؤقت خارج المستودع حُذف بعد النظر. `%LOCALAPPDATA%\ResourceLens` والنسخة المثبتة لم تُمَسّا. لم يُطلب أي إذن مسؤول.

### 1. جهاز الاختبار، ونتيجة ت6.3

- **الأقراص:** قرص واحد، رقمه 0، NVMe، SSD، ‏1 TB. **مشغّل متحكمه** (الأب في شجرة الأجهزة، "Standard NVM Express Controller"): الخدمة **`stornvme`**، المزوّد **`Microsoft`**، `stornvme.inf`، الإصدار 10.0.26100.9549. فهو مسموح بالقاعدة. متحكمات التخزين الأخرى: `spaceport` و`vhdmp` (Microsoft، ولا أقراص عليها الآن)، و`Xvdd` (المزوّد Xbox). **لا متحكم SATA** ← مسار SATA «غير مُتحقَّق» (س17).
- **ت6.3 — قراءة سجل NVMe بلا رفع: تنجح.** برنامج تجربة مؤقت خارج المستودع يجمّع `src/ModDiskNative.cs` و`src/ModDiskParse.cs` كما هما، شُغّل بلا رفع (`IsUserAnAdmin` = false): `DiskIo.ReadHealth(0)` نجح من الدرجة الأولى في سُلّم الحقوق، أي **بمقبض بلا أي حق وصول (0)**؛ 560 بايتاً في 6 ms. رأس الرد: `Version` 48، `Size` 48، `ProtocolType` 3، `DataType` 2، الصفحة 2، الإزاحة 40، الطول 512؛ والتحليل معقول (الحكم «سليم»، والحرارة المركّبة تساوي قراءة حساسه الثاني). وفي `--check` و`--selftest` من البناء المقلَّم نفسه: `access none` كذلك. **فلم تُبنَ عملية المساعد `smart.read` ولا الـ pipe** (ت6.4).
- `Get-StorageReliabilityCounter` (Storage WMI) بلا رفع يُرفض («Access to a CIM resource was not available to the client») ← يحتاج رفعاً؛ لم يُستعمل مصدراً.

### 2. ما بُني (وأين)

| البند | ما بُني | الملفات |
|---|---|---|
| ت6.2 القاعدة | `DiskDriverFilter.Protocol(service, provider)` نقية: المزوّد يساوي `Microsoft`، والخدمة `stornvme` ← NVMe، و`storahci`/`atapi` ← ATA، وغير ذلك (ومنه `null`) ← لا شيء. مقارنة النص كله، وطيّ حالة ASCII فقط (A–Z)، لأن الطيّ الثقافي أو Unicode قد يساوي `ſtornvme` أو `storahcı` بالأسماء المسموحة. `BusFits`: ‏NVMe ← ناقل 17، ATA ← 11 أو 3 | `src/ModDiskParse.cs` |
| ت6.1 التعداد والبوابة | `DiskIo` — **الصنف الوحيد الذي يرسل استعلام صحة**؛ عامّتاه `List()` و`ReadHealth(int)` فقط (القسم 4) | `src/ModDiskNative.cs` |
| ت6.5 NVMe | `NvmeHealthParser.Unwrap` (يفحص الرد قبل لمسه) و`Parse` (الحقول كلها، عدّادات 128 بت) و`NvmeHealthLog.Verdict` | `src/ModDiskParse.cs` |
| ت6.6 SATA | `SendAta` (IDENTIFY ثم SMART READ DATA / READ THRESHOLDS)، و`AtaSmartParser` (حالة SMART من IDENTIFY، النصوص، 30 خانة، الحدود، مجموع التحقق) | `src/ModDiskNative.cs`، `src/ModDiskParse.cs` |
| الوحدة `disk` | `disk.list` و`disk.health {disk}`؛ خيط لكل قراءة ومهلة انتظار 15 ثانية؛ قراءة واحدة في التطبيق كله (`busy`)؛ آخر نتيجة في الذاكرة فقط؛ سطر في سجل التطبيق لكل قراءة (المشغّل، البروتوكول، الحق، النتيجة، المحاولات) بلا قيم. لا `OnSample` | `src/ModDisk.cs` |
| ت6.7 الصفحة | «الأقراص» بعد «الأداء»: بطاقة لكل قرص (الطراز، الرقم، الحجم، الناقل، النوع، المشغّل ومزوّده، الأقسام)، زر «قراءة الصحة» للمسموح فقط ولا قراءة عند الفتح، الحكم، تحذيرات NVMe الحرجة بتاً بتاً، 10 خانات لـ NVMe و6 لـ SATA، الجدول الكامل مطوياً، ملاحظة باسم المشغّل للمرفوض، السبب و«إعادة المحاولة» عند الفشل، CSV، العربية والإنجليزية | `ui/disk.js`، `ui/disk.css`، `ui/index.html` |
| الفحوص | `CheckDisk` (206 فحوص) و`AppCheckDisk` (API والصفحة) | `src/SelfTestDisk.cs`، `src/AppCheckDisk.cs`، سطر في `SelfTest.cs` وسطران في `AppCheck.cs` و`"disk"` في `Pages` |

### 3. معايير الإنجاز: الأوامر والنتائج

1. **البناء** — `powershell -ExecutionPolicy Bypass -File build-setup.ps1`: رمز الخروج 0، `0 Warning(s)`/`0 Error(s)`، ولا تحذير تقليم `IL2xxx`. `publish\ResourceLens.exe` ‏54,012,785 بايت، و`dist\ResourceLens-Setup.exe` ‏22,188,032 (v1.5.0؛ الرقم لم يُغيَّر).
2. **`--check`** — `$env:RESOURCELENS_DATADIR=<نسخة جديدة>; publish\ResourceLens.exe --check=<مجلد مؤقت خارج المستودع>\report.txt --shots` (البناء النهائي): رمز 0 في 410 ثوانٍ؛ 542 سطراً، **528 `ok` و0 `FAIL`**؛ `ui: {"errors":[],"charts":29,…}`؛ `schema: v4 -> v5, backup … (161,447,936 bytes)`. الجزء الجديد (`AppCheckDisk`): `disk.list` و`queryable` يساوي القاعدة على المشغّل المعروض (`disks: 0 NVMe on stornvme queryable=True`)؛ خمسة مدخلات سيئة ← `invalid`؛ `check disk 0: health read (nvme, access none, 11 ms)`؛ آخر قراءة في `disk.list`؛ والصفحة: النصوص بالعربية والإنجليزية بلا مفتاح ناقص والصفحة بعد «الأداء» وفي قائمة الإخفاء، **فتح الصفحة لا يرسل `disk.health`**، الزر معطّل أثناء القراءة، قراءة واحدة لكل نقرة ثم الحكم و10 خانات والجدول مطوياً، CSV (4 أعمدة)، وبقائمة مصطنعة: قرص `iaStorVD` (ملاحظة باسمه، بلا زر)، قرص SATA بلا رفع (ملاحظة، بلا زر)، وقراءة انتهت مهلتها (السبب و«إعادة المحاولة»)، والنص الإنجليزي. تشغيلان سابقان (قبل إصلاحَي القسم 7) أعطيا 0 `FAIL` أيضاً.
3. **`--selftest`** — مع `RESOURCELENS_DATADIR` خاص (نسخة جديدة): رمز 0 في 31 ثانية، `RESULT OK`، وكل المجموعات السابقة ok كما هي. المجموعة الجديدة `phase 6 disk health: ok (206 checks passed); disk 0: stornvme, read with access none`: القاعدة على 44 اسماً مرفوضاً (مع المزوّد `Microsoft` ومع `Intel`)، و`null`، واختلاف الحالة للأسماء الثلاثة، والأسماء الثلاثة مع 14 مزوّداً ليس `Microsoft` بالضبط (منها `null` و`""` و`Microsoft Corporation` و`Microsoft ` وحرف o سيريلي)؛ قاعدة الناقل؛ شكل `DiskIo` بالانعكاس (العامّتان فقط، و`ReadHealth(int)`، و`Target`/`Open`/المُرسِلان خاصة)؛ لا عملية مساعد للأقراص؛ محلّل NVMe على صفحة 512 بايتاً مصطنعة ثابتة (كل حقل، والجزء الأعلى من عدّاد 128 بت، و0 K = غير مُبلَّغ، والأحكام الأربعة، ورفض 511/513)؛ `Unwrap` على رد 560 سليم و11 رداً مشوَّهاً؛ ATA على صفحات مصطنعة (SMART مدعوم/معطّل/غير مُبلَّغ، النصوص المقلوبة، الخام 48 بت، تكرار المعرّف، الحدود، الحرارة، الأحكام، مجموع تحقق خاطئ)؛ ثمانية مدخلات سيئة لـ `disk.health`؛ ثم على هذا الجهاز: `ReadHealth(-1)`/`(16)` ← `invalid`، رقم غير موجود ← `not-found` بلا أي محاولة، والقرص 0 يُقرأ ويُحلَّل.
4. **الكلفة** — لم يُشغَّل `--bench`: مسار التسجيل لم يُمَس، والوحدة بلا `OnSample` ولا `OnMaintain` ولا جداول. لا قراءة إلا بنقرة؛ فتح الصفحة يعدّد الأقراص فقط (SetupAPI + رقم كل قرص) ويعيد `HardwareInfo.Disks` المخزّن 5 دقائق. القراءة نفسها 6–11 ms على هذا الجهاز.
5. **الترقية من 1.4.2** — لا تغيير في المخطط ولا الإعدادات ولا ملفات البيانات في هذه المرحلة. `--check` نفسه شُغّل على نسخة بيانات 1.4.2 فرقّاها (`schema: v4 -> v5, backup …`) ومرّ.
6. **الوثائق** — `TASKS.md` (ت6.1–ت6.8)، هذا القسم، `CHANGELOG.md`/`CHANGELOG.ar.md` تحت «1.6.0»، `ARCHITECTURE.md` (صف `smart.read` «لم يُبنَ»، و«كما بُني» في القسم 16، وجدول الملفات)، `DESIGN.md` (القسم 9 «كما بُني»)، `docs/DEVELOPMENT.md` (جدول الملفات).

### 4. نقاط للمراجع المستقل (6-م)

**كل نداء `DeviceIoControl` في هذه المرحلة** (كلها في `src/ModDiskNative.cs`، صنف `DiskIo`؛ لا ملف آخر يرسل استعلام صحة):

| الـ IOCTL | لأي قرص | المقبض | المخازن |
|---|---|---|---|
| `IOCTL_STORAGE_GET_DEVICE_NUMBER` (`0x2D1080`) | **كل** واجهة قرص حاضرة، لمعرفة رقمها (في `List` وفي `Open`)، ومرة ثانية على مقبض القرص المسموح | حق 0 | داخل 0، خارج 12 (`STORAGE_DEVICE_NUMBER`)؛ يُقبل فقط `got ≥ 12` و`DeviceType = FILE_DEVICE_DISK` |
| `IOCTL_STORAGE_QUERY_PROPERTY` (`0x2D1400`)، `StorageDeviceProperty` | المسموح فقط، بعد القاعدة، على المقبض المفتوح للقراءة (لفحص الناقل) | حق الدرجة الحالية | داخل 12، خارج 1024؛ `BusType` عند +28 إن `got ≥ 32` |
| `IOCTL_STORAGE_QUERY_PROPERTY`، `StorageDeviceProtocolSpecificProperty` (50)، NVMe، `NVMeDataTypeLogPage`، الصفحة 02h | `stornvme` + `Microsoft` + ناقل 17 فقط | 0، ثم `FILE_READ_ATTRIBUTES`، ثم `GENERIC_READ`، ولا انتقال إلا عند `ERROR_ACCESS_DENIED` (5)؛ أي خطأ آخر ينهي القراءة | مخزن واحد 560 داخلاً وخارجاً، مُدار (`fixed`) |
| `IOCTL_ATA_PASS_THROUGH` (`0x4D02C`): ‏ECh، ثم B0h/D0h وB0h/D1h (LBA mid/high = 4Fh/C2h) | `storahci`/`atapi` + `Microsoft` + ناقل 11 أو 3 فقط؛ أي أمر آخر يُرفض داخل `SendAta` (87) | `GENERIC_READ \| GENERIC_WRITE` (القسم 6) | 48 (`ATA_PASS_THROUGH_EX` على x64) + 512، `NativeMemory.AllocZeroed`؛ `DataTransferLength` 512، `TimeOutValue` 10 ثوانٍ، `ATA_FLAGS_DRDY_REQUIRED \| ATA_FLAGS_DATA_IN`؛ يُرفض الرد القصير وبت ERR في الحالة؛ 32 بت ← `ERROR_NOT_SUPPORTED` |

وغير IOCTL: `SetupDiGetClassDevsW`/`SetupDiEnumDeviceInterfaces` (64 واجهة على الأكثر)/`SetupDiGetDeviceInterfaceDetailW` (مخزن 4096 على المكدّس)، `CM_Get_Parent`، `CM_Get_DevNode_PropertyW` (مخزن 512؛ غير `DEVPROP_TYPE_STRING` أو أطول = `null` = رفض)، و`CreateFileW` (`OPEN_EXISTING`، مشاركة قراءة/كتابة).

**أين تُطبَّق القاعدة:**
1. `DiskIo.Open` — بعد إعادة حلّ القرص من شجرة الأجهزة **عند كل قراءة** (لا من الصفحة ولا من ذاكرة): الواجهة التي رقمها المطلوب (اثنتان = `ambiguous`، لا شيء يُفتح) ← الأب ← الخدمة والمزوّد ← `DiskDriverFilter.Protocol`. المرفوض يعود قبل أي `CreateFileW` بحق وصول، فلا يُرسل إليه أي IOCTL غير الرقم (السطر الأول في الجدول). المقبول يُفتح على **مسار الواجهة نفسه** (يحمل معرّف الجهاز، فلا يحلّ قرص آخر محله)، ويُتحقَّق على المقبض نفسه من الرقم ومن الناقل.
2. `SendNvmeHealthLogPage` و`SendAta` — يفحصان `Target.Protocol` ويعيدان `DiskDriverFilter.Protocol(Service, Provider)` **قبل `DeviceIoControl` مباشرة**.
3. البنية: `Target` صنف خاص متداخل لا يصنعه إلا `Open`، والمُرسِلان خاصان ولا يقبلان إلا `Target`؛ عامّتا `DiskIo` تأخذان رقماً فقط (0–15). `--selftest` يتحقق من هذا بالانعكاس. `queryable` في `disk.list` للعرض فقط.

**أخرى للمراجعة:** المهلة: `DeviceIoControl` متزامن بلا مهلة خاصة لـ NVMe؛ يحميه خيط القراءة وانتظار 15 ثانية في `ModDisk`، والقراءة العالقة تُبقي `busy` حتى تعود (لا إلغاء ولا إعادة). لا إعادة محاولة في أي مكان (السُّلّم ثلاث درجات حقوق، لا تكرار للاستعلام نفسه بعد خطأ غير «رفض الوصول»). الرقم التسلسلي يُقرأ مع IDENTIFY ولا يُعرض ولا يُحفظ.

### 5. «غير مُتحقَّق»

| البند | لماذا |
|---|---|
| مسار SATA كله على عتاد (`SendAta`، تخطيط `ATA_PASS_THROUGH_EX`، صفحات حقيقية، الحكم) | لا قرص ولا متحكم SATA في جهاز الاختبار (س17). المحلّلات مختبرة على صفحات مصطنعة فقط |
| SATA والتطبيق مرفوع | يحتاج رفعاً وقرص SATA |
| قرص خلف مشغّل مصنّع (RST، RAID، USB، مساحات التخزين) على عتاد حقيقي | لا عتاد كهذا؛ الرفض مختبر بقيم مصطنعة وبقائمة مصطنعة في الصفحة. على هذا الجهاز لا قرص على `spaceport`/`vhdmp`/`Xvdd` الآن |
| مشغّل يعلق ولا يعود | لا طريقة آمنة لمحاكاته |
| عدة أقراص، أو قرص يُفصل أثناء القراءة | قرص واحد ثابت |

### 6. انحرافات وقرارات (مع السبب)

- **لا مساعد ولا pipe** (ت6.3)؛ `ElevatedHelper.cs` لم يُعدَّل. صف `smart.read` في `ARCHITECTURE.md` صار «لم يُبنَ».
- **SATA يُفتح بـ `GENERIC_READ | GENERIC_WRITE`**، خلافاً لقاعدة «أقل حق»: تعريف `IOCTL_ATA_PASS_THROUGH` (وكذلك `SMART_RCV_DRIVE_DATA`) يشترط حقَّي القراءة والكتابة على المقبض، فيرفضه مدير الإدخال/الإخراج بدونهما؛ والحقان للمسؤول فقط. لا يُكتب شيء. يعمل داخل التطبيق حين يكون مرفوعاً، ولا يطلب البرنامج إذن المسؤول لذلك؛ بلا رفع تقول الصفحة ذلك ولا تعرض الزر. **قرار للمستخدم:** إن أراد قراءة SATA دون تشغيل التطبيق كله مرفوعاً فذلك يحتاج `smart.read` والـ pipe لمرة واحدة (القسم 9.5)، ولم يُبنيا (الشرط: يُعرض التصميم قبل البناء).
- `IOCTL_STORAGE_GET_DEVICE_NUMBER` يُرسل إلى كل قرص، ومنه قرص مشغّل المصنّع، بمقبض بلا حقوق، لأنه الطريق لربط رقم القرص بعقدته في شجرة الأجهزة. هو من مستوى التعداد الذي يرسله `HardwareInfo.Disks` منذ 1.x لكل قرص (`StorageDeviceProperty` و`SeekPenalty` و`DRIVE_GEOMETRY_EX` بمقبض بلا حقوق)، ويجيبه مشغّل فئة القرص.
- لا درع على زر «قراءة الصحة» (`DESIGN.md` ذكره): الدرع هنا يعني طلب UAC، وقراءة NVMe لا تطلبه. والحرارة غير ملوّنة لأن عتبات التطبيق للمعالج.
- **الحكم** (من عندي، للمراجعة): NVMe «حرج» إن كان بت تحذير حرج أو الاحتياطي تحت حدّه، «تحذير» إن بلغ العمر المستهلك 90% أو كانت أخطاء وسائط؛ ATA «حرج» إن بلغت خاصية تنبئ بالعطل حدّها، «تحذير» إن بلغته أي خاصية أو كان خام 5 أو 197 أو 198 أكبر من صفر.
- `--selftest` يقرأ صحة الأقراص المسموحة على الجهاز (القراءة نفسها التي تفعلها الصفحة)، و`--check` يقرؤها مرتين (عبر الجسر وعبر الزر).

### 7. مشكلات واجهتها المرحلة

- الـ worktree كان على `d87d87f`؛ تقدّم سريعاً إلى `d6f1d78`.
- انقطاع مؤقت في الاتصال أوقف العمل قبل كتابة أي ملف؛ استُؤنف من حالة نظيفة.
- أول `--selftest`: فحص «nvme: verdict good» فشل لخطأ في الاختبار (الصفحة المصطنعة تحمل 9 أخطاء وسائط افتراضياً)؛ صُحِّح الاختبار.
- أول `--check` نجح كله (0 FAIL)، لكن عدّ «FAIL» بلا حساسية للحالة طابق كلمة «failure» في اسم أحد فحوصي؛ أُعيدت تسميته.
- صور `--shots` لصفحة الأقراص (نُظر فيها ثم حُذفت): أرقام الخانات ظهرت صغيرة باهتة في سطر مستقل، لأن القاعدة العامة `.mini span` (تسمية الخانة) تلتقط أيضاً `<span class="num">` داخل القيمة؛ و«الحد الأدنى 10%» ظهر «%10» (اتجاه النص). أُصلحا في `ui/disk.css` و`ui/disk.js`، ثم أُعيد البناء و`--selftest` و`--check`.

---

## 2026-12-17 — دمج المرحلتين 7 و5 والتحقق منهما معاً

- دُمجت المرحلة 7 (`1a56d43`) ثم المرحلة 5 (`b72f9fa`). التعارض كان في الوثائق (`CHANGELOG` باللغتين، `PROGRESS.md`) وفي سطر الاستدعاء في `src/AppCheck.cs` و`src/SelfTest.cs`؛ حُلّ بالإبقاء على الجانبين.
- بعد دمج 7 وحدها: `--selftest` فشل في فحص واحد من 79: «live file: a row the writer just committed is read». السبب في الاختبار لا في الخادم: يُدرج عينة عند «الآن − 50 ثانية» ويتوقعها الأحدث، بينما نسخة البيانات استُعملت قبله في `--check` فسُجّلت فيها عينات أحدث. الإصلاح في `src/SelfTestMcp.cs`: العينة المُدرجة أحدث دائماً من آخر عينة في النسخة.
- النسخة المدموجة (5 + 7 + الإصلاح): `build-setup.ps1` بـ 0 أخطاء و0 تحذيرات؛ التطبيق 51.2 MB والمثبت 21.0 MB. `--check` على نسخة جديدة من `rl-baseline-data`: 502 سطر ok، و0 FAIL، و`errors: []`، و29 مخططاً. `--selftest`: `mcp: ok (79 checks passed)` و RESULT OK (على نسخة البيانات نفسها بعد `--check`، أي الحالة التي فشل فيها الاختبار قبل الإصلاح).
- «غير مُتحقَّق»: عمليات المساعد الجديدة للمرحلة 5 مرفوعةً فعلاً (تحتاج تشغيل المستخدم لـ `--selftest-admin`)، وخادم MCP مع عميل حقيقي.

---

## 2026-12-17 — المرحلة 7: خادم MCP للقراءة فقط (`--mcp`)

الفرع: `worktree-agent-a3d430386a9ef4116` (من `d87d87f` = 1.5.0). لم يُغيَّر رقم الإصدار (1.5.0). لا مكتبات جديدة. لم يُدفع شيء.

### 1. ما بُني (وأين)

- `src/McpServer.cs`: حلقة JSON-RPC 2.0 (سطر JSON لكل رسالة) عبر stdin/stdout: `initialize`، `notifications/initialized`، `ping`، `tools/list`، `tools/call`؛ خطأ لكل شيء آخر (`-32601`، `-32700`، `-32600`، `-32602`). الإصدار `2025-06-18` (يُقبل أيضاً `2025-03-26` و`2024-11-05`).
- `src/McpTools.cs`: الأدوات الست `overview`، `processes`، `history`، `events`، `services`، `startup` بمخططات إدخال محدودة (`additionalProperties: false`) و`readOnlyHint`. المخرجات تُبنى بتسمية صريحة لكل حقل (قائمة مسموحة). و`McpHistory`: مصدر قراءة فقط لـ `Queries`.
- `src/Queries.cs` (واجهة `IHistoryReader`)، `src/Store.cs` (ينفّذها)، `src/AppSettings.cs` (`McpEnabled=false`، `LoadReadOnly()`)، `src/Log.cs` (`ToStderr`)، `src/Program.cs` (الإرسال)، `ui/safety.js` + `ui/safety.css` + `ui/mcp.js` + `ui/index.html` (صف الإعدادات)، `src/SelfTestMcp.cs` + `src/SelfTest.cs`، `src/AppCheckMcp.cs` + `src/AppCheck.cs`.
- الوثائق: `ARCHITECTURE.md` §17 و§18، `DESIGN.md`، `docs/DEVELOPMENT.md` (مفتاح `--mcp` وقسم «MCP server» وجدول البنية)، `CHANGELOG.md` و`CHANGELOG.ar.md` (قسم `1.6.0 (unreleased)`)، `TASKS.md` (ت7.1–ت7.7).

### 2. معايير الإنجاز: الأوامر والنتائج

- `powershell -ExecutionPolicy Bypass -File build-setup.ps1`: 0 تحذير، 0 خطأ؛ `publish\ResourceLens.exe` ‏50.8 MB؛ `dist\ResourceLens-Setup.exe` ‏20.9 MB (v1.5.0).
- `publish\ResourceLens.exe --check=<تقرير في temp>` على نسخة جديدة من `%TEMP%\rl-baseline-data`: **370 ok، 0 FAIL، `errors: []`، 29 مخططاً** (مرجع 1.5.0: 355 ok). منها 12 فحصاً للمرحلة 7 (الإعداد عبر الجسر: مغلق افتراضياً، يُحفظ مفتوحاً ومغلقاً، ملف قديم بلا المفتاح؛ الصف في البطاقة، الملاحظة وسطر التشغيل، اكتمال النصوص بالعربية والإنجليزية، التراجع عن المسودة). حُذفت التقارير والصور من temp.
- `publish\ResourceLens.exe --selftest` (بعد آخر بناء، `RESOURCELENS_DATADIR` = نسخة جديدة من البيانات الأساسية، 43 ثانية): **RESULT OK**؛ `mcp: ok (79 checks passed)`.
- فحص التسريب (ت7.5): 24 مخرجاً، 328,528 حرفاً، مقابل 4,819 نصاً (391 من `strings`، 3,300 سطر أمر، 15 عنواناً، 1,113 `detail`، 4 مجموعات كناري)؛ أنماط IPv4/IPv6: لا شيء؛ مفاتيح ممنوعة: لا شيء؛ مسارات الأقراص: لا شيء؛ **0 تسريب**. 18 نصاً قصيراً تطابقت مع أسماء تطبيقات/خدمات مسموحة (عناوين نوافذ تساوي اسم تطبيق مثل اسم مشغّل وسائط): ليست تسريباً لأن الحقل مسموح بالأصل. وفي اختبار الضوابط الإيجابية يظهر اسم تطبيق الكناري في المخرجات (فالنظافة ليست فراغاً).
- ملاحظة `--check`: أول جولتين (مع `--shots` ثم بدونها) أظهرتا FAIL في «التقاط الصور» (timed out) وفحصين للتسجيل الحي في الجولة الثانية؛ جولة ثالثة نظيفة. هذا هو التذبذب المعروف في السجلات السابقة (نافذة تُغلق/صور تتأخر) ولا علاقة له بكود MCP (فحوصه ok في كل الجولات).

### 3. القرارات والاكتشافات

- **stdio مع `WinExe` (ت7.3): يعمل.** جلسة كاملة بأنابيب مُعاد توجيهها من PowerShell/.NET (~300 مللي ثانية للجلسة، خروج 0 عند إغلاق stdin، stderr فارغ)، وكذلك عبر `cmd /c type`. وُجد أن كاتب stdin في .NET Framework يضيف BOM، فالخادم يتجاهل BOM في أول السطر.
- **ملف WAL للقراءة فقط ينشئ ملفات.** فتح `history.db` بـ `Mode=ReadOnly` دون وجود `-wal` و`-shm` أنشأ `-shm` (32 KB) و`-wal` (0 بايت) في مجلد البيانات (جُرِّب). الحل: إن وُجد الملفان معاً (التطبيق يعمل) فتح عادي `Mode=ReadOnly` (يكتب في `-shm` الموجود للتنسيق، وهذا حدّ لا مفر منه في SQLite لقراءة WAL حي)، وإلا `immutable=1` بلا أقفال وبلا ملفات. سباق (التطبيق يبدأ بين الفحص والفتح) مقبول وموثّق.
- **`features.db` لا يُفتح** (شبكة وقواعد وعدّادات؛ لا أداة تحتاجه).
- **المسارات**: لا مسار كامل في أي مخرج، اسم الملف فقط، لأن المسارات تكشف اسم المستخدم والمجلدات والمشاريع. (قرار طُلب تسجيله.)
- **حالة مغلق**: سطر على stderr، وردّ JSON-RPC واحد `-32000` إن وصل الطلب الأول خلال ~1.5 ثانية، وخروج 3. (التصميم قال «خطأ واحد»؛ بعض العملاء يقرأ stdout فقط فيحتاجون الرد.)
- **الحدود**: `lastHours` حتى 744 (31 يوماً) أو `from`/`to` (UTC)؛ التطبيقات ≤ 50، الأحداث ≤ 100، الخدمات ≤ 500، نقاط السلسلة 10–200؛ المخرج ≤ 250 ألف حرف.
- **نص الإرشادات** (`instructions` في `initialize`) يقول للنموذج إن أسماء التطبيقات والخدمات من الجهاز ويجب أن تُعامل بيانات لا تعليمات (أسماء البرامج يختارها البرنامج نفسه).
- **الحاوية/MSIX**: `--mcp` يُرسَل قبل فحص `Sandbox.IsRedirected` لأنه يكتب ملفاً ويُعيد التشغيل خارج الحاوية (ما يكسر الأنابيب). قراءة الملفات الموجودة تعمل داخل الحاوية؛ لم تُجرَّب نسخة MSIX.

### 4. «غير مُتحقَّق»

- العمل مع **عميل MCP حقيقي** (Claude Desktop/Claude Code وغيرهما) وقبوله إصدار البروتوكول `2025-06-18`: اختُبر عميل مكتوب لهذا الغرض فقط. خطوة التحقق للمستخدم: أضف إلى إعدادات العميل `{"command": "<المسار من صف الإعدادات>", "args": ["--mcp"]}` بعد تفعيل المفتاح وحفظه، واطلب منه عرض الأدوات.
- فتح السجل الحي (التطبيق يعمل) كُتب بالاختبار مع كاتب WAL مفتوح في `--selftest`، لكن لم يُجرَّب مع التطبيق نفسه يسجّل بالتوازي على بيانات المستخدم الحقيقية (محظور بالقواعد).
- نسخة MSIX/الحاوية.

### 5. نقاط للمراجعة

- أن قائمة الحقول المسموحة في `src/McpTools.cs` ليست فيها `detail` ولا `path` ولا `pid` ولا `nid`.
- أن `processes.name` يُظهر اسم التطبيق (من `names.name`)، وقد يكون وصف الملف مكتوباً من البرنامج، فهو نص من طرف غير موثوق (انظر `instructions`).
- أن صف الإعدادات «يسري بعد حفظ» كباقي المفاتيح، ولا يغيّر التسجيل.
- أن التطبيق لا يعرف إن كان `--mcp` يعمل حالياً (لا أيقونة ولا عدّاد)؛ إن أُريد ذلك فهو قرار تصميم.

### 6. مشكلات واجهتها

- اصطدام اسم `Scalar` في `SelfTestMcp.cs` مع عضو موجود (أُعيدت التسمية بـ `Mcp`).
- الفحص الأول للتسريب أعطى 18 إيجابية كاذبة (أسماء تطبيقات قصيرة مساوية لعناوين)؛ عُدّل المنطق: تُفرَّغ الحقول المسموحة بالاسم قبل المطابقة، والنصوص ≥ 30 حرفاً تُفحَص في كل النص.

---

## 2026-12-17 — المرحلة 5: الخدمات وبدء التشغيل والشبكة

> الفرع `worktree-agent-a775ee98f924df0a3`، أُنشئ على `87fea97` (المطلوب: `87fea97` أو ما بعده؛ أُعيد إنشاء الـ worktree على `87fea97` مباشرة بدل `merge --ff-only`، والنتيجة واحدة). الكود: `638b9a1` (نقل الصفحتين بلا تغيير سلوك)، `70f71b0` (وحدة `sys` وعمليات المساعد)، `fbfb16c` (الواجهة)، `5332d86` (الفحوص)، `d89c00a` (الخدمات المعتمِدة)؛ الوثائق في الـ commit التالي. لم يُرفع شيء ولم يُدمج، ولم يُغيَّر رقم الإصدار.
> كل تشغيل على نسخة جديدة من `%TEMP%\rl-baseline-data` (بلا `rules.json` و`network.json` و`counters.json`) في `%TEMP%\rl-p5-*` مع `RESOURCELENS_DATADIR`، وحُذفت بعد القراءة، ومخرجات `--check` في مجلد مؤقت خارج المستودع حُذف بعد القراءة. `%LOCALAPPDATA%\ResourceLens` والنسخة المثبتة لم تُمَسّا. لم يُطلب أي إذن مسؤول (UAC): كل ما يحتاج المساعد اختُبر بالرفض أو بالتشغيل الجاف أو بغياب الرفع.

### 1. ما بُني (وأين)

| البند | ما بُني | الملفات |
|---|---|---|
| ت5.1 نقل الصفحتين | نقل حرفي من `ui/app.js` (حُذف 81 سطراً) إلى ملفين بـ `registerPage` وعناصر `UI_ITEMS` الخاصة بهما، ثم الإضافات | `ui/startup.js`، `ui/services.js`، `ui/app.js`، `ui/index.html` |
| ت5.2 الوحدة `sys` | `IFeature` بلا عيّنات ولا جداول؛ دوال `sys.*` فقط | `src/ModSys.cs` |
| ت5.3 الحذف والاسترجاع (س16) | `sys.startupDelete {id}` لمصدرَي `hkcu` و`folder` فقط، لا عنصر `ResourceLens` نفسه (`own`). يُحفظ العنصر أولاً (نوع القيمة ونصها غير الموسَّع، أو بايتات الملف، وبايتات `StartupApproved`) في `startup-deleted.json` ثم يُحذف مع قيمة `StartupApproved`. حدود: 30 عنصراً، 4 MB، ملف المجلد ≤ 1 MB وإلا لا يُحذف (`too-large`). `sys.startupDeleted` و`sys.startupRestore {key}` و`sys.startupForget {key}`. الاسترجاع يتحقق من كل حقل عند كل قراءة: لا يكتب إلا قيمة تحت `HKCU\…\Run` أو ملفاً جديداً مباشرة في مجلد بدء التشغيل للمستخدم (`CreateNew`، لا `desktop.ini`، لا مسار)، ولا يستبدل عنصراً موجوداً (`exists`) | `src/ModSysStartup.cs`، `ui/startup.js` (تبويب «المحذوفة») |
| ت5.4 المهام المجدولة | COM ‏`Schedule.Service` بربط متأخر (`GetTypeFromProgID` + `InvokeMember`)، مجلد `\Microsoft` لا يُدخل أصلاً، `TASK_ENUM_HIDDEN`، حدود 1000 مهمة و400 مجلد. لكل مهمة: الاسم، المجلد، الحالة، مفعّلة، آخر/التالي، نتيجة آخر تشغيل، أنواع المشغّلات، أول فعل `Exec` (مع `Redact`)، المنشئ. عرض فقط | `src/ModSysTasks.cs`، `ui/startup.js` (تبويب «المهام المجدولة») |
| ت5.5 تصفية الخدمات | نوع البدء (الأربعة + «إقلاع/نظام») والحساب (LocalSystem، LocalService، NetworkService، آخر)، وعمود «الحساب» (عنصر قابل للإخفاء) | `ui/services.js`، `ui/sys.css` |
| ت5.6 نوع البدء | `service.starttype` في المساعد؛ `ServicePolicy.StartTypeRefusal` (القاعدة في القسم 5 أدناه)؛ `ServiceOps.SetStartType`: `ChangeServiceConfigW` لنوع البدء فقط (كل ما عداه `SERVICE_NO_CHANGE`) و`ChangeServiceConfig2W` للتأجيل؛ `services` يحمل `startTypes` و`noStartType`؛ الواجهة: زر «تغيير» بدرع وقائمة بالأنواع المسموحة، وتأكيد التعطيل بأسماء الخدمات المعتمِدة (`sys.serviceDependents`، من `DependOnService` لأن `EnumDependentServices` يتطلب حقاً على مقبض الخدمة لا يُمنح للمستخدم في الخدمات الأساسية) | `src/ServiceControl.cs`، `src/TaskManager.cs`، `src/ElevatedHelper.cs`، `ui/services.js` |
| ت5.7 عناصر كل المستخدمين | `startup.set <hklm\|hklm32\|folderall> <entry> <0\|1>`: العنصر موجود الآن، ثم قيمة `StartupApproved` فقط. `startupSet` (الاسم القديم) يوجّه مصادر HKLM إلى المساعد؛ المفتاح لم يعد معطّلاً بلا مدير (درع وتلميح) | `src/TaskManager.cs`، `ui/startup.js` |
| ت5.8 جدار الحماية | `firewall.block <exePath>`/`firewall.unblock <exeName>` فوق `ModNetFirewall.Block`/`Unblock` كما هما، مع تحقق نصي جديد (`BlockPathLooksValid`، `ExeNameLooksValid`: مسار مطلق محلي، `.exe`، بلا `"` ولا `%`)؛ `network.block`/`unblock` عبر `ElevatedClient` ثم `List(fresh)`؛ حُذف حوار «تحتاج صلاحيات المسؤول» | `src/ModNetFirewall.cs`، `src/ModNet.cs`، `ui/network.js` |
| ت5.9 قطع الاتصال | `tcp.close` (لمستخدم سطح المكتب فقط) و`sys.tcpClose`؛ `SetTcpEntry` بـ `DELETE_TCB`، IPv4 فقط؛ `canClose` لكل صف في `network.connections` (مخزَّن لكل PID في الطلب)؛ «قطع الاتصال» في قائمة الصف، معطّل مع السبب لغير ذلك | `src/TcpClose.cs`، `src/ModNet.cs`، `ui/network.js` |
| ت5.10 البحث العكسي (س3) | `AppSettings.ReverseDns` (افتراضياً `true`) في ملف جزئي جديد؛ مغلقاً لا يُستدعى `ModNetDns.Get` أصلاً. المفتاح في «إعدادات الشبكة» (يحفظ الإعدادات العامة)، و`network.connections` يعيد `reverseDns`. موثَّق في قسم الخصوصية في `README.md` و`README.en.md` | `src/AppSettingsSys.cs`، `src/ModNet.cs`، `ui/network.js` |
| ت5.11 الاختبارات | `src/AppCheckSys.cs` (سطر استدعاء واحد لكل جزء في `AppCheck.cs`)؛ `src/SelfTestSys.cs` (`CheckSys` و`CheckSysElevated`، سطر واحد لكل منهما في `SelfTest.cs`) | — |

ملفات لم تُعدَّل لتفادي التعارض مع المرحلة 7: `AppSettings.cs` (الإعداد الجديد `bool` لا يحتاج سطر `Normalize`)، `Program.cs`، `Queries*.cs`، `ui/safety.js`.

### 2. معايير الإنجاز: الأوامر والنتائج

1. **البناء** — `powershell -ExecutionPolicy Bypass -File build-setup.ps1`: رمز الخروج 0، ‏`0 Warning(s)`/`0 Error(s)` (تحذير MSB3277 كما في خط الأساس)، ولا أي تحذير تقليم `IL2xxx`/`IL3xxx` في السجل. `publish\ResourceLens.exe` ‏52,988,602 بايت، و`dist\ResourceLens-Setup.exe` ‏21,786,624 (v1.5.0؛ الرقم لم يُغيَّر).
2. **`--check`** — `$env:RESOURCELENS_DATADIR=<نسخة جديدة>; publish\ResourceLens.exe --check=<مجلد مؤقت خارج المستودع>\check.txt`: رمز 0 في 320 ثانية؛ 500 سطر، **487 `ok` و0 `FAIL`**؛ `ui: {"errors":[],"charts":29,…}`؛ `schema: v4 -> v5, backup …(161,447,936 bytes)`. الجزء الجديد (`AppCheckSys`): 120 سطر `ok` للدوال (فحوص وأسطر استدعاء) و11 فحصاً للصفحات، منها: كل رفض بلا طلب UAC (نوع البدء لـ `RpcSs`/`wuauserv`، خدمة غير موجودة، نوع `boot`، اسم سيئ؛ حظر `svchost`، برنامج بلا مسار؛ قطع اتصال خدمة وعنوان مشوَّه وIPv6 وPID 4؛ `startupSet` لعنصر HKLM غير موجود أو بمسار)؛ `sys.serviceDependents` لـ `RpcSs`؛ المهام المجدولة (20 مهمة في 77 ms)؛ `canClose` لاتصال loopback يفتحه الفحص (27 من 86 اتصالاً يُعرض قطعها)؛ مفتاح DNS (مفعّل افتراضياً، مغلقاً لا أسماء، ثم إعادته)؛ **الحذف والاسترجاع طرفاً لطرف** على قيمة `ResourceLensTest-<guid>` من نوع `ExpandString` تحت `HKCU\…\Run` (معطّلة) واختصار وهمي في مجلد بدء التشغيل: ظهورهما، الحذف، اختفاؤهما مع قيمة `StartupApproved`، رفض الاسترجاع فوق قيمة موجودة وبقاؤها كما هي، الاسترجاع بالنوع والنص نفسيهما وحالة «معطّل» نفسها، والاختصار بايتاً ببايت، ثم رفض أربعة مدخلات معدَّلة يدوياً في المخزن (مسار `..\`، مصدر `hklm`، اسم ResourceLens، `C:x.lnk`)؛ ثم إزالة العنصرين (تحقّقتُ بعدها بـ `reg query` و`ls`: لا شيء باسم `ResourceLensTest` في `Run` ولا `StartupApproved` ولا مجلد بدء التشغيل). الصفحات: التبويبات الثلاثة وتصدير تبويب المهام، قائمتا التصفية (6 و5 خيارات) والتصفية فعلاً، قائمة نوع البدء، CSV الخدمات يحمل نوع البدء نصاً بلا الزر، مفتاح DNS، و«قطع الاتصال» في قائمة صف TCP.
3. **`--selftest`** — مع `RESOURCELENS_DATADIR` خاص: رمز 0 في 21 ثانية، `RESULT OK`؛ المجموعة الجديدة `phase 5 helper operations: ok (86 checks passed)`: العمليات الخمس معروفة ولا عملية حذف/قتل؛ 33 رفضاً نصياً (11) في **أبناء حقيقيين** (نوع `boot`/`system`/`Disabled`/`4`، مسار نسبي أو شبكي أو `%` أو `.dll` أو مسافة طرفية، `hkcu` لـ `startup.set`، IPv6، `127.1`، أصفار بادئة، المنفذ 0 و65536، PID ‏4 و`0x10` و`-5`، مستمع)؛ التوقف عند الرفع (12) لكل عملية، ومنها ابن بـ ShellExecute بخمسة معاملات؛ تشغيلات جافة: `RpcSs`/`mpssvc`/`wuauserv` ← 13، خدمة مفقودة ← 14، حظر `svchost`/`lsass` ← 13، برنامج مفقود ← 14، `notepad` ← 0، `startup.set` لمفقود ← 14 ومع `..\` أو `C:` ← 11؛ اتصال loopback للاختبار نفسه ← 0، تحت PID آخر ← 14، واتصال خدمة حقيقي ← 13؛ القاعدة نفسها على حقائق مصطنعة (15 فحصاً)؛ الخدمات المعتمِدة على `RpcSs`؛ وقراءة المهام المجدولة. `--selftest-admin`: «غير مُتحقَّق» (القسم 4).
4. **الكلفة** — لم يُشغَّل `--bench`: مسار التسجيل (`Collector`، `Store`، `OnSample` للوحدات) لم يُمَس. ما أُضيف يعمل فقط عند طلب الصفحة: `canClose` يقرأ رمز كل PID مرة لكل طلب `network.connections` (صفحة الشبكة مفتوحة، كل ثانيتين)، و`ModSys` بلا `OnSample`.
5. **الترقية من 1.4.2** — سكربت Python (`sqlite3` للقراءة) على نسخة جديدة من `%TEMP%\rl-baseline-data`: البناء الجديد بـ `--background` ‏25 ثانية ثم `--exit` (مع المتغير). الصفوف قبل ← بعد: `sys` 36,510 ← 36,515؛ `proc` 992,406 ← 992,544؛ `iproc` 1,614,717 ← 1,614,936؛ `inst` 6,472 ← 6,511؛ `names` 448 و`strings` 402 و`events` 48 كما هي؛ نسخة احتياطية `history.backup-v4-…db` قبل الترقية إلى المخطط 5. الإعدادات: 32 مفتاحاً قبل، 31 منها كما هي، والمفقود `autostartElevated` (أُزيل في 1.5.0)، و`reverseDns` بين الجديدة. رمز `--exit` كان 1 لأنه ينتظر 30 ثانية كل نسخ ResourceLens ومنها النسخة المثبتة العاملة (لم تُمَس)؛ نسخة الاختبار نفسها خرجت بالرمز 0. حُذفت النسخة.
6. **الوثائق** — `TASKS.md` (ت5.1–ت5.12 مُعلَّمة بالإثبات)، هذا القسم، `CHANGELOG.md` و`CHANGELOG.ar.md` تحت «1.6.0 (unreleased)»، `README.md`/`README.en.md` (صلاحيات المسؤول، والخصوصية لـ س3 ومخزن المحذوفات)، `ARCHITECTURE.md` (جدول المساعد والقسم 16 «كما بُني»)، `docs/DEVELOPMENT.md` (جدول الملفات و`--selftest-admin`).

### 3. طريقة قراءة المهام المجدولة ودليلها (ت5.4)

- **الطريقة:** COM ‏`Schedule.Service` بربط متأخر عبر `IDispatch` (`Type.GetTypeFromProgID` + `Activator.CreateInstance` + `Type.InvokeMember`)، وهي الآلية نفسها التي يستعملها `StartupApps.ResolveShortcut` مع `WScript.Shell` منذ 1.4.x. لا حزمة جديدة، ولا `dynamic`، ولا أنواع interop مولَّدة. البناء يُبقي `BuiltInComInteropSupport=true` مع `TrimMode=full`. رُفض `schtasks /query /xml` لأن نصوصه وتواريخه تتبع لغة العرض، ولأنه أبطأ (عملية لكل استعلام).
- **الدليل من البناء المقلَّم نفسه** (`publish\ResourceLens.exe` الناتج عن `build-setup.ps1`، 0 تحذيرات تقليم `IL2xxx`): `--check` في الإصدار المقلَّم: `sys.tasks` ‏`ok:true`، ‏20 مهمة في 77 ms، أُعيد أول فعل لكل الـ 20 ومشغّلات 16 منها، و0 من `\Microsoft`؛ وتبويب الصفحة رُسم وصُدِّر. و`--selftest` (البناء نفسه) قرأها أيضاً (`scheduled tasks are read`).
- حدود: مهام حسابات أخرى أو مهام لا يسمح Windows بقراءتها لا تظهر (الصفحة تقول ذلك)؛ أول فعل `Exec` فقط يُعرض.

### 4. «غير مُتحقَّق»، وأمر المستخدم

| البند | لماذا |
|---|---|
| التنفيذ الفعلي لكل عمليات المساعد الجديدة مرفوعاً (`service.starttype`، `firewall.block`/`unblock`، `startup.set`، `tcp.close`) | يحتاج رفعاً؛ القيد يمنع طلب UAC. مُختبر بلا رفع: الرفض النصي (11) والتوقف عند الرفع (12) في أبناء حقيقيين، والتشغيل الجاف (13/14/0) |
| مسار الواجهة مع طلب UAC (تغيير نوع البدء، الحظر، تبديل عنصر HKLM، قطع الاتصال) وإلغاء الطلب | يحتاج إنساناً يجيب الطلب |
| رفض `tcp.close` بالرمز 16 عند الرفع بحساب مسؤول آخر | لا حساب ثانٍ على الجهاز؛ القاعدة نفسها (`SameUserOnly`) مختبرة منذ المرحلة 1 لـ `autostart.unregister` |
| تغيير نوع البدء لخدمة يعمل مضيفها ولا يقرؤه التطبيق غير المرفوع (`Deferred`) | يحكم المساعد المرفوع وحده بعد قراءة المضيف |
| المهام المجدولة على جهاز فيه مهام كثيرة (حد 1000) أو مجلدات محظورة | على هذا الجهاز 20 مهمة |

**الأمر للمستخدم** (نافذة PowerShell **مرفوعة**؛ مجلد بيانات خاص؛ يعيد كل شيء كما كان):

```powershell
$exe = "C:\Users\saeed\OneDrive\مشاريع برمجية\31- ResourceLens\.claude\worktrees\agent-a775ee98f924df0a3\publish\ResourceLens.exe"
$env:RESOURCELENS_DATADIR = "$env:TEMP\rl-admin-test"; New-Item -ItemType Directory -Force $env:RESOURCELENS_DATADIR | Out-Null
(Start-Process $exe -ArgumentList '--selftest-admin','--test-service=wmiApSrv' -Wait -PassThru).ExitCode
Get-Content "$env:TEMP\resourcelens-selftest-admin.txt"
Remove-Item -Recurse -Force $env:RESOURCELENS_DATADIR
```

المتوقع: `0` و`RESULT OK`، ومجموعة `phase 5 helper operations (elevated): ok`. ما يفعله (ويعيده): نوع بدء `wmiApSrv` يُغيَّر إلى يدوي ثم تلقائي مؤجل ثم تلقائي ثم معطّل ثم يدوي، ثم يُعاد كما كان بالتأجيل نفسه (في `finally`)؛ قاعدتا حظر لـ `finger.exe` (أو `tracert`/`pathping` إن كان محظوراً) ثم إزالتهما؛ قيمة وهمية `ResourceLensTest-<guid>` تحت `HKLM\…\Run` واختصار وهمي في مجلد بدء التشغيل لكل المستخدمين (يشيران إلى برنامج غير موجود) يُبدَّلان ثم يُحذفان مع قيم `StartupApproved`؛ اتصال loopback يفتحه الاختبار نفسه ثم يقطعه؛ ورفض قطع اتصال خدمة. بدون `--test-service` يُتخطّى نوع البدء فقط.

### 5. القرارات والقواعد (للمراجعة)

- **قاعدة ملكية الاتصال (ت5.9):** يُقطع الاتصال فقط إن كان (1) المساعد يعمل بحساب مستخدم سطح المكتب (`ElevatedHelper.IsDesktopUser`، وإلا 16: موافقة UAC بكلمة مرور مسؤول آخر لا تقطع اتصالات أي من الحسابين)، و(2) الصف موجوداً الآن في جدول TCP لـ IPv4 بالعناوين والمنافذ والـ PID نفسها وليس مستمعاً (وإلا 14)، و(3) **SID مستخدم رمز العملية المالكة يساوي SID المساعد**، وجلستها جلسة المساعد وليست 0 (وإلا 13). فالخدمات وعمليات النظام وعمليات مستخدم آخر مرفوضة مهما كان اسمها. التطبيق غير المرفوع يطبّق القاعدة نفسها (SID وجلسة) ليقرر أي صف يعرض الإجراء. IPv6 غير ممكن (`SetTcpEntry` لـ IPv4 فقط).
- **نوع البدء (ت5.6) — أضيق مما في `ARCHITECTURE.md` قبل البناء:** التصميم كان يمنع `disabled` فقط للخدمات المحمية. بُني: **لا أي تغيير** لخدمة لا يوقفها ResourceLens (محمية، أساسية، أمنية أو منتج أمني مسجَّل، تحديث/نسخ احتياطي/وقت، مضيف غير مُتحقَّق منه أو حرج، لا تقبل الإيقاف)، لأن «يدوي» أو «مؤجل» لـ `RpcSs` مثلاً يكسر الإقلاع كالتعطيل. القوائم نفسها دون توسيع (س21). خدمات الوصول عن بُعد: لا تُجعل تبدأ أسهل، ويبقى جعلها يدوية أو معطّلة ممكناً. على هذا الجهاز: 210 من 297 خدمة يُعرض لها التغيير بلا رفع.
- **`startupSet` لا `sys.startupSet`:** أُبقي الاسم القديم (الواجهة و`--check` السابق يستعملانه) ووُجِّه إلى المساعد لمصادر HKLM؛ انحراف تسمية عن جدول `ARCHITECTURE.md` القسم 16 (حُدِّث الجدول).
- **مكان مفتاح DNS:** في «إعدادات الشبكة» بصفحة الشبكة لا في صفحة «الإعدادات»، لأن بطاقة الخصوصية في `ui/safety.js` تعدّلها المرحلة 7؛ الإعداد نفسه في `AppSettings` (يُحفظ مع الإعدادات العامة).
- **نوع البدء في الصف:** نص وزر «تغيير» يفتح قائمة بالأنواع المسموحة، بدل `<select>` في `DESIGN.md` القسم 9، لأن تصدير CSV يحذف عناصر الإدخال فتضيع القيمة. وتبويب ثالث «المحذوفة» للاسترجاع (س16).
- **ما بقي على حاله:** لا حذف لعناصر «كل المستخدمين» (تعطيل فقط)؛ لا تعديل للمهام المجدولة؛ لا حذف خدمة ولا تغيير لمسارها أو حسابها.

### 6. مشكلات واجهتها المرحلة

- أول worktree كان على `d87d87f` (قبل `87fea97`)؛ توقفتُ وأبلغت، ثم أُعيد إنشاؤه على `87fea97`.
- `sys.serviceDependents` فشل لـ `RpcSs` في أول `--check`: `OpenServiceW(SERVICE_ENUMERATE_DEPENDENTS)` مرفوض للمستخدم. صار يُحسب من `DependOnService` في السجل (متعدّياً)، وأُضيف فحص في `--selftest`.
- أول `--check` تزامن مع `--check` لوكيل المرحلة 7 على الجهاز نفسه: فشلت فحوص عرض الثانية وأربع صور بمهلة (لا تخص هذه المرحلة؛ تسبق أجزاءها في التقرير). أُعيد التشغيل بعد انتهاء الآخر.

---

## 2026-12-11 — إصلاح تشغيل المثبِّت للتطبيق، ونشر 1.5.0

**الإصلاح** (`ba55748`): ‏`Installer.Launch` في `setup/Installer.cs`. إذا كان المثبِّت مرفوعاً (`WindowsPrincipal.IsInRole(Administrator)`، وهو صحيح فقط مع رمز مرفوع) وكان explorer يعمل، يطلب من `explorer.exe` تشغيل التطبيق، فيعمل بصلاحية المستخدم العادية. وإلا يشغّله مباشرة كما كان. التطبيق لا يعتمد على مجلد العمل (`CurrentDirectory` غير مستخدم إلا في `Sandbox.cs` بقيمة `AppContext.BaseDirectory`).

**التحقق:**
- أن `explorer.exe "<exe>"` يشغّل التطبيق بصلاحية عادية: تحقّق اليوم مرتين (سطر الأوامر مقروء من Medium، والأب explorer).
- مسار المثبِّت المرفوع من أوله لآخره: **غير مُتحقَّق**، لأنه يحتاج نافذة مرفوعة وطلب UAC يوافق عليه المستخدم بنفسه.
- تشغيل المثبِّت `--silent` من بيئة الأوامر هنا لم يُجرَّب عمداً: تلك البيئة داخل حزمة MSIX، فكتابتها في `%LOCALAPPDATA%` تُحوَّل إلى مجلد الحزمة.

**فحوص البناء النهائي** (`1.5.0+ba55748`، مجلد بيانات اختبار):
- `--check`: ‏355 ok، 0 FAIL.
- `--selftest`: ‏RESULT OK.
- SHA-256 لملف `ResourceLens-Setup.exe`: `AFD4758E8F3CE32DD45BC979440CFE620A93DBBF45C2A42A953502880AD2035E`.

**فشل عارض في `--check`:** من 4 تشغيلات على نفس كود التطبيق، فشل تشغيل واحد (الأول بعد البناء مباشرة) بـ 3 FAIL:
- `history.recent` وجد النافذة غير ظاهرة (`"window":false`).
- بعدها `CoreWebView2 ... disposed` عند `AppCheck.cs:176`.

أي أن النافذة الرئيسية أُغلقت أثناء الفحص. التشغيلات الثلاثة الأخرى: 355 ok، 0 FAIL. السبب **غير مُتحقَّق**، ويُفحص في 1.6.0.

---

## 2026-12-11 — التحقق من البناء المُصلَح بعد تثبيته

النسخة المثبتة: `1.5.0+a2dcb14` (بُنيت من شجرة العمل قبل commit الإصلاح `8cda7f9`، فتحمل الإصلاحين).

| البند | النتيجة | الدليل |
|---|---|---|
| بطاقتا «التنبيهات» و«التشغيل مع ويندوز» | نجح | النافذة مكبَّرة بعمودين: مفتاح «تفعيل التنبيهات» في صفه فوق شريط الذاكرة، ومفتاح «تشغيل تلقائي مع بدء التشغيل» في صفه، ومفتاح «وضع الكفاءة» في صفه، بلا ظلال باهتة. بعد إطفاء «تفعيل التنبيهات» وإعادته (إعادتا رسم للصفحة) بقيت كل المفاتيح في مواضعها، ولم يظهر شريط «تغييرات غير محفوظة» |
| أيقونة الدرج الحية وبطاقة التمرير (كان **غير مُتحقَّق**) | نجح | موضع الأيقونة من `Shell_NotifyIconGetRect` (‏uID 1). المرور عليها أظهر البطاقة بقيم حية (المعالج، الذاكرة 9.7/12.7 GB، كرت الشاشة، القرص، الشبكة، الحرارة، أعلى 3 برامج)، وأُغلقت بعد إبعاد المؤشر. الأيقونة نفسها تعرض حمل المعالج رقماً («10») في قائمة الأيقونات المخفية |

**ملاحظة: التطبيق بعد التثبيت كان يعمل بصلاحيات مرفوعة.** سطر أوامره غير مقروء من بيئة بمستوى Medium، وأداة التحكم لم تستطع النقر فيه (UIPI). المثبِّت `asInvoker`، فهو لا يُرفع وحده. لكن إذا شُغِّل من نافذة مرفوعة فإنه يشغّل التطبيق بعد التثبيت (`Installer.Launch`، ‏`UseShellExecute`) بنفس الصلاحية. حدث هذا في التثبيتين اليوم. أُغلق التطبيق بـ `--exit` وأُعيد تشغيله عبر `explorer.exe` بصلاحية عادية للاختبار.

---

## 2026-12-11 — إصلاح ملاحظتي الاختبار اليدوي

| الملاحظة | السبب | الإصلاح |
|---|---|---|
| عمود «العملية» في CSV جدول العمليات يحمل `› — Claude 14 — claude.exe — تفاصيل` | `scrapeTable` في `ui/export.js` أخذ `innerText` للخلية كاملة، بأزرارها وشارة العدد وحرف الأيقونة | `cellText()` يأخذ نسخة من الخلية بلا أزرار ولا مدخلات ولا صور ولا `.caret` و`.cnt` و`.ph`، ويضعها خارج الشاشة داخل جدول بنفس الأصناف حتى يبقى الفاصل بين الاسم وسطره الثاني. الخلايا التي ليس فيها شيء من ذلك تُقرأ كما كانت |
| مفاتيح العمود الأيسر في الإعدادات تُرسم تحت عناوينها بصف أو صفين | الصفحة كانت `columns: 2 420px` (CSS multi-column)؛ بعد إعادة الرسم رسم WebView2 بعض المفاتيح في غير مواضعها | `layoutSettings()` في `ui/app.js` يضع البطاقات في عمودين حقيقيين (`.set-col`) بالترتيب نفسه: الأول يأخذ من الأعلى حتى نصف الارتفاع تقريباً، والباقي للثاني. بطاقة «تخصيص الواجهة» وشريط الحفظ يبقيان بعرض الصفحة. عمود واحد تحت 854 px أو عند `max-width: 980px` كما كان، ويُعاد الترتيب عند تغيير حجم النافذة |

**التحقق** (مجلد بيانات اختبار من `rl-baseline-data`):
- البناء: 0 أخطاء، 0 تحذيرات؛ التطبيق 50.1 MB، ملف التثبيت 20.6 MB (v1.5.0).
- `--check`: 355 ok، 0 FAIL، `errors: []`، 29 مخططاً. فيه فحصان جديدان: `csv processes: name column without the row's buttons` (لا «تفاصيل» ولا `›` في عمود الاسم) و`settings: every switch inside its row` (منتصف كل مفتاح داخل صفه، وعمودان حين يتسع العرض). كلاهما ok.
- `--selftest`: RESULT OK (قبل إضافة الفحصين؛ الإضافة في ملفات الفحص فقط).
- صورة جديدة من الفحص `check-settings-alerts.png` بعد إعادة رسم الصفحة والتمرير إلى بطاقة التنبيهات: مفتاح «تفعيل التنبيهات» في صفه. أما الرسم في نافذتك على جهازك فهو **غير مُتحقَّق** حتى تثبّت البناء الجديد.

---

## 2026-12-11 — اختبار يدوي للنسخة 1.5.0 المثبتة

النسخة: `ResourceLens.exe` المثبت، `ProductVersion 1.5.0+4d67ff0`، على بيانات المستخدم الحقيقية. نُفِّذ بالتحكم في الشاشة ومن PowerShell.

| # | البند | النتيجة | الدليل |
|---|---|---|---|
| 1 | إزالة مهمة البدء القديمة عند التثبيت | نجح | `schtasks /query /tn \ResourceLens`: غير موجودة. مفتاح `HKCU\...\Run` = `"...\ResourceLens.exe" --background`. `elevated.log`: `autostart.unregister -> 0`. نسخة احتياطية `history.backup-v4-*.db` (186 MB) قبل ترحيل المخطط |
| 2 | الإيقاف المؤقت لـ Notepad ثم إغلاق ResourceLens | نجح | قبل `--exit`: 68 خيطاً، 68 موقوفاً. بعده: 68 خيطاً، 0 موقوف. الشريط الأصفر وزر «استئناف الكل» ظهرا قبل الإغلاق |
| 3 | السحب لاختيار نافذة | نجح | الإفلات على Notepad فتح حوار «نوافذ العملية» لـ `Notepad.exe` بالـ PID الصحيح. «تصغير»: `IsIconic = True`، و«إظهار» أعادها. الإفلات على نافذة Claude أظهر `claude.exe` (صحيح: هي النافذة تحت المؤشر) |
| 4 | إعادة تشغيل Explorer | نجح، ببطء | explorer القديم (PID 28984) بقي ~30 ث بعد الطلب ثم انتهى، وظهر جديد (PID 32700) بعد ~35 ث. الرسالة: عاد عبر Restart Manager بعد إنهاء النسخة القديمة. شريط المهام عاد |
| 5 | أيقونة الدرج الحية وبطاقة التمرير | **غير مُتحقَّق** | الأيقونة مسجَّلة (`NotifyIconSettings` للمسار المثبت) لكنها في قائمة الأيقونات المخفية، وتلك القائمة لا تظهر في لقطات الشاشة. لم أغيّر إعداد إظهارها في شريط المهام |
| 6 | الودجت: ظهور وسحب وحفظ الموضع | نجح | ظهر بقيم حية (CPU/GPU/RAM/NET)، سُحب إلى (2065,489)، وبعد `--exit` وإعادة التشغيل عاد إلى (2065,489) بنفس الحجم |
| 7 | اختصار إظهار النافذة | نجح | سُجِّل `Ctrl+Alt+Shift+F9` («التركيبة متاحة»)، أُغلقت النافذة إلى الدرج، والضغط من Notepad أظهرها. أداة التحكم رفضت الضغطة أولاً لأن التركيبة «محجوزة على مستوى النظام»، وهذا دليل إضافي على التسجيل |
| 8 | CSV في Excel بالعربية | نجح، مع ملاحظة | ملف العمليات: BOM و CRLF، 102 سطر، والعربية سليمة في Excel. ملف التقويم: 132 سطراً تبدأ من 2026-11-12. **ملاحظة:** عمود «العملية» في جدول العمليات يحمل نص عناصر الواجهة: `› — Claude 14 — claude.exe — تفاصيل` بدل الاسم وحده (`scrapeTable` في `ui/export.js` يأخذ `innerText` للخلية كاملة) |
| 9 | صفحة السجل تعرض البيانات القديمة | نجح | التقويم يعرض 30 يوماً بنقاط التنبيهات، و«حسب الساعة» يمتد من 11/12 إلى اليوم. عرض «مباشر» يقول «منذ فتح النافذة» كما قُرِّر في س24 |

ملاحظات أخرى ظهرت أثناء الاختبار:
- **مفاتيح في غير موضعها في العمود الأيسر من الإعدادات:** مفتاح «تفعيل التنبيهات» يُرسم تحت صف «تنبيه عندما تتجاوز الحرارة» فوق النص `70°C`، ومفتاح بطاقة «التشغيل مع ويندوز» يُرسم أسفل البطاقة ومعه ظل مفتاح باهت. بقي كذلك بعد الانتظار والتنقل بين الصفحات. هل هو موجود في 1.4.2؟ **غير مُتحقَّق**.
- أول ضغطة على CSV في تبويب التقويم لم تفتح حوار الحفظ، والثانية (بعد فتح الصفحة من جديد) فتحته. لم يتكرر، والسبب **غير مُتحقَّق**.
- بيئة الاختبار: PowerShell في تطبيق Claude يعمل داخل حزمة MSIX، فيرى `%LOCALAPPDATA%\ResourceLens\settings.json` نسخةً افتراضية قديمة (`Packages\Claude_*\LocalCache`). لذلك تحقّقت من حفظ الإعدادات بسلوك التطبيق بعد إعادة تشغيله، لا بقراءة الملف، وشُغِّل التطبيق في آخر الاختبار عبر `explorer.exe` ليكون خارج تلك البيئة.
- أُعيدت الإعدادات بعد الاختبار: الودجت مطفأ، والاختصار ممسوح. نافذة Notepad بقيت مفتوحة (فيها ملفات المستخدم).

---

## 2026-12-11 — متابعة المرحلة 3: قرار س24، وتصدير CSV لصفحة السجل

> الفرع `worktree-agent-ab55554752cd135e4` بعد `git merge --ff-only 65d89d1` (دمج المنسّق للمرحلتين 3 و4). الكود: `9eae396` (قاعدة س24)، `8308d9e` (الوسم، صف الإعدادات، مُصدِّر CSV، فحوص `--check`)؛ الوثائق في الـ commit التالي. رقم الإصدار و`CHANGELOG.md` لم يُمَسّا. كل تشغيل على نسخة جديدة من `%TEMP%\rl-baseline-data` في `%TEMP%\rl-p3b-*` مع `RESOURCELENS_DATADIR`، وحُذفت بعد القراءة.

**ما تغيّر**
- **س24:** عيّنات الثانية تعمل فقط والنافذة الرئيسية ظاهرة. `MainForm` يبلّغ `MainWindowPresence` عند الظهور والإخفاء والتصغير والإغلاق، والقاعدة `HistoryConfig.ShouldRun(recent, always, windowShown)`. خيار «احتفظ دائماً بآخر 10 دقائق (عيّنة كل ثانية)» في الإعدادات ← بطاقة «البيانات»، مغلق افتراضياً، يُحفظ في `history.json` ويُطبَّق فوراً (`history.setRecent {always}`). السطر فوق رسوم العرض الحي: «منذ فتح النافذة (الساعة)» / «since the window was opened (time)»، أو «محفوظة دائماً، حتى والنافذة مغلقة». `history.recent` يرجع أيضاً `enabled` و`always` و`window` و`startedAt`.
- **CSV:** `CSV_EXPORTERS.history` (يُسجَّل في `ON_INIT` لأن `export.js` يُحمَّل بعد `history.js`) يصدّر ما يعرضه التبويب: `history-live` (الوقت وأعمدة الثانية العشرة)، `history-calendar-<metric>` (صف لكل يوم بالمتوسط والذروة والمدة وأعداد التنبيهات وأحداث الشبكة والقواعد، وصف لكل ساعة فيها قيمة)، `history-watch` (سلسلة البرنامج المفتوح) أو `history-watch-list` (القائمة إن لم يُفتح برنامج). يمر بفحص `CsvExport.Parse` نفسه.

**الأوامر والنتائج**
1. `build-setup.ps1`: رمز الخروج 0، رموز التحذير `MSB3277` وحده.
2. `--selftest`: `RESULT OK`؛ «history (phase 3)» صارت **77 فحصاً** (+7: القاعدة لكل حالة، `always` مغلق افتراضياً، `RunningSince` وإعادة البدء فارغاً من لحظة لاحقة).
3. `--check` على البناء الأخير: رمز الخروج 0 في 283 ثانية؛ 363 سطراً، 353 `ok`، **0 `FAIL`**؛ `ui: {"errors":[],"charts":29,…}`؛ `schema: v4 -> v5` (نسخة 894 ms). الأسطر الجديدة:
   - `history.setRecent` يرفض الطلب الفارغ و`always` غير المنطقية، و`history.recent` يذكر القاعدة.
   - `1-second view labelled 'since the window was opened'`.
   - `csv history live` و`calendar` و`watch`: الاسم الصحيح، والعناوين، وصفوف لا تزيد على العناوين، وزر CSV ظاهر.
   - `window rule: ok (1-second buffer stops when the window is minimised, runs minimised with "always", starts again empty when restored)`: الفحص يصغّر نافذته فعلاً ثم يعيدها.
   - `Settings has 'always keep the last 10 minutes', off by default`.

   وفي تشغيل سابق بـ `--shots` (0 FAIL، 332 ثانية) راجعتُ لقطة العرض الحي: السطر يبدأ بـ «منذ فتح النافذة (5:33:07 ص)».
4. **قياس الخلفية والنافذة مغلقة** (الطريقة نفسها: البناءان معاً بـ `--background` كلٌّ على نسخة جديدة، تسخين 200 ث، نافذة 300 ث، `--exit`؛ جولتان). المقارنة مع بناء ما قبل التغيير **`65d89d1`** (عرض الثانية يعمل دائماً) مبنياً من `git archive` في الجلسة نفسها:

| | `65d89d1` ج1 | **جديد ج1** | `65d89d1` ج2 | **جديد ج2** |
|---|---|---|---|---|
| مدة النافذة | 307.8 ث | 307.8 ث | 307.6 ث | 307.6 ث |
| وقت المعالج | 2,156 ms | **1,438 ms** | 1,984 ms | **1,391 ms** |
| نسبة نواة واحدة | 0.701% | **0.467%** | 0.645% | **0.452%** |
| نسبة الجهاز (16) | 0.0438% | **0.0292%** | 0.0403% | **0.0283%** |
| Private working set | 20.0–33.4 MB | 20.4–32.8 MB | 21.6–32.4 MB | 21.0–31.9 MB |
| Working set | 60.8–96.1 | 61.4–94.9 | 62.8–91.8 | 62.6–91.1 |
| Private bytes | 38.5–43.8 | 39.9–42.8 | 39.0–44.6 | 38.1–44.0 |
| الخيوط / المقابض | 15 / 631 | 15 / 635 | 15 / 633 | 15 / 633 |

   **الخلاصة:** والنافذة مغلقة نزل البناء الجديد نحو **0.21% من نواة** عن `65d89d1`، إلى **0.45–0.47% من نواة (≈ 0.029% من الجهاز)**. هذا في نطاق ما قيس للبناءات بلا عرض الثانية: `53608cc` بين 0.38% و0.44% في جلسة 2026-12-10، والبناء نفسه وعرض الثانية مطفأ 0.447%. الفرق المتبقي عن 0.35–0.41% (المرحلتان 0 و4) صغير ويقع داخل تباين الجلسات؛ لم يُقَس `53608cc` في هذه الجلسة. الذاكرة في المدى نفسه. كل المثيلات خرجت بـ `--exit`.

**غير مُتحقَّق:** الإخفاء إلى الدرج بزر الإغلاق على الجهاز الحقيقي. `--check` يختبر التصغير فقط، والإغلاق مُغطّى بـ `OnFormClosed` بالكود لا بالتجربة. حفظ ملف CSV فعلياً من حوار الحفظ لصفحة السجل لم يُجرَّب، لأنه حوار أصلي؛ `--check` يتحقق من الجدول الذي يُرسَل.

## 2026-12-10 — المرحلة 3: التاريخ والتحليل

> الفرع `worktree-agent-ab55554752cd135e4` على `53608cc`. الكود: `e1c268c` (أعمدة البطارية والمخطط 5)، `23fdcf8` (وحدة `history`)، `da2b5bd` (الصفحة والواجهة)، `0b2fd76` (الفحوص)، `9cca68d` (البطارية في الشريط)، `48e2a63` (ألوان التقويم)، `6c2e809` (وسيلة الإيضاح)؛ الوثائق في `b2f3061` والـ commit الأخير. لم يُرفع شيء ولم يُدمج، ولم يُغيَّر رقم الإصدار ولا `CHANGELOG.md`. لا تبعية جديدة ولا اتصال شبكي ولا رفع صلاحيات. لم يُنسخ شيء من Argus. **المخطط تغيّر: `user_version` 4 ← 5** (إضافة فقط).
> كل تشغيل على نسخة جديدة من `%TEMP%\rl-baseline-data` (بلا `rules.json` و`network.json` و`counters.json`) في `%TEMP%\rl-p3-*` مع `RESOURCELENS_DATADIR`، وحُذفت بعد القراءة. `%LOCALAPPDATA%\ResourceLens` والنسخة المثبتة لم تُمَسّا.

### 1. ما بُني (وأين)

| البند | ما بُني | الملفات |
|---|---|---|
| م3.1 عرض الثانية | حلقة في الذاكرة فقط: 600 ثانية × 10 مقاييس للنظام (المعالج، الذاكرة GB و%، GPU، قراءة/كتابة القرص، استقبال/إرسال الشبكة، حرارة المعالج والـ GPU)، **52,800 بايت** حمولة تُحجز مرة واحدة. مؤقت خاص كل ثانية واستعلام PDH خاص (لا يمس عينة المسجِّل)؛ الحرارة من آخر قراءة للحساسات بلا إيقاظها. تبويب «مباشر · كل ثانية» بخمسة رسوم تتحدّث كل ثانية مع خطوط العتبة، وشارة «في الذاكرة فقط — يُمحى بعد 10 دقائق»، وزر تشغيل/إيقاف؛ وزر «مباشر · 1 ث» في `#spanSeg` يفتحه | `HistoryRecent.cs`، `ModHistory.cs`، `SensorHub.cs` (`Peek`)، `ui/history.js` |
| م3.2 التقويم | `history.calendar {days 1–60, metric}`: 6 مقاييس، متوسط موزون وذروة ومدة لكل يوم محلي و24 ساعة، وعدد الأحداث من `events`/`network_events`/`rules_events`. رسم `calendar` + `heatmap` لـ 30 يوماً، وخريطة «حسب الساعة»؛ النقر على يوم أو ساعة يفتحها في «نظرة عامة» | `HistoryCalendar.cs`، `ui/history.js` |
| م3.3 مراقبة طويلة المدى | حتى 10 برامج بالاسم؛ `history_watch` و`history_watch_data` و`history_meta` في `features.db`؛ صف لكل عينة لكل برنامج يعمل (أثناء التسجيل فقط)؛ خارج `RetentionDays`؛ حد 50 MB معاً: دمج الأقدم إلى دقيقة يوماً بيوم ثم حذف الأقدم. تبويب «برامج تحت المراقبة» (إضافة باقتراحات، عرض، إيقاف/استئناف، حذف بتأكيد) وعنصر «مراقبة طويلة المدى» في قائمة العملية | `HistoryWatch.cs`، `ModHistory.cs`، `Features.cs` و`Collector.cs` (`FeatureProc.IoR/IoW/Gpu`)، `ui/history.js` |
| م3.4 البطارية | `GetSystemPowerStatus` + `CallNtPowerInformation(SystemBatteryState)` (موثقتان، بلا تبعية)؛ لا شيء على جهاز بلا بطارية. أعمدة `sys`: `batt_pct` و`batt_state` و`batt_rate` (المخطط 5)، في `Insert` و`Rollup` و`SystemSeries` وتصدير CSV النظام وJSON. سطر في شريط «نظرة عامة» ورسم «البطارية» | `Battery.cs`، `Store.cs`، `StoreBackup.cs`، `Queries.cs`، `Exporter.cs`، `Collector.cs`، `ui/history.js` |
| م3.5 العتبات | تعريف واحد `src/Thresholds.cs`: الأحمر = عتبة التنبيه، الأصفر دونها بـ 15 (المعالج/GPU) و10 (الذاكرة) و15 (الحرارة). تستعمله الشاشة العائمة، والصفحة عبر `history.thresholds` ← `ui/thresholds.js` (`levelOf`، `levelClass`): بطاقات KPI، أرقام الحرارة، عمود ذروة المعالج، خطوط العتبة، تلميح التقويم. الجدول في `DESIGN.md` القسم 7 | `Thresholds.cs`، `OverlayWindow.cs`، `ui/thresholds.js`، `ui/app.js` (سطران) |
| الفحوص | `--check`: كل دوال `history.*` ورفض المعاملات الخاطئة، تسجيل برنامج مراقَب ثم لا صفوف أثناء إيقاف التسجيل، حد العشرة، البطارية في CSV والشريط والرسم، فتح يوم من التقويم. `--selftest`: مجموعة «history (phase 3)» بـ 70 فحصاً واختبار ترقية v4←v5. `--bench`: سطرا «1-second history tick» و«battery read» | `AppCheckHistory.cs`، `AppCheck.cs`، `SelfTestHistory.cs`، `SelfTestSafety.cs`، `SelfTest.cs` |

### 2. معايير الإنجاز: الأوامر والنتائج

1. **البناء** — `powershell -ExecutionPolicy Bypass -File build-setup.ps1`: رمز الخروج 0 في 34 ثانية؛ رموز التحذير في المخرجات: `MSB3277` وحده؛ 0 أخطاء. `publish\ResourceLens.exe` ‏52,169,402 بايت (المرحلة 2: 51,604,154)، `dist\ResourceLens-Setup.exe` ‏21,432,832.
2. **`--check`** — `$env:RESOURCELENS_DATADIR=<نسخة جديدة>; publish\ResourceLens.exe --check=<مجلد مؤقت>\report.txt`: على البناء الأخير (`6c2e809`) مع `--shots`: رمز الخروج 0 في 264 ثانية؛ 292 سطراً، 284 `ok`، **0 `FAIL`**؛ `ui: {"errors":[],"charts":29,…}` (الرسوم الجديدة: `ch-batt` و`hs-l-cpu/mem/disk/net/temp`)؛ `schema: v4 -> v5, backup history.backup-v4-….db (161447936 bytes, 909 ms)`. (تشغيلان سابقان على `9cca68d` و`48e2a63`: النتيجة نفسها، 220 و214 ثانية، 913 و933 ms.) راجعتُ لقطات `check-history-live.png` و`check-history-calendar.png` و`check-history-watch.png` و`check-overview.png`؛ ومنها إصلاح واحد: وسيلة إيضاح الرسوم كانت فوق تسميات محور الوقت (`6c2e809`). التقويم على نسخة البيانات: 18 يوماً فيها بيانات، **زمن الاستعلام 16–20 ms** للمقاييس الستة. `paused 17 s: ok (no row added to sys/proc/inst/events; …)` و`paused 17 s, watch: ok (no watch row added; the 1-second buffer, memory only, kept going: 18 -> 35)`. `history.recent: ok (60 one-second samples, 52800 bytes held)`. رفض: `since` سالب/نص/كسر، `setRecent` بغير منطقية، مقياس مجهول أو بنوع خاطئ، 0 و61 يوماً، اسم بمسار أو فارغ أو رقم أو 129 حرفاً، `id` نصي أو 0، `active` مفقودة، 5 نقاط، البرنامج الحادي عشر. `leave the app: ok` بـ 18 محاولة. مجلد المخرجات حُذف بعد القراءة. `--selftest` و`--bench` والقياس والترقية على بناء `48e2a63` (الفرق عن الأخير سطور JavaScript لرسوم الصفحة فقط، لا تعمل والنافذة مغلقة).
3. **`--selftest`** — `publish\ResourceLens.exe --selftest` (مع `RESOURCELENS_DATADIR` خاص): رمز 0 في 14 ثانية، `RESULT OK`. المجموعات: `inputs` 55، `pause` 18، `elevated helper` 150، `schema backup` **45** (كانت 41: أُضيف اختبار v4←v5؛ `1196 KB backup + migration in 24 ms; v4 -> v5 with backup in 19 ms (20000 rows)`)، `process management` 95، و**`history (phase 3)` 70**: `ring: 51.6 KB payload, 52.2 KB allocated once; 1-second tick 3.28 ms; this PC: battery 80% state 1; watch rows: 64.0 bytes each at 5 s (estimate; file pages 39.8 bytes/row); cap 1440 KB: 4320 -> 1350 KB by merging 47520 rows in 88 ms; cap 64 KB: dropped 5459 rows -> 60 KB; calendar of 864 rows in 8 ms`. ومنها: دمج البطارية (متوسط موزون 77.7083 و75.9167، ودقيقة مختلطة ← الحالة 0)، ودمج ملف بلا أعمدة البطارية، وحالات `Battery.From` (بلا بطارية 128/255، سعة نسبية، قدرة مجهولة)، والتقويم في منطقة +5:30، وحفظ مجاميع القرص والشبكة عند دمج المراقبة.
4. **الكلفة** — `publish\ResourceLens.exe --bench`: `1-second history tick wall 1.37 ms cpu 1.56 ms alloc 5.5 KB`؛ `battery read wall 0.01 ms`؛ (للمقارنة في التشغيل نفسه: `process scan 4.50 ms`، `pdh gpu engines 0.22 ms`). قياس الخلفية: سكربت يشغّل بناء `53608cc` (من `git archive` في `%TEMP%`، مبني بالأمر نفسه) والبناء الجديد **معاً** بـ `--background`، كلٌّ على نسخة جديدة من البيانات، تسخين 200 ثانية ثم نافذة 300 ثانية بإحدى عشرة قراءة كل 30 ثانية، ثم `--exit` لكلٍّ بمجلد بياناته. جولتان بالإعداد الافتراضي، وجولة ثالثة والبناء الجديد **وعرض الثانية مطفأ** (`history.json`: `{"recent": false}`) لعزل كلفته. (وكيل آخر كان يشغّل قياساته على الجهاز في الوقت نفسه؛ البناءان في كل جولة تحت الظروف نفسها.)

| | `53608cc` ج1 | **جديد ج1** | `53608cc` ج2 | **جديد ج2** | `53608cc` ج3 | جديد ج3 (الثانية مطفأة) |
|---|---|---|---|---|---|---|
| مدة النافذة | 308.3 ث | 308.3 ث | 307.9 ث | 307.9 ث | 307.5 ث | 307.5 ث |
| وقت المعالج | 1,250 ms | **1,984 ms** | 1,172 ms | **2,000 ms** | 1,344 ms | 1,375 ms |
| نسبة نواة واحدة | 0.405% | **0.644%** | 0.381% | **0.650%** | 0.437% | 0.447% |
| نسبة الجهاز (16) | 0.0253% | **0.0402%** | 0.0238% | **0.0406%** | 0.0273% | 0.0279% |
| Private working set | 20.1–31.4 MB | 22.3–32.9 MB | 19.1–27.0 MB | 21.5–29.2 MB | 18.8–30.6 MB | 19.9–32.6 MB |
| Working set | 59.8–85.7 | 63.1–94.0 | 62.5–84.3 | 63.3–94.1 | 58.6–84.4 | 59.8–92.1 |
| Private bytes | 34.9–39.6 | 36.9–40.7 | 34.7–39.5 | 36.0–40.7 | 34.5–39.6 | 35.9–40.3 |
| الخيوط / المقابض | 15 / 577 | 16 / 631 | 12 / 563 | 14 / 622 | 12 / 565 | 13 / 617 |

   **الخلاصة:** بالإعداد الافتراضي تزيد المرحلة 3 نحو **0.25% من نواة واحدة (≈ 0.016% من الجهاز)**: من نحو 0.39% إلى نحو 0.65% من نواة (0.040% من الجهاز). **الزيادة كلها من عرض الثانية**: حين يُطفأ يطابق البناء الجديد `53608cc` (0.447% مقابل 0.437%، داخل التباين 0.32–0.44%). الزيادة المقاسة (نحو 2.6 ms معالج في الثانية) أكبر من `--bench` (‏1.56 ms للدورة) لأن القياس يشمل إيقاظ المؤقت والخيط كل ثانية. الذاكرة: private working set أعلى بنحو 1–2 MB (الحلقة 52 KB وحدها؛ الباقي استعلام PDH ثانٍ وكود الوحدة)، وما زال قريباً من نطاق خط الأساس (19–29 MB) بأعلى 32.9 MB. المثيلات كلها خرجت بـ `--exit`. **قرار للمستخدم** في القسم 5.
5. **الترقية** — سكربت ينسخ بيانات خط الأساس إلى مجلد جديد، يختمها بأداة القراءة (`user_version` 0 = ملف 1.4.2، أو 4)، يشغّل البناء الجديد `--background --startup-trace=<ملف>` 25 ثانية ثم `--exit`، ثم يقرأ الأعداد وأسماء الأعمدة بالأداة للقراءة فقط ويقارن `settings.json`:

| | من 1.4.2 (`user_version` 0) | من v4 |
|---|---|---|
| `user_version` قبل ← بعد | 0 ← **5** | 4 ← **5** |
| `quick_check` بعد | ok | ok |
| أعمدة `sys` | 30 ← 33 (`batt_pct,batt_state,batt_rate`) | 30 ← 33 |
| الصفوف قبل ← بعد | `sys` 36,510 ← 36,515؛ `proc` 992,406 ← 992,530؛ `iproc` 1,614,717 ← 1,614,919؛ `inst` 6,472 ← 6,507؛ `names` 448، `strings` 402، `events` 48 كما هي | `sys` 36,510 ← 36,515؛ `proc` 992,406 ← 992,532؛ `iproc` 1,614,717 ← 1,614,925؛ `inst` 6,472 ← 6,502؛ البقية كما هي |
| النسخة الاحتياطية | `history.backup-v4-….db` ‏161,447,936 بايت؛ `quick_check` ok؛ `user_version` 0؛ 30 عموداً؛ الأعداد مطابقة لما قبل | ‏161,447,936 بايت؛ ok؛ `user_version` 4؛ 30 عموداً؛ الأعداد مطابقة |
| زمن النسخة | 1,270 ms (`errors.log`)؛ في `StartupTrace` من `db check` 908 إلى `db backup` 2,185 ms | 1,377 ms (`errors.log`: `migration 13 ms`)؛ `db check` 884 ← `db backup` 2,267 ms |
| زمن الترحيل | 19 ms (بين `db backup` و`db open` في `StartupTrace`) | **13 ms** (`errors.log`) |
| الجاهزية (`ready`) | 2,344 ms | 2,393 ms |
| `settings.json` | 32 ← 36 مفتاحاً؛ القيمة الوحيدة المتغيرة سقوط `autostartElevated`، والمضاف `acpiThermal` و`acpiNotice` و`titleExcludedApps` و`pausedUntil` و`legacyTaskNotice` — كلها من المرحلة 1، لا شيء من المرحلة 3 | مثله |
| ملفات جديدة | `history.backup-v4-….db`، و`errors.log` بسطر الترقية وحده | مثله |

   ملاحظة: النسخة تُسمّى `backup-v4` لملف 1.4.2 لأن رقمه يُستنتج من بنيته (القسم 11 من `ARCHITECTURE.md`). وفي `--check` (‏`schema: v4 -> v5`، 913 ms) نتيجة مماثلة. ملف 1.4.2 صار يأخذ نحو 1.3 ثانية إضافية قبل الجاهزية في أول تشغيل بعد الترقية (المرحلة 2: ختم الرقم فقط، بلا نسخة).
6. **الوثائق** — `TASKS.md` (ت3.1–ت3.8)، `ARCHITECTURE.md` (القسم 14 «مبني»، 6.1، 6.2، 11، 18)، `DESIGN.md` (القسم 7 «كما بُنيت» مع جدول العتبات، والقسم 10).

### 3. غير مُتحقَّق، وخطوات التحقق للمستخدم

| البند | لماذا | الخطوات اليدوية |
|---|---|---|
| **البطارية على البطارية فعلاً** | الجهاز كان موصولاً بالشاحن طوال الاختبارات (الحالة 1)؛ التفريغ والقدرة السالبة مختبرة بحالات اصطناعية في `--selftest` فقط | افصل الشاحن 10 دقائق والتطبيق يعمل؛ في «نظرة عامة» يجب أن يصير السطر «على البطارية · −x W» وأن ينزل رسم «البطارية»؛ صدّر CSV النظام وتأكد أن `battery_state` = 0 لتلك الصفوف |
| هل تلمس قراءة البطارية الـ EC | `CallNtPowerInformation` تقرأ حالة مدير الطاقة؛ لم يُقَس أثرها على استهلاك الطاقة | — (قياس طاقة غير متاح هنا) |
| **الحد 50 MB على بيانات حقيقية** | الدمج والحذف مختبران بحدود صغيرة (1440 KB و64 KB) في `--selftest`؛ بلوغ 50 MB يحتاج أشهراً | — |
| دقة تقدير الحجم | `dbstat` غير متاح في حزمة SQLite، والتقدير 64 بايت/صف مقابل نحو 40 مقاساً من صفحات الملف | — |
| **التقويم بصرياً بلغة إنجليزية وفي الثيم الفاتح** | `--check` رسم الصفحة بالعربية والثيم الداكن | الإعدادات ← اللغة English، ثم «History & analysis» ← «Calendar»؛ ثم الثيم الفاتح |
| المراقبة عبر أيام وتغيّر التوقيت الصيفي | منطق الدلاء مختبر في `--selftest` بمنطقة ثابتة +5:30 فقط | — |
| رسم برنامج مراقَب ببيانات أيام | اللقطة تُظهر التبويب فارغاً (الفحص يحذف برامجه قبل اللقطة)؛ الرسم مختبر بثلاث نقاط فقط | راقب برنامجاً يوماً أو أكثر ثم «عرض» |

### 4. انحرافات عن الوثائق وأسبابها

- **اسم الصفحة «السجل والتحليل»** لا «التقويم»: تضم العرض الحي والتقويم والمراقبة.
- **عرض الثانية تبويب مستقل**، وزر «مباشر · 1 ث» في `#spanSeg` ينقل إليه بدل أن يعيد رسم رسوم «نظرة عامة» (فصل الذاكرة عن السجل المحفوظ؛ PROGRESS 8.12).
- **البطارية سطر في الشريط ورسم مستقل** لا بطاقة KPI سادسة (التفّت إلى صف وحدها في لقطة `--check`)؛ ولا تظليل `markArea` لفترات البطارية.
- **أعمدة البطارية** `batt_pct REAL` و`batt_state INTEGER` (0/1/2) و`batt_rate INTEGER` (mW) بدل `batt_pct INTEGER` و`batt_ac` المقترحين: الحالة الثلاثية تفرّق «يشحن» عن «موصول»، والقدرة متاحة بواجهة موثقة.
- **لا جدول أحداث اليوم** تحت التقويم؛ الأحداث نقطة (حمراء إن كان فيها تنبيه) وأعدادها في التلميح. ولا `aria-label` لكل خلية (canvas).
- **بداية الأسبوع** السبت للعربية والاثنين للإنجليزية، لا من إعداد Windows.
- **حجم المراقبة تقدير** (عدد الصفوف × 64 بايت) لغياب `dbstat`؛ أعلى من الحقيقي، فالحجم الفعلي يبقى تحت 50 MB.
- **عرض الثانية يستمر أثناء إيقاف التسجيل** (لا يكتب شيئاً، كصفحة «الأداء»)؛ صفوف المراقبة تتوقف.
- **عمود ذروة المعالج** صار 80/95 بدل 40/80، والحرارة 75/90 بدل 70/85 (توحيد س12).
- **ترقية ملف 1.4.2 تأخذ الآن نسخة احتياطية كاملة** (نحو 160 MB، نحو ثانية) لأن المخطط يتغير؛ قبلها كان يُختم رقمه فقط.
- اختبار دمج البطارية في `--selftest` على قاعدة اختبار بـ `Rollup` الساكن، لا بتقصير `FullResolutionDays` على نسخة.

### 5. نقاط للمراجعة

- **كلفة عرض الثانية (قرار للمستخدم، س24 أدناه):** مفعّل افتراضياً يرفع الخلفية من نحو 0.39% إلى نحو 0.65% من نواة (0.024% ← 0.040% من الجهاز)، أي فوق رقم README («نحو 0.03%»). البدائل: (أ) يبقى مفعّلاً (فائدته أن آخر 10 دقائق جاهزة عند فتح النافذة بعد حدث)؛ (ب) مطفأ افتراضياً ويشغّله المستخدم من تبويبه (الإعداد موجود ويُحفظ)؛ (ج) يعمل فقط والنافذة مفتوحة (يفقد الماضي)؛ (د) بلا محركات GPU كل ثانية (استعلام PDH لمحركات GPU هو الجزء الأغلى في `--bench`: ‏0.78 ms معالج). لم أغيّر الافتراضي دون قرار.
- الهوامش 15/10/15 ثابتة في الكود؛ س12 «ثابتة في 1.5.0» معتمد مؤقتاً.
- **الملفات المشتركة المعدَّلة** (للدمج مع المرحلة 4): `src/AppCheck.cs`، `src/Collector.cs`، `src/Features.cs`، `src/SensorHub.cs`، `src/OverlayWindow.cs`، `src/Store.cs`، `src/StoreBackup.cs`، `src/Queries.cs`، `src/Exporter.cs`، `src/SelfTest.cs`، `src/SelfTestSafety.cs`، `ui/app.js` (سطران: `tempClass` وعمود `cpuMax`)، `ui/index.html` (وسم CSS، زر التنقل، قسم الصفحة، سكربتان). لم تُعدَّل: `Api.cs`، `AppSettings.cs`، `TrayApp.cs`، `ui/i18n*.js` (النصوص في `Object.assign(I18N…)` داخل `history.js`).
- س22 (زر «امحُ عناوينه السابقة») اقتُرح لصفحة السجل في المرحلة 3 ولم يُبنَ: خارج نطاق التكليف.

### 6. مشكلات واجهتها المرحلة

- انقطاع الجلسة ثلاث مرات (شبكة وحد API)؛ في كل مرة حُفظ العمل الجاري بـ commit ثم استُؤنف.
- `PowerShell .Replace` لم يطبَّق بصمت مرة؛ صارت التعديلات بأداة التحرير أو تُتحقق بـ `Select-String`.
- لا Python على الجهاز: أداة فحص صغيرة بـ C# (‏`Microsoft.Data.Sqlite`، في مجلد مؤقت خارج المستودع) تطبع أعداد الصفوف وأسماء الأعمدة فقط.
- `dbstat` غير مبني في `e_sqlite3`: الحجم بالتقدير، والحد يعيد القياس بعد كل يوم مدموج وكل جولة حذف.
- مفاتيح نصوص خاطئة (`s.mem`، `col.name`) ظهرت مفاتيحَ في الواجهة؛ صُحّحت.
- خطأ مني في أمر الاختبار: `--selftest=<ملف>` و`--bench=<ملف>` ليسا صيغة صحيحة (المفتاح بلا قيمة، والتقرير في `%TEMP%`)، فشُغّل التطبيق مرتين تشغيلاً عادياً على نسخة الاختبار (مع `RESOURCELENS_DATADIR`) وأُنهي بـ `--exit`؛ لا أثر خارج النسخة.
- مجلد المسودات مشترك مع وكيل آخر يعمل بالتوازي (ملف باسم مشابه كُتب فوقه)؛ نُقلت سكربتاتي إلى مجلد فرعي خاص.

---

## 2026-12-10 — المرحلة 4: الخلفية والواجهة

> الفرع `worktree-agent-aa0f407c60dfd58ba` على `53608cc`. لم يُرفع شيء ولم يُدمج، ولم يُغيَّر رقم الإصدار ولا `CHANGELOG.md`. لا تبعية جديدة ولا تغيير في المخطط ولا اتصال شبكي ولا رفع صلاحيات. لم يُنسخ شيء من Argus. كل التشغيل على نسخ جديدة من `%TEMP%\rl-baseline-data` (بلا `rules.json` و`network.json` و`counters.json`) في `%TEMP%\rl-p4-run` مع `RESOURCELENS_DATADIR`، وحُذفت كلها بعد القراءة مع الصور. النسخة المثبتة لم تُمَسّ. الاختصارات التي سُجّلت أثناء الاختبار: `Ctrl+Alt+Shift+F22/F23` فقط، وأُفرجت فوراً (والاختبار يتحقق أنها صارت قابلة للتسجيل من جديد).

### 1. ما بُني (وأين)

انظر `ARCHITECTURE.md` القسم 15 للتفاصيل. الملخص: أيقونة درج حية (`src/TrayIcon.cs`)، بطاقة مرور (`src/TrayCard.cs`)، مراقب سطح المكتب (`src/WidgetWindow.cs`)، اختصار إظهار النافذة (`src/HotkeySpec.cs`، `src/HotkeyWindow.cs`)، تصدير CSV للصفحة (`src/CsvExport.cs`، `ui/export.js`)، بطاقة الإعدادات (`ui/bg.js`، `ui/bg.css`)، الإعدادات (`src/AppSettingsBg.cs`)، الربط (`src/TrayBackground.cs`).

### 2. معايير الإنجاز: الأوامر والنتائج

| # | الأمر | النتيجة |
|---|---|---|
| 1 | `powershell -ExecutionPolicy Bypass -File build-setup.ps1` | نجح؛ `publish\ResourceLens.exe` (‏51.9 MB) و`dist\ResourceLens-Setup.exe`. التحذير المعروف MSB3277 فقط |
| 2 | `publish\ResourceLens.exe --check=<تقرير> --shots` على نسخة جديدة | **0 FAIL**، `"errors":[]`، مسار «مغادرة التطبيق» سليم، `settings round-trip: ok`. غطّى: `hotkeyStatus`، `hotkeyCheck` (غير صالح، فارغ، حر، شاشة الألعاب، محجوز فعلياً)، حفظ اختصار محجوز/حر/تافه/مسح، التحقق من الإفراج الفعلي، حدود إعدادات المراقب عبر الجسر، المراقب يظهر ثم يُغلق، حفظ الموضع يبقى عبر حفظ إعدادات قديم، ومُصدِّرات CSV للصفحات الاثنتي عشرة (الأحجام أدناه)، ورفض `exportPageCsv` لطلبات ليست جداولاً قبل أي حوار، وبطاقة الإعدادات وحقل الاختصار |
| 3 | `publish\ResourceLens.exe --selftest` | `RESULT OK`؛ مجموعة `background: ok (93 checks passed)` |
| 4 | `--bench` ثم قياس الخلفية (أدناه) | انظر 3 |
| 5 | ترقية من بيانات 1.4.2 (أدناه) | محفوظة |

مُصدِّرات CSV (من تقرير `--check`، «أعمدة×صفوف»): نظرة عامة 24×39، الأداء 25×3، اللحظات 9×43، الحي 6×102، العمليات 11×42، تحليلات 3×15، بدء التشغيل 5×16، الخدمات 6×297، الشبكة 6×60، العدادات 9×4، الإعدادات 2×47، والقواعد فارغة على هذه النسخة (null: لا جدول، والزر لا يفشل).

### 3. القياس

**`--bench`** (على بيانات جديدة): مسح العمليات 4.36 ms (خط الأساس 3.3–4.8 حسب انشغال الجهاز)، `NtQuery` الخام 4.41 ms، `GetPerformanceInfo` 0.30 ms، PDH القرص 0.03 ms والمعالج الرسومي 0.23 ms، `NetworkInterface` المُدار 9.5 ms. لا مسار جديد في العينة.

**الخلفية بطريقة المرحلة 0/1** (سكربت واحد يشغّل بناء ما قبل التغيير `53608cc` والبناء الجديد **معاً** بـ `--background`، كلٌّ على نسخة جديدة؛ تسخين 200 ث ثم نافذة 300 ث بعشر قراءات؛ `--exit`؛ جولتان). الأيقونة الحية وبطاقة المرور مفعّلتان (الافتراضي)، والمراقب مغلق:

| | قبل — ج1 | الجديد — ج1 | قبل — ج2 | الجديد — ج2 |
|---|---|---|---|---|
| مدة النافذة | 310.1 ث | 310.1 ث | 309.3 ث | 309.3 ث |
| وقت المعالج | 1,266 ms | **1,219 ms** | 1,188 ms | **1,125 ms** |
| نسبة نواة واحدة | 0.408% | **0.393%** | 0.384% | **0.364%** |
| Working set | 68–81.6 MB | 71.5–82.5 MB | 60.7–80.7 MB | 63.7–83 MB |
| Private bytes | 31.3–36.8 MB | 30.8–36.3 MB | 34.3–40.9 MB | 34.5–39.1 MB |
| Private working set | 21.5–31.8 MB | 23.6–32 MB | 19.3–26.8 MB | 20.3–26.5 MB |
| GDI عند البدء ← النهاية | 14 ← 82 | 19 ← 87 | 82 ← 82 | 87 ← 87 |
| USER عند البدء ← النهاية | 21 ← 21 | 22 ← 22 | 21 ← 21 | 22 ← 22 |
| الخيوط / المقابض عند البدء | 14 / 513 | 14 / 510 | 15 / 568 | 15 / 577 |
| الخيوط / المقابض عند النهاية | 18 / 579 | 18 / 581 | 13 / 574 | 13 / 583 |

الخلاصة: المعالج مساوٍ أو أقل قليلاً من قبل التغيير في الجولتين (الفرق داخل التباين؛ أثناء الجولة الأولى كان وكيل المرحلة 3 يشغّل اختباراته على الجهاز نفسه، وهو ضجيج مشترك بين البناءين)، والذاكرة في المدى نفسه. مقابض GDI: الفرق الثابت **+5 GDI و+1 USER** للبناء الجديد (الأيقونة المرسومة ونافذة البطاقة)، **ولا نمو** مع الزمن: ثابتة 87 و22 طوال الجولة الثانية. القفزة 14←82 في الجولة الأولى حدثت في البناءين معاً (قبل التغيير أيضاً)، أي ليست من المرحلة 4 ولم يُبحث سببها. وللدليل على أن الأيقونة لا تسرّب: `--selftest` يغيّر الأيقونة 431 مرة بالمقاسات الأربعة فتبقى المقابض (GDI 12←12←9، USER 10←10←9).

بنود هذا القياس لم تتضمن ساعة كاملة (طلبت `ت4.1` ساعة)؛ الاختبار الأقصر أعلاه هو ما نُفِّذ.

**المراقب مفعّلاً** (جولة واحدة بالطريقة نفسها، `-WidgetOnNew`: `widgetEnabled:true` في إعدادات البناء الجديد، بنود: cpu وgpu وram وnet والوقت): وقت المعالج 3,047 ms في 308.5 ث = **0.988%** من نواة، مقابل 1,109 ms = 0.360% لبناء ما قبل التغيير في الجولة نفسها؛ أي كلفة المراقب نحو **+0.63% من نواة** (نحو 0.04% من الجهاز) بسبب عيّنة PDH/نظام كل ثانية ورسم نافذة طبقية كل ثانية، وهي نفس طبيعة كلفة الشاشة العائمة. الذاكرة في المدى نفسه (private bytes 34.5–39.8 مقابل 34–39.6 MB). المقابض: ثابتة طوال النافذة عند GDI 98 وUSER 29 (أي +16 و+8 عن الأساس، ثابتة لا نمو). المراقب مغلق افتراضياً، فلا يدخل هذا في كلفة الخلفية العادية. لم يُقَس أثر تشغيل الشاشة العائمة والمراقب معاً (العيّنة مشتركة بينهما بالتصميم).

### 4. الترقية من بيانات 1.4.2

سكربت يبدأ البناء الجديد على نسخة جديدة من بيانات 1.4.2 (‏`--background` لـ 25 ث ثم `--exit`) ويقرأ `history.db` للقراءة فقط بـ Python ‏`sqlite3` قبل وبعد:

| | قبل | بعد |
|---|---|---|
| `user_version` | 0 | 4 (ترقية الصيغة كما في المرحلة 1؛ لا تغيير مخطط جديد من المرحلة 4) |
| `sys` / `proc` / `iproc` / `inst` | 36,510 / 992,406 / 1,614,717 / 6,472 | 36,515 / 992,537 / 1,614,923 / 6,501 (≥ قبل) |
| `names` / `strings` / `events` | 448 / 402 / 48 | 450 / 402 / 48 |
| أعمدة `sys` | 30 | 30 |
| مفاتيح `settings.json` | 32 | 47 |

المفاتيح المضافة: الأربعة السابقة للمرحلة 1 (`acpiThermal`، `acpiNotice`، `titleExcludedApps`، `pausedUntil`) و`legacyTaskNotice`، و11 مفتاحاً للمرحلة 4 (`liveTrayIcon`، `trayCard`، `widgetEnabled`، `widgetItems`، `widgetOpacity`، `widgetScale`، `widgetClickThrough`، `widgetOnTop`، `widgetMonitor`، `widgetPositions`، `showHotkey`). المحذوف: `autostartElevated` (خيار أزالته المرحلة 1). لا قيمة موجودة تغيّرت.

### 5. صور (كل صورة حُذفت بعد النظر)

- لوحة أيقونات 16/20/24/32 px على خلفية داكنة وفاتحة، لـ 4 و37 و88 و99 والإيقاف: الأرقام مقروءة؛ عند 16 px الخانتان صغيرتان لكن متميزتان (الحد الذي يسمح به المقاس). بعد الصورة الأولى نُقل الرقم قليلاً أثناء الإيقاف كي لا تغطي الشارة الخانة الثانية.
- بطاقة المرور (عربي، سمة داكنة) ومراقب سطح المكتب على الشاشة (لقطة شاشة للنافذة) وبطاقة الإعدادات: ظهرت كما صُمّمت. الصور الفعلية للنقر والسحب لم تُلتقط (انظر «غير مُتحقَّق»).

### 6. قرار مراقب شريط المهام (م4.5): لم يُنفَّذ

الشرط كان: أدوات موثقة فقط، مغلق افتراضياً، موسوم «غير مختبر على Windows 10»، وأخيراً بعد أن تثبت البنود 1–4. لم أبنِه لأن: (1) Windows 11 لا يوفر واجهة موثقة لوضع عنصر داخل شريط المهام (انتهى شريط الأدوات القديم «deskband» بنموذج XAML الجديد)؛ (2) الوسيلة الوحيدة الموثقة هي نافذة علوية فوق الشريط، وهي تتصارع مع ترتيب النوافذ عند الإخفاء التلقائي وتغيّر DPI وتعدد الشاشات، فلا تكون «قوية»؛ (3) لا جهاز Windows 10 هنا للاختبار؛ (4) مراقب سطح المكتب والبطاقة يؤديان الغرض. مسجَّل مؤجَّلاً في `TASKS.md` (ت4.7).

### 7. «غير مُتحقَّق» (يدوي)

| البند | لماذا | الخطوات |
|---|---|---|
| ظهور الأيقونة الحية فعلاً على شريط المهام عند 100/125/150/200% DPI وسمتي الشريط | لم يُغيَّر DPI الجهاز ولا سمته، وWindows 11 قد يخفي الأيقونة الجديدة في قائمة الأسهم | شغّل ResourceLens، اسحب الأيقونة من قائمة الأسهم إلى الشريط؛ غيّر مقياس الشاشة والسمة (الإعدادات ← النظام ← العرض / التخصيص) وانظر أن الرقم مقروء. الاحتياط: أوقف «أيقونة حيّة» في الإعدادات |
| وصول `NotifyIcon.MouseMove` على Windows 11 وبطاقة المرور عند التمرير | لم يُحرَّك مؤشر الفأرة على الأيقونة؛ رُسمت البطاقة مباشرة لا بالتمرير | مرّر المؤشر على الأيقونة: تظهر بطاقة ولا يظهر تلميح النظام؛ ابتعد فتختفي خلال نحو نصف ثانية. إن لم تظهر ففي الإعدادات أوقف «بطاقة عند تمرير المؤشر» لعودة التلميح |
| السحب والنقر المزدوج وقائمة الزر الأيمن في المراقب وتمرير النقرات وعدم سرقة التركيز | لم تُحاكَ الفأرة على شاشتك | فعّل «مراقب سطح المكتب»؛ اسحبه، اكتب في برنامج آخر وانقر المراقب (يبقى الكتابة)، انقر بالزر الأيمن، انقر مرتين (يفتح ResourceLens)، فعّل «تمرير النقرات» وتأكد أنه لا يلتقط النقر. (الذي تحقّقت منه: الإنشاء، الرسم، رسالة إنهاء السحب تحفظ الموضع لكل شاشة، واستعادة الموضع بعد إعادة التشغيل 321,432) |
| الموضع على شاشتين وبعد فصل شاشة | شاشة واحدة هنا | حرّك المراقب إلى الشاشة الثانية، أعد التشغيل، افصل الشاشة: يجب أن يعود إلى مكان ظاهر |
| التقاط التركيبة بلوحة مفاتيح عربية وتركيبات مع Win | الاختبار بأحداث JavaScript مصطنعة (F23) | في الإعدادات انقر حقل الاختصار واضغط تركيبتك؛ احفظ؛ أخفِ النافذة واضغطها فتظهر. جرّب تركيبة تستخدمها برنامج آخر فيجب أن يظهر «محجوزة» |
| حوار الحفظ والملف الناتج في Excel | الحوار مودال ولم يُنقر | اضغط CSV في أي صفحة، احفظ، افتح الملف في Excel: العربية سليمة والخلايا التي تبدأ بـ `=` تظهر بـ `'` |
| شبكة PDH وحرارة وغيرها في المراقب على أجهزة بلا هذه الحساسات | جهاز واحد | عناصر غير المتاحة تُحذف من الصف ولا تظهر «—» |

### 8. ما يجب أن يعرفه الدمج مع المرحلة 3

- **الدالة المؤقتة للألوان:** `BgLevel.ForCpu(pct, alertCpuPercent)` و`BgLevel.ForTemp(c)` في `src/TrayIcon.cs`. تُستبدل بتعريف العتبات الملونة للمرحلة 3 (القيم الحالية: أصفر قبل حد تنبيه المعالج بـ 15 نقطة وأحمر عنده؛ الحرارة 70/85). تستعملها الأيقونة والبطاقة والمراقب.
- **ملفات مشتركة عُدّلت** (تعديلات صغيرة إضافية): `src/Api.cs` (دالتان في `Query`، وسطران في `SaveSettings`)، `src/MainForm.cs` (سطر `exportPageCsv`)، `src/TrayApp.cs` (`partial`، وسطور قليلة)، `src/AppSettings.cs` (`partial` وسطر `NormalizeBg()`)، `src/OverlayWindow.cs` (المصدر المشترك: سطران)، `src/AppCheck.cs` (سطران)، `src/SelfTest.cs` (سطران)، `ui/index.html` (زر وملف css وسكربتان). **لم** يُعدَّل `ui/app.js` ولا `ui/i18n*.js` ولا `CHANGELOG.md`. ملفات جديدة: `AppSettingsBg.cs`، `HotkeySpec.cs`، `TrayIcon.cs`، `TrayCard.cs`، `TrayBackground.cs`، `WidgetWindow.cs`، `CsvExport.cs`، `AppCheckBg.cs`، `SelfTestBg.cs`، `ui/bg.js`، `ui/bg.css`، `ui/export.js`.
- **`ui/export.js` يلتف على `showPage` و`applyI18n`** بإعادة إسنادهما (كما فعلت `renderRec` في المرحلة 1). إن أضافت المرحلة 3 صفحة «التقويم» فلتضف مُصدِّرها: `CSV_EXPORTERS.history = async () => ({name, header, rows})`، وإلا يخفى زر CSV فيها.
- **ملاحظة اختبار:** `RESOURCELENS_ICONSHEET=<ملف.png>` مع `--selftest` يكتب لوحة الأيقونات للمعاينة (لا شيء إن لم يُضبط).

---

## 2026-12-10 — المرحلة 2: إدارة العمليات بلا صلاحيات مسؤول

> الفرع `worktree-agent-a35f213a59a238e62` على `ca5515f`. الكود: `704a339` (الخلفية)، `60e3669` (الواجهة والاختبارات)، `a27046d` (إصلاحات صغيرة من مراجعة الصور)؛ الوثائق في الـ commit التالي لها. لم يُرفع شيء ولم يُدمج، ولم يُغيَّر رقم الإصدار ولا `CHANGELOG.md`. لا تبعية جديدة ولا تغيير في المخطط (`user_version` 4 كما هو) ولا اتصال شبكي ولا رفع صلاحيات ولا مساعد مرفوع. لم يُنسخ شيء من Argus.
> كل الاختبارات على نسخ جديدة من `%TEMP%\rl-baseline-data` (بلا `rules.json` و`network.json` و`counters.json`) في `%TEMP%\rl-p2-*` مع `RESOURCELENS_DATADIR`، وحُذفت بعد القراءة. الإنهاء والتعليق والنوافذ والملفات المقفلة جُرّبت **على عمليات وملفات يصنعها الاختبار نفسه فقط** (أبناء PowerShell). لم يُعَد تشغيل Explorer على هذا الجهاز. النسخة المثبتة (‏PID 6204) لم تُمَسّ وما زالت تعمل بعد كل الاختبارات.

### 1. ما بُني (وأين)

| البند | ما بُني | الملفات |
|---|---|---|
| تعدد التحديد والإجراءات الجماعية | عمود اختيار في «التفاصيل»، Ctrl/Shift، شريط يعرض العدد ويقدّم: إنهاء، أولوية، تعليق، استئناف؛ تأكيد واحد بالعدد والأسماء؛ `proc.bulk` (≤200 عنصر، إجراء من قائمة مغلقة) | `ModProc.cs`، `ui/proc.js`، `ui/proc.css` |
| شجرة العمليات | جدول أصلي قابل للطي (أب/أبناء) بدل مخطط ECharts: يدعم التحديد والقائمة والبحث والتمرير الافتراضي نفسه؛ المبررات في `ARCHITECTURE.md` القسم 13 | `ui/proc.js` |
| التعليق والاستئناف | لكل خيط: `OpenThread(THREAD_SUSPEND_RESUME)` و`SuspendThread`/`ResumeThread` (لا `NtSuspendProcess`)؛ المقابض تبقى مفتوحة أثناء التعليق فلا يُستأنف خيط أعاد استعمال المعرّف؛ إعادة مسح (حتى 5 مرات) للخيوط الجديدة؛ الحالة في `proc-suspended.json`؛ شارة «معلّقة» وشريط وعرض استئناف؛ العملية التي تنتهي أثناء التعليق تُسقَط بهدوء؛ كل ما علّقناه يُستأنف عند خروج التطبيق، وبعد انهيار يُستأنف عند البدء إن بقي PID+وقت البدء+المالك مطابقاً | `ModProcSuspend.cs`، `ModProcPolicy.cs` |
| سياسة الرفض (مشتركة) | PID ≤ 4؛ ResourceLens نفسه؛ أبناء `msedgewebview2` له؛ العمليات الحرجة (`IsProcessCritical` وقائمة `TaskManager`)؛ الجلسة 0؛ عمليات مستخدم آخر (SID الرمز)؛ وللتعليق فقط قائمة أسماء (القسم 5) | `ModProcPolicy.cs` |
| هوية العملية | كل دالة تأخذ `pid` و`started` (Unix ms بنفس صيغة `Collector`)، وتفتح المقبض وتقارن `GetProcessTimes` عليه، وينفَّذ الإجراء على المقبض نفسه؛ لا نافذة سباق بين الفحص والتنفيذ | `ModProcPolicy.cs` |
| النوافذ | `proc.windows`/`proc.window`: إظهار، تصغير، تكبير، استعادة، إغلاق (`WM_CLOSE` لا قتل)، فوق الكل؛ المقبض يُتحقَّق أنه نافذة علوية تخص PID المذكور؛ إطارات UWP تُحلّ إلى العملية الحقيقية. التقاط النافذة بالسحب: مؤشر يُسحب من الواجهة، والمضيف يستطلع `GetCursorPos`/`WindowFromPoint`/`GetAsyncKeyState` كل 40 ms (لا خطّاف عام)، ويرسم إطاراً شفافاً للنقر حول الهدف | `ModProcWindows.cs`، `ModProcNative.cs`، `MainForm.cs` |
| الملفات المقفلة | `proc.lockers` عبر Restart Manager: المستخدم يختار **ملفاً** (حوار فتح ملف أصلي)، فتُعرض البرامج الممسكة به؛ إنهاء كل برنامج منها لعمليات المستخدم فقط وبتأكيد. لا مجلدات ولا تعداد مقابض ولا إغلاقها | `ModProc.cs`، `ModProcNative.cs` |
| إعادة تشغيل Explorer | زر في شريط الأدوات وتأكيد؛ `proc.restartExplorer {confirm:true}`: Restart Manager (`RmShutdown` بلا إجبار ثم `RmRestart`)، انتظار 8 ث لـ explorer جديد (وقت بدء مختلف)، وإلا إنهاء عبر مقبض موثَّق، وإلا تشغيل `%WINDIR%\explorer.exe`؛ `ok` لا يكون true قبل رؤية explorer جديد | `ModProc.cs` |
| التجميع بالمستخدم | عرض فقط: رؤوس مجموعات (مستخدم، عدد، معالج، ذاكرة) وتلميح؛ لا اسم لمجال غير محلي يُستعلَم عنه (يُعرض الرقم الأخير من SID) | `ModProc.cs`، `ui/proc.js` |

**مرجع الواجهة:** `ui/app.js` لم يُعدَّل؛ `proc.js` يلتف على `renderLive` ويعترض النقر في طور الالتقاط (انظر `ARCHITECTURE.md` 13). الواجهة بلا سكربت ولا معالجات مضمّنة (data-* وaddEventListener)، والنصوص بالعربية والإنجليزية في `pm.*` ضمن `proc.js`.

### 2. معايير الإنجاز: الأوامر والنتائج

1. **البناء** — `powershell -ExecutionPolicy Bypass -File build-setup.ps1`: رمز الخروج 0 في 29 ثانية، 0 أخطاء، (التحذير MSB3277 كما في خط الأساس). `publish\ResourceLens.exe` ‏51,604,154 بايت (المرحلة 1: 51,075,770 بنفس الأمر على `ca5515f`)، و`dist\ResourceLens-Setup.exe` ‏21,215,744.
2. **`--check`** — `$env:RESOURCELENS_DATADIR=<نسخة جديدة>; publish\ResourceLens.exe --check=<مجلد خارج المستودع>\report.txt`: رمز الخروج 0؛ 181 سطراً، 174 سطر `ok` و**0 `FAIL`**؛ `ui: {"errors":[],"charts":23,…}`؛ `schema: v4 -> v4, backup none`. لم تظهر مهلة رسم WebView2 فلم تُعَد. تغطي كل دوال `proc.*` الجديدة (`users` و`suspended` و`policy` و`suspend` و`resume` و`bulk` و`windows` و`window` و`lockers` و`restartExplorer`): مسارات القراءة كاملة، والرفض (بلا وقت بدء، ResourceLens نفسه، وقت بدء متغيّر، PID نظام، إجراء مجهول، `realtime`، مسار نسبي، مجلد، ملف غير موجود، `restartExplorer` بلا تأكيد)، ثم ابن يشغّله الفحص بنافذة وملف ممسوك: النوافذ والتصغير والاستعادة والتكبير وفوق الكل والإغلاق بـ `WM_CLOSE`، والملف المقفل وإنهاء الممسِك، والأولوية، والتعليق والاستئناف. وفحوص الصفحة: الشجرة، تحديد النقر وCtrl، الشريط، عمود الاختيار، التجميع بالمستخدم، و`pickWindow` (مرحلة خاطئة ترفض، ويلزم الزر مضغوطاً، ويلغى). `leave the app: ok` بـ 18 محاولة. في `errors.log` أسطر المحاولات المرفوضة وأسطر إجراءات الأبناء فقط. `--check --shots` أنتج `check-live-tree.png` و`check-live-details-grouped.png`، وراجعتُهما بصرياً (إصلاحان: ترتيب أرقام رأس المجموعة بالعربية، وإخفاء زر «إنهاء المهمة» المفرد عند تحديد أكثر من صف).
3. **`--selftest`** — `publish\ResourceLens.exe --selftest` (مع `RESOURCELENS_DATADIR` خاص): رمز 0 في 12 ثانية، `RESULT OK`؛ مجموعة جديدة «process management: ok (95 checks passed)»: قائمة رفض التعليق، رفض ResourceLens وأبناء WebView2 والعمليات الحرجة، التحقق من PID ووقت البدء (وقت قديم/صفري/PID مُعاد)، التعليق والاستئناف الفعليان على ابن، عدّاد التعليق، عملية تنتهي وهي معلّقة، الاستئناف الجماعي عند الخروج، التعافي من ملف الحالة، سلامة بنية `RM_UNIQUE_PROCESS` (اسم الممسِك ووقت بدئه). المجموعات القديمة كما كانت (`inputs` 55، `pause` 18، `elevated helper` 150، `schema backup` 41).
4. **الكلفة** — `publish\ResourceLens.exe --bench`، ثلاث جولات متبادلة مع بناء المرحلة 1 (من `git archive ca5515f` في `%TEMP%`):

| مسح العمليات (ms) | جولة 1 | جولة 2 | جولة 3 |
|---|---|---|---|
| المرحلة 1 | 4.57 | 4.04 | 3.84 |
| المرحلة 2 | 4.31 | 4.30 | 4.21 |

| | المرحلة 1 — جولة 1 | المرحلة 2 — جولة 1 | المرحلة 1 — جولة 2 | المرحلة 2 — جولة 2 |
|---|---|---|---|---|
| مدة النافذة | 308.9 ث | 308.9 ث | 309.3 ث | 309.3 ث |
| وقت المعالج | 1,219 ms | 1,141 ms | 1,109 ms | 1,234 ms |
| نسبة نواة واحدة | 0.394% | **0.369%** | 0.359% | **0.399%** |
| نسبة الجهاز | 0.0247% | **0.0231%** | 0.0224% | **0.0249%** |
| Private working set | 18.1–26.1 MB | 18.3–26.2 MB | 19.9–27.5 MB | 19.6–27.4 MB |
| Working set | 58.4–74.7 | 59.0–74.8 | 58.2–73.3 | 58.0–71.4 |
| Private bytes | 30.1–35.8 | 30.9–36.0 | 30.5–36.8 | 30.5–36.2 |
| الخيوط / المقابض | 12 / 511 | 12 / 509 | 14 / 513 | 14 / 521 |

الأمر: سكربت يشغّل البناءين معاً بـ `--background`، كلٌّ على نسخة جديدة من البيانات، تسخين 200 ثانية ثم نافذة 300 ثانية بعشر قراءات، ثم `--exit`؛ جولتان. الفرق بين البناءين داخل تباين المرحلة 0 (0.32–0.39% من نواة)؛ لا زيادة في كلفة التسجيل الساكن: لا خيط ولا مؤقت جديد عند الخمول (الاستطلاع 40 ms لا يعمل إلا أثناء سحب التقاط نافذة، ولا يمس `Collector` إلا حقل `Started` يُملأ من قيمة محسوبة أصلاً). المثيلان خرجا بـ `--exit`، والنسخة المثبتة ما زالت PID 6204.
5. **الترقية من 1.4.2** — سكربت يبدأ البناء الجديد على نسخة جديدة من بيانات 1.4.2 (`--background`، 25 ثانية، ثم `--exit`) ثم يقرأ بـ `sqlite3` للقراءة فقط: الصفوف قبل ← بعد: `sys` 36,510 ← 36,516؛ `proc` 992,406 ← 992,558؛ `iproc` 1,614,717 ← 1,614,962؛ `inst` 6,472 ← 6,499؛ `names` 448 و`strings` 402 و`events` 48 كما هي؛ `user_version` 0 ← 4؛ أعمدة `sys` 30 كما هي. `settings.json`: 32 ← 36 مفتاحاً، لا قيمة تغيّرت سوى سقوط `autostartElevated` (من المرحلة 1، لا من هذه)؛ أُضيفت `acpiThermal` و`acpiNotice` و`titleExcludedApps` و`pausedUntil` و`legacyTaskNotice` (كلها من المرحلة 1). **لا ملفات جديدة في مجلد البيانات** من هذه المرحلة إلا `proc-suspended.json` حين يكون هناك تعليق، ولا تغيير مخطط.
6. **الوثائق** — `TASKS.md` (ت2.1–ت2.10 مُعلَّمة)، `ARCHITECTURE.md` القسم 13 «كما بُني» والقسم 18، `DESIGN.md` القسم 6 «كما بُني».

### 3. غير مُتحقَّق، وخطوات التحقق للمستخدم

| البند | لماذا | الخطوات اليدوية |
|---|---|---|
| **إعادة تشغيل Explorer الفعلية** | لم تُنفَّذ على هذا الجهاز بتعليمات (مسار التأكيد والرفض مختبر فقط) | (1) افتح ResourceLens ← «العمليات» ← «إعادة تشغيل المستكشف». (2) أكّد الحوار. (3) يُتوقَّع: يختفي شريط المهام ثوانيَ ثم يعود، وتظهر رسالة نجاح بعد رؤية explorer جديد (PID مختلف في «التفاصيل»). (4) تحقق أن نوافذ Explorer المفتوحة عادت (قد تعود أو لا حسب Restart Manager) وأن الأيقونات في منطقة الإشعار عادت. (5) أغلق Explorer يدوياً ثم أعد التجربة لتجرّب مسار «لا explorer موجود». في `errors.log` ستظهر سطور `proc:` لكل خطوة |
| **التقاط النافذة بالسحب بالفأرة** | يحتاج فأرة حقيقية | (1) «العمليات» ← «تحديد نافذة». (2) اضغط على الزر واسحب إلى نافذة أي برنامج (مثل Notepad). (3) يُتوقَّع: إطار ملوّن حول النافذة تحت المؤشر، وعند رفع الزر تُحدَّد عملية النافذة في القائمة. (4) أفلت فوق نافذة ResourceLens نفسها: يُرفض. (5) اضغط Esc أثناء السحب: يلغى. (6) جرّب شاشتين إن وُجدتا وجرّب نافذة مرفوعة (يجب أن تُرفض لأنها ليست لك) |
| **حوار اختيار الملف (`pickFile`)** | حوار أصلي لا يُدار آلياً | «من يقفل ملفاً؟» ← اختر ملفاً مفتوحاً في Word مثلاً ← يُتوقَّع ظهور Word بين الممسكين؛ اختر ملفاً من مشاركة شبكية: يُرفض (محلي فقط) |
| **أبناء WebView2 الحقيقيون** | `IsDescendantOfSelf` اختُبر بحالات اصطناعية وبالمضيف الحقيقي في `--check` (رفض ResourceLens نفسه) | في «التفاصيل» حدّد عملية `msedgewebview2.exe` تابعة لـ ResourceLens ثم «إيقاف مؤقت»: يجب أن يُرفض |
| **التعليق على برامج حقيقية** | لم يُجرَّب إلا على أبناء الاختبار | علّق Notepad ثم استأنفه؛ علّق ثم أغلق ResourceLens من الدرج: يجب أن يعود Notepad يعمل |
| **التعافي بعد انهيار** | اختُبر بملف حالة (selftest) لا بقتل التطبيق | علّق Notepad، اقتل `ResourceLens.exe` من مدير المهام، شغّله: يُستأنف Notepad عند البدء |

### 4. انحرافات عن الوثائق وأسبابها

- عمود اختيار (checkbox) في «التفاصيل» بدل التحديد بالنقر وحده، حتى لا يتعارض مع نقر الصف الذي يفتح التفاصيل.
- النوافذ في **حوار** لا في درج جانبي.
- «إعادة تشغيل المستكشف» **زر في شريط الأدوات** لا في قائمة العملية (إجراء عام لا يخص صفاً).
- المستخدم يظهر **بالتجميع والتلميح** لا في عمود مستقل.
- `ui/app.js` لم يُعدَّل؛ و`state.liveSel` بقي مفرداً. التحديد المتعدد مملوك لـ `proc.js` ومقصور على «التفاصيل» و«الشجرة»؛ عرض «التطبيقات» ما زال مفرداً.
- `started` للممسِكين من Restart Manager يأتي من `RM_UNIQUE_PROCESS` (يُقارَن بـ `GetProcessTimes` عند الإنهاء).

### 5. نقاط للمراجعة

- **قائمة الأسماء التي لا تُعلَّق** (حكمي): explorer، dwm، csrss، winlogon، wininit، smss، services، lsass، LsaIso، fontdrvhost، LogonUI، userinit، sihost، svchost، ctfmon، taskhostw، RuntimeBroker، ApplicationFrameHost، ShellExperienceHost، StartMenuExperienceHost، SearchHost، SearchApp، TextInputHost، LockApp، ShellHost، audiodg، spoolsv، SecurityHealthSystray، SecurityHealthService، MsMpEng، NisSrv، MpDefenderCoreService، MsSense، SgrmBroker. تُعرض كاملة في `proc.policy`.
- **الاستئناف مقصور على ما علّقناه**: برنامج عُلِّق من أداة أخرى لا يستأنفه ResourceLens.
- التقاط النافذة يعتمد استطلاع `GetAsyncKeyState` (لا خطّاف)؛ قد يفوته ضغط أقصر من 40 ms.
- إعادة تشغيل Explorer مسار احتياطي بثلاث درجات (RM ثم إنهاء ثم تشغيل)؛ الإنهاء بعد فشل RM هو التدرّج الوحيد الذي قد يخسر عملاً غير محفوظ في نوافذ Explorer.

### 6. مشكلات واجهتها المرحلة

- بنية `RM_UNIQUE_PROCESS`: حقل `long` لـ FILETIME أزاح التخطيط فخرج اسم الممسِك مبتوراً ووقت البدء سالباً؛ صُحّح بحقلي `uint` وخاصية، وأُضيف فحص يقارن الاسم ووقت البدء.
- `proc.users` أعاد `mine:false` للكل: وقت الإنشاء في `FeatureProc` FILETIME خام لا Unix ms؛ صُحّح بالتحويل.
- `Start-Process -Wait` يعلّق حين يترك الاختبار أبناء؛ استُعمل `WaitForExit(timeout)`.
- أبناء الاختبار (`Start-Sleep -Seconds 600`) تركتها محاولات مقطوعة؛ قُتلت بعد فحص سطر أوامرها (مطابق تماماً)، ولم تُمَس أي عملية للمستخدم.

---

## 2026-12-10 — مراجعة المرحلة 1 (1-م): إصلاح الملاحظات F1–F7

> الفرع نفسه. الكود: `4c3e39e` (F5)، `e81433b` (F6)، `371a8f1` (F7)، `8aa610a` (F2–F4 وفحوصها ومعرّفات المخططات في `--check`)، `b44be57` (F1)، `dc7b8b2` (فحص المضيف في الواجهة)؛ الوثائق في الـ commit التالي. لم يُرفع شيء ولم يُدمج، ولم يُغيَّر رقم الإصدار ولا `CHANGELOG.md`. لا تبعية جديدة. لم يُقرأ شيء من Argus.
> كل الاختبارات على نسخ جديدة من `%TEMP%\rl-baseline-data` في `%TEMP%\rl-p1-*` مع `RESOURCELENS_DATADIR`، وحُذفت بعد القراءة. لم يُشغَّل شيء مرفوعاً، ولم يظهر طلب UAC، ولم تُشغَّل خدمة ولم تُوقَف. النسخة المثبتة (‏PID 6204) لم تُمَسّ. **مهمة `\ResourceLens` الحقيقية على هذا الجهاز لم تُلمس**: قُرئت فقط (`schtasks /Query`)، وإزالتها جُرّبت تشغيلاً جافاً فقط، وما زالت مسجّلة بعد كل الاختبارات. بصمة `history.db` الأصلي بعد كل الاختبارات: SHA-256 مطابقة (`909DABE6…FAAE`).

### 1. الإصلاحات

| # | المشكلة | ما تغيّر | الملفات |
|---|---|---|---|
| F1 | خيار «البدء مع Windows كمسؤول» ينشئ مهمة تشغّل مرفوعاً، عند كل دخول وبلا سؤال، ملفاً في مجلد يكتب فيه المستخدم؛ و`autostart.register` يطلبه أي برنامج بالحساب نفسه | **أُزيل الخيار (قرار المستخدم).** حُذف `autostart.register` من جدول المساعد، و`RegisterTask` وكل مسار ينشئ المهمة؛ حُذف الإعداد `AutostartElevated` (قيمة 1.4.x المحفوظة لا تُقرأ وتسقط عند الحفظ التالي)، وصفه وتحذيره ونصوصه بالعربية والإنجليزية، ومعالجته في `saveSettings`. التشغيل التلقائي = مفتاح Run فقط، ويعيده `Repair` لمن كان اختار البدء كمسؤول. `autostart.unregister` بقي لإزالة مهمة 1.4.x فقط: للمستخدم نفسه (16)، ويحذف `\ResourceLens` فقط إن كان فيه مُنفِّذ واحد هو هذا الحساب وإجراء `Exec` واحد اسم ملفه `ResourceLens.exe`؛ غير ذلك أو تعذّر التحقق = 13 بلا أثر. عند البدء فحص بالقراءة فقط؛ أول مرة: بالون وحوار لمرة واحدة باللغتين بزرّي «إزالة مهمة البدء القديمة» و«ليس الآن»، وصف في الإعدادات ما دامت موجودة؛ إلغاء التثبيت يزيلها أيضاً. «إعادة التشغيل كمسؤول» للجلسة الحالية باقية | `Autostart.cs`، `ElevatedHelper.cs`، `AppSettings.cs`، `TrayApp.cs`، `Api.cs`، `MainForm.cs`، `Uninstaller.cs`، `AppCheck.cs`، `SelfTestSafety.cs`، `ui/app.js`، `ui/i18n.js`، `ui/safety.js` |
| F2 | وقت تشغيل .NET يقرأ متغيرات بيئة قبل `Main` (منها `HKCU\Environment`) في المساعد والتطبيق المرفوع؛ ومفاتيح تشخيص تكتب في مسارات من سطر الأوامر تعمل مرفوعة | **المساعد يبقى في الملف نفسه (قرار المستخدم)؛ إصلاح جزئي:** عملية مرفوعة ترفض `--check` و`--check-size` و`--shots` و`--startup-trace` و`--selftest` و`--bench` و`--probe-sensors` و`--acpi` و`--devserver` (رمز 2 وسطر في السجل)؛ `--selftest-admin` يكتب في `%TEMP%\resourcelens-selftest-admin.txt` فقط، ملفاً جديداً بعد حذف القديم، ويرفض الكتابة عبر رابط أو junction. الخطر المتبقي موثَّق (`ARCHITECTURE.md` 9.3 والقسم 5 أدناه) | `ElevatedStart.cs` (جديد)، `Program.cs`، `SelfTest.cs`، `ElevatedHelper.cs` (تعليق الرأس) |
| F3 | سياسة الخدمات تسمح بالإيقاف حين يتعذّر تحديد العملية المضيفة (fail-open)، وقوائمها ناقصة (برامج الحماية من طرف ثالث، خدمات الصيانة، خدمات تفتح الجهاز للشبكة) | تعذّر قراءة المضيف عند المساعد المرفوع = `unverified` (لا إيقاف)؛ في القائمة غير المرفوعة يُؤجَّل القرار إلى المساعد ولا تُجرَّب المحاولة المباشرة. قائمة الأمن +4 (`BDESVC`، `TBS`، `IKEEXT`، `PolicyAgent`)؛ قائمة صيانة جديدة (13)؛ قائمة التعرض +18 و23 بادئة لوكلاء الوصول عن بُعد؛ برامج الحماية المسجّلة في Windows Security Center لا تُوقَف (WMI `root\SecurityCenter2`). الأعداد في 2 | `ServiceControl.cs`، `TaskManager.cs`، `ui/safety.js` |
| F4 | `Repair` عند البدء و`ApplySettings` قد يطلبان UAC دون نقرة من المستخدم | لا يستدعي البدء ولا `ApplySettings` ولا الإشعارات `ElevatedClient` أبداً؛ طلب UAC يبدأ فقط بنقرة على إجراء بعينه. مع F1 لم يبقَ ما «يُصلَح» مرفوعاً | `Autostart.cs`، `TrayApp.cs`، `Api.cs` |
| F5 | إيقاف يُضغط في منتصف عينة لا يمنع تسجيلها | العينة تعيد فحص الإيقاف وعدّاد `Epoch` قبل إنشاء معرّفات الأسماء، وقبل قراءة عنوان النافذة، وقبل `Persist` | `Collector.cs` |
| F6 | تقليم النسخ قد يحذف النسخة التي صُنعت للتو (الترتيب بالتاريخ في الاسم؛ ساعة متغيرة)، والنمط يقبل أسماء غير صارمة | `Prune(dir, keep)` لا يحذف الجديدة أبداً؛ الترتيب بوقت الملف ثم الاسم؛ نمط بأرقام ASCII و`\z`؛ `int.TryParse` صارم؛ ملف لا يُقرأ يُتخطّى وحده؛ سبب `corrupt` (‏SQLite 11/26) ونصيحة نقل `history.db` جانباً | `StoreBackup.cs`، `TrayApp.cs`، `SelfTestSafety.cs` |
| F7 | `resourcelens.app` اسم في نطاق علوي حقيقي يمكن تسجيله؛ الفلتر بمعاملين لا يغطي طلبات العمّال | المضيف `resourcelens.example` (نطاق محجوز، RFC 2606)؛ الفلتر بثلاثة معاملات مع رجوع إلى المعاملين؛ `--selftest` يفحص أن لا ملف واجهة يذكر المضيف. أثر جانبي: `localStorage` للأصل القديم لا يُقرأ؛ فيه `rl.span` وحده (مدى «نظرة عامة») فيعود مرة واحدة إلى الافتراضي؛ الإعدادات في `settings.json` (بقراءة الكود) | `MainForm.cs`، `AppCheck.cs`، `SelfTestSafety.cs` |

### 2. النتائج: الأوامر والأرقام

- **البناء** — `powershell -ExecutionPolicy Bypass -File build-setup.ps1`: رمز الخروج 0 في 34 ثانية، 0 أخطاء، والتحذير الوحيد MSB3277 كما في خط الأساس. `publish\ResourceLens.exe` ‏51,071,674 بايت، و`dist\ResourceLens-Setup.exe` ‏21,002,240.
- **`--selftest`** — `publish\ResourceLens.exe --selftest` (مع `RESOURCELENS_DATADIR` خاص): رمز 0 في 11 ثانية، `RESULT OK`: `inputs` 55 فحصاً، `pause` 18، `elevated helper` 150، `schema backup` 41. سطر المهمة القديمة: `present, this account's 1.4.x task (left as it is)`، والتشغيل الجاف لإزالتها = 0 (كانت ستُحذف لو طُلب ذلك فعلاً مرفوعاً).
- **`--check`** — `$env:RESOURCELENS_DATADIR=<نسخة جديدة>; publish\ResourceLens.exe --check=<مجلد خارج المستودع>\report.txt`: رمز الخروج 0 في 146 ثانية؛ 75 سطر `ok` و0 `FAIL`؛ `ui: {"errors":[],"charts":22,…}` والمعرّفات كلها مذكورة (لا `pfm-net0`، انظر 3). منها الأسطر الجديدة `old logon task not looked at` و`left alone` (‏`not-managed` لمجلد بيانات اختباري) و`notice answer`؛ `leave the app: ok` والصفحة بعدها `https://resourcelens.example/index.html`؛ `schema: v4 -> v4, backup none`؛ `startup: tray=152 … ready=800`. في `elevated.log` سطر واحد (خدمة غير موجودة -> 14). مجلد المخرجات حُذف بعد القراءة.
- **الواجهة** — Debug `--devserver` مع `RESOURCELENS_DEVPORT` ومتصفح المعاينة، على مجلد بيانات فارغ خاص: بطاقة «التشغيل مع ويندوز» فيها مفتاح التشغيل التلقائي وحده (لا خيار «كمسؤول» ولا تحذير)؛ الحوار بالعربية والإنجليزية بنصّه وزرّيه؛ «ليس الآن» يغلقه؛ صف الإزالة في الإعدادات بحالة مصطنعة (‏`legacyTask` يُجيب `exists: true` في الصفحة فقط). الزر لم يُنقر على المهمة الحقيقية.

**الخدمات المسموحة على هذا الجهاز (297 خدمة، غير مرفوع، من سطر `elevated helper` في `--selftest`):**

| | التشغيل متاح | الإيقاف متاح | منها يقرره المساعد المرفوع | لكل مستخدم (مرفوضة) |
|---|---|---|---|---|
| قبل 1-م (`d0cc9bb`) | 262 | 224 | — | 24 |
| بعد 1-م | 252 | 210–211 | 84–87 | 24 |

العدد بين تشغيل وآخر يتغير مع الخدمات العاملة. العدد كما يراه المساعد **مرفوعاً** (حيث يقرأ المضيف ويطبّق `unverified`) يطبعه `--selftest-admin`: «غير مُتحقَّق».

### 3. سؤال المخططات: 22 أم 23؟

لم يتغير كود أي مخطط منذ خط الأساس (`git diff dab878e -- ui` لا يمس إنشاء المخططات). صفحة «الأداء» ترسم مخططاً لكل قرص ومحوّل شبكة وكرت شاشة، ومحوّل الشبكة يظهر فقط إن كان متصلاً أو له قراءة (`PerfMonitor.cs` نحو السطر 153: يُستبعد المحوّل غير المتصل بلا بايتات). لذلك العدد يتبع حالة الجهاز لحظة الفحص: في التشغيل الأول من جولة 1-م كان 23 ومنها `pfm-net0`، وفي الثاني 22 بلا `pfm-net0`. سطر `ui:` في `--check` صار يذكر معرّفات المخططات (`chartIds`) حتى يُقرأ الفرق مباشرة.

### 4. غير مُتحقَّق، وأوامر التحقق للمستخدم

| البند | لماذا |
|---|---|
| `--selftest-admin` كله: الأبناء المرفوعون، رفض `autostart.register` مرفوعاً (10)، التشغيل الجاف لإزالة المهمة، عدد الخدمات المسموحة مرفوعاً و`unverified`، كتابة التقرير في مساره الثابت | يحتاج رفعاً |
| رفض مفاتيح التشخيص في تشغيل مرفوع (رمز 2) | يحتاج رفعاً. جدول المفاتيح مختبر في `--selftest` بلا رفع |
| إزالة المهمة القديمة فعلاً بالزر (طلب UAC، ثم اختفاء المهمة)، والإلغاء، و`other-user` | يحتاج UAC، والمهمة الوحيدة هنا مهمة المستخدم الحقيقية (ممنوع لمسها) |
| إلغاء التثبيت يزيل المهمة | يحتاج إلغاء تثبيت وUAC |
| برنامج حماية من طرف ثالث في Windows Security Center | على الجهاز Windows Defender وحده (‏`windowsdefender://` و`%ProgramFiles%\Windows Defender\MsMpeng.exe`) |
| `DOTNET_STARTUP_HOOKS` لا يعمل في النشر المقلَّم | حسب وثائق .NET (‏`StartupHookSupport` معطّل مع التقليم)؛ لم يُجرَّب |
| إعادة ضبط `rl.span` مرة واحدة بعد تغيّر الأصل | بقراءة الكود؛ لم يُجرَّب على نسخة مثبتة |
| مثيلان عند الدخول ما دامت المهمة القديمة موجودة (مفتاح Run والمهمة معاً بعد `Repair`)، ويخرج الثاني بقفل المثيل الواحد | بقراءة الكود (`Program.cs`: `Mutex` باسم ثابت) |

**أوامر التحقق** (نافذة PowerShell **مرفوعة**، ومجلد بيانات خاص حتى لا تُمس نسختك العاملة؛ `Start-Process -Wait` لأن التطبيق من نوع Windows ولا ينتظره PowerShell وحده):

```powershell
$exe = "<مسار البناء>\publish\ResourceLens.exe"
$env:RESOURCELENS_DATADIR = "$env:TEMP\rl-admin-test"; New-Item -ItemType Directory -Force $env:RESOURCELENS_DATADIR | Out-Null
# 1) الاختبار المرفوع: المتوقع 0 وفي آخر التقرير RESULT OK
(Start-Process $exe -ArgumentList '--selftest-admin' -Wait -PassThru).ExitCode
Get-Content "$env:TEMP\resourcelens-selftest-admin.txt"
# 2) (اختياري) تشغيل/إيقاف خدمة حقيقية يدوية ثم إعادتها كما كانت
(Start-Process $exe -ArgumentList '--selftest-admin','--test-service=wmiApSrv' -Wait -PassThru).ExitCode
Get-Content "$env:TEMP\resourcelens-selftest-admin.txt"
# 3) مفاتيح التشخيص مرفوضة مرفوعاً: المتوقع 2 لكل منها، وسطر "start refused" لكل منها
foreach ($s in '--selftest', '--bench', '--probe-sensors', "--check=$env:TEMP\rl-admin-x\r.txt") { "$s -> " + (Start-Process $exe -ArgumentList $s -Wait -PassThru).ExitCode }
Select-String -Path "$env:RESOURCELENS_DATADIR\errors.log" -Pattern 'start refused'
Test-Path "$env:TEMP\rl-admin-x"   # المتوقع False
Remove-Item -Recurse -Force $env:RESOURCELENS_DATADIR
```

ثم بالبناء الجديد **مثبتاً** (المهمة القديمة على هذا الجهاز تخص نسختك المثبتة؛ مع `RESOURCELENS_DATADIR` لا ينظر التطبيق في المهمة أصلاً):

```powershell
schtasks /Query /TN ResourceLens            # قبل: المهمة موجودة
# افتح ResourceLens: يظهر حوار «مهمة بدء قديمة بصلاحيات المسؤول» مرة واحدة (أو الإعدادات › التشغيل مع ويندوز)
# «إزالة مهمة البدء القديمة» ← طلب UAC ← «نعم» ← رسالة «أُزيلت مهمة البدء القديمة»
schtasks /Query /TN ResourceLens            # بعد: «لا يمكن العثور على الملف المحدد» ورمز 1
Get-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Run -Name ResourceLens   # التشغيل التلقائي العادي باقٍ
Get-Content "$env:LOCALAPPDATA\ResourceLens\elevated.log" -Tail 3   # سطر autostart.unregister -> 0
```

### 5. الخطر المتبقي (F2) — موثَّق بقرار المستخدم

المساعد والتطبيق المرفوع كله عمليتا .NET. وقت التشغيل يقرأ قبل `Main` متغيرات بيئة (`DOTNET_*`، و`CORECLR_ENABLE_PROFILING`/`CORECLR_PROFILER`/`CORECLR_PROFILER_PATH` التي تحمّل profiler أصلياً)، والعملية المرفوعة تأخذ بيئتها من ملف المستخدم ومنه `HKCU\Environment`. برنامج خبيث يعمل بحساب المستخدم يستطيع ضبطها، فيُحمَّل كوده في أي عملية .NET يرفعها المستخدم بعد ذلك، ومنها ResourceLens. هذا ليس خاصاً بـ ResourceLens: Microsoft لا تعدّ الرفع بين عمليتين للمستخدم نفسه عبر UAC حدّاً أمنياً (UAC ليس security boundary)، وبرنامج بهذه القدرة يستطيع أصلاً استبدال الملف التنفيذي في مجلد التثبيت (س8). ما يقلل الأثر الآن: لا شيء من ResourceLens يعمل مرفوعاً دون طلب UAC يراه المستخدم (F1)، والتشغيل المرفوع يرفض مفاتيح التشخيص التي تكتب في مسار من سطر الأوامر. لم يُختر NativeAOT ولا ملف تنفيذي ثانٍ. و`RESOURCELENS_DATADIR` يقرؤه التطبيق المرفوع كله (لا المساعد) كما في 1.4.2: مسجَّل ولم يُغيَّر.

### 6. مشكلات واجهتها الجولة

- **انقطاعان** (خطأ شبكة، ثم حد الاستخدام). استؤنف من حالة الـ worktree، وصار العمل يُحفظ في commits صغيرة.
- **`--check` الأول بعد F1** أعطى ثلاثة أسطر `picture …: FAIL timed out` و16 مخططاً بلا مخططات صفحة «الأداء»: النافذة لم تكن تُرسم (WebView2 يتوقف عن الرسم حين تُغطّى النافذة، فلا تصل الصورة ولا تُنشأ المخططات). التشغيل التالي على البناء نفسه تقريباً (الفرق فحص في `--selftest` فقط) هو المذكور في 2.
- **`schtasks /Query /XML`** يطبع بصفحة ترميز الطرفية رغم رأس UTF-16 في النص: يُقرأ Latin1 وتُفحص عناصر ASCII فقط (المُنفِّذ بالـ SID، واسم ملف الأمر).
- لم يُثبَّت شيء، ولم تُضف تبعية، ولم يُمَسّ التطبيق المثبت ولا بياناته ولا مهمته ولا أي خدمة.

---

## 2026-12-09 — المرحلة 1: الأمان وتلافي العيوب

> الفرع `worktree-agent-a33db6842a60b7c31` على الأساس `02897e7`. الكود: `c454a84` ثم `d0cc9bb`؛ الوثائق في الـ commit التالي لهما. لم يُرفع شيء ولم يُدمج، ولم يُغيَّر رقم الإصدار ولا `CHANGELOG.md`. لا تبعية جديدة. لم يُقرأ شيء من Argus.
> كل الاختبارات على نسخ جديدة من `%TEMP%\rl-baseline-data` في مجلدات `%TEMP%\rl-p1-*` مع `RESOURCELENS_DATADIR`. لم يُشغَّل شيء مرفوعاً، ولم يظهر طلب UAC، ولم تُشغَّل خدمة ولم تُوقَف. النسخة المثبتة (‏PID 6204، تعمل مرفوعة فلا يُقرأ مسارها من حساب غير مرفوع) لم تُمَسّ. بصمة الملف الأصلي بعد كل الاختبارات: SHA-256 مطابقة (`909DABE6…FAAE`).

### 1. ما بُني

| بند المهمة | ما بُني | الملفات |
|---|---|---|
| 1. ACPI إعداداً | `AcpiThermal` (تلقائي/مفعّل/مغلق؛ التلقائي مغلق مع بطارية). إشعار لمرة واحدة للمرقّين إن كان ACPI مصدر الحرارة الوحيد (س5). التفاصيل: `ARCHITECTURE.md` القسم 12 | `Sensors.cs`، `SensorHub.cs`، `AppSettings.cs`، `Native.cs`، `TrayApp.cs`، `Api.cs`، `ui/safety.js` |
| 2. تقييد التنقل | `NavigationStarting` و`FrameNavigationStarting` لا يسمحان إلا بـ `https://resourcelens.app` (منذ 1-م `https://resourcelens.example`، F7)؛ النوافذ الجديدة والتنزيلات والأذونات مرفوضة؛ CSP على كل استجابة؛ رسائل الجسر من غير صفحة التطبيق مرفوضة. التفاصيل: القسم 10 | `MainForm.cs`، `ui/app.js` (`data-ph` بدل `onerror`) |
| 3. المساعد المرفوع | `--elevated-op` في الملف نفسه؛ جدول مغلق؛ تحقق كامل داخل المساعد؛ رمز الخروج هو القناة الوحيدة؛ تشغيل/إيقاف/إعادة تشغيل الخدمات انتقل إليه، ومعه `--register-task`/`--unregister-task` السابقان. العقد في القسم 2 أدناه | `ElevatedHelper.cs`، `ElevatedClient.cs`، `ServiceControl.cs`، `Autostart.cs`، `TaskManager.cs`، `Program.cs`، `Features.cs` |
| 4. نسخة قبل الترحيل | `user_version`؛ `BackupDatabase` + `journal_mode=DELETE` + `quick_check` قبل أي تغيير مخطط؛ أحدث نسختين؛ شرط مساحة؛ بلا نسخة لا ترحيل. التفاصيل: القسم 11 | `StoreBackup.cs`، `Store.cs`، `TrayApp.cs`، `Program.cs`، `Api.cs`، `ui/safety.js` |
| 5. استثناء العناوين | `TitleExcludedApps` (حتى 200)؛ العنوان لا يُقرأ أصلاً لتطبيق مستثنى؛ بطاقة «الخصوصية» | `Collector.cs`، `AppSettings.cs`، `Api.cs`، `ui/safety.js` |
| 6. الإيقاف المؤقت | 15 دقيقة، ساعة، حتى إعادة التشغيل، حتى الاستئناف (س9)؛ المؤقت والدائم يبقيان بعد إعادة التشغيل؛ `OnSample` يُستدعى لكل عينة مع `Recording`، فالقواعد والتنبيهات تعمل والوحدات لا تكتب | `RecordingPause.cs`، `Collector.cs`، `Features.cs`، `ModRules.cs`، `ModNet.cs`، `ModCounters.cs`، `TrayApp.cs`، `MainForm.cs`، `Api.cs`، `ui/safety.js` |
| 7. بدء التشغيل | قيس: الأيقونة كانت تنتظر `quick_check`. الآن الأيقونة أولاً و`Store` على خيط عامل، ونافذة مرحلة إن تجاوز ثانيتين | `TrayApp.cs`، `StartupTrace.cs`، `Store.cs` |
| 8. تحذير المهمة المرفوعة | نص `set.elevatedWarn` بالعربية والإنجليزية تحت الخيار (س8). مكان التثبيت لم يتغير. **أُزيل مع الخيار في 1-م (F1)** | `ui/i18n.js`، `ui/app.js` |
| الجسر | `priority`: خمس قيم فقط و`invalid` لغيرها (لا `realtime`)، ورفض العمليات الحرجة. `serviceControl`: الفعل من ثلاثة، والاسم بنمط، ثم المساعد. `openFileLocation` و`fileicon`: مسار محلي على حرف قرص فقط (لا `\\server`، لا `\\?\`). الطرق الجديدة: `pauseSet` (خمسة أوضاع)، `backupDelete` (اسم يطابق النمط حرفياً، داخل مجلد البيانات)، `acpiNoticeAnswer` (قيمة منطقية)؛ و`saveSettings` لا يغيّر `PausedUntil` ولا `AcpiNotice` | `TaskManager.cs`، `IconUtil.cs`، `Api.cs` |
| الاختبارات | `--check` يغطي الطرق الجديدة ورفض المدخلات والإيقاف الفعلي ومحاولات الخروج من الصفحة؛ `--selftest` أُضيفت إليه أربع مجموعات؛ `--selftest-admin` يغطي المساعد مرفوعاً؛ `--startup-trace` و`--probe-sensors --acpi=` | `AppCheck.cs`، `SelfTest.cs`، `SelfTestSafety.cs`، `StartupTrace.cs` |

### 2. المساعد المرفوع: العقد

- **سطر الأوامر:** `ResourceLens.exe --elevated-op <op> [<arg>]`، والمفتاح يجب أن يكون المعامل الأول. يُعالَج في أول سطر من `Program.Main` قبل الإعدادات والحاوية وأي شيء آخر. لا WebView2، لا نافذة، لا إعدادات، لا مجلد بيانات، لا SQLite.
- **الجدول المغلق** (`ElevatedHelper.Ops`): `service.start <name>`، `service.stop <name>`، `service.restart <name>`، `autostart.register` (بلا معاملات، ويشترط أن يكون المرفوع هو مستخدم سطح المكتب؛ **حُذف في 1-م**)، `autostart.unregister` (منذ 1-م: مهمة 1.4.x لهذا الحساب فقط، بعد التحقق). اسم العملية مطابق حرفياً. صفوف المراحل 5 و6 تُضاف بالشكل نفسه.
- **التحقق داخل المساعد** بالترتيب: العملية معروفة (10) ← عدد المعاملات تماماً، وكل معامل 1–512 حرفاً بلا محارف تحكم ولا `"` (11) ← مُحقِّق العملية النصي (لاسم الخدمة: 1–256 حرفاً من `[A-Za-z0-9 _-.$@(){}+,#&']` بلا مسافة في الطرفين) (11) ← الرفع (12) ← نفس المستخدم حيث يلزم (16) ← حالة النظام: الاسم يُطابَق بقائمة SCM ويُفتح بتهجئتها (14)، والسياسة تُقرأ من مقبض الخدمة نفسه (13) ← التنفيذ (0، أو 15 عند تجاوز المهلة، أو `0x10000|Win32`، أو 20).
- **قناة النتيجة:** رمز الخروج فقط. لا ملف ولا pipe ولا stdin ولا stdout ولا متغير بيئة. برنامج آخر يشغّل المساعد لا يحصل إلا على «نجح / سبب الرفض». ينهي نفسه بعد 50 ثانية مهما حدث.
- **سياسة الخدمات:** `ARCHITECTURE.md` القسم 9.8 (لا إيقاف للخدمات الأساسية والأمنية والمحمية ولخدمات `lsass` وأخواتها؛ لا تشغيل للمعطّلة ولخدمات الوصول عن بُعد؛ لا شيء لخدمات كل مستخدم وللمشغلات).
- **الطرف غير المرفوع:** تشغيل جاف بالدالة نفسها (لا UAC لما سيُرفض) ← داخل العملية إن كان مرفوعاً ← للخدمات محاولة بصلاحيات المستخدم ← `runas` بـ `ArgumentList` (طلب واحد في كل مرة، انتظار 60 ثانية). سجل `elevated.log`.

### 3. معايير الإنجاز: الأوامر والنتائج

الأرقام في 3.1–3.3 و3.6 وجدول اختيار طريقة النسخ وصف النسخ في الواجهة من البناء الأخير (`d0cc9bb`). الأرقام الأخرى (‏`--bench`، قياس الخلفية، اختبارات الترقية والإيقاف والعناوين وACPI) من البناء السابق (`c454a84`)؛ الفرق بينهما سطران في `ModRules.cs` (لا يمس مسار التسجيل إلا عند الإيقاف) وفحصان في `--selftest`.

**3.1 البناء** — `powershell -ExecutionPolicy Bypass -File build-setup.ps1`: رمز الخروج 0 في 34 ثانية، 0 أخطاء، والتحذير الوحيد MSB3277 كما في خط الأساس. `publish\ResourceLens.exe` ‏50,858,682 بايت (1.4.2: 49,101,498)، و`dist\ResourceLens-Setup.exe` ‏20,917,248 (1.4.2: 20,178,432).

**3.2 `--check`** — `$env:RESOURCELENS_DATADIR=<نسخة جديدة>; publish\ResourceLens.exe --check=<مجلد خارج المستودع>\report.txt`: رمز الخروج 0 في 149 ثانية؛ 69 سطر `ok` و0 `FAIL`؛ `ui: {"errors":[],"charts":23,"toast":""}`. منها: الطرق الجديدة الست؛ رفض `priority realtime` وفعل خدمة غير معروف واسم خدمة غير صالح واسم نسخة احتياطية وضع إيقاف غير معروف؛ `paused 17 s: ok (no row added to sys/proc/inst/events; modules received 4 samples; state kept through a settings save)`؛ المؤقت يُحفظ و«حتى إعادة التشغيل» لا يُحفظ؛ `resumed: ok (+3 samples)`؛ `leave the app: ok` (18 محاولة، الصفحة بعدها `https://resourcelens.app/index.html`، `eval refused/refused`)؛ `schema: v4 -> v4, backup none`. في `errors.log` خمسة أسطر `window: … refused`، وفي `elevated.log` سطر واحد (`service.stop "ResourceLensSelfTestNoSuchService" -> 14 (refused)`). مجلد المخرجات حُذف بعد القراءة.

**3.3 `--selftest`** — `publish\ResourceLens.exe --selftest` (مع `RESOURCELENS_DATADIR` خاص): رمز الخروج 0 في 9.4 ثانية، `RESULT OK`. المجموعات الجديدة: `inputs` 50 فحصاً (`battery=True, acpi thermal zone by default: not read`)، `pause` 18، `elevated helper` 67 (‏297 خدمة: التشغيل متاح لـ 262 والإيقاف لـ 224، و24 خدمة لكل مستخدم مرفوضة؛ الحساب هو مستخدم سطح المكتب)، `schema backup` 33 (نسخة 1,128 KB وترحيل 24 ms على قاعدة تركيبية).

`--selftest-admin`: لم يُشغَّل — «غير مُتحقَّق» (القسم 4).

**3.4 الكلفة** — `publish\ResourceLens.exe --bench`، بالتتابع في الجلسة نفسها مع 1.4.2 (الملف المنشور من `02897e7`):

| | 1.4.2 | المرحلة 1 |
|---|---|---|
| مسح العمليات (ms، ثلاث جولات) | 4.67 / 4.18 / 4.54 | 4.70 / 4.20 / 4.76 |
| `NtQuerySystemInformation` الخام | 4.2–5.0 | 4.2–5.0 |

لا فرق. (الجهاز أكثر انشغالاً من قياس المرحلة 0 حيث كان المسح 3.3–3.8 ms، لذلك قيس الاثنان معاً.)

قياس الخلفية بطريقة المرحلة 0 (القسم 5 أعلاه): السكربت نفسه يشغّل 1.4.2 والبناء الجديد **معاً**، كلٌّ على نسخة جديدة من البيانات و`--background`، تسخين 200 ثانية ثم نافذة 300 ثانية بقراءة كل 30 ثانية، ثم `--exit` لكلٍّ منهما؛ جولتان.

| | 1.4.2 — الجولة 1 | المرحلة 1 — الجولة 1 | 1.4.2 — الجولة 2 | المرحلة 1 — الجولة 2 |
|---|---|---|---|---|
| مدة النافذة | 309.5 ث | 309.5 ث | 309.7 ث | 309.7 ث |
| وقت المعالج | 1,188 ms | **1,063 ms** | 1,219 ms | **1,203 ms** |
| نسبة نواة واحدة | 0.384% | **0.343%** | 0.394% | **0.389%** |
| نسبة الجهاز | 0.0240% | **0.0215%** | 0.0246% | **0.0243%** |
| Working set | 59.4–77.9 MB | 59.2–79.5 MB | 66.9–77.4 MB | 67.9–80.3 MB |
| Private bytes | 28.6–34.1 MB | 29.7–34.6 MB | 29.2–33.6 MB | 34.1–38.1 MB |
| Private working set | 17.7–29.8 MB | 19.2–30.5 MB | 18.4–29.6 MB | 19.0–30.7 MB |
| الخيوط / المقابض عند البدء | 12 / 520 | 14 / 519 | 12 / 519 | 15 / 528 |

الخلاصة: المعالج في الجولتين أقل قليلاً من 1.4.2 أو مساوٍ له (الفرق أصغر من تباين المرحلة 0)، ويطابق خط الأساس (0.35% من نواة). الذاكرة في المدى نفسه؛ private bytes أعلى بنحو 4 MB في الجولة 2 وحدها، وprivate working set (ما يعرضه مدير المهام) لم يتغير. عند بدء النافذة خيطان أو ثلاثة أكثر (سببها لم يُفحص). المثيلان خرجا بـ `--exit` في الجولتين، والنسخة المثبتة بقيت تعمل بالـ PID نفسه (6204) قبل القياس وبعده.

**3.5 الترقية والنسخة الاحتياطية** (سكربت يبدأ البناء الجديد على نسخة جديدة، ينتظر، يخرج بـ `--exit`، ثم يقرأ الملف بـ Python ‏`sqlite3` للقراءة فقط):

| الاختبار | النتيجة |
|---|---|
| A. بيانات 1.4.2 كما هي (بصمة النسخة مطابقة) | الصفوف قبل: `sys` 36,510، `proc` 992,406، `iproc` 1,614,717، `inst` 6,472، `names` 448، `strings` 402، `events` 48؛ وبعد: كلها ≥ قبل. `user_version` 0←4، أعمدة `sys` 30، **لا نسخة** (لا تغيير مخطط). `settings.json`: المفاتيح 32 بقيمها، وأُضيفت `acpiThermal` و`acpiNotice` و`titleExcludedApps` و`pausedUntil` |
| B. الملف نفسه مُعاداً إلى v3 (‏184,152,064 بايت) | السجل: `schema v3 -> v4; backup history.backup-v3-… (175 MB in 1483 ms), migration 39 ms`. النسخة: `quick_check` = ok في 542 ms، الصفوف مطابقة، `user_version` 0 (أي v3 كما كانت)، الفهرس القديم موجود فيها، ولا ملفات `-wal`/`-shm`. التشغيل الثاني: لا نسخة |
| C. v3 مع مجلد باسم `history.backup.tmp` (الكتابة تفشل) | السجل: `left unchanged … write-failed: Access … denied`. التطبيق استمر يسجّل (+4 صفوف `sys`)، والمخطط لم يتغير |
| D. v2 (لا يمكن التسجيل فيه كما هو) مع المانع نفسه | رسالة «ResourceLens» ظهرت بعد 1,546 ms، رمز الخروج 3، الملف لم يُمَس، سطران في السجل. بعد إزالة المانع: `schema v2 -> v4; backup … (177 MB in 1842 ms), migration 60 ms`، الصفوف محفوظة، 30 عموداً، نسخة v2 تجتاز `quick_check` |

**اختيار طريقة النسخ** — سكربت Python (‏`sqlite3` 3.45.3، لا مكتبة التطبيق) على نسخة جديدة من بيانات 1.4.2 (161 MB)، مرتين:

| | الزمن | الحجم | `quick_check` للنتيجة |
|---|---|---|---|
| `VACUUM INTO` | 702 / 652 ms | 143,925,248 بايت (مضغوط) | ok في 460 / 468 ms |
| Online backup API | 458 / 403 ms | 161,447,936 بايت | ok في 522 / 524 ms |

الاثنان متسقان وقريبان. اعتُمد `BackupDatabase` (الثاني): أسرع هنا، ويعمل من الاتصال المفتوح بلا مسار داخل نص SQL. في التطبيق نفسه (اختبار B) استغرقت النسخة مع `journal_mode=DELETE` و`quick_check` وإعادة التسمية 1,483 ms لملف 184 MB.

**3.6 زمن بدء التشغيل** (`--startup-trace=<file>`، ms من بدء العملية؛ `--background` على نسخة جديدة؛ ثلاث مرات لكل بناء):

| العلامة | 1.4.2 (ملف 1.4.2 مع العلامات فقط) | المرحلة 1 |
|---|---|---|
| `settings` | 271 / 125 / 132 | 137 / 128 / 147 |
| **`tray` (ظهور الأيقونة)** | **1,324 / 1,084 / 1,095** | **176 / 150 / 166** |
| `db check` (نهاية `quick_check`) | 1,189 / 974 / 993 | 1,012 / 991 / 1,005 |
| `ready` | 1,328 / 1,088 / 1,098 | 1,158 / 1,100 / 1,105 |
| `rec: first stored sample` | 4,277 / 2,654 / 6,057 | 4,396 / 2,824 / 6,254 |

الأيقونة تظهر الآن قبل فحص الملف بنحو 0.85–1.15 ثانية؛ والجاهزية الكاملة كما كانت (الفحص نفسه لم يتغير). أول عينة مخزنة تتبع توقيت الفاصل (5 ثوانٍ) لا البدء. «1.4.2 مع العلامات» = شجرة `02897e7` مع `StartupTrace` فقط، مبنية في مجلد مؤقت. الأمر: سكربت يشغّل `--background --startup-trace=<file>` على نسخة جديدة لكل مرة، ينتظر 14 ثانية، ثم `--exit`.

ومن الاختبارات أعلاه (البناء الجديد): بلا ترحيل الأيقونة عند 137–182 ms وجاهز عند 838–1,129 ms؛ مع نسخة وترحيل v3 جاهز عند 2,607 ms (النسخة 1,490 ms)، وv2 عند 3,150 ms. نافذة المرحلة تظهر فقط بعد ثانيتين.

**3.7 بقية الاختبارات**

| الاختبار | الأمر | النتيجة |
|---|---|---|
| الإيقاف عبر إعادة التشغيل | سكربت: `settings.json` بقيمة `pausedUntil`، تشغيل `--background` لـ 25 ثانية، عدّ الصفوف في كل جداول `history.db` و`features.db` | مؤقت 10 دقائق: التشغيل الأول والثاني موقوفان (0 صفوف جديدة). مؤقت انتهى والتطبيق مغلق: سجّل. يدوي ×2: موقوف. `--paused`: موقوف، والتشغيل التالي بلا المفتاح سجّل. قيمة بعد 30 يوماً: موقوف وقُيّدت إلى ساعة في الذاكرة |
| استثناء العناوين | تشغيلان مع التطبيق نفسه في المقدمة؛ في الثاني اسمه في `titleExcludedApps` | الأول 6 صفوف كلها بعنوان؛ الثاني 5 صفوف بلا عنوان. القائمة بقيت في `settings.json` |
| ACPI على هذا الجهاز (فيه بطارية) | `--probe-sensors` ثم `--probe-sensors --acpi=on` | الافتراضي: `battery: True; acpi thermal zone: not read (automatic)`، المصادر `pdh, amd-adl, d3dkmt(1)`، حرارة المعالج من `amd`. مع التفعيل: `pdh, acpi, amd-adl, d3dkmt(1)` |
| حجب التنقل | `--check` (سطر `leave the app`) | 18 محاولة، الصفحة بقيت `https://resourcelens.app/index.html`، `eval` و`new Function` مرفوضان، 10 مخالفات CSP مسجلة، و5 أسطر `navigation … refused` في `errors.log` |
| الواجهة | Debug `--devserver` مع `RESOURCELENS_DEVPORT` ومتصفح المعاينة، على نسخة بيانات خاصة | قائمة الإيقاف والشارة والسطر الكهرماني والبطاقة والاستئناف؛ صف ACPI؛ حوار ACPI وزر التفعيل (أُضيف المصدر `acpi`، وحالة الإشعار 2)؛ أقفال الخدمات وأسبابها؛ الواجهة الإنجليزية بلا مفاتيح خام، ومفاتيح ar/en متماثلة؛ نص التحذير تحت خيار البدء كمسؤول. صف «نسخ احتياطية من السجل» على نسخة v3 بعد ترقيتها: عنصر واحد (الاسم، التاريخ، 176 MB، «بنية الإصدار 3»)، «حذف» ← تأكيد باسم الملف ← حُذف الملف من المجلد واختفى الصف |

### 4. غير مُتحقَّق، وأوامر التحقق للمستخدم

| البند | لماذا لم يُتحقَّق |
|---|---|
| `--selftest-admin` كله، ومنه المساعد مرفوعاً (الرموز 10 و11 و14 و13 من مساعد مرفوع فعلاً) | يحتاج رفعاً؛ القيد يمنع طلب UAC |
| مسار `runas` من الواجهة: ظهور طلب UAC، الإلغاء (`uac-cancelled`)، طلب واحد في كل مرة (`busy`) | يحتاج UAC |
| تشغيل خدمة حقيقية وإيقافها وإعادة تشغيلها عبر المساعد، ونجاح المحاولة المباشرة لخدمة تسمح للمستخدم | القيد يمنع لمس الخدمات |
| `autostart.register` / `autostart.unregister` عبر المساعد (خيار «البدء مع Windows كمسؤول»؛ **الخيار و`register` حُذفا في 1-م**)، وفحص «نفس المستخدم» داخل عملية مرفوعة | يحتاج رفعاً. غير المرفوع منه مختبر: الرفض قبل النظر (12)، والحساب الحالي هو مستخدم سطح المكتب |
| الرفع بحساب مدير آخر (الرمز 16) | لا حساب ثانٍ على الجهاز |
| التطبيق كله مرفوعاً (`restartAsAdmin` والمهمة) مع الكود الجديد: مسار «داخل العملية» في `ElevatedClient`، وETW وLenovo | يحتاج رفعاً |
| إشعار ACPI على جهاز مصدره الوحيد ACPI | لا جهاز كهذا. الحوار وزره وحالته اختُبرت في الواجهة (خادم التطوير) بحالة مصطنعة، وقاعدة التقييم بالقراءة فقط |
| جهاز بلا بطارية (التلقائي = مفعّل) | لا جهاز كهذا. `--probe-sensors --acpi=on` أثبت أن المصدر يُضاف عند التفعيل |
| امتلاء القرص فعلاً أثناء النسخة | مُحاكى في `--selftest` بمساحة حرة مُدخلة، وفشل الكتابة بمجلد يحمل اسم الملف المؤقت؛ لا قرص ممتلئ حقيقي |
| سلوك CSP في WebView2 أقدم من المثبت هنا | نسخة واحدة على الجهاز |

**أوامر التحقق للمستخدم** (من نافذة PowerShell **مرفوعة**؛ مجلد بيانات خاص حتى لا تمس نسختك العاملة؛ الأمر الثاني يشغّل خدمة `wmiApSrv` ويوقفها ثم يعيدها إلى حالتها، وهي خدمة «WMI Performance Adapter» اليدوية):

```powershell
$env:RESOURCELENS_DATADIR = "$env:TEMP\rl-admin-test"; New-Item -ItemType Directory -Force $env:RESOURCELENS_DATADIR | Out-Null
& "<مسار البناء>\publish\ResourceLens.exe" --selftest-admin; $LASTEXITCODE
Get-Content "$env:TEMP\resourcelens-selftest-admin.txt"
& "<مسار البناء>\publish\ResourceLens.exe" --selftest-admin --test-service=wmiApSrv; $LASTEXITCODE
Get-Content "$env:TEMP\resourcelens-selftest-admin.txt"
Remove-Item -Recurse -Force $env:RESOURCELENS_DATADIR
```

المتوقع: `RESULT OK` ورمز 0، وفي مجموعة `elevated helper (elevated)` كل سطر `ok`. (منذ 1-م لا يمس `--selftest-admin` مهمة الدخول، والأوامر المحدّثة في قسم «مراجعة المرحلة 1» أعلاه، بـ `Start-Process -Wait` لأن PowerShell لا ينتظر تطبيق Windows إذا شُغّل بـ `&`.)

ثم يدوياً، بالبناء الجديد مثبتاً (أو بمجلد بيانات خاص): صفحة الخدمات ← «إيقاف» لخدمة يدوية تعمل ← طلب UAC باسم ResourceLens، تفاصيله `--elevated-op service.stop <الاسم>` ← «لا» ← رسالة «أُلغي» محايدة؛ ثم «نعم» ← تتوقف الخدمة. وفي `elevated.log` سطر لكل طلب.

### 5. انحرافات عن الوثائق وأسبابها

الوثائق صُحّحت لتطابق الكود (`ARCHITECTURE.md` الأقسام 2 و5 و7 و8 و9–12 و18؛ `DESIGN.md` 4–5؛ `RULES.md` 3 و7؛ `docs/DEVELOPMENT.md`).

| الوثيقة قالت | المبني | السبب |
|---|---|---|
| `--register-task`/`--unregister-task` يبقيان كما هما (ARCH 9.4) | حُذفا وصارا `autostart.register`/`unregister` في جدول المساعد | المهمة طلبت تعميم السابقة لا تكرارها. لا مستدعي آخر لهما (بحث في المستودع والمثبِّت) |
| «ليس في قائمة حماية للإيقاف» (ARCH 9.4) | سياسة كاملة بقواعد للتشغيل أيضاً، وقراءة `LaunchProtected` من المقبض (ARCH 9.8) | المهمة طلبت سياسة قابلة للدفاع عنها |
| `runas` مباشرة | للخدمات: محاولة بصلاحيات المستخدم أولاً، ثم UAC عند `ACCESS_DENIED` فقط | بعض الخدمات تسمح للمستخدم؛ لا داعي لطلب UAC. لا صلاحية زائدة |
| انتظار 30 ثانية؛ رموز حتى 20 | 60 ثانية للعميل و50 للمساعد؛ رمزان جديدان 15 (مهلة) و16 (مستخدم آخر) | إيقاف خدمة ثم تشغيلها قد يأخذ 2×20 ثانية |
| الاحتفاظ بأحدث نسخة احتياطية فقط | أحدث نسختين | نسخة ما قبل ترقية معيبة يجب أن تبقى بعد الترقية التي تصلحها |
| `features.db` يُنسخ معها (اقتراح) | لا يُنسخ | مخططه خارج هذا المسار، وجداول الوحدات بـ `IF NOT EXISTS` |
| `VACUUM INTO` أو `BackupDatabase`، يُحسم بالقياس | `BackupDatabase` | القياس في 3.5: الاثنان متقاربان؛ الثاني من الاتصال المفتوح بلا مسار في نص SQL |
| أي ملف يحتاج تغييراً يُنسخ أولاً | ملف 1.4.2 مكتمل يُختم رقمه (`user_version`) بلا نسخة | الختم ليس تغيير مخطط (صفحة الرأس فقط)؛ نسخ 161 MB عند كل مستخدم بلا سبب كلفة بلا فائدة. مسجَّل للمراجع |
| لا يُنقل شيء من خيط الواجهة إلا بقياس | `Store` على خيط عامل والأيقونة أولاً | القياس أظهر أن الأيقونة تنتظر `quick_check` نحو ثانية |
| `ui/privacy.js`؛ درع على أزرار UAC؛ حذف `#svAdmin`؛ الشارة تستأنف؛ عناصر بأيقونات؛ `.note` لـ ACPI | `ui/safety.js`؛ بلا درع؛ `#svAdmin` بنص جديد؛ الشارة تفتح القائمة؛ عناصر بلا أيقونات؛ الحالة في التلميح | الأسباب في `DESIGN.md` القسمين 4 و5 |
| المهمة: يُسمح بأصل خادم التطوير في WebView2 | لا يُسمح | خادم التطوير يُفتح في متصفح عادي ولا يمر بـ WebView2 |
| `Features.Register(new X())` | `Features.Register(() => new X())` | مُهيِّئات الوحدات تعمل في وضع المساعد المرفوع أيضاً |
| — (ليس في التصميم) | CSP على كل استجابة؛ رفض رسائل الجسر من غير الصفحة؛ رفض التنزيل والأذونات | ما «يمكن للصفحة أن تصل إليه» حسب نص المهمة |
| — | `ModRules` لا يكتب سجل نشاطه (`rules_events`) أثناء الإيقاف، ولا لأحداث يطلقها المستخدم نفسه | السجل تاريخ أيضاً (أي تطبيق عمل ومتى). الاختيار الأكثر تحفظاً |
| — | «حتى إعادة التشغيل» ينتقل إلى المثيل التالي حين يعيد التطبيق تشغيل نفسه (`--paused`) | إعادة تشغيل المراقب أو الإصلاح ليست «إعادة تشغيل» يقصدها المستخدم |
| — | الإيقاف المؤقت المخزَّن يُقيَّد بساعة عند التحميل | قيمة بعيدة في `settings.json` (تعديل يدوي أو تغيير ساعة الجهاز) لا تُبقي التسجيل موقوفاً أياماً |

### 6. نقاط للمراجعة الأمنية (1-م)

1. **(عولج في 1-م: حُذف `autostart.register` والخيار، قرار المستخدم)** **`autostart.register` يطلبه أي برنامج تحت الحساب نفسه**: يظهر طلب UAC باسم ResourceLens، والموافقة تنشئ المهمة المرفوعة التي تشغّل ملفاً في مجلد يكتب فيه المستخدم (س8) عند كل دخول. هذا كان قائماً في 1.4.2 بـ `--register-task`، فلا تراجع، لكنه أوسع أثر في الجدول (س20).
2. **قوائم الخدمات اجتهاد**: خدمات الحماية من طرف ثالث غير المحمية بـ `LaunchProtected` ولا المذكورة بالاسم يمكن إيقافها (بعد UAC).
3. **سجل التدقيق** يكتبه الطرف غير المرفوع فقط؛ تشغيل المساعد مباشرة من برنامج آخر لا يظهر فيه (المساعد لا يكتب سجلاً بقصد: لا ملف يكتبه مرفوعاً في مجلد المستخدم).
4. **استخراج المكتبات الأصلية** إلى `%TEMP%\.net\ResourceLens\<hash>\` (مجلد يكتب فيه المستخدم) عند كل تشغيل، ومنه المساعد. المساعد لا يحمّلهما؛ التطبيق المرفوع كله يحمّل `e_sqlite3.dll` من هناك. من صنف س8.
5. **`IconUtil.IsLocalFile` نصي**: حرف قرص مربوط بمشاركة شبكة (`Z:\`) يُعدّ محلياً، فقد تُلمس المشاركة عند طلب أيقونة أو فتح المجلد.
6. **`restartAsAdmin`** ما زال طريقة في الجسر (يطلب UAC لإعادة تشغيل التطبيق مرفوعاً). الصفحة الآن مقيدة بالتنقل وCSP، لكن الطريقة نفسها لم تتغير.
7. **`DevServer`** (Debug فقط) يقدّم الواجهة بلا CSP على `localhost`.
8. **ختم `user_version` بلا نسخة** لملفات 1.4.2 المكتملة (البند في القسم 5).
9. **العناوين المسجلة قبل الاستثناء تبقى** في السجل (مذكور في الواجهة). و`knownApps` يقرأ أسماء التطبيقات ووصفها من السجل لا العناوين.
10. **`Native.HasBattery`** يعدّ «غير معروف» بطارية (فيغلق ACPI تلقائياً)، والإشعار لمرة واحدة يعتمد على وجود `cpu_temp` سابقة في `sys`.
11. **نافذة الفحص ثم التنفيذ** في المساعد: السياسة تُقرأ من المقبض نفسه قبل الأمر بأجزاء من الثانية؛ تغيير الخدمة بينهما يحتاج صلاحية مدير أصلاً.
12. **`ArgumentList` مع `runas`**: الاقتباس اختُبر عبر `ShellExecuteEx` بلا `runas` (فحص `shell-started child` في `--selftest`)، لا مع `runas` نفسه.
13. **فقاعات الدرج من مثيلات الاختبار** (مثل «تم تحديث السجل») تظهر للمستخدم أثناء الاختبارات؛ ليست خطراً لكنها مربكة.
14. **الملف المنشور أكبر بـ 1.75 MB** (50,854,586 مقابل 49,101,498 بايت). السبب لم يُحدَّد (الكود المضاف وحده لا يفسّره على الأرجح؛ ربما أنواع إضافية أبقاها المقلِّم).

### 7. مشكلات واجهتها المرحلة

- **`--exit` ينتظر كل عمليات `ResourceLens`** بالاسم حتى 30 ثانية، ومنها النسخة المثبتة التي لا تخرج (سلوك قديم في `Program.RequestExit`). سكربتات الاختبار صارت تنهي عملية `--exit` الخاصة بها بعد خروج مثيلها. لم يُغيَّر في الكود (خارج النطاق؛ يستحق مهمة).
- **`ExecuteScriptAsync` معفى من CSP**: اختبار `eval` الأول مرّ بالخطأ؛ نُقل إلى `setTimeout` داخل الصفحة فصار `refused/refused`.
- **PowerShell 5.1**: ملفات `.ps1` بلا BOM تُقرأ ANSI فتفسد المسارات العربية (صارت السكربتات تأخذ المسار من `Get-Location`)، والنص متعدد الأسطر إلى `git commit` يُمرَّر معاملات (صارت الرسالة في ملف و`-F`).
- **انقطاع الجلسة** بحد الاستخدام في منتصف الواجهة؛ استؤنف من الحالة المحفوظة، ثم قُسّم العمل في commits.
- لم يُثبَّت شيء، ولم تُضف تبعية، ولم يُمَسّ التطبيق المثبت ولا بياناته ولا أي خدمة.

---

## 2026-12-09 — المرحلة 0: خط الأساس والوثائق

### 1. البيئة

| البند | القيمة | الأمر |
|---|---|---|
| .NET SDK | 10.0.402 (الوحيد المثبت) | `dotnet --list-sdks` |
| Windows | Windows 11 Home، ‏10.0.26200، ‏64 بت | `Get-CimInstance Win32_OperatingSystem` |
| الجهاز | LENOVO 83E1، ‏AMD Ryzen Z1 Extreme، ‏AMD Radeon Graphics (مدمج)، 16 معالجاً منطقياً، ‏12.7 GB ذاكرة، **فيه بطارية** | `Get-CimInstance Win32_ComputerSystem` / `Win32_Processor` / `Win32_Battery` |
| الصلاحية | نافذة غير مرفوعة | — |

لم يُسجَّل هل كان الجهاز على الكهرباء أم على البطارية أثناء القياس، ولا خطة الطاقة. وكانت النسخة المثبتة من ResourceLens تعمل طوال القياس (لم تُوقَف حسب القيد)، ومعها جلسة العمل هذه؛ فالأرقام مقاسة على جهاز غير خامل.

### 2. البناء (1.4.2 دون تعديل)

الأمر: `powershell -ExecutionPolicy Bypass -File build-setup.ps1`

| البند | النتيجة |
|---|---|
| رمز الخروج | 0، في 38 ثانية |
| نشر التطبيق | تحذير واحد: `MSB3277` (تعارض إصدارَي `WindowsBase` ‏4.0.0.0 و5.0.0.0 عبر `Microsoft.Web.WebView2.Wpf.dll`). لا أخطاء |
| بناء المثبِّت | `0 Warning(s)`، `0 Error(s)` |
| `publish\ResourceLens.exe` | 49,101,498 بايت (46.8 MB) |
| `dist\ResourceLens-Setup.exe` | 20,178,432 بايت (19.2 MB) |
| `dist\payload\ResourceLens.exe.gz` | 20,111,349 بايت |

### 3. نسخة البيانات

نُسخت من `%LOCALAPPDATA%\ResourceLens` (قراءة فقط) بينما النسخة المثبتة تعمل، فنُسخت ملفات `-wal` و`-shm` معها.

| المجلد | الغرض | المحتوى |
|---|---|---|
| `%TEMP%\rl-baseline-data` | **النسخة الأصلية. لم يفتحها أي برنامج.** تُنسخ إلى مجلد جديد قبل كل اختبار ترقية | `history.db` ‏161,427,456 + `-wal` ‏4,342,512 + `-shm` ‏32,768؛ `features.db` ‏61,440 + `-wal` ‏16,512 + `-shm` ‏32,768؛ `settings.json` ‏918 بايت |
| `%TEMP%\rl-baseline-run` | نسخة العمل التي شُغّلت عليها كل الفحوص أدناه (تغيّرت بها) | بعد التشغيل: `history.db` ‏162,295,808 بايت بلا ملف `-wal` (إغلاق نظيف) |

- SHA-256 لـ `history.db` في النسخة الأصلية: `909DABE6CC37CF5BEC6AA9E96D9730D209A02BAAE10B5A5FF89AC192AE29FAAE` (أُعيد حسابه في نهاية المرحلة: لم يتغير).
- **لم تُنسخ** عمداً `rules.json` و`network.json` و`counters.json`: مثيل الاختبار كان سيطبّق قواعد العمليات وخطة الطاقة على الجهاز الحقيقي. (مثيل الاختبار أنشأ `network.json` و`counters.json` بالقيم الافتراضية في نسخة العمل.)
- مجلد `%TEMP%` قد يُنظَّف. إن فُقدت النسخة تُعاد بالطريقة نفسها، وأرقام الصفوف أدناه تصير مرجعاً تقريبياً لا مطابقاً.

سلامة النسخة (بـ `sqlite3` المدمج في Python الموجود على الجهاز، دون أي أداة جديدة؛ على نسخة العمل قبل أول تشغيل للتطبيق عليها، لا على النسخة الأصلية):

| البند | القيمة |
|---|---|
| `PRAGMA quick_check` | `ok` للملفين |
| `journal_mode` / `auto_vacuum` / `page_size` / `page_count` | `wal` / 2 (INCREMENTAL) / 4096 / 39,416 |
| `PRAGMA user_version` | **0** (التطبيق لا يستخدمه) |
| صفوف `history.db` | `sys` ‏36,510 (30 عموداً)؛ `proc` ‏992,406؛ `iproc` ‏1,614,717؛ `inst` ‏6,472؛ `names` ‏448؛ `strings` ‏402؛ `events` ‏48 |
| الفهارس | `events_ts`، `inst_nid`، `proc_nid_ts`، `sys_boot` |
| المدى الزمني | 29.03 يوماً، 18 إقلاعاً |
| صفوف `features.db` | `network_seen` ‏112؛ `network_events` ‏15؛ `rules_events` ‏52؛ `counters_def` ‏0؛ `counters_data` ‏0 |

ملاحظة: في مجلد بيانات المستخدم ملف `history.damaged-20261016-022159.db` (39.9 MB) ومجلد `stale-wal-20261016-165814`. أي أن تلفاً وقع فعلاً في 2026-10-16 وعالجه التطبيق. هذا يرفع أهمية النسخة الاحتياطية قبل الترحيل (م1.4).

### 4. الفحوص على نسخة العمل

في كل الأوامر: `$env:RESOURCELENS_DATADIR = "$env:TEMP\rl-baseline-run"` أولاً.

**`publish\ResourceLens.exe --selftest`** — رمز الخروج 0 في 2.1 ثانية. السطر الأخير `RESULT OK`. مسح 242 عملية في 4.9 ms. ‏`admin False`. ‏ETW لا يعمل («Administrator rights required») وهذا متوقع بلا رفع.

**`publish\ResourceLens.exe --check=<مجلد مؤقت>\report.txt`** — رمز الخروج 0 في 99.4 ثانية.

| البند | النتيجة |
|---|---|
| أسطر `api …: ok` | 33 (32 دالة قراءة + `saveSettings`). لا سطر `FAIL` |
| أخطاء JavaScript | `ui: {"errors":[],"charts":23,"toast":""}` |
| تقدير التصدير | `{"samples":36513,"summary":249400,"full":9271580}` |
| التصدير الفعلي | JSON ملخص 270,806 بايت؛ JSON كامل 8,779,647 بايت؛ CSV ناجح (72,204,214 بايت) |
| الإعدادات | `settings round-trip: ok` |
| الشاشة العائمة | `shown and hidden` |
| أثر جانبي | لا `errors.log` ولا `history.damaged-*` في نسخة العمل |

ما تغطيه `--check` من الـ API: الدوال الـ18 للقراءة في الأساس، و5 من `network.`، و6 من `rules.`، و3 من `counters.`، و`exportEstimate`، والتصدير، و`saveSettings`، وفتح الصفحات الـ12 (قائمة `AppCheck.Pages`؛ التقرير لا يكتب سطراً لكل صفحة). **ما لا تغطيه**: كل دوال تغيير الحالة (`kill`، `priority`، `serviceControl`، `startupSet`، `network.block`، `rules.save`…)، ومن دوال القراءة: `network.blocked` و`counters.objects` و`counters.items` و`counters.explain` و`counters.validate`.

ملفات التصدير ولقطة `check-overlay.png` (لقطة من الشاشة) حُذفت بعد قراءة التقرير لأنها بيانات خاصة.

**`publish\ResourceLens.exe --bench`** — ثلاث مرات، رمز الخروج 0، نحو ثانيتين لكل مرة. التقرير في `%TEMP%\resourcelens-bench.txt`. زمن الجدار لكل نداء (ms):

| المكوّن | التشغيل 1 | التشغيل 2 | التشغيل 3 | تخصيص لكل نداء |
|---|---|---|---|---|
| مسح العمليات (`ProcessScanner.Scan`) | 3.30 | 3.81 | 3.75 | 50.2 KB |
| `NtQuerySystemInformation` الخام | 3.16 | 3.67 | 3.12 | — |
| `GlobalMemoryStatusEx` | 0.00 | 0.00 | 0.00 | — |
| `GetPerformanceInfo` | 0.02 | 0.02 | 0.02 | — |
| أوقات النظام + الذاكرة | 0.03 | 0.07 | 0.06 | — |
| PDH للقرص | 0.05 | 0.03 | 0.04 | 0.1 KB |
| PDH لمحركات كرت الشاشة | 0.19 | 0.21 | 0.22 | 4.3 KB |
| `NetworkInterface` المُدار (للمقارنة فقط؛ المسجِّل يستخدم PDH) | 7.96 | 7.87 | 7.94 | 47.5 KB |

`--bench` لا يقيس نسبة المعالج ولا الذاكرة للتطبيق العامل، وأعمدة وقت المعالج فيه بدقة 15.6 ms فلا تصلح للمقارنة؛ لذلك قيس التشغيل في الخلفية مباشرة (البند التالي).

**`publish\ResourceLens.exe --probe-sensors`** — رمز الخروج 0 في 4.1 ثانية. التقرير في `%TEMP%\resourcelens-sensors.txt`.

| البند | النتيجة |
|---|---|
| المصادر | `pdh, amd-adl, d3dkmt(1)`؛ التهيئة 414 ms |
| زمن القراءة | 8.4 ثم 5.1 ثم 2.3 ms |
| مصدر حرارة المعالج | `amd` (‏ADL)، **لا ACPI** |
| مناطق ACPI | منطقة واحدة `TZ01`، قيمتها ثابتة في القراءات الثلاث (62.1) بينما حرارة ADL تتحرك (52، 50، 49) |

الدلالة لـ م1.1: على هذا الجهاز إغلاق ACPI لا يُفقد حرارة المعالج، ومنطقته الوحيدة لا تتحرك (فتُستبعد أصلاً بفلتر الاستقرار بعد 5 دقائق). أثر الإغلاق على جهاز مصدره الوحيد ACPI لا يمكن اختباره هنا (س5).

### 5. قياس التشغيل في الخلفية (مرجع معيار الإنجاز 4)

الطريقة: سكربت PowerShell مؤقت يشغّل `publish\ResourceLens.exe --background` على نسخة العمل، ينتظر مدة تسخين، ثم يقرأ `TotalProcessorTime` والذاكرة كل 30 ثانية لمدة 300 ثانية، ثم يُنهي مثيل الاختبار بـ `--exit` (المقيَّد بنطاق `RESOURCELENS_DATADIR`). الإعدادات إعدادات المستخدم المنسوخة (الفاصل 5 ثوانٍ). النافذة مغلقة.

| | القياس 1 (تسخين 90 ث) | القياس 2 (تسخين 200 ث) |
|---|---|---|
| مدة النافذة | 310.4 ث | 310.5 ث |
| وقت المعالج في النافذة | 7,766 ms | **1,078 ms** |
| نسبة نواة واحدة | 2.50% | **0.347%** |
| نسبة الجهاز (16 معالجاً منطقياً) | 0.156% | **0.0217%** |
| ملاحظة | **يشمل مرور الصيانة الأول** (يبدأ بعد دقيقتين من التشغيل): 6,719 ms بين الثانية 31 و62 | حالة مستقرة، بلا صيانة |
| Working set | 56.6–76.4 MB | 59.4–70.3 MB |
| Private bytes | 25.9–33.5 MB | 30.2–37.7 MB |
| Private working set | 19.8–29.4 MB | 19.3–28.4 MB |
| الخيوط / المقابض عند بدء النافذة | 15 / 494 | 14 / 507 |

- الحالة المستقرة في القياس 1 بعد الصيانة (من الثانية 93 إلى 310): 703 ms في 217 ث = 0.32% من نواة = 0.020% من الجهاز. يطابق القياس 2.
- **خط الأساس المعتمد للمقارنة**: حالة مستقرة **0.35% من نواة واحدة ≈ 0.022% من الجهاز**؛ ومرور صيانة ساعي يكلّف نحو **6.7 ثانية معالج** على قاعدة بيانات بهذا الحجم؛ و private working set بين 19 و29 MB.
- متوسط الساعة **محسوب لا مقاس**: ‏(3.47 + 6,719 ÷ 3,600) ms لكل ثانية ≈ 0.53% من نواة ≈ 0.033% من الجهاز.
- مرجع: النسخة المثبتة (إصدارها «غير مُتحقَّق»، تعمل منذ ساعة) في نافذة القياس 1: ‏938 ms = 0.302% من نواة = 0.0189% من الجهاز؛ working set ‏25.7 MB، private ‏39.1 MB، private working set ‏15.0 MB. وفي نافذة القياس 2: ‏7,781 ms، ويُرجَّح أن السبب مرور صيانتها الساعي الذي يقع وقته داخل النافذة (استنتاج من وقت بدئها، لا مشاهدة مباشرة).
- بعد كل قياس: مثيل الاختبار خرج بطلب `--exit`، والنسخة المثبتة بقيت تعمل بالـ PID نفسه.

**مقارنة بالمعلن** (`README.md` السطر 17: «نحو 0.03% من المعالج وأقل من 50 MB»): رقم المعالج يطابق المقاس (0.022% مستقراً، ونحو 0.033% مع الصيانة محسوباً). رقم الذاكرة يصح بمقياس private working set (وهو ما يعرضه مدير المهام)، وبمقياس working set للنسخة المثبتة بعد ساعة تشغيل (25.7–39.9 MB)؛ أما working set لمثيل حديث التشغيل فكان 57–76 MB. الوثيقة لا تحدد أي مقياس تقصد.

**كيف تُعاد المقارنة في المراحل القادمة**: الأوامر نفسها، على الجهاز نفسه، على نسخة جديدة من `%TEMP%\rl-baseline-data`، بتسخين 200 ثانية ونافذة 300 ثانية، مرتين على الأقل. التباين بين القياسين هنا في الحالة المستقرة: 0.32% و0.35% من نواة؛ فرقٌ أصغر من ذلك لا يُعدّ تغيراً.

### 6. ما لم يُتحقَّق منه («غير مُتحقَّق»)

| البند | السبب |
|---|---|
| `--selftest-admin` | يحتاج رفعاً؛ لم يُشغَّل حسب القيد |
| اختبار الترقية | لا إصدار جديد بعد. النسخة الأصلية محفوظة له |
| كل ما في الجزء الثاني من `ARCHITECTURE.md` و`DESIGN.md` | تصميم لم يُبنَ |
| سلوك مكوّن WebView2 Runtime على الشبكة | لم تُراقَب حركة الشبكة |
| إصدار النسخة المثبتة العاملة | لم يُفحص ملفها |
| إتاحة Sonnet 5.5 و Haiku 5.5 في الاشتراك | هذه الجلسة على Opus 5.5 فقط (س18) |
| حالة التغذية وخطة الطاقة أثناء القياس | لم تُسجَّل |
| أثر إغلاق ACPI على جهاز مصدره الوحيد ACPI | لا جهاز كهذا |
| ما يذكره توثيق Argus (المشكلتان 218 و226 وغيرهما) | لم يُفتح مستودع Argus في هذه المرحلة؛ المذكور منقول من الخطة |
| واجهات Windows المذكورة في التصميم (`SetTcpEntry`، سجل NVMe، ATA pass-through، Restart Manager، مستوى انتحال الـ pipe، stdio مع `WinExe`، `VACUUM INTO` مقابل `BackupDatabase`) | لم يُكتب ولم يُشغَّل كود لها |

### 7. فروق بين القسم 2 من الخطة والكود الفعلي

**مؤكَّد كما في الخطة:**

- `Program.RestartElevated` يعيد تشغيل التطبيق كله مرفوعاً، بما فيه WebView2 (`src/Program.cs` الأسطر 103–111).
- `NewWindowRequested` ملغى (`src/MainForm.cs` السطر 98)، ولا معالج `NavigationStarting` في أي ملف.
- عداد ACPI يُضاف دائماً بلا خيار (`src/Sensors.cs` السطر 88).
- ترحيل `history.db` بإضافة أعمدة، بلا نسخة احتياطية (`src/Store.cs` الأسطر 102–119).
- `ui/app.js` ‏2206 أسطر.
- القيم الافتراضية: `TopProcesses=20`، `TopInstances=30`، `FullResolutionDays=7`، `RetentionDays=30`، `RecordWindowTitles=true`.
- `main` = `8da3275` = `origin/main` (بـ `git ls-remote`).
- الوثائق الست لم تكن موجودة؛ الموجود `docs/DEVELOPMENT.md` فقط. لا `.github`، ولا مشروع اختبارات.
- التقنيات و x64 فقط.

**غير مطابق:**

| ادعاء الخطة | الواقع |
|---|---|
| «ثلاث worktrees كلها على الـ commit نفسه» | خمس worktrees تحت `.claude/worktrees` (غير المجلد الرئيسي). واحدة منها (`dungeon-nightrun-crash-issue-7a1a02`) على `c209c60` (1.4.1) لا على `8da3275`. هي نظيفة وسلف لـ `main`، فالقول «لا عمل غير مدموج» يبقى صحيحاً (س19) |
| القاعدة 7: 1.6.0 = المراحل 5–7 | ترتيب التنفيذ في القسم 4.2 من الخطة يضع المرحلة 7 قبل إصدار 1.5.0 (س1) |
| «يُحدَّث `CHANGELOG.md` باللغتين» | الملف إنجليزي فقط (س4) |

**تدقيق على صياغة الخطة:** الترحيل ليس «إضافة أعمدة فقط» حرفياً: فيه أيضاً `DROP INDEX IF EXISTS iproc_iid_ts` (السطر 123) و`VACUUM` لمرة واحدة (`CompactOnce`)، ولا يستخدم `user_version`.

### 8. ملاحظات من قراءة الكود تؤثر في التنفيذ

1. **مساعد قصير العمر موجود فعلاً** لغرض واحد: `Autostart.RunElevatedHelper` يشغّل الملف نفسه بـ `runas` وبمعامل ثابت (`--register-task` / `--unregister-task`). تصميم المرحلة 1 يعمّم هذا النمط.
2. **`Store.Rollup` يعيد كتابة الصفوف بقوائم أعمدة صريحة** (`src/Store.cs` الأسطر 390–465): عمود جديد في `sys` لا يُضاف إليها يُفقد بعد 7 أيام. يمس م3.4.
3. **`Features.OnSample` لا يُستدعى إلا بعد عينة مخزَّنة** (`src/Collector.cs` السطر 566): إيقاف التسجيل (م1.6) بلا معالجة كان سيوقف قواعد العمليات معه.
4. **مُنشئ `Store` على خيط الواجهة** (`src/TrayApp.cs` السطر 48) وفيه `quick_check` للملف كله: النسخة الاحتياطية (م1.4) تُضاف إلى المسار نفسه، فيلزم قياس زمنها.
5. **الجسر يثق بالصفحة**: `priority` يقبل `realtime` (`src/TaskManager.cs` السطر 75) والواجهة لا تعرضه؛ `serviceControl` يقبل أي اسم خدمة.
6. **استعلام DNS عكسي تلقائي** في صفحة الشبكة (`GetNameInfoW`، `src/ModNetTables.cs` السطر 263) بلا إعداد (س3).
7. **مهمة تسجيل الدخول المرفوعة** تشغّل ملفاً في مجلد يكتب فيه المستخدم (س8).
8. `TopInstances`: حدّه في `Normalize` ‏200، ومنزلق الواجهة يقف عند 100. و`Theme` يقبل `system` والواجهة تعرض داكن/فاتح فقط. فروق صغيرة لا تمس الخطة.
9. `ui/vendor/echarts.min.js` بناء كامل يحوي `calendar` و`heatmap` و`tree` و`treemap`: لا تبعية جديدة لـ م3.2 ولا م2.2. (في الملف نصّا الإصدار 5.6.0 و5.6.1 معاً؛ `THIRD-PARTY-NOTICES.md` يذكر 5.6.0.)
10. عتبات ملونة موجودة جزئياً في موضعين بقيم مختلفة (الحرارة 70/85، ذروة المعالج 40/80) — تُوحَّد في م3.5.
11. تصفية الخدمات بالحالة موجودة (`#svFilter`)؛ م5.3 تضيف نوع البدء والحساب.
12. `#spanSeg` فيه «10 دقائق» اليوم (نطاق عرض من السجل)؛ م3.1 شيء آخر (دقة ثانية من الذاكرة) ويلزم تمييزه في الواجهة.
13. الوسوم المحلية: `v1.2.0`، `v1.3.0`، `v1.4.0` فقط؛ والمستودع البعيد فيه أيضاً `v1.4.1` و`v1.4.2` (لم تُجلب).

### 9. مشكلات واجهتها المرحلة

- القياس الأول للخلفية شمل مرور الصيانة الأول دون قصد؛ أُعيد بتسخين أطول، وسُجّل الاثنان.
- لا مشكلة حجبت العمل. لم يُثبَّت شيء، ولم تُضف تبعية، ولم يُمَسّ التطبيق المثبت ولا بياناته.

---

## 2026-12-10 — أول تشغيل لـ `--selftest-admin` (المستخدم، PowerShell مرفوع)

- النتيجة: `RESULT FAIL`، فحص واحد: `child: service.stop mpssvc — got 65541, expected 13`. بقية فحوص المساعد المرفوع (19) نجحت؛ اختبار `wmiApSrv` لم يسجل فشلاً (الحالة قبل وبعد = 4)؛ `--selftest` و`--bench` و`--probe-sensors` رُفضت مرفوعةً بالرمز 2 كما يجب.
- السبب: ليس ثغرة. Windows يمنع حق الإيقاف على `mpssvc` حتى للمسؤول، فيفشل `OpenServiceW` بـ `ACCESS_DENIED` (65541 = `0x10000|5`) قبل أن تصل السياسة إلى رفضها. لم يُنفَّذ أي إجراء.
- الإصلاح (`src/ServiceControl.cs`): عند `ACCESS_DENIED` في فتح المقبض للتنفيذ يُقيَّم الطلب تشغيلاً جافاً؛ إن رفضته السياسة يعود 13 بسببها، وإلا يبقى خطأ الوصول. بُني وأُعيد `--check` (75 ok) و`--selftest` (`RESULT OK`) بلا رفع. إعادة `--selftest-admin`: «غير مُتحقَّق» حتى يشغّله المستخدم.
- التشغيل الثاني: رفض `mpssvc` نجح، وفشلت خطوات `wmiApSrv` (restart → 15 مهلة، stop → `0x10000|1061` لا تقبل أوامر الآن). الإصلاح (`e8c0b0a`): المساعد ينتظر استقرار الخدمة المعلّقة (2/3/5/6) ضمن المهلة نفسها قبل الحكم والتنفيذ، و`--selftest-admin` يسجل رمز كل خطوة وزمنها والحالة بعدها.
- **التشغيل الثالث (المستخدم، مرفوع): `selftest-admin: 0`، `RESULT OK`.** `wmiApSrv`: restart 0 في 530 ms، stop 0 في 318 ms (الحالة 1)، stop ثانٍ 0 في 44 ms، start 0 في 268 ms (الحالة 4)، والحالة بعد الاختبار 4 كما قبله. بهذا تحقق المساعد المرفوع فعلياً مع خدمة حقيقية.
- ما زال «غير مُتحقَّق»: إزالة مهمة الدخول القديمة بالزر (تُختبر عند تثبيت 1.5.0)، وإلغاء طلب UAC، وجهاز ببرنامج حماية من طرف ثالث.

## 2026-12-10 — تحقق المنسّق من المرحلة 2 بعد الدمج

`build-setup.ps1` نجح (0 أخطاء)؛ `--check` على نسخة جديدة من بيانات خط الأساس: 174 ok، 0 FAIL، `"errors":[]`، 23 مخططاً؛ `--selftest`: `RESULT OK`. البنود اليدوية في قسم المرحلة 2 ما زالت «غير مُتحقَّق».

**معتمد مؤقتاً للمرحلتين 3 و4 (مقترحات الوكيل؛ لم يُجب المستخدم بعد، ويمكنه تغييرها):** س10 عينة الثانية للنظام فقط؛ س11 مراقبة البرامج: 10 برامج، 50 MB لها معاً، ودمج الأقدم إلى دقيقة؛ س12 عتبات ثابتة في 1.5.0: الأحمر عند عتبة التنبيه والأصفر دونها بهامش؛ س13 اختصار إظهار النافذة بلا تركيبة افتراضية؛ س14 مراقب سطح المكتب ميزة مستقلة عن الشاشة العائمة تشترك معها في المصدر؛ س17 لا جهاز Windows 10 متاح: مراقب شريط المهام يُوسَم «غير مُختبر على Windows 10».

## 2026-12-20 — تحقق المنسّق من إصلاحات 9-أمني (M1 وM2 وM3 وL1) بعد الدمج

- الدمج `b81cba7`. البناء 0 أخطاء و0 تحذيرات، والتطبيق 51.9 MB.
- `--selftest` على نسخة جديدة من بيانات الأساس: RESULT OK. فحوص الأمن 9: M1 26، M2 28، M3 34، L1 23.
- `--check`: التشغيل الأول 10 FAIL من المشكلة المتقطعة المعروفة (عرض الثانية لم يبدأ، ومهلة اللقطات). إعادة واحدة: 555 ok و0 FAIL و`errors: []`.
- `--selftest-admin --test-service=wmiApSrv` بصلاحية مدير، بموافقة المستخدم على UAC: المساعد المرفوع 20، وعمليات المرحلة 5 33، والأمن 9 المرفوع 9 فحوص؛ RESULT OK.
- بعد الاختبار: wmiApSrv Manual/Running، ولا قواعد جدار حماية اختبارية، ولا مجلد `C:\ResourceLensSelfTest`.
- ما زال «غير مُتحقَّق»: عمليات مستخدم آخر حقيقي، ومحرك شبكة مُعيَّن حقيقي، ومنتج حماية من طرف ثالث مسجّل في Security Center.

## أسئلة مفتوحة (للمستخدم)

«يحجب» = المرحلة التي لا تبدأ قبل الجواب. «المقترح» رأي الوكيل وليس قراراً.

| # | السؤال | يحجب | المقترح |
|---|---|---|---|
| س1 | المرحلة 7 (MCP): القاعدة 7 في الخطة تضعها في 1.6.0، وترتيب التنفيذ يضعها مع المرحلة 2 قبل 1.5.0. في أي إصدار تصدر، ومتى تُنفَّذ؟ | 7 | 1.6.0، وتُنفَّذ بعد دمج المرحلة 3 |
| س2 | فحص التحديثات (القسم 8 من الخطة): (أ) يُضاف مغلقاً افتراضياً مع تحقق من التوقيع و SHA-256، أم (ب) يُحذف؟ | 8 | **أجاب المستخدم (2026-12-17): حل وسط «إشعار فقط»** — مفتاح مغلق افتراضياً؛ عند تفعيله يسأل GitHub عن آخر إصدار ويعرض إشعاراً يفتح صفحة الإصدار في المتصفح؛ لا تنزيل ولا تشغيل لأي ملف. السبب: التوقيع (SignPath) غير متوفر وقبوله غير مضمون، فلا قيمة أمنية لتنزيل آلي يعتمد على بصمة من المصدر نفسه |
| س3 | صفحة الشبكة تُجري استعلام DNS عكسياً لعناوين الاتصالات تلقائياً. هل يُعدّ «اتصالاً صادراً» يلزمه مفتاح؟ وما قيمته الافتراضية؟ | 5 | **أجاب المستخدم (2026-12-16): مفتاح، مفعّل افتراضياً** للحفاظ على السلوك الحالي، مع ذكره في README |
| س4 | `CHANGELOG.md` إنجليزي فقط والخطة تطلب اللغتين: ملف واحد بقسمين لكل إصدار، أم ملف ثانٍ `CHANGELOG.ar.md`؟ | إصدار 1.5.0 | ملف ثانٍ، على نسق `README.md` / `README.en.md` |
| س5 | ACPI يُغلق افتراضياً عند وجود بطارية. هل يسري على المرقّين من 1.4.2 أيضاً؟ جهاز ببطارية مصدر حرارته الوحيد ACPI سيفقد قراءة حرارة المعالج بعد الترقية | 1 | يسري على الجميع، مع إشعار لمرة واحدة بعد الترقية إن كان ACPI هو المصدر الوحيد وزر لإعادة تفعيله |
| س6 | أي الإجراءات الحالية التي تتطلب رفع التطبيق كله تنتقل إلى المساعد في المرحلة 1، وأيها في المرحلة 5؟ | 1 | المرحلة 1: البنية + تشغيل/إيقاف/إعادة تشغيل الخدمات. المرحلة 5: الجدار، بدء التشغيل العام، نوع البدء، قطع TCP. المرحلة 6: SMART |
| س7 | المساعد: وضع تشغيل في `ResourceLens.exe` نفسه (`--elevated-op`) أم ملف تنفيذي ثانٍ؟ | 1 | الملف نفسه (توزيع من ملف واحد، وسابقة `--register-task`) |
| س8 | مخاطر قائمة اليوم: (1) رفع التطبيق كله مع WebView2؛ (2) مهمة الدخول المرفوعة تشغّل ملفاً في مجلد يكتب فيه المستخدم، وكذلك أي طلب UAC للمساعد. هل تُعالَج (مثلاً بتحذير في الإعدادات أو بتغيير مكان التثبيت) ضمن 1.5.0، أم تُوثَّق فقط؟ | 1 | (1) يعالجها تقييد التنقل والمساعد. (2) توثيق وتحذير في نص الخيار الآن؛ تغيير مكان التثبيت خارج نطاق الخطة |
| س9 | إيقاف التسجيل مؤقتاً: ما المدد المعروضة؟ وهل يبقى الإيقاف بعد إعادة تشغيل التطبيق أو الجهاز؟ وهل يوجد «حتى أستأنفه يدوياً»؟ | 1 | 15 دقيقة، ساعة، حتى إعادة التشغيل، حتى الاستئناف اليدوي؛ والمحدود بوقت يبقى بعد إعادة التشغيل |
| س10 | عينة كل ثانية: مقاييس النظام فقط، أم لكل عملية أيضاً؟ (مسح العمليات يكلّف نحو 3.6 ms لكل مرة مقابل نحو 0.3 ms لبقية المقاييس) | 3 | النظام فقط — **مبني هكذا في المرحلة 3 (معتمد مؤقتاً)** |
| س11 | مراقبة برنامج لمدة طويلة: الحد الأقصى للحجم، وعدد البرامج، والدقة بعد تجاوز الحد؟ | 3 | 50 MB لكل البرامج المراقَبة معاً، 10 برامج، دمج الأقدم إلى دقيقة — **مبني هكذا في المرحلة 3 (معتمد مؤقتاً)** |
| س12 | العتبات الملونة: ما القيم لكل مقياس؟ وهل يضبطها المستخدم أم ثابتة؟ وهل تُربط بعتبات التنبيهات الموجودة (90% ذاكرة، 95% معالج، 90°م)؟ | 3 | ثابتة في 1.5.0: الأحمر عند عتبة التنبيه، والأصفر دونها بمقدار محدد — **مبني في المرحلة 3 بهوامش 15/10/15** (`DESIGN.md` القسم 7) |
| س13 | التركيبة الافتراضية لاختصار إظهار النافذة؟ (الموجود للشاشة العائمة: Ctrl+Shift+O) | 4 | بلا افتراضي: المستخدم يضبطها، تجنباً للتعارض |
| س14 | مراقب سطح المكتب: ميزة مستقلة عن الشاشة العائمة، أم وضع ثانٍ لها؟ | 4 | مستقلة، تشترك معها في المصدر وقائمة العناصر |
| س15 | التحكم بالنوافذ: أي إجراءات؟ (إظهار، تصغير، تكبير، إغلاق، دائماً في المقدمة، الشفافية…) | 2 | إظهار، تصغير، تكبير، استعادة، إغلاق، دائماً في المقدمة |
| س16 | حذف برامج بدء التشغيل: حذف نهائي، أم مع نسخة تسمح بالاسترجاع من التطبيق؟ | 5 | **أجاب المستخدم (2026-12-16): مع استرجاع** (حفظ القيمة المحذوفة في مجلد البيانات وزر «استرجاع») |
| س17 | بيئات الاختبار: هل يتوفر جهاز Windows 10 (مراقب شريط المهام)، وقرص SATA (المرحلة 6)، وجهاز ARM64 (المرحلة 8)؟ | 4 (م4.5)، 6، 8 | ما لا يتوفر يُشحن موسوماً «غير مُختبر» أو يُؤجَّل |
| س18 | هل Sonnet 5.5 و Haiku 5.5 متاحان في الاشتراك؟ (جدول النماذج يعتمد عليهما للمراحل 2 و4 و7 و8 و9-اتساق) | 2 | إن لم يتاحا: يقرر المستخدم البديل |
| س19 | (للعلم) الـ worktree `dungeon-nightrun-crash-issue-7a1a02` على 1.4.1. هل تُحذف هي والـ worktrees القديمة الأخرى؟ | — | لا إجراء من الوكلاء؛ يقرر المستخدم |
| س20 | (من المرحلة 1) أي برنامج تحت حسابك يستطيع طلب `autostart.register` من المساعد، فيظهر طلب UAC باسم ResourceLens لإنشاء مهمة الدخول المرفوعة. هل يبقى (كما كان `--register-task` في 1.4.2)، أم يُحصر إنشاء المهمة في التطبيق حين يكون مرفوعاً كله؟ | 1-م | **أُجيب (2026-12-09): يُزال الخيار و`autostart.register` كلياً** (القرارات أدناه) |
| س21 | (من المرحلة 1) قائمة الخدمات التي لا يوقفها ResourceLens مكتوبة في الكود. هل تُضاف إليها خدمات برنامج الحماية الذي تستخدمه بالاسم، أو يُمنع إيقاف كل خدمة غير تابعة لـ Microsoft؟ | 5 | جزئياً في 1-م (F3): برامج الحماية المسجّلة في Windows Security Center لا تُوقَف، والمضيف المجهول يُرفض. **أجاب المستخدم (2026-12-16): تبقى القائمة كما هي**؛ لا يُمنع إيقاف الخدمات غير التابعة لـ Microsoft |
| س22 | (من المرحلة 1) إضافة تطبيق إلى قائمة «لا تُسجَّل عناوينه» لا تمحو عناوينه السابقة. هل يُضاف زر «امحُ عناوينه السابقة أيضاً»؟ | 3 | نعم، في المرحلة 3 (صفحة السجل) — **لم يُبنَ في المرحلة 3** (خارج تكليفها)؛ باقٍ |
| س23 | (من المرحلة 1) النشر يستخرج `e_sqlite3.dll` و`WebView2Loader.dll` إلى `%TEMP%\.net` عند كل تشغيل، وتحمّل النسخة المرفوعة كلها الأولى منهما من هناك. بعد التوقيع (المرحلة 8) يصير هذا الحلقة الأضعف: استبدال الملف التنفيذي يظهر في طلب UAC، ومكتبة مزروعة هناك لا تظهر. هل تُعالَج في المرحلة 8؟ | 8 | نعم، مع التوقيع؛ ويُوثَّق الآن كصنف س8 |
| س25 | (من المرحلة 6) صحة أقراص SATA تحتاج فتح القرص بحق القراءة والكتابة (شرط `IOCTL_ATA_PASS_THROUGH`)، فلا تُقرأ إلا إذا كان ResourceLens نفسه يعمل كمدير. هل يُبنى مساعد `smart.read` مع pipe لمرة واحدة؟ | 6 | **أجاب المستخدم (2026-12-17): يبقى كما هو**؛ لا مساعد `smart.read` ولا pipe |
| س24 | (من المرحلة 3) عرض «كل ثانية» مفعّلاً افتراضياً يرفع استهلاك الخلفية من نحو 0.39% إلى نحو 0.65% من نواة واحدة (0.024% ← 0.040% من الجهاز؛ فوق «نحو 0.03%» في README). هل يبقى مفعّلاً، أم يُطفأ افتراضياً، أم يعمل والنافذة مفتوحة فقط، أم بلا محركات GPU كل ثانية؟ | إصدار 1.5.0 | **أُجيب (2026-12-11): يعمل والنافذة ظاهرة فقط، مع خيار «احتفظ دائماً» مغلق افتراضياً** (القرارات أدناه) |

## قرارات مسجَّلة

**2026-12-09 — وافق المستخدم على الوثائق الست وعلى بدء المرحلة 1**، وعلى مقترحات الأسئلة الخمسة التي تحجبها:

- **س5:** ACPI يُغلق افتراضياً عند وجود بطارية للجميع، ومنهم المرقّون من 1.4.2، مع إشعار لمرة واحدة وزر لإعادة تفعيله إن كان ACPI هو مصدر حرارة المعالج الوحيد.
- **س6:** المرحلة 1 تبني المساعد وتنقل إليه تشغيل/إيقاف/إعادة تشغيل الخدمات. الجدار وبدء التشغيل العام ونوع البدء وقطع TCP في المرحلة 5، و SMART في المرحلة 6.
- **س7:** المساعد وضع تشغيل `--elevated-op` في `ResourceLens.exe` نفسه.
- **س8:** خطر مهمة تسجيل الدخول المرفوعة يُوثَّق مع تحذير في نص الخيار؛ لا تغيير لمكان التثبيت.
- **س9:** مدد إيقاف التسجيل: 15 دقيقة، ساعة، حتى إعادة التشغيل، حتى الاستئناف اليدوي؛ والمحدود بوقت يبقى بعد إعادة التشغيل.

**2026-12-09 — قرارا المستخدم بعد المراجعة 1-م:**

- **F1 (س20، ويعدّل س8):** يُزال خيار «البدء مع Windows كمسؤول». لا ينشئ ResourceLens مهمة دخول مرفوعة بعد الآن، و`autostart.register` يُحذف من المساعد؛ `autostart.unregister` يبقى لإزالة مهمة 1.4.x لهذا الحساب فقط بعد التحقق منها، بنقرة من المستخدم وحدها (إشعار لمرة واحدة، والإعدادات، وإلغاء التثبيت). «إعادة التشغيل كمسؤول» للجلسة الحالية تبقى (ETW وحساسات Lenovo).
- **F2 (يؤكد س7):** المساعد يبقى داخل `ResourceLens.exe` (لا NativeAOT ولا ملف تنفيذي ثانٍ). يُصلَح جزئياً (رفض مفاتيح التشخيص مرفوعاً، وتقرير `--selftest-admin` في مساره الثابت فقط)، ويُوثَّق الخطر المتبقي من بيئة وقت تشغيل .NET بصدق، مع أن Microsoft لا تعدّ UAC بين عمليتين للمستخدم نفسه حدّاً أمنياً.

**2026-12-11 — س24 (قرار المستخدم):** عيّنات الثانية في الذاكرة تعمل **فقط والنافذة الرئيسية ظاهرة** (مفتوحة وغير مصغّرة)، وتتوقف حين تُغلق النافذة إلى الدرج أو تُصغَّر. خيار في الإعدادات «احتفظ دائماً بآخر 10 دقائق» (**مغلق افتراضياً**) لمن يريدها جاهزة في كل وقت. عند فتح النافذة يمتلئ العرض من تلك اللحظة، ويقول ذلك صراحة («منذ فتح النافذة»). التنفيذ والقياس في «متابعة المرحلة 3» أعلاه.

ما زال مؤقتاً إلى أن يُجاب: المرحلة 7 ضمن 1.6.0 (س1). بقية الأسئلة (س1–س4، س10–س19) تُسأل عند وصول مراحلها.

## 2026-12-20 — نشر 1.7.0

- الإصدار `1.7.0+cdb588d`: البناء 0/0، والمثبّت 22,363,648 بايت، SHA-256 `68B72563AC52C131B036C814A277C1CE17DF7F6818B03AF715665517D8CEE1DD`. `--check` 553 ok و0 FAIL، و`--selftest` RESULT OK.
- بموافقة المستخدم: دُفع `main` (`afa857e..cdb588d`) والوسم `v1.7.0`.
- أول تشغيل لسير عمل GitHub فشل في خطوة `--selftest` (رمز 2 بلا تقرير): خادم Windows في GitHub يعمل كمدير، و`ElevatedStart.RefusedSwitch` يرفض `--selftest` في عملية مرفوعة. البناء وبناء المثبّت والبصمة نجحت هناك. لم تُنشأ مسودة.
- بقرار المستخدم نُشر الإصدار بالمثبّت المبني محلياً: «ResourceLens 1.7.0»، Latest، وبصمة الملف المرفوع مطابقة.
- مفتوح: تشغيل `--selftest` في CI بصلاحيات مستخدم عادي (مثلاً `runas /trustlevel:0x20000`) دون تغيير قاعدة الرفض في البرنامج، ثم قائمة السماح لما لا يتوفر على الخادم.
- 2026-12-20: أُصلح في `1efd869`. `run-selftest.ps1` يشغّل `--selftest` على خادم مرفوع برمز Safer «مستخدم عادي» وبسلامة متوسطة (كـ `runas /trustlevel:0x20000`)، وقاعدة الرفض في البرنامج كما هي. محلياً: `admin: False` وRESULT OK في 19 ث. على GitHub (فرع `ci/selftest-normal-user`، التشغيل 50552669017): كل الخطوات نجحت، RESULT OK، 15 مجموعة، 0 أسطر فاشلة؛ تُخطّي فحصان فقط (تسرّب MCP لعدم وجود history.db، وفحوص الجلسة 0 الحية في M1). قائمة السماح بقيت فارغة.
