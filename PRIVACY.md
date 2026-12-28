# 本地数据与隐私

Glass Monitor 在本机读取 CPU、GPU、内存、显示器和供电状态。启用增强采集后可读取温度、功耗、电压与转速，并可能查询本机监控软件的 WMI 或主板服务。为避免同时访问主板传感器，增强采集会在本机枚举进程名称并与已知监控工具比对，不保存或上传进程列表。项目自有运行代码没有账号、后台联网更新、遥测上传或远程控制功能。启用增强采集时会检查本机 PawnIO 驱动状态。只有用户确认后，安装文件缺失和驱动提示才会通过默认浏览器打开 GitHub 或 PawnIO 官网。首次完整构建会下载锁定的 NuGet 包。系统、驱动、第三方工具和 GitHub 的网络行为不在本说明范围内。

## 保存位置与清理

- 便携包在程序目录保存设置。无 portable.flag 时使用 %LocalAppData%\GlassMonitor。Glass.ini 记录位置、锁定、显示设备名称与相对坐标，Glass.ini.gpu 可能含设备实例标识，Glass.ini.mode 保存模式，Glass.ini.language 保存语言选择（system、zh-Hans 或 en）。退出卡片后可删除这些文件以重置设置。曲线与实时读数不写入设置文件。
- 登录启动由用户选择，当前用户注册表 Software\Microsoft\Windows\CurrentVersion\Run 下的 GlassMonitor.Basic 保存程序路径及可选参数。可在菜单关闭。
- 增强组件的安装路径与任务名包含 Windows 用户 SID。共享内存与事件按账户和登录会话区分，供本机进程短时交换读数、存活信号与 GPU 选择。同账户进程可能读取或干扰这些信息。关闭增强采集后停止续期。单独移除增强组件保留配置、登录启动项及驱动。安装版另在当前账户添加开始菜单快捷方式和 Windows 卸载项。通过系统卸载会清理安装版登录启动项，并询问是否删除安装版设置。便携目录及驱动保留。
- 开发探测可输出硬件型号和传感器路径，测试可能生成采样文件。分享故障报告前请遮盖用户名、路径、设备标识、SID 和截图中的个人内容。请勿上传整个运行目录、原始转储或任务 XML。

## Privacy and local data

Glass Monitor reads hardware and power information locally. Enhanced Sensors may query WMI and motherboard services. It checks running process names locally for other monitors to avoid hardware conflicts. It does not save or upload the process list. The application has no account system, telemetry upload or remote control. Initial builds fetch pinned NuGet packages. Enhanced setup checks the local PawnIO driver status. Missing installer and driver prompts open GitHub or PawnIO in the default browser only on confirmation. There are no background update checks.

Portable settings live beside the app. Without portable.flag they are in %LocalAppData%\GlassMonitor. Quit the widget before removing Glass.ini and its .gpu, .language and .mode companions. These files may identify displays and devices. Disable Launch at Login before moving the folder. Enhanced Sensors uses a per-user task, installation folder and session-local IPC. Other processes under your account may read or interfere with that data. Removing only the host leaves settings, startup preferences and drivers intact. Installing adds Start and uninstall entries for the current user. Windows uninstall removes the installed app’s login entry and offers to keep or delete installed preferences. Portable folders and drivers remain. Redact device IDs, user paths and account identifiers before sharing diagnostics.
