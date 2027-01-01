# 更新日志

## 0.5.4 · Windows x64

[正式版下载 · v0.5.4 / Release](https://github.com/whitetea713/GlassMonitor/releases/tag/v0.5.4) · [实机测试指南 / Hardware checks](docs/Testing.md)

### 相比 v0.5.0 的变化

- **一颗核心，一格负载。** Windows 确认两个逻辑处理器属于同一物理核心时，两路负载从底部叠画。例如 95% 和 44% 会亮到 44%，再用浅色延伸到 95%。两路互换时柱形不动。单线程核心仍是单柱，拓扑不确定时分开显示。
- **悬停看明细。** 停留 220 毫秒后显示提示，移到相邻柱时直接切换。双线程按逻辑处理器编号分别显示实测占用率，缺测不会显示成 0%。调整了静置对比度、曲线粗细和选中描边，应用和安装程序换用 B3 图标。采样仍为每秒一次。
- **笔记本独显。** 减少运行与休眠状态反复切换。符合供电条件且检测到其他程序持续使用 NVIDIA 独显时，才尝试读取温度、功耗等参数。手动选卡也遵守休眠保护。
- **风扇与电压。** 改进通用通道与部分华硕、联想设备的转速合并、命名和启动重试，区分停转与缺测。CPU 优先显示供电读数。Intel 缺少实测电压时可显示本轮最高的逐核电压码，仅供参考，报告标为 `IntelCodeMax_V`。
- **排查与安装。** Shift + 右键导出的本地报告包含最近 60 秒内的样本、传感器来源和支持的 Intel 处理器热限制记录。开启增强采集时可选择安装随包提供的官方 PawnIO 2.2.0，基础监控无需驱动。

已在 Windows 上验证单线程核心显示、菜单、诊断和构建。隔离测试覆盖了从 v0.5.0 升级、同版本重装及卸载。双线程叠色与 256 线程布局使用模拟数据进行 WPF 回放。真实超线程设备、笔记本独显休眠和不同厂商的风扇接口仍需更多实机验证。

### Changes since v0.5.0

- **One cell per physical core.** When Windows confirms a pair of sibling threads, the bright fill reaches the lower load and a softer band extends to the higher one. Swapping 95% and 44% leaves the shape unchanged. Single-threaded cores keep one bar. Uncertain mappings stay separate.
- **Hover for details.** After 220 ms, the tooltip shows measured usage in logical processor order. Moving to an adjacent bar updates it immediately. Missing readings stay unavailable. The card has slightly stronger contrast, thicker traces and a thin hover outline. The app and installers use the new B3 icon. CPU sampling stays at 1 Hz.
- **Laptop graphics.** The widget smooths brief changes in GPU status. On eligible laptops it queries NVIDIA sensors only while on AC power with sustained GPU activity from another process. Manual selection keeps the same safeguards.
- **Fans and voltage.** Improved naming, duplicate handling and startup retries for generic sources and selected ASUS and Lenovo devices. A stopped fan and a missing reading have distinct states. Measured CPU supply readings take priority. If unavailable, the highest current Intel per-core voltage code can appear as a reference, identified as `IntelCodeMax_V` in diagnostics.
- **Diagnostics and setup.** Shift + right-click exports up to 60 seconds of local samples, sensor sources and thermal flags on supported Intel CPUs. Enhanced Sensors offers the bundled official PawnIO 2.2.0 installer. Basic monitoring remains driver-free.

Windows checks covered single-threaded cores, menus, diagnostics and packaging. Isolated setup tests covered an upgrade from v0.5.0, reinstall and uninstall. WPF replay used simulated samples for paired cores and the 256-thread layout. Physical SMT systems, laptop GPU sleep and vendor fan support still need wider hardware testing.

## 0.5.0 · Windows x64 · [Release](https://github.com/whitetea713/GlassMonitor/releases/tag/v0.5.0)

- CPU 曲线末端和单核柱使用同一帧样本同步起落。CPU 和 GPU 曲线保留 60 个采样点，显示最近 45 点。内存圆环短暂平滑过渡，数字仍显示实际读数，动画不写入历史，也不增加采集频率。
- GPU 和语言选择改为在同一个菜单内切页。菜单整体缩放，修复文字与边框抖动，以及关闭时短暂消失又闪回的问题。
- 正式版整合两轮 Preview 的安装和诊断改进。安装程序经确认可关闭并重新打开卡片。Shift + 右键导出的报告会区分风扇未枚举、暂缺和 0 RPM，并在增强采集不可用时提供任务、连接和策略线索。
- 更新会保留设置。已安装旧采集器的用户可在安装时单独确认增强升级。没有新增驱动要求。

- The CPU graph tip and core bars move together from the same sample. Both graphs show the latest 45 of 60 samples. Memory rings ease briefly. Numbers and history use measured readings, and polling frequency is unchanged.
- GPU and language choices now open inside one menu. The menu scales as a single surface to keep text aligned with its border and prevent a flash on dismissal.
- The stable release includes both preview updates. Setup can close and reopen the widget with your permission. Shift + right-click diagnostics distinguish missing fan channels, missing samples and 0 RPM. Offline reports include task, connection and policy information when available.
- Updates keep your settings. If you use an older sensor host, setup offers a separate upgrade. Driver requirements are unchanged.

## 0.4.6-preview.2 · Windows x64 · [Preview](https://github.com/whitetea713/GlassMonitor/blob/v0.4.6-preview.2/docs/Preview.md)

- 按住 Shift 右键导出报告，可查看 NVML 各风扇通道的结果、原始读数和增强采集各来源的筛选原因。区分未枚举到、报告零转速、暂时无数据和通道未启用。
- 完整的增强明细需在安装时同意更新采集器。确认框可从任务栏找回。旧采集器仍可工作。卡片外观、采样频率和读数选择保持不变。
- Shift + right-click to export per-fan NVML results and trace which sensor sources returned, skipped or filtered each candidate. No channels, zero RPM and missing samples have separate outcomes.
- Accept the host update during setup for full diagnostics. Find the prompt on the taskbar if covered. The widget still works with the previous host. Layout, sampling rates and reading selection are unchanged.

## 0.4.6-preview.1 · Windows x64 · [Preview](https://github.com/whitetea713/GlassMonitor/blob/v0.4.6-preview.1/docs/Preview.md)

- 直接运行 GlassMonitor-Setup.exe 安装或更新，保留便携 ZIP。经确认后关闭当前账户的安装版卡片，更新完成自动重新打开。无法核实运行副本时提示手动退出。
- 增强采集离线时可区分策略、签名与其他错误。按需导出任务、版本、数据通道及相关代码完整性事件摘要。沿用 0.4.5 采集器和原有采样逻辑。
- Run GlassMonitor-Setup.exe to install or update. The portable ZIP remains available. Confirm closing the installed widget to reopen it after setup. Unverified copies require manual exit.
- Improved offline messages and on-demand diagnostics for policy and signature errors, task status, host version, data channels and matching Code Integrity events. SensorHost and sampling remain at 0.4.5.

## 0.4.5 · Windows x64

- Shift + 右键可导出本地诊断报告。增强采集器 0.4.5 可在下一轮采样中记录候选原始值、筛选原因和近期异常。普通菜单、硬件访问策略及监控协议不变。
- Shift + right-click to export a local diagnostic report. SensorHost 0.4.5 adds raw candidates from the next regular sample, filtering reasons and recent events. The standard menu, hardware access policies and live protocol are unchanged.

## 0.4.4 · Windows x64

- 精简右键菜单，移除「移回右上角」。首次启动仍在主屏右上角，保留位置记忆和屏幕越界自动恢复。增强组件沿用 0.4.2。
- Removed **Reset Position** from the context menu. The widget still starts at the top right of the primary display on first use, remembers its position and returns to the work area if off-screen. The optional sensor host remains at 0.4.2.

## 0.4.3 · Windows x64

- 右键菜单新增「始终置顶」，默认关闭，即时生效并随设置保存。可独立使用「锁定位置」。增强采集器沿用 0.4.2。
- Added **Always on Top** to the widget menu. It is off by default, applies immediately and persists across restarts. It works independently of **Lock Position**. The optional sensor host remains at 0.4.2.

## 0.4.2 · Windows x64

- 关闭增强采集器不使用的传感器历史，保留实时值和刷新校验。
- 减少空闲 GPU 引擎计数器的重复字符串分配，继续区分零负载和数据缺失。
- 复用相同 DPI、文字和位置的绘制结果，非悬停时核心柱动画目标帧率为 60。采样周期、动画时长、显卡选择与休眠避让规则保持不变。
- 单机 24 小时回归期间，卡片和采集器均未重启。断开外接显示设备后，内存和线程数回落。观察到一次数据过期，下一次采样已恢复，原因未确定。采集器平均 CPU 占用略有上升。

**English**

- The optional sensor host now keeps current readings without a second history buffer. Charts and freshness checks are unchanged.
- GPU sampling skips redundant idle records while preserving the distinction between zero load and unavailable data.
- The widget reuses text drawings at the same DPI and position. Core bar animations target 60 fps in the background. Sampling intervals, animation durations and GPU power policies are unchanged.
- Neither process restarted during a 24-hour test on one PC. Memory and thread counts fell after an external display was disconnected. One expired sample recovered by the next check. Its cause is unknown. Average sensor host CPU usage rose slightly.

## 0.4.1 · Windows x64

- 移除右键菜单中的「获取更新」。手动更新可从 [GitHub 发行页](https://github.com/whitetea713/GlassMonitor/releases/latest) 下载新版。增强安装器和采集器沿用 0.4.0，无需重新授权。

## 0.4.0 · Windows x64

- 下载统一为一个 ZIP。运行 GlassMonitor.exe 可直接便携使用，Install.exe 提供按用户安装、开始菜单、覆盖更新和 Windows 卸载入口。
- 从右键菜单开启增强采集时检查组件并引导安装。提示 PawnIO 缺失、未运行或状态未知，不自动处理驱动。
- 新增手动获取更新入口。安装和移除时支持处理配置及匹配的登录启动项。保持原有监控指标、布局和 v1 采集协议。

One ZIP supports portable use and per-user installation. The widget now guides sensor setup, reports PawnIO status and links to updates on request. Start and Windows uninstall entries are included for installed copies.

## 0.3.4 · Windows x64

- 修复动态高度下的位置恢复、GPU 无效状态误判和多处理器组总负载计算。容量单位统一为 GiB。
- 收紧提权程序原生库搜索和任务校验，安装器支持验证及移除单独残留的目录或任务。
- 改进退出清理、主板异常退避、共享内存读取时序及保存失败提示。保留现有布局、交互、设置格式和 v1 协议。

This patch fixes position restoration, invalid GPU counter values and CPU totals across processor groups. It tightens native library lookup and task checks, adds recovery for interrupted setup and improves sensor retries and shutdown. Upgrade the optional host to receive its fixes.

## 0.3.3 · Windows x64

- 右键菜单新增「语言」，支持跟随系统、简体中文和 English。默认采用 Windows 显示语言，未支持的语言回退英文。
- 菜单、显卡状态、核心提示、安装与移除提示、错误信息支持双语。切换后立即刷新，安装器下次启动时读取同目录的偏好。
- 新增独立的 Glass.ini.language 文件。现有配置、采集协议和指标保持不变，已安装的 0.3.2 采集器可继续使用。

English and Simplified Chinese are available in the widget, tooltips, installer and errors. Choose **Language** to switch immediately. System Default falls back to English. No sensor host upgrade is required for users of 0.3.2.

## 0.3.2 · Windows x64

- 收紧共享内存与同步对象权限，校验按需任务设置。发行包采集器仅接受托管启动，开发版保留探测与模拟功能。
- 项目自有源码采用 MPL-2.0。两种发行包附许可、隐私说明和对应源码链接。增强包补充嵌入模块的许可、对应源码和上游声明。
- 界面、监控指标和 v1 协议不变。升级受保护的采集器须先退出卡片，用原安装器移除，再用新安装器启用。仅更新卡片不会替换旧采集器。

## 0.3.1 · Windows x64

- 修复主菜单和 GPU 子菜单中右键误触发命令或切换设置的问题。鼠标仅左键可激活菜单项。
- 保留卡片右键呼出、悬停展开、键盘操作和动画。

## 0.3.0 · Windows x64

本次私有发行整合了 0.1.0 基础版之后已验收的功能。

- 卡片采用统一的基础和增强模式。菜单开关持久保存，菜单保持打开时也能更新读数和布局。
- GPU 子菜单提供自动和指定设备选择，按设备电源状态限制访问。显卡切换清空旧读数，长名称自适应菜单宽度。
- SensorHost 通过按用户和会话隔离的 v1 通道发布温度、功耗、电压和风扇转速。增强安装器支持一次授权、按需运行和卸载。
- 主板监控增加冲突避让、满量程异常检测和有退避的重新枚举。Vcore 不使用 VID 或 VRM 输入电压代替。
- 风扇按具名接口合并。隐藏未确认的水泵接口，保留已识别水泵的停转状态。
- 统一卡片、采集器、安装器和清单版本。提供两个 ZIP、SHA-256 清单及增强依赖许可。

升级前请阅读[部署与回退](docs/Deployment.md)。硬件可用性及测试边界见[已知限制](docs/Limitations.md)。

## 0.1.0-basic

首次归档独立的 Windows 桌面卡片、便携配置和离线构建工程。Git 标签为 v0.1.0-basic。
