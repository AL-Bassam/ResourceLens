# ARCHITECTURE.md — بنية ResourceLens: الحالية (1.4.2) والمستهدفة (1.5.0–1.7.0)

> الجزء الأول (الأقسام 1–8) يصف البنية **كما هي في الكود** عند الـ commit `8da3275`، وكل معلومة فيه تحقّقتُ منها بقراءة الملف المذكور.
> الجزء الثاني (الأقسام 9–18) **تصميم لم يُبنَ بعد**. كل بند فيه موسوم «تصميم»، وما فيه من سلوك لواجهات Windows «غير مُتحقَّق» حتى يُبنى ويُشغَّل.
> **استثناء: الأقسام 9–12 بُنيت في المرحلة 1** وأُعيدت كتابتها من الكود (موسومة «مبني»). ما تغيّر بها في الجزء الأول مذكور في موضعه بعبارة «منذ المرحلة 1».
> آخر تحديث: 2026-12-09 (المرحلة 1).

---

# الجزء الأول — البنية الحالية (مُتحقَّق منها في الكود)

## 1. نظرة عامة

- تطبيق واحد: `ResourceLens.exe`، ‏.NET 10 (`net10.0-windows`)، WinForms، x64 فقط (`RuntimeIdentifier=win-x64`)، منشور كملف واحد مستقل (self-contained, single-file, trimmed, ReadyToRun) — `ResourceLens.csproj`.
- يعيش في منطقة الإعلامات (`TrayApp : ApplicationContext`)، ويسجّل في الخلفية، ويفتح عند الطلب نافذة (`MainForm`) تستضيف واجهة HTML/JS محلية داخل WebView2.
- التخزين: SQLite. `history.db` للمسجِّل و`features.db` للوحدات الإضافية، في `%LOCALAPPDATA%\ResourceLens` (أو المجلد في `RESOURCELENS_DATADIR`).
- المثبِّت مشروع منفصل: `setup/` (‏.NET Framework 4.8)، يحمل الملف التنفيذي مضغوطاً بـ gzip كمورد `payload.gz`، ويثبّت لكل مستخدم في `%LOCALAPPDATA%\Programs\ResourceLens` بلا صلاحية مدير.
- لا مشروع اختبارات وحدات، ولا CI. الفحص بمفاتيح سطر الأوامر (القسم 8).

حجم الكود: 42 ملف `.cs` في `src/`، وواجهة من `ui/index.html` (193 سطراً) و`ui/app.js` (2206 أسطر) و`ui/app.css` (547) و`ui/i18n.js` (195) و`ui/i18n-v3.js` (121) وثلاث وحدات: `network.js` (594)، `rules.js` (819)، `counters.js` (894) مع ملفات CSS لها.

## 2. العملية والخيوط

عملية واحدة. المثيل الوحيد يُضمن بـ mutex باسم `Local\ResourceLens.Instance` مع حدثين مسمَّيين `Show` و`Exit` (‏`src/Program.cs` الأسطر 13–15 و38–61). عند ضبط `RESOURCELENS_DATADIR` تُلحق بالأسماء لاحقة مشتقة من SHA-1 للمسار، فيعمل تشغيل الاختبار بجانب النسخة المثبتة.

| الخيط | المنشأ | العمل |
|---|---|---|
| خيط الواجهة (STA) | `Program.Main` ← `Application.Run(TrayApp)` | أيقونة الدرج والقائمة، `MainForm` و WebView2، الشاشة العائمة (`OverlayWindow`، مؤقت 1 ثانية)، الاختصار العام (`HotkeyWindow`)، مراقب المسجِّل (مؤقت 30 ثانية، `TrayApp.cs` السطر 97)، وطرق الجسر التي تفتح حوارات |
| `Collector` | `Collector.cs` السطر 117، أولوية `BelowNormal` | حلقة أخذ العينات والكتابة في `history.db` واستدعاء `Features.OnSample` والصيانة الساعيّة |
| `Sensors` | `SensorHub.cs` السطر 39، أولوية `BelowNormal` | القارئ الوحيد للحساسات، مشترك بين المسجِّل والشاشة العائمة وصفحة الأداء |
| خيط ETW | `NetworkEtw.cs` السطر 116 | `ProcessTrace` لأحداث TCP/IP (عند الرفع فقط) |
| `network baseline` | `ModNet.cs` السطر 95، مرة واحدة | بذر جدول `network_seen` من التاريخ عند أول تشغيل |
| ThreadPool | `Task.Run` | استعلامات الجسر (`MainForm.cs` السطر 195)، التصدير، `Autostart.Repair`، بحث DNS العكسي (3 عمال على الأكثر)، مؤقتات `PerfMonitor` و`ModCounters` |

ترتيب بدء التشغيل على خيط الواجهة (`TrayApp` المُنشئ، الأسطر 38–86): تحميل الإعدادات ← `new Store()` (يشمل `PRAGMA quick_check` على الملف كله وترحيل المخطط) ← `Collector.Start()` (يستدعي `Features.Start` بالتتابع ثم يبدأ خيطه) ← أيقونة الدرج ← الاختصار والشاشة العائمة ← النافذة. أما PDH والحساسات ووقت الإقلاع فتُهيَّأ على خيوطها لا على خيط الواجهة.

**منذ المرحلة 1** (`src/TrayApp.cs`): الإعدادات ← **أيقونة الدرج أولاً** ← `new Store()` على خيط عامل بينما خيط الواجهة يعالج رسائله (`OpenStore`؛ نافذة `StartupNotice` إن تجاوز الفتح ثانيتين، وتعرض المرحلة: فحص، نسخة احتياطية، ترحيل) ← `Collector.Start()` ← القائمة والمراقب ← الاختصار والشاشة العائمة. العلامات الزمنية لكل خطوة في `src/StartupTrace.cs`.

مراقب المسجِّل (`TrayApp.CheckRecorder`، الأسطر 101–109): إن بقيت الحلقة في خطوة واحدة 120 ثانية يُكتب السبب في `errors.log`، وبعد 300 ثانية يُشغَّل مثيل جديد (`--background --wait-previous --restarted`) ويخرج الحالي. خيط الحساسات معزول: إن علق مشغّل، يعيد `SensorHub.Fresh` آخر قراءة فوراً ولا يتوقف التسجيل (`SensorHub.cs` الأسطر 96–123).

## 3. حلقة أخذ العينات (`src/Collector.cs`)

- الفاصل `AppSettings.IntervalSeconds` (الافتراضي 5 ثوانٍ، المدى 1–600)، بمحاذاة مضاعفات الفاصل على الساعة (الأسطر 217–223).
- كل دورة (`Run`، الأسطر 185–225): قراءة الإعدادات ← `EnsureSources` (تفعيل الحساسات، استعلام PDH، ETW حسب الإعدادات والصلاحية) ← `Sample` ← الصيانة إن حان وقتها ← الانتظار.
- `Sample` (الأسطر 316–572) بالترتيب: معالج النظام من `GetSystemTimes` ← الذاكرة من `GlobalMemoryStatusEx` ← القرص/الشبكة/كرت الشاشة من PDH (`PdhCounters.Collect`) ← الحساسات (`SensorHub.Fresh`) ← كل العمليات بنداء واحد `NtQuerySystemInformation` (`ProcessScanner.Scan`) ← دلتا ETW ← معرّفات التطبيقات والأيقونات (25 جديداً على الأكثر لكل عينة) ← وصف كل عملية من سطر أمرها (`ProcessDetails.Describe` مع `Redact`) ← النافذة الأمامية وعنوانها (السطر 455، إن كان `RecordWindowTitles`) ← اللقطة الحية `Latest` ← صف `sys` وصفوف `proc` و`iproc` لأعلى المستهلكين (`Pick`: اتحاد أعلى N حسب الذاكرة والمعالج والقرص والشبكة وكرت الشاشة) ← `Store.Insert` في معاملة واحدة ← `Features.OnSample` ← التنبيهات ← حدث `Updated`.
- العينة الأولى بعد البدء أو بعد فجوة (أكثر من 3 فواصل أو 15 ثانية) «تمهيدية»: تحسب الفروق فقط ولا تُخزَّن (السطر 388).
- الصيانة: أول مرة بعد دقيقتين من البدء (السطر 173) ثم كل ساعة (الأسطر 200–213): `Store.Maintain` (حذف ما تجاوز مدة الاحتفاظ، الدمج إلى دقيقة ثم 5 دقائق، `incremental_vacuum`، `wal_checkpoint`) ← `Features.OnMaintain` ← `Store.CheckHealth` (‏`quick_check` على قارئ).
- اللقطة الحية تحوي 8 تطبيقات عادةً، و150 مع تفاصيل كل عملية (ومنها `ParentPid`) حين تكون النافذة مفتوحة (`WantDetail`، السطر 471).

## 4. الحساسات (`src/Sensors.cs`، `src/SensorHub.cs`)

المُنشئ (الأسطر 72–126) يضيف إلى استعلام PDH واحد خمسة عدادات بلا شرط: تردد المعالج، `% Processor Performance`، **`\Thermal Zone Information(*)\High Precision Temperature` (السطر 88، ACPI)**، وذاكرة كرت الشاشة المخصصة والمشتركة. ثم: AMD ADL (`atiadlxx.dll` إن وُجدت)، ثم تعداد المحوّلات عبر D3DKMT، ثم Lenovo GameZone WMI (لا يُنشأ إلا والتطبيق مرفوع، السطر 515).

في `Read` (الأسطر 165–266): قراءة مناطق ACPI تُحوَّل من عُشر كلفن، وتُقبل بين 5 و125 مئوية، والمنطقة التي لا تتحرك 0.5 درجة خلال أول 5 دقائق تُستبعد (الأسطر 63–68 و179–189). قيمة ACPI هي حرارة المعالج المبدئية (`CpuTempSource = "acpi"`)، وتتجاوزها AMD ADL ثم Lenovo إن وُجدتا. لا يوجد اليوم إعداد يوقف ACPI وحده؛ الموجود `TrackSensors` الذي يوقف الحساسات كلها.

## 5. الجسر بين JavaScript و C#

- **المضيف**: مضيف افتراضي `resourcelens.app` (ثابت في `MainForm.cs` السطر 12؛ **منذ مراجعة 1-م: `resourcelens.example`**، القسم 10). لا يُستخدم `SetVirtualHostNameToFolderMapping`؛ بل فلتر `WebResourceRequested` على `https://resourcelens.app/*` (السطر 89) يخدم الملفات من الموارد المضمّنة في التجميعة (`UiResources.Open`)، والأيقونات من `icon/{nid}` (من `names.icon`) و`fileicon?p=<path>` (من الملف مباشرة).
- **الضوابط الموجودة**: `NewWindowRequested` يُلغى دائماً (السطر 98)؛ أدوات المطوّر وقوائم السياق ومفاتيح المتصفح معطّلة إلا مع مصحِّح (الأسطر 84–88)؛ وسوم المتصفح تعطّل SmartScreen وتحديث المكوّنات (السطر 59). **لا يوجد معالج `NavigationStarting` في أي ملف** (بحثت في `src/` كله: صفر نتائج).
- **الرسائل**: الصفحة ترسل `{id, method, params}` بـ `chrome.webview.postMessage` (`ui/app.js` الأسطر 83–94)، و`MainForm.OnMessage` (الأسطر 173–205) يرد بـ `{id, result}` أو `{id, error}`. الدفع من C#: `{event:"live", data}` بعد كل عينة و`{event:"settings", data}` عند تغيّر الإعدادات من خارج الصفحة. لا host objects.
- **التوزيع**: طرق تُنفَّذ على خيط الواجهة (حوارات وصدفة): `exportCsv`، `exportPageCsv` (المرحلة 4)، `exportJson`، `openDataFolder`، `openFileLocation`، `restartAsAdmin`، `exitApp`، `saveSettings`. الباقي يذهب إلى `Api.Query` على ThreadPool، وما لا يعرفه `Api.Query` يذهب إلى `Features.Query` الذي يسأل كل وحدة، وإن لم تتعرف عليه وحدة يُرمى `Unknown method`.

سطح الـ API الحالي (كله، من `src/Api.cs` الأسطر 12–67 والوحدات):

| المجموعة | قراءة | تغيير حالة |
|---|---|---|
| الأساس | `init`، `live`، `ranges`، `summary`، `system`، `processes`، `process`، `insights`، `dbInfo`، `moments`، `moment`، `appInstances`، `appStack`، `instance`، `events`، `perf`، `startupList`، `services`، `exportEstimate` | `kill`، `killApp`، `priority`، `efficiency`، `startupSet`، `serviceControl`، `searchOnline`، `clearData`، `saveSettings` + طرق خيط الواجهة السبع |
| `network.` (‏`ModNet.cs` الأسطر 354–362) | `summary`، `connections`، `usage`، `activity`، `blocked`، `config` | `block`، `unblock`، `setConfig` |
| `rules.` (‏`ModRules.cs` الأسطر 492–504) | `list`، `apps`، `probalance.get`، `events`، `powerPlans`، `cores` | `save`، `delete`، `setEnabled`، `apply`، `probalance.set`، `clearEvents`، `setPowerPlan` |
| `counters.` (‏`ModCounters.cs` الأسطر 537–546) | `presets`، `objects`، `items`، `explain`، `validate`، `live`، `history` | `setLive`، `setRecorded`، `forget` |
| DEBUG فقط | `exportJsonTo`، `exportCsvTo`، `rules.debug.*` | — |

ملاحظة أمنية على الوضع الحالي: الجسر يثق بالصفحة. `priority` يقبل `realtime` من أي مرسل (`TaskManager.cs` السطر 75) وإن كانت الواجهة لا تعرضه؛ و`serviceControl` يقبل أي اسم خدمة. لذلك تقييد التنقل (القسم 10) شرط قبل توسيع الـ API.

**منذ المرحلة 1:** `priority` يقبل خمس قيم فقط (`high`، `above`، `normal`، `below`، `idle`) وغيرها خطأ `invalid`، ويرفض العمليات الحرجة؛ `serviceControl` يمر بتحقق المساعد (القسم 9)؛ `openFileLocation` و`fileicon` يقبلان مسار ملف محلياً فقط (`IconUtil.IsLocalFile`)؛ والرسالة نفسها تُرفض إن لم يكن مصدرها (`e.Source`) صفحة التطبيق. الطرق الجديدة: `pauseState`، `pauseSet`، `acpiNoticeAnswer`، `knownApps`، `backupInfo`، `backupDelete`؛ والدفع: `{event:"pause"}` و`{event:"acpiNotice"}`.

## 6. التخزين

### 6.1 `history.db` (`src/Store.cs`، `src/StoreRepair.cs`)

إعدادات الاتصال: `auto_vacuum=INCREMENTAL`، `journal_mode=WAL`، `synchronous=FULL`، كاتب واحد خلف قفل، وقرّاء `query_only` عبر `Store.OpenReader`.

| الجدول | المحتوى | المفتاح |
|---|---|---|
| `sys` | صف لكل عينة: 33 عموداً منذ المخطط 5 (المعالج، كرت الشاشة، الذاكرة، commit، القرص، الشبكة، عدد العمليات، `fg_iid`، `fg_title`، و11 عمود حساسات، و`batt_pct REAL` و`batt_state INTEGER` و`batt_rate INTEGER` — المرحلة 3، القسم 14) | `ts` |
| `names` | التطبيقات: `name` فريد، `path`، `descr`، `icon` BLOB، `resolved` | `id` |
| `proc` | لكل تطبيق في كل عينة (أعلى المستهلكين) | `(ts, nid)` بلا rowid |
| `inst` | كل عملية شوهدت: `pid`، `created`، `role`، `detail`، `cmd`، `title`، `first_ts`، `last_ts` | `id`، فريد `(pid, created)` |
| `iproc` | لكل عملية في كل عينة (أعلى المستهلكين) | `(ts, iid)` بلا rowid |
| `strings` | نصوص عناوين النوافذ (يشير إليها `sys.fg_title`) | `id` |
| `events` | التنبيهات: `ts`، `kind` (‏`mem`/`cpu`/`temp`)، `value`، `detail` (‏JSON لأعلى 5 عمليات) | `id` |

الفهارس: `proc_nid_ts`، `inst_nid`، `sys_boot`، `events_ts`.

**آلية الترحيل الحالية** (المُنشئ، الأسطر 52–126): لا تستخدم `PRAGMA user_version` (قيمته 0 في بيانات المستخدم، تحققت من النسخة). كل الجداول بـ `CREATE TABLE IF NOT EXISTS`، ثم فحص أعمدة `sys` بـ `PRAGMA table_info`: إن غاب `fg_iid` أُضيف عمودان (v1←v2)، وإن غاب `cpu_temp` أُضيف 11 عموداً (v2←v3)، ثم `DROP INDEX IF EXISTS iproc_iid_ts` (v3←v4)، ثم `CompactOnce` (‏`VACUUM` لمرة واحدة لتحويل ملف قديم إلى `auto_vacuum`). الترحيل بإضافة أعمدة فقط. **لا تُؤخذ نسخة احتياطية قبله.**

