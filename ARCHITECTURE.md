# ARCHITECTURE.md — بنية ResourceLens: الحالية (1.4.2) والمستهدفة (1.5.0–1.7.0)

> الجزء الأول (الأقسام 1–8) يصف البنية **كما هي في الكود** عند الـ commit `8da3275`، وكل معلومة فيه تحقّقتُ منها بقراءة الملف المذكور.
> الجزء الثاني (الأقسام 9–18) **تصميم لم يُبنَ بعد**. كل بند فيه موسوم «تصميم»، وما فيه من سلوك لواجهات Windows «غير مُتحقَّق» حتى يُبنى ويُشغَّل.
> آخر تحديث: 2026-12-09 (المرحلة 0).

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

- **المضيف**: مضيف افتراضي `resourcelens.app` (ثابت في `MainForm.cs` السطر 12). لا يُستخدم `SetVirtualHostNameToFolderMapping`؛ بل فلتر `WebResourceRequested` على `https://resourcelens.app/*` (السطر 89) يخدم الملفات من الموارد المضمّنة في التجميعة (`UiResources.Open`)، والأيقونات من `icon/{nid}` (من `names.icon`) و`fileicon?p=<path>` (من الملف مباشرة).
- **الضوابط الموجودة**: `NewWindowRequested` يُلغى دائماً (السطر 98)؛ أدوات المطوّر وقوائم السياق ومفاتيح المتصفح معطّلة إلا مع مصحِّح (الأسطر 84–88)؛ وسوم المتصفح تعطّل SmartScreen وتحديث المكوّنات (السطر 59). **لا يوجد معالج `NavigationStarting` في أي ملف** (بحثت في `src/` كله: صفر نتائج).
- **الرسائل**: الصفحة ترسل `{id, method, params}` بـ `chrome.webview.postMessage` (`ui/app.js` الأسطر 83–94)، و`MainForm.OnMessage` (الأسطر 173–205) يرد بـ `{id, result}` أو `{id, error}`. الدفع من C#: `{event:"live", data}` بعد كل عينة و`{event:"settings", data}` عند تغيّر الإعدادات من خارج الصفحة. لا host objects.
- **التوزيع**: سبع طرق تُنفَّذ على خيط الواجهة (حوارات وصدفة): `exportCsv`، `exportJson`، `openDataFolder`، `openFileLocation`، `restartAsAdmin`، `exitApp`، `saveSettings`. الباقي يذهب إلى `Api.Query` على ThreadPool، وما لا يعرفه `Api.Query` يذهب إلى `Features.Query` الذي يسأل كل وحدة، وإن لم تتعرف عليه وحدة يُرمى `Unknown method`.

سطح الـ API الحالي (كله، من `src/Api.cs` الأسطر 12–67 والوحدات):

| المجموعة | قراءة | تغيير حالة |
|---|---|---|
| الأساس | `init`، `live`، `ranges`، `summary`، `system`، `processes`، `process`، `insights`، `dbInfo`، `moments`، `moment`، `appInstances`، `appStack`، `instance`، `events`، `perf`، `startupList`، `services`، `exportEstimate` | `kill`، `killApp`، `priority`، `efficiency`، `startupSet`، `serviceControl`، `searchOnline`، `clearData`، `saveSettings` + طرق خيط الواجهة السبع |
| `network.` (‏`ModNet.cs` الأسطر 354–362) | `summary`، `connections`، `usage`، `activity`، `blocked`، `config` | `block`، `unblock`، `setConfig` |
| `rules.` (‏`ModRules.cs` الأسطر 492–504) | `list`، `apps`، `probalance.get`، `events`، `powerPlans`، `cores` | `save`، `delete`، `setEnabled`، `apply`، `probalance.set`، `clearEvents`، `setPowerPlan` |
| `counters.` (‏`ModCounters.cs` الأسطر 537–546) | `presets`، `objects`، `items`، `explain`، `validate`، `live`، `history` | `setLive`، `setRecorded`، `forget` |
| DEBUG فقط | `exportJsonTo`، `exportCsvTo`، `rules.debug.*` | — |

ملاحظة أمنية على الوضع الحالي: الجسر يثق بالصفحة. `priority` يقبل `realtime` من أي مرسل (`TaskManager.cs` السطر 75) وإن كانت الواجهة لا تعرضه؛ و`serviceControl` يقبل أي اسم خدمة. لذلك تقييد التنقل (القسم 10) شرط قبل توسيع الـ API.

## 6. التخزين

### 6.1 `history.db` (`src/Store.cs`، `src/StoreRepair.cs`)

إعدادات الاتصال: `auto_vacuum=INCREMENTAL`، `journal_mode=WAL`، `synchronous=FULL`، كاتب واحد خلف قفل، وقرّاء `query_only` عبر `Store.OpenReader`.

| الجدول | المحتوى | المفتاح |
|---|---|---|
| `sys` | صف لكل عينة: 30 عموداً (المعالج، كرت الشاشة، الذاكرة، commit، القرص، الشبكة، عدد العمليات، `fg_iid`، `fg_title`، و11 عمود حساسات) | `ts` |
| `names` | التطبيقات: `name` فريد، `path`، `descr`، `icon` BLOB، `resolved` | `id` |
| `proc` | لكل تطبيق في كل عينة (أعلى المستهلكين) | `(ts, nid)` بلا rowid |
| `inst` | كل عملية شوهدت: `pid`، `created`، `role`، `detail`، `cmd`، `title`، `first_ts`، `last_ts` | `id`، فريد `(pid, created)` |
| `iproc` | لكل عملية في كل عينة (أعلى المستهلكين) | `(ts, iid)` بلا rowid |
| `strings` | نصوص عناوين النوافذ (يشير إليها `sys.fg_title`) | `id` |
| `events` | التنبيهات: `ts`، `kind` (‏`mem`/`cpu`/`temp`)، `value`، `detail` (‏JSON لأعلى 5 عمليات) | `id` |

