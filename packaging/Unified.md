# Glass Monitor 0.5.4 · Windows x64

## 安装与更新

Glass Monitor 安装包尚未签名。请核对来源和 SHA-256，保留 Windows 安全防护。双击 **GlassMonitor-Setup.exe** 安装或覆盖更新，允许关闭旧卡片。若无法自动关闭，请先从右键菜单退出。设置会保留，安装后可从开始菜单打开。

基础监控无需管理员权限或额外驱动。已使用增强采集的用户可按提示同步更新采集器并确认管理员授权。完整的风扇、电压和热限制诊断需要 0.5.4 采集器。第一次开启时右键卡片选择「增强采集」。如缺少 PawnIO，可选择同时安装官方签名驱动或仅安装采集器。已有采集器但缺少驱动时，关闭再开启增强采集即可重新选择。驱动安装不需要另行下载。仅能用当前管理员账户批准授权。传感器可用性取决于硬件和系统策略。

台式机具名风扇与编号通道可能重复时，卡片优先显示完整的具名组，诊断报告保留编号读数和隐藏原因。风扇位置或用途须有明确依据，其余按通道编号。0 表示该通道报告停转，— 表示暂时缺失。整机风扇独立于显卡选择。CPU 电压优先使用明确的供电读数。Intel 设备缺少实测电压时，卡片同一位置会显示本轮有效逐核电压码的最高值。这个参考值不能当作实测 Vcore。报告以 IntelCodeMax_V 和 Vsrc=13 标注来源。

华硕和联想的整机风扇只在符合条件时尝试读取。登录后如果服务尚未就绪，程序会在后台有限重试。首次返回 0 的未知通道可能暂时留空。按住 Shift 右键点击卡片，选择「导出诊断报告…」。报告保存在本机，分享前请检查内容。建议正常使用至少 60 秒，在温度波动时导出。查看 Now（当次封装热限制）和 Margin_C（温度余量）。Sticky 可能早于本次测试，问号表示未知。请勿仅凭高温或频率变化判断热降频。无需启动第三方监控工具。

ZIP 用户可直接运行 GlassMonitor.exe 并保留 portable.flag 以使用便携模式。Install.exe 与独立安装包相同。便携模式退出并关闭登录启动后可删目录。安装版请先退出，再到 Windows 设置 → 应用 → 已安装的应用 → Glass Monitor 卸载，可保留设置。回退时先卸载再安装旧版。卸载 Glass Monitor 会保留共享 PawnIO 驱动。

## Install and update

The Glass Monitor installer is unsigned. Verify its source and SHA-256 and keep Windows protections enabled. Run **GlassMonitor-Setup.exe** to install or update in place. Allow setup to close the widget, or quit from its menu first if prompted. Settings are retained. Use the Start menu to reopen it.

Basic monitoring requires no administrator privileges or additional drivers. If you already use Enhanced Sensors, accept the host update and approve elevation when prompted. Full fan, voltage and thermal diagnostics require SensorHost 0.5.4. To enable Enhanced Sensors for the first time, right-click the widget. If PawnIO is missing, you can install the included official signed driver together with the host, or install only the host. To add the driver later, turn Enhanced Sensors off and on again. Elevation requires the current administrator account. Hardware and Windows policy determine which readings are available.

When desktop fan sources may overlap, the widget prefers a complete set of named headers. Diagnostics retain the numbered readings and explain their omission. Fan labels use confirmed position, function or a stable number. Zero means a reported stop. A dash means temporarily missing data. Chassis fans work independently of GPU selection. The CPU voltage field prefers measured rails. On Intel systems without a valid rail, the same field may show the highest fresh per-core voltage code. Treat it as a reference only. The report identifies it as IntelCodeMax_V and Vsrc=13.

Eligible ASUS and Lenovo machines can report system fans. A late service at login triggers limited retries in the background. An unconfirmed zero can initially leave a channel blank. Shift+right-click the widget and select Export diagnostics. Let the widget run for 60 seconds and export during normal use when temperatures fluctuate. Now records the sampled package thermal signal. Margin_C shows remaining thermal headroom. Sticky may predate the window. A question mark means unknown. No third-party monitor is needed. Review the report before sharing it.

For portable use, extract the full ZIP, keep portable.flag and run GlassMonitor.exe. Install.exe matches the standalone installer. Disable Launch at Login and quit before removing the portable folder. For an installed copy, quit and uninstall through Windows Settings → Apps → Installed apps. You may keep settings and then reinstall an older version. Uninstalling Glass Monitor leaves the shared PawnIO driver in place.

## 源码 / Source

本版本对应源码随安装包提供，位于程序目录的 `licenses\GlassMonitor-0.5.4-source.zip`。The matching source archive is included there under MPL-2.0. See THIRD-PARTY-NOTICES.md for separate third-party terms.
