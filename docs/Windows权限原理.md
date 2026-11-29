# Windows 权限原理：令牌与提权

本文是 TPMT 提权启动功能的背景知识：进程身份由什么决定、如何复制一个高权限身份，以及为什么需要常驻服务。

## 1. 访问令牌（Access Token）

进程启动时，内核会为它绑定一个**主令牌**，其中包含：

| 字段 | 含义 |
| --- | --- |
| User SID | 账户身份（如 NT AUTHORITY\SYSTEM、NT SERVICE\TrustedInstaller） |
| Groups | 所属组，含 deny-only 组 |
| Privileges | 特权列表及启用状态 |
| Integrity Level | 完整性级别（Low / Medium / High / System） |
| Session ID | 终端会话，决定进程在哪个桌面显示 |
| Elevation | 是否已提升（UAC 过滤令牌） |

UAC 打开时，管理员登录会得到两个令牌：**过滤令牌**（Medium 完整性、Administrators 组为 deny-only）与**完整令牌**（High 完整性）。whoami /groups 中的 "Group used for deny only" 即过滤令牌。

## 2. 特权（Privilege）

特权是绕过常规访问检查的能力，默认禁用，需要 AdjustTokenPrivileges 显式启用。

| 特权 | 作用 | 谁拥有 |
| --- | --- | --- |
| SeDebugPrivilege | 打开任意进程的句柄与令牌 | 管理员、SYSTEM |
| SeAssignPrimaryTokenPrivilege | 把主令牌分配给新进程 | 管理员、SYSTEM |
| SeIncreaseQuotaPrivilege | 为新进程调整配额 | 管理员、SYSTEM |
| SeTcbPrivilege | 修改令牌会话、伪造令牌 | SYSTEM |
| SeImpersonatePrivilege | 模拟其他用户（seclogon 依赖它） | 管理员、SYSTEM |

关键差异：普通管理员缺少 SeTcbPrivilege，无法把 SYSTEM / TrustedInstaller 令牌的 Session ID 改为用户会话。

## 3. 会话与桌面

服务运行在 Session 0；进程显示在哪个桌面由**令牌的 Session ID** 决定，而不是父进程。

- 直接把 TrustedInstaller 令牌交给 CreateProcessAsUser，子进程会落在 Session 0，用户看不见；
- 修改令牌会话需要 SetTokenInformation(TokenSessionId)，要求 SeTcbPrivilege；
- 普通管理员没有该特权，**LocalSystem 服务有**。

因此 TPMT 的架构是：

    TPMT.exe（管理员 UI）
        │ 命名管道
        ▼
    TPMT.Broker.exe（LocalSystem 服务）
        ├─ 选择来源进程并打开其令牌（SeDebug）
        ├─ DuplicateTokenEx(TokenPrimary)
        ├─ SetTokenInformation(TokenSessionId = 活动控制台会话)
        ├─ CreateEnvironmentBlock（借用登录用户环境）
        └─ CreateProcessAsUser(lpDesktop = winsta0\default)

若令牌会话无法切换，启动器会优先尝试 CreateProcessWithTokenW：由 seclogon 服务代为创建进程，进程落在调用方会话。

## 4. 令牌复制步骤

    EnablePrivilege(SeDebugPrivilege)
    OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, pid)
    OpenProcessToken(TOKEN_DUPLICATE | TOKEN_QUERY | TOKEN_ASSIGN_PRIMARY)
    DuplicateTokenEx(MAXIMUM_ALLOWED, SecurityImpersonation, TokenPrimary)
    SetTokenInformation(TokenSessionId, 用户会话)
    CreateProcessAsUser(token, ...)
    失败则 CreateProcessWithTokenW(token, ...)

DuplicateTokenEx 把**模拟令牌**转换为可分配给进程的**主令牌**；新进程完全继承目标令牌的 SID、组、特权与完整性级别。

## 5. TrustedInstaller 说明

传统上 TrustedInstaller.exe 以 NT SERVICE\TrustedInstaller 运行；较新的 Windows 版本中该服务配置为 LocalSystem，进程令牌的用户是 SYSTEM，但令牌的**组**里仍包含 TrustedInstaller 服务 SID（S-1-5-80-956008885-...）。TPMT 以“服务 SID 是否在令牌组中”判断该令牌是否具备 TrustedInstaller 权限。

## 6. 文件权限（DACL）

每个文件或文件夹都有一个安全描述符，其中的 **DACL** 是一组 ACE，决定谁能做什么。ACE 分 Allow（允许）与 Deny（拒绝）两类，拒绝优先。

