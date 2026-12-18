# Builds un-cloud for Windows and, when Inno Setup is installed, the installer.
# Run from anywhere:  powershell -ExecutionPolicy Bypass -File build\build.ps1
$ErrorActionPreference = "Stop"
$here = $PSScriptRoot
$root = Split-Path $here
$app = Join-Path $here "out\app"

# Rider can install the SDK for the current user only, where PATH does not point.
$userSdk = Join-Path $env:USERPROFILE ".dotnet"
if (Test-Path "$userSdk\sdk") {
    $env:PATH = "$userSdk;$env:PATH"
    $env:DOTNET_ROOT = $userSdk
}

if (Test-Path $app) { Remove-Item $app -Recurse -Force }

Write-Host "Publishing (self-contained, so .NET need not be installed on the target)..."
dotnet publish "$root\src\Cloud.Desktop\Cloud.Desktop.csproj" `
    -c Release -r win-x64 --self-contained true -o $app
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

$candidates = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
)
$iscc = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    Write-Host ""
    Write-Host "The app is published to: $app"
    Write-Host "For Setup.exe install Inno Setup 6 (free, https://jrsoftware.org/isdl.php) and run this script again."
    exit 0
}

& $iscc "$here\installer.iss"
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed" }
Write-Host ""
Write-Host "Done: $here\out\un-cloud-Setup-0.1.0.exe"
