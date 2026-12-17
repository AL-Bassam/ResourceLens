using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ResourceLens;

/// <summary>What one look at GitHub's "latest release" answer came to.</summary>
internal enum UpdateStatus
{
    /// <summary>The switch is off (or the answer was never asked for): nothing was requested.</summary>
    Off,
    /// <summary>A release newer than the running version exists.</summary>
    Newer,
    /// <summary>The latest release is the running version.</summary>
    Same,
    /// <summary>The latest release is older than the running version (a development or pre-release build).</summary>
    Older,
    /// <summary>The answer is a draft, a pre-release, or has a tag that is not a plain version: not offered.</summary>
    Ignored,
    /// <summary>The answer is not the JSON this code expects.</summary>
    Malformed,
    /// <summary>No usable answer: no connection, a refusal, a redirect elsewhere, a timeout, an answer that is too large.</summary>
    Failed,
}

/// <summary>The outcome of a check. <see cref="Url"/> is set only for <see cref="UpdateStatus.Newer"/> and is always a release page on github.com.</summary>
internal sealed record UpdateResult(UpdateStatus Status, string Tag = "", string Version = "", string Url = "");

/// <summary>One HTTP answer, reduced to what the checker looks at.</summary>
internal readonly record struct HttpReply(int Status, byte[]? Body = null, string? Location = null);

/// <summary>Sends one GET and returns the answer. The real one is <see cref="UpdateChecker.CreateSender"/>; tests pass their own.</summary>
internal delegate Task<HttpReply> HttpSender(Uri url, CancellationToken ct);

/// <summary>
/// The optional update notice (phase 8, user decision s2: notify only). With <see cref="AppSettings.UpdateCheck"/> on, and
/// at most once every seven days, asks GitHub for the latest release of this project and compares its tag with the running
/// version. It never downloads or runs anything; the only thing it can do about a newer release is open that release's page
/// in the browser, and only after the user clicks.
///
/// Limits (RULES.md 6.7): one host (api.github.com, HTTPS) and no redirect to any other; no cookies, no credentials, no
/// request body; a generic User-Agent "ResourceLens/&lt;version&gt;" and an Accept header, nothing else of ours; a short
/// timeout; an answer larger than <see cref="MaxBody"/> is refused; every failure is silent (errors.log only).
/// </summary>
internal static class UpdateChecker
{
    public const string ApiUrl = "https://api.github.com/repos/AL-Bassam/ResourceLens/releases/latest";
    public const string ApiHost = "api.github.com";
    /// <summary>The only place a release page may be opened from.</summary>
    public const string ReleasePrefix = "https://github.com/AL-Bassam/ResourceLens/releases/";
    /// <summary>Larger answers are refused (a normal one is a few kilobytes).</summary>
    public const int MaxBody = 256 * 1024;
    /// <summary>The whole request (connect, send, read) is cancelled after this long. A field only so a test can shorten it.</summary>
    internal static int TimeoutMs = 10_000;
    public const int MaxRedirects = 2;
    public const long IntervalMs = 7L * 24 * 3600 * 1000;
    /// <summary>The "Check now" button asks again no sooner than this after the last attempt.</summary>
    public const long ManualGapMs = 30_000;

    /// <summary>How many requests this process handed to a sender (the real network or a test's). A test reads it to prove "nothing was requested".</summary>
    public static int Sent => _sent;
    static int _sent;

    /// <summary>The program's own version, three numbers ("1.6.0").</summary>
    public static Version Current => ParseVersionLoose(Application.ProductVersion) ?? new Version(0, 0, 0);

    public static string UserAgent => $"ResourceLens/{Current.Major}.{Current.Minor}.{Current.Build}";

    static readonly Regex TagRx = new(@"^v?(\d{1,5})\.(\d{1,5})\.(\d{1,5})\z", RegexOptions.CultureInvariant);

