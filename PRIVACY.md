# 本地数据与隐私

Glass Monitor 在本机读取 CPU、GPU、内存、显示器和供电状态。启用增强采集后可读取温度、功耗、电压与转速，并可能查询本机监控软件的 WMI 或主板服务。为避免同时访问主板传感器，增强采集会在本机枚举进程名称并与已知监控工具比对，不保存或上传进程列表。项目自有运行代码没有账号、后台联网更新、遥测上传或远程控制功能。启用增强采集时会检查本机 PawnIO 驱动状态。只有用户确认后，安装文件缺失和驱动提示才会通过默认浏览器打开 GitHub 或 PawnIO 官网。首次完整构建会下载锁定的 NuGet 包。系统、驱动、第三方工具和 GitHub 的网络行为不在本说明范围内。

## 按需诊断

导出时会汇总现有样本中的风扇通道、来源类别、转速、接口状态和筛选原因。只用受限名称、数字索引和固定来源标记，不写入传感器路径。不会为报告唤醒休眠独显，或额外发起一轮硬件采集。

交互更新时，安装程序在本机核对运行中卡片的账户、会话和路径。增强采集未就绪时，手动导出报告可能查询最近 24 小时最多 128 条 Windows 代码完整性事件（3077、3033），仅摘录匹配本账户采集器的摘要。不会写入原始日志、事件中的文件路径或账户标识。

按住 **Shift** 右键点击卡片，松开后左键选择「导出诊断报告…」，选择一个本地 `.txt` 文件。普通右键菜单不变。报告不会自动上传，请先检查内容，再决定是否分享。 报告可能包含时间、Windows 版本、部分硬件型号与供电策略、驱动状态、传感器值、筛选结果和错误码。这些信息组合起来可能使设备可辨认。程序不导出账户名、完整路径、SID、序列号、进程列表或原始异常消息。型号仅匹配有限模式，传感器标签使用白名单。

卡片和采集器各在内存保留最近 16 条相关事件，进程退出后清空。采集器仅在收到同账户会话的请求后生成短时诊断快照。报告由卡片保存，不会随卸载删除。请自行清理文件，避免保存到自动同步目录。

## 保存位置与清理

- 便携包在程序目录保存设置。无 portable.flag 时使用 %LocalAppData%\GlassMonitor。Glass.ini 记录位置、锁定、显示设备名称与相对坐标，Glass.ini.gpu 可能含设备实例标识，Glass.ini.mode 保存模式，Glass.ini.language 保存语言选择（system、zh-Hans 或 en）。退出卡片后可删除这些文件以重置设置。曲线与实时读数不写入设置文件。
- 登录启动由用户选择，当前用户注册表 Software\Microsoft\Windows\CurrentVersion\Run 下的 GlassMonitor.Basic 保存程序路径及可选参数。可在菜单关闭。
- 增强组件的安装路径与任务名包含 Windows 用户 SID。共享内存与事件按账户和登录会话区分，供本机进程短时交换读数、存活信号与 GPU 选择。同账户进程可能读取或干扰这些信息。关闭增强采集后停止续期。单独移除增强组件保留配置、登录启动项及驱动。安装版另在当前账户添加开始菜单快捷方式和 Windows 卸载项。通过系统卸载会清理安装版登录启动项，并询问是否删除安装版设置。便携目录及驱动保留。
- 开发探测可输出硬件型号和传感器路径，测试可能生成采样文件。分享故障报告前请遮盖用户名、路径、设备标识、SID 和截图中的个人内容。请勿上传整个运行目录、原始转储或任务 XML。

## Privacy and local data

Glass Monitor reads hardware and power information locally. Enhanced Sensors may query WMI and motherboard services. It checks running process names locally for other monitors to avoid hardware conflicts. It does not save or upload the process list. The application has no account system, telemetry upload or remote control. Initial builds fetch pinned NuGet packages. Enhanced setup checks the local PawnIO driver status. Missing installer and driver prompts open GitHub or PawnIO in the default browser only on confirmation. There are no background update checks.

During interactive updates setup checks the running widget's account, session and path locally. If Enhanced Sensors is unavailable, manual export may examine up to 128 recent Windows Code Integrity events (3077 and 3033, last 24 hours). Only a summary matching this account's sensor host is included. Raw logs, event file paths and account IDs are excluded.

Fan diagnostics summarize existing readings, channel numbers, provider types, RPM, API status and filtering decisions. Reports use restricted labels and fixed provider names and omit sensor paths. Export does not wake a sleeping GPU or request an extra hardware poll.

On-demand diagnostics may include timestamps, Windows build, partial hardware models, power policy, driver state, readings, filtering decisions and error codes. Together they may identify a device. Model patterns and a sensor label allowlist limit free text. Account names, paths, SIDs, serial numbers, process lists and exception messages are excluded. Each process keeps up to 16 recent events in memory until exit. A same-session request obtains a short-lived snapshot. Hold **Shift** and right-click the widget. Left-click **Export Diagnostics…** and save a local `.txt` file. The normal menu is unchanged. Review the file before sharing. There is no automatic upload. Use a folder outside cloud sync. Delete exports yourself, including after uninstall.

Portable settings live beside the app. Without portable.flag they are in %LocalAppData%\GlassMonitor. Quit the widget before removing Glass.ini and its .gpu, .language and .mode companions. These files may identify displays and devices. Disable Launch at Login before moving the folder. Enhanced Sensors uses a per-user task, installation folder and session-local IPC. Other processes under your account may read or interfere with that data. Removing only the host leaves settings, startup preferences and drivers intact. Installing adds Start and uninstall entries for the current user. Windows uninstall removes the installed app’s login entry and offers to keep or delete installed preferences. Portable folders and drivers remain. Redact device IDs, user paths and account identifiers before sharing diagnostics.
