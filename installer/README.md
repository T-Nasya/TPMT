# TPMT 安装程序

本目录包含 TPMT 的 Windows 安装程序与卸载程序。安装包是单个 EXE，内嵌完整的自包含应用载荷（约 60 MB 压缩）。

界面采用 macOS 安装器式的浅色设计：左侧步骤栏、系统字体层级、圆角卡片、Apple 风格开关、键盘焦点环与可展开的安装日志。安装程序基于 Windows 自带的 .NET Framework 4.8，因此不需要额外运行时。

## 为什么不用 Inno Setup / WiX

安装程序只依赖 Windows 自带的 .NET Framework 4.8 与 `csc.exe`，因此构建环境不需要额外安装任何打包工具（除了压缩载荷用的 7-Zip）。源码可以直接用仓库中的脚本重新构建，便于审计与复现。

## 结构

```
installer/
  build-installer.ps1     构建脚本
  Shared/
    Common.cs             安装/卸载共用：目录、注册表、服务、快捷方式、载荷解压
    Theme.cs              配色与自绘控件（按钮、进度条、侧边栏）
  Setup/
    Program.cs            入口、命令行解析、静默安装
    InstallerForm.cs      五页安装向导（欢迎、许可、选项、进度、完成）
    app.manifest          请求管理员权限、DPI 感知
    app.test.manifest     测试构建（asInvoker）
  Uninstall/
    Program.cs            入口、静默卸载
    UninstallForm.cs      卸载界面
    app.manifest          请求管理员权限
    app.test.manifest     测试构建（asInvoker）
```

## 构建

```powershell
powershell -ExecutionPolicy Bypass -File .\installer\build-installer.ps1
```

需要：

- .NET 8 SDK；
- Windows 自带的 .NET Framework 4.8 `csc.exe`（`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`）；
- 7-Zip（`C:\Program Files\7-Zip\7z.exe`）。

如果 `dist/TPMT/` 不存在，脚本会自动调用仓库根目录的 `build.ps1 -NoTests` 完成发布。

参数：

| 参数 | 说明 |
| --- | --- |
| `-SkipPayload` | 复用已有的 `installer/build/payload.zip` |
| `-SkipTestBuild` | 不编译 `SetupTest.exe` / `UninstallTest.exe` |
| `-SkipPortable` | 不生成便携版 ZIP |
| `-Preview` | 离屏渲染五个向导页面到 `installer/build/preview/` |
| `-SelfTest` | 用测试安装程序执行静默安装与卸载 |

## 安装行为

1. 校验目标目录，停止正在运行的 `TPMT.exe` 与代理服务；
2. 解压内嵌载荷到安装目录；
3. 写入 `Uninstall.exe`、开始菜单快捷键、可选桌面快捷方式；
4. 写入 `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\TPMT`；
5. 可选执行 `TPMT.Broker.exe --install` 安装 LocalSystem 代理服务。

默认安装到 `%ProgramFiles%\TPMT`。所有步骤写入 `%TEMP%\TPMT-Setup-*.log`。

## 卸载行为

1. 关闭 `TPMT.exe`；
2. 停止并删除 `TPMTBroker` 服务；
3. 删除开始菜单、桌面快捷方式；
4. 删除卸载注册项；
5. 删除安装目录；若卸载程序自身仍占用目录，则启动临时批处理在退出后清理；
6. 可选删除 `%ProgramData%\TPMT` 与 `%AppData%\TPMT`。

## 静默模式

安装：

```powershell
.\TPMT-Setup-1.0.0-x64.exe /S --dir="D:\Apps\TPMT" --no-service
```

卸载：

```powershell
& "$env:ProgramFiles\TPMT\Uninstall.exe" /S --remove-data
```

测试模式（asInvoker，不写注册表、不建快捷方式、不安装服务）：

```powershell
.\installer\build\SetupTest.exe --test --dir=.\installer\build\sandbox
.\installer\build\UninstallTest.exe --test --dir=.\installer\build\sandbox
```

## 签名

当前版本未做代码签名，Windows SmartScreen 可能提示“未知发布者”。发布页提供 `SHA256SUMS.txt`，请在运行前核对：

```powershell
Get-FileHash .\TPMT-Setup-1.0.0-x64.exe -Algorithm SHA256
```
