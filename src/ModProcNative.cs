using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace ResourceLens;

/// <summary>
/// Win32 declarations for process management: owners, threads, top-level windows and Restart Manager. Every entry point is
/// a documented user-mode API and works on the current user's own processes without administrator rights.
/// </summary>
internal static unsafe class ProcNative
{
    // ---------------- access rights and small constants ----------------

    public const uint PROCESS_TERMINATE = 0x0001, PROCESS_SET_INFORMATION = 0x0200, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000,
        SYNCHRONIZE = 0x00100000, THREAD_SUSPEND_RESUME = 0x0002, TOKEN_QUERY = 0x0008;

    public const uint IdleClass = 0x40, BelowNormalClass = 0x4000, NormalClass = 0x20, AboveNormalClass = 0x8000, HighClass = 0x80;

    /// <summary>The five levels the menu offers; "realtime" is deliberately absent, as in <c>ProcessControl</c>.</summary>
    public static uint? PriorityClass(string? level) => level switch
    {
        "idle" => IdleClass, "below" => BelowNormalClass, "normal" => NormalClass, "above" => AboveNormalClass, "high" => HighClass,
        _ => null,
    };

    // ---------------- processes ----------------

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GetProcessTimes(IntPtr h, out long creation, out long exit, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool TerminateProcess(IntPtr h, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool SetPriorityClass(IntPtr h, uint cls);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool SetProcessInformation(IntPtr h, int cls, void* info, int size);

    [DllImport("kernel32.dll")]
    public static extern uint WaitForSingleObject(IntPtr h, uint milliseconds);

    /// <summary>The kernel's own "critical process" flag (ending one bugchecks Windows). Needs only query-limited access.</summary>
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool IsProcessCritical(IntPtr h, out int critical);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool ProcessIdToSessionId(uint pid, out uint session);

    [DllImport("kernel32.dll")]
    static extern IntPtr GetCurrentProcess();

    [DllImport("ntdll.dll")]
    static extern int NtQueryInformationProcess(IntPtr h, int cls, void* info, int size, out int returned);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageNameW(IntPtr h, int flags, char* name, ref int size);

    /// <summary>FILETIME (100 ns since 1601) as Unix milliseconds: the same rounding the collector stores in <c>inst.created</c>.</summary>
    public static long FileTimeToUnixMs(long ft) => ft <= 0 ? 0 : (ft - 116444736000000000L) / 10_000;

    public static long CreatedMs(IntPtr h) => GetProcessTimes(h, out long c, out _, out _, out _) ? FileTimeToUnixMs(c) : 0;

    public static long SelfCreatedMs { get; } = CreatedMs(GetCurrentProcess());

    /// <summary>File name of the process image ("notepad.exe"), or null when it cannot be read.</summary>
    public static string? ImageName(IntPtr h)
    {
        char* buf = stackalloc char[1024];
        int size = 1024;
        if (!QueryFullProcessImageNameW(h, 0, buf, ref size) || size <= 0) return null;
        int cut = size;
        while (cut > 0 && buf[cut - 1] != '\\') cut--;
        return new string(buf, cut, size - cut);
    }

    public static string? ImagePath(IntPtr h)
    {
        char* buf = stackalloc char[1024];
        int size = 1024;
        return QueryFullProcessImageNameW(h, 0, buf, ref size) && size > 0 ? new string(buf, 0, size) : null;
    }

    /// <summary>Parent process id as recorded when the process was created (0 when unreadable). It may name a process that has exited.</summary>
    public static uint ParentOf(IntPtr h)
    {
        // PROCESS_BASIC_INFORMATION on x64: ExitStatus, PebBase, AffinityMask, BasePriority, UniqueProcessId, InheritedFromUniqueProcessId
        nint* pbi = stackalloc nint[6];
        return NtQueryInformationProcess(h, 0, pbi, 6 * sizeof(nint), out _) >= 0 ? (uint)pbi[5] : 0;
    }

    // ---------------- threads ----------------

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr OpenThread(uint access, bool inherit, uint tid);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern uint SuspendThread(IntPtr h);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern uint ResumeThread(IntPtr h);

    [StructLayout(LayoutKind.Sequential)]
    struct THREADENTRY32
    {
        public uint dwSize, cntUsage, th32ThreadID, th32OwnerProcessID;
        public int tpBasePri, tpDeltaPri;
        public uint dwFlags;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);

    [DllImport("kernel32.dll")]
    static extern bool Thread32First(IntPtr snapshot, ref THREADENTRY32 e);

    [DllImport("kernel32.dll")]
    static extern bool Thread32Next(IntPtr snapshot, ref THREADENTRY32 e);

    /// <summary>The ids of the threads a process has right now (Toolhelp snapshot of all threads, filtered by owner).</summary>
    public static List<uint> ThreadsOf(uint pid)
    {
        var list = new List<uint>();
        IntPtr snap = CreateToolhelp32Snapshot(0x4 /* TH32CS_SNAPTHREAD */, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return list;
        try
        {
            var e = new THREADENTRY32 { dwSize = (uint)sizeof(THREADENTRY32) };
            for (bool more = Thread32First(snap, ref e); more; more = Thread32Next(snap, ref e))
                if (e.th32OwnerProcessID == pid) list.Add(e.th32ThreadID);
        }
        finally { Native.CloseHandle(snap); }
        return list;
    }

    // ---------------- who owns a process ----------------

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool GetTokenInformation(IntPtr token, int cls, void* buf, int length, out int needed);

    [DllImport("advapi32.dll")]
    static extern uint GetLengthSid(IntPtr sid);

    /// <summary>The user SID in the process's token (null when the token cannot be opened, e.g. another user's or a protected process).</summary>
    public static byte[]? UserSid(IntPtr processHandle)
    {
        if (!OpenProcessToken(processHandle, TOKEN_QUERY, out IntPtr token)) return null;
        try
        {
            GetTokenInformation(token, 1 /* TokenUser */, null, 0, out int need);
            if (need <= 0 || need > 4096) return null;
            byte* buf = stackalloc byte[need];
            if (!GetTokenInformation(token, 1, buf, need, out _)) return null;
            IntPtr sid = *(IntPtr*)buf; // TOKEN_USER { SID_AND_ATTRIBUTES { PSID Sid; DWORD Attributes } }
            int len = (int)GetLengthSid(sid);
            if (len <= 0 || len > 68) return null;
            var copy = new byte[len];
            Marshal.Copy(sid, copy, 0, len);
            return copy;
        }
        finally { Native.CloseHandle(token); }
    }

    // ---------------- top-level windows ----------------

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    static extern bool EnumWindows(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int> callback, IntPtr param);

    [DllImport("user32.dll")]
    static extern bool EnumChildWindows(IntPtr parent, delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int> callback, IntPtr param);

    [DllImport("user32.dll")]
    public static extern IntPtr GetShellWindow();

    [DllImport("user32.dll")]
    public static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    public static extern nint GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassNameW(IntPtr hwnd, char* name, int max);

    [DllImport("user32.dll")]
    public static extern bool ShowWindowAsync(IntPtr hwnd, int cmd);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    public static extern bool PostMessage(IntPtr hwnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    public static extern IntPtr WindowFromPoint(POINT p);

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT p);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);

    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int vk);

    [DllImport("user32.dll")]
    public static extern int GetSystemMetrics(int index);

    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, void* value, int size);

