<#
    TPMT installer build script
    Usage: powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1 [-Version 1.0.0]
           [-SkipPayload] [-SkipTestBuild] [-SkipPortable] [-Preview] [-SelfTest]

    Outputs:
      dist\TPMT-Setup-<version>-x64.exe          single-file installer with bundled runtime
      dist\TPMT-<version>-win-x64-portable.zip    portable package
      dist\SHA256SUMS.txt                        SHA-256 checksums
#>
param(
    [string]$Version = "",
    [switch]$SkipPayload,
    [switch]$SkipTestBuild,
    [switch]$SkipPortable,
    [switch]$Preview,
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
Set-Location $root

function Write-Step([string]$Text) {
    Write-Host ""
    Write-Host "==> $Text" -ForegroundColor Cyan
}

function Invoke-External([string]$File, [string[]]$Arguments, [string]$FailureText) {
    & $File @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$FailureText (exit code $LASTEXITCODE)" }
}

if (-not $Version) {
    $match = [regex]::Match((Get-Content (Join-Path $root 'Directory.Build.props') -Raw), '<Version>([^<]+)</Version>')
    if ($match.Success) { $Version = $match.Groups[1].Value } else { $Version = '1.0.0' }
}

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "Cannot find .NET Framework 4.x compiler: $csc" }

$sevenZip = 'C:\Program Files\7-Zip\7z.exe'
if (-not (Test-Path $sevenZip)) {
    $command = Get-Command 7z.exe -ErrorAction SilentlyContinue
    if ($command) { $sevenZip = $command.Source } else { throw '7-Zip (7z.exe) was not found. Please install 7-Zip first.' }
}

$icon = Join-Path $root 'src\TPMT.UI\Assets\tpmt.ico'
$logo = Join-Path $root 'src\TPMT.UI\Assets\tpmt-256.png'
$build = Join-Path $root 'installer\build'
New-Item -ItemType Directory -Force -Path $build | Out-Null

Write-Host "TPMT installer build - version $Version" -ForegroundColor White
Write-Host "Repository root: $root"
Write-Host "Compiler: $csc"
Write-Host "Compressor: $sevenZip"

if (-not (Test-Path (Join-Path $root 'dist\TPMT\TPMT.exe'))) {
    Write-Step 'Publishing application to dist/TPMT'
    Invoke-External 'powershell' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $root 'build.ps1'), '-NoTests') 'Application publish failed'
}

$stageRoot = Join-Path $build 'stage'
$stage = Join-Path $stageRoot 'TPMT'

