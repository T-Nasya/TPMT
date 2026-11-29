<#
    TPMT 权限管理工具 · 构建脚本
    用法： powershell -ExecutionPolicy Bypass -File build.ps1 [-NoTests] [-FrameworkDependent]
#>
param(
    [switch]$NoTests,
    [switch]$FrameworkDependent
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

# 定位 .NET SDK
$dotnet = $null
$candidates = @(
    $env:DOTNET_ROOT,
    'C:\Users\Trantor\.dotnet',
    'C:\Program Files\dotnet'
) | Where-Object { $_ -and (Test-Path (Join-Path $_ 'dotnet.exe')) }

if ($candidates.Count -gt 0) { $dotnet = Join-Path $candidates[0] 'dotnet.exe' }
if (-not $dotnet) { $dotnet = 'dotnet' }

Write-Host "使用 SDK: $dotnet" -ForegroundColor Cyan
& $dotnet --version

$common = @('-c', 'Release', '-v', 'm')
if (-not $FrameworkDependent) {
    # 多文件自包含发布：不依赖单文件解包，服务与杀软环境更稳定
    $common += @('-r', 'win-x64', '--self-contained', 'true', '-p:DebugType=none')
}

Write-Host ""
Write-Host "[1/4] 构建解决方案" -ForegroundColor Cyan
& $dotnet build (Join-Path $root 'TPMT.sln') -c Release -v m
if ($LASTEXITCODE -ne 0) { throw "构建失败" }

if (-not $NoTests) {
    Write-Host ""
    Write-Host "[2/4] 运行核心能力自检" -ForegroundColor Cyan
    $brokerDll = Join-Path $root 'src\TPMT.Broker\bin\Release\net8.0-windows\TPMT.Broker.dll'
    & $dotnet $brokerDll --selftest
    if ($LASTEXITCODE -ne 0) { Write-Warning "自检未全部通过（普通权限下部分项目会被跳过）" }
} else {
    Write-Host ""
    Write-Host "[2/4] 已跳过自检" -ForegroundColor DarkGray
}

$dist = Join-Path $root 'dist\TPMT'
if (Test-Path $dist) { Remove-Item -Recurse -Force $dist }
New-Item -ItemType Directory -Force -Path $dist | Out-Null

Write-Host ""
Write-Host "[3/4] 发布代理服务（TPMT.Broker）" -ForegroundColor Cyan
& $dotnet publish (Join-Path $root 'src\TPMT.Broker\TPMT.Broker.csproj') @common -o $dist
if ($LASTEXITCODE -ne 0) { throw "代理服务发布失败" }

Write-Host ""
Write-Host "[4/4] 发布主程序（TPMT）" -ForegroundColor Cyan
& $dotnet publish (Join-Path $root 'src\TPMT.UI\TPMT.UI.csproj') @common -o $dist
if ($LASTEXITCODE -ne 0) { throw "主程序发布失败" }

Copy-Item (Join-Path $root 'README.md') $dist -ErrorAction SilentlyContinue
Copy-Item (Join-Path $root 'docs') $dist -Recurse -ErrorAction SilentlyContinue

# 若构建目录继承了 Low 完整性标签，产物会以低完整性运行而无法写入 ProgramData / TEMP。
# 发布完成后把完整性级别统一提升到 Medium（文件内容不变，仅调整标签）。
try { & icacls $dist /setintegritylevel "(OI)(CI)Medium" /T /C /Q | Out-Null } catch { Write-Warning "无法调整发布目录的完整性级别" }

$size = [math]::Round(((Get-ChildItem $dist -Recurse -File | Measure-Object Length -Sum).Sum / 1MB), 1)
Write-Host ""
Write-Host "完成：$dist  ($size MB)" -ForegroundColor Green
Write-Host "直接运行： $dist\TPMT.exe" -ForegroundColor Green