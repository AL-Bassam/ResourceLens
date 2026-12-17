# Fails unless a file carries a VALID Authenticode signature whose signer certificate subject contains the expected text
# (default "SignPath Foundation", the certificate SignPath issues to open source projects). Returns the signature object.
# Used by .github/workflows/build.yml (after each SignPath request) and by prepare-release.ps1. Not verified on a runner yet.
param(
    [Parameter(Mandatory)] [string] $Path,
    [string] $ExpectedSigner = 'SignPath Foundation'
)
$ErrorActionPreference = 'Stop'
if (-not $ExpectedSigner) { throw 'the expected signer text is empty: set the repository variable SIGNPATH_EXPECTED_SIGNER or leave it unset for the default' }
if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "file to check not found: $Path" }

$sig = Get-AuthenticodeSignature -LiteralPath $Path
if ($sig.Status -ne 'Valid') { throw "signature of $(Split-Path -Leaf $Path) is not valid: $($sig.Status) $($sig.StatusMessage)" }
$subject = ''
if ($sig.SignerCertificate) { $subject = [string] $sig.SignerCertificate.Subject }
if ($subject.IndexOf($ExpectedSigner, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
    throw "signature of $(Split-Path -Leaf $Path) is valid but the signer is not the expected one (expected a subject containing '$ExpectedSigner', got '$subject')"
}
Write-Host "signature OK: $(Split-Path -Leaf $Path) signed by $subject"
$sig
