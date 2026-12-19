# Runs ResourceLens --selftest on a CI runner and judges the report.
# Used by .github/workflows/build.yml. Not verified on a runner yet (see the workflow header).
#
# What is tolerated: only report lines that match a pattern in .github/selftest-runner-allow.txt (one regex per line, '#'
# starts a comment). The file is empty until a first run shows what a runner genuinely cannot do (no battery, no GPU,
# no sensors, a virtual disk). Anything else that fails, or a run that ends without "RESULT OK" and without a FAIL line
# (a crash, an exception), fails the job. SKIPPED lines are not failures; they are listed in the job summary.
param(
    [Parameter(Mandatory)] [string] $Exe,
    [Parameter(Mandatory)] [string] $OutDir
)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $OutDir | Out-Null

# A fresh, empty data folder: --selftest must never touch a real one, and a runner has none.
$data = Join-Path $env:RUNNER_TEMP 'rl-selftest-data'
Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $data | Out-Null
$env:RESOURCELENS_DATADIR = $data

$report = Join-Path $env:TEMP 'resourcelens-selftest.txt'
Remove-Item $report -Force -ErrorAction SilentlyContinue

# A GitHub-hosted runner runs every step as an administrator, and ResourceLens refuses --selftest in an elevated
# process on purpose (ElevatedStart.RefusedSwitch). So on an elevated runner the self-test is started as a normal user:
# the same account with a Safer "normal user" token (Administrators becomes deny-only, admin privileges are removed)
# at medium integrity, which is what `runas /trustlevel:0x20000` does. The app's own rule is not changed. The child
# inherits this process's environment, so RESOURCELENS_DATADIR above still applies.
$elevated = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if ($elevated) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class RlNormalUser
{
    [StructLayout(LayoutKind.Sequential)] struct SidAndAttributes { public IntPtr Sid; public uint Attributes; }
    [StructLayout(LayoutKind.Sequential)] struct TokenMandatoryLabel { public SidAndAttributes Label; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo
    {
        public int cb; public string lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }
    [StructLayout(LayoutKind.Sequential)] struct ProcessInformation { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SaferCreateLevel(uint scope, uint level, uint flags, out IntPtr h, IntPtr reserved);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SaferComputeTokenFromLevel(IntPtr level, IntPtr inToken, out IntPtr outToken, uint flags, IntPtr reserved);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SaferCloseLevel(IntPtr h);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool ConvertStringSidToSidW(string s, out IntPtr sid);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetTokenInformation(IntPtr t, int cls, ref TokenMandatoryLabel tml, int len);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcessAsUserW(IntPtr token, string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit,
        uint flags, IntPtr env, string dir, ref StartupInfo si, out ProcessInformation pi);
    [DllImport("kernel32.dll", SetLastError = true)] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool TerminateProcess(IntPtr h, uint code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr h);

    static Exception Fail(string what) { return new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), what); }

    // Returns the exit code, or -1 on timeout (the process is then ended).
    public static int Run(string exe, string args, uint timeoutMs)
    {
        IntPtr level, token, sid;
        if (!SaferCreateLevel(2 /*USER*/, 0x20000 /*NORMALUSER*/, 1 /*OPEN*/, out level, IntPtr.Zero)) throw Fail("SaferCreateLevel");
        try { if (!SaferComputeTokenFromLevel(level, IntPtr.Zero, out token, 0, IntPtr.Zero)) throw Fail("SaferComputeTokenFromLevel"); }
        finally { SaferCloseLevel(level); }
        try
        {
            if (!ConvertStringSidToSidW("S-1-16-8192", out sid)) throw Fail("ConvertStringSidToSid");
            try
            {
                var tml = new TokenMandatoryLabel { Label = new SidAndAttributes { Sid = sid, Attributes = 0x20 /*SE_GROUP_INTEGRITY*/ } };
                if (!SetTokenInformation(token, 25 /*TokenIntegrityLevel*/, ref tml, Marshal.SizeOf(typeof(TokenMandatoryLabel)))) throw Fail("SetTokenInformation");
            }
            finally { LocalFree(sid); }
            var si = new StartupInfo(); si.cb = Marshal.SizeOf(typeof(StartupInfo));
            ProcessInformation pi;
            var cmd = new StringBuilder("\"" + exe + "\" " + args);
            if (!CreateProcessAsUserW(token, exe, cmd, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, null, ref si, out pi)) throw Fail("CreateProcessAsUser");
            try
            {
                if (WaitForSingleObject(pi.hProcess, timeoutMs) != 0) { TerminateProcess(pi.hProcess, 1); return -1; }
                uint code; GetExitCodeProcess(pi.hProcess, out code); return (int)code;
            }
            finally { CloseHandle(pi.hThread); CloseHandle(pi.hProcess); }
        }
        finally { CloseHandle(token); }
    }
}
'@
    Write-Host 'Runner is elevated: starting --selftest as a normal user (Safer normal-user token, medium integrity).'
    $code = [RlNormalUser]::Run((Resolve-Path $Exe).Path, '--selftest', 900000)
    if ($code -eq -1) { throw 'selftest did not finish in 15 minutes' }
} else {
    # The app is a GUI-subsystem exe: Start-Process -Wait is what waits for it.
    $p = Start-Process -FilePath $Exe -ArgumentList '--selftest' -PassThru -WindowStyle Hidden
    if (-not $p.WaitForExit(900000)) { $p.Kill(); throw 'selftest did not finish in 15 minutes' }
    $code = $p.ExitCode
}

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add('## ResourceLens --selftest on the runner')
$summary.Add('')
if (-not (Test-Path $report)) {
    $summary.Add("No report was written (exit code $code).")
    $summary | Out-File -Append -Encoding utf8 $env:GITHUB_STEP_SUMMARY
    throw "selftest wrote no report (exit code $code)"
}
Copy-Item $report (Join-Path $OutDir 'resourcelens-selftest.txt') -Force
Copy-Item (Join-Path $data 'errors.log') (Join-Path $OutDir 'selftest-errors.log') -Force -ErrorAction SilentlyContinue
$lines = Get-Content $report -Encoding utf8

$allowFile = Join-Path $PSScriptRoot '..\selftest-runner-allow.txt'
$allow = @()
if (Test-Path $allowFile) {
    $allow = Get-Content $allowFile -Encoding utf8 | ForEach-Object { $_.Trim() } | Where-Object { $_ -and -not $_.StartsWith('#') }
}

$result = ($lines | Where-Object { $_ -match '^RESULT ' } | Select-Object -Last 1)
$fails = @($lines | Where-Object { $_ -match '^\s*FAIL ' -or $_ -match '^EXCEPTION ' })
$skips = @($lines | Where-Object { $_ -match 'SKIPPED' })
$groups = @($lines | Where-Object { $_ -match '^[^ ].*: (ok|FAIL)\b.*checks passed' })
$tolerated = @($fails | Where-Object { $line = $_; $allow | Where-Object { $line -match $_ } })
$blocking = @($fails | Where-Object { $line = $_; -not ($allow | Where-Object { $line -match $_ }) })

$summary.Add("Result line: ``$result`` (exit code $code)")
$summary.Add("Groups reported: $($groups.Count); failing lines: $($fails.Count); tolerated by the allow list: $($tolerated.Count)")
$summary.Add('')
if ($skips.Count) { $summary.Add('Skipped on this runner (not failures):'); $skips | ForEach-Object { $summary.Add("- $_") }; $summary.Add('') }
if ($tolerated.Count) { $summary.Add('Tolerated (matched .github/selftest-runner-allow.txt):'); $tolerated | ForEach-Object { $summary.Add("- $_") }; $summary.Add('') }
if ($blocking.Count) { $summary.Add('FAILING:'); $blocking | ForEach-Object { $summary.Add("- $_") } }
$summary | Out-File -Append -Encoding utf8 $env:GITHUB_STEP_SUMMARY
$summary | ForEach-Object { Write-Host $_ }

if ($blocking.Count) { throw "$($blocking.Count) selftest check(s) failed" }
if ($result -ne 'RESULT OK' -and -not $fails.Count) { throw "selftest did not end with RESULT OK (exit code $code, result '$result')" }
if ($result -ne 'RESULT OK') { Write-Host "RESULT was not OK, but every failing line is on the allow list." }
