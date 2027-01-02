[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if (Test-Path -LiteralPath $output) {
    throw "Choose a new output directory: $output"
}

Push-Location (Join-Path $PSScriptRoot '..')
try {
    dotnet publish UsbGuard/UsbGuard.csproj -c Release -r win-x64 --self-contained true -o $output
    if ($LASTEXITCODE -ne 0) { throw 'USB Guard publish failed.' }

    $worker = Join-Path $output 'Worker'
    dotnet publish UsbGuard.Worker/UsbGuard.Worker.csproj -c Release -r win-x64 --self-contained true -p:SatelliteResourceLanguages=en -o $worker
    if ($LASTEXITCODE -ne 0) { throw 'Worker publish failed.' }

    if (Get-ChildItem -LiteralPath $worker -Directory) {
        throw 'The Worker publish must contain files at the top level only.'
    }

    foreach ($binary in 'UsbGuard.exe', 'Worker/UsbGuard.Worker.exe') {
        if (-not (Test-Path -LiteralPath (Join-Path $output $binary) -PathType Leaf)) {
            throw "Publish output is missing $binary."
        }
    }

    foreach ($config in 'UsbGuard.runtimeconfig.json', 'Worker/UsbGuard.Worker.runtimeconfig.json') {
        $options = (Get-Content -LiteralPath (Join-Path $output $config) -Raw | ConvertFrom-Json).runtimeOptions
        if ($options.includedFrameworks.name -notcontains 'Microsoft.WindowsDesktop.App') {
            throw "$config does not describe a bundled Desktop Runtime."
        }
    }

    Get-ChildItem -LiteralPath $worker -File |
        Sort-Object Name |
        Select-Object -ExpandProperty Name |
        Set-Content -LiteralPath (Join-Path $worker 'worker-files.txt') -Encoding utf8
}
finally {
    Pop-Location
}
