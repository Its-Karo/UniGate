<#
.SYNOPSIS
    UniGate Multi-Platform Master Build Script.
    Builds Windows, Android, or both native clients.
#>
param(
    [ValidateSet("all", "windows", "android")]
    [string]$Target = "all",
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$RootDir = Split-Path -Parent $MyInvocation.MyCommand.Path

# Set Java Home if missing
if (-not $env:JAVA_HOME -or -not (Test-Path "$env:JAVA_HOME\bin\java.exe")) {
    $candidates = @(
        "C:\Program Files\Android\openjdk\jdk-21.0.8",
        "C:\Program Files\Java\jdk-21",
        "C:\Program Files\Java\jdk-17"
    )
    foreach ($cand in $candidates) {
        if (Test-Path "$cand\bin\java.exe") {
            $env:JAVA_HOME = $cand
            $env:PATH = "$cand\bin;$env:PATH"
            break
        }
    }
}

Write-Host "=============================================" -ForegroundColor Cyan
Write-Host "   UniGate Multi-Platform Build System       " -ForegroundColor Cyan
Write-Host "=============================================" -ForegroundColor Cyan
Write-Host "Target: $Target | Config: $Configuration" -ForegroundColor Gray

# ----------------- WINDOWS BUILD -----------------
if ($Target -eq "all" -or $Target -eq "windows") {
    Write-Host "`n[1/2] Building Native Windows Client..." -ForegroundColor Yellow
    $winDir = "$RootDir\worktrees\windows"
    if (Test-Path "$winDir\src\UniGate\UniGate.csproj") {
        Set-Location $winDir
        dotnet publish src/UniGate/UniGate.csproj -c $Configuration -o dist
        if ($LASTEXITCODE -eq 0 -and (Test-Path "$winDir\dist\UniGate.exe")) {
            Write-Host "--> Windows binary: $winDir\dist\UniGate.exe" -ForegroundColor Green
            # Run Self-Test
            $p = Start-Process -FilePath "$winDir\dist\UniGate.exe" -ArgumentList "--selftest" -Wait -PassThru
            if ($p.ExitCode -eq 0) {
                Write-Host "--> Windows Self-Test: PASSED!" -ForegroundColor Green
            } else {
                Write-Host "--> Windows Self-Test: FAILED (ExitCode $($p.ExitCode))" -ForegroundColor Red
            }
        } else {
            Write-Host "--> Windows Build Failed!" -ForegroundColor Red
        }
    } else {
        Write-Host "--> Windows source directory not found at $winDir" -ForegroundColor Red
    }
}

# ----------------- ANDROID BUILD -----------------
if ($Target -eq "all" -or $Target -eq "android") {
    Write-Host "`n[2/2] Building Native Android Client..." -ForegroundColor Yellow
    $androidDir = "$RootDir\worktrees\android"
    if (Test-Path "$androidDir\gradlew.bat") {
        Set-Location $androidDir
        & "$androidDir\gradlew.bat" assembleDebug
        $apk = "$androidDir\app\build\outputs\apk\debug\app-debug.apk"
        if (Test-Path $apk) {
            Write-Host "--> Android APK generated: $apk" -ForegroundColor Green
        }
    } else {
        Write-Host "--> Android project not found at $androidDir" -ForegroundColor Red
    }
}

Set-Location $RootDir
Write-Host "`n=============================================" -ForegroundColor Cyan
Write-Host "   Build Finished!                           " -ForegroundColor Cyan
Write-Host "=============================================" -ForegroundColor Cyan