    public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    public const long WS_CAPTION = 0x00C00000, WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80;
    public const int SW_MINIMIZE = 6, SW_RESTORE = 9, SW_MAXIMIZE = 3;
    public const uint WM_CLOSE = 0x0010;
    public static readonly IntPtr HWND_TOPMOST = new(-1), HWND_NOTOPMOST = new(-2);
    public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_ASYNCWINDOWPOS = 0x4000;

    public static uint WindowPid(IntPtr hwnd) { GetWindowThreadProcessIdRaw(hwnd, out uint pid); return pid; }

    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")]
    static extern uint GetWindowThreadProcessIdRaw(IntPtr hwnd, out uint pid);

    public static string ClassName(IntPtr hwnd)
    {
        char* buf = stackalloc char[256];
        int n = GetClassNameW(hwnd, buf, 256);
        return n > 0 ? new string(buf, 0, n) : "";
    }

    /// <summary>Is the window cloaked (a window on another virtual desktop, or a suspended app's frame)? Such windows are "visible" to Win32 but not on screen.</summary>
    public static bool IsCloaked(IntPtr hwnd)
    {
        int cloaked = 0;
        return DwmGetWindowAttribute(hwnd, 14 /* DWMWA_CLOAKED */, &cloaked, sizeof(int)) == 0 && cloaked != 0;
    }

