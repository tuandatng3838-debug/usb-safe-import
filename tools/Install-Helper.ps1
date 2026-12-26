# Install only from an administrator-reviewed, hash-pinned Helper ZIP.
# The portable app cannot install or update the elevated executable.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PackagePath,
    [Parameter(Mandatory)][ValidatePattern('^[0-9A-Fa-f]{64}$')][string]$ExpectedSha256,
    [Parameter(Mandatory)][string[]]$Targets,
    [Security.SecureString]$Password
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run from an elevated administrator session.'
}
if ((Get-FileHash -LiteralPath $PackagePath -Algorithm SHA256).Hash -ne $ExpectedSha256) {
    throw 'Helper ZIP hash differs from the approved hash.'
}
$normalized = @($Targets | ForEach-Object { $_.ToUpperInvariant() } | Sort-Object -Unique)
if ($normalized.Count -eq 0 -or $normalized.Count -gt 128 -or $normalized.Count -ne $Targets.Count) {
    throw 'Specify a unique list of approved USB storage instance IDs.'
}
$present = @(Get-CimInstance Win32_DiskDrive | Select-Object -ExpandProperty PNPDeviceID)
foreach ($target in $normalized) {
    if ($target.Length -ge 200 -or $target -notmatch '^USBSTOR\\DISK&VEN_[A-Z0-9_ .-]+&PROD_[A-Z0-9_ .-]+&REV_[A-Z0-9_. -]*\\[A-Z0-9&_.-]+$' -or $target -notin $present) {
        throw "Target is not an exact present USB storage disk: $target"
    }
}
if (-not $Password) { $Password = Read-Host 'Set the separate Helper application password' -AsSecureString }
if ($Password.Length -lt 1 -or $Password.Length -gt 256) { throw 'Invalid password length.' }

$destination = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'UsbGuard Helper'
if (Test-Path -LiteralPath $destination) { throw 'An installation already exists. Review its journal before upgrading.' }
New-Item -ItemType Directory -Path $destination | Out-Null
# Inherit Program Files permissions for the executable and libraries. Place data under an
# administrators/SYSTEM-only ACL before writing any baseline or credential verifier.
$private = Join-Path $destination 'Data'
New-Item -ItemType Directory -Path $private | Out-Null
$acl = Get-Acl -LiteralPath $private
$acl.SetAccessRuleProtection($true, $false)
foreach ($sid in @('S-1-5-18', 'S-1-5-32-544')) {
    $rule = [Security.AccessControl.FileSystemAccessRule]::new(
        [Security.Principal.SecurityIdentifier]::new($sid), 'FullControl', 'ContainerInherit,ObjectInherit', 'None', 'Allow')
    $acl.AddAccessRule($rule)
}
Set-Acl -LiteralPath $private -AclObject $acl
$trustedZip = Join-Path $private 'install.zip'
Copy-Item -LiteralPath $PackagePath -Destination $trustedZip
if ((Get-FileHash -LiteralPath $trustedZip).Hash -ne $ExpectedSha256) { throw 'Copied package hash mismatch.' }
Expand-Archive -LiteralPath $trustedZip -DestinationPath $destination
Remove-Item -LiteralPath $trustedZip
if (-not (Test-Path -LiteralPath (Join-Path $destination 'UsbGuard.Helper.exe') -PathType Leaf)) {
    throw 'Helper executable not found in package.'
}
# UTF-8 without BOM, suitable for System.Text.Json.
[IO.File]::WriteAllText((Join-Path $private 'baseline.json'), (ConvertTo-Json -InputObject $normalized -Compress), [Text.UTF8Encoding]::new($false))
$salt = New-Object byte[] 16
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
try { $rng.GetBytes($salt) } finally { $rng.Dispose() }
$bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($Password)
try {
    $plain = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
    $derive = [Security.Cryptography.Rfc2898DeriveBytes]::new($plain, $salt, 600000, [Security.Cryptography.HashAlgorithmName]::SHA256)
    try { $hash = $derive.GetBytes(32) } finally { $derive.Dispose() }
    $plain = $null
} finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
[IO.File]::WriteAllText((Join-Path $private 'password.verifier'), ([Convert]::ToBase64String($salt) + ':' + [Convert]::ToBase64String($hash)))
"Installed Helper at $destination for $($normalized.Count) approved disks."
