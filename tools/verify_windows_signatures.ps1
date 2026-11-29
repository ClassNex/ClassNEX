#requires -Version 7.4

<#
.SYNOPSIS
Verifies the two ClassNEX Windows entry points in a staging directory or final ZIP.
.PARAMETER ExpectedPublisher
The entire Windows X509Certificate2.Subject of the independently approved publisher,
exactly as displayed (including order and case). Do not derive it from the package.
#>
[CmdletBinding(DefaultParameterSetName = 'Staged')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Staged')][string]$PackageRoot,
    [Parameter(Mandatory, ParameterSetName = 'Zip')][string]$Archive,
    [Parameter(Mandatory)][ValidatePattern('\A[A-Za-z0-9][A-Za-z0-9.-]{0,63}\z', Options = 'CultureInvariant')][string]$Version,
    [Parameter(Mandatory)][ValidateNotNullOrWhiteSpace()][string]$ExpectedPublisher
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Windows Authenticode verification is required.' }
$names = @('ClassNex.exe', "app-$Version-0/ClassNex.exe")

function Get-RegularPath([string]$Path, [type]$Type) {
    $item = Get-Item -LiteralPath $Path -Force
    if (-not $Type.IsInstanceOfType($item) -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected file type or reparse point: $Path"
    }
    $item.FullName
}

function Assert-SignedPair([string[]]$Paths) {
    $hashes = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    for ($i = 0; $i -lt $names.Count; $i++) {
        $name = $names[$i]
        $stream = [IO.File]::OpenRead($Paths[$i])
        try {
            $sig = Microsoft.PowerShell.Security\Get-AuthenticodeSignature -LiteralPath $Paths[$i]
            if ($sig.Status -ne 'Valid' -or $sig.SignatureType -ne 'Authenticode') {
                throw "${name}: expected a valid embedded Authenticode signature; found $($sig.Status) / $($sig.SignatureType)."
            }
            $signer = $sig.SignerCertificate
            if ($null -eq $signer -or -not [string]::Equals($signer.Subject, $ExpectedPublisher, [StringComparison]::Ordinal)) {
                throw "${name}: signer subject '$($signer.Subject)' does not match the approved publisher."
            }
            $eku = $signer.Extensions['2.5.29.37']
            if ($null -eq $eku -or $eku.EnhancedKeyUsages.Value -notcontains '1.3.6.1.5.5.7.3.3') {
                throw "${name}: signer certificate lacks the code-signing EKU."
            }
            # Trust the Windows timestamp-aware verdict, not the signer's current expiration date.
            if ($null -eq $sig.TimeStamperCertificate) { throw "${name}: missing Authenticode timestamp." }
            if (-not $hashes.Add((Get-FileHash -InputStream $stream -Algorithm SHA256).Hash)) {
                throw 'The launcher and desktop payload must not be identical files.'
            }
            Write-Host "Verified ${name}: $($signer.Subject); signer $($signer.Thumbprint); timestamp $($sig.TimeStamperCertificate.Thumbprint)."
        } finally { $stream.Dispose() }
    }
}

if ($PSCmdlet.ParameterSetName -eq 'Staged') {
    $root = Get-RegularPath $PackageRoot ([IO.DirectoryInfo])
    $null = Get-RegularPath (Join-Path $root "app-$Version-0") ([IO.DirectoryInfo])
    $paths = foreach ($name in $names) { Get-RegularPath (Join-Path $root $name) ([IO.FileInfo]) }
    Assert-SignedPair $paths
    return
}

$archivePath = Get-RegularPath $Archive ([IO.FileInfo])
$zip = [IO.Compression.ZipFile]::OpenRead($archivePath)
try {
    $index = [Collections.Generic.Dictionary[string, IO.Compression.ZipArchiveEntry]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $zip.Entries) {
        $key = $entry.FullName.TrimEnd('/')
        if (-not $key -or $entry.FullName -match '\A/|//|[<>:"\\|?*\x00-\x1f]|[. ](?:/|\z)' -or
                (($entry.ExternalAttributes -shr 16) -band 0xF000) -eq 0xA000 -or
                ($entry.ExternalAttributes -band [int][IO.FileAttributes]::ReparsePoint) -or -not $index.TryAdd($key, $entry)) {
            throw 'Ambiguous, linked or noncanonical Windows path in release ZIP.'
        }
    }
    $temp = [IO.Directory]::CreateTempSubdirectory('ClassNex-sign-')
    $paths = @([IO.Path]::Combine($temp.FullName, 'launcher.exe'), [IO.Path]::Combine($temp.FullName, 'desktop.exe'))
    try {
        for ($i = 0; $i -lt $names.Count; $i++) {
            $entry = $index[$names[$i]]
            if ($null -eq $entry -or -not [string]::Equals($entry.FullName, $names[$i], [StringComparison]::Ordinal) -or
                    ($entry.ExternalAttributes -band [int][IO.FileAttributes]::Directory) -or
                    (($entry.ExternalAttributes -shr 16) -band 0xF000) -notin 0, 0x8000 -or
                    $entry.Length -le 0 -or $entry.Length -gt 256MB -or $entry.CompressedLength -gt 257MB) {
                throw "Missing or invalid executable entry: $($names[$i])"
            }
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $paths[$i], $false)
            if ([IO.FileInfo]::new($paths[$i]).Length -ne $entry.Length) { throw "Incorrect ZIP length: $($names[$i])" }
        }
        Assert-SignedPair $paths
    } finally {
        foreach ($path in $paths) { [IO.File]::Delete($path) }
        $temp.Delete($false)
    }
} finally { $zip.Dispose() }