**منذ المرحلة 1** الترحيل في `src/StoreBackup.cs` برقم مخطط (`user_version` = 4) وبعد نسخة احتياطية مُتحقَّق منها (القسم 11). خطوات الترحيل نفسها لم تتغير (منها `DROP INDEX` القديم في v3←v4)، وتجري الآن في معاملة واحدة. `CompactOnce` باقٍ كما هو (ليس تغيير مخطط).

النسخة الوحيدة التي كانت تُحفظ في 1.4.2 هي عند التلف: `SetAsideIfDamaged` ينقل الملف التالف إلى `history.damaged-<تاريخ>.db` (ويحذف الأقدم)، ثم `Salvage` ينسخ الصفوف المقروءة إلى ملف جديد. ويعتمد `Salvage` على الأعمدة المشتركة بين الملفين، فإضافة أعمدة لا تكسره.

**الدمج (rollup)** (‏`Store.Rollup`، الأسطر 390–465) يعيد كتابة صفوف `sys` و`proc` و`iproc` بقوائم أعمدة صريحة. أي عمود جديد لا يُضاف إلى هذه القوائم يُفقد عند الدمج.

**منذ المرحلة 3 (المخطط 5):** أعمدة البطارية في قوائم `Rollup` الثلاث (التجميع، وقائمة `INSERT`، وقائمة `SELECT`): النسبة والقدرة متوسطان موزونان بالزمن، والحالة `MIN` (دقيقة كان بعضها على البطارية تُقرأ «على البطارية»). `Rollup` صار له شكل ساكن `Rollup(conn, olderThan, bucket, batt)` يختبره `--selftest`. **ملف v4 أُجّلت ترقيته** (لا مساحة للنسخة) يبقى قابلاً للتسجيل: `Store.HasBatteryColumns` يُقرأ بعد `Upgrade`، و`Insert` و`Rollup` و`Queries.SystemSeries` وتصدير CSV (‏`battery_pct,battery_state,battery_rate_mw`) وJSON (كائن `system.battery`: أدنى/أعلى نسبة، دقائق على البطارية، متوسط قدرة التفريغ) تتركها حين تغيب.

### 6.2 `features.db` (`src/Features.cs`)

ملف صغير للوحدات، مفصول عمداً حتى لا يمس مخطط المسجِّل وإصلاحه. التلف فيه لا يُصلَح: يُنحّى الملف ويبدأ فارغاً. الجداول الحالية: `network_seen`، `network_events`، `rules_events`، `counters_def`، `counters_data`، وكلها بـ `CREATE TABLE IF NOT EXISTS` داخل `Start` الوحدة. ومنذ المرحلة 3: `history_watch` و`history_watch_data` و`history_meta` (تُنشأ عند أول برنامج مراقَب؛ القسم 14).

### 6.3 ملفات أخرى في مجلد البيانات

`settings.json` (‏`AppSettings`)، `network.json` و`rules.json` و`counters.json` (إعداد كل وحدة)، `errors.log` (يُدوَّر عند مليون بايت)، ومجلد `WebView2` (بيانات المتصفح).

### 6.4 الإعدادات (`src/AppSettings.cs`)

القيم الافتراضية المتحقَّق منها: `IntervalSeconds=5`، `TopProcesses=20` (5–100)، `TopInstances=30` (5–200؛ منزلق الواجهة يقف عند 100)، `RecordWindowTitles=true`، `FullResolutionDays=7`، `RetentionDays=30`، `TrackSensors=true`، `PerProcessNetwork=true`، `EfficiencyMode=true`، `Autostart=true`، `AutostartElevated=false` (**أُزيل في مراجعة 1-م**: قيمة محفوظة من 1.4.x لا تُقرأ وتسقط عند الحفظ التالي؛ وأُضيف `LegacyTaskNotice` 0/1/2 يملكه التطبيق، القسم 12)، `AlertsEnabled=true` (الذاكرة 90%، المعالج 95%، الحرارة 90°م، الاستمرار 60 ثانية)، `OverlayEnabled=false`، `Theme="dark"`، واللغة من لغة عرض Windows. وللمراحل 5–8: `ReverseDns=true` (`AppSettingsSys.cs`، س3)، `McpEnabled=false` (المرحلة 7)، `UpdateCheck=false` (المرحلة 8، س2: إشعار فقط)، ومعهما `UpdateLastCheck` و`UpdateNotifiedTag` يملكهما التطبيق ولا تكتبهما صفحة الإعدادات (`AppSettingsUpdate.cs`).

## 7. نمط الوحدات الإضافية (`src/Features.cs`)

```
interface IFeature : IDisposable {
    string Id { get; }                      // المعرّف = بادئة الـ API واسم ملف الإعداد
    void Start(FeatureHost host);           // مرة عند البدء (على خيط الواجهة)
    void OnSample(FeatureSample s);         // على خيط المجمِّع بعد كل عينة مخزَّنة
    void OnMaintain(long cutMs);            // كل ساعة
    bool TryQuery(string method, JsonElement p, out object? result);
}
```

- التسجيل: `[ModuleInitializer]` في ملف الوحدة يستدعي `Features.Register`. الوحدات لا تعرف بعضها.
- `FeatureHost` يعطي الوحدة: `Store` (للقراءة عبر `OpenReader`)، `Settings`، `Arabic`، `Notify` (بالون في الدرج)، `Db` (‏`features.db`)، `LoadConfig/SaveConfig`.
- `FeatureSample` يحمل: الوقت، الفاصل، معالج النظام، الذاكرة، PID النافذة الأمامية، قائمة `FeatureProc` لكل العمليات (ومنها `ParentPid`)، وهل بايتات الشبكة لكل عملية متاحة.
- كل نداء لوحدة داخل `try/catch` مستقل.
- الوحدات الثلاث: `ModNet*.cs` + `ui/network.*`، `ModRules*.cs` + `ui/rules.*`، `ModCounters*.cs` + `ui/counters.*`.
- جهة الواجهة: `registerPage(id, { load, stop, onLive, subtitle }, uiItems)` (`ui/app.js` الأسطر 58–62)، و`PROC_MENU_EXT` (السطر 64) لإضافة عناصر إلى قائمة العملية من وحدة أخرى (تستخدمها `network.js` السطر 588).

**منذ المرحلة 1:**

- `Features.Register` يأخذ دالة إنشاء (`Features.Register(() => new XFeature())`) لا كائناً: مُهيِّئات الوحدات تعمل في كل أوضاع الملف التنفيذي، ومنها المساعد المرفوع، فلا تُنشأ الوحدة إلا في `Features.Start`.
- `OnSample` يُستدعى بعد **كل** عينة (لا المخزَّنة فقط)، و`FeatureSample.Recording` يكون `false` أثناء إيقاف التسجيل: الوحدة تعمل على العينة (القواعد، التنبيهات الحية) ولا تكتب منها شيئاً. `ModRules` يستمر؛ `ModNet` و`ModCounters` لا يكتبان. `Features.SamplesSeen` عدّاد للاختبار.
- نقاط ربط صغيرة جديدة في `ui/app.js` لملفات الواجهة: `ON_INIT` (دوال تُنفَّذ بعد `init`)، `HOST_EVENTS[name]` (أحداث الدفع غير `live`/`settings`)، `settingsPart(slot, html, bind)` مع المواضع `sensors` و`cards` و`data` في `renderSettings`، و`renderRec` قابلة للتغليف. يستخدمها `ui/safety.js`.

## 8. مسارات الرفع الموجودة اليوم، ومفاتيح الاختبار

**مسارات الرفع:**

1. **رفع التطبيق كله**: `Program.RestartElevated` (الأسطر 103–111) يشغّل الملف التنفيذي نفسه بـ `Verb="runas"` و`--wait-previous` ثم يخرج. يُستدعى من طريقة الجسر `restartAsAdmin` فقط (`MainForm.cs` السطر 191). النتيجة: التطبيق كله، بما فيه WebView2 والجسر، يعمل مرفوعاً حتى يُغلق.
2. **مهمة تسجيل الدخول المرفوعة**: عند `AutostartElevated`، ينشئ `Autostart.RegisterTask` مهمة مجدولة باسم `ResourceLens` بـ `RunLevel=HighestAvailable` تشغّل `ResourceLens.exe --background` (الأسطر 100–144).
3. **مساعد قصير العمر موجود فعلاً**: لتسجيل تلك المهمة وحذفها من مثيل غير مرفوع، يشغّل `Autostart.RunElevatedHelper` (الأسطر 84–98) الملف نفسه بـ `runas` وبمعامل ثابت واحد من اثنين (`--register-task` أو `--unregister-task`)، وينتظر 30 ثانية، ويقرأ رمز الخروج. يُعالَج المعاملان في `Program.Main` السطرين 25–26 قبل أي شيء آخر عدا فحص الحاوية. هذه سابقة التصميم في القسم 9.
4. **إعادة تشغيل المراقب** ترث رمز الصلاحية (`TrayApp.cs` السطر 117).

**منذ المرحلة 1:** البند 3 صار المساعد العام (القسم 9): `--register-task`/`--unregister-task` حُذفا، وحلّت محلهما العمليتان `autostart.register`/`autostart.unregister` في جدوله. وتشغيل الخدمات وإيقافها لم يعد يحتاج رفع التطبيق كله.

**منذ مراجعة 1-م (قرار المستخدم 2026-12-09، F1):** البند 2 **أُزيل**. لا ينشئ ResourceLens مهمة تسجيل دخول، و`autostart.register` حُذف من جدول المساعد؛ التشغيل التلقائي هو مفتاح `HKCU\…\Run` وحده، ولا يطلب UAC أبداً. بقي `autostart.unregister` لإزالة المهمة التي تركها 1.4.x فقط، بعد التحقق منها (القسمان 9.4 و12). البند 1 (`restartAsAdmin`، للجلسة الحالية فقط) باقٍ لـ ETW وحساسات Lenovo والجدار.

**تشغيل مرفوع يرفض مفاتيح التشخيص (منذ مراجعة 1-م، F2):** بعد توزيع المساعد مباشرة، عملية مرفوعة (`Native.IsUserAnAdmin`) ترفض `--check` و`--check-size` و`--shots` و`--startup-trace` و`--selftest` و`--bench` و`--probe-sensors` و`--acpi` و`--devserver` (حرفياً أو بصيغة `=…`، بلا حساسية لحالة الأحرف): سطر في `errors.log` ورمز الخروج 2، قبل أي شيء آخر (`src/ElevatedStart.cs`، `RefusedSwitch`). السبب: كلها تكتب في مسار يأتي من سطر الأوامر، أو تحمّل الواجهة من القرص، أو منطق اختبار لا يلزم مرفوعاً. `--selftest-admin` وحده مقبول (القسم التالي).

ما كان يحتاج في 1.4.2 أن يكون التطبيق كله مرفوعاً: ETW لكل عملية (`NetworkEtw.cs` السطر 90)، حساسات Lenovo، حظر/فك حظر في الجدار (`ModNetFirewall.cs` الأسطر 34 و59، عبر `netsh`)، تشغيل/إيقاف الخدمات (`ServicesInfo.Control`)، تعطيل عناصر بدء التشغيل في HKLM (`StartupApps.SetEnabled`)، وتطبيق القواعد على عمليات مستخدمين آخرين.

**مفاتيح الاختبار** (‏`Program.Main` الأسطر 25–36، `SelfTest.cs`، `AppCheck.cs`):

| المفتاح | التقرير | النجاح |
|---|---|---|
| `--check=<path>` | في المسار المعطى؛ وبجانبه `check-summary.json`، `check-full.json`، `check.csv`، وصور الصفحات، و`check-overlay.png` (لقطة من زاوية الشاشة) | لا سطر `FAIL`، وسطر `ui:` فيه `"errors":[]`. رمز الخروج 0 دائماً |
| `--selftest` | `%TEMP%\resourcelens-selftest.txt` | السطر الأخير `RESULT OK` ورمز الخروج 0 |
| `--selftest-admin` | `%TEMP%\resourcelens-selftest-admin.txt` | مثله (يحتاج رفعاً؛ في 1.4.2 كان يسجّل المهمة المجدولة ثم يحذفها، ولم يعد — انظر الجدول التالي) |
| `--bench` | `%TEMP%\resourcelens-bench.txt` | لا معيار نجاح؛ أرقام للمقارنة. رمز الخروج 0 |
| `--probe-sensors` | `%TEMP%\resourcelens-sensors.txt` | لا معيار نجاح |

`--check` يغطي بقائمة يدوية 32 طريقة قراءة و`saveSettings` و12 صفحة (`AppCheck.cs` الأسطر 48 و73–88 و101–104). لا يغطي طرق تغيير الحالة.

**منذ المرحلة 1:**

| المفتاح | الجديد |
|---|---|
| `--elevated-op <op> [arg]` | المساعد المرفوع (القسم 9). ليس مفتاح اختبار؛ يُعالَج قبل أي شيء آخر |
| `--check=<path>` | يغطي أيضاً الطرق الجديدة، ورفض المدخلات السيئة (`priority realtime`، `serviceControl`، `backupDelete`، `pauseSet`)، والإيقاف الفعلي (لا صف جديد في الجداول مع استمرار الوحدات)، و18 محاولة خروج من صفحة التطبيق (سطر `leave the app`)، وسطرَي `startup:` و`schema:` |
| `--selftest` | يضيف المجموعات `inputs` و`pause` و`elevated helper` و`schema backup` (قاعدة تركيبية في مجلد مؤقت) |
| `--selftest-admin [--test-service=<name>]` | يضيف المساعد مرفوعاً؛ وتشغيل/إيقاف خدمة حقيقية فقط إن سُمّيت، ويعيدها إلى حالتها. **منذ 1-م:** لا ينشئ مهمة ولا يحذفها (يقرأ المهمة القديمة إن وُجدت ويشغّل إزالتها تشغيلاً جافاً فقط)، ويطبع عدد الخدمات المسموحة كما يراها المساعد مرفوعاً. يكتب تقريره في مساره الثابت فقط عبر `ElevatedStart.WriteNewFile`: يحذف الملف القديم، ينشئ ملفاً جديداً (`CREATE_NEW`)، ثم يقارن المسار النهائي للمقبض (`GetFinalPathNameByHandleW`) بالمسار المقصود؛ إن اختلف (رابط أو junction في الطريق) يحذف ما أنشأه ويخرج بالرمز 2 |
| `--probe-sensors [--acpi=on\|off]` | يذكر البطارية وهل تُقرأ منطقة ACPI |
| `--startup-trace=<file>` | يكتب علامات زمن البدء (`src/StartupTrace.cs`) |
| `--paused` | داخلي: مثيل يعيد تشغيل نفسه أثناء «إيقاف حتى إعادة التشغيل» يمرره لخلفه |

---

# الجزء الثاني — البنية المستهدفة (تصميم، لم يُبنَ)

## 9. البرنامج المساعد قصير العمر (المرحلة 1؛ يُستخدم في 5 و6) — مبني في المرحلة 1

### 9.1 الشكل

وضع تشغيل في الملف التنفيذي نفسه، لا ملف ثانٍ (س7؛ وأكّده المستخدم بعد المراجعة 1-م في 2026-12-09: لا NativeAOT ولا ملف تنفيذي ثانٍ، مع توثيق الخطر المتبقي في 9.3). السبب: التوزيع ملف واحد والمثبِّت ينسخ ملفاً واحداً؛ ملف ثانٍ يعني ملفاً ثانياً يُوقَّع ويُحدَّث ويمكن أن يختلف إصداره. والسابقة موجودة (القسم 8، البند 3).

```
ResourceLens.exe --elevated-op <op> [<arg> ...]
```

- `src/ElevatedHelper.cs` (الطرف المرفوع: الجدول، التحقق، التنفيذ، رموز الخروج)، و`src/ElevatedClient.cs` (الطرف غير المرفوع: التشغيل الجاف، `runas`، قراءة الرمز، سجل التدقيق)، و`src/ServiceControl.cs` (سياسة الخدمات وعمليات SCM).
- التوزيع **أول سطر** في `Program.Main`، قبل فحص الحاوية وقبل أي قراءة للإعدادات أو للبيئة: `if (args.Length > 0 && args[0] == ElevatedHelper.Switch) return ElevatedHelper.RunProcess(args);`. المفتاح يجب أن يكون المعامل الأول.
- لا يُحمَّل WebView2 ولا الواجهة ولا الإعدادات ولا مجلد البيانات في هذا الوضع. مُهيِّئات الوحدات (`[ModuleInitializer]`) تعمل في كل الأوضاع، ولذلك صار `Features.Register` يأخذ دالة إنشاء ولا تُنشأ الوحدات إلا في `Features.Start` (القسم 7).
- `[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]` في `Program.cs`، و`atiadlxx.dll` يُحمَّل من System32 فقط: لا تُحمَّل مكتبة أصلية من مجلد التثبيت الذي يكتب فيه المستخدم.

### 9.2 التشغيل

`ElevatedClient.Run(op, args)`:

