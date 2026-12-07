[CmdletBinding()]
param([string]$OutputRoot = [System.IO.Path]::GetTempPath())

$ErrorActionPreference = 'Stop'
$runId = [guid]::NewGuid().ToString('N')
$root = Join-Path (Get-Item -LiteralPath $OutputRoot).FullName "UsbGuard-Smoke-$runId"
$mapped = Join-Path $root 'view'
[void][System.IO.Directory]::CreateDirectory($mapped)

Add-Type -AssemblyName System.Drawing
$picture = New-Object System.Drawing.Bitmap 128,128
try {
    $graphics = [System.Drawing.Graphics]::FromImage($picture)
    try {
        $graphics.Clear([System.Drawing.Color]::Navy)
        $graphics.FillEllipse([System.Drawing.Brushes]::Gold, 24, 24, 80, 80)
        $picture.Save((Join-Path $mapped 'sample.png'), [System.Drawing.Imaging.ImageFormat]::Png)
    } finally { $graphics.Dispose() }
} finally { $picture.Dispose() }

[xml]$profile = '<Configuration><VGpu>Disable</VGpu><AudioInput>Disable</AudioInput><VideoInput>Disable</VideoInput><PrinterRedirection>Disable</PrinterRedirection><ProtectedClient>Enable</ProtectedClient><Networking>Disable</Networking><ClipboardRedirection>Disable</ClipboardRedirection><MappedFolders><MappedFolder><HostFolder/><SandboxFolder>C:\UsbGuardView</SandboxFolder><ReadOnly>true</ReadOnly></MappedFolder></MappedFolders></Configuration>'
$profile.SelectSingleNode('//HostFolder').InnerText = $mapped
$configPath = Join-Path $root 'Smoke.wsb'
$profile.Save($configPath)
[pscustomobject]@{
    RunId = $runId
    Configuration = $configPath
    FixtureSHA256 = (Get-FileHash -LiteralPath (Join-Path $mapped 'sample.png')).Hash
}
