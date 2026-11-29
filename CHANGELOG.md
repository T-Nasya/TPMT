# 更新日志

## 1.0.0 — 2026-11-29

首个开源版本。

### 主要功能

- 以 TrustedInstaller、SYSTEM、管理员或任意进程身份启动程序；
- 完全态：由 TrustedInstaller 工作进程创建高权限令牌，仅允许打开 cmd.exe；
- LocalSystem 常驻代理服务，界面关闭后提权能力仍然可用；
- 文件与文件夹 DACL 精确授权、所有者接管、仅保留所选权限项、继承恢复；
- 运行日志与 SYSTEM / TrustedInstaller 令牌诊断；
- 自包含发布，内置 .NET 8 运行时。

### 安装包

- 新增 `TPMT-Setup-1.0.0-x64.exe` 单文件安装程序：
  - 可选安装目录、桌面快捷方式与常驻代理服务；
  - 注册标准卸载项，支持静默安装与静默卸载；
  - 卸载时停止并删除代理服务、快捷方式与注册信息。
- 新增 `TPMT-1.0.0-win-x64-portable.zip` 便携版；
- 提供 `SHA256SUMS.txt` 校验值。

### 开源

- 以 MIT License 开源；
- 新增 GitHub Actions 工作流：构建、上传产物、按标签自动发布 Release。
