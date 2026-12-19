# Code signing policy

Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).

This is the code signing policy of [ResourceLens](https://github.com/AL-Bassam/ResourceLens), an open source (MIT) resource monitor for Windows. It follows the conditions SignPath Foundation publishes at <https://signpath.org/terms>.

> **Status: not active yet.** ResourceLens has not been accepted by SignPath Foundation (the application is made by the repository owner). Until it is, releases are **not signed**, and the release notes say so. Everything below describes how signing works once it is switched on. The signing workflow has never run (**not verified**).

## What is signed

Two files, and only these, per release, both built from the source code in this repository by the GitHub Actions workflow [`.github/workflows/build.yml`](.github/workflows/build.yml) on a GitHub-hosted runner, from a version tag (`v*`):

- **`ResourceLens.exe`**, the program itself. It is signed first.
- **`ResourceLens-Setup.exe`**, the installer. It is built around the **already signed** `ResourceLens.exe` and then signed. The program file the installer writes to disk is therefore the signed one, so a replaced or tampered installed program is not presented as signed, and Windows shows the publisher's name in its prompts.

Both files come from the same commit and the same workflow job. Nothing else is signed with this certificate: no third-party binary, nothing built on a developer's PC. Two small native libraries that the program unpacks to a temporary folder at start (`e_sqlite3.dll` from SQLite, `WebView2Loader.dll` from Microsoft) are third-party files and are **not** signed by this project; this is a known limit, recorded in the project's documentation.

Product name and version in the signed files' metadata are the project's (`ResourceLens`, the version in `ResourceLens.csproj`).

## Team roles

Everyone with a role uses multi-factor authentication on GitHub and on SignPath.

| Role | What they do | Who |
|---|---|---|
| Authors | Write the code and make the changes that are built and signed | [AL-Bassam](https://github.com/AL-Bassam) *(placeholder: the owner confirms and adds any other committer)* |
| Reviewers | Review changes from anyone who is not a committer before they are merged | [AL-Bassam](https://github.com/AL-Bassam) *(placeholder: the owner confirms)* |
| Approvers | Approve each signing request in SignPath | [AL-Bassam](https://github.com/AL-Bassam) *(placeholder: the owner confirms)* |

Changes to this list are made in this file by a commit, and in SignPath by the SignPath organization's administrator.

## How a release is signed

1. A maintainer pushes a version tag `vX.Y.Z`, which must equal the `<Version>` in `ResourceLens.csproj` (the workflow refuses a mismatch).
2. The workflow builds on a GitHub-hosted runner and runs the self-test. Its release job then publishes `ResourceLens.exe` and submits it to SignPath (**signing request 1**).
3. **Each request needs manual approval:** an Approver reviews it in SignPath (the build it came from, the commit, the file) and approves or rejects it. Nothing is signed without that approval. A release therefore has **two** approvals to give, one after the other (the second request is only created after the first is approved and its result checked).
4. The workflow downloads the signed `ResourceLens.exe` and checks that its signature is valid and that the signer is SignPath Foundation. It builds `ResourceLens-Setup.exe` around that signed file and submits the installer to SignPath (**signing request 2**), which is approved the same way.
5. The workflow downloads the signed installer and checks it the same way. It also pulls the program back out of the installer and checks that it is byte-identical to the signed `ResourceLens.exe` and carries the same valid signature. It then attaches the installer, with a SHA-256 file, to a **draft** release. A maintainer reads the draft and publishes it by hand.
6. Signing requests that are rejected, or builds that fail, produce no signed file and no release.

## Setting it up (checklist for the repository owner; none of it is done or verified yet)

**In SignPath** (after SignPath Foundation accepts the project):

1. Create the project (note its slug) and link the trusted build system **GitHub.com** to it, with this repository as the origin.
2. Create **two artifact configurations**. The workflow uploads each file as a GitHub artifact (a ZIP), so the root element of each is `<zip-file>`, containing the single PE file.

   Configuration for the program (e.g. slug `app`):

   ```xml
   <artifact-configuration xmlns="http://signpath.io/artifact-configuration/v1">
     <zip-file>
       <pe-file path="ResourceLens.exe">
         <authenticode-sign/>
       </pe-file>
     </zip-file>
   </artifact-configuration>
   ```

   Configuration for the installer (e.g. slug `installer`):

   ```xml
   <artifact-configuration xmlns="http://signpath.io/artifact-configuration/v1">
     <zip-file>
       <pe-file path="ResourceLens-Setup.exe">
         <authenticode-sign/>
       </pe-file>
     </zip-file>
   </artifact-configuration>
   ```
3. Create a signing policy for releases that requires **manual approval**, with the Approvers above as approvers.
4. Create an API token for a user who may submit to that policy.

**In the GitHub repository** (Settings → Secrets and variables → Actions):

| Kind | Name | Value |
|---|---|---|
| Secret | `SIGNPATH_API_TOKEN` | the API token |
| Variable | `SIGNPATH_ORGANIZATION_ID` | the SignPath organization id |
| Variable | `SIGNPATH_PROJECT_SLUG` | the project slug |
| Variable | `SIGNPATH_SIGNING_POLICY_SLUG` | the release signing policy slug |
| Variable | `SIGNPATH_APP_ARTIFACT_CONFIGURATION_SLUG` | slug of the program's configuration (new) |
| Variable | `SIGNPATH_ARTIFACT_CONFIGURATION_SLUG` | slug of the installer's configuration |
| Variable (optional) | `SIGNPATH_EXPECTED_SIGNER` | text the signer certificate's subject must contain; default `SignPath Foundation` |

The workflow signs only when the secret and all six non-optional variables exist; otherwise it makes the draft with the unsigned installer, exactly as before.

## Rules for the project

- No malware and no potentially unwanted programs. The program is a read-only resource monitor; the actions it can take on the system (ending a process, starting or stopping a service, firewall rules) are listed in the README and need the user's click, and some of them the user's administrator approval.
- Only open source code (MIT) and the libraries listed in `THIRD-PARTY-NOTICES.md`.
- The installer lets the user choose the install folder, starting with Windows and a desktop shortcut, and the program can be removed from Windows' *Installed apps*.
- If someone reports a problem with a signed file, the maintainers will help SignPath Foundation investigate, and a signing certificate can be revoked.

## Privacy

See the privacy section of the README: [English](README.en.md#privacy) · [العربية](README.md#الخصوصية). In short: all data stays on the PC; ResourceLens has no telemetry; its only network requests are the optional ones described there (reverse DNS on the Network page, which can be switched off; and the update notice, which is **off** by default). "Search online" in the process menu only opens your browser when you click it.

## Contact

Open an issue at <https://github.com/AL-Bassam/ResourceLens/issues>.

---

## سياسة توقيع الكود (ملخص بالعربية)

التوقيع المجاني للكود مقدَّم من SignPath.io، والشهادة من SignPath Foundation.

- **الحالة: غير مفعّلة بعد.** لم تقبل SignPath Foundation المشروع بعد (التقديم على مالك المستودع). حتى ذلك الحين تصدر النسخ **بلا توقيع** وتقول ملاحظات الإصدار ذلك. مسار التوقيع في سير العمل لم يُشغَّل قط (**غير مُتحقَّق**).
- **ما يُوقَّع:** ملفان في كل إصدار: البرنامج `ResourceLens.exe` أولاً، ثم ملف التثبيت `ResourceLens-Setup.exe` المبني حول البرنامج **الموقَّع** ثم يُوقَّع هو أيضاً؛ كلاهما من الإيداع نفسه والوظيفة نفسها عبر GitHub Actions من وسم إصدار `v*`. المكتبتان `e_sqlite3.dll` و`WebView2Loader.dll` اللتان يفكّهما البرنامج في مجلد مؤقت من طرف ثالث وغير موقَّعتين من المشروع (حدّ معروف).
- **الأدوار:** المؤلفون والمراجعون والمعتمِدون: [AL-Bassam](https://github.com/AL-Bassam) *(مكان محجوز: يؤكده المالك)*. الجميع يستخدم المصادقة متعددة العوامل في GitHub وSignPath.
- **كل طلب توقيع يحتاج موافقة يدوية** من المعتمِد في SignPath، فللإصدار الواحد **موافقتان** متتاليتان (البرنامج ثم المثبّت)، ثم يُنشأ الإصدار **مسودة** وينشره المسؤول بيده.
- **الإعداد:** إعدادا Artifact Configuration اثنان في SignPath (واحد للبرنامج وآخر للمثبّت، مثالاهما بالإنجليزية أعلاه)، والمتغير الجديد `SIGNPATH_APP_ARTIFACT_CONFIGURATION_SLUG` في GitHub.
- **الخصوصية:** انظر قسم الخصوصية في [README.md](README.md#الخصوصية).
