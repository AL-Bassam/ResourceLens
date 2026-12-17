# Builds dist\ResourceLens-Setup.exe: the trimmed self-contained app, gzip-compressed inside a small
# .NET Framework 4.8 installer (Framework 4.8 ships with Windows 10/11, so the setup needs nothing installed).
#
# No parameters: publish the app, then build the setup (the normal local build).
# -PublishOnly:  publish the app into publish\ and stop (used by the release workflow before it sends the app to be signed).
# -AppExe <exe>: do NOT publish; build the setup around this already-built (e.g. signed) ResourceLens.exe. The file must
#                exist and be a PE image for x64. Used by the release workflow's second signing stage.
param(
    [string] $AppExe = '',
    [switch] $PublishOnly
)
$ErrorActionPreference = 'Stop'
if ($AppExe -and $PublishOnly) { throw '-AppExe and -PublishOnly cannot be used together' }
if ($AppExe) {
    # Resolved before Set-Location so a relative path means relative to where the caller is.
    if (-not (Test-Path -LiteralPath $AppExe -PathType Leaf)) { throw "-AppExe: file not found: $AppExe" }
    $AppExe = (Resolve-Path -LiteralPath $AppExe).Path
}
Set-Location $PSScriptRoot

$version = ([xml](Get-Content ResourceLens.csproj -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
New-Item -ItemType Directory -Force dist\payload | Out-Null

if ($AppExe) {
    # A PE image: "MZ", then at e_lfanew (offset 0x3C) "PE\0\0", then the machine type (0x8664 = x64).
    $head = New-Object byte[] 4096
    $fs = [IO.File]::OpenRead($AppExe)
    try { $n = $fs.Read($head, 0, $head.Length) } finally { $fs.Dispose() }
    if ($n -lt 0x40 -or $head[0] -ne 0x4D -or $head[1] -ne 0x5A) { throw "-AppExe: not a PE file (no MZ header): $AppExe" }
    $pe = [BitConverter]::ToInt32($head, 0x3C)
    if ($pe -lt 0 -or $pe + 6 -gt $n -or $head[$pe] -ne 0x50 -or $head[$pe + 1] -ne 0x45 -or $head[$pe + 2] -ne 0 -or $head[$pe + 3] -ne 0) {
        throw "-AppExe: not a PE file (no PE signature): $AppExe"
    }
    $machine = [BitConverter]::ToUInt16($head, $pe + 4)
    if ($machine -ne 0x8664) { throw ('-AppExe: not an x64 image (machine 0x{0:X4}): {1}' -f $machine, $AppExe) }
    $exe = $AppExe
} else {
    dotnet publish ResourceLens.csproj -c Release -o publish -nologo -v q
    if ($LASTEXITCODE) { throw 'app publish failed' }

    $exe = Resolve-Path publish\ResourceLens.exe
    if ($PublishOnly) {
        'app      {0,6:0.0} MB  publish\ResourceLens.exe (publish only, no setup built)' -f ((Get-Item $exe).Length / 1MB)
        return
    }
}

$gz = Join-Path $PSScriptRoot 'dist\payload\ResourceLens.exe.gz'
$in = [IO.File]::OpenRead($exe)
$out = [IO.File]::Create($gz)
$z = New-Object IO.Compression.GZipStream($out, [IO.Compression.CompressionLevel]::Optimal)
$in.CopyTo($z); $z.Dispose(); $out.Dispose(); $in.Dispose()

dotnet build setup\Setup.csproj -c Release -nologo -v q "-p:Version=$version" "-p:PayloadPath=$gz" -o dist\setup-build
if ($LASTEXITCODE) { throw 'setup build failed' }
Copy-Item dist\setup-build\ResourceLens-Setup.exe dist\ResourceLens-Setup.exe -Force

'app      {0,6:0.0} MB  {1}' -f ((Get-Item $exe).Length / 1MB), $(if ($AppExe) { $AppExe } else { 'publish\ResourceLens.exe' })
'setup    {0,6:0.0} MB  dist\ResourceLens-Setup.exe (v{1})' -f ((Get-Item dist\ResourceLens-Setup.exe).Length / 1MB), $version
