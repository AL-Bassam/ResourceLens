# Chooses the file a release carries (the signed installer when signing ran, otherwise the unsigned one), checks it, and
# writes the SHA-256 file and the release notes. Used by the release job of .github/workflows/build.yml (not verified on
# a runner yet).
param(
    [Parameter(Mandatory)] [string] $Tag,          # v1.7.0
    [Parameter(Mandatory)] [string] $Unsigned,     # folder with the unsigned ResourceLens-Setup.exe
    [string] $Signed = '',                          # folder with the signed one (empty = signing did not run)
    [Parameter(Mandatory)] [string] $OutDir
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$version = ([xml](Get-Content (Join-Path $root 'ResourceLens.csproj') -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if ($Tag -ne "v$version") { throw "tag $Tag does not match the project version v$version (ResourceLens.csproj): fix one of them, then tag again" }

New-Item -ItemType Directory -Force $OutDir | Out-Null
$final = Join-Path $OutDir 'ResourceLens-Setup.exe'
if ($Signed) {
    $src = Join-Path $Signed 'ResourceLens-Setup.exe'
    if (-not (Test-Path $src)) { throw "signing ran but $src is missing" }
    $sig = Get-AuthenticodeSignature $src
    if ($sig.Status -ne 'Valid') { throw "the signed installer's signature is not valid: $($sig.Status) $($sig.StatusMessage)" }
    Copy-Item $src $final -Force
    $state = "Signed (Authenticode, signer: $($sig.SignerCertificate.Subject)). Free code signing provided by SignPath.io, certificate by SignPath Foundation."
} else {
    Copy-Item (Join-Path $Unsigned 'ResourceLens-Setup.exe') $final -Force
    $state = 'NOT signed (no SignPath configuration in this repository, or signing was skipped). Windows SmartScreen may warn.'
}

$hash = (Get-FileHash $final -Algorithm SHA256).Hash.ToLowerInvariant()
# sha256sum format: "<hash>  <file name>"
[IO.File]::WriteAllText((Join-Path $OutDir 'ResourceLens-Setup.exe.sha256'), "$hash  ResourceLens-Setup.exe`n", (New-Object Text.UTF8Encoding($false)))

$notes = @"
ResourceLens $version (DRAFT created by the build workflow: review the text, then publish by hand).

- File: ResourceLens-Setup.exe
- SHA-256: $hash
- Signature: $state

Check the download: ``(Get-FileHash .\ResourceLens-Setup.exe -Algorithm SHA256).Hash`` must equal the value above.
"@
[IO.File]::WriteAllText((Join-Path $OutDir 'release-notes.md'), $notes, (New-Object Text.UTF8Encoding($false)))
Write-Host "release file: $final"
Write-Host "sha256: $hash"
Write-Host "signature: $state"