    /// <summary>The window's visible rectangle (without the invisible resize border Windows 10/11 adds), or the plain rectangle.</summary>
    public static bool VisibleBounds(IntPtr hwnd, out RECT r)
    {
        RECT rc;
        if (DwmGetWindowAttribute(hwnd, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, &rc, sizeof(RECT)) == 0) { r = rc; return true; }
        return GetWindowRect(hwnd, out r);
    }

    sealed class Collect(Func<IntPtr, bool> take)
    {
        public readonly Func<IntPtr, bool> Take = take;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    static int EnumProc(IntPtr hwnd, IntPtr param)
    {
        try { return ((Collect)GCHandle.FromIntPtr(param).Target!).Take(hwnd) ? 1 : 0; }
        catch { return 0; }
    }

    /// <summary>Calls <paramref name="take"/> for each top-level window of the current desktop until it returns false.</summary>
    public static void ForEachTopWindow(Func<IntPtr, bool> take)
    {
        var h = GCHandle.Alloc(new Collect(take));
        try { EnumWindows(&EnumProc, GCHandle.ToIntPtr(h)); }
        finally { h.Free(); }
    }

    public static void ForEachChildWindow(IntPtr parent, Func<IntPtr, bool> take)
    {
        var h = GCHandle.Alloc(new Collect(take));
        try { EnumChildWindows(parent, &EnumProc, GCHandle.ToIntPtr(h)); }
        finally { h.Free(); }
    }

    // ---------------- Restart Manager (which processes hold a file) ----------------

    [StructLayout(LayoutKind.Sequential)]
    public struct RM_UNIQUE_PROCESS
    {
        public uint dwProcessId;
        // a FILETIME is two 32-bit words: as one 64-bit field it would be aligned to 8 bytes and shift everything after it
        public uint StartLow, StartHigh;

        public long StartTime
        {
            readonly get => ((long)StartHigh << 32) | StartLow;
            set { StartLow = (uint)value; StartHigh = (uint)((ulong)value >> 32); }
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct RM_PROCESS_INFO
    {
        public RM_UNIQUE_PROCESS Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strAppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string strServiceShortName;
        public int ApplicationType;
        public uint AppStatus;
        public uint TSSessionId;
        [MarshalAs(UnmanagedType.Bool)] public bool bRestartable;
    }

    public const int ERROR_MORE_DATA = 234;

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    public static extern int RmStartSession(out uint session, int flags, StringBuilder key);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    public static extern int RmRegisterResources(uint session, uint files, string[]? fileNames, uint apps, RM_UNIQUE_PROCESS[]? processes, uint services, string[]? serviceNames);

    [DllImport("rstrtmgr.dll")]
    public static extern int RmGetList(uint session, out uint needed, ref uint count, [In, Out] RM_PROCESS_INFO[]? info, out uint rebootReasons);

    [DllImport("rstrtmgr.dll")]
    public static extern int RmShutdown(uint session, uint flags, IntPtr statusCallback);

    [DllImport("rstrtmgr.dll")]
    public static extern int RmRestart(uint session, uint reserved, IntPtr statusCallback);

    [DllImport("rstrtmgr.dll")]
    public static extern int RmEndSession(uint session);
}