الفهارس: `proc_nid_ts`، `inst_nid`، `sys_boot`، `events_ts`.

**آلية الترحيل الحالية** (المُنشئ، الأسطر 52–126): لا تستخدم `PRAGMA user_version` (قيمته 0 في بيانات المستخدم، تحققت من النسخة). كل الجداول بـ `CREATE TABLE IF NOT EXISTS`، ثم فحص أعمدة `sys` بـ `PRAGMA table_info`: إن غاب `fg_iid` أُضيف عمودان (v1←v2)، وإن غاب `cpu_temp` أُضيف 11 عموداً (v2←v3)، ثم `DROP INDEX IF EXISTS iproc_iid_ts` (v3←v4)، ثم `CompactOnce` (‏`VACUUM` لمرة واحدة لتحويل ملف قديم إلى `auto_vacuum`). الترحيل بإضافة أعمدة فقط. **لا تُؤخذ نسخة احتياطية قبله.**

النسخة الوحيدة التي تُحفظ اليوم هي عند التلف: `SetAsideIfDamaged` ينقل الملف التالف إلى `history.damaged-<تاريخ>.db` (ويحذف الأقدم)، ثم `Salvage` ينسخ الصفوف المقروءة إلى ملف جديد. ويعتمد `Salvage` على الأعمدة المشتركة بين الملفين، فإضافة أعمدة لا تكسره.

**الدمج (rollup)** (‏`Store.Rollup`، الأسطر 390–465) يعيد كتابة صفوف `sys` و`proc` و`iproc` بقوائم أعمدة صريحة. أي عمود جديد لا يُضاف إلى هذه القوائم يُفقد عند الدمج.

### 6.2 `features.db` (`src/Features.cs`)

ملف صغير للوحدات، مفصول عمداً حتى لا يمس مخطط المسجِّل وإصلاحه. التلف فيه لا يُصلَح: يُنحّى الملف ويبدأ فارغاً. الجداول الحالية: `network_seen`، `network_events`، `rules_events`، `counters_def`، `counters_data`، وكلها بـ `CREATE TABLE IF NOT EXISTS` داخل `Start` الوحدة.

### 6.3 ملفات أخرى في مجلد البيانات

`settings.json` (‏`AppSettings`)، `network.json` و`rules.json` و`counters.json` (إعداد كل وحدة)، `errors.log` (يُدوَّر عند مليون بايت)، ومجلد `WebView2` (بيانات المتصفح).

### 6.4 الإعدادات (`src/AppSettings.cs`)

القيم الافتراضية المتحقَّق منها: `IntervalSeconds=5`، `TopProcesses=20` (5–100)، `TopInstances=30` (5–200؛ منزلق الواجهة يقف عند 100)، `RecordWindowTitles=true`، `FullResolutionDays=7`، `RetentionDays=30`، `TrackSensors=true`، `PerProcessNetwork=true`، `EfficiencyMode=true`، `Autostart=true`، `AutostartElevated=false`، `AlertsEnabled=true` (الذاكرة 90%، المعالج 95%، الحرارة 90°م، الاستمرار 60 ثانية)، `OverlayEnabled=false`، `Theme="dark"`، واللغة من لغة عرض Windows.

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

## 8. مسارات الرفع الموجودة اليوم، ومفاتيح الاختبار

**مسارات الرفع:**

1. **رفع التطبيق كله**: `Program.RestartElevated` (الأسطر 103–111) يشغّل الملف التنفيذي نفسه بـ `Verb="runas"` و`--wait-previous` ثم يخرج. يُستدعى من طريقة الجسر `restartAsAdmin` فقط (`MainForm.cs` السطر 191). النتيجة: التطبيق كله، بما فيه WebView2 والجسر، يعمل مرفوعاً حتى يُغلق.
2. **مهمة تسجيل الدخول المرفوعة**: عند `AutostartElevated`، ينشئ `Autostart.RegisterTask` مهمة مجدولة باسم `ResourceLens` بـ `RunLevel=HighestAvailable` تشغّل `ResourceLens.exe --background` (الأسطر 100–144).
3. **مساعد قصير العمر موجود فعلاً**: لتسجيل تلك المهمة وحذفها من مثيل غير مرفوع، يشغّل `Autostart.RunElevatedHelper` (الأسطر 84–98) الملف نفسه بـ `runas` وبمعامل ثابت واحد من اثنين (`--register-task` أو `--unregister-task`)، وينتظر 30 ثانية، ويقرأ رمز الخروج. يُعالَج المعاملان في `Program.Main` السطرين 25–26 قبل أي شيء آخر عدا فحص الحاوية. هذه سابقة التصميم في القسم 9.
4. **إعادة تشغيل المراقب** ترث رمز الصلاحية (`TrayApp.cs` السطر 117).