| 基本权限 | 掩码 | 包含 |
| --- | --- | --- |
| 完全控制 | 0x1F01FF | 全部权限，含更改权限与取得所有权 |
| 修改 | 0x1301BF | 读取、写入、执行、删除 |
| 读取和执行 | 0x1200A9 | 读取内容、读取属性、运行程序 |
| 读取 | 0x120089 | 查看内容与属性 |
| 写入 | 0x120116 | 新建、修改、追加内容 |
| 特殊权限 | 0x1F0000 | 删除、读取权限、更改权限、取得所有权、同步 |

TPMT 的权限对象可以是当前用户、Administrators、SYSTEM 或 TrustedInstaller：写入的 DACL 只包含所选对象的允许 ACE（以及 SYSTEM、Administrators 的管理 ACE）；所选对象是 SYSTEM 或 Administrators 时，改为按勾选授予。

**所有者**始终拥有隐式的 READ_CONTROL 与 WRITE_DAC 权限，因此只要接管了所有者，即使 DACL 拒绝也能把权限改回来。

未勾选的权限会写成**显式拒绝 ACE**，与文件属性 → 安全 → 拒绝 中的条目对应；勾选项对应允许 ACE。

**独占模式**（仅保留所选权限项）写入只包含所选账户 ACE 的 DACL，移除包括 SYSTEM 与 Administrators 在内的其他 ACE；所有者仍改为操作者，便于恢复。

**继承**：文件夹上的 ACE 带 OI（对象继承）与 CI（容器继承）标志时会传播给子项。TPMT 写入受保护的 DACL（D:P），用显式 ACE 取代继承；「恢复继承权限」通过 icacls /reset /T 重新计算继承。

**所有权**：SetNamedSecurityInfo(OWNER_SECURITY_INFORMATION) 需要 SeRestorePrivilege 或 SeTakeOwnershipPrivilege，只有管理员 / SYSTEM 令牌拥有。

## 7. 安全边界

- 以 SYSTEM / TrustedInstaller 启动的程序拥有系统级权限，等同管理员亲手执行；
- 命令行走 CreateProcessAsUser 创建，不经过 Shell，不会解析 .lnk 快捷方式；
- 代理服务的命名管道仅接受管理员客户端；非管理员只能查询状态与日志。


## 8. 完全态令牌（NtCreateToken）

《令牌.md》描述的方式：lsass / csrss 的主令牌持有 SeCreateTokenPrivilege；通过 OpenProcess → OpenProcessToken → DuplicateTokenEx 取得其模拟令牌，ImpersonateLoggedOnUser 后启用 SeCreateTokenPrivilege，再调用 NtCreateToken 创建新令牌。

TPMT 的实现（FullTokenService）：

1. 打开活动会话的 csrss.exe，复制其令牌并模拟；
2. 在线程令牌上启用 SeCreateTokenPrivilege（以及 SeTcbPrivilege）；
3. NtCreateToken 创建主令牌：
   - 用户：S-1-5-18（SYSTEM）；
   - 组：SYSTEM、Administrators、Users、Authenticated Users、Everyone、INTERACTIVE、CONSOLE LOGON、TrustedInstaller、System 完整性标签；
   - 特权：本机全部可用特权，全部启用；
   - 所有者：Administrators；主组：SYSTEM；
4. SetTokenInformation(TokenSessionId) 把令牌切换到交互会话；
5. CreateProcessAsUser 仅启动 cmd.exe。

TPMT 以 **TrustedInstaller** 身份启动独立工作进程执行上述流程。lsass 在 RunAsPPL 下不可访问，因此使用 csrss；若 csrss 同样受保护（PPL）导致无法取得 SeCreateTokenPrivilege，则回退为 TrustedInstaller 令牌并启用其全部特权，再启动 cmd.exe；启动结果中会标注实际使用的令牌来源。该令牌等同于整机控制权，仅应在完全信任的本机环境中使用。

## 9. 实现位置

| 机制 | 代码 |
| --- | --- |
| 特权启用 | Security/TokenService.cs · EnablePrivilege |
| 令牌获取与复制 | Security/TokenService.cs · Acquire / DuplicatePrimary |
| 进程创建 | Security/ProcessLauncher.cs |
| 进程与令牌枚举 | Security/ProcessInventory.cs |
| 文件权限 | Security/PermissionService.cs |
| 完全态令牌 | Security/FullTokenService.cs |
| 服务与 IPC | Service/、Broker/ |