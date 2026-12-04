<#
    Собирает Linux-версию System Monitor: фронтенд -> тесты -> публикация linux-x64 -> пакеты в dist\
      dist\systemmonitor-<версия>-linux-x64.tar.gz   (архив + install.sh, любой дистрибутив)
      dist\systemmonitor_<версия>_amd64.deb          (Debian/Ubuntu/Mint…)

    Собирается на Windows (кросс-публикация), WSL не нужен: пакеты пишет installer\linux\build_packages.py на чистом Python.
    Версия берётся из <Version> в src\SystemMonitor.Linux\SystemMonitor.Linux.csproj.

    Примеры:
        .\installer\build-linux.ps1               # полная сборка с тестами
        .\installer\build-linux.ps1 -SkipTests    # без тестов (быстро, для проверки упаковки)
#>
param(
    [switch]$SkipWeb,
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)

if (-not $env:DOTNET_ROOT) { $env:DOTNET_ROOT = "$env:LOCALAPPDATA\Microsoft\dotnet" }
$env:Path = "$env:LOCALAPPDATA\Microsoft\dotnet;$env:LOCALAPPDATA\Programs\nodejs;$env:Path"

$csproj = Join-Path $root "src\SystemMonitor.Linux\SystemMonitor.Linux.csproj"
$version = ([xml](Get-Content $csproj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw "не найден <Version> в $csproj" }
Write-Host "=== System Monitor для Linux $version ===" -ForegroundColor Cyan

$python = (Get-Command python -ErrorAction SilentlyContinue).Source
if (-not $python) { throw "нужен python (3.8+) для сборки пакетов" }

if (-not $SkipWeb) {
    Write-Host "--- фронтенд ---" -ForegroundColor Cyan
    Push-Location "$root\web"
    if (-not (Test-Path node_modules)) { npm install --no-audit --no-fund; if ($LASTEXITCODE -ne 0) { throw "npm install не прошёл" } }
    npm run build
    $webBuild = $LASTEXITCODE
    Pop-Location
    # без этой проверки упавший tsc/vite остаётся незамеченным: в пакет уезжает ПРЕДЫДУЩИЙ wwwroot
    if ($webBuild -ne 0) { throw "сборка фронтенда не прошла" }
}
$web = Join-Path $root "src\SystemMonitor\wwwroot"
if (-not (Test-Path "$web\index.html")) { throw "нет $web\index.html" }

if (-not $SkipTests) {
    Write-Host "--- тесты ---" -ForegroundColor Cyan
    Push-Location "$root\web"; npm test; $t = $LASTEXITCODE; Pop-Location
    if ($t -ne 0) { throw "тесты фронтенда не прошли" }
    dotnet test "$root\src\SystemMonitor.Tests" -v q --nologo
    if ($LASTEXITCODE -ne 0) { throw "тесты приложения не прошли" }
    dotnet test "$root\src\SystemMonitor.Linux.Tests" -v q --nologo
    if ($LASTEXITCODE -ne 0) { throw "тесты Linux-версии не прошли" }
}

Write-Host "--- публикация linux-x64 ---" -ForegroundColor Cyan
$publish = Join-Path $root "publish-linux"
if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }
dotnet publish $csproj -c Release -r linux-x64 --nologo -o $publish
if ($LASTEXITCODE -ne 0) { throw "publish не прошёл" }

Write-Host "--- пакеты ---" -ForegroundColor Cyan
& $python "$root\installer\linux\build_packages.py" --publish $publish --web $web --version $version --out "$root\dist"
if ($LASTEXITCODE -ne 0) { throw "сборка пакетов не прошла" }

Write-Host ""
Write-Host "=== ГОТОВО ===" -ForegroundColor Green
Get-ChildItem "$root\dist" -Filter "systemmonitor*" | Select-Object Name, @{n='MB';e={[math]::Round($_.Length/1MB,1)}} | Format-Table -AutoSize
