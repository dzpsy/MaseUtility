param(
    [string]$Version = "0.10.2-alpha"
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root "Win11GamingOptimizer\Win11GamingOptimizer.csproj"
$publishDir = Join-Path $root "publish"
$issPath = Join-Path $root "installer\MaseUtility.iss"

$running = Get-Process MaseUtility -ErrorAction SilentlyContinue
if ($running) {
    throw "MaseUtility.exe is currently running (PID $($running.Id -join ', ')). Close it before building."
}

Write-Host "==> Publishing MaseUtility.exe ($Version)..." -ForegroundColor Cyan
dotnet publish $proj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:EnableCompressionInSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -o $publishDir
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

$isccCandidates = @(
    (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
    (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"),
    (Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe")
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) not found. Install it with: winget install JRSoftware.InnoSetup"
}

Write-Host "==> Building installer with Inno Setup ($iscc)..." -ForegroundColor Cyan
& $iscc "/DAppVersion=$Version" $issPath
if ($LASTEXITCODE -ne 0) {
    throw "ISCC.exe failed with exit code $LASTEXITCODE."
}

$portableExe = Join-Path $publishDir "MaseUtility.exe"
$setupExe = Join-Path $publishDir "MaseUtility-Setup-$Version.exe"
if (-not (Test-Path $portableExe)) { throw "Missing $portableExe" }
if (-not (Test-Path $setupExe)) { throw "Missing $setupExe" }

$portableHash = (Get-FileHash $portableExe -Algorithm SHA256).Hash.ToLower()
$setupHash = (Get-FileHash $setupExe -Algorithm SHA256).Hash.ToLower()

$sumsPath = Join-Path $publishDir "SHA256SUMS.txt"
@(
    "$portableHash  MaseUtility.exe"
    "$setupHash  MaseUtility-Setup-$Version.exe"
) | Set-Content -Path $sumsPath -Encoding ascii

$portableMb = [Math]::Round((Get-Item $portableExe).Length / 1MB, 1)
$setupMb = [Math]::Round((Get-Item $setupExe).Length / 1MB, 1)
Write-Host "==> Done:" -ForegroundColor Green
Write-Host "    Portable: $portableExe ($portableMb MB, $portableHash)"
Write-Host "    Setup:    $setupExe ($setupMb MB, $setupHash)"
Write-Host "    Sums:     $sumsPath"