    /// <summary>"v1.7.0" or "1.7.0": three plain numbers. Pre-release tags ("v1.7.0-rc1"), four-part and any other form are not versions here.</summary>
    public static bool TryParseTag(string? tag, out Version version)
    {
        version = new Version(0, 0, 0);
        if (tag is not { Length: > 0 and <= 20 }) return false;
        var m = TagRx.Match(tag);
        if (!m.Success) return false;
        version = new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value));
        return true;
    }

    public static bool IsValidTag(string? tag) => TryParseTag(tag, out _);

    /// <summary>The running version from "1.6.0", "1.6.0.0" or "1.6.0+abcdef": the first three numbers.</summary>
    internal static Version? ParseVersionLoose(string? text)
    {
        if (text is null) return null;
        var m = Regex.Match(text, @"^\s*(\d{1,5})\.(\d{1,5})\.(\d{1,5})");
        return m.Success ? new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)) : null;
    }

    // ---------------- reading the answer ----------------

    /// <summary>
    /// What the "latest release" JSON says, compared with <paramref name="current"/>. Drafts and pre-releases are never
    /// offered; the tag must be a plain version. For a newer release the URL is the answer's <c>html_url</c> only if it
    /// is a release page of this project on github.com, otherwise one built here from the validated tag.
    /// </summary>
    public static UpdateResult Parse(ReadOnlySpan<byte> json, Version current)
    {
        if (json.IsEmpty || json.Length > MaxBody) return new UpdateResult(UpdateStatus.Malformed);
        try
        {
            using var doc = JsonDocument.Parse(json.ToArray(), new JsonDocumentOptions { MaxDepth = 16 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new UpdateResult(UpdateStatus.Malformed);
            if (!root.TryGetProperty("tag_name", out var tagEl) || tagEl.ValueKind != JsonValueKind.String) return new UpdateResult(UpdateStatus.Malformed);
            if (IsTrue(root, "draft") || IsTrue(root, "prerelease")) return new UpdateResult(UpdateStatus.Ignored);
            string tag = tagEl.GetString()!;
            if (!TryParseTag(tag, out var v)) return new UpdateResult(UpdateStatus.Ignored);
            string text = $"{v.Major}.{v.Minor}.{v.Build}";
            int cmp = v.CompareTo(current);
            if (cmp < 0) return new UpdateResult(UpdateStatus.Older, tag, text);
            if (cmp == 0) return new UpdateResult(UpdateStatus.Same, tag, text);
            string? html = root.TryGetProperty("html_url", out var h) && h.ValueKind == JsonValueKind.String ? h.GetString() : null;
            return new UpdateResult(UpdateStatus.Newer, tag, text, SafeReleaseUrl(html, tag));
        }
        catch (JsonException) { return new UpdateResult(UpdateStatus.Malformed); }
    }

    static bool IsTrue(JsonElement o, string name) => o.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.True;

    /// <summary>
    /// The page to open: <paramref name="html"/> when it starts exactly with <see cref="ReleasePrefix"/> (and stays there once
    /// the URL is normalised: no <c>..</c>, no user name, no other port), otherwise the tag's own page built here.
    /// </summary>
    public static string SafeReleaseUrl(string? html, string validTag)
    {
        if (html is { Length: > 0 and <= 300 } && html.StartsWith(ReleasePrefix, StringComparison.Ordinal)
            && html.All(c => c > ' ' && c < '\u007f' && c != '\\')
            && Uri.TryCreate(html, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.IsDefaultPort && u.UserInfo.Length == 0
            && string.Equals(u.Host, "github.com", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(u.Query) && string.IsNullOrEmpty(u.Fragment)
            && u.AbsoluteUri.StartsWith(ReleasePrefix, StringComparison.Ordinal))
            return u.AbsoluteUri;
        return ReleasePrefix + "tag/" + validTag;
    }

    /// <summary>True for a release page of this project on github.com: the only kind of address <see cref="OpenReleasePage"/> opens.</summary>
    public static bool IsReleasePage(string? url) =>
        url is { Length: > 0 and <= 300 } && SafeReleaseUrl(url, "v0.0.0") == url && url.StartsWith(ReleasePrefix, StringComparison.Ordinal);

    // ---------------- asking ----------------

    /// <summary>The API address, and nothing else: https, api.github.com, the default port, no user name.</summary>
    public static bool IsAllowedApiUrl(Uri? u) =>
        u is { IsAbsoluteUri: true } && u.Scheme == Uri.UriSchemeHttps && u.IsDefaultPort && u.UserInfo.Length == 0
        && string.Equals(u.Host, ApiHost, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// One look at GitHub. Follows at most <see cref="MaxRedirects"/> redirects, each only to the same host over HTTPS; any other
    /// answer than a 200 with a body is "no answer" (null). Never throws.
    /// </summary>
    public static async Task<byte[]?> FetchAsync(HttpSender send, CancellationToken ct = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeoutMs);
            var url = new Uri(ApiUrl);
            for (int hop = 0; hop <= MaxRedirects; hop++)
            {
                Interlocked.Increment(ref _sent);
                var reply = await send(url, cts.Token).ConfigureAwait(false);
                if (reply.Status == 200) return reply.Body is { Length: > 0 and <= MaxBody } body ? body : null;
                if (reply.Status is 301 or 302 or 307 or 308 && reply.Location is { Length: > 0 and <= 500 } loc
                    && Uri.TryCreate(url, loc, out var next) && IsAllowedApiUrl(next))
                {
                    url = next;
                    continue;
                }
                return null;
            }
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Log.Write("update check: no answer (" + ex.GetType().Name + ")");
            return null;
        }
    }

    /// <summary>
    /// The real sender: a fresh <see cref="HttpClient"/> per request with no redirect following, no cookies, no credentials, no
    /// automatic decompression, the system proxy (as a browser would use), a header-size limit, and the body read up to
    /// <see cref="MaxBody"/> bytes. <paramref name="handler"/> lets a test look at the request instead of sending it.
    /// </summary>
    public static HttpSender CreateSender(HttpMessageHandler? handler = null) => async (url, ct) =>
    {
        using var client = handler is null ? new HttpClient(NewHandler(), true) : new HttpClient(handler, false);
        client.Timeout = TimeSpan.FromMilliseconds(TimeoutMs + 5000); // the token's own timeout is the shorter one
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("ResourceLens", $"{Current.Major}.{Current.Minor}.{Current.Build}"));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        int status = (int)resp.StatusCode;
        if (status is >= 300 and < 400) return new HttpReply(status, null, resp.Headers.Location?.OriginalString);
        if (status != 200) return new HttpReply(status);
        if (resp.Content.Headers.ContentLength is long n && n > MaxBody) return new HttpReply(200, null);
        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        return new HttpReply(200, await ReadCappedAsync(stream, MaxBody, ct).ConfigureAwait(false));
    };

    static HttpMessageHandler NewHandler() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.None,
        MaxResponseHeadersLength = 16, // kilobytes
        ConnectTimeout = TimeSpan.FromSeconds(5),
        PooledConnectionLifetime = TimeSpan.FromSeconds(30),
    };

    /// <summary>The whole stream if it holds at most <paramref name="cap"/> bytes, otherwise null (read no further than cap + 1).</summary>
    public static async Task<byte[]?> ReadCappedAsync(Stream s, int cap, CancellationToken ct)
    {
        var ms = new MemoryStream();
        var buf = new byte[8192];
        while (true)
        {
            int n = await s.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, cap + 1L - ms.Length)), ct).ConfigureAwait(false);
            if (n <= 0) return ms.ToArray();
            ms.Write(buf, 0, n);
            if (ms.Length > cap) return null;
        }
    }

    /// <summary>
    /// The sender the program uses. A run on a test data folder (RESOURCELENS_DATADIR: `--check`, `--selftest`, a developer's
    /// experiments) reaches the network only when RESOURCELENS_UPDATE_LIVE=1 says so, so no test run asks GitHub by accident.
    /// </summary>
    public static HttpSender DefaultSender { get; set; } =
        AppSettings.IsTestDataDir && Environment.GetEnvironmentVariable("RESOURCELENS_UPDATE_LIVE") != "1"
            ? (_, _) => Task.FromResult(new HttpReply(0))
            : CreateSender();

    // ---------------- acting on it ----------------

    /// <summary>Whether a scheduled check is due: never made, or seven days ago. A last-check time in the future (a clock set back) counts as due.</summary>
    public static bool Due(AppSettings s, long nowMs) =>
        s.UpdateCheck && (s.UpdateLastCheck <= 0 || nowMs - s.UpdateLastCheck >= IntervalMs || s.UpdateLastCheck > nowMs + 86_400_000L);

    /// <summary>Opens a release page of this project in the default browser (the shell's default; a normal browser window, nothing is run). Anything else is refused.</summary>
    public static bool OpenReleasePage(string? url)
    {
        if (!IsReleasePage(url)) return false;
        try { Process.Start(new ProcessStartInfo(url!) { UseShellExecute = true }); return true; }
        catch (Exception ex) { Log.Write("update open", ex); return false; }
    }
}