ما يحتاج اليوم أن يكون التطبيق كله مرفوعاً: ETW لكل عملية (`NetworkEtw.cs` السطر 90)، حساسات Lenovo، حظر/فك حظر في الجدار (`ModNetFirewall.cs` الأسطر 34 و59، عبر `netsh`)، تشغيل/إيقاف الخدمات (`ServicesInfo.Control`)، تعطيل عناصر بدء التشغيل في HKLM (`StartupApps.SetEnabled`)، وتطبيق القواعد على عمليات مستخدمين آخرين.

**مفاتيح الاختبار** (‏`Program.Main` الأسطر 25–36، `SelfTest.cs`، `AppCheck.cs`):

| المفتاح | التقرير | النجاح |
|---|---|---|
| `--check=<path>` | في المسار المعطى؛ وبجانبه `check-summary.json`، `check-full.json`، `check.csv`، وصور الصفحات، و`check-overlay.png` (لقطة من زاوية الشاشة) | لا سطر `FAIL`، وسطر `ui:` فيه `"errors":[]`. رمز الخروج 0 دائماً |
| `--selftest` | `%TEMP%\resourcelens-selftest.txt` | السطر الأخير `RESULT OK` ورمز الخروج 0 |
| `--selftest-admin` | `%TEMP%\resourcelens-selftest-admin.txt` | مثله (يحتاج رفعاً؛ يسجّل المهمة المجدولة ثم يحذفها) |
| `--bench` | `%TEMP%\resourcelens-bench.txt` | لا معيار نجاح؛ أرقام للمقارنة. رمز الخروج 0 |
| `--probe-sensors` | `%TEMP%\resourcelens-sensors.txt` | لا معيار نجاح |

`--check` يغطي بقائمة يدوية 32 طريقة قراءة و`saveSettings` و12 صفحة (`AppCheck.cs` الأسطر 48 و73–88 و101–104). لا يغطي طرق تغيير الحالة.

---

# الجزء الثاني — البنية المستهدفة (تصميم، لم يُبنَ)

## 9. البرنامج المساعد قصير العمر (المرحلة 1؛ يُستخدم في 5 و6) — تصميم

### 9.1 الشكل

وضع تشغيل في الملف التنفيذي نفسه، لا ملف ثانٍ (س7). السبب: التوزيع ملف واحد والمثبِّت ينسخ ملفاً واحداً؛ ملف ثانٍ يعني ملفاً ثانياً يُوقَّع ويُحدَّث ويمكن أن يختلف إصداره. والسابقة موجودة (القسم 8، البند 3).

```
ResourceLens.exe --elevated-op <op> [<arg> ...]
```

- ملفان جديدان: `src/ElevatedHelper.cs` (الطرف المرفوع: التحليل، التحقق، التنفيذ) و`src/ElevatedClient.cs` (الطرف غير المرفوع: بناء الطلب، التشغيل بـ `runas`، قراءة النتيجة، سجل التدقيق).
- التوزيع في `Program.Main` يكون **أول سطر**، قبل فحص الحاوية (السطر 22) وقبل أي قراءة للإعدادات، ليعمل أقل قدر من الكود مرفوعاً: `if (args is ["--elevated-op", ..]) return ElevatedHelper.Run(args);`.

### 9.2 التشغيل

`ElevatedClient` يستدعي `Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--elevated-op …") { UseShellExecute = true, Verb = "runas" })`. يظهر طلب UAC لكل إجراء. إلغاء المستخدم يُرجع `Win32Exception` ويُترجم إلى `uac-cancelled` (كما في `Autostart.cs` السطر 97). ينتظر العميل مدة محددة لكل عملية (الافتراضي 30 ثانية).

إن كان التطبيق مرفوعاً أصلاً (فئة ج) يستدعي `ElevatedClient` الدالة نفسها داخل العملية بلا UAC، بالتحقق نفسه (مسار واحد للكود).

سجل التدقيق: `ElevatedClient` (الطرف غير المرفوع) يكتب لكل طلب سطراً في `elevated.log` داخل مجلد البيانات: الوقت، العملية، المعاملات، رمز الخروج. يُدوَّر كما يُدوَّر `errors.log`. المساعد نفسه لا يكتب شيئاً.

### 9.3 تمرير المعاملات

**كل الطلب على سطر الأوامر، ولا مصدر آخر.** المساعد لا يقرأ ملف طلب ولا stdin ولا متغير بيئة ولا `settings.json`. بذلك ما يعرضه UAC في «إظهار التفاصيل» هو بالضبط ما سيُنفَّذ، ولا توجد نافذة زمنية لتبديل الطلب بعد الموافقة.

### 9.4 القائمة البيضاء والتحقق

جدول ثابت في الكود: اسم العملية ← عدد المعاملات بالضبط ← مُحقِّق لكل معامل ← الدالة. المراحل تضيف صفوفاً؛ لا يوجد صف عام.

