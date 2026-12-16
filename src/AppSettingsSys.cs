namespace ResourceLens;

/// <summary>Phase 5 settings (services, startup and network management). Kept apart from the main file.</summary>
public sealed partial class AppSettings
{
    /// <summary>
    /// The Network page looks up a host name for each remote address (reverse DNS, sent to the DNS server Windows uses).
    /// On by default, as in earlier versions; off = no reverse lookup is made at all and addresses show as numbers.
    /// </summary>
    public bool ReverseDns { get; set; } = true;
}