/// <summary>
/// Runs the checks for one app: when one is due, what the last one found, and who is told. Only ever asks while
/// <see cref="AppSettings.UpdateCheck"/> is on; with it off nothing is requested, whatever calls it.
/// </summary>
internal sealed class UpdateService(Func<AppSettings> settings, Action<AppSettings> save, Func<long> now, HttpSender send, Action<UpdateResult>? notify = null, Version? current = null)
{
    readonly Version _current = current ?? UpdateChecker.Current;
    int _busy;
    long _lastAttempt;
    UpdateResult? _last;

    public UpdateResult? Last => _last;
    public bool Busy => Volatile.Read(ref _busy) != 0;

    /// <summary>
    /// A scheduled check (<paramref name="manual"/> false): only if the switch is on and one is due. A manual one ("Check now"):
    /// if the switch is on and the last attempt was at least <see cref="UpdateChecker.ManualGapMs"/> ago. Returns what is known afterwards.
    /// </summary>
    public async Task<UpdateResult> RunAsync(bool manual)
    {
        var s = settings();
        long t = now();
        if (!s.UpdateCheck) return new UpdateResult(UpdateStatus.Off);
        if (!manual && !UpdateChecker.Due(s, t)) return _last ?? new UpdateResult(UpdateStatus.Off);
        if (manual && _lastAttempt > 0 && t - _lastAttempt < UpdateChecker.ManualGapMs && t >= _lastAttempt) return _last ?? new UpdateResult(UpdateStatus.Off);
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return _last ?? new UpdateResult(UpdateStatus.Off);
        try
        {
            // Noted before asking: a crash or a failure never turns into a retry loop; the next scheduled try is in seven days.
            _lastAttempt = t;
            s.UpdateLastCheck = t;
            try { save(s); } catch (Exception ex) { Log.Write("update check: saving the time", ex); }

            var body = await UpdateChecker.FetchAsync(send).ConfigureAwait(false);
            var result = body is null ? new UpdateResult(UpdateStatus.Failed) : UpdateChecker.Parse(body, _current);
            if (result.Status is UpdateStatus.Failed or UpdateStatus.Malformed) Log.Write("update check: " + result.Status);
            _last = result;
            if (!manual && result.Status == UpdateStatus.Newer && notify is not null && settings().UpdateNotifiedTag != result.Tag)
            {
                var cur = settings();
                cur.UpdateNotifiedTag = result.Tag;
                try { save(cur); } catch (Exception ex) { Log.Write("update check: saving the notice", ex); }
                try { notify(result); } catch (Exception ex) { Log.Write("update check: notice", ex); }
            }
            return result;
        }
        finally { Volatile.Write(ref _busy, 0); }
    }
}
