# Glass Monitor 0.5.4 · 实机核对 / Hardware checks

按[使用说明](Getting-started.md)核对正式版安装包的 SHA-256，再运行 GlassMonitor-Setup.exe。测试增强采集时，请按提示同步更新增强采集器并确认授权。

将鼠标停在 CPU 柱上。单线程核心显示一条负载，双线程核心按编号列出两条负载。两条读数互换时，柱形应保持不变。若系统无法确认配对，仍会显示独立的柱。

1. 如使用登录启动，记录刚登录和几分钟后的风扇、CPU 电压及报告中的 route 和 Vsrc。Vsrc=13 仅为 Intel 逐核电压码参考。
2. 在桌面手动选择独显，观察 30 秒。短时电源波动应显示待机。切回自动选择。
3. 保持笔记本混合模式，插电并关闭节电，正常运行游戏约一分钟。退出后检查是否回到核显。避免用持续访问独显的监控工具验证休眠。
4. 按住 Shift 右键点击卡片，在桌面、游戏和退出约一分钟后分别导出诊断。确认卡片和采集器均为 0.5.4。温度波动时请在运行满 60 秒后直接导出。记录中的 Now 是当前热限制信号，Sticky 可能早于这次测试。请同时记录风扇标签、读数及是否影响休眠。通道编号不代表物理左右。分享前检查内容，不需要序列号。

Hover over a CPU bar. A confirmed pair shows two readings in logical processor order. When the values swap, the bar should stay still. Single threads and uncertain mappings keep their own bars.

Run the single EXE and approve the host update if prompted. Check both versions are 0.5.4. Collect a full minute of samples and export during the symptoms. See the [included instructions](../packaging/Unified.md). Compare fan channels at sign-in and after a few minutes. Vsrc=13 identifies an Intel voltage reference. Test manual selection at idle, then automatic selection on AC in hybrid mode with battery saver off. Play for a minute and quit. Check adapter selection, fan labels and sleep. Export local diagnostics with Shift+right-click before, during and after play. Check the contents before sharing. No serial number is needed.
