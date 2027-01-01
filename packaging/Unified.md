# Glass Monitor 0.4.6-preview.2 · Windows x64

[Preview · 测试说明和后续更新 / Testing and updates](https://github.com/whitetea713/GlassMonitor/blob/preview/docs/Preview.md)

## 简体中文

本测试版覆盖已安装的正式版并保留设置。GitHub 单独提供的 GlassMonitor-Setup.exe 与 ZIP 内 Install.exe 相同。请在安装向导中同意更新增强采集器并确认一次 UAC。旧采集器可继续监控，但无法提供新版风扇诊断。

解压到仅自己可写的文件夹。两个入口任选一个。文件未签名，请核对官方 SHA256SUMS.txt。

- **GlassMonitor.exe** 直接使用便携模式，设置与程序保存在一起。保留 portable.flag。退出并关闭登录启动后，可自行删除便携目录。
- **Install.exe** 为当前账户安装，在开始菜单中打开。再次运行新版安装器可更新。设置保存在 %LocalAppData%\GlassMonitor。卸载请先退出卡片，打开 Windows 设置 → 应用 → 已安装的应用 → Glass Monitor → 卸载。

右键卡片可切换「始终置顶」。默认关闭，立即生效，重启后保留。独占全屏应用可能覆盖卡片。

右键卡片开启“增强采集”。需要安装时会引导切换到安装版，并单独征求本账户管理员授权，创建按需运行的采集任务。缺少 PawnIO 时部分读数可能缺失。不会自动安装、启动或卸载驱动。关闭开关可停用采集。卸载安装版会询问是否移除共享采集器，并允许保留设置。便携副本需单独删除。

按住 **Shift** 右键点击卡片，松开后左键选择「导出诊断报告…」，选择一个本地 `.txt` 文件。普通右键菜单不变。报告不会自动上传，请先检查内容，再决定是否分享。 完整报告含 `[Fan diagnostics v2]`。即使增强采集离线也可以导出。

## English

This preview updates the installed copy in place and keeps settings. GlassMonitor-Setup.exe on GitHub is identical to Install.exe in the ZIP. Accept the sensor host update and approve UAC once. The previous host can still monitor sensors but lacks the new fan diagnostics.

Extract everything into a private writable folder. The release is unsigned. Compare the download with the official SHA256SUMS.txt.

- **GlassMonitor.exe** runs portably. Keep portable.flag. Disable Launch at Login, quit and delete the folder to remove this copy.
- **Install.exe** adds Glass Monitor to Start for your account. Run the new installer to update. Settings live in %LocalAppData%\GlassMonitor. Quit first, then use Windows Settings → Apps → Installed apps → Glass Monitor → Uninstall.

Right-click the widget to toggle Always on Top. It is off by default, applies immediately and persists across restarts. Exclusive full-screen apps may cover the widget.

Right-click the widget and turn on Enhanced Sensors for guided setup. If needed, switch to the installed app and approve the on-demand host task with the same account. Some readings require PawnIO. The app does not install, start or remove drivers. You can keep your settings when uninstalling. Removing a shared host affects portable copies too. Extracted folders remain yours.

Hold **Shift** and right-click the widget. Left-click **Export Diagnostics…** and save a local `.txt` file. The normal menu is unchanged. Review the file before sharing. There is no automatic upload. Look for `[Fan diagnostics v2]` in a complete report. Export works even when the host is offline.

[Source · MPL-2.0](https://github.com/whitetea713/GlassMonitor/tree/v0.4.6-preview.2) · [Stable](https://github.com/whitetea713/GlassMonitor/releases/latest)