| العملية | المرحلة | المعاملات والتحقق (داخل المساعد) | ما لا تفعله أبداً |
|---|---|---|---|
| `service.start` / `service.stop` / `service.restart` `<name>` | 1 (س6) | الاسم 1–256 حرفاً بلا `/` `\` `"` ولا محارف تحكم؛ موجود في تعداد SCM من نوع Win32 (النوع `0x30` نفسه الذي تعرضه الصفحة، لا مشغلات)؛ ليس في قائمة حماية للإيقاف | لا إنشاء ولا حذف خدمة |
| `service.starttype` `<name> <auto\|auto-delayed\|manual\|disabled>` | 5 | الاسم كما سبق؛ القيمة من الأربع فقط؛ الخدمة الحالية ليست `boot` ولا `system`؛ ليست في قائمة الحماية عند `disabled` | لا `boot`/`system`، لا حذف |
| `firewall.block` `<exePath>` / `firewall.unblock` `<exeName>` | 5 | نفس تحقق `ModNetFirewall.Block` اليوم: مسار مطلق، بلا `"`، الملف موجود، الاسم ليس في `Protected`. اسم القاعدة دائماً `ResourceLens block: <exe>` | لا يحذف ولا يعدّل قاعدة لا تبدأ بهذه البادئة |
| `startup.set` `<hklm\|hklm32\|folderall> <entry> <0\|1>` | 5 | المصدر من الثلاثة فقط؛ `entry` موجود حالياً في ذلك المصدر؛ يكتب قيمة `StartupApproved` فقط | لا يحذف قيمة `Run` ولا ملفاً |
| `tcp.close` `<localIp> <localPort> <remoteIp> <remotePort> <pid>` | 5 | عناوين IPv4 صالحة ومنافذ 1–65535؛ الصف موجود في جدول TCP بالـ PID نفسه؛ العملية المالكة في جلسة المستخدم نفسها وليست عملية نظام | لا اتصالات مستخدم آخر ولا جلسة 0 |
| `smart.read` `<diskNumber> <replyPipe>` | 6 | الرقم 0–15؛ مشغّل القرص من القائمة المدمجة (القسم 16)؛ اسم الـ pipe بالنمط العشوائي المحدد | أوامر قراءة فقط؛ لا شيء لقرص مشغّله خارج القائمة |

قائمة حماية الخدمات (ما لا يُوقَف ولا يُعطَّل) تُحدَّد في المرحلتين 1 و5 وتُراجَع في 1-م و9-أمني. قاعدة «نفس المستخدم» عند الرفع ببيانات حساب آخر (مستخدم عادي يُدخل كلمة مرور مدير) تحتاج تحديد مستخدم الجلسة التفاعلية لا مستخدم المساعد: «غير مُتحقَّق»، تُحسم في المرحلة 5.

`--register-task` و`--unregister-task` الحاليان يبقيان كما هما في 1.5.0 (معاملان ثابتان بلا مدخلات).

### 9.5 النتيجة

- العمليات بلا بيانات (كل ما في المرحلتين 1 و5): **رمز الخروج فقط**. `0` نجاح، `10` عملية غير معروفة، `11` معامل غير صالح، `12` غير مرفوع، `13` هدف محمي، `14` الحالة تغيّرت (الهدف لم يعد موجوداً أو لم يعد مطابقاً)، `20` فشل عام، و`0x10000 | (win32 & 0xFFFF)` لخطأ Win32. العميل يترجمها إلى رموز الواجهة الموجودة (`access-denied`، `failed`…).
- `smart.read` (المرحلة 6) يحتاج إرجاع بيانات، و`runas` لا يسمح بإعادة توجيه stdout. التصميم: العميل غير المرفوع ينشئ named pipe **لمرة واحدة** باسم عشوائي (128 بت) ويمرر الاسم على سطر الأوامر؛ المساعد يتصل، **يكتب فقط** ولا يقرأ منه شيئاً، ثم يخرج، ويغلق العميل الـ pipe. شروطه: يتصل المساعد بمستوى انتحال `Anonymous` صراحةً (الافتراضي في `NamedPipeClientStream` لا يضبط SQOS فيسمح للخادم بانتحال العميل المرفوع — «غير مُتحقَّق»، يُختبر في المرحلة 6)؛ الحجم الأقصى للرد محدد؛ البيانات مؤشرات صحة قرص لا أسرار. هذا ليس قناة دائمة: يعيش لإجراء واحد، ولا يحمل أوامر.

### 9.6 ترتيب الفحص، وما يرفضه المساعد دائماً

الترتيب داخل `ElevatedHelper.Run`: (1) تحليل اسم العملية وعدد المعاملات وأنماطها — فحص نصي بحت بلا أي أثر (10 أو 11)؛ (2) فحص الرفع (12)؛ (3) التحقق مقابل حالة النظام وقوائم الحماية (13 أو 14)؛ (4) التنفيذ. بهذا الترتيب يستطيع `--selftest` غير المرفوع أن يثبت الرموز 10 و11 و12، ويبقى لـ `--selftest-admin` ما بعدها.

يرفض: أي عملية خارج الجدول؛ معامل زائد أو ناقص أو لا يطابق نمطه؛ التشغيل بلا رفع (يخرج بـ 12 دون أثر)؛ أي إجراء ثانٍ؛ أي قراءة لملفات المستخدم؛ أي كتابة ملف (لا سجل، لا ملف نتيجة). وله مؤقت داخلي ينهيه بعد مدة قصوى.

### 9.7 حدود معروفة (تُعرض على المستخدم — س8)

- طلب UAC يظهر بالاسم نفسه سواء شغّل المساعدَ التطبيقُ أم برنامج آخر تحت الحساب نفسه. الحماية هنا أن القائمة مغلقة ومحدودة الأثر، لا أن المتصل موثوق.
- الملف التنفيذي مثبَّت في مجلد يكتب فيه حساب المستخدم (`%LOCALAPPDATA%\Programs\ResourceLens`). برنامج تحت الحساب نفسه يستطيع استبداله قبل طلب UAC. هذا قائم اليوم مع `RestartElevated` ومع المهمة المرفوعة (التي تعمل عند كل دخول بلا طلب). التوقيع (المرحلة 8) يجعل الاستبدال ظاهراً في طلب UAC لكنه لا يمنعه. معالجته خارج نطاق الخطة الحالي ما لم يقرر المستخدم.

## 10. تقييد التنقل في WebView2 (المرحلة 1) — تصميم

في `MainForm.InitAsync` قبل `Navigate` (السطر 99):

- `core.NavigationStarting`: يُسمح فقط إن كان `Uri` بمخطط `https` ومضيفه يساوي `resourcelens.app` تماماً (مقارنة مضيف `Uri` بعد التحليل، لا `StartsWith` على النص). غير ذلك `e.Cancel = true` مع سطر في `errors.log`.
- `core.FrameNavigationStarting`: القاعدة نفسها للإطارات الفرعية (الواجهة لا تستخدم إطارات اليوم).
- يبقى `NewWindowRequested` ملغى.
- الروابط الخارجية الشرعية الثلاثة تبقى خارج WebView2 عبر `Process.Start` من C#: بحث Bing (`Api.cs` السطر 57)، صفحة تنزيل WebView2 (`MainForm.cs` السطر 78)، وفتح المجلدات بـ `explorer.exe`.
- تحققتُ بالبحث: لا عنوان `http(s)` في ملفات `ui/*.js` و`ui/*.css` و`ui/index.html`، فلا يوجد استخدام شرعي يتعطّل.
- اختبار في `AppCheck`: تنفيذ `location.href='https://example.invalid/'` ثم التأكد أن `location.host` ما زال `resourcelens.app`. (في وضع `--devserver` الواجهة تعمل في متصفح عادي على `localhost:5178` ولا تمر بـ WebView2.)

## 11. النسخة الاحتياطية قبل الترحيل (المرحلة 1) — تصميم

- إدخال رقم مخطط صريح: `PRAGMA user_version` (اليوم 0). المخطط الحالي بعد اكتمال ترحيلاته = النسخة 4 (تسمية الكود نفسه: «v3 -> v4»). كل تغيير لاحق يرفع الرقم.
- عند فتح ملف موجود يحتاج تغييراً في المخطط (رقمه أقل من المستهدف، أو فحص الأعمدة يُظهر نقصاً): **قبل** أي `ALTER` أو `CREATE` جديد تُؤخذ نسخة `history.backup-v<القديم>-<yyyyMMdd-HHmmss>.db` في مجلد البيانات بـ `VACUUM INTO` (لقطة متسقة لا تحتاج ملف WAL) أو بـ `SqliteConnection.BackupDatabase`. أيهما يُعتمد يُحسم بالقياس على نسخة البيانات (161 MB) — «غير مُتحقَّق».
- شرط المساحة كما في `CompactOnce` (السطر 143): إن لم تكفِ المساحة لا تُجرى الترحيلات في هذا التشغيل، ويُكتب السبب، ويُشعَر المستخدم، وتُعاد المحاولة في التشغيل التالي. لذلك كل ميزة جديدة تتحمل غياب أعمدتها (فحص وجود العمود، كما يفعل الكود اليوم).
- بعد النسخ: `quick_check` على النسخة. إن فشل لا تُجرى الترحيلات.
- الاحتفاظ: أحدث نسخة احتياطية فقط (كسياسة `history.damaged-*`). تُعرض في بطاقة «البيانات» في الإعدادات باسمها وحجمها مع زر حذف.
- `features.db` يُنسخ معها (61 KB في بيانات المستخدم). الخطة تلزم بـ `history.db`؛ هذا اقتراح قليل الكلفة.
- المكان: ملف جديد `src/StoreBackup.cs` (جزء من `partial class Store`) يُستدعى من مُنشئ `Store` بعد `SetAsideIfDamaged` وقبل السطر 61.
- الكلفة على بدء التشغيل: المُنشئ يعمل على خيط الواجهة (`TrayApp.cs` السطر 48). نسخ 161 MB يؤخر ظهور الأيقونة مرة واحدة عند كل ترقية تغيّر المخطط. يُقاس في المرحلة 1، وإن تجاوز ثوانيَ قليلة تُعرض رسالة «جارٍ تحديث السجل».

## 12. بقية بنود المرحلة 1 — تصميم

