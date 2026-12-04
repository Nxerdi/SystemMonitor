<#
    Собирает установщик SystemMonitor.Server (Inno Setup 6): публикует сервер и компилирует
    installer\SystemMonitor.Server.iss в dist\SystemMonitor.Server-<версия>-x64.exe.

    Версия берётся из <Version> в src\SystemMonitor.Server\SystemMonitor.Server.csproj и должна совпасть
    с версией exe (скрипт проверяет). Требуется Inno Setup 6 (ISCC.exe) — см. шапку build-installer.ps1.

    Примеры:
        .\installer\build-server-installer.ps1                  # тесты + публикация + установщик
        .\installer\build-server-installer.ps1 -SkipTests       # без прогона тестов
        .\installer\build-server-installer.ps1 -PublishDir C:\tmp\srv   # публиковать в другую папку
#>
param(
    [switch]$SkipTests,
    [string]$PublishDir,
    [string]$OutDir
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
if (-not $PublishDir) { $PublishDir = Join-Path $root "publish-server" }
if (-not $OutDir) { $OutDir = Join-Path $root "dist" }

if (-not $env:DOTNET_ROOT) { $env:DOTNET_ROOT = "$env:LOCALAPPDATA\Microsoft\dotnet" }
$env:Path = "$env:LOCALAPPDATA\Microsoft\dotnet;$env:Path"

$csproj = Join-Path $root "src\SystemMonitor.Server\SystemMonitor.Server.csproj"
$Version = ([xml](Get-Content $csproj -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $Version) { throw "не нашёл <Version> в $csproj" }

if (-not $SkipTests) {
    Write-Host "=== тесты сервера ===" -ForegroundColor Cyan
    dotnet test (Join-Path $root "src\SystemMonitor.Server.Tests") -v q --nologo
    if ($LASTEXITCODE -ne 0) { throw "тесты сервера упали" }
}

Write-Host "=== публикация сервера $Version ===" -ForegroundColor Cyan
if (Test-Path $PublishDir) { Remove-Item $PublishDir -Recurse -Force }
dotnet publish $csproj -c Release -r win-x64 --nologo -o $PublishDir
if ($LASTEXITCODE -ne 0) { throw "publish завершился с ошибкой" }

$exe = Join-Path $PublishDir "SystemMonitor.Server.exe"
if (-not (Test-Path $exe)) { throw "не найден $exe" }
$exeVersion = (Get-Item $exe).VersionInfo.FileVersion
if ($exeVersion -notlike "$Version*") { throw "версия exe ($exeVersion) не совпадает с <Version> ($Version)" }

$iscc = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
if (-not $iscc) {
    $candidate = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    if (Test-Path $candidate) { $iscc = $candidate }
}
if (-not $iscc) { throw "не найден ISCC.exe (Inno Setup 6)" }

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
Write-Host "=== ISCC ===" -ForegroundColor Cyan
& $iscc /Q "/DAppVersion=$Version" "/DSourceDir=$PublishDir" "/O$OutDir" (Join-Path $root "installer\SystemMonitor.Server.iss")
if ($LASTEXITCODE -ne 0) { throw "ISCC завершился с ошибкой" }

$setup = Join-Path $OutDir "SystemMonitor.Server-$Version-x64.exe"
if (-not (Test-Path $setup)) { throw "ISCC отработал, но $setup не появился" }
$size = [math]::Round((Get-Item $setup).Length / 1MB, 1)
Write-Host ""
Write-Host "=== ГОТОВО ===" -ForegroundColor Green
Write-Host "Установщик: $setup ($size МБ)"
Write-Host "Ставится в Program Files, нужны права администратора. Служба: SystemMonitorServer, порт по умолчанию 8086."
