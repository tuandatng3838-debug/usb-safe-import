#Requires -RunAsAdministrator
param(
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory)][string]$Sha256,
    [Parameter(Mandatory)][string]$CallerUser,
    [Parameter(Mandatory)][string]$ApprovedInstanceId
)
$ErrorActionPreference = 'Stop'
$name = 'UsbGuardImportService'
$install = Join-Path $env:ProgramFiles 'UsbGuard Import Service'
if (Test-Path -LiteralPath $install) { throw 'Import service directory already exists.' }
if (Get-Service -Name $name -ErrorAction SilentlyContinue) { throw 'Import service is already installed.' }
if ((Get-FileHash -LiteralPath $Package).Hash -ne $Sha256) { throw 'Import service package hash mismatch.' }
$caller = Get-LocalUser -Name $CallerUser
$target = Get-PnpDevice -PresentOnly | Where-Object { $_.InstanceId -eq $ApprovedInstanceId -and $_.InstanceId -like 'USBSTOR\DISK*' -and $_.Status -eq 'OK' }
if (@($target).Count -ne 1) { throw 'Approve exactly one present USB storage instance.' }

New-Item -ItemType Directory -Path $install | Out-Null
$resolved = (Resolve-Path -LiteralPath $install).ProviderPath
if ($resolved -ne $install) { throw 'Unexpected installation directory.' }
$installed = $false
try {
    & icacls.exe $install /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-19:(OI)(CI)RX'
    if ($LASTEXITCODE -ne 0) { throw 'Failed to protect service binaries.' }
    Expand-Archive -LiteralPath $Package -DestinationPath $install
    $data = Join-Path $install 'Data'
    New-Item -ItemType Directory -Path $data | Out-Null
    & icacls.exe $data /grant:r '*S-1-5-19:(OI)(CI)M'
    if ($LASTEXITCODE -ne 0) { throw 'Failed to protect service data.' }
    @{ CallerSid = $caller.SID.Value; ApprovedInstanceId = $target.InstanceId } |
        ConvertTo-Json -Compress | Set-Content -LiteralPath (Join-Path $install 'config.json') -Encoding UTF8
    $exe = Join-Path $install 'UsbGuard.ImportService.exe'
    if (!(Test-Path -LiteralPath $exe)) { throw 'Import service executable missing.' }
    & sc.exe create $name binPath= ('"{0}"' -f $exe) obj= 'NT AUTHORITY\LocalService' start= demand
    if ($LASTEXITCODE -ne 0) { throw 'Failed to register service.' }
    $installed = $true
    Start-Service -Name $name
    Get-Service -Name $name
} catch {
    if ($installed) {
        Stop-Service -Name $name -ErrorAction SilentlyContinue
        & sc.exe delete $name
    }
    Remove-Item -LiteralPath $resolved -Recurse -Force
    throw
}
