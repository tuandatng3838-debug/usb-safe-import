#requires -Version 7.3
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)]
    [ValidateSet('build', 'test', 'plan', 'verify', 'full')]
    [string]$Action
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$testRunner = Join-Path $PSScriptRoot 'Test-Affected.ps1'

Push-Location -LiteralPath $root
try {
    if ($Action -in @('build', 'verify', 'full')) {
        & dotnet build UsbGuard/UsbGuard.csproj -c Release --nologo -v:minimal
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }

    if ($Action -ne 'build') {
        switch ($Action) {
            'plan' { & $testRunner -Plan }
            'full' { & $testRunner -Full }
            default { & $testRunner }
        }
        exit $LASTEXITCODE
    }
    exit 0
} finally {
    Pop-Location
}
