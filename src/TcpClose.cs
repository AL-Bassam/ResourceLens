using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace ResourceLens;

/// <summary>
/// The elevated helper's <c>tcp.close &lt;localIp&gt; &lt;localPort&gt; &lt;remoteIp&gt; &lt;remotePort&gt; &lt;pid&gt;</c>: ends one
/// IPv4 TCP connection with SetTcpEntry (DELETE_TCB, administrator only). Windows can do this for IPv4 only.
///
/// Whose connections: only those of a process that belongs to the user. The rule, checked in the helper itself:
///   * the helper must be running as the account logged on to its desktop session (ElevatedHelper.IsDesktopUser,
///     exit code 16 otherwise) — so a UAC prompt answered with another administrator's password cannot close the
///     connections of either account;
///   * the connection is in the IPv4 TCP table right now, with exactly these addresses, ports and owning process,
///     and it is not a listener;
///   * the owning process's token user is this process's own user (the same SID), and the process runs in this
///     process's session, which is not session 0 (services). System processes, services and other users' processes
///     are therefore refused (13), whatever they are called.
/// The unelevated app applies the same rule (its own SID, its own session) only to decide which rows offer the action.
/// Between the check and the close a fraction of a second passes; for the connection to change hands in between, the
/// same four-tuple would have to be closed and reused by another process.
/// </summary>
internal static unsafe class TcpClose
{
    const int AF_INET = 2, TCP_TABLE_OWNER_PID_ALL = 5;
    const int MIB_TCP_STATE_LISTEN = 2, MIB_TCP_STATE_DELETE_TCB = 12;
    const uint ERROR_INSUFFICIENT_BUFFER = 122;

    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedTcpTable(void* table, ref int size, bool order, int af, int cls, uint reserved);

    [DllImport("iphlpapi.dll")]
    static extern uint SetTcpEntry(uint* row);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool GetTokenInformation(IntPtr token, int cls, void* info, int size, out int needed);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ProcessIdToSessionId(uint pid, out uint session);

    static readonly Lazy<(SecurityIdentifier? Sid, uint Session)> Me = new(() =>
    {
        SecurityIdentifier? sid = null;
        try { sid = WindowsIdentity.GetCurrent().User; } catch { }
        uint session = ProcessIdToSessionId((uint)Environment.ProcessId, out uint s) ? s : 0;
        return (sid, session);
    });

    /// <summary>Strict IPv4 text: four decimal parts, nothing else (no "1", no hex, no leading zeros, no IPv6).</summary>
    static bool Ipv4(string s, out IPAddress ip)
    {
        ip = IPAddress.None;
        var parts = s.Split('.');
        if (parts.Length != 4) return false;
        foreach (var p in parts)
            if (p.Length is 0 or > 3 || !p.All(char.IsAsciiDigit) || (p.Length > 1 && p[0] == '0') || int.Parse(p, CultureInfo.InvariantCulture) > 255) return false;
        return IPAddress.TryParse(s, out ip!) && ip.AddressFamily == AddressFamily.InterNetwork && ip.ToString() == s;
    }

    static bool Number(string s, int min, int max, out int value)
    {
        value = 0;
        return s.Length is > 0 and <= 10 && s.All(char.IsAsciiDigit) && (s.Length == 1 || s[0] != '0')
            && int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= min && value <= max;
    }

    /// <summary>Text check of the five arguments (no system access).</summary>
    public static bool TextOk(string[] a) =>
        a.Length == 5 && Ipv4(a[0], out _) && Number(a[1], 1, 65535, out _) && Ipv4(a[2], out _) && Number(a[3], 1, 65535, out _)
        && Number(a[4], 5, int.MaxValue, out _);

    /// <summary>The kinds of rows the action can apply to at all: IPv4 TCP, not a listener, with a remote end.</summary>
    public static bool Closable(string proto, int state, IPAddress? remote) =>
        proto == "TCP" && state != MIB_TCP_STATE_LISTEN && state != 0 && remote is not null && remote.AddressFamily == AddressFamily.InterNetwork
        && !remote.Equals(IPAddress.Any);

    /// <summary>
    /// The process runs as this process's user, in this process's (non-zero) session. False when it cannot be told.
    /// </summary>
    public static bool OwnedByThisUser(uint pid)
    {
        var (mySid, mySession) = Me.Value;
        if (pid <= 4 || mySid is null || mySession == 0) return false;
        if (!ProcessIdToSessionId(pid, out uint session) || session != mySession) return false;
        IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (h == IntPtr.Zero) return false;
        try
        {
            if (!OpenProcessToken(h, 0x8 /* TOKEN_QUERY */, out IntPtr tok)) return false;
            try
            {
                byte* buf = stackalloc byte[256];
                if (!GetTokenInformation(tok, 1 /* TokenUser */, buf, 256, out _)) return false;
                IntPtr sidPtr = *(IntPtr*)buf; // TOKEN_USER.User.Sid
                return new SecurityIdentifier(sidPtr) == mySid;
            }
            finally { Native.CloseHandle(tok); }
        }
        catch { return false; }
        finally { Native.CloseHandle(h); }
    }