1. **تشغيل جاف** بالدالة نفسها التي يستعملها المساعد (`ElevatedHelper.Execute(…, dryRun: true)`): طلب غير صالح أو هدف محمي ينتهي هنا، فلا يظهر طلب UAC لشيء سيُرفض.
2. إن كان التطبيق مرفوعاً أصلاً (فئة ج): التنفيذ داخل العملية بالمسار نفسه، بلا UAC.
3. لعمليات `service.*`: محاولة بصلاحيات المستخدم أولاً (بعض الخدمات تسمح للمستخدم بتشغيلها). إن رُفضت بـ `ERROR_ACCESS_DENIED` فقط يُنتقل إلى الخطوة 4.
4. `Process.Start(new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = true, Verb = "runas", ArgumentList = { "--elevated-op", op, …args } })`. `ArgumentList` يقتبس كل معامل؛ والمُحقِّقات ترفض `"` ومحارف التحكم أصلاً. طلب واحد في كل مرة (`Monitor.TryEnter`، وإلا `busy`). إلغاء UAC (‏`ERROR_CANCELLED` 1223) = `uac-cancelled`. الانتظار 60 ثانية (المساعد ينهي نفسه بعد 50).

سجل التدقيق: `ElevatedClient` (الطرف غير المرفوع) يكتب لكل طلب سطراً في `elevated.log`: الوقت، العملية، المعاملات (مقصوصة إلى 120 حرفاً ومنظفة من محارف التحكم وعلامات الاقتباس)، النتيجة، والمسار (`refused` / `in-process` / `direct` / `uac`). يُنقل إلى `elevated.old.log` عند 512 KB. المساعد نفسه لا يكتب سجلاً.

### 9.3 تمرير المعاملات

**كل الطلب على سطر الأوامر، ولا مصدر آخر.** المساعد لا يقرأ ملف طلب ولا stdin ولا متغير بيئة ولا `settings.json`. بذلك ما يعرضه UAC في «إظهار التفاصيل» هو بالضبط ما سيُنفَّذ، ولا توجد نافذة زمنية لتبديل الطلب بعد الموافقة.

فحص نصي عام قبل مُحقِّق العملية (مبني): اسم العملية مطابق حرفياً (حساس لحالة الأحرف)؛ عدد المعاملات مساوٍ تماماً؛ كل معامل 1–512 حرفاً بلا محارف تحكم وبلا `"`.

**حدّ هذا الوعد — الخطر المتبقي (مراجعة 1-م، F2).** «لا يقرأ متغير بيئة» صحيح لكود المساعد وحده. مضيف .NET ووقت التشغيل يقرآن قبل `Main` متغيرات بيئة، منها `DOTNET_*` و`CORECLR_ENABLE_PROFILING`/`CORECLR_PROFILER`/`CORECLR_PROFILER_PATH` (تحميل profiler أصلي داخل العملية). و`DOTNET_STARTUP_HOOKS` لا يعمل في هذا النشر لأن `StartupHookSupport` معطّل افتراضياً مع التقليم (حسب وثائق .NET؛ لم يُتحقَّق بتجربة). والعملية التي يرفعها `runas` تبني بيئتها من ملف المستخدم، ومنه `HKCU\Environment` الذي يكتبه أي برنامج يعمل بحساب المستخدم. أي إن برنامجاً خبيثاً بالحساب نفسه قد يجعل وقت التشغيل يحمّل كوده داخل أي عملية .NET يرفعها المستخدم بعد ذلك، ومنها المساعد والتطبيق المرفوع كله (`restartAsAdmin`). هذا لا يخص ResourceLens، وMicrosoft لا تعدّ الانتقال بين عمليتين للمستخدم نفسه عبر UAC حدّاً أمنياً (UAC ليس security boundary في معايير الخدمة الأمنية لـ Windows)؛ وبرنامج بهذه القدرة يستطيع أصلاً استبدال الملف التنفيذي في مجلد التثبيت (9.7). **قرار المستخدم (2026-12-09):** المساعد يبقى في `ResourceLens.exe`، ويُوثَّق الخطر هنا وفي `PROGRESS.md`. ما خُفِّف دون تغيير الشكل: (1) لا شيء يعمل مرفوعاً دون موافقة UAC يراها المستخدم (أُزيلت مهمة الدخول المرفوعة، F1)؛ (2) التشغيل المرفوع يرفض مفاتيح التشخيص التي تكتب في مسار من سطر الأوامر أو تحمّل الواجهة من القرص (القسم 8)؛ (3) تقرير `--selftest-admin` في مساره الثابت فقط، ملفاً جديداً لا يمر عبر رابط. و`RESOURCELENS_DATADIR` (ومعه `RESOURCELENS_DEVPORT` في Debug) يقرؤه التطبيق المرفوع كله لا المساعد، كما في 1.4.2: مسجَّل ولم يُغيَّر.

### 9.4 القائمة البيضاء والتحقق

جدول ثابت في الكود (`ElevatedHelper.Ops`): اسم العملية ← عدد المعاملات بالضبط ← مُحقِّق نصي ← دالة تفحص حالة النظام ثم تنفّذ (أو تكتفي بالفحص في التشغيل الجاف). المراحل تضيف صفوفاً؛ لا يوجد صف عام.