| البند | التغيير | الملفات |
|---|---|---|
| ACPI اختياري | إعداد جديد `AcpiThermal` بثلاث حالات: `null` = تلقائي (مغلق إن وُجدت بطارية، مفتوح إن لم توجد)، `true`، `false`. كشف البطارية بـ `GetSystemPowerStatus` (‏`BatteryFlag` لا يحوي 128). العداد في السطر 88 يُضاف فقط عند التفعيل. تغيير الإعداد يعيد إنشاء `Sensors` (إطفاء `SensorHub.Enabled` ثم تشغيله) | `Sensors.cs`، `SensorHub.cs`، `AppSettings.cs`، `Native.cs`، `ui/app.js` (صف واحد في بطاقة المقاييس) |
| استثناء العناوين | `TitleExcludedApps`: قائمة أسماء ملفات تنفيذية (حتى 200، بلا حساسية لحالة الأحرف). في `Collector.cs` السطر 455 يصبح الشرط `RecordWindowTitles && !excluded(fp.Name)`. يسري على `fg_title` و`inst.title` واللقطة الحية معاً لأنها من المتغير نفسه | `Collector.cs`، `AppSettings.cs`، واجهة: ملف جديد `ui/privacy.js` |
| إيقاف التسجيل مؤقتاً | `PausedUntil` (‏Unix ms؛ 0 = يعمل). أثناء الإيقاف: العينة تُؤخذ للعرض الحي لكن لا `Store.Insert` ولا عناوين ولا أحداث. **`Features.OnSample` مرتبط اليوم بالعينة المخزَّنة (السطر 566)**، فيُضاف إلى `FeatureSample` حقل `Recording`: `ModRules` يستمر (القواعد ليست تسجيلاً)، و`ModNet` و`ModCounters` لا يكتبان. بعد الاستئناف تعامل الحلقة الفجوة كعينة تمهيدية (المنطق موجود في السطر 195) | `Collector.cs`، `Features.cs`، الوحدات الثلاث، `TrayApp.cs` (عنصر في قائمة الدرج)، `ui/privacy.js` |
| بدء التشغيل | قياس الزمن من بدء العملية إلى ظهور الأيقونة على نسخة البيانات، قبل وبعد. المرشحان على خيط الواجهة: `quick_check` في مُنشئ `Store`، و`Features.Start`. لا يُنقل شيء إلا إن أظهر القياس حاجة | `TrayApp.cs`، `Store.cs` |

## 13. إدارة العمليات (المرحلة 2) — تصميم

وحدة جديدة `src/ModProc.cs` (‏`IFeature`، المعرّف `proc`) مع `src/ModProcNative.cs` للـ P/Invoke، وواجهة `ui/proc.js` و`ui/proc.css`. لا تحتاج رفعاً ولا تغيّر المخطط.

| الدالة | العمل | الحراسة |
|---|---|---|
| `proc.bulk {pids[], action, arg}` | إنهاء/أولوية/كفاءة/إيقاف مؤقت/استئناف لعدة عمليات؛ ترجع نتيجة لكل PID | حارس `ProcessControl.Guard` لكل PID؛ `realtime` مرفوض هنا |
| `proc.suspend` / `proc.resume {pid}` | `OpenThread(THREAD_SUSPEND_RESUME)` + `SuspendThread`/`ResumeThread` لكل خيط (تعداد الخيوط بـ Toolhelp) | نفس مستخدم التطبيق (مقارنة SID الرمز)، ليست في جلسة 0، ليست حرجة، ليست التطبيق نفسه |
| `proc.users {pids[]}` | اسم المستخدم لكل عملية (`OpenProcessToken` + `TokenUser` + `LookupAccountSid`)، مخبّأ لكل (PID، وقت الإنشاء) | قراءة فقط؛ ما يتعذر فتحه يُعرض «غير متاح» |
| `proc.windows {pid}` | النوافذ العليا للعملية (`EnumWindows`). العناوين تُعرض حيّة ولا تُخزَّن | — |
| `proc.window {hwnd, action}` | إجراء على نافذة (القائمة: س15) | النافذة تخص عملية تجتاز حارس «نفس المستخدم» |
| `pickWindow` (طريقة جسر على خيط الواجهة، انظر القيد أدناه) | يبدأ التقاط المؤشر من نموذج WinForms شفاف (بلا `SetWindowsHookEx`)، وعند الإفلات `WindowFromPoint` ← `GetAncestor(GA_ROOT)` ← PID | — |
| `proc.lockers {path}` | Restart Manager: `RmStartSession` ← `RmRegisterResources` ← `RmGetList` ← `RmEndSession` | ملف موجود فقط (المجلدات مرفوضة)؛ لا مسح مقابض |
| `proc.restartExplorer` | إنهاء `explorer.exe` في جلسة المستخدم ثم تشغيله إن لم يعد تلقائياً | تأكيد في الواجهة |

قيد على النمط: `TryQuery` للوحدات يُستدعى على ThreadPool، و`FeatureHost` لا يعطي اليوم وسيلة للتنفيذ على خيط الواجهة (تحققت: لا شيء من ذلك في `Features.cs`). التقاط النافذة بالسحب وحوار اختيار الملف لـ `proc.lockers` يحتاجان خيط الواجهة. الحل المقترح: طريقتا جسر جديدتان في `MainForm.OnMessage` مع السبع الموجودة (`pickWindow`، `pickFile`) ترجعان PID أو مساراً فقط، ويبقى المنطق في الوحدة.

شجرة العمليات والتحديد المتعدد واجهة فقط: `ParentPid` يصل اليوم ضمن `LiveInstance` (`Collector.cs` السطر 505). يلزم تعديل محدود في `ui/app.js`: نموذج التحديد (`state.liveSel` من عنصر إلى مجموعة) ونقطة ربط لعرض ثالث في `#liveView`؛ بقية المنطق في `ui/proc.js`.

مخاطر معروفة: إيقاف عملية مؤقتاً وهي تمسك قفلاً مشتركاً قد يجمّد برامج أخرى؛ تُعرض في نص التأكيد. حالة «موقوفة» تُتابَع في الذاكرة فقط.

## 14. التاريخ والتحليل (المرحلة 3) — تصميم

وحدة جديدة `src/ModHistory.cs` (المعرّف `history`) وواجهة `ui/history.js` و`ui/history.css` وصفحة جديدة «التقويم».