$sharedSources = @(Get-ChildItem (Join-Path $root 'installer\Shared') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$setupSources = $sharedSources + @(Get-ChildItem (Join-Path $root 'installer\Setup') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$uninstallSources = $sharedSources + @(Get-ChildItem (Join-Path $root 'installer\Uninstall') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })

$references = @(
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.IO.Compression.dll',
    '/reference:System.IO.Compression.FileSystem.dll'
)

$logoResource = "/resource:$logo,TPMT.Setup.Logo.png"
$payload = Join-Path $build 'payload.zip'
$payloadResource = "/resource:$payload,TPMT.Setup.payload.zip"

function Invoke-Compiler {
    param(
        [string]$Output,
        [string]$Manifest,
        [string[]]$Sources,
        [string[]]$Resources
    )

    $arguments = @(
        '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001', '/warn:4', '/nowarn:0649',
        "/out:$Output", "/win32icon:$icon", "/win32manifest:$Manifest"
    )
    $arguments += $references
    if ($Resources) { $arguments += $Resources }
    $arguments += $Sources

    & $csc @arguments
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $Output" }
}

Write-Step 'Compiling uninstaller'
Invoke-Compiler -Output (Join-Path $build 'Uninstall.exe') -Manifest (Join-Path $root 'installer\Uninstall\app.manifest') -Sources $uninstallSources -Resources @($logoResource)
if (-not $SkipTestBuild) {
    Invoke-Compiler -Output (Join-Path $build 'UninstallTest.exe') -Manifest (Join-Path $root 'installer\Uninstall\app.test.manifest') -Sources $uninstallSources -Resources @($logoResource)
}

$needStage = (-not $SkipPayload -or -not (Test-Path $payload)) -or (-not $SkipPortable)
if ($needStage) {
    Write-Step 'Preparing release payload directory (README and LICENSE included)'
    if (Test-Path $stageRoot) { Remove-Item $stageRoot -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $stageRoot | Out-Null
    Copy-Item (Join-Path $root 'dist\TPMT') $stage -Recurse -Force
    if (Test-Path (Join-Path $root 'README.md')) {
        Copy-Item (Join-Path $root 'README.md') $stage -Force
    }
    if (Test-Path (Join-Path $root 'LICENSE')) {
        Copy-Item (Join-Path $root 'LICENSE') $stage -Force
    }
    if (Test-Path (Join-Path $root 'docs')) {
        Copy-Item (Join-Path $root 'docs\*') (Join-Path $stage 'docs') -Recurse -Force
    }
}

if (-not $SkipPayload -or -not (Test-Path $payload)) {
    Write-Step 'Building installer payload'
    Remove-Item $payload -Force -ErrorAction SilentlyContinue

    Push-Location $stage
    try {
        Invoke-External $sevenZip @('a', '-tzip', '-mx=5', '-mmt=on', $payload, '.\*') 'Compression failed'
    } finally {
        Pop-Location
    }

    Push-Location $build
    try {
        Invoke-External $sevenZip @('a', '-tzip', '-mx=5', '-mmt=on', $payload, 'Uninstall.exe') 'Adding uninstaller failed'
    } finally {
        Pop-Location
    }

    Invoke-External $sevenZip @('t', $payload) 'Payload verification failed'
}

if (-not (Test-Path $payload)) { throw 'Payload is missing. Re-run without -SkipPayload.' }
$payloadSize = [math]::Round((Get-Item $payload).Length / 1MB, 1)
Write-Host "Payload: $payload ($payloadSize MB)" -ForegroundColor DarkGray

Write-Step 'Compiling installer'
$setupExe = Join-Path $build 'TPMT-Setup.exe'
Invoke-Compiler -Output $setupExe -Manifest (Join-Path $root 'installer\Setup\app.manifest') -Sources $setupSources -Resources @($logoResource, $payloadResource)

$setupTestExe = $null
if (-not $SkipTestBuild) {
    Write-Step 'Compiling test installer (no elevation required)'
    $setupTestExe = Join-Path $build 'SetupTest.exe'
    Invoke-Compiler -Output $setupTestExe -Manifest (Join-Path $root 'installer\Setup\app.test.manifest') -Sources $setupSources -Resources @($logoResource, $payloadResource)
}

$setupOut = Join-Path $root "dist\TPMT-Setup-$Version-x64.exe"
Copy-Item $setupExe $setupOut -Force

$portableOut = Join-Path $root "dist\TPMT-$Version-win-x64-portable.zip"
if (-not $SkipPortable) {
    Write-Step 'Building portable package'
    Remove-Item $portableOut -Force -ErrorAction SilentlyContinue
    Push-Location $stageRoot
    try {
        Invoke-External $sevenZip @('a', '-tzip', '-mx=5', '-mmt=on', $portableOut, 'TPMT') 'Portable package failed'
    } finally {
        Pop-Location
    }
}

if ($Preview) {
    if (-not $setupTestExe) { throw 'UI preview requires the test installer. Re-run without -SkipTestBuild.' }
    Write-Step 'Rendering UI preview'
    $previewDir = Join-Path $build 'preview'
    if (Test-Path $previewDir) { Remove-Item $previewDir -Recurse -Force }
    $previewProcess = Start-Process -FilePath $setupTestExe -ArgumentList @("--preview=$previewDir", "--log=$(Join-Path $build 'preview.log')") -Wait -PassThru
    if ($previewProcess.ExitCode -ne 0) { throw "UI preview failed. See $(Join-Path $build 'preview.log')" }
    Write-Host "Preview: $previewDir" -ForegroundColor DarkGray
}

if ($SelfTest) {
    if (-not $setupTestExe) { throw 'Self-test requires the test installer. Re-run without -SkipTestBuild.' }
    Write-Step 'Silent install / uninstall self-test'
    $sandbox = Join-Path $build 'selftest-install'
    if (Test-Path $sandbox) { Remove-Item $sandbox -Recurse -Force }
    $installLog = Join-Path $build 'selftest-install.log'
    $uninstallLog = Join-Path $build 'selftest-uninstall.log'

    $installProcess = Start-Process -FilePath $setupTestExe -ArgumentList @('--test', "--dir=$sandbox", "--log=$installLog") -Wait -PassThru
    if ($installProcess.ExitCode -ne 0) { throw "Silent install self-test failed. See $installLog" }
    if (-not (Test-Path (Join-Path $sandbox 'TPMT.exe'))) { throw 'TPMT.exe is missing after silent install.' }
    if (-not (Test-Path (Join-Path $sandbox 'Uninstall.exe'))) { throw 'Uninstall.exe is missing after silent install.' }
    Write-Host "Install self-test passed: $sandbox" -ForegroundColor Green

    $uninstallProcess = Start-Process -FilePath (Join-Path $build 'UninstallTest.exe') -ArgumentList @('--test', "--dir=$sandbox", "--log=$uninstallLog") -Wait -PassThru
    if ($uninstallProcess.ExitCode -ne 0) { throw "Silent uninstall self-test failed. See $uninstallLog" }
    if (Test-Path $sandbox) { throw 'Directory still exists after silent uninstall.' }
    Write-Host 'Uninstall self-test passed.' -ForegroundColor Green
}

Write-Step 'Writing checksums'
$hashTargets = @($setupOut)
if (Test-Path $portableOut) { $hashTargets += $portableOut }
$lines = @()
foreach ($file in $hashTargets) {
    $hash = (Get-FileHash -Algorithm SHA256 $file).Hash.ToLowerInvariant()
    $lines += "$hash  $(Split-Path -Leaf $file)"
}
$hashFile = Join-Path $root 'dist\SHA256SUMS.txt'
Set-Content -Path $hashFile -Value $lines -Encoding ASCII

Write-Host ""
Write-Host "Build complete" -ForegroundColor Green
foreach ($file in $hashTargets) {
    $size = [math]::Round((Get-Item $file).Length / 1MB, 1)
    Write-Host ("  {0}  ({1} MB)" -f $file, $size) -ForegroundColor Green
}
Write-Host ("  {0}" -f $hashFile) -ForegroundColor Green