    static uint NetPort(int port) => (uint)(((port & 0xFF) << 8) | ((port >> 8) & 0xFF));

    static uint Addr(IPAddress ip)
    {
        Span<byte> b = stackalloc byte[4];
        ip.TryWriteBytes(b, out _);
        return BitConverter.ToUInt32(b);
    }

    /// <summary>The row's current state in the IPv4 TCP table, or -1 when there is no such row (with this owner).</summary>
    static int FindRow(uint local, uint lport, uint remote, uint rport, uint pid)
    {
        int size = 0;
        IntPtr buf = IntPtr.Zero;
        try
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                uint r = GetExtendedTcpTable((void*)buf, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0);
                if (r == 0 && buf != IntPtr.Zero) break;
                if (r != ERROR_INSUFFICIENT_BUFFER && r != 0) return -1;
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
                size += 4096;
                buf = Marshal.AllocHGlobal(size);
                if (attempt == 3) return -1;
            }
            byte* p = (byte*)buf;
            int n = *(int*)p;
            for (int i = 0; i < n; i++)
            {
                uint* row = (uint*)(p + 4 + i * 24); // state, localAddr, localPort, remoteAddr, remotePort, pid
                if (row[1] == local && (row[2] & 0xFFFF) == lport && row[3] == remote && (row[4] & 0xFFFF) == rport && row[5] == pid) return (int)row[0];
            }
            return -1;
        }
        finally { if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf); }
    }

    /// <summary>The established IPv4 TCP connections right now, as tcp.close arguments (for the self-tests).</summary>
    internal static List<string[]> Established()
    {
        var list = new List<string[]>();
        int size = 1 << 16;
        for (int attempt = 0; attempt < 4; attempt++, size *= 2)
        {
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                int got = size;
                uint r = GetExtendedTcpTable((void*)buf, ref got, false, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0);
                if (r == ERROR_INSUFFICIENT_BUFFER) continue;
                if (r != 0) return list;
                byte* p = (byte*)buf;
                int n = *(int*)p;
                for (int i = 0; i < n; i++)
                {
                    uint* row = (uint*)(p + 4 + i * 24);
                    if (row[0] != 5 /* ESTABLISHED */) continue;
                    static string Ip(uint a) => new IPAddress(a).ToString();
                    static string Pt(uint dw) => (((dw & 0xFF) << 8) | ((dw >> 8) & 0xFF)).ToString(CultureInfo.InvariantCulture);
                    list.Add([Ip(row[1]), Pt(row[2]), Ip(row[3]), Pt(row[4]), row[5].ToString(CultureInfo.InvariantCulture)]);
                }
                return list;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        return list;
    }

    /// <summary>System-state checks, then (unless <paramref name="dryRun"/>) the close. Returns a helper exit code.</summary>
    public static int Run(string[] a, bool dryRun)
    {
        if (!TextOk(a)) return ElevatedHelper.BadArgument;
        Ipv4(a[0], out var lip); Number(a[1], 1, 65535, out int lport);
        Ipv4(a[2], out var rip); Number(a[3], 1, 65535, out int rport);
        Number(a[4], 5, int.MaxValue, out int pid);
        uint local = Addr(lip), remote = Addr(rip), lp = NetPort(lport), rp = NetPort(rport);

        int state = FindRow(local, lp, remote, rp, (uint)pid);
        if (state < 0) return ElevatedHelper.Gone;
        if (state == MIB_TCP_STATE_LISTEN || !Closable("TCP", state, rip)) return ElevatedHelper.Protected;
        if (!OwnedByThisUser((uint)pid)) return ElevatedHelper.Protected;
        if (dryRun) return ElevatedHelper.Ok;

        uint* row = stackalloc uint[5];
        row[0] = MIB_TCP_STATE_DELETE_TCB; row[1] = local; row[2] = lp; row[3] = remote; row[4] = rp;
        uint err = SetTcpEntry(row);
        if (err == 0) return ElevatedHelper.Ok;
        // gone in the meantime (ERROR_NOT_FOUND / connection already closing)
        if (FindRow(local, lp, remote, rp, (uint)pid) < 0) return ElevatedHelper.Ok;
        return ElevatedHelper.Win32 | (int)(err & 0xFFFF);
    }
}
