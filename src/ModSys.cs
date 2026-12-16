using System.Runtime.CompilerServices;
using System.Text.Json;

namespace ResourceLens;

internal static class ModSysInit
{
    [ModuleInitializer]
    internal static void Init() => Features.Register(() => new SysFeature());
}

/// <summary>
/// Phase 5: managing what starts with Windows and what runs in the background — deleting (and restoring) the user's
/// own startup entries, the scheduled-task list, services' start types, and closing a TCP connection of the user's own
/// programs. No sampling and no tables of its own: it only answers the dashboard. Every change that needs
/// administrator rights goes through the elevated helper's allow-list (ElevatedHelper.Ops), which checks it again.
/// </summary>
internal sealed class SysFeature : IFeature
{
    FeatureHost? _host;

    public string Id => "sys";
    public void Start(FeatureHost host) => _host = host;
    public void OnSample(FeatureSample s) { }
    public void OnMaintain(long cutMs) { }
    public void Dispose() { }

    public bool TryQuery(string method, JsonElement p, out object? result)
    {
        result = null;
        if (!method.StartsWith("sys.", StringComparison.Ordinal)) return false;
        switch (method)
        {
            case "sys.startupDelete": result = ModSysStartup.Delete(S(p, "id")); return true;
            case "sys.startupDeleted": result = ModSysStartup.List(); return true;
            case "sys.startupRestore": result = ModSysStartup.Restore(S(p, "key")); return true;
            case "sys.startupForget": result = ModSysStartup.Forget(S(p, "key")); return true;
            case "sys.tasks": result = ModSysTasks.List(); return true;
            case "sys.serviceStartType": result = SetStartType(S(p, "name"), S(p, "type")); return true;
            case "sys.serviceDependents": result = Dependents(S(p, "name")); return true;
            case "sys.tcpClose": result = CloseTcp(p); return true;
            default: return false;
        }
    }

    static object Fail(string error, string? detail = null) => new { ok = false, error, detail };

    static object Outcome(int code) =>
        ElevatedClient.Error(code) is { } error ? Fail(error, ElevatedClient.Detail(code)) : new { ok = true, error = (string?)null, detail = (string?)null };

    static object SetStartType(string name, string type)
    {
        if (!ServicePolicy.NameLooksValid(name)) return Fail("invalid", "name");
        if (ServicePolicy.StartTypeFromText(type) is null) return Fail("invalid", "type");
        // Why it is refused (for the message); the helper folds every reason into one exit code.
        if (ServiceOps.SetStartType(name, type, dryRun: true, out string? reason) == ElevatedHelper.Protected) return Fail("protected", reason);
        return Outcome(ElevatedClient.Run("service.starttype", name, type));
    }

    static object Dependents(string name)
    {
        if (!ServicePolicy.NameLooksValid(name)) return Fail("invalid", "name");
        return ServiceOps.Dependents(name) is { } list ? new { ok = true, dependents = list } : Fail("failed");
    }

    static object CloseTcp(JsonElement p)
    {
        string[] a = [S(p, "localIp"), N(p, "localPort"), S(p, "remoteIp"), N(p, "remotePort"), N(p, "pid")];
        if (!TcpClose.TextOk(a)) return Fail("invalid");
        // Refused here without a prompt when it is not this user's own connection (the helper checks it again).
        int pre = TcpClose.Run(a, dryRun: true);
        if (pre == ElevatedHelper.Protected) return Fail("protected", "not-own");
        return Outcome(ElevatedClient.Run("tcp.close", a));
    }

    static string S(JsonElement p, string name) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    /// <summary>A whole number sent as a number or as text, as invariant digits ("" when it is neither).</summary>
    static string N(JsonElement p, string name) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty(name, out var v)
            ? v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long x) ? x.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : v.ValueKind == JsonValueKind.String ? v.GetString()! : ""
            : "";
}
