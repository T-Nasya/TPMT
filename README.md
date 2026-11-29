# TPMT 权限管理工具

> Trantor Permission Management Tool · C# / .NET 8 / WPF

[![Build](https://github.com/T-Nasya/TPMT/actions/workflows/build.yml/badge.svg)](https://github.com/T-Nasya/TPMT/actions/workflows/build.yml)
[![Release](https://img.shields.io/github/v/release/T-Nasya/TPMT?sort=semver)](https://github.com/T-Nasya/TPMT/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

TPMT 用与 NSudo 相同的方式复制系统高权限进程的访问令牌，让普通程序以 **TrustedInstaller、SYSTEM、管理员或任意进程** 的身份运行；同时提供文件权限管理，可把文件或文件夹的访问权限精确设置为当前账户需要的级别。

![提权启动](docs/images/launch.png)

## 下载与安装

从 [Releases](https://github.com/T-Nasya/TPMT/releases/latest) 下载最新版本：

| 文件 | 说明 |
| --- | --- |
| `TPMT-Setup-1.0.0-x64.exe` | 推荐。单文件安装程序，已内置 .NET 8 运行时 |
| `TPMT-1.0.0-win-x64-portable.zip` | 便携版，解压后运行 `TPMT\TPMT.exe` |

安装程序会：

- 安装到 `%ProgramFiles%\TPMT`（可自定义）；
- 创建开始菜单快捷方式，可选创建桌面快捷方式；
- 可选安装 LocalSystem 常驻代理服务（服务用于 SYSTEM / TrustedInstaller 提权）；
- 注册标准卸载项，可从「设置 → 应用」或开始菜单卸载。

系统要求：**Windows 10 1809+ / Windows 11，x64**。

![安装程序](docs/images/setup.png)

### 静默安装

```powershell
.\TPMT-Setup-1.0.0-x64.exe /S --dir="D:\Apps\TPMT" --no-service
```

| 参数 | 说明 |
| --- | --- |
| `/S`、`--silent` | 静默安装，不显示界面 |
| `--dir=<路径>` | 指定安装目录 |
| `--no-desktop` | 不创建桌面快捷方式 |
| `--no-service` | 不安装常驻代理服务 |
| `--no-launch` | 安装完成后不启动 TPMT |

### 卸载

在「设置 → 应用」中找到 TPMT 卸载，或使用开始菜单中的「卸载 TPMT」。静默卸载：

```powershell
& "$env:ProgramFiles\TPMT\Uninstall.exe" /S --remove-data
```

> 卸载程序是安装目录中的 `Uninstall.exe`，会停止并删除代理服务、快捷方式与注册信息；`--remove-data` 会同时删除运行日志与个人设置。

![卸载程序](docs/images/uninstall.png)

## 功能

| 身份 | 说明 |
| --- | --- |
| TrustedInstaller | Windows 模块安装程序的服务令牌，可修改受保护的系统组件 |
| SYSTEM | 系统账户，可访问绝大多数内核对象与服务 |
| 管理员 | 当前账户的完整令牌（TPMT 已提权时即管理员子进程） |
| 完全态 | 由 TrustedInstaller 工作进程执行：优先 NtCreateToken；csrss 受保护时回退为 TI 令牌（全部特权启用），仅打开 cmd.exe |

**提权启动**：以 TrustedInstaller、SYSTEM、管理员或完全态身份启动程序，完全态仅允许打开 cmd.exe，启用前必须阅读安全说明并勾选确认；执行时会以 TrustedInstaller 身份启动独立工作进程；完全态下程序栏仅保留灰色的 cmd.exe，隐藏浏览与常用按钮。

**文件管理**：为所选文件或文件夹设置访问权限，勾选即允许、不勾选即拒绝：

- 授权对象可选：当前用户、Administrators、SYSTEM、TrustedInstaller；
- 完全控制、修改、读取和执行、读取、写入、特殊权限；
- 可接管所有者（把所有者改为当前账户，便于日后再次调整）；
- 可开启「仅保留所选权限项」，删除其他所有 ACE，只保留所选账户的勾选项；
- 可包含所有子项；
- 可一键恢复为从父级继承的权限。

![文件管理](docs/images/files.png)

**常驻代理服务**：以 LocalSystem 运行，负责令牌复制与交互会话切换，界面关闭后提权能力仍在。

**运行日志与诊断**：记录令牌来源、身份、命令行与退出码；诊断可检测 SYSTEM / TrustedInstaller 令牌是否可用。

## 快速开始

安装后从开始菜单启动 TPMT。首次启动会请求 UAC；进入管理员模式后会询问是否安装代理服务（LocalSystem 常驻，开机自启），也可以稍后在「设置」页安装。

从源码构建的产物位于 `dist/TPMT/`，已自带 .NET 运行时：

```powershell
.\dist\TPMT\TPMT.exe
```

### 从源码构建

需要 .NET 8 SDK：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

脚本会构建解决方案、运行自检，并发布自包含版本到 `dist/TPMT/`。

### 生成安装包

安装包由 `installer/` 下的独立构建脚本生成。需要：

- .NET 8 SDK（构建与发布主程序）；
- Windows 自带的 .NET Framework 4.8 编译器（`csc.exe`，用于编译安装/卸载程序）；
- [7-Zip](https://www.7-zip.org/)（默认路径 `C:\Program Files\7-Zip\7z.exe`）。

```powershell
powershell -ExecutionPolicy Bypass -File .\installer\build-installer.ps1
```

脚本会在 `dist/` 生成：

- `TPMT-Setup-<版本>-x64.exe`：单文件安装程序；
- `TPMT-<版本>-win-x64-portable.zip`：便携版；
- `SHA256SUMS.txt`：SHA-256 校验值。

调试选项：

```powershell
# 渲染五个安装向导页面到 installer/build/preview/*.png
powershell -File .\installer\build-installer.ps1 -SkipPayload -SkipPortable -Preview

# 编译测试版安装程序并执行静默安装 / 卸载自检
powershell -File .\installer\build-installer.ps1 -SkipPayload -SkipPortable -SelfTest
```

安装/卸载程序使用 Windows 自带的 .NET Framework 4.8，因此可以在安装 .NET 8 运行时之前运行；主程序仍为自包含发布，不需要用户安装 .NET。

## 使用说明

### 提权启动

1. 选择运行身份（默认 TrustedInstaller）；
2. 选择或输入程序路径；
3. 点击「启动」。

### 文件管理

1. 在目标区域左右两半中分别点击「选择文件」或「选择文件夹」；
2. 选择权限对象（当前用户 / Administrators / SYSTEM / TrustedInstaller）；
3. 勾选需要的权限；
4. 按需启用「接管所有者」「包含所有子项」「仅保留所选权限项」；
5. 点击「应用权限」；点击目标容器右上角「清除添加」可清空已选目标。

应用后会生成一条受保护的 DACL：所选账户按勾选获得权限，未勾选的以显式拒绝 ACE 写入（在属性 → 安全 → 拒绝 中可见）；SYSTEM 与 Administrators 默认保留完全控制（当它们就是授权对象时，按勾选授予）。若日后需要恢复，可点击「恢复继承权限」（等价于 `icacls <路径> /reset /T`）。

| 勾选项 | 对应权限 |
| --- | --- |
| 完全控制 | 全部权限，含更改权限与取得所有权 |
| 修改 | 读取、写入、执行、删除 |
| 读取和执行 | 读取内容、读取属性、运行程序 |
| 读取 | 查看内容与属性 |
| 写入 | 新建、修改、追加内容 |
| 特殊权限 | 删除、读取权限、更改权限、取得所有权、同步 |

> 提示：若取消勾选「特殊权限」，当前账户将无法再次修改该对象的权限，但「接管所有者」让你始终可以通过所有者身份恢复。
>
> 「仅保留所选权限项」会移除包括 SYSTEM 与 Administrators 在内的其他 ACE，仅保留所选账户的勾选项；所有者会自动改为当前账户，便于日后恢复。

## 原理

与 [NSudo](https://github.com/M2TeamArchived/NSudo) 相同的令牌复制链：

```
EnablePrivilege(SeDebugPrivilege)
OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, pid)
OpenProcessToken(TOKEN_DUPLICATE | TOKEN_QUERY | TOKEN_ASSIGN_PRIMARY)
DuplicateTokenEx(MAXIMUM_ALLOWED, SecurityImpersonation, TokenPrimary)
SetTokenInformation(TokenSessionId, 用户会话)      // 需要 SeTcb
CreateProcessAsUser(token, ...)                    // 需要 SeAssignPrimaryToken + SeIncreaseQuota
失败则 CreateProcessWithTokenW(...)                 // 需要 SeImpersonate，由 seclogon 代劳
```

文件权限通过 `SetNamedSecurityInfo` 重写 DACL：SDDL 为 `D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;<掩码>;;;<当前账户>）`，并在需要时使用 `SeTakeOwnership` 接管所有者。更多背景见 [Windows 权限原理](docs/Windows权限原理.md)。

## 界面

| 设置 | 运行日志 |
| --- | --- |
| ![设置](docs/images/settings.png) | ![日志](docs/images/log.png) |

「设置 → 关于 TPMT」显示完整名称 **Trantor Permission Management Tool**。

## 安全提示

- 以 SYSTEM / TrustedInstaller 启动的程序拥有极高权限，请只对你信任的程序使用。
- 文件管理会替换对象的 DACL；对系统目录或共享目录操作前请确认影响范围。
- **完全态**：该令牌拥有本机全部身份与全部特权（含 SeTcb、SeDebug、SeLoadDriver、SeCreateToken 等），其 cmd 窗口等同于整机控制权，请仅在本机、确需时使用，完成后立即关闭。
- 本项目未做代码签名，Windows SmartScreen 可能提示未知发布者；请核对发布页中的 `SHA256SUMS.txt`。
- 卸载代理服务后，SYSTEM / TrustedInstaller 启动将不可用（管理员与当前用户模式不受影响）。

## 目录结构

```
TPMT.sln
build.ps1                       构建 / 自检 / 发布脚本
installer/
  build-installer.ps1           安装包构建脚本
  Shared/                       安装与卸载共用：路径、注册表、服务、快捷方式、载荷解压
  Setup/                        安装程序（WinForms，.NET Framework 4.8）
  Uninstall/                    卸载程序
.github/
  workflows/build.yml           GitHub Actions：构建、上传产物、按标签发布
src/
  TPMT.Core/                    令牌、特权、进程启动、文件权限、IPC
    Interop/Native.cs           Win32 / ADVAPI32 / USERENV 互操作声明
    Security/TokenService.cs    特权启用、令牌获取与复制
    Security/ProcessLauncher.cs CreateProcessAsUser 启动器
    Security/ProcessInventory.cs 进程与令牌枚举
    Security/PermissionService.cs 文件 DACL 与所有者
    Broker/                     命名管道协议、服务端与客户端
    Service/                    服务安装、SCM 宿主、旧版迁移
  TPMT.Broker/                  LocalSystem 常驻代理 + 自检（--selftest）
  TPMT.UI/                      WPF 界面（浅色主题、原生标题栏）
docs/
  Windows权限原理.md             令牌、特权、会话、文件权限
  images/                       界面截图
```

## 自检

```powershell
dotnet .\src\TPMT.Broker\bin\Release\net8.0-windows\TPMT.Broker.dll --selftest
```

覆盖：特权启用、进程枚举、令牌获取（SYSTEM / TrustedInstaller）、进程创建、文件 DACL。普通权限下会跳过需要管理员的项目。

安装包自身的静默安装 / 卸载自检：

```powershell
powershell -File .\installer\build-installer.ps1 -SelfTest
```

## 开源许可

本项目以 [MIT License](LICENSE) 开源，版权归 **TPMT Project** 所有。你可以自由使用、修改、分发和用于商业项目，但需保留版权声明与许可声明。

欢迎提交 Issue 与 Pull Request。提交代码前请确保：

```powershell
dotnet build .\TPMT.sln -c Release
```

可以通过 GitHub Security Advisories 私密报告安全问题，参见 [SECURITY.md](SECURITY.md)。

## 参考

- [NSudo](https://github.com/M2TeamArchived/NSudo) —— 令牌复制与服务架构的参考实现（MIT）
- Microsoft Learn：Access Tokens、Privileges、CreateProcessAsUser、SetNamedSecurityInfo、Session 0 Isolation
