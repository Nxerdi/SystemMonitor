<#
    Собирает exe-установщик из готовой папки публикации.

    По умолчанию сначала делает полную сборку (build.ps1: web -> тесты -> publish),
    затем компилирует installer\SystemMonitor.iss в dist\SystemMonitor-<версия>-x64.exe.

    Требуется Inno Setup 6 (ISCC.exe). Ставится в профиль пользователя, без админа:
        innosetup-6.7.3.exe /VERYSILENT /CURRENTUSER /DIR="%LOCALAPPDATA%\Programs\Inno Setup 6"
    Скрипт ищет ISCC в PATH и в этом каталоге.

    Примеры:
        .\installer\build-installer.ps1                # полная сборка + установщик
        .\installer\build-installer.ps1 -SkipBuild     # только установщик из текущего publish
#>
param(
    [switch]$SkipBuild,
    [string]$Version,
    [string]$PublishDir,
    [string]$OutDir
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
if (-not $PublishDir) { $PublishDir = Join-Path $root "publish" }
if (-not $OutDir) { $OutDir = Join-Path $root "dist" }
$projectDir = Join-Path $root "installer"

# версия — единый источник <Version> в csproj; -Version нужен только чтобы переопределить её вручную
if (-not $Version) {
    $csproj = Join-Path $root "src\SystemMonitor\SystemMonitor.csproj"
    $Version = ([xml](Get-Content $csproj -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
    if (-not $Version) { throw "не нашёл <Version> в $csproj" }
}

if (-not $env:DOTNET_ROOT) { $env:DOTNET_ROOT = "$env:LOCALAPPDATA\Microsoft\dotnet" }
$env:Path = "$env:LOCALAPPDATA\Microsoft\dotnet;$env:LOCALAPPDATA\Programs\nodejs;$env:Path"

if (-not $SkipBuild) {
    Write-Host "=== сборка приложения ===" -ForegroundColor Cyan
    & (Join-Path $root "build.ps1")
    if ($LASTEXITCODE -ne 0) { throw "build.ps1 завершился с ошибкой" }
}

$exe = Join-Path $PublishDir "SystemMonitor.exe"
if (-not (Test-Path $exe)) { throw "не найден $exe — сначала выполните build.ps1" }
if (-not (Test-Path (Join-Path $PublishDir "wwwroot\index.html"))) {
    throw "не найден $PublishDir\wwwroot — фронтенд не собран"
}

# версия установщика и версия exe обязаны совпадать: иначе «Приложения и возможности»
# покажут одно, а About в дашборде — другое
$exeVersion = (Get-Item $exe).VersionInfo.FileVersion
if ($exeVersion -notlike "$Version*") {
    throw "версия exe ($exeVersion) не совпадает с версией установщика ($Version) — поправьте <Version> в SystemMonitor.csproj"
}

# --- ISCC ---

$iscc = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
if (-not $iscc) {
    $candidate = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    if (Test-Path $candidate) { $iscc = $candidate }
}
if (-not $iscc) {
    throw "не найден ISCC.exe (Inno Setup 6). Установите его — см. шапку этого скрипта."
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

Write-Host "=== ISCC ===" -ForegroundColor Cyan
& $iscc /Q "/DAppVersion=$Version" "/DSourceDir=$PublishDir" "/O$OutDir" (Join-Path $projectDir "SystemMonitor.iss")
if ($LASTEXITCODE -ne 0) { throw "ISCC завершился с ошибкой" }

$setup = Join-Path $OutDir "SystemMonitor-$Version-x64.exe"
if (-not (Test-Path $setup)) { throw "ISCC отработал, но $setup не появился" }

$size = [math]::Round((Get-Item $setup).Length / 1MB, 1)
Write-Host ""
Write-Host "=== ГОТОВО ===" -ForegroundColor Green
Write-Host "Установщик: $setup ($size МБ)"
Write-Host "Ставится в %LOCALAPPDATA%\Programs\SystemMonitor, права администратора не нужны."
Write-Host "Установка поверх MSI-версий 1.0.0-1.3.4 снимает их сама (config.json и автозапуск сохраняются)."