- **عينة كل ثانية، 10 دقائق، في الذاكرة**: حلقة دائرية من 600 عنصر لمقاييس النظام (المعالج، الذاكرة، القرص، الشبكة، كرت الشاشة، وآخر قراءة حساسات إن كانت حديثة). تعمل على مؤقت خاص. **تحتاج استعلام PDH خاصاً بها**: معدلات PDH تُحسب بين جمعَين متتاليين، فلو جُمع استعلام المسجِّل كل ثانية لتغيّر أساس عينة الخمس ثوانٍ (ولهذا لـ `PerfMonitor` استعلامه الخاص). لا مسح للعمليات كل ثانية: كلفته المقاسة نحو 3.6 ms لكل مسح مقابل نحو 0.3 ms لبقية المكوّنات (خط الأساس في `PROGRESS.md`)؛ لكل عملية: س10. الدالة: `history.recent`.
- **التقويم والخريطة الحرارية**: `history.calendar {days:30, metric}` يجمع من `sys` لكل يوم (ولكل ساعة داخل اليوم) المتوسط والذروة، ويضم الأحداث من `events` و`network_events` و`rules_events`. الرسم بمكوّني `calendar` و`heatmap` الموجودين في `ui/vendor/echarts.min.js` (تحققت من وجود النصين في الملف)، فلا تبعية جديدة.
- **مراقبة برنامج محدد**: جدولان في `features.db`: `history_watch(id, name, since, cap_bytes)` و`history_watch_data(ts, wid, cnt, cpu, mem, io_r, io_w, net_rx, net_tx, gpu; PK(wid, ts) WITHOUT ROWID)`. تُملأ من `OnSample`. مستقلة عن `RetentionDays`. عند تجاوز الحد يُدمج الأقدم إلى دقيقة ثم يُحذف الأقدم. القيم: س11.
- **البطارية**: `GetSystemPowerStatus` مع كل عينة مخزَّنة. أعمدة جديدة في `sys`: `batt_pct INTEGER`، `batt_ac INTEGER` (ومعدل الشحن إن تبيّن أنه متاح ومفيد). يستلزم: النسخة الاحتياطية (القسم 11)، ورفع `user_version`، **وإضافة الأعمدة إلى `Store.Insert` وإلى قوائم `Rollup` الثلاث** (القسم 6.1)، وإلى `Queries.SystemSeries` والتصدير.
- **العتبات الملونة**: منطق عرض فقط في ملف جديد `ui/thresholds.js` يُستدعى من بطاقات KPI والجداول. لا تغيير في التخزين. القيم: س12.

## 15. الخلفية والواجهة (المرحلة 4) — تصميم

| البند | التصميم | الملفات |
|---|---|---|
| أيقونة حية | رسم أيقونة بمقاس الدرج (حسب DPI) من نسبة المعالج عند كل حدث `Updated`، واستبدال `NotifyIcon.Icon` فقط إن تغيّرت القيمة المعروضة، مع `DestroyIcon` للمقبض القديم | جديد `src/TrayIcon.cs`؛ `TrayApp.cs` الأسطر 58 و163–174 |
| بطاقة المرور | نافذة صغيرة بلا إطار تظهر قرب الأيقونة عند `MouseMove` وتختفي عند ابتعاد المؤشر (يُفحص موضعه بمؤقت قصير يعمل فقط والبطاقة ظاهرة). `NotifyIcon.Text` يبقى بديلاً (حدّه 127 حرفاً، السطر 170) | جديد `src/TrayCard.cs` |
| مراقب سطح المكتب | نافذة طبقية كـ `OverlayWindow` لكنها: تقبل النقر والسحب، تتذكر موضعها، ليست فوق كل النوافذ. تعيد استخدام `OverlaySampler` | جديد `src/WidgetWindow.cs`؛ `AppSettings.cs` |
| اختصار إظهار النافذة | تعميم `HotkeyWindow` (اليوم اختصار واحد ثابت: المعرّف `0x524C`، ‏Ctrl+Shift+O) إلى جدول (معرّف، مفاتيح، إجراء). فشل `RegisterHotKey` يُبلَّغ في الإعدادات | `HotkeyWindow.cs`، `TrayApp.cs`، `AppSettings.cs` |
| CSV للصفحة الحالية | كل صفحة تعرّف اختيارياً `exportCsv()` ترجع `{name, header[], rows[][]}`؛ البناء في ملف جديد `ui/export.js`؛ الحفظ بطريقة جسر جديدة `exportPageCsv` على خيط الواجهة (‏`SaveFileDialog`، ‏UTF-8 مع BOM كما في `Queries.ExportCsv`). الخلايا التي تبدأ بـ `=` `+` `-` `@` تُسبق بعلامة اقتباس مفردة | `MainForm.cs`، `ui/export.js`، وأسطر قليلة في كل صفحة |
| مراقب شريط المهام | اختياري وأخير. نافذة صغيرة فوق منطقة فارغة من شريط المهام، بلا حقن في `explorer.exe` وبلا واجهات غير موثقة. إن لم يثبت على Windows 10 و11 لا يُشحن | جديد `src/TaskbarWindow.cs` |

## 16. الخدمات وبدء التشغيل والشبكة (المرحلة 5) وصحة الأقراص (المرحلة 6) — تصميم

