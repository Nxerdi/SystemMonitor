param(
    [switch]$SkipWeb,
    [switch]$SkipTests,
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

function Ensure-Tool($cmd, $hint) {
    if (-not (Get-Command $cmd -ErrorAction SilentlyContinue)) {
        Write-Error "$cmd not found in PATH. $hint"
    }
}

Ensure-Tool "dotnet" "Install .NET SDK 8: https://dot.net/v1/dotnet-install.ps1"
& "$root/tools/prepare-pawn.ps1" -Root $root

if (-not $SkipWeb) {
    if (Get-Command npm -ErrorAction SilentlyContinue) {
        Push-Location "$root\web"
        if (-not (Test-Path node_modules)) { npm install --no-audit --no-fund }
        npm run build
        $webBuild = $LASTEXITCODE
        Pop-Location
        # без этой проверки упавший tsc/vite остаётся незамеченным: publish кладёт
        # в exe ПРЕДЫДУЩИЙ wwwroot, и сборка выглядит успешной с устаревшим интерфейсом
        if ($webBuild -ne 0) { Write-Error "web build failed" }
    } else {
        if (-not (Test-Path "$root\src\SystemMonitor\wwwroot\index.html")) {
            Write-Error "npm not found and wwwroot is empty - cannot embed frontend."
        }
        Write-Warning "npm not found, using existing wwwroot"
    }
}

if (-not $SkipTests) {
    if (Get-Command npm -ErrorAction SilentlyContinue) {
        Push-Location "$root\web"
        npm test
        $webTests = $LASTEXITCODE
        Pop-Location
        if ($webTests -ne 0) { Write-Error "web tests failed" }
    }

    dotnet test "$root\src\SystemMonitor.Tests" -v q --nologo
    if ($LASTEXITCODE -ne 0) { Write-Error "tests failed" }
}

dotnet publish "$root\src\SystemMonitor\SystemMonitor.csproj" -c $Configuration -r win-x64 --nologo -o "$root\publish"
if ($LASTEXITCODE -ne 0) { Write-Error "publish failed" }

Write-Host ""
Write-Host "=== DONE ===" -ForegroundColor Green
Write-Host "Executable: $root\publish\SystemMonitor.exe"
Write-Host "Config:     $root\publish\config.json"