| العملية | المرحلة | المعاملات والتحقق (داخل المساعد) | ما لا تفعله أبداً |
|---|---|---|---|
| `service.start` / `service.stop` / `service.restart` `<name>` | 1 (س6) — **مبني** | الاسم 1–256 حرفاً من الحروف والأرقام و` _-.$@(){}+,#&'` فقط، لا يبدأ ولا ينتهي بمسافة؛ ثم يُطابَق (بلا حساسية لحالة الأحرف) بقائمة SCM لخدمات Win32 (`0x30`)، ويُفتح المقبض **بتهجئة SCM**؛ ثم تُقرأ من المقبض نفسه: النوع، الحالة، الأوامر المقبولة، نوع البدء، `LaunchProtected`؛ واسم ملف العملية المضيفة من PID الخدمة إن كانت تعمل؛ ثم `ServicePolicy.Evaluate` (القسم 9.8). إعادة التشغيل تحتاج السماح بالإيقاف والتشغيل معاً. الإيقاف لا يُجبر الخدمات المعتمدة (`ERROR_DEPENDENT_SERVICES_RUNNING` يُعاد كما هو). الانتظار 20 ثانية لكل خطوة | لا إنشاء ولا حذف خدمة، ولا تغيير إعدادها |
| `autostart.register` | **حُذف** في مراجعة 1-م (قرار المستخدم، F1). كان `--register-task` في 1.4.2 | — (يُرفض كأي عملية غير معروفة: 10) | لا عملية في الجدول تنشئ مهمة |
| `autostart.unregister` | 1 — **مبني**؛ ضُيِّق في 1-م | بلا معاملات. لمستخدم سطح المكتب فقط (16). يقرأ تعريف `\ResourceLens` (`schtasks /Query /XML`) ولا يحذفه إلا إن كان فيه مُنفِّذ واحد هو هذا الحساب (SID، أو اسم يُترجم إليه) و`<Actions>` واحد فيه `Exec` واحد اسم ملفه `ResourceLens.exe`، بلا `ComHandler` ولا غيره (`Autostart.IsLegacyTask`). لا مهمة = 0؛ تعذّرت القراءة أو لم تطابق = 13 بلا أثر | لا يحذف مهمة حساب آخر، ولا مهمة تشغّل برنامجاً آخر، ولا مهمة باسم آخر |
| `service.starttype` `<name> <auto\|auto-delayed\|manual\|disabled>` | 5 — **مبني** | الاسم كما سبق ويُطابَق بقائمة SCM ويُفتح بتهجئتها؛ القيمة من الأربع فقط (بالحروف نفسها)؛ من المقبض نفسه: النوع والحالة ونوع البدء الحالي و`LaunchProtected` والمضيف؛ ثم `ServicePolicy.StartTypeRefusal`: يُرفض كل تغيير لخدمة لكل مستخدم أو تعريف، أو نوع بدئها الحالي `boot`/`system`، أو **لا يوقفها ResourceLens** (محمية، أساسية، أمنية أو منتج أمني، تحديث/نسخ احتياطي، مضيف غير مُتحقَّق منه أو حرج، لا تقبل الإيقاف)؛ وخدمات الوصول عن بُعد لا تُجعل تبدأ أسهل (يدوي ← تلقائي، معطّل ← غيره). التنفيذ `ChangeServiceConfigW` (نوع البدء فقط، كل ما عداه `SERVICE_NO_CHANGE`) و`ChangeServiceConfig2W` للتأجيل | لا `boot`/`system`، لا حذف، لا تغيير لمسار أو حساب أو اعتماديات |
| `firewall.block` `<exePath>` / `firewall.unblock` `<exeName>` | 5 — **مبني** | النص: مسار مطلق محلي (لا `\\`)، ينتهي بـ `.exe`، بلا `"` ولا `%` ولا مسافة طرفية (`ModNetFirewall.BlockPathLooksValid`/`ExeNameLooksValid`)؛ الحالة: الاسم ليس في `Protected` ولا في قائمة برامج الحماية، والمسار كما أُعطي وكما يُحل (`IconUtil.FinalPath`) ليس برنامج حماية ولا منتجاً مسجَّلاً في Security Center (`ModNetFirewall.BlockRefusal`، 13؛ 9-أمني M2)، المسار على قرص محلي (11)، الملف موجود (14)؛ ثم `ModNetFirewall.Block`/`Unblock` كما هما (اسم القاعدة دائماً `ResourceLens block: <exe>`) | لا يحذف ولا يعدّل قاعدة لا تبدأ بهذه البادئة |
| `startup.set` `<hklm\|hklm32\|folderall> <entry> <0\|1>` | 5 — **مبني** | المصدر من الثلاثة فقط (‏`hkcu`/`folder` لا تحتاج المساعد فتُرفض: 11)؛ `entry` بلا محارف تحكم ولا `"`؛ للمجلد اسم ملف فقط (لا `\` ولا `/` ولا `:`)؛ موجود الآن في ذلك المصدر (14)؛ يكتب قيمة `StartupApproved` فقط | لا يحذف قيمة `Run` ولا ملفاً، ولا يكتب خارج `StartupApproved` |
| `tcp.close` `<localIp> <localPort> <remoteIp> <remotePort> <pid>` | 5 — **مبني** | النص (`TcpClose.TextOk`): IPv4 بأربعة أجزاء عشرية بلا أصفار بادئة، منافذ 1–65535 بلا أصفار بادئة، PID ‏≥ 5. لمستخدم سطح المكتب فقط (16). الحالة: الصف موجود الآن في جدول TCP لـ IPv4 بالعناوين والمنافذ والـ PID نفسها (14)، وليس مستمعاً، و**مالك العملية هو حساب المساعد نفسه** (SID رمز العملية) **في جلسته نفسها** غير الصفرية (13). التنفيذ `SetTcpEntry` بالحالة `DELETE_TCB` | لا اتصالات مستخدم آخر ولا خدمات ولا جلسة 0، ولا IPv6 (لا يتيحه Windows) |
| `smart.read` `<diskNumber> <replyPipe>` | 6 — **لم يُبنَ** (ت6.3: سجل صحة NVMe يُقرأ بلا رفع، فلا يلزم المساعد؛ مسار SATA داخل التطبيق حين يعمل مرفوعاً فقط، والـ pipe ينتظر قرار المستخدم) | الرقم 0–15؛ مشغّل القرص من القائمة المدمجة (القسم 16)؛ اسم الـ pipe بالنمط العشوائي المحدد | أوامر قراءة فقط؛ لا شيء لقرص مشغّله خارج القائمة |

قائمة حماية الخدمات حُدِّدت في المرحلة 1 (القسم 9.8) وتُراجَع في 1-م و9-أمني، وطُبِّقت في المرحلة 5 على نوع البدء كما هي (قرار المستخدم س21: لا حجب عام للخدمات غير التابعة لـ Microsoft). قاعدة «نفس المستخدم» مبنية منذ المرحلة 1، وتنطبق اليوم على `autostart.unregister` (كانت لـ `autostart.register` قبل حذفه) و`tcp.close` (`ElevatedHelper.IsDesktopUser`: مستخدم جلسة سطح المكتب من `WTSQuerySessionInformation` يساوي حساب العملية؛ وعند التعذّر تُعدّ «مستخدماً آخر»). عمليات الخدمات لا تحتاجها (الخدمات ليست لمستخدم بعينه، وخدمات المستخدمين مرفوضة أصلاً). سلوكها الفعلي عند الرفع بحساب آخر «غير مُتحقَّق» (لا حساب ثانٍ على جهاز الاختبار).

`--register-task` و`--unregister-task` **حُذفا** في المرحلة 1 وصارا صفّين في الجدول (انحراف عن هذا القسم قبل البناء؛ السبب في `PROGRESS.md`). ثم حُذف `autostart.register` في مراجعة 1-م.

### 9.5 النتيجة

- العمليات بلا بيانات (كل ما في المرحلتين 1 و5): **رمز الخروج فقط**. `0` نجاح، `10` عملية غير معروفة، `11` معامل غير صالح، `12` غير مرفوع، `13` هدف محمي، `14` الهدف غير موجود، `15` أُرسل الطلب ولم تبلغ الخدمة الحالة المطلوبة في المهلة، `16` رُفع بحساب مستخدم آخر، `20` فشل عام، و`0x10000 | (win32 & 0xFFFF)` لخطأ Win32. العميل يترجمها إلى رموز الواجهة (`invalid`، `protected`، `not-found`، `timeout`، `other-user`، `access-denied`، `dependents`، `disabled`، `failed`)، ويضيف ثلاثة لا تأتي من المساعد: `uac-cancelled`، `busy`، و`timeout` حين لا يخرج المساعد في 60 ثانية.
- الرمز لا يحمل إلا «نجح / لماذا لم ينجح». برنامج آخر يشغّل المساعد لا يحصل منه على أكثر من ذلك، ولا يستطيع أن يطلب منه شيئاً بعد بدئه (لا قناة إدخال).
- `smart.read` (المرحلة 6) يحتاج إرجاع بيانات، و`runas` لا يسمح بإعادة توجيه stdout. التصميم: العميل غير المرفوع ينشئ named pipe **لمرة واحدة** باسم عشوائي (128 بت) ويمرر الاسم على سطر الأوامر؛ المساعد يتصل، **يكتب فقط** ولا يقرأ منه شيئاً، ثم يخرج، ويغلق العميل الـ pipe. شروطه: يتصل المساعد بمستوى انتحال `Anonymous` صراحةً (الافتراضي في `NamedPipeClientStream` لا يضبط SQOS فيسمح للخادم بانتحال العميل المرفوع — «غير مُتحقَّق»، يُختبر في المرحلة 6)؛ الحجم الأقصى للرد محدد؛ البيانات مؤشرات صحة قرص لا أسرار. هذا ليس قناة دائمة: يعيش لإجراء واحد، ولا يحمل أوامر.

### 9.6 ترتيب الفحص، وما يرفضه المساعد دائماً

الترتيب داخل `ElevatedHelper.Execute` (مبني): (1) تحليل اسم العملية وعدد المعاملات وأنماطها — فحص نصي بحت بلا أي أثر (10 أو 11)؛ (2) فحص الرفع (12)؛ (3) «نفس المستخدم» حيث يلزم (16)، ثم التحقق مقابل حالة النظام وقوائم الحماية (13 أو 14)؛ (4) التنفيذ. بهذا الترتيب يثبت `--selftest` غير المرفوع الرموز 10 و11 و12 بعمليات أبناء حقيقية، و13 و14 بالتشغيل الجاف، ويبقى لـ `--selftest-admin` ما بعدها.

يرفض: أي عملية خارج الجدول؛ معامل زائد أو ناقص أو لا يطابق نمطه؛ التشغيل بلا رفع (يخرج بـ 12 دون أن ينظر في النظام)؛ أي إجراء ثانٍ؛ أي قراءة لملفات المستخدم أو لإعداداته. مؤقت (`System.Threading.Timer`) ينهي العملية بالرمز 15 بعد 50 ثانية. لا ينشئ نافذة ولا حلقة رسائل. لا يكتب أي ملف (كان يكتب تعريف المهمة المؤقت في `%SystemRoot%\Temp` لـ `autostart.register` قبل حذفها في 1-م).

فحوص المساعد لا تعتمد على فحص الطرف غير المرفوع: التشغيل الجاف في `ElevatedClient` لراحة المستخدم فقط (لا طلب UAC لما سيُرفض)، والمساعد يعيد كل خطوة بنفسه.

حدود «الفحص ثم التنفيذ»: بين فحص السياسة من المقبض والأمر نفسه أجزاء من الثانية، على مقبض واحد مفتوح؛ تغيّر الخدمة فيها يحتاج صلاحية مدير أصلاً.

### 9.7 حدود معروفة (تُعرض على المستخدم — س8)

- طلب UAC يظهر بالاسم نفسه سواء شغّل المساعدَ التطبيقُ أم برنامج آخر تحت الحساب نفسه. الحماية هنا أن القائمة مغلقة ومحدودة الأثر، لا أن المتصل موثوق. بعد حذف `autostart.register` (1-م) لم يبقَ في الجدول ما ينشئ شيئاً يعمل مرفوعاً فيما بعد: أقصى ما يطلبه برنامج آخر، بعد موافقة المستخدم، تشغيل خدمة مسموحة أو إيقافها، أو حذف مهمة 1.4.x القديمة لهذا الحساب.
- الملف التنفيذي مثبَّت في مجلد يكتب فيه حساب المستخدم (`%LOCALAPPDATA%\Programs\ResourceLens`). برنامج تحت الحساب نفسه يستطيع استبداله قبل طلب UAC، وهذا قائم مع `RestartElevated` ومع كل طلب للمساعد. التوقيع (المرحلة 8) يجعل الاستبدال ظاهراً في طلب UAC لكنه لا يمنعه. **قرار المستخدم (س8): يُوثَّق ولا يُغيَّر مكان التثبيت.** والحالة الأخطر، مهمة الدخول المرفوعة التي كانت تشغّل هذا الملف عند كل دخول بلا طلب، **أُزيلت** بقرار المستخدم (2026-12-09، F1): لم يعد ResourceLens ينشئها، ومهمة تركها 1.4.x تُعرض إزالتها (القسم 12). (التحذير `set.elevatedWarn` الذي أُضيف في المرحلة 1 حُذف مع الخيار.)
- بيئة وقت التشغيل .NET قبل `Main`: الخطر المتبقي في 9.3.
- النشر بـ `IncludeNativeLibrariesForSelfExtract=true`: عند كل تشغيل، ومنه المساعد المرفوع، يستخرج المضيف `e_sqlite3.dll` و`WebView2Loader.dll` إلى `%TEMP%\.net\ResourceLens\<hash>\`، وهو مجلد يكتب فيه المستخدم (شوهد على جهاز الاختبار). المساعد لا يستدعي SQLite ولا WebView2 فلا يحمّلهما، لكن هذا يستحق نظر المراجع (1-م).

### 9.8 سياسة الخدمات (مبنية — `ServicePolicy.Evaluate`)

دالة واحدة نقية تقرر، من حقائق يقرؤها المساعد من مقبض الخدمة (وتقرؤها صفحة الخدمات من القائمة لإخفاء الأزرار فقط):

| القاعدة | الأثر | السبب (المفتاح في الواجهة `sv.no.<reason>`) |
|---|---|---|
| خدمة لكل مستخدم (`type & 0xC0`) | لا تشغيل ولا إيقاف | `per-user`: تخص مستخدماً واحداً، وقالبها يخصهم جميعاً |
| ليست خدمة Win32 (مشغّل) | لا شيء | `not-win32` |
| `LaunchProtected ≠ 0` أو تعذّرت قراءته | لا إيقاف | `protected`: Windows يشغّلها عملية محمية (مكافحة البرمجيات الخبيثة وخدمات نظام) |
| قائمة الخدمات الأساسية (`RpcSs`، `DcomLaunch`، `LSM`، `Power`، `PlugPlay`، `BrokerInfrastructure`، `ProfSvc`، `UserManager`، `gpsvc`، `Schedule`، `StateRepository`، `Winmgmt`، `TrustedInstaller`… 21 اسماً) | لا إيقاف | `critical`: إيقافها يُسقط الجلسة أو الدخول أو قدرة Windows على صيانة نفسه |
| قائمة الأمن (`mpssvc`، `BFE`، `WinDefend`، `WdNisSvc`، `Sense`، `MDCoreSvc`، `SecurityHealthService`، `wscsvc`، `EventLog`، `SamSs`، `KeyIso`، `VaultSvc`، `CryptSvc`، `AppIDSvc`، `Sysmon`… ومنذ 1-م `BDESVC` و`TBS` (BitLocker وTPM) و`IKEEXT` و`PolicyAgent` (IPsec): 26 اسماً) | لا إيقاف | `security`: إطفاء الحماية أو التدقيق لا يكون بنقرة خلف طلب UAC باسم ResourceLens |
| (1-م) عمليتها المضيفة برنامج حماية مسجَّل في Windows Security Center (‏WMI `root\SecurityCenter2`: `AntiVirusProduct` و`AntiSpywareProduct` و`FirewallProduct`، الحقلان `pathToSignedProductExe` و`pathToSignedReportingExe`): الملف نفسه، أو أي ملف في مجلده إن كان مجلداً خاصاً بالمنتج (لا جذر قرص، ولا تحت Windows، ولا Program Files أو ProgramData نفسهما). المتغيرات في المسار تُفك من قائمة مجلدات معروفة فقط؛ غيرها لا يطابق شيئاً. النتيجة مخبأة 30 ثانية، ومهلة الاستعلام 5 ثوانٍ؛ تعذّره = قائمة فارغة (تبقى القوائم بالاسم) | لا إيقاف | `security` |
| (1-م) قائمة الصيانة (`wuauserv`، `UsoSvc`، `WaaSMedicSvc`، `BITS`، `DoSvc`، `InstallService`، `msiserver`، `VSS`، `swprv`، `wbengine`، `SDRSVC`، `fhsvc`، `W32Time`: 13 اسماً) | لا إيقاف | `servicing`: إيقافها في منتصف عمل يترك تحديثاً أو تثبيتاً أو نسخة احتياطية ناقصة، أو الساعة خاطئة (الشهادات وKerberos والسجلات تعتمد عليها) |
| (1-م) تعمل، ومسار عمليتها المضيفة لا يُقرأ، والقارئ مرفوع | لا إيقاف | `unverified`: لا يُعرف ما الذي سيتوقف معها، فالقرار «لا» (fail-closed). في قائمة الصفحة والتشغيل الجاف غير المرفوعين يُؤجَّل القرار إلى المساعد (`ServiceHost.Deferred`): 121 من 129 عملية مضيفة لخدمات عاملة لا تُقرأ بلا رفع على جهاز الاختبار. للحالة المؤجَّلة لا تُجرَّب المحاولة المباشرة بصلاحيات المستخدم للإيقاف وإعادة التشغيل (رمز `ACCESS_DENIED` يحوّلها إلى المساعد الذي يقرأ المضيف ويقرر) |
| مستضافة في `lsass.exe` أو `services.exe` أو `wininit.exe` أو `winlogon.exe` أو `csrss.exe` أو `smss.exe` | لا إيقاف | `critical` |
| تعمل ولا تقبل `SERVICE_ACCEPT_STOP` | لا إيقاف | `not-stoppable` |
| نوع البدء «معطّل» | لا تشغيل | `disabled`: يحتاج تغيير نوع البدء (المرحلة 5) |
| قائمة الوصول عن بُعد (`RemoteRegistry`، `WinRM`، `sshd`، `TermService`، `SessionEnv`، `UmRdpService`، `RemoteAccess`، `SharedAccess`، `TlntSvr`، `W3SVC`، `FTPSVC`؛ ومنذ 1-م: `LanmanServer`، `WebClient`، `upnphost`، `SSDPSRV`، `FDResPub`، `fdPHost`، `RasAuto`، `SNMP`، `SNMPTrap`، `WMPNetworkSvc`، `icssvc`، `p2psvc`، `p2pimsvc`، `PNRPsvc`، `PNRPAutoReg`، `simptcp`، `LPDSVC`، `iprip`)، و(1-م) وكلاء الوصول والإدارة عن بُعد من طرف ثالث ببادئة الاسم (`TeamViewer`، `AnyDesk`، `RustDesk`، `SplashtopRemoteService`، `chromoting`، `LogMeIn`، `uvnc_service`، `tvnserver`، `Parsec`، `AteraAgent`، `NinjaRMMAgent`، `Mesh Agent`، `ScreenConnect Client`… 23 بادئة) | لا تشغيل | `exposes`: تشغيلها يفتح الجهاز للشبكة |
| غير ذلك | مسموح | — |

ترتيب قرار الإيقاف: `protected` ← `critical` ← `security` (بالاسم أو برنامج حماية) ← `servicing` ← `unverified` ← المضيف الحرج ← `not-stoppable`. القوائم اجتهاد مكتوب في الكود، لا قائمة من Microsoft. إيقاف `Spooler` و`iphlpsvc` و`LanmanServer` مسموح عمداً: إيقافها يقلل التعرض ولا يُسقط حماية. ما بقي (1-م): خدمة حماية من طرف ثالث غير محمية بـ `LaunchProtected` وغير مسجّلة في Security Center وغير مذكورة بالاسم يمكن إيقافها بعد UAC؛ وبادئات الوكلاء لا تعرف وكيلاً غيّر اسمه. على جهاز الاختبار (297 خدمة، غير مرفوع): قبل 1-م التشغيل متاح لـ 262 والإيقاف لـ 224؛ بعدها التشغيل لـ 252 والإيقاف لـ 210–211، منها 84–87 يقرر فيها المساعد المرفوع لأن مضيفها لا يُقرأ بلا رفع (العدد يتغير مع الخدمات العاملة بين تشغيل وآخر)؛ و24 خدمة لكل مستخدم مرفوضة. العدد كما يراه المساعد مرفوعاً يطبعه `--selftest-admin` («غير مُتحقَّق»).

## 10. تقييد التنقل في WebView2 (المرحلة 1) — مبني

في `MainForm.InitAsync` قبل `Navigate`:

- **المضيف منذ مراجعة 1-م (F7): `resourcelens.example`** (`MainForm.Host`). `.app` نطاق علوي حقيقي، و`resourcelens.app` اسم يمكن لأي أحد تسجيله؛ `.example` محجوز (RFC 2606) فلا يكون أبداً موقعاً حقيقياً. الفلتر `AddWebResourceRequestedFilter("https://resourcelens.example/*", All, CoreWebView2WebResourceRequestSourceKinds.All)` بثلاثة معاملات حتى تصل إلى `OnResource` طلبات العمّال (workers) أيضاً؛ وعلى WebView2 لا يعرف هذه الصيغة يُرجع إلى صيغة المعاملين (سطر في السجل). `--selftest` (مجموعة `inputs`) يفحص أن لا ملف واجهة مضمَّناً يذكر المضيف، القديم أو الجديد: الصفحة تصل إلى ملفاتها بعناوين نسبية فقط. نتيجة جانبية: الأصل تغيّر، فما في `localStorage` لأصل `resourcelens.app` لا يُقرأ. الوحيد فيه `rl.span` (مدى العرض في «نظرة عامة») فيعود مرة واحدة إلى الافتراضي؛ الإعدادات كلها في `settings.json` لا في المتصفح.
- `MainForm.IsOwnPage(uri)`: `Uri.TryCreate` مطلق، المخطط `https`، المنفذ الافتراضي، بلا userinfo، والمضيف يساوي `MainForm.Host` (بلا حساسية لحالة الأحرف، بعد التحليل لا `StartsWith`).
- `core.NavigationStarting` و`core.FrameNavigationStarting`: غير صفحة التطبيق `e.Cancel = true`. يشمل `about:blank` و`data:` و`file:` و`javascript:` وأي `http(s)` آخر.
- `NewWindowRequested` يبقى ملغى (`e.Handled = true` بلا نافذة)؛ `DownloadStarting` ملغى؛ `PermissionRequested` مرفوض دائماً (كاميرا، ميكروفون، موقع، حافظة…).
- `AreHostObjectsAllowed = false`، `IsGeneralAutofillEnabled = false`، `IsPasswordAutosaveEnabled = false`.
- `NavigationCompleted` يتجاهل ما ليس صفحة التطبيق أو لم ينجح. أول 5 محاولات محجوبة في كل تشغيل تُكتب في `errors.log` (المخطط والمضيف فقط، لا المسار ولا الاستعلام).
- `OnMessage` يرفض أي رسالة `e.Source` لها ليس صفحة التطبيق، ويحلل الطلب داخل `try`.
- **Content-Security-Policy** على كل استجابة من `OnResource` (مع `X-Content-Type-Options: nosniff`): `default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self'; connect-src 'self'; frame-src 'none'; object-src 'none'; base-uri 'self'; form-action 'none'`. لا سكربت مضمّن ولا `eval` ولا معالج أحداث في السمات ولا طلب لمضيف آخر. لذلك استُبدلت سمتا `onerror` في `ui/app.js` بسمة `data-ph` ومستمع مفوَّض. (`style-src 'unsafe-inline'` باقٍ لأن الواجهة تستعمل سمات `style` كثيراً.)
- الروابط الخارجية الشرعية تبقى خارج WebView2 عبر `Process.Start` من C#: بحث Bing، صفحة تنزيل WebView2، وفتح المجلدات بـ `explorer.exe` (مسار ملف محلي فقط، `IconUtil.IsLocalFile`).
- أصل خادم التطوير غير مسموح في WebView2، خلافاً لنص المهمة: في وضع `--devserver` (Debug فقط) لا تحمّل النافذة الخادم أصلاً؛ الواجهة تعمل في متصفح عادي على `localhost:5178` ولا تمر بـ WebView2، فلا حاجة لاستثناء.
- الاختبار في `AppCheck` (`LeaveTheApp`): 18 محاولة خروج (منها `location.href`/`assign`/`replace`، `about:blank`، `data:`، `file:`، `window.open`، رابط بـ `target=_blank`، نموذج POST، `meta refresh`، إطار، سكربت خارجي، سكربت مضمّن، معالج في سمة، صورة وطلب `fetch` لمضيف آخر، و`eval`/`new Function` من `setTimeout`) ثم التأكد أن الصفحة ما زالت `https://resourcelens.example/index.html` وأن مخالفات CSP سُجّلت.

## 11. النسخة الاحتياطية قبل الترحيل (المرحلة 1) — مبني

`src/StoreBackup.cs` (‏`partial class Store`)، يُستدعى من مُنشئ `Store` بعد `SetAsideIfDamaged` وإعدادات الاتصال:

- رقم المخطط `PRAGMA user_version`؛ المخطط الحالي = **5** منذ المرحلة 3 (`Store.SchemaVersion`؛ كان 4). ملف بلا رقم (كل ملفات 1.4.2) يُعرف من بنيته: بلا `fg_iid` = 1، بلا أعمدة الحساسات = 2، مع الفهرس `iproc_iid_ts` = 3، بلا أعمدة البطارية = 4، وإلا 5. خطوة v4←v5 إضافة فقط: `ALTER TABLE sys ADD COLUMN` للأعمدة الثلاثة (لأن `CREATE TABLE IF NOT EXISTS` لا يضيف أعمدة إلى جدول موجود). **أثرها: ملف 1.4.2 المكتمل (وملف v4) صار يحتاج تغييراً، فتُؤخذ له نسخة احتياطية كاملة** (نحو 160 MB على بيانات خط الأساس) بعد أن كان يُختم رقمه فقط. ملف v4 «قابل للتسجيل» بلا الأعمدة، فإن تعذّرت النسخة تُؤجَّل الترقية ويستمر التسجيل (القسم 6.1).
- `Store.Inspect` يقرأ الحالة بلا تغيير: فارغ؟ الرقم؟ مكتمل؟ **يمكن التسجيل فيه كما هو؟** (كل الجداول والأعمدة موجودة؛ الفرق فهارس فقط).
- ملف جديد: يُنشأ المخطط ويُختم الرقم. ملف 1.4.2 مكتمل (حالة المستخدم): **يُختم الرقم فقط، بلا نسخة** (لا تغيير في المخطط). ملف رقمه أعلى من 4 (إصدار أحدث): يُترك كما هو.
- ملف يحتاج تغييراً: نسخة أولاً بـ `SqliteConnection.BackupDatabase` من الاتصال المفتوح (لقطة متسقة لملف WAL، لا تغلق شيئاً ولا تفرض checkpoint) إلى `history.backup.tmp`؛ ثم `journal_mode=DELETE` (ملف واحد مستقل بلا `-wal`) و`quick_check`؛ ثم إعادة التسمية إلى `history.backup-v<القديم>-<yyyyMMdd-HHmmss>.db`. نسخة ناقصة لا تحمل أبداً اسم نسخة احتياطية.
- الاختيار بين `VACUUM INTO` و`BackupDatabase` حُسم بالقياس (الأرقام في `PROGRESS.md`): كلاهما متسق؛ `BackupDatabase` اعتُمد لأنه يعمل من الاتصال المفتوح نفسه ولا يحتاج نصاً بمسار في SQL.
- شرط المساحة: حجم الملف مع `-wal` + 128 MB. ثم الترحيل في **معاملة واحدة** مع ختم الرقم.
- **بلا نسخة لا تغيير**: إن تعذّرت النسخة (لا مساحة، تعذّرت الكتابة، فشل الفحص) أو فشل الترحيل نفسه، يبقى الملف كما كان. إن كان يمكن التسجيل فيه كما هو (مثل v3) يستمر التطبيق ويُعلم المستخدم ببالون ويُعاد المحاولة في التشغيل التالي؛ وإلا (v1/v2) يُرمى `StoreUpgradeException` ويعرض `Program.Main` رسالة واضحة بالعربية أو الإنجليزية ويخرج بالرمز 3 دون أن يسجّل.
- الاحتفاظ: **أحدث نسختين** (`KeepBackups = 2`، شاملةً الجديدة)، لأن نسخة ما قبل ترقية معيبة يجب أن تبقى بعد الترقية التي تصلحها. التقليم أيضاً بعد ترحيل فاشل، حتى لا يملأ تشغيلٌ يفشل كل مرة القرصَ بالنسخ. تُعرض في بطاقة «البيانات» باسمها وتاريخها وحجمها ورقم مخططها، مع حذف بتأكيد؛ `backupDelete` يقبل اسماً يطابق النمط تماماً فقط.
- **منذ مراجعة 1-م (F6):** `Prune(dir, keep)` لا يحذف النسخة التي صُنعت للتو أبداً (تُستثنى ويُبقى معها `KeepBackups − 1` من غيرها)، حتى لو حملت نسخة أقدم تاريخاً أحدث في اسمها (ساعة الجهاز تغيّرت). الترتيب بوقت الكتابة في نظام الملفات ثم الاسم، لا بالتاريخ في الاسم. النمط صارم: `^history\.backup-v([0-9]{1,4})-([0-9]{8}-[0-9]{6})\.db\z` (أرقام ASCII فقط، لا سطر جديد في آخر الاسم)، ورقم المخطط بـ `int.TryParse(…, NumberStyles.None, InvariantCulture)`؛ اسم لا يطابق لا يُعدّ نسخة فلا يُعرض ولا يُحذف، وملف لا يُقرأ تاريخه يُتخطّى وحده. سبب فشل النسخة من رمز SQLite: 13 = `no-space`، و11/26 = `corrupt` (الملف الأصلي تالف؛ رسالة الترقية المحجوبة تنصح بنقل `history.db` جانباً)، وغيرهما `write-failed`.
- `features.db` **لا** يُنسخ (انحراف عن الاقتراح السابق): مخططه ليس جزءاً من هذا المسار؛ كل وحدة تنشئ جداولها بـ `IF NOT EXISTS`، وتلفه يُعالَج بتنحيته.
- بدء التشغيل: فتح `Store` صار على خيط عامل وأيقونة الدرج قبله (القسم 2)، ونافذة `StartupNotice` تظهر إن تجاوز الفتح ثانيتين. على بيانات بالحجم الحقيقي استغرقت النسخة مع فحصها نحو 1.5–1.8 ثانية والترحيل 39–60 ms.

## 12. بقية بنود المرحلة 1 — مبني

| البند | ما بُني | الملفات |
|---|---|---|
| ACPI اختياري | `AcpiThermal` بثلاث حالات: `null` = تلقائي (مغلق إن وُجدت بطارية)، `true`، `false`. `Native.HasBattery` (`GetSystemPowerStatus`؛ «لا بطارية» فقط عند `BatteryFlag & 128`، و«غير معروف» يُعدّ بطارية). `Sensors.AcpiWanted` يقرر، والعداد يُضاف فقط عند التفعيل. `SensorHub.Configure(enabled, acpi)` يعيد إنشاء `Sensors` عند التغيير. **المرقّون (س5):** `AcpiNotice` (0 لم يُقيَّم، 1 بانتظار الجواب، 2 انتهى): يُقيَّم مرة واحدة؛ إن لم يكن الإعداد محدداً وفي الجهاز بطارية، ومرّت 180 ثانية و12 قراءة بلا حرارة معالج من أي مصدر، وفي `sys` قيم `cpu_temp` سابقة، يظهر بالون وحوار لمرة واحدة بزرّين (`acpiNoticeAnswer`) | `Sensors.cs`، `SensorHub.cs`، `AppSettings.cs`، `Native.cs`، `TrayApp.cs`، `Api.cs`، `ui/safety.js` |
| استثناء العناوين | `TitleExcludedApps` (حتى 200 اسم، تُنظَّف في `Normalize` إلى اسم الملف التنفيذي). في `Collector.Sample` العنوان **لا يُقرأ أصلاً** إن كان التطبيق مستثنى أو العناوين مغلقة أو التسجيل موقوفاً؛ واللقطة الحية لا تعرض عنوان عملية لتطبيق مستثنى. العناوين المسجلة قبل الإضافة تبقى (مذكور في الواجهة) | `Collector.cs`، `AppSettings.cs`، `Api.cs` (`knownApps` للاقتراحات)، `ui/safety.js` |
| إيقاف التسجيل مؤقتاً | `src/RecordingPause.cs`. `PausedUntil` في الإعدادات (‏Unix ms؛ 0 = يعمل؛ ‎-1 = حتى الاستئناف؛ المؤقت يُقيَّد بساعة في `Normalize` ويبقى بعد إعادة التشغيل). «حتى إعادة التشغيل» في الذاكرة فقط، ويمرره المثيل الذي يعيد تشغيل نفسه (المراقب، الإصلاح، التشغيل كمدير) بـ `--paused`. عدّاد `Epoch` يجعل العينة التي تعبر تغيّر الحالة لا تُخزَّن. أثناء الإيقاف: العينة تُؤخذ للعرض الحي، بلا `Store.Insert` ولا معرّفات تطبيقات جديدة ولا عناوين ولا أحداث؛ `Features.OnSample` يُستدعى مع `Recording=false`: `ModRules` يطبّق القواعد ولا يكتب سجل نشاطه، `ModNet` ينبّه ولا يكتب، `ModCounters` يجمع ولا يكتب. `saveSettings` من الصفحة لا يغيّر `PausedUntil` ولا `AcpiNotice` ولا `LegacyTaskNotice` (يملكها التطبيق). **منذ مراجعة 1-م (F5):** الحالة تُعاد قراءتها داخل العينة نفسها (عدّاد `Epoch` والإيقاف) قبل إنشاء معرّفات الأسماء، وقبل قراءة عنوان النافذة، وقبل `Persist`: إيقاف يُضغط في منتصف عينة يمنع تسجيلها، ولا يُقرأ عنوانٌ بعده | `RecordingPause.cs`، `Collector.cs`، `Features.cs`، الوحدات الثلاث، `TrayApp.cs`، `Api.cs`، `ui/safety.js` |
| بدء التشغيل | القياس بعلامات `StartupTrace`: الأيقونة كانت تنتظر `quick_check` (نحو 0.8–1 ثانية على 161 MB). نُقل فتح `Store` إلى خيط عامل والأيقونة قبله. `Features.Start` لم يُنقل (القياس لم يُظهر حاجة) | `TrayApp.cs`، `Store.cs`، `StartupTrace.cs` |
| تحذير مهمة الدخول المرفوعة (س8) | **استُبدل في مراجعة 1-م (F1، قرار المستخدم):** خيار «البدء مع Windows كمسؤول» وتحذيره (`set.elevated*`) أُزيلا من الإعدادات والنصوص و`saveSettings`. `Autostart.Apply` يضبط مفتاح Run فقط ولا يطلب UAC، و`Autostart.Repair` عند البدء يعيد مفتاح Run لمن كان اختار البدء كمسؤول. **مهمة 1.4.x المتبقية:** عند البدء (‏`TrayApp.CheckLegacyTask`، في الخلفية، قراءة فقط، وليس لمجلد بيانات اختباري) يُفحص `\ResourceLens` بـ `Autostart.FindLegacyTask` (لا شيء / مهمتنا / غيرها). أول مرة تُوجد فيها مهمتنا: `LegacyTaskNotice` = 1، بالون في الدرج، وحوار لمرة واحدة في النافذة (الآن أو عند فتحها) يشرح الخطر بإيجاز بزرّين: «إزالة مهمة البدء القديمة» (‏`legacyTaskRemove` ← `ElevatedClient.Run("autostart.unregister")`، طلب UAC واحد بنقرة المستخدم) و«ليس الآن» (‏`legacyTaskDismiss`)؛ كلاهما يجعل الحالة 2. وفي بطاقة «التشغيل مع ويندوز» صف بالزر نفسه ما دامت المهمة موجودة (‏`legacyTask`). مهمة باسم ResourceLens لا تطابق لا تُلمس (سطر في السجل). إلغاء التثبيت يحذف مفتاح Run ويزيل مهمتنا إن وُجدت (طلب UAC واحد ضمن إلغاء بدأه المستخدم؛ لو بقيت لشغّلت مرفوعاً أي ملف يوضع لاحقاً في ذلك المسار). لا شيء آخر يطلب UAC تلقائياً: البدء والإيقاف والشاشة العائمة والإشعارات و`saveSettings` لا تستدعي `ElevatedClient` أبداً (F4) | `Autostart.cs`، `AppSettings.cs`، `TrayApp.cs`، `Api.cs`، `MainForm.cs`، `Uninstaller.cs`، `ElevatedHelper.cs`، `ui/app.js`، `ui/i18n.js`، `ui/safety.js` |

## 13. إدارة العمليات (المرحلة 2) — مبني (1.5.0)

وحدة `src/ModProc.cs` (‏`IFeature`، المعرّف `proc`، تُسجَّل بـ `[ModuleInitializer]`) وملفات `src/ModProcNative.cs` (‏P/Invoke)، `src/ModProcPolicy.cs` (‏`ProcPolicy` و`ProcUsers`)، `src/ModProcSuspend.cs` (‏`ProcSuspend`)، `src/ModProcWindows.cs` (‏`ProcWindows` و`WindowPicker`)، وواجهة `ui/proc.js` و`ui/proc.css`. بلا صلاحيات مسؤول، بلا برنامج مساعد، بلا تغيير في المخطط، بلا تبعيات جديدة، بلا شبكة.

**هوية العملية.** كل عملية تُسمّى للتطبيق بزوج **(PID، وقت البدء بالمللي ثانية)**، بالصيغة نفسها لـ `inst.created` في `Collector` (‏`LiveInstance.Started` حقل جديد). رقم وحده يمكن أن يُعاد استعماله لبرنامج آخر بعد خروج الأول. `ProcPolicy.Open` يفتح العملية بالحقوق المطلوبة ثم يقارن وقت إنشائها من المقبض نفسه بالمرسَل، ويرفض الباقي، ثم يُنفَّذ الإجراء **على المقبض نفسه** الذي فُحص. أي رقم من الصفحة يمرّ بـ `ProcFeature.TryProc`: عدد صحيح 32 بت أكبر من 4 ووقت بدء موجب، وإلا `invalid`.

| الدالة | العمل | الحراسة |
|---|---|---|
| `proc.bulk {action, items[], level?}` | `end` (‏`TerminateProcess` على المقبض) / `priority` (‏`SetPriorityClass`؛ خمسة مستويات و`realtime` مرفوض) / `suspend` / `resume`؛ حتى 200 عنصر، العنصر المكرر يُنفَّذ مرة، ونتيجة لكل عملية `{pid, ok, error}` | `ProcPolicy.Open` لكل عنصر؛ الإجراء من قائمة مغلقة |
| `proc.suspend` / `proc.resume {pid, started}` | لكل خيط: `OpenThread(THREAD_SUSPEND_RESUME)` ثم `SuspendThread`/`ResumeThread`. مقابض الخيوط تبقى مفتوحة ما دامت العملية موقوفة (فلا يُستأنف خيط أعاد النظام استعمال رقمه). تُعاد اللقطة حتى لا يظهر خيط جديد (حتى 5 جولات). لا `NtSuspendProcess`. الاستئناف لما أوقفه التطبيق فقط | سياسة الرفض أدناه |
| `proc.suspended` | قائمة ما أوقفه التطبيق (في الذاكرة، وتُسقط ما خرج). تستدعيها الصفحة مع كل لقطة حية | — |
| `proc.users` | مالك كل عملية في آخر عينة: `OpenProcess(QUERY_LIMITED)` ← `OpenProcessToken` ← `TokenUser`؛ الاسم من `SecurityIdentifier.Translate` للحسابات المحلية والمعروفة، وللحساب العادي الآخر (‏`S-1-5-21-…`) يُعرض آخر رقم فقط **بلا بحث** (البحث قد يصل إلى مُتحكّم نطاق). مخبّأ لكل (PID، وقت البدء). عرض فقط | قراءة |
| `proc.windows {pid, started}` / `proc.window {pid, started, hwnd, action}` | النوافذ العليا المرئية ذات العنوان للعملية (`EnumWindows` بمؤشر دالة غير مُدارة؛ العناوين حيّة لا تُخزَّن). الإجراءات: `show` `minimize` `maximize` `restore` `close` (‏`PostMessage(WM_CLOSE)` لا إنهاء قسري) `topmost` `untopmost`. `ShowWindowAsync` و`SWP_ASYNCWINDOWPOS` فلا يعلّق برنامجٌ معلّق التطبيق | `hwnd` يجب أن يكون نافذة عليا (`GA_ROOT`) تخص الـ PID المذكور، وليس فئة سطح المكتب/شريط المهام |
| `pickWindow {phase: begin أو cancel}` (طريقة جسر على خيط الواجهة في `MainForm.OnMessage`) | تُرسل الصفحة `begin` عند ضغط المؤشر على الأيقونة؛ `WindowPicker` يقرأ `GetCursorPos` و`GetAsyncKeyState` كل 40 مللي ثانية (بلا خطّاف ولا التقاط مؤشر)، ويُبرز النافذة بإطار شفاف للنقر (`WS_EX_TRANSPARENT وNOACTIVATE`)، ويدفع `pickHover` ثم `pickResult` عند الإفلات (أو `cancelled` بـ Esc أو بعد 30 ثانية). النافذة تُحوَّل لجذرها ثم لعملية التطبيق الحقيقية (إطار تطبيقات UWP) | يرفض `begin` إن لم يكن الزر مضغوطاً (`not-held`) |
| `pickFile` (طريقة جسر على خيط الواجهة) | `OpenFileDialog` لملف واحد؛ يرجع مساراً على قرص محلي فقط | `IconUtil.IsLocalFile` |
| `proc.lockers {path}` | Restart Manager: `RmStartSession` ← `RmRegisterResources` (ملف واحد) ← `RmGetList` (حلقة `ERROR_MORE_DATA`) ← `RmEndSession`. لكل برنامج: `pid` و`started` (من `ProcessStartTime`) و`canEnd` وسبب الرفض. للإنهاء تعيد الصفحة العناصر إلى `proc.bulk` | ملف موجود على قرص محلي؛ المجلدات والمشاركات والمسارات النسبية و`\\?\` مرفوضة؛ لا تعداد مقابض ولا إغلاقها |
| `proc.restartExplorer {confirm: true}` | **غير مُتحقَّق على جهاز حقيقي** (لم يُشغَّل آلياً). الخطوات: 1) Restart Manager: `RmRegisterResources` لعمليات `explorer.exe` للمستخدم في جلسته ثم `RmShutdown(0)` (طلب هادئ بلا إجبار) ثم `RmRestart`، وانتظار حتى 8 ثوانٍ لظهور مستكشف بوقت بدء جديد؛ 2) إن لم يظهر: `TerminateProcess` للقديم على مقبض مفحوص (يعيد ويندوز تشغيل الصدفة بنفسه) وانتظار 8 ثوانٍ؛ 3) إن لم يظهر شيء: تشغيل `%WINDIR%\explorer.exe`. النتيجة `{ok, steps[]}` و`ok` لا تكون `true` إلا بعد رؤية مستكشف جديد | `confirm` يجب أن تكون القيمة المنطقية `true`؛ قفل يمنع تشغيلين معاً |

**سياسة الرفض (`ProcPolicy.Refuse`)** بهذا الترتيب: PID ≤ 4 ← ResourceLens نفسه (PID أو اسم الصورة) ← عمليات `msedgewebview2` التي هي من أحفاد التطبيق (تُسلسَل سلسلة الآباء بوقت الإنشاء لتفادي رقم أب أُعيد استعماله) ← علم النواة `IsProcessCritical` ← قائمة `ProcessControl` للأسماء الحرجة (نفس «إنهاء المهمة»: `System، Registry، smss، csrss، wininit، winlogon، services، lsass، LsaIso، fontdrvhost، dwm …`) ← جلسة 0 ← مالك الرمز ليس مستخدم التطبيق (أو تعذّرت قراءته: `access-denied`) = `not-yours`. وللإيقاف المؤقت فقط قائمة إضافية `ProcPolicy.NotSuspended` (حكم تقديري موثّق، لا قائمة مايكروسوفت): `explorer، dwm، csrss، winlogon، wininit، smss، services، lsass، LsaIso، fontdrvhost، LogonUI، userinit، sihost، svchost، ctfmon، taskhostw، RuntimeBroker، ApplicationFrameHost، ShellExperienceHost، StartMenuExperienceHost، SearchHost، SearchApp، TextInputHost، LockApp، ShellHost، audiodg، spoolsv، SecurityHealthSystray، SecurityHealthService، MsMpEng، NisSrv، MpDefenderCoreService، MsSense، SgrmBroker`. السبب: تجميد واحدة منها يجمّد سطح المكتب أو الإدخال أو الصوت أو الطباعة أو الحماية. «إنهاء» المستكشف مسموح كما في مدير المهام.

**الخروج والانهيار.** `Dispose` وخطّاف `ProcessExit` يستأنفان كل ما أُوقف. خيوط موقوفة تبقى موقوفة إن قُتل التطبيق (عدّاد التعليق على الخيط لا على من علّقه)، لذا كل تغيير يُكتب في `proc-suspended.json` (في مجلد البيانات، يُحذف حين تفرغ القائمة)، وعند بدء التطبيق التالي `RecoverFromFile` يستأنف الخيوط بشرط أن تكون العملية هي نفسها (PID + وقت البدء + مالكها المستخدم). عملية تخرج وهي موقوفة تُسقَط من القائمة في العينة التالية (`OnSample` ← `Reap`) وتنبّه الصفحة بإشعار.

**الواجهة (`ui/proc.js`).** بلا تعديل في منطق `app.js` سوى نقطتي ربط موجودتين أصلاً (`PROC_MENU_EXT`, `HOST_EVENTS`, `ON_INIT`): الملف يلتف على `renderLive` كما يفعل `safety.js` مع `renderRec`، ويعترض النقر والقائمة السياقية على `#liveTable` في طور الالتقاط. التحديد المتعدد (نقرة، Ctrl، Shift، مربّع، Ctrl+A) في عرضي «التفاصيل» و«الشجرة» (عرض «التطبيقات» يبقى بتحديده المفرد لأن صفّه تطبيق لا عملية). الشجرة **جدول أصلي قابل للطي** لا مخطط ECharts: الأعمدة نفسها وأشرطة الاستهلاك، والتحديد والقائمة والبحث تعمل بالكود نفسه، وتتحمل مئات الصفوف بلا بناء رسم؛ مخطط الشجرة يعيد رسم كل شيء ويصعّب التحديد المتعدد. الأب يُعدّ أباً فقط إن بدأ قبل ابنه. التجميع بحسب المستخدم يعيد ترتيب الصفوف بعد رسمها (عرض فقط). حالة «موقوفة» شارة على الصف وعبارة مشطوبة وتعتيم، وشريط تحذير فوق الجدول بقائمة ما أوقفه التطبيق وزر «استئناف» لكل عنصر وللكل. كل نص بالعربية والإنجليزية في `Object.assign(I18N…)` داخل `proc.js` (مفاتيح `pm.*` و`pm.err.*`).

مخاطر معروفة (تُعرض في نص التأكيد): إيقاف عملية وهي تمسك قفلاً مشتركاً أو تُجيب عن نافذة قد يجمّد برامج أخرى؛ وإنهاء عملية بالإنهاء القسري لا يُبقي لها فرصة لحفظ عملها.

## 14. التاريخ والتحليل (المرحلة 3) — مبني (1.5.0)

وحدة `src/ModHistory.cs` (‏`IFeature`، المعرّف `history`، بادئة الدوال `history.`، جداول `history_*` في `features.db`) ومعها `src/HistoryRecent.cs` و`src/HistoryCalendar.cs` و`src/HistoryWatch.cs` و`src/Thresholds.cs` و`src/Battery.cs`؛ والواجهة `ui/history.js` و`ui/history.css` و`ui/thresholds.js`؛ والفحوص `src/SelfTestHistory.cs` و`src/AppCheckHistory.cs`. بلا تبعيات جديدة، بلا رفع، بلا شبكة. كل دالة جديدة تفحص معاملاتها في C# وترجع `{ok:false, error:"invalid", detail:<المعامل>}` لأي نوع أو مدى خاطئ (عدد بكسر، نص مكان عدد، سالب، خارج الحد).

| الدالة | العمل | المعاملات المقبولة |
|---|---|---|
| `history.recent {since?}` | عينات الحلقة الأحدث من `since` كأعمدة `{t, cpu, mem, memPct, gpu, diskR, diskW, netRx, netTx, cpuTemp, gpuTemp}` مع `running` و`enabled` و`always` و`window` و`startedAt` (بدء الحلقة الحالية) و`capacity` و`bytes` | `since` عدد صحيح ≥ 0 |
| `history.setRecent {on?, always?}` | `on`: السماح بالحلقة أو إيقافها؛ `always`: «احتفظ دائماً بآخر 10 دقائق» (تعمل والنافذة مغلقة أيضاً). يُحفظان في `history.json`؛ الإيقاف يفرّغها | قيمتان منطقيتان، واحدة على الأقل |
| `history.calendar {days?, metric?}` | لكل يوم محلي: المتوسط (موزوناً بـ `dt`) والذروة والمدة المسجّلة، و24 قيمة ساعية، وعدد الأحداث (`alerts` من `events`، `network`، `rules`)، و`queryMs` | `days` 1–60 (افتراضي 30)؛ `metric` ∈ `cpu mem gpu temp disk net` |
| `history.thresholds` | جدول العتبات (القسم أدناه) | — |
| `history.watchList` / `watchAdd {name}` / `watchSet {id, active}` / `watchDelete {id}` / `watchSeries {id, from?, to?, points?}` | قائمة البرامج المراقَبة والحجم المستخدم؛ إضافة (حتى 10، وإلا `full`)؛ إيقاف/استئناف؛ حذف مع بياناته؛ سلسلة مجمّعة إلى `points` دلواً | `name` اسم ملف 1–128 حرفاً بلا `\ / : * ? " < > |` ولا محارف تحكم ولا `.`/`..`؛ `id` صحيح ≥ 1؛ `active` منطقية؛ `points` 10–3000 |

- **عينة كل ثانية، 10 دقائق، في الذاكرة فقط** (`RecentRing` و`RecentSampler`): مصفوفات ثابتة تُحجز مرة واحدة: 600 خانة × (وقت + 10 مقاييس) = **52,800 بايت** حمولة (51.6 KB؛ الحجز الفعلي عند الإنشاء 52.2 KB مقاساً في `--selftest`)، والإضافة لا تحجز شيئاً (0 بايت مقاساً لـ 1000 إضافة). مؤقت `System.Threading.Timer` كل ثانية مع حارس `Interlocked` (دورة بطيئة لا تتراكم). المصادر: `GetSystemTimes`، `GlobalMemoryStatusEx`، **استعلام `PdhCounters` خاص بها** (القرص، محركات GPU، الشبكة؛ لأن معدلات PDH تُحسب بين جمعَين، فلا يُمس استعلام المسجِّل)، والحرارة من `SensorHub.Peek` الجديدة التي **لا توقظ** قارئ الحساسات: تأخذ آخر قراءة أخذها المسجِّل أو صفحة «الأداء»، فلا عمل حساسات إضافي كل ثانية (ولهذا الحرارة في هذا العرض تتغير بخطوات فاصل التسجيل إلا إن كانت صفحة «الأداء» مفتوحة). تتبع إعدادات `Track*` (المقياس المطفأ لا يُقرأ؛ استعلام PDH يُعاد بناؤه حين تتغير). لا مسح للعمليات (س10: النظام فقط). **متى تعمل (قرار س24، 2026-12-11):** فقط والنافذة الرئيسية ظاهرة (مفتوحة وغير مصغّرة)، إلا إن فعّل المستخدم «احتفظ دائماً بآخر 10 دقائق» (`HistoryConfig.Always`، مغلق افتراضياً). القاعدة `HistoryConfig.ShouldRun(recent, always, windowShown)`. `MainForm` يبلّغ `MainWindowPresence.Set` من `Shown` و`VisibleChanged` و`Resize` (التصغير) و`OnFormClosed`، والوحدة تعيد تطبيق القاعدة عند كل تغيّر. الإيقاف يفرّغ الحلقة، فعند فتح النافذة يبدأ العرض من تلك اللحظة (`RunningSince` ← `startedAt`). **تستمر أثناء إيقاف التسجيل مؤقتاً**: لا تكتب شيئاً على القرص. الزر في تبويبها يسمح بها أو يوقفها (`on`). كلفة الدورة في `--bench` و`--selftest`: الأرقام في `PROGRESS.md` (المرحلة 3).
- **التقويم** (`HistoryCalendar.Build`): استعلام واحد على `sys` يجمع في دلاء 15 دقيقة بتوقيت UTC (كل فروق التوقيت مضاعفات 15 دقيقة) ثم يوزّعها C# على اليوم والساعة المحليين عبر `TimeZoneInfo`، فأيام التوقيت الصيفي صحيحة. الذروة من أعمدة `*_max`؛ القرص والشبكة بايت/ثانية. حدود كل يوم (`from`/`to`) منتصف الليل المحلي، وتستعملها الصفحة لفتح اليوم في «نظرة عامة».
- **مراقبة برنامج طويلة المدى** (`HistoryWatch`): `history_watch(id, name UNIQUE COLLATE NOCASE, since, active)` و`history_watch_data(wid, ts, dt, cnt, cpu, mem, io_r, io_w, net_rx, net_tx, gpu; PK(wid, ts)) WITHOUT ROWID` و`history_meta(key, value)` (‏`merged_to`). في `OnSample` تُجمع عمليات كل اسم مراقَب (مجموع المعالج والذاكرة والقرص والشبكة، وأعلى GPU) صفاً واحداً لكل عينة، **فقط إن كان `s.Recording`** وكان البرنامج يعمل؛ لذلك أضيفت إلى `FeatureProc` الحقول الاختيارية `IoR` و`IoW` و`Gpu`. الجداول تُنشأ عند أول إضافة فقط (لا عمل في `features.db` لمن لا يراقب شيئاً). **الحد 50 MB لكل البرامج معاً** في `OnMaintain` الساعي، ولا تُطبَّق عليها `RetentionDays`: إن زاد الحجم دُمجت الصفوف الأقدم ذات الدقة الكاملة إلى صف لكل دقيقة، يوماً بعد يوم من الأقدم، مع إبقاء آخر ساعة كاملة الدقة، وقياس الحجم بعد كل يوم؛ وإن بقي زائداً حُذفت الصفوف الأقدم (لكل البرامج معاً) حتى 95% من الحد على ثلاث جولات بحد أقصى، مع إبقاء أحدث عينة دائماً. الدمج يحفظ المجاميع (القرص والشبكة) والمتوسط الموزون بالزمن (مختبر). الحجم من `dbstat` إن توفر، وإلا (وهي حالة حزمة SQLite المستعملة: `dbstat` غير مبني فيها) **عدد الصفوف × 64 بايت**؛ وفي `--selftest` تأخذ الصفوف من صفحات الملف نحو 40 بايت للصف، فالتقدير أعلى من الحقيقة والحد الفعلي على القرص أقل من 50 MB. مسح السجل (`Store.Cleared`) يمسح بياناتها ويُبقي القائمة.
- **البطارية** (`Battery.Read`): `GetSystemPowerStatus` و`CallNtPowerInformation(SystemBatteryState)` — واجهتان موثقتان تقرآن حالة مدير الطاقة المخبّأة، بلا IOCTL للبطارية (هل تلمس الـ EC: «غير مُتحقَّق»). `null` على جهاز بلا بطارية (`BatteryFlag` 128 أو 255) فلا يُخزَّن شيء. القيم: النسبة، الحالة (0 على البطارية، 1 موصول، 2 يشحن)، والقدرة بالـ mW (موجبة للشحن؛ `null` إن كانت مجهولة أو السعة نسبية). تُقرأ مع كل عينة وتُعرض في اللقطة الحية (`LiveSnapshot.Battery`) وتُخزَّن في `sys` (القسم 6.1).
- **العتبات الملونة** (`src/Thresholds.cs`): التعريف الوحيد. الأحمر = عتبة التنبيه من الإعدادات (المعالج 95، الذاكرة 90، الحرارة 90°م افتراضياً)، والأصفر دونها بهامش ثابت: المعالج 15 (← 80)، الذاكرة 10 (← 80)، الحرارة 15 (← 75°م)؛ كرت الشاشة يتبع المعالج. الشاشة العائمة (`OverlayWindow.TempColor`) والصفحة (عبر `history.thresholds` ← `ui/thresholds.js`) تستعملانه؛ الموضعان القديمان (الحرارة 70/85 في `app.js` و`OverlayWindow`، وذروة المعالج 40/80 في جدول «العمليات») صارا يستدعيانه.

## 15. الخلفية والواجهة (المرحلة 4) — كما بُني

| البند | ما بُني | الملفات |
|---|---|---|
| أيقونة حية | `TrayIconArt.Render(size, number, fill, paused)` ترسم مربعاً دائرياً برقم من 0 إلى 99 بمقاس `GetSystemMetricsForDpi(SM_CXSMICON)` (16/20/24/32). `TrayIconManager.Show` يصنع صورة جديدة فقط إن تغيّر الرقم أو اللون أو الإيقاف أو المقاس، ويُتلف المقبض القديم بـ `DestroyIcon` بعد أن يحمل الدرج الجديد: مقبض واحد في أي لحظة. أثناء الإيقاف: لون رمادي وشارة إيقاف. الأيقونة الأصلية تُستعاد إن أُغلق الخيار | `src/TrayIcon.cs`، `src/TrayBackground.cs` |
| بطاقة المرور | `TrayCard` نافذة بلا إطار (`NOACTIVATE`، `TOOLWINDOW`) تُفتح عند `NotifyIcon.MouseMove` قرب حافة شريط المهام، وتُحدَّث من `Updated` وهي ظاهرة، ويخفيها مؤقت 450 ms إذا ابتعد المؤشر. بينما البطاقة مفعّلة يكون `NotifyIcon.Text` فارغاً (لئلا يظهر تلميحان) | `src/TrayCard.cs` |
| مراقب سطح المكتب | `WidgetWindow`: نافذة طبقية (`UpdateLayeredWindow`)، `WM_NCHITTEST`←`HTCAPTION` للسحب، `WM_MOUSEACTIVATE`←`MA_NOACTIVATE`، تمرير النقرات اختيارياً (`WS_EX_TRANSPARENT`)، شفافية وحجم ومستوى (فوق النوافذ أو عادي). الموضع لكل شاشة (`Screen.DeviceName`) نسبةً إلى زاويتها ويُقيَّد عند تغيّر الشاشات. المصدر `SamplerLease`: عيّنة `OverlaySampler` واحدة بعدّاد استعمال، يُعاد تسليم القراءة إن كانت أحدث من 0.9 ث، فلا يضاعف المراقب وشاشة الألعاب القراءات | `src/WidgetWindow.cs`، سطران في `src/OverlayWindow.cs` |
| اختصار إظهار النافذة | `HotkeySpec` يحلّل النص حرفياً (Ctrl/Alt/Shift/Win + مفتاح A–Z و0–9 و F1–F24 ومفاتيح مسمّاة، ويشترط Ctrl أو Alt أو Win) إلى شكل قانوني. `HotkeyWindow.SetShow/Check/ShowState`: الفشل يُبلَّغ (`conflict` عند رفض `RegisterHotKey`، و`overlay` إن طابق اختصار الشاشة العائمة، و`invalid`). لا اختصار افتراضياً | `src/HotkeySpec.cs`، `src/HotkeyWindow.cs` |
| الإعدادات | `AppSettings` صار `partial`؛ الحقول الجديدة وتطبيعها في `AppSettingsBg.cs`. `WidgetMonitor` و`WidgetPositions` يملكهما التطبيق: `KeepAppOwned` يمنع صفحة الإعدادات من محوهما بنسخة قديمة. لا تغيير في المخطط | `src/AppSettingsBg.cs` |
| ربط التطبيق | `TrayApp` صار `partial`؛ `UpdateBackground()` أول سطر في `UpdateOverlay()` يجعل الأيقونة والبطاقة والمراقب والاختصار مطابقة للإعدادات؛ فشل إنشاء المراقب يُسجَّل ولا يمنع حفظ الإعدادات | `src/TrayBackground.cs` |
| دوال الجسر | `hotkeyStatus` → `{spec,state}`؛ `hotkeyCheck {spec}` → `{state}` (يسجّل التركيبة لحظة ثم يفرجها)؛ `saveSettings` يعيد الآن `hotkey` أيضاً؛ `exportPageCsv {name,header[],rows[][]}` على خيط الواجهة | `src/Api.cs`، `src/MainForm.cs` |
| CSV للصفحة الحالية | الصفحة ترسل جدولها (سجل `CSV_EXPORTERS` في `ui/export.js`)؛ `CsvExport.Parse` يتحقق (اسم `[A-Za-z0-9._-]` حتى 60، حتى 64 عموداً و200,000 صف و3,000,000 خلية، لا كائنات في الخلايا)، ثم `SaveFileDialog`، ثم كتابة UTF-8 مع BOM وCRLF. نص يبدأ بـ `=` `+` `-` `@` أو TAB أو CR يُسبق بـ `'`؛ الأرقام تُكتب كما هي بالنقطة | `src/CsvExport.cs`، `ui/export.js` |
| مراقب شريط المهام | **غير مبني** (قرار مسجَّل في `PROGRESS.md`) | — |
| دالة الألوان | `BgLevel.ForCpu/ForTemp` في `TrayIcon.cs` **مؤقتة**؛ تُستبدل بتعريف العتبات الملونة للمرحلة 3 عند الدمج | `src/TrayIcon.cs` |
## 16. الخدمات وبدء التشغيل والشبكة (المرحلة 5) وصحة الأقراص (المرحلة 6) — تصميم

**المرحلة 5.** وحدة جديدة `src/ModSys.cs` (المعرّف `sys`). صفحتا «بدء التشغيل» و«الخدمات» تُنقلان من `ui/app.js` (الأسطر 1766–1831) إلى `ui/startup.js` و`ui/services.js` كصفحتين مسجَّلتين بـ `registerPage` (نقل بلا تغيير سلوك أولاً، ثم الإضافات).

| الدالة | العمل | الصلاحية |
|---|---|---|
| `sys.startupDelete {id}` | مصدر `hkcu` أو `folder` فقط، لا عنصر ResourceLens نفسه: يُحفظ العنصر أولاً في `startup-deleted.json` ثم يُحذف مع قيمة `StartupApproved` له (س16). **منذ 9-أمني (M3):** يُرفض والتطبيق مرفوع (`elevated`)؛ ملف المجلد من الأنواع `.lnk` `.url` `.exe` `.bat` `.cmd` `.vbs` فقط (`file-type`)؛ المجلد من `StartupFolder.Resolve` (`FOLDERID_Startup`، محلي، داخل `FOLDERID_Profile`، بلا نقطة إعادة توجيه ومساره النهائي هو نفسه) والعنصر ليس رابطاً (`redirected`) | بلا مدير (ومرفوض مرفوعاً) |
| `sys.startupDeleted` / `sys.startupRestore {key}` / `sys.startupForget {key}` | قائمة المحذوفات، والاسترجاع إلى المكان نفسه (بشروط الحذف نفسها، والملف الجديد يُفحص على مقبضه أنه في المجلد مباشرة)، والإزالة من القائمة | بلا مدير (الاسترجاع مرفوض مرفوعاً) |
| `sys.tasks` | قراءة المهام المجدولة خارج `\Microsoft\` (عرض فقط): COM ‏`Schedule.Service` بربط متأخر (`InvokeMember`) | بلا مدير |
| `sys.serviceStartType {name, type}` / `sys.serviceDependents {name}` | ← `service.starttype`؛ وأسماء الخدمات المعتمدة لتأكيد التعطيل (`EnumDependentServicesW`) | المساعد / بلا مدير |
| `startupSet {id, enabled}` لمصادر HKLM (الاسم القديم باقٍ) | ← `startup.set` | المساعد |
| `sys.tcpClose {localIp, localPort, remoteIp, remotePort, pid}` | ← `tcp.close` (‏`SetTcpEntry`، ‏IPv4 فقط)؛ الصف في `network.connections` يحمل `canClose` | المساعد |
| `network.block` / `network.unblock` | ← `firewall.block` / `firewall.unblock` | المساعد |
| تصفية الخدمات | في الواجهة: حسب الحالة ونوع البدء والحساب | — |
| `AppSettings.ReverseDns` (س3) | مفتاح في «إعدادات الشبكة»، مفعّل افتراضياً؛ مغلقاً لا يُطلب أي `GetNameInfoW` | — |

**مخزن المحذوفات (س16)، كما بُني** (`src/ModSysStartup.cs`): JSON في مجلد البيانات، 30 عنصراً على الأكثر و4 MB من المحتوى (يُحذف الأقدم أولاً)؛ ملف المجلد أكبر من 1 MB لا يُحذف أصلاً. لكل عنصر: مفتاح عشوائي (32 حرفاً سداسياً)، المصدر (`hkcu`/`folder`)، الاسم، ونوع القيمة ونصها غير الموسَّع (`String`/`ExpandString`) أو بايتات الملف، وبايتات `StartupApproved` إن وُجدت. كل مدخل يُتحقَّق منه عند كل قراءة، فالملف المعدَّل لا يكتب إلا قيمة تحت `HKCU\...\Run` أو ملفاً جديداً **مباشرة** في مجلد بدء التشغيل الخاص بالمستخدم (`FileMode.CreateNew`)؛ لا استبدال لعنصر موجود (`exists`)، ولا `desktop.ini`، ولا اسم ResourceLens.

وتنتقل إلى المساعد العمليات الموجودة اليوم التي تتطلب رفع التطبيق كله: `serviceControl` (في المرحلة 1 حسب المقترح — س6) و`network.block`/`network.unblock`. لا توجد ولن توجد دالة لحذف خدمة.

**المرحلة 6.** وحدة `src/ModDisk.cs` (المعرّف `disk`) + `src/ModDiskNative.cs` + `ui/disk.js`/`ui/disk.css`. مسار الاستعلام:

1. **بلا رفع**: تعداد `\\.\PhysicalDrive0..15` ونوع الناقل بـ `IOCTL_STORAGE_QUERY_PROPERTY` (موجود اليوم في `HardwareInfo.Disks`، الأسطر 169–224، بمقبض وصوله 0).
2. **بلا رفع**: تحديد مشغّل المتحكم الذي يتبعه القرص من شجرة الأجهزة (خاصية الخدمة للجهاز الأب). **الشرط**: الاسم يساوي تماماً `stornvme` أو `storahci` أو `atapi`، ومزوّد المشغّل Microsoft. أي قيمة أخرى، أو تعذّر التحديد = «غير مدعوم»، **ولا يُرسل للقرص أي استعلام**، ولا يُشغَّل المساعد أصلاً.
3. **المساعد** (`smart.read`): يعيد فحص المشغّل بنفسه ثم يرسل أوامر قراءة فقط:
   - NVMe على `stornvme`: `IOCTL_STORAGE_QUERY_PROPERTY` بخاصية البروتوكول (صفحة السجل 02h: SMART / Health Information).
   - SATA على `storahci`/`atapi`: `IOCTL_ATA_PASS_THROUGH` بأمرَي SMART READ DATA و SMART READ THRESHOLDS فقط.
   - قائمة مغلقة للأوامر؛ لا كتابة، لا اختبار ذاتي، لا أوامر مصنّع.
4. عند الطلب فقط (نقرة المستخدم)، مع تخزين مؤقت. **ليس في حلقة التسجيل** ولا دورياً.
5. كل فشل (رفض، مهلة، حجم غير متوقع) يُعرض كما هو ولا يُعاد تلقائياً.

«غير مُتحقَّق» (قبل البناء): هل تحتاج قراءة NVMe عبر `IOCTL_STORAGE_QUERY_PROPERTY` رفعاً أصلاً (إن لم تحتج فالأفضل قراءتها بلا مساعد، ويُعرض ذلك على المستخدم)؛ وسلوك المساعد إن علق نداء المشغّل. جهاز الاختبار فيه NVMe؛ مسار SATA يحتاج عتاداً (س17).

**كما بُني (المرحلة 6)** — يختلف عن التصميم أعلاه في نقطة واحدة: **لا مساعد**. ت6.3 أثبت أن سجل NVMe يُقرأ بلا رفع، بمقبض **بلا أي حق وصول** (0)، فلم تُبنَ `smart.read` ولا الـ pipe.

- `src/ModDiskParse.cs` (نقي، بلا وصول للنظام): `DiskDriverFilter.Protocol(service, provider)` — المزوّد يساوي `Microsoft` والخدمة تساوي `stornvme` (NVMe) أو `storahci`/`atapi` (ATA)؛ مقارنة النص كله، وطيّ حالة ASCII فقط (A–Z)، فـ `stornvme2` و` stornvme` و`ſtornvme` و`storahcı` و`Microsoft Corporation` كلها مرفوضة. `BusFits`: NVMe ← ناقل 17، ATA ← 11 أو 3. ومحلّلا صفحة NVMe 02h (512 بايت) وصفحات ATA (IDENTIFY، SMART READ DATA، READ THRESHOLDS)، كلها على مخازن ثابتة الحجم.
- `src/ModDiskNative.cs` — `DiskIo`، **الصنف الوحيد الذي يرسل استعلام صحة**. عامّتاه فقط `List()` و`ReadHealth(int number)`؛ البوابة `Open` والصنف `Target` والمُرسِلان `SendNvmeHealthLogPage`/`SendAta` خاصة (يتحقق `--selftest` من ذلك بالانعكاس). `ReadHealth` يعيد حلّ القرص من شجرة الأجهزة في كل مرة: واجهات `GUID_DEVINTERFACE_DISK` الحاضرة (SetupAPI) ← فتح كل واجهة بلا حقوق و`IOCTL_STORAGE_GET_DEVICE_NUMBER` لإيجاد الرقم (رقمان لجهازين = `ambiguous`، لا شيء يُرسل) ← الأب في شجرة الأجهزة (`CM_Get_Parent`) ← `DEVPKEY_Device_Service` و`DEVPKEY_Device_DriverProvider` ← `DiskDriverFilter`؛ المرفوض لا يُفتح بأي حق. المقبول يُفتح على **مسار الواجهة نفسه** بالحق المطلوب، ويُتحقَّق على المقبض نفسه من رقمه ومن ناقله (`StorageDeviceProperty`)، ثم يُرسل الاستعلام؛ وكل مُرسِل يعيد فحص القاعدة على `Target` قبل `DeviceIoControl` مباشرة.
- NVMe: مخزن 560 بايت (`STORAGE_PROPERTY_QUERY` 8 + `STORAGE_PROTOCOL_SPECIFIC_DATA` 40 + السجل 512)، `StorageDeviceProtocolSpecificProperty` (50)، `ProtocolTypeNvme`، `NVMeDataTypeLogPage`، الصفحة 02h. سُلّم الحقوق: 0 ← `FILE_READ_ATTRIBUTES` ← `GENERIC_READ`، والانتقال فقط عند `ERROR_ACCESS_DENIED`؛ يُسجَّل ما نجح. الرد يُفحص كله (`Version`/`Size` = 48، الإزاحة والطول داخل المخزن والمُعاد) قبل التحليل.
- ATA: `IOCTL_ATA_PASS_THROUGH` بثلاثة أوامر فقط (IDENTIFY ‏ECh، ثم SMART ‏B0h/D0h وB0h/D1h إن قال IDENTIFY إن SMART مدعوم ومفعّل)، مخزن 48 + 512، مهلة الأمر 10 ثوانٍ. تعريف هذا الـ IOCTL يتطلب مقبضاً بحقَّي القراءة والكتابة، فيُفتح بـ `GENERIC_READ | GENERIC_WRITE` (مسؤول فقط) ولا يُكتب شيء. لا مساعد له: يعمل حين يكون التطبيق مرفوعاً، وإلا تقول الصفحة «تحتاج صلاحيات المسؤول» ولا تعرض الزر.
- `src/ModDisk.cs` (الوحدة `disk`): `disk.list` (ما يعرفه `HardwareInfo.Disks` + المشغّل والمزوّد و`queryable`/`needsAdmin`/`reason` + آخر قراءة) و`disk.health {disk}` (عدد صحيح 0–15 وإلا `invalid`). القراءة في خيط خاص؛ تنتظر الواجهة 15 ثانية ثم `timeout`؛ قراءة واحدة في كل مرة على مستوى التطبيق (`busy`)، والقراءة التي تجاوزت المهلة تمنع التالية حتى تنتهي. آخر نتيجة لكل قرص في الذاكرة فقط. سطر في سجل التطبيق لكل قراءة (المشغّل، البروتوكول، الحق، النتيجة) بلا قيم.

## 17. خادم MCP (المرحلة 7) والتوزيع (المرحلة 8) — تصميم

**MCP.** وضع تشغيل `ResourceLens.exe --mcp`، يُعالَج في `Program.Main` قبل الـ mutex (السطر 38) فلا يتعارض مع المثيل العامل. ملفان: `src/McpServer.cs` (‏JSON-RPC 2.0 عبر stdin/stdout بـ `System.Text.Json`، سطر JSON لكل رسالة: `initialize`، `tools/list`، `tools/call`، `ping`) و`src/McpTools.cs` (تعريف الأدوات وتنقية المخرجات). لا مكتبات جديدة.

- **مغلق افتراضياً**: `AppSettings.McpEnabled = false`. إن كان مغلقاً يرد `--mcp` بخطأ واحد ويخرج. يُفعَّل من الإعدادات، حيث يُعرض ما يكشفه وما لا يكشفه.
- **قراءة فقط فعلاً**: يفتح `history.db` و`features.db` بوضع `ReadOnly`. **لا ينشئ `Store`** (مُنشئه يرحّل ويفحص ويكتب)؛ يلزم أن يقبل `Queries` مصدر اتصال للقراءة بدل `Store` (اليوم `new Queries(_store)`، `TrayApp.cs` السطر 49). لا يستدعي `ProcessControl` ولا أي طريقة تغيير حالة، ولا يشغّل المساعد.
- الأدوات الست: `overview` (آخر صف في `sys` وملخص فترة)، `processes` (أعلى التطبيقات في فترة)، `history` (سلاسل النظام)، `events`، `services`، `startup`.
- **ما يُستثنى بالتنقية عند المصدر** (قائمة حقول مسموحة، لا قائمة ممنوعة):

| الفئة | الحقول المستثناة |
|---|---|
| عناوين النوافذ | `sys.fg_title` وجدول `strings`، `inst.title`، وأي `title` في اللقطة الحية |
| سطور الأوامر | `inst.cmd`، و`inst.detail` (مشتق من سطر الأمر)، وحقل `detail` داخل JSON الأحداث (`events.detail`)، وحقل `command` في قائمة بدء التشغيل |
| العناوين الشبكية | لا أداة للاتصالات إطلاقاً؛ لا IP ولا اسم مضيف؛ المسموح مجاميع البايتات فقط |
| أخرى | `dataDir` و`exePath` (يحويان اسم المستخدم)؛ لذلك `overview` لا تُبنى من `init` |

- حدود: مدى زمني أقصى وعدد صفوف أقصى لكل نداء.
- اختبار: فحص آلي يستدعي كل أداة على نسخة البيانات ويتأكد أن أي نص من `strings` أو `inst.cmd` أو `inst.title` لا يظهر في المخرجات.
- «غير مُتحقَّق»: عمل الخادم مع **عميل MCP حقيقي** (Claude Desktop أو Claude Code أو غيرهما)؛ ما اختُبر هو عميل مكتوب لهذا الغرض (`--selftest`). عمل stdio مع `WinExe` **تحقق** (المرحلة 7، `PROGRESS.md`).

**كما بُني (المرحلة 7)** — تفاصيل لم تكن في التصميم:

- **الإرسال**: `args[0] == "--mcp"` في `Program.Main` بعد فحص «العملية المرفوعة» وقبل فحص الحاوية (`Sandbox.IsRedirected` يكتب ملفاً في مجلد البيانات) وقبل الـ mutex. `Log.ToStderr = true`: كل ما كان يذهب إلى `errors.log` يذهب إلى stderr، فلا يُنشأ شيء في مجلد البيانات.
- **الإعدادات**: `AppSettings.LoadReadOnly()` (لا ينشئ `settings.json` حين يغيب، بخلاف `Load()`). ملف تالف أو غائب = مغلق.
- **مغلق**: سطر واحد على stderr، ثم إن وصل أول طلب خلال ثانية ونصف يُجاب بخطأ JSON-RPC واحد (`-32000`)، ثم الخروج بالرمز 3. لا يُكتب شيء آخر في stdout.
- **المصدر**: `Queries` يأخذ `IHistoryReader` (واجهة من عضوين: `OpenReader()` و`HasBatteryColumns`)؛ `Store` ينفّذها، و`McpHistory` (في `src/McpTools.cs`) ينفّذها للقراءة فقط: اتصال قصير لكل نداء، `Mode=ReadOnly`، `query_only=1`، بلا تجميع اتصالات. ملف WAL مفتوح للقراءة فقط **ينشئ** `-wal` و`-shm` إن غابا (اختُبر: 0 بايت و32 KB بقيا في المجلد)، فإن لم يوجدا معاً (التطبيق مغلق، والإغلاق يفرّغ الـ WAL) يُفتح الملف `immutable=1`: بلا أقفال وبلا ملفات جانبية. القرار لكل نداء.
- **`features.db` لا يُفتح إطلاقاً**: ما فيه إما شبكي (`network_events`، `network_seen`: أسماء مضيفين)، أو سجل نشاط القواعد (`rules_events.detail`: نص حر)، أو عدّادات؛ ولا أداة من الست تحتاجه. أقل صلاحية ممكنة.
- **قائمة الحقول المسموحة**: كل أداة تعيد قراءة مصدرها كـ JSON (`Js(...)`) وتبني مخرجها بتسمية صريحة لكل حقل؛ ما لم يُسمَّ لا يخرج، أياً كان ما في المصدر. أسماء النصوص الحرة (اسم تطبيق، وصف، اسم خدمة) تمر بـ `Clean` (تُحذف محارف التحكم ويُقصّ الطول). `overview.latest` يختار أعمدة `sys` بأسمائها: لا `fg_iid` ولا `fg_title`.
- **المسارات**: لا مسار كامل في أي مخرج، لا `names.path` ولا مسار عنصر بدء التشغيل؛ اسم الملف فقط (`executable`). السبب: المسارات تحمل اسم المستخدم وأسماء المجلدات والمشاريع.
- **الحدود**: أقصى مدى 744 ساعة (31 يوماً) لكل أداة؛ `limit` للتطبيقات ≤ 50، وللأحداث ≤ 100، وللخدمات ≤ 500؛ نقاط السلسلة 10–200؛ مخرج أكبر من 250 ألف حرف يُرفض. الحجج مدقَّقة: اسم غير معروف أو نوع خاطئ أو قيمة خارج الحد = `isError: true` برسالة تشرح الحد (ليصحح النموذج ندائه)؛ أداة غير معروفة = خطأ بروتوكول `-32602`.
- **البروتوكول**: الإصدار `2025-06-18`؛ يُقبل أيضاً `2025-03-26` و`2024-11-05` (يُردّ ما طلبه العميل إن كان من الثلاثة، وإلا الأحدث). لا دفعات (batch)، لا `resources` ولا `prompts`، كل أداة بـ `annotations` (`readOnlyHint: true`). أقصى طول لسطر الطلب مليون محرف. علامة ترتيب البايت (BOM) أول سطر تُتجاهل (بعض كتّاب stdin يضيفونها).
- **القناة**: stdin ثم stdout بأسطر JSON بلا BOM؛ معالجة تتابعية على خيط واحد؛ يخرج الخادم برمز 0 عند إغلاق stdin.

**التوزيع (المرحلة 8 — كما بُني).**

- **GitHub Actions** (`.github/workflows/build.yml`، **غير مُتحقَّق** حتى أول تشغيل: لا يعمل إلا بعد دفع). المحفّزات: دفع إلى أي فرع، وطلب سحب، ووسم `v*`، ويدوي. `permissions: contents: read` افتراضياً. وظيفتان على `windows-latest`: **build** (`setup-dotnet` ‏10.0.x ← `build-setup.ps1` ← SHA-256 ← `--selftest` عبر `.github/scripts/run-selftest.ps1` على مجلد بيانات فارغ ← رفع تقرير الاختبار والمثبّت غير الموقَّع كـ artifacts)، و**release** (فقط عند وسم `v*`، و`contents: write` هنا وحده): يتحقق أن الوسم = `<Version>` في `ResourceLens.csproj`، ثم يوقّع عبر SignPath إن وُجدت الأسرار (وإلا يتخطى الخطوة بصمت)، ثم `prepare-release.ps1` (يتحقق من صحة التوقيع إن جرى، ويكتب `ResourceLens-Setup.exe.sha256` وملاحظات الإصدار) ثم `gh release create --draft`: **لا نشر تلقائي أبداً**. الإجراءات مثبَّتة بـ SHA كاملة؛ الرسمية `actions/*` فقط، عدا `signpath/github-action-submit-signing-request` (إجراء SignPath نفسها، لا يعمل إلا بوجود الأسرار). اسم الوسم يمر عبر متغيرات البيئة لا عبر نص السكربت. `--check` لا يعمل على المشغّل (يحتاج سطح مكتب ونافذة WebView2 حقيقية): **غير مُتحقَّق**. `--selftest` يعمل، ومجموعاته المعتمدة على عتاد لا يملكه المشغّل تُتسامح فقط إن طابقت نمطاً في `.github/selftest-runner-allow.txt` (فارغ عمداً حتى أول تشغيل) وتُسجَّل في ملخص الوظيفة؛ ما يُتخطى (مثل فحص تسرب MCP لغياب `history.db`) يُدرج في الملخص.
- **التوقيع** (`CODE_SIGNING_POLICY.md`) — **على مرحلتين، ويوقَّع الملفان معاً** (قرار المستخدم 2026-12-17): يعمل فقط بشرط `SIGNING_CONFIGURED` (سر `SIGNPATH_API_TOKEN` ومتغيرات `SIGNPATH_ORGANIZATION_ID` و`SIGNPATH_PROJECT_SLUG` و`SIGNPATH_SIGNING_POLICY_SLUG` و`SIGNPATH_APP_ARTIFACT_CONFIGURATION_SLUG` و`SIGNPATH_ARTIFACT_CONFIGURATION_SLUG`)؛ وإلا تبقى المسودة بمثبّت غير موقَّع كما كانت. التسلسل في وظيفة **release** وحدها (إيداع واحد وتشغيل واحد، فالملفان من المصدر نفسه): `build-setup.ps1 -PublishOnly` ← رفع `publish/ResourceLens.exe` كـ artifact ← **طلب توقيع 1** (إعداد artifact خاص بالبرنامج) ← `check-signature.ps1` (الحالة Valid، وموضوع شهادة الموقِّع يحوي `SIGNPATH_EXPECTED_SIGNER`، والافتراضي `SignPath Foundation`) ← `build-setup.ps1 -AppExe <الملف الموقَّع>` (يتخطى `dotnet publish`، ويتحقق أن الملف PE بآلة x64، ويبني الحمولة منه) ← رفع المثبّت ← **طلب توقيع 2** (إعداد artifact للمثبّت) ← `check-signature.ps1` ← `prepare-release.ps1` ← مسودة. لكل طلب موافقة يدوية وانتظار حتى ساعتين، فمهلة الوظيفة 330 دقيقة. `prepare-release.ps1` يفحص الملفين، ويستخرج الحمولة (gzip مضمَّن في موارد المثبّت المُدارة: طول 4 بايت ثم البايتات) ويشترط أن تساوي الملف الموقَّع بايتاً ببايت وتحمل التوقيع الصالح نفسه، ويسجّل SHA-256 للبرنامج في ملاحظات الإصدار. أُضيف `actions: read` لوظيفة release (توثّقه SignPath لقراءة artifacts)، والإجراءات كلها بالـ SHA نفسه. **أثره على س23:** `ResourceLens.exe` المكتوب على القرص صار موقَّعاً، فاستبداله يُفقده التوقيع ويظهر «ناشر غير معروف» في UAC؛ لكن `e_sqlite3.dll` و`WebView2Loader.dll` المفكوكتين إلى `%TEMP%\.net` عند كل تشغيل **لا يزالان خارج التوقيع** (طرف ثالث)، فتبقى س23 مفتوحة لهما. المسار كله **غير مُتحقَّق** (لا حساب SignPath ولا قبول ولا تشغيل على GitHub؛ المتحقَّق محلياً فقط السكربتات: `-AppExe` و`-PublishOnly` والحمولة وفحص التوقيع على ملف موقَّع من مايكروسوفت، وفحص الحمولة بمدقق توقيع بديل).
- **ARM64** (`build-setup-arm64.ps1`): `dotnet publish -r win-arm64 -o publish-arm64` ثم المشروع نفسه `setup/Setup.csproj` (AnyCPU، .NET Framework 4.8) بحمولة ARM64 فيُخرج `dist\ResourceLens-Setup-arm64.exe`، ويفحص السكربت أن الملف المنشور صورة ARM64 (آلة PE ‏`0xAA64`). المثبّت لم يتغير: يبقى يشترط Windows 11 على أجهزة ARM. AMD ADL (`atiadlxx.dll`، مكتبة مشغّل x64) معطّلة بفحص المعمارية (`Sensors.Adl.Supported`، عند الإنشاء في `Sensors.cs`). المكتبات الأصلية: `e_sqlite3.dll` و`WebView2Loader.dll` موجودتان لـ win-arm64 وتحمل آلة `0xAA64` (فُحصتا من ناتج البناء)؛ الحزم الباقية مُدارة. **البناء والنشر نجحا على جهاز x64؛ لم يُشغَّل شيء على ARM64: «غير مُختبر»**. إزاحات الهياكل الثابتة في `ProcessScanner` و`ModProcNative` و`ModDiskNative` هي نفسها على ARM64 (نموذج LLP64 نفسه) لكن ذلك استنتاج لا اختبار.
- **فحص التحديثات (س2: إشعار فقط)** — `src/UpdateChecker.cs` (المنطق كله، وهو الملف الوحيد المسموح بـ `HttpClient`)، `src/TrayUpdate.cs` (مؤقت وبالون)، `src/AppSettingsUpdate.cs` (`UpdateCheck` مغلق افتراضياً، و`UpdateLastCheck` و`UpdateNotifiedTag` يملكهما التطبيق ولا تغيّرهما صفحة الإعدادات)، و`ui/update.js` (صف في بطاقة الخصوصية)، وثلاث دوال جسر: `updateState` و`updateCheckNow` و`updateOpen` (بلا معامل عنوان: تفتح فقط ما وجده آخر فحص).
  - **متى**: مؤقت `TrayApp` الأول بعد 45 ثانية من البدء ثم كل 10 دقائق، يقرأ الإعداد فقط؛ `UpdateChecker.Due`: مفعّل ولم يُفحص قط، أو مضى 7 أيام، أو وقت آخر فحص في المستقبل (ساعة رُجعت). يُسجَّل وقت المحاولة **قبل** الطلب فلا تتحول المحاولة الفاشلة إلى إعادة محاولة (التالية بعد 7 أيام). «افحص الآن» يتجاوز الجدولة لكن لا أقل من 30 ثانية بين محاولتين، ويعمل فقط والمفتاح **محفوظ** مفعّلاً.
  - **الطلب**: `GET https://api.github.com/repos/AL-Bassam/ResourceLens/releases/latest` بـ `SocketsHttpHandler` (بلا تتبّع تحويلات تلقائي، بلا كوكيز، بلا ضغط تلقائي، رأس الجواب ≤ 16 KB، اتصال ≤ 5 ث، كل الطلب ≤ 10 ث) ووكيل النظام. تحويلة (301/302/307/308) تُتبع يدوياً حتى مرتين وفقط إن بقيت على `https://api.github.com` المنفذ الافتراضي بلا مستخدم. الجواب 200 فقط وبحد 256 KB (يُقرأ حتى الحد + 1 بايت ويُرفض) وإلا لا جواب.
  - **القراءة** (`UpdateChecker.Parse`): JSON بعمق ≤ 16؛ `tag_name` نص ويطابق `v?\d{1,5}.\d{1,5}.\d{1,5}` تماماً (وسوم `-rc` وغيرها = تُتجاهل)؛ `draft` أو `prerelease` صحيح = تُتجاهل؛ المقارنة عددية بمكونات `System.Version` (فـ `v1.10.0` > `1.9.0`). الأحدث فقط يُعرض.
  - **العنوان**: `html_url` يُستعمل فقط إن بدأ حرفياً بـ `https://github.com/AL-Bassam/ResourceLens/releases/` وبقي كذلك بعد التطبيع (بلا `..` ولا مستخدم ولا منفذ ولا استعلام ولا محارف غير مطبوعة)؛ وإلا يُبنى `.../releases/tag/<الوسم المتحقَّق>`. `OpenReleasePage` يعيد التحقق ثم `Process.Start(url, UseShellExecute)`: **موضع `Process.Start` جديد** يراجعه 9-أمني.
  - **الإشعار**: بالون الدرج مرة واحدة لكل وسم (`UpdateNotifiedTag`)؛ النقر عليه يفتح الصفحة (`_balloonAction` تُمسح عند أي بالون آخر). والصف في الإعدادات يعرض الحالة وزر «افتح صفحة الإصدار» دائماً ما دام الأحدث معروفاً. لا لافتة داخل النافذة غير هذا الصف.
  - **كل فشل صامت**: `Log.Write` فقط. `UpdateChecker.DefaultSender` في مجلد بيانات اختبار لا يصل للشبكة إلا بـ `RESOURCELENS_UPDATE_LIVE=1`، فلا يطلب `--check` ولا `--selftest` شيئاً من GitHub بالخطأ.
  - **الاختبار**: `SelfTestUpdate.cs` (‏`CheckUpdate`) على عيّنات JSON ثابتة وبمرسِل مصطنع (`HttpSender`) ومعالج يفحص شكل الطلب؛ `AppCheckUpdate.cs` للجسر والصف. لا يتصل أي منهما بالشبكة.

## 18. أين يعيش كل جديد (ملخص)

| المرحلة | ملفات جديدة | ملفات موجودة تُعدَّل |
|---|---|---|
| 1 (مبني) | `src/ElevatedHelper.cs`، `src/ElevatedClient.cs`، `src/ServiceControl.cs`، `src/StoreBackup.cs`، `src/RecordingPause.cs`، `src/StartupTrace.cs`، `src/SelfTestSafety.cs`، `ui/safety.js`، `ui/safety.css` | `Program.cs`، `MainForm.cs`، `Api.cs`، `Store.cs`، `Sensors.cs`، `SensorHub.cs`، `Collector.cs`، `Features.cs`، `ModNet.cs`، `ModRules.cs`، `ModCounters.cs`، `AppSettings.cs`، `Native.cs`، `IconUtil.cs`، `TrayApp.cs`، `TaskManager.cs`، `Autostart.cs`، `SelfTest.cs`، `AppCheck.cs`، `ui/app.js`، `ui/i18n.js`، `ui/i18n-v3.js`، `ui/index.html` |
| 2 (مبني) | `src/ModProc.cs`، `src/ModProcNative.cs`، `src/ModProcPolicy.cs`، `src/ModProcSuspend.cs`، `src/ModProcWindows.cs`، `src/SelfTestProc.cs`، `src/AppCheckProc.cs`، `src/AppCheckProcUi.cs`، `ui/proc.js`، `ui/proc.css` | `MainForm.cs` (`pickWindow`، `pickFile`)، `Collector.cs` (`LiveInstance.Started`)، `TaskManager.cs` (`IsCriticalName`)، `ui/index.html`، `SelfTest.cs`، `AppCheck.cs` — **`ui/app.js` لم يُعدَّل** |
| 3 (مبني) | `src/ModHistory.cs`، `src/HistoryRecent.cs`، `src/HistoryCalendar.cs`، `src/HistoryWatch.cs`، `src/Thresholds.cs`، `src/Battery.cs`، `src/SelfTestHistory.cs`، `src/AppCheckHistory.cs`، `ui/history.js`، `ui/history.css`، `ui/thresholds.js` | `Store.cs` (أعمدة، Insert، Rollup)، `StoreBackup.cs` (المخطط 5)، `Collector.cs` (البطارية، `FeatureProc`)، `Features.cs` (`FeatureProc`)، `SensorHub.cs` (`Peek`)، `Queries.cs`، `Exporter.cs`، `OverlayWindow.cs` (`TempColor`)، `ui/app.js` (سطران)، `ui/index.html`، `AppCheck.cs`، `SelfTest.cs`، `SelfTestSafety.cs` — **`Native.cs` و`Api.cs` و`AppSettings.cs` و`TrayApp.cs` و`ui/i18n*.js` لم تُعدَّل** |
| 4 | `src/TrayIcon.cs`، `src/TrayCard.cs`، `src/WidgetWindow.cs`، `src/TaskbarWindow.cs` (اختياري)، `ui/export.js` | `TrayApp.cs`، `HotkeyWindow.cs`، `MainForm.cs`، `AppSettings.cs`، `ui/app.js`، `ui/index.html` |
| 5 | `src/ModSys.cs`، `ui/startup.js`، `ui/services.js` | `ElevatedHelper.cs`، `ModNet.cs`، `ModNetFirewall.cs`، `TaskManager.cs`، `ui/app.js` (حذف الصفحتين المنقولتين)، `ui/network.js`، `ui/index.html`، `AppCheck.cs` |
| 6 (مبني) | `src/ModDisk.cs`، `src/ModDiskNative.cs`، `src/ModDiskParse.cs`، `src/SelfTestDisk.cs`، `src/AppCheckDisk.cs`، `ui/disk.js`، `ui/disk.css` | `ui/index.html`، `AppCheck.cs`، `SelfTest.cs` — **`ElevatedHelper.cs` لم يُعدَّل** (لا عملية مساعد للأقراص) |
| 7 (مبني) | `src/McpServer.cs`، `src/McpTools.cs`، `src/SelfTestMcp.cs`، `src/AppCheckMcp.cs`، `ui/mcp.js` | `Program.cs`، `Queries.cs` (واجهة `IHistoryReader`)، `Store.cs` (ينفّذها)، `AppSettings.cs` (`McpEnabled`، `LoadReadOnly`)، `Log.cs` (`ToStderr`)، `SelfTest.cs`، `AppCheck.cs`، `ui/safety.js` (`settingsSlot('privacy')` داخل البطاقة)، `ui/safety.css`، `ui/index.html` — **`QueriesDetail.cs` لم يُعدَّل** (يستعمل `Db` فقط، وهو الآن الواجهة) |
| 8 (مبني) | `.github/workflows/build.yml`، `.github/scripts/*.ps1` (منها `check-signature.ps1` للتوقيع على مرحلتين)، `.github/selftest-runner-allow.txt`، `CODE_SIGNING_POLICY.md`، `build-setup-arm64.ps1`، `src/UpdateChecker.cs`، `src/TrayUpdate.cs`، `src/AppSettingsUpdate.cs`، `src/SelfTestUpdate.cs`، `src/AppCheckUpdate.cs`، `ui/update.js` | `Sensors.cs` (ADL)، `Api.cs` (3 دوال + سطر)، `AppSettings.cs` (سطر)، `TrayApp.cs` (بالون وبدء)، `SelfTest.cs`، `AppCheck.cs`، `ui/index.html`، `.gitignore`، `RULES.md`، `README.md`، `README.en.md`، `docs/DEVELOPMENT.md`، `build-setup.ps1` (وسيطان اختياريان `-AppExe` و`-PublishOnly`؛ بلا وسيط يبقى السلوك كما كان) — **`setup/` لم يُعدَّل**، ولا `build-setup-arm64.ps1` (خارج مسار الإصدار الموقَّع) |

كل وحدة جديدة تتبع نمط القسم 7: ملف `src/Mod<Name>.cs` + ملف `ui/<id>.js` خاص، ليبقى `ui/app.js` عند حجمه.
