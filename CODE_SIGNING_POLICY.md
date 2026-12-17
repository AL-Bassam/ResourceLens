# Code signing policy

Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).

This is the code signing policy of [ResourceLens](https://github.com/AL-Bassam/ResourceLens), an open source (MIT) resource monitor for Windows. It follows the conditions SignPath Foundation publishes at <https://signpath.org/terms>.

> **Status: not active yet.** ResourceLens has not been accepted by SignPath Foundation (the application is made by the repository owner). Until it is, releases are **not signed**, and the release notes say so. Everything below describes how signing works once it is switched on.

## What is signed

- Only the installer, `ResourceLens-Setup.exe`, built from the source code in this repository by the GitHub Actions workflow [`.github/workflows/build.yml`](.github/workflows/build.yml) on a GitHub-hosted runner, from a version tag (`v*`).
- Nothing else is signed with this certificate: no third-party binary, nothing built on a developer's PC.
- The installer carries the program inside it (compressed). The program file that the installer writes to disk (`ResourceLens.exe`) is not separately signed at the moment; this is a known limit, recorded in the project's documentation.
- Product name and version in the signed file's metadata are the project's (`ResourceLens`, the version in `ResourceLens.csproj`).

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
2. The workflow builds the installer on a GitHub-hosted runner, runs the self-test, and submits the installer to SignPath as a signing request.
3. **Every release needs manual approval:** an Approver reviews the request in SignPath (the build it came from, the commit, the file) and approves or rejects it. Nothing is signed without that approval.
4. The workflow downloads the signed installer, checks that its signature is valid, and attaches it, with a SHA-256 file, to a **draft** release. A maintainer reads the draft and publishes it by hand.
5. Signing requests that are rejected, or builds that fail, produce no signed file.

## Rules for the project

- No malware and no potentially unwanted programs. The program is a read-only resource monitor; the actions it can take on the system (ending a process, starting or stopping a service, firewall rules) are listed in the README and need the user's click, and some of them the user's administrator approval.
- Only open source code (MIT) and the libraries listed in `THIRD-PARTY-NOTICES.md`.
- The installer lets the user choose the install folder, starting with Windows and a desktop shortcut, and the program can be removed from Windows' *Installed apps*.
- If someone reports a problem with a signed file, the maintainers will help SignPath Foundation investigate, and a signing certificate can be revoked.

## Privacy

See the privacy section of the README: [English](README.en.md#privacy) · [العربية](README.md#الخصوصية). In short: all data stays on the PC; ResourceLens has no telemetry; its only network requests are the optional ones described there (reverse DNS on the Network page, and the update notice, which is **off** by default).

## Contact

Open an issue at <https://github.com/AL-Bassam/ResourceLens/issues>.

---

## سياسة توقيع الكود (ملخص بالعربية)

التوقيع المجاني للكود مقدَّم من SignPath.io، والشهادة من SignPath Foundation.

- **الحالة: غير مفعّلة بعد.** لم تقبل SignPath Foundation المشروع بعد (التقديم على مالك المستودع). حتى ذلك الحين تصدر النسخ **بلا توقيع** وتقول ملاحظات الإصدار ذلك.
- **ما يُوقَّع:** ملف التثبيت `ResourceLens-Setup.exe` فقط، المبني من هذا المستودع عبر GitHub Actions من وسم إصدار `v*`. الملف التنفيذي داخله غير موقَّع منفرداً حالياً (حدّ معروف).
- **الأدوار:** المؤلفون والمراجعون والمعتمِدون: [AL-Bassam](https://github.com/AL-Bassam) *(مكان محجوز: يؤكده المالك)*. الجميع يستخدم المصادقة متعددة العوامل في GitHub وSignPath.
- **كل إصدار يحتاج موافقة يدوية** من المعتمِد في SignPath قبل التوقيع، ثم يُنشأ الإصدار **مسودة** وينشره المسؤول بيده.
- **الخصوصية:** انظر قسم الخصوصية في [README.md](README.md#الخصوصية).
