# Chooses the file a release carries (the signed installer when signing ran, otherwise the unsigned one), checks it, and
# writes the SHA-256 file and the release notes. Used by the release job of .github/workflows/build.yml (not verified on
# a runner yet).
#
# When signing ran (-Signed given) there are TWO signed files and both are checked: the installer (-Signed folder) and the
# program (-SignedApp folder) that went into it. The program is also pulled back out of the installer's embedded payload
# (a gzip stored in the installer's managed resources) and must be byte-identical to the signed program, and carry the same
# valid signature: so the installer is proven to contain the signed program, not merely to be signed itself.
param(
    [Parameter(Mandatory)] [string] $Tag,          # v1.7.0
    [Parameter(Mandatory)] [string] $Unsigned,     # folder with the unsigned ResourceLens-Setup.exe (used only when not signed)
    [string] $Signed = '',                          # folder with the signed installer (empty = signing did not run)
    [string] $SignedApp = '',                       # folder with the signed ResourceLens.exe (required when -Signed is given)
    [Parameter(Mandatory)] [string] $OutDir,
    [string] $ExpectedSigner = 'SignPath Foundation'
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$version = ([xml](Get-Content (Join-Path $root 'ResourceLens.csproj') -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if ($Tag -ne "v$version") { throw "tag $Tag does not match the project version v$version (ResourceLens.csproj): fix one of them, then tag again" }
if ($SignedApp -and -not $Signed) { throw '-SignedApp was given without -Signed: both files must be signed or neither' }

# Finds the installer's embedded payload.gz (a managed resource: a 4-byte length, then the gzip bytes) and returns the program
# bytes inside it. Looks for a gzip header whose preceding length fits in the file and whose content inflates to a PE ("MZ").
function Get-SetupPayloadExe([string] $SetupPath) {
    $bytes = [IO.File]::ReadAllBytes($SetupPath)
    $i = [Array]::IndexOf($bytes, [byte] 0x1F, 4)
    while ($i -ge 0) {
        if ($i + 3 -lt $bytes.Length -and $bytes[$i + 1] -eq 0x8B -and $bytes[$i + 2] -eq 0x08) {
            $len = [BitConverter]::ToInt32($bytes, $i - 4)
            if ($len -gt 1MB -and $i + $len -le $bytes.Length) {
                try {
                    $buf = New-Object byte[] $len
                    [Array]::Copy($bytes, $i, $buf, 0, $len)
                    $in = New-Object IO.MemoryStream(, $buf)
                    $gz = New-Object IO.Compression.GZipStream($in, [IO.Compression.CompressionMode]::Decompress)
                    $outMs = New-Object IO.MemoryStream
                    $gz.CopyTo($outMs)
                    $gz.Dispose()
                    $exe = $outMs.ToArray()
                    if ($exe.Length -gt 2 -and $exe[0] -eq 0x4D -and $exe[1] -eq 0x5A) { return , $exe }
                } catch { }
            }
        }
        if ($i + 1 -ge $bytes.Length) { break }
        $i = [Array]::IndexOf($bytes, [byte] 0x1F, $i + 1)
    }
    throw "could not find the embedded program payload in $SetupPath"
}

New-Item -ItemType Directory -Force $OutDir | Out-Null
$final = Join-Path $OutDir 'ResourceLens-Setup.exe'
$check = Join-Path $PSScriptRoot 'check-signature.ps1'
if ($Signed) {
    if (-not $SignedApp) { throw 'signing ran for the installer but the folder with the signed ResourceLens.exe was not given (-SignedApp): the release needs both' }
    $src = Join-Path $Signed 'ResourceLens-Setup.exe'
    if (-not (Test-Path $src)) { throw "signing ran but $src is missing" }
    $appSrc = Join-Path $SignedApp 'ResourceLens.exe'
    if (-not (Test-Path $appSrc)) { throw "signing ran but $appSrc is missing" }

    $sig = & $check -Path $src -ExpectedSigner $ExpectedSigner | Select-Object -Last 1
    $appSig = & $check -Path $appSrc -ExpectedSigner $ExpectedSigner | Select-Object -Last 1
    $appHash = (Get-FileHash $appSrc -Algorithm SHA256).Hash.ToLowerInvariant()

    # The program inside the installer must be exactly the signed program.
    $payload = Get-SetupPayloadExe $src
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ("rl-payload-" + [Guid]::NewGuid().ToString('N') + '.exe')
    try {
        [IO.File]::WriteAllBytes($tmp, $payload)
        $payloadHash = (Get-FileHash $tmp -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($payloadHash -ne $appHash) { throw "the program inside the installer ($payloadHash) is not the signed program ($appHash)" }
        $null = & $check -Path $tmp -ExpectedSigner $ExpectedSigner
    } finally { Remove-Item $tmp -Force -ErrorAction SilentlyContinue }

    Copy-Item $src $final -Force
    $state = "Signed (Authenticode, signer: $($sig.SignerCertificate.Subject)). Free code signing provided by SignPath.io, certificate by SignPath Foundation."
    $appState = "Signed too (signer: $($appSig.SignerCertificate.Subject)), SHA-256 $appHash; the copy inside the installer was checked to be byte-identical and to carry the same valid signature."
} else {
    Copy-Item (Join-Path $Unsigned 'ResourceLens-Setup.exe') $final -Force
    $state = 'NOT signed (no SignPath configuration in this repository, or signing was skipped). Windows SmartScreen may warn.'
    $appState = 'NOT signed.'
}

$hash = (Get-FileHash $final -Algorithm SHA256).Hash.ToLowerInvariant()
# sha256sum format: "<hash>  <file name>"
[IO.File]::WriteAllText((Join-Path $OutDir 'ResourceLens-Setup.exe.sha256'), "$hash  ResourceLens-Setup.exe`n", (New-Object Text.UTF8Encoding($false)))

$commitLine = ''
if ($env:GITHUB_SHA) { $commitLine = "`n- Commit: $($env:GITHUB_SHA)" }
$notes = @"
ResourceLens $version (DRAFT created by the build workflow: review the text, then publish by hand).

- File: ResourceLens-Setup.exe
- SHA-256: $hash
- Installer signature: $state
- ResourceLens.exe inside the installer: $appState$commitLine

Check the download: ``(Get-FileHash .\ResourceLens-Setup.exe -Algorithm SHA256).Hash`` must equal the value above.
"@
[IO.File]::WriteAllText((Join-Path $OutDir 'release-notes.md'), $notes, (New-Object Text.UTF8Encoding($false)))
Write-Host "release file: $final"
Write-Host "sha256: $hash"
Write-Host "installer signature: $state"
Write-Host "program: $appState"
