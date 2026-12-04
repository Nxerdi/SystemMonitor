param([string]$Root = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
dotnet restore "$Root/src/SystemMonitor/SystemMonitor.csproj" --nologo
if ($LASTEXITCODE -ne 0) { throw 'NuGet restore failed' }
$packageRoot = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget/packages' }
$dll = Get-Item (Join-Path $packageRoot 'librehardwaremonitorlib/0.9.6/runtimes/win-x64/lib/net8.0/LibreHardwareMonitorLib.dll') -ErrorAction SilentlyContinue
if (!$dll) { throw 'LibreHardwareMonitorLib 0.9.6 assembly not found' }
$assembly = [Reflection.Assembly]::LoadFrom($dll.FullName)
$output = Join-Path $Root 'src/SystemMonitor/Hardware/Native/Pawn/Blobs'
New-Item -ItemType Directory -Force $output | Out-Null
$count = 0
foreach ($resource in $assembly.GetManifestResourceNames()) {
    if ($resource -notmatch '\.PawnIo\.([A-Za-z0-9_]+)\.bin$') { continue }
    $name = $Matches[1]
    $inputStream = $assembly.GetManifestResourceStream($resource)
    try {
        $outputStream = [IO.File]::Create((Join-Path $output "$name.bin"))
        try { $inputStream.CopyTo($outputStream) } finally { $outputStream.Dispose() }
    } finally { $inputStream.Dispose() }
    $count++
}
if ($count -eq 0) { throw 'PawnIO resources not found; inspect the restored assembly' }
Write-Host "Prepared $count upstream PawnIO modules"