**المرحلة 5.** وحدة جديدة `src/ModSys.cs` (المعرّف `sys`). صفحتا «بدء التشغيل» و«الخدمات» تُنقلان من `ui/app.js` (الأسطر 1766–1831) إلى `ui/startup.js` و`ui/services.js` كصفحتين مسجَّلتين بـ `registerPage` (نقل بلا تغيير سلوك أولاً، ثم الإضافات).

| الدالة | العمل | الصلاحية |
|---|---|---|
| `sys.startupDelete {id}` | مصدر `hkcu` أو `folder` فقط: حذف قيمة `Run` أو ملف الاختصار (الاسترجاع: س16) | بلا مدير |
| `sys.tasks` | قراءة المهام المجدولة خارج `\Microsoft\` (عرض فقط) | بلا مدير |
| `sys.serviceStartType {name, type}` | ← `service.starttype` | المساعد |
| `sys.startupSet {id, enabled}` لمصادر HKLM | ← `startup.set` | المساعد |
| `sys.tcpClose {…}` | ← `tcp.close` (‏`SetTcpEntry`، ‏IPv4 فقط — «غير مُتحقَّق») | المساعد |
| تصفية الخدمات | في الواجهة: حسب الحالة ونوع البدء والحساب | — |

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

«غير مُتحقَّق»: هل تحتاج قراءة NVMe عبر `IOCTL_STORAGE_QUERY_PROPERTY` رفعاً أصلاً (إن لم تحتج فالأفضل قراءتها بلا مساعد، ويُعرض ذلك على المستخدم)؛ وسلوك المساعد إن علق نداء المشغّل. جهاز الاختبار فيه NVMe؛ مسار SATA يحتاج عتاداً (س17).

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
- «غير مُتحقَّق»: عمل stdio مع ملف من نوع `WinExe` حين يشغّله عميل MCP، وإصدار البروتوكول المطلوب.

**التوزيع.** `.github/workflows/` (بناء عند كل دفع، وإصدار عند وسم `v*`)؛ `CODE_SIGNING_POLICY.md`؛ التوقيع عبر SignPath بعد `build-setup.ps1` (لا توقيع فيه اليوم). ARM64: ملف بناء منفصل بـ `win-arm64`، وتعطيل AMD ADL عنده عند نقطة الإنشاء (`Sensors.cs` السطر 95) بفحص معمارية العملية؛ توفر المكتبات الأصلية لـ ARM64 في الحزم الحالية «غير مُتحقَّق». فحص التحديثات: لا تصميم قبل قرار المستخدم (س2). وتشغيل `--check` على مشغّلات GitHub (يحتاج سطح مكتب و WebView2) «غير مُتحقَّق».

## 18. أين يعيش كل جديد (ملخص)

| المرحلة | ملفات جديدة | ملفات موجودة تُعدَّل |
|---|---|---|
| 1 | `src/ElevatedHelper.cs`، `src/ElevatedClient.cs`، `src/StoreBackup.cs`، `ui/privacy.js` | `Program.cs`، `MainForm.cs`، `Store.cs`، `Sensors.cs`، `SensorHub.cs`، `Collector.cs`، `Features.cs`، `AppSettings.cs`، `Native.cs`، `TrayApp.cs`، `TaskManager.cs`، `SelfTest.cs`، `AppCheck.cs`، `ui/app.js`، `ui/index.html` |
| 2 | `src/ModProc.cs`، `src/ModProcNative.cs`، `ui/proc.js`، `ui/proc.css` | `MainForm.cs` (`pickWindow`، `pickFile`)، `ui/app.js` (نموذج التحديد)، `ui/index.html`، `AppCheck.cs` |
| 3 | `src/ModHistory.cs`، `ui/history.js`، `ui/history.css`، `ui/thresholds.js` | `Store.cs` (أعمدة، Insert، Rollup)، `Collector.cs`، `Queries.cs`، `Exporter.cs`، `Native.cs`، `ui/app.js`، `ui/index.html`، `AppCheck.cs` |
| 4 | `src/TrayIcon.cs`، `src/TrayCard.cs`، `src/WidgetWindow.cs`، `src/TaskbarWindow.cs` (اختياري)، `ui/export.js` | `TrayApp.cs`، `HotkeyWindow.cs`، `MainForm.cs`، `AppSettings.cs`، `ui/app.js`، `ui/index.html` |
| 5 | `src/ModSys.cs`، `ui/startup.js`، `ui/services.js` | `ElevatedHelper.cs`، `ModNet.cs`، `ModNetFirewall.cs`، `TaskManager.cs`، `ui/app.js` (حذف الصفحتين المنقولتين)، `ui/network.js`، `ui/index.html`، `AppCheck.cs` |
| 6 | `src/ModDisk.cs`، `src/ModDiskNative.cs`، `ui/disk.js`، `ui/disk.css` | `ElevatedHelper.cs`، `ui/index.html`، `AppCheck.cs`، `SelfTest.cs` |
| 7 | `src/McpServer.cs`، `src/McpTools.cs` | `Program.cs`، `Queries.cs`، `QueriesDetail.cs`، `AppSettings.cs`، `ui/privacy.js` |
| 8 | `.github/workflows/*.yml`، `CODE_SIGNING_POLICY.md`، `build-setup-arm64.ps1` | `Sensors.cs`، `build-setup.ps1`، `README.md`، `README.en.md` |

كل وحدة جديدة تتبع نمط القسم 7: ملف `src/Mod<Name>.cs` + ملف `ui/<id>.js` خاص، ليبقى `ui/app.js` عند حجمه.
