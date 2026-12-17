namespace ResourceLens;

/// <summary>Phase 8 settings (the optional update notice, <see cref="UpdateChecker"/>). Kept apart from the main file.</summary>
public sealed partial class AppSettings
{
    /// <summary>
    /// Ask GitHub, now and then, whether a newer release exists, and say so. OFF by default (user decision s2). Notice
    /// only: nothing is ever downloaded or run. The one outbound request the program can make on its own accord besides
    /// the Network page's reverse DNS lookup, and only with this switch on (RULES.md 6.7, README privacy).
    /// </summary>
    public bool UpdateCheck { get; set; } = false;

    /// <summary>When the last check was started (Unix milliseconds, 0 = never). Set by the app, never by the settings page.</summary>
    public long UpdateLastCheck { get; set; }

    /// <summary>The release tag the tray notice was already shown for ("" = none). Set by the app, never by the settings page.</summary>
    public string UpdateNotifiedTag { get; set; } = "";

    void NormalizeUpdate()
    {
        if (UpdateLastCheck < 0) UpdateLastCheck = 0;
        if (UpdateNotifiedTag is null || !UpdateChecker.IsValidTag(UpdateNotifiedTag)) UpdateNotifiedTag = "";
    }

    /// <summary>What the app owns and the settings page must never overwrite (it may hold an older copy).</summary>
    internal void KeepUpdateOwned(AppSettings now)
    {
        UpdateLastCheck = now.UpdateLastCheck;
        UpdateNotifiedTag = now.UpdateNotifiedTag;
    }
}
