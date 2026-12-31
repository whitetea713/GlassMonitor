# Glass Monitor Preview · Windows x64

**v0.4.6-preview.1**　[下载安装程序 / Download setup EXE](https://github.com/whitetea713/GlassMonitor/releases/download/v0.4.6-preview.1/GlassMonitor-Setup.exe) · [ZIP](https://github.com/whitetea713/GlassMonitor/releases/download/v0.4.6-preview.1/GlassMonitor-0.4.6-preview.1-win-x64.zip) · [SHA-256](https://github.com/whitetea713/GlassMonitor/releases/download/v0.4.6-preview.1/SHA256SUMS.txt) · [Release](https://github.com/whitetea713/GlassMonitor/releases/tag/v0.4.6-preview.1)

## 参加测试

**收藏本页**，下次测试仍从这里下载。仅想日常使用请选[最新正式版](https://github.com/whitetea713/GlassMonitor/releases/latest)。没有自动更新或后台下载。

1. 下载 **GlassMonitor-Setup.exe**，无需解压。程序尚未签名，请先按[使用说明](Getting-started.md)核对 SHA-256。若 Windows 拦截，请保留系统防护，记下提示出现在哪一步。
2. 双击安装或更新。测试版会覆盖当前账户的安装版并沿用设置。若提示关闭正在运行的安装版，确认后它会在更新结束时重新打开。若提示手动退出，请先从卡片菜单退出再重试。使用便携版的朋友可继续用 ZIP，按[说明](Getting-started.md)保留配置。
3. 右键卡片开启「增强采集」。已有正常的 0.4.5 采集器可继续使用。首次安装增强组件需当前账户确认 UAC。PawnIO 驱动单独管理。
4. 等待约 20 秒，重新打开菜单看状态。按住 **Shift** 右键点击卡片，再左键选择「导出诊断报告…」。即使增强采集离线也请导出。请检查文本后私下交给邀请你测试的人，并注明哪一步出现了提示。无需发送整个系统日志、配置或桌面截图。若主程序本身不能启动，只需提供错误代码和步骤。

**回退**　退出卡片，在 Windows 设置 → 应用 → 已安装的应用中卸载 Glass Monitor，询问删除设置时选择「否」。再按[正式版说明](https://github.com/whitetea713/GlassMonitor/blob/main/docs/Getting-started.md)安装，必要时重新授权增强组件。卸载共享采集器也会影响便携副本。请勿直接覆盖安装更低的版本。

## Test in English

Bookmark this page for the next preview. Choose [stable](https://github.com/whitetea713/GlassMonitor/releases/latest) for daily use. Updates are manual.

1. Download **GlassMonitor-Setup.exe**. No extraction is required. The files are unsigned. [Check SHA-256](Getting-started.en.md). If Windows blocks a file, leave protections enabled and note the step.
2. Run setup to install or update in place. It replaces the installed copy for this account and keeps preferences. Confirm closing the installed widget to reopen it after the update. If prompted to quit manually, exit from the widget menu and retry. For portable use, follow the [ZIP instructions](Getting-started.en.md).
3. Right-click the widget and enable **Enhanced Sensors**. A working 0.4.5 host can stay installed. First-time host setup requires UAC approval with this account. PawnIO is separate.
4. Wait about 20 seconds, reopen the menu and check the status. **Shift + right-click → Export Diagnostics…** works even if the host is offline. Review the file, then share it privately with the person who invited you. Include the step that failed. No desktop screenshots, configuration or full event logs are needed. If the widget itself cannot start, report the step and error code.

**Rollback**　Quit and uninstall Glass Monitor from Windows Settings → Apps → Installed apps. Decline deletion of settings. Follow the [stable guide](https://github.com/whitetea713/GlassMonitor/blob/main/docs/Getting-started.en.md) and approve host setup again if needed. Removing a shared host affects portable copies. Direct downgrade is unsupported.
