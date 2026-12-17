using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace ResourceLens;

/// <summary>
/// The part of `--selftest` that covers phase 8: the update notice (reading GitHub's answer on fixed samples, comparing versions,
/// which address may be opened, what a request looks like, every way a request may fail, and that nothing is asked while the
/// switch is off or not due) and the ARM64 rule for AMD ADL. No test here touches the network: a sender made by the test stands in for it.
/// </summary>
internal static partial class SelfTest
{
    static string ReleaseJson(string tag, bool draft = false, bool pre = false, string? html = "", string extra = "")
    {
        html = html == "" ? $"https://github.com/AL-Bassam/ResourceLens/releases/tag/{tag}" : html;
        return "{\"tag_name\":" + JsonSerializer.Serialize(tag) + ",\"draft\":" + (draft ? "true" : "false") + ",\"prerelease\":" + (pre ? "true" : "false")
            + (html is null ? "" : ",\"html_url\":" + JsonSerializer.Serialize(html)) + ",\"body\":\"notes\"" + extra + "}";
    }

    static UpdateResult ParseUpd(string json, string current) => UpdateChecker.Parse(Encoding.UTF8.GetBytes(json), Version.Parse(current));

    /// <summary>A handler that records the request it gets and answers with a made-up reply.</summary>
    sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public readonly List<HttpRequestMessage> Seen = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen.Add(request);
            return Task.FromResult(reply(request));
        }
    }

    sealed class CountingStream(long length) : Stream
    {
        public long Read_ { get; private set; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            int n = (int)Math.Min(count, length - Read_);
            for (int i = 0; i < n; i++) buffer[offset + i] = (byte)'a';
            Read_ = Read_ + n;
            return n;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => Read_; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    static bool CheckUpdate(StringBuilder sb)
    {
        var c = new Checks(sb, "update");

        try
        {
            // ---- reading the answer: newer, same, older, and the tags that must compare as numbers
            c.That("newer", ParseUpd(ReleaseJson("v1.7.0"), "1.6.0").Status == UpdateStatus.Newer);
            c.That("same", ParseUpd(ReleaseJson("v1.6.0"), "1.6.0").Status == UpdateStatus.Same);
            c.That("older", ParseUpd(ReleaseJson("v1.5.0"), "1.6.0").Status == UpdateStatus.Older);
            c.That("v1.10.0 is newer than 1.9.0 (numbers, not text)", ParseUpd(ReleaseJson("v1.10.0"), "1.9.0").Status == UpdateStatus.Newer);
            c.That("v1.9.0 is older than 1.10.0", ParseUpd(ReleaseJson("v1.9.0"), "1.10.0").Status == UpdateStatus.Older);
            c.That("v2.0.0 newer than 1.99.99", ParseUpd(ReleaseJson("v2.0.0"), "1.99.99").Status == UpdateStatus.Newer);
            c.That("a patch release: v1.6.1 newer than 1.6.0", ParseUpd(ReleaseJson("v1.6.1"), "1.6.0").Status == UpdateStatus.Newer);
            c.That("a tag without the v", ParseUpd(ReleaseJson("1.7.0"), "1.6.0") is { Status: UpdateStatus.Newer, Version: "1.7.0" });
            var nr = ParseUpd(ReleaseJson("v1.7.0"), "1.6.0");
            c.That("a newer answer carries its tag, version and release page", nr is { Tag: "v1.7.0", Version: "1.7.0", Url: "https://github.com/AL-Bassam/ResourceLens/releases/tag/v1.7.0" }, nr.ToString());
            c.That("prerelease: never offered", ParseUpd(ReleaseJson("v1.7.0", pre: true), "1.6.0").Status == UpdateStatus.Ignored);
            c.That("draft: never offered", ParseUpd(ReleaseJson("v1.7.0", draft: true), "1.6.0").Status == UpdateStatus.Ignored);
            foreach (string tag in new[] { "v1.7.0-rc1", "v1.7.0-beta", "v1.7", "v1", "1.7.0.1", "latest", "", "v1.7.0 ", "V1.7.0", "v1.7.0+build", "v-1.7.0", "v1.7.x", "v100000.0.0", "v1.7.0\n" })
                c.That($"tag '{tag.Replace("\n", "\\n")}' is not a plain version", ParseUpd(ReleaseJson(tag), "1.6.0").Status == UpdateStatus.Ignored);

            // ---- malformed answers
            foreach (string bad in new[] { "", "{", "[]", "null", "42", "\"v1.7.0\"", "{}", "{\"tag_name\":1}", "{\"tag_name\":null}", "{\"name\":\"v1.7.0\"}", "not json", "<html>rate limited</html>",
                "{\"tag_name\":\"v1.7.0\",\"x\":" + new string('[', 200) + new string(']', 200) + "}" })
                c.That($"malformed '{(bad.Length > 24 ? bad[..24] + "…" : bad)}'", ParseUpd(bad, "1.6.0").Status == UpdateStatus.Malformed);
            c.That("a JSON body past the size cap is refused", ParseUpd(ReleaseJson("v1.7.0", extra: ",\"pad\":\"" + new string('x', UpdateChecker.MaxBody) + "\""), "1.6.0").Status == UpdateStatus.Malformed);
            c.That("a body just under the cap is read", ParseUpd(ReleaseJson("v1.7.0", extra: ",\"pad\":\"" + new string('x', UpdateChecker.MaxBody - 400) + "\""), "1.6.0").Status == UpdateStatus.Newer);

            // ---- which address may be opened
            const string good = "https://github.com/AL-Bassam/ResourceLens/releases/tag/v1.7.0";
            string built = "https://github.com/AL-Bassam/ResourceLens/releases/tag/v1.7.0";
            c.That("html_url on the project's release pages is used", UpdateChecker.SafeReleaseUrl(good, "v1.7.0") == good);
            c.That("a release page of another tag in the same project is kept", UpdateChecker.SafeReleaseUrl("https://github.com/AL-Bassam/ResourceLens/releases/", "v1.7.0") == "https://github.com/AL-Bassam/ResourceLens/releases/");
            foreach (var (what, url) in new (string, string?)[]
            {
                ("another host", "https://evil.example/AL-Bassam/ResourceLens/releases/tag/v1.7.0"),
                ("a look-alike host", "https://github.com.evil.example/AL-Bassam/ResourceLens/releases/tag/v1.7.0"),
                ("another account", "https://github.com/someone-else/ResourceLens/releases/tag/v1.7.0"),
                ("another repository", "https://github.com/AL-Bassam/Other/releases/tag/v1.7.0"),
                ("http, not https", "http://github.com/AL-Bassam/ResourceLens/releases/tag/v1.7.0"),
                ("a user name", "https://user@github.com/AL-Bassam/ResourceLens/releases/tag/v1.7.0"),
                ("another port", "https://github.com:8443/AL-Bassam/ResourceLens/releases/tag/v1.7.0"),
                ("a different case in the path", "https://github.com/al-bassam/resourcelens/releases/tag/v1.7.0"),
                ("dot segments leaving the folder", "https://github.com/AL-Bassam/ResourceLens/releases/../../../evil/x"),
                ("a query", "https://github.com/AL-Bassam/ResourceLens/releases/tag/v1.7.0?next=https://evil.example"),
                ("a fragment", "https://github.com/AL-Bassam/ResourceLens/releases/tag/v1.7.0#x"),
                ("a backslash", "https://github.com/AL-Bassam/ResourceLens/releases/tag\\v1.7.0"),
                ("a space", "https://github.com/AL-Bassam/ResourceLens/releases/tag/v1 .7.0"),
                ("a control character", "https://github.com/AL-Bassam/ResourceLens/releases/tag/v1.7.0\u0001"),
                ("an unprintable character", "https://github.com/AL-Bassam/ResourceLens/releases/tag/v1.7.0\u00e9"),
                ("a file address", "file:///C:/Windows/System32/calc.exe"),
                ("a script address", "javascript:alert(1)"),
                ("a very long address", "https://github.com/AL-Bassam/ResourceLens/releases/tag/" + new string('a', 400)),
                ("nothing", null),
                ("an empty string", ""),
            })
                c.That($"html_url with {what} is replaced by the built page", UpdateChecker.SafeReleaseUrl(url, "v1.7.0") == built, UpdateChecker.SafeReleaseUrl(url, "v1.7.0"));
            var evilHost = ParseUpd(ReleaseJson("v1.7.0", html: "https://evil.example/x"), "1.6.0");
            c.That("a wrong html_url host in the answer gives the built page", evilHost.Status == UpdateStatus.Newer && evilHost.Url == built, evilHost.Url);
            var noUrl = ParseUpd("{\"tag_name\":\"v1.7.0\",\"html_url\":42}", "1.6.0");
            c.That("a non-text html_url gives the built page", noUrl.Status == UpdateStatus.Newer && noUrl.Url == built);
            c.That("only a release page counts as one", UpdateChecker.IsReleasePage(good) && !UpdateChecker.IsReleasePage("https://github.com/AL-Bassam/ResourceLens") && !UpdateChecker.IsReleasePage("file:///C:/x.exe") && !UpdateChecker.IsReleasePage(null) && !UpdateChecker.IsReleasePage("https://github.com/AL-Bassam/ResourceLens/releases/download/v1.7.0/ResourceLens-Setup.exe?x=1"));
            c.That("opening anything else is refused without starting a program", !UpdateChecker.OpenReleasePage("https://evil.example/") && !UpdateChecker.OpenReleasePage("C:\\Windows\\System32\\calc.exe") && !UpdateChecker.OpenReleasePage(null));
            c.That("the API address is the one allowed address", UpdateChecker.IsAllowedApiUrl(new Uri(UpdateChecker.ApiUrl)) && !UpdateChecker.IsAllowedApiUrl(new Uri("http://api.github.com/x"))
                && !UpdateChecker.IsAllowedApiUrl(new Uri("https://api.github.com.evil.example/")) && !UpdateChecker.IsAllowedApiUrl(new Uri("https://github.com/x")) && !UpdateChecker.IsAllowedApiUrl(new Uri("https://api.github.com:444/x"))
                && !UpdateChecker.IsAllowedApiUrl(new Uri("https://u@api.github.com/x")) && !UpdateChecker.IsAllowedApiUrl(null));

            // ---- the running version, and the agent string
            c.That("the running version reads 1.6.0 / 1.6.0.0 / 1.6.0+hash", UpdateChecker.ParseVersionLoose("1.6.0") == new Version(1, 6, 0) && UpdateChecker.ParseVersionLoose("1.6.0.0") == new Version(1, 6, 0)
                && UpdateChecker.ParseVersionLoose("1.6.0+abc") == new Version(1, 6, 0) && UpdateChecker.ParseVersionLoose("x") is null && UpdateChecker.ParseVersionLoose(null) is null);
            c.That("the User-Agent is only ResourceLens/<version>", System.Text.RegularExpressions.Regex.IsMatch(UpdateChecker.UserAgent, @"^ResourceLens/\d+\.\d+\.\d+$"), UpdateChecker.UserAgent);

            // ---- what a request looks like (a handler that only looks at it)
            var fake = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ReleaseJson("v1.7.0")) });
            var reply = UpdateChecker.CreateSender(fake)(new Uri(UpdateChecker.ApiUrl), CancellationToken.None).GetAwaiter().GetResult();
            var req = fake.Seen.FirstOrDefault();
            var names = req is null ? new List<string>() : req.Headers.Select(h => h.Key).OrderBy(x => x).ToList();
            c.That("one GET to the API address", fake.Seen.Count == 1 && req!.Method == HttpMethod.Get && req.RequestUri!.AbsoluteUri == UpdateChecker.ApiUrl && reply.Status == 200 && reply.Body is { Length: > 0 });
            c.That("it has no body", req is { Content: null });
            c.That("its headers are the generic User-Agent and Accept, nothing else", string.Join(",", names) == "Accept,User-Agent" && req!.Headers.UserAgent.ToString() == UpdateChecker.UserAgent, string.Join(",", names));
            c.That("no cookie and no credentials are sent", req is not null && !req.Headers.Contains("Cookie") && !req.Headers.Contains("Authorization") && req.Headers.Authorization is null);
            var redirectSeen = UpdateChecker.CreateSender(new FakeHandler(_ => { var r = new HttpResponseMessage(HttpStatusCode.Found); r.Headers.Location = new Uri("https://evil.example/"); return r; }))(new Uri(UpdateChecker.ApiUrl), CancellationToken.None).GetAwaiter().GetResult();
            c.That("a redirect is reported with its target, not followed by the sender", redirectSeen.Status == 302 && redirectSeen.Location == "https://evil.example/" && redirectSeen.Body is null);
            var tooBig = UpdateChecker.CreateSender(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new CountingStream(10L * UpdateChecker.MaxBody)) }))(new Uri(UpdateChecker.ApiUrl), CancellationToken.None).GetAwaiter().GetResult();
            c.That("an answer without a declared length is cut off at the cap", tooBig.Status == 200 && tooBig.Body is null);
            var tooBig2 = UpdateChecker.CreateSender(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[UpdateChecker.MaxBody + 1]) }))(new Uri(UpdateChecker.ApiUrl), CancellationToken.None).GetAwaiter().GetResult();
            c.That("an answer declared larger than the cap is refused", tooBig2.Status == 200 && tooBig2.Body is null);
            var cs = new CountingStream(long.MaxValue);
            var capped = UpdateChecker.ReadCappedAsync(cs, 1000, CancellationToken.None).GetAwaiter().GetResult();
            c.That("reading stops one byte past the cap", capped is null && cs.Read_ == 1001, cs.Read_.ToString());
            c.That("a body of exactly the cap is kept", UpdateChecker.ReadCappedAsync(new CountingStream(1000), 1000, CancellationToken.None).GetAwaiter().GetResult() is { Length: 1000 });
            var notFound = UpdateChecker.CreateSender(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)))(new Uri(UpdateChecker.ApiUrl), CancellationToken.None).GetAwaiter().GetResult();
            c.That("an error status has no body", notFound.Status == 404 && notFound.Body is null);

            // ---- every way a request can fail is silent and gives no answer
            int calls = 0;
            HttpSender Make(Func<Uri, int, HttpReply> f) => (u, _) => Task.FromResult(f(u, ++calls));
            byte[] ok = Encoding.UTF8.GetBytes(ReleaseJson("v1.7.0"));
            calls = 0; c.That("a 200 gives the body, one request", UpdateChecker.FetchAsync(Make((_, _) => new HttpReply(200, ok))).GetAwaiter().GetResult() is { Length: > 0 } && calls == 1);
            foreach (int status in new[] { 0, 204, 304, 403, 404, 429, 500, 503 })
            {
                calls = 0;
                c.That($"status {status} gives no answer, one request", UpdateChecker.FetchAsync(Make((_, _) => new HttpReply(status, ok))).GetAwaiter().GetResult() is null && calls == 1);
            }
            calls = 0; c.That("a 200 without a body gives no answer", UpdateChecker.FetchAsync(Make((_, _) => new HttpReply(200, null))).GetAwaiter().GetResult() is null);
            calls = 0; c.That("a 200 with an oversize body gives no answer", UpdateChecker.FetchAsync(Make((_, _) => new HttpReply(200, new byte[UpdateChecker.MaxBody + 1]))).GetAwaiter().GetResult() is null);
            calls = 0;
            c.That("a redirect to the same host is followed once", UpdateChecker.FetchAsync(Make((u, n) => n == 1 ? new HttpReply(301, null, "https://api.github.com/repositories/1/releases/latest") : new HttpReply(200, ok))).GetAwaiter().GetResult() is { Length: > 0 } && calls == 2);
            calls = 0;
            c.That("a relative redirect on the same host is followed", UpdateChecker.FetchAsync(Make((u, n) => n == 1 ? new HttpReply(307, null, "/repositories/1/releases/latest") : new HttpReply(200, ok))).GetAwaiter().GetResult() is { Length: > 0 } && calls == 2);
            foreach (string target in new[] { "https://evil.example/", "http://api.github.com/x", "https://api.github.com.evil.example/x", "https://github.com/AL-Bassam/ResourceLens/releases/latest", "https://api.github.com:8443/x", "https://u:p@api.github.com/x", "ftp://api.github.com/x", "//evil.example/x" })
            {
                calls = 0;
                c.That($"a redirect to {target} is not followed", UpdateChecker.FetchAsync(Make((_, _) => new HttpReply(302, null, target))).GetAwaiter().GetResult() is null && calls == 1, $"{calls} requests");
            }
            calls = 0; c.That("a redirect loop stops after the allowed hops", UpdateChecker.FetchAsync(Make((_, _) => new HttpReply(302, null, "https://api.github.com/loop"))).GetAwaiter().GetResult() is null && calls == UpdateChecker.MaxRedirects + 1, $"{calls} requests");
            c.That("a sender that throws gives no answer", UpdateChecker.FetchAsync((_, _) => throw new HttpRequestException("no network")).GetAwaiter().GetResult() is null);
            int oldTimeout = UpdateChecker.TimeoutMs;
            try
            {
                UpdateChecker.TimeoutMs = 250;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var hung = UpdateChecker.FetchAsync(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return new HttpReply(200, ok); }).GetAwaiter().GetResult();
                c.That("a request that never answers is cut off by the timeout", hung is null && watch.ElapsedMilliseconds < 5000, $"{watch.ElapsedMilliseconds} ms");
            }
            finally { UpdateChecker.TimeoutMs = oldTimeout; }

            // ---- when a check is made: never with the switch off, never before it is due
            long T0 = 1_800_000_000_000L, Day = 86_400_000L;
            var off = new AppSettings();
            c.That("the switch is off by default", !off.UpdateCheck && off.UpdateLastCheck == 0 && off.UpdateNotifiedTag == "");
            c.That("a settings file from before phase 8 loads with it off", !JsonSerializer.Deserialize<AppSettings>("{\"language\":\"en\",\"mcpEnabled\":true}")!.UpdateCheck);
            c.That("not due while off", !UpdateChecker.Due(off, T0));
            var on = new AppSettings { UpdateCheck = true };
            c.That("due when never checked", UpdateChecker.Due(on, T0));
            on.UpdateLastCheck = T0;
            c.That("not due an hour later", !UpdateChecker.Due(on, T0 + 3_600_000));
            c.That("not due 6 days 23 hours later", !UpdateChecker.Due(on, T0 + 7 * Day - 3_600_000));
            c.That("due after 7 days", UpdateChecker.Due(on, T0 + 7 * Day));
            c.That("due when the last time is in the future (clock set back)", UpdateChecker.Due(on, T0 - 10 * Day));
            c.That("not due when the last time is a few minutes ahead", !UpdateChecker.Due(on, T0 - 300_000));

            int sentBefore = UpdateChecker.Sent;
            int fakeCalls = 0;
            HttpSender counting = (_, _) => { Interlocked.Increment(ref fakeCalls); return Task.FromResult(new HttpReply(200, ok)); };
            long clock = T0;
            var live = new AppSettings(); // off
            int saves = 0;
            var notices = new List<UpdateResult>();
            var svc = new UpdateService(() => live, _ => saves++, () => clock, counting, notices.Add, new Version(1, 6, 0));
            var r1 = svc.RunAsync(false).GetAwaiter().GetResult();
            var r2 = svc.RunAsync(true).GetAwaiter().GetResult();
            c.That("switch off: no request, scheduled or by hand", fakeCalls == 0 && UpdateChecker.Sent == sentBefore && r1.Status == UpdateStatus.Off && r2.Status == UpdateStatus.Off && live.UpdateLastCheck == 0 && saves == 0, $"{fakeCalls} calls");
            live.UpdateCheck = true;
            var r3 = svc.RunAsync(false).GetAwaiter().GetResult();
            c.That("switched on and never checked: one request, noted before asking", fakeCalls == 1 && live.UpdateLastCheck == T0 && r3.Status == UpdateStatus.Newer, $"{fakeCalls} calls");
            c.That("a newer release is announced once, with its tag", notices.Count == 1 && notices[0].Tag == "v1.7.0" && live.UpdateNotifiedTag == "v1.7.0");
            clock = T0 + 3_600_000;
            svc.RunAsync(false).GetAwaiter().GetResult();
            c.That("an hour later: nothing is asked", fakeCalls == 1);
            clock = T0 + 7 * Day - 1;
            svc.RunAsync(false).GetAwaiter().GetResult();
            c.That("just before 7 days: nothing is asked", fakeCalls == 1);
            clock = T0 + 7 * Day;
            svc.RunAsync(false).GetAwaiter().GetResult();
            c.That("at 7 days: one more request", fakeCalls == 2 && live.UpdateLastCheck == T0 + 7 * Day);
            c.That("the same release is not announced again", notices.Count == 1);
            clock += 10_000;
            svc.RunAsync(true).GetAwaiter().GetResult();
            c.That("a manual check right after an attempt is held back", fakeCalls == 2);
            clock += UpdateChecker.ManualGapMs + 1;
            var manual = svc.RunAsync(true).GetAwaiter().GetResult();
            c.That("a manual check later asks once, reports, and does not raise a tray notice", fakeCalls == 3 && manual.Status == UpdateStatus.Newer && notices.Count == 1);
            live.UpdateCheck = false;
            int before = fakeCalls;
            clock += 30 * Day;
            svc.RunAsync(false).GetAwaiter().GetResult(); svc.RunAsync(true).GetAwaiter().GetResult();
            c.That("switched off again: nothing is asked even long overdue", fakeCalls == before);

            // a failing answer still counts as an attempt: no retry loop
            int failCalls = 0;
            var live2 = new AppSettings { UpdateCheck = true };
            var failing = new UpdateService(() => live2, _ => { }, () => clock, (_, _) => { failCalls++; return Task.FromResult(new HttpReply(503)); }, null, new Version(1, 6, 0));
            var f1 = failing.RunAsync(false).GetAwaiter().GetResult();
            clock += 60_000;
            failing.RunAsync(false).GetAwaiter().GetResult();
            c.That("a failed check is reported as failed and is not retried within the week", f1.Status == UpdateStatus.Failed && failCalls == 1 && live2.UpdateLastCheck != 0, $"{failCalls} calls");
            int throwCalls = 0;
            var live3 = new AppSettings { UpdateCheck = true };
            var throwing = new UpdateService(() => live3, _ => throw new IOException("disk full"), () => clock, (_, _) => { throwCalls++; throw new HttpRequestException("down"); }, null, new Version(1, 6, 0));
            c.That("a save that fails and a sender that throws do not escape", throwing.RunAsync(false).GetAwaiter().GetResult().Status == UpdateStatus.Failed && throwCalls == 1);
            var sameVer = new UpdateService(() => new AppSettings { UpdateCheck = true }, _ => { }, () => clock, counting, notices.Add, new Version(1, 7, 0));
            int noticesBefore = notices.Count;
            c.That("the same version is not announced", sameVer.RunAsync(false).GetAwaiter().GetResult().Status == UpdateStatus.Same && notices.Count == noticesBefore);

            // ---- the settings
            var junk = new AppSettings { UpdateNotifiedTag = "<script>alert(1)</script>", UpdateLastCheck = -5 };
            junk.Normalize();
            c.That("a damaged notice tag and a negative time are cleaned", junk.UpdateNotifiedTag == "" && junk.UpdateLastCheck == 0);
            var okTag = new AppSettings { UpdateNotifiedTag = "v1.7.0" };
            okTag.Normalize();
            c.That("a real tag is kept", okTag.UpdateNotifiedTag == "v1.7.0");
            var page = new AppSettings { UpdateCheck = true, UpdateLastCheck = 5, UpdateNotifiedTag = "v9.9.9" };
            var cur = new AppSettings { UpdateLastCheck = 777, UpdateNotifiedTag = "v1.7.0" };
            page.KeepUpdateOwned(cur);
            c.That("the settings page cannot change the last-check time or the announced tag, only the switch", page.UpdateCheck && page.UpdateLastCheck == 777 && page.UpdateNotifiedTag == "v1.7.0");
            c.That("the notice setting round-trips through JSON", JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(new AppSettings { UpdateCheck = true, UpdateLastCheck = 12 }))! is { UpdateCheck: true, UpdateLastCheck: 12 });

            // ---- ARM64: AMD ADL (an x64 driver library) is never loaded by an ARM process
            c.That("ADL is off on ARM64 and ARM, on for x64 and x86", !Sensors.Adl.SupportedOn(Architecture.Arm64) && !Sensors.Adl.SupportedOn(Architecture.Arm) && Sensors.Adl.SupportedOn(Architecture.X64) && Sensors.Adl.SupportedOn(Architecture.X86));
            c.That("ADL follows this process's architecture", Sensors.Adl.Supported == (RuntimeInformation.ProcessArchitecture is not (Architecture.Arm64 or Architecture.Arm)));

        }
        catch (Exception ex) { c.That("no exception", false, ex.ToString()); }
        return c.Done("no real request made (test senders only); the live path is checked by hand, see PROGRESS.md");
    }
}
