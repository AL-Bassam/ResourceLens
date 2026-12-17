# ARM64 build (phase 8, UNTESTED: it has been compiled and published on an x64 PC, never run on an ARM64 PC).
# Builds dist\ResourceLens-Setup-arm64.exe: the trimmed self-contained win-arm64 app, gzip-compressed inside the same
# .NET Framework 4.8 installer project as build-setup.ps1 (the installer is AnyCPU and carries the payload it is given).
# Differences from the x64 build: runtime win-arm64, its own output folder (publish-arm64), and AMD ADL is switched off
# in the program itself (atiadlxx.dll is x64-only: Sensors.Adl.Supported). The installer still requires Windows 11 on ARM.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$version = ([xml](Get-Content ResourceLens.csproj -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
New-Item -ItemType Directory -Force dist\payload-arm64 | Out-Null

# -r overrides the win-x64 RuntimeIdentifier in the project file. ReadyToRun for arm64 needs the cross-compilation
# pack (microsoft.netcore.app.crossgen2.win-x64 targets arm64 too), which is restored automatically.
dotnet publish ResourceLens.csproj -c Release -r win-arm64 -o publish-arm64 -nologo -v q
if ($LASTEXITCODE) { throw 'arm64 app publish failed' }

$exe = Resolve-Path publish-arm64\ResourceLens.exe
$gz = Join-Path $PSScriptRoot 'dist\payload-arm64\ResourceLens.exe.gz'
$in = [IO.File]::OpenRead($exe)
$out = [IO.File]::Create($gz)
$z = New-Object IO.Compression.GZipStream($out, [IO.Compression.CompressionLevel]::Optimal)
$in.CopyTo($z); $z.Dispose(); $out.Dispose(); $in.Dispose()

dotnet build setup\Setup.csproj -c Release -nologo -v q "-p:Version=$version" "-p:PayloadPath=$gz" -o dist\setup-build-arm64
if ($LASTEXITCODE) { throw 'setup build failed' }
Copy-Item dist\setup-build-arm64\ResourceLens-Setup.exe dist\ResourceLens-Setup-arm64.exe -Force

# The app must really be an ARM64 image (PE machine type 0xAA64), not an x64 one that merely has the new name.
$bytes = [IO.File]::ReadAllBytes($exe)
$machine = [BitConverter]::ToUInt16($bytes, [BitConverter]::ToInt32($bytes, 0x3C) + 4)
if ($machine -ne 0xAA64) { throw ('publish-arm64\ResourceLens.exe is not an ARM64 image (machine 0x{0:X4})' -f $machine) }

'app      {0,6:0.0} MB  publish-arm64\ResourceLens.exe (ARM64, untested)' -f ((Get-Item $exe).Length / 1MB)
'setup    {0,6:0.0} MB  dist\ResourceLens-Setup-arm64.exe (v{1}, untested)' -f ((Get-Item dist\ResourceLens-Setup-arm64.exe).Length / 1MB), $version
