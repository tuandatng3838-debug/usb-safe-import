[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $ZipPath,

    [Parameter(Mandatory)]
    [ValidatePattern('^[0-9a-fA-F]{64}$')]
    [string] $ExpectedSha256
)

$ErrorActionPreference = 'Stop'
$zip = Get-Item -LiteralPath $ZipPath
if ($zip.PSIsContainer -or $zip.Extension -ine '.zip') {
    throw 'Select the original release ZIP.'
}
$sha256 = (Get-FileHash -LiteralPath $zip.FullName -Algorithm SHA256).Hash
if ($sha256 -ine $ExpectedSha256) {
    throw "Release ZIP SHA-256 mismatch. Observed $sha256."
}

$os = Get-CimInstance -ClassName Win32_OperatingSystem -Property Version,BuildNumber,LastBootUpTime
$edition = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' -Name EditionID).EditionID
$architecture = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
try {
    $principal = [Security.Principal.WindowsPrincipal]::new($identity)
    $elevated = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
} finally {
    $identity.Dispose()
}

$sandboxState = 'Unknown'
try {
    $feature = Get-CimInstance -ClassName Win32_OptionalFeature -Property InstallState -Filter "Name = 'Containers-DisposableClientVM'"
    switch ($feature.InstallState) {
        1 { $sandboxState = 'Enabled' }
        2 { $sandboxState = 'Disabled' }
        3 { $sandboxState = 'Absent' }
    }
} catch {
    Write-Verbose 'The Windows Sandbox feature state could not be read.'
}

$platform = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'Microsoft\Windows Defender\Platform'
$platformScanner = 'Unknown'
try {
    $platformScanner = 'Absent'
    if (Test-Path -LiteralPath $platform -PathType Container) {
        foreach ($directory in Get-ChildItem -LiteralPath $platform -Directory) {
            $version = $null
            if ([version]::TryParse($directory.Name.Split('-')[0], [ref]$version) -and
                (Test-Path -LiteralPath (Join-Path $directory.FullName 'MpCmdRun.exe') -PathType Leaf)) {
                $platformScanner = 'Present'
                break
            }
        }
    }
} catch {
    $platformScanner = 'Unknown'
}
$installedScanner = 'Unknown'
try {
    $installed = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'Windows Defender\MpCmdRun.exe'
    $installedScanner = if (Test-Path -LiteralPath $installed -PathType Leaf) { 'Present' } else { 'Absent' }
} catch {
    Write-Verbose 'The Defender path in Program Files could not be read.'
}

[pscustomobject]@{
    CollectedAtUtc = [DateTime]::UtcNow.ToString('o')
    ZipSha256 = $sha256
    WindowsEdition = $edition
    WindowsVersion = $os.Version
    WindowsBuild = $os.BuildNumber
    Architecture = $architecture
    LastBootUtc = $os.LastBootUpTime.ToUniversalTime().ToString('o')
    Elevated = $elevated
    SandboxInstallState = $sandboxState
    DefenderPlatformScanner = $platformScanner
    DefenderProgramFilesScanner = $installedScanner
}
