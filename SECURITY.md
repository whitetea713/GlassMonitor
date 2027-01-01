# 安全边界与报告

基础卡片应以普通权限运行。增强组件可选，仅在信任来源、核对发布内容后授权。当前发行包未签名，同渠道 SHA-256 用于发现损坏，不能独立证明发布者身份。独立 EXE 可直接运行。使用便携 ZIP 时，请完整解压至仅本人可写的干净目录。不要在共享可写目录中提权运行。

## 增强采集

- 主程序按用户安装，无需提权。安装、兼容更新及移除增强采集器均要求同一账户确认 UAC。新装时只创建新目录和新任务。更新前核对现有目录、任务和依赖。兼容更新只替换采集器程序。Program Files 下的专属目录由管理员组拥有，管理员与 SYSTEM 可写，普通用户只读和执行。安装内容来自安装器内嵌资源。移除前检查所有者、重解析点、文件名单、占用和任务定义。安装和移除并非跨文件系统与任务计划程序的原子事务，异常中断后可重运行新版安装器清理可验证的单侧残留。遇到未知权限、任务或文件时停止并人工核查。
- 任务只允许固定的程序、工作目录和 --managed 参数，使用当前交互账户的最高可用权限，无保存密码、定时触发或唤醒。主程序不将配置、命令或任意路径传给采集器。开发版诊断程序不用于安装。
- 通信采用本机会话命名对象，按 SID 限定映射读权限和互斥量操作。帧校验版本、长度、时间戳和指标。心跳与设备选择只作为采集提示。同账户程序可能冒充客户端、占用对象或影响显示，数据不用于身份验证或安全决策。
- 不安装驱动。现有驱动、硬件库、固件、WMI 和可选厂商服务属于外部信任边界。采集器具有管理员权限，读取传感器可能与其他硬件软件争用。遇到异常请停用增强采集。

## 报告与发布

请先联系仓库维护者，优先使用 GitHub Security 页的私密报告入口（如已启用）。若入口不可用，请先请求私密联系方式。请勿在公开 Issue 附敏感细节。仅提供版本、系统、影响和脱敏后的复现条件。

分发前核对标签源码、依赖哈希、许可与发布附件。在隔离账户验证安装、卸载和异常退出。公开前检查旧 Release、提交和标签身份、问题报告渠道以及签名状态。不要将本次静态审查理解为对驱动或第三方软件的安全认证。

## Security notes

Run the widget without elevation. The optional host runs from a protected directory through an on-demand task with a fixed action for the current user. Use the same account for UAC. The binaries are unsigned. Download them from a trusted release and verify the hashes. Run the standalone EXE directly. If using the portable ZIP, extract it to a clean directory writable only by you. Checksums from the same source cannot establish publisher identity. After an interrupted setup, retry with the latest installer. Stop if ownership, permissions or files do not match. Do not post sensitive logs or identifying details in public issues.
