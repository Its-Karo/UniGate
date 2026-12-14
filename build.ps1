param(
    [ValidateSet("windows", "android", "all")]
    [string]$Target = "windows",
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot
try {
    if ($Target -in "windows", "all") {
        dotnet test windows/UniGate.slnx -m:1 -c $Configuration
        if ($LASTEXITCODE) { throw "Windows tests failed" }

        if ($SelfContained) {
            dotnet publish windows/src/UniGate -c $Configuration -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o dist/windows-portable
            if ($LASTEXITCODE) { throw "Windows self-contained publish failed" }
            $test = Start-Process -FilePath ".\dist\windows-portable\UniGate.exe" -ArgumentList "--selftest" -WindowStyle Hidden -Wait -PassThru
            if ($test.ExitCode) { throw "Windows self-test failed" }
            Write-Host "Windows portable build ready in dist/windows-portable"
        }
        else {
            dotnet publish windows/src/UniGate -c $Configuration -o dist/windows --no-restore -p:DebugType=None
            if ($LASTEXITCODE) { throw "Windows publish failed" }
            $test = Start-Process -FilePath ".\dist\windows\UniGate.exe" -ArgumentList "--selftest" -WindowStyle Hidden -Wait -PassThru
            if ($test.ExitCode) { throw "Windows self-test failed" }
            Write-Host "Windows build ready in dist/windows"
        }
    }

    if ($Target -in "android", "all") {
        & .\android\gradlew.bat -p android testDebugUnitTest assembleDebug
        if ($LASTEXITCODE) { throw "Android build failed" }
        New-Item -ItemType Directory -Force -Path dist | Out-Null
        Copy-Item android/app/build/outputs/apk/debug/app-debug.apk dist/UniGate-debug.apk -Force
    }
}
finally {
    Pop-Location
}
