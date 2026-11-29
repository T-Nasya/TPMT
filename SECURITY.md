# 安全政策

TPMT 能以 TrustedInstaller、SYSTEM 和任意进程的令牌启动程序，并能重写文件系统访问控制列表（DACL）。因此，任何缺陷都可能造成本机权限提升或数据访问风险，我们非常重视安全报告。

## 报告漏洞

请**不要**通过公开 Issue 披露安全漏洞。请使用 GitHub 的私密漏洞报告功能：

- 打开 <https://github.com/T-Nasya/TPMT/security/advisories/new>
- 或通过仓库的 **Security → Advisories → Report a vulnerability** 提交。

报告中请尽量包含：

- 受影响版本；
- 复现步骤或最小复现工程；
- 影响范围（例如：权限提升、任意文件写入、DACL 泄漏）；
- 你期望的修复方式。

我们会在确认问题后尽快回复，并在修复版本发布时致谢（如你愿意）。

## 支持范围

| 版本 | 支持 |
| --- | --- |
| 1.0.x | 是 |
| 更早版本 | 否 |

## 安全使用建议

- 仅从本仓库的 Releases 页面下载安装包，并核对 `SHA256SUMS.txt`。
- 不要以 SYSTEM / TrustedInstaller 身份运行来源不明的程序。
- 「完全态」等同于整机控制权，仅在确需时使用，用完立即关闭。
- 在修改系统目录或共享目录的权限前，确认影响范围并准备恢复方案。
