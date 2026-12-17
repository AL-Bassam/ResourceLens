namespace ResourceLens;

/// <summary>
/// The optional update notice (phase 8) in the tray app: a timer that looks whether a check is due, and the tray balloon
/// shown once per new release. Everything that decides whether a request is made is in <see cref="UpdateService"/> and
/// <see cref="UpdateChecker"/>; with the switch off the timer only reads a setting.
/// </summary>
internal sealed partial class TrayApp
{
    UpdateService? _updates;
    System.Windows.Forms.Timer? _updateTimer;
    Action? _balloonAction;

    public UpdateService Updates => _updates!;

    /// <summary>Called once at start. The first look is 45 seconds after start (never part of starting up), then every 10 minutes (no request: a due check is rare).</summary>
    void StartUpdateChecks()
    {
        _updates = new UpdateService(() => _settings, s => s.Save(), () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            UpdateChecker.DefaultSender, r => _ui.BeginInvoke(() => ShowUpdateNotice(r)));
        _updateTimer = new System.Windows.Forms.Timer { Interval = 45_000 };
        _updateTimer.Tick += (_, _) =>
        {
            _updateTimer!.Interval = 600_000;
            if (UpdateChecker.Due(_settings, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())) _ = Task.Run(() => _updates!.RunAsync(false));
        };
        _updateTimer.Start();
    }

    /// <summary>A balloon that names the new version; a click opens that release's page (and nothing else: no download).</summary>
    void ShowUpdateNotice(UpdateResult r)
    {
        string url = r.Url;
        _tray.BalloonTipTitle = Ar ? $"ResourceLens {r.Version} متاح" : $"ResourceLens {r.Version} is available";
        _tray.BalloonTipText = Ar ? "اضغط لفتح صفحة الإصدار في المتصفح. لا يُنزَّل شيء تلقائياً." : "Click to open the release page in your browser. Nothing is downloaded automatically.";
        _tray.BalloonTipIcon = ToolTipIcon.Info;
        _balloonAction = () => UpdateChecker.OpenReleasePage(url);
        _tray.ShowBalloonTip(10000);
    }

    /// <summary>What a click on the balloon does: the pending action (once), otherwise show the window.</summary>
    void BalloonClicked()
    {
        var action = _balloonAction;
        _balloonAction = null;
        if (action is not null) action(); else ShowWindow();
    }
}
