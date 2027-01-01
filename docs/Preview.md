# Glass Monitor · 受邀测试 / Preview testing

**v0.4.6-preview.2** · Windows x64 · .NET Framework 4.8

### [下载测试版 / Download Preview](https://github.com/whitetea713/GlassMonitor/releases/download/v0.4.6-preview.2/GlassMonitor-Setup.exe)

这是邀请测试使用的固定页面，后续测试仍从这里下载。页面和附件公开可见。日常使用请回到[项目首页](https://github.com/whitetea713/GlassMonitor)。

Bookmark this page for future test invitations. The page and downloads are public. For everyday use, visit the [project homepage](https://github.com/whitetea713/GlassMonitor).

## 安装与反馈

1. 仅下载上方 **GlassMonitor-Setup.exe**。文件未签名，先按下方说明核对本次测试版的 SHA-256。若 Windows 阻止运行，请保留系统防护并记录提示出现的步骤。
2. 双击安装或更新。测试版与正式版共用安装目录及个人设置。若提示关闭正在运行的安装版卡片，确认后更新程序会在完成时重新打开它。若提示手动退出，请从卡片菜单退出再重试。
3. **提示更新增强采集器时选择「是」并确认 UAC**。如果安装进度已满，请从任务栏找回「Glass Monitor · 增强采集」提示。右键卡片，确认「增强采集」已开启。首次启用时按提示安装，PawnIO 单独管理。保留旧采集器仍可使用卡片，但缺少本次测试需要的风扇明细。
4. 等待约 20 秒，重新打开菜单查看状态。即使增强采集离线，仍可按住 **Shift** 右键点击卡片，左键选择「导出诊断报告…」。请检查文本后私下交给邀请你测试的人，注明出现提示的步骤。无需发送完整系统日志、配置或桌面截图。若主程序无法启动，只需反馈步骤和错误代码。

**这次重点看风扇**　报告中出现 `[Fan diagnostics v2]` 表示已收到新版增强明细。没有这一段也请保留报告。若厂商软件能读到风扇，请附上对应的名称和大致转速。无需额外安装工具或运行压力测试。没有枚举到风扇与返回 0 RPM 含义不同，本版不增加卡片上的传感器。

**回退**　退出卡片，在 Windows 设置 → 应用 → 已安装的应用中卸载 Glass Monitor，询问删除设置时选择「否」。再按[正式版说明](https://github.com/whitetea713/GlassMonitor/blob/main/docs/Getting-started.md)安装，必要时重新授权增强组件。卸载共享采集器也会影响便携副本。不支持直接覆盖降级。

## Install and report

1. Download **GlassMonitor-Setup.exe** above. The build is unsigned. Verify the Preview SHA-256 below. If Windows blocks a file, keep protections enabled and note the step.
2. Run setup to install or update in place. Preview and stable use the same folder and settings. Confirm closing the installed widget to reopen it after setup. If prompted to quit manually, exit from the widget menu and retry.
3. **Accept the SensorHost update and confirm UAC** when prompted. If the progress bar is full, look for the Glass Monitor sensor prompt on the taskbar. Right-click the widget and check that **Enhanced Sensors** is on. Follow the prompts on first use. PawnIO is separate. Older hosts still work but lack the detailed fan report.
4. Wait about 20 seconds, reopen the menu and check the status. **Shift + right-click → Export Diagnostics…** works even if the host is offline. Review the file and share it privately with the person who invited you. Include the step that failed. No desktop screenshots, configuration or full event logs are needed. If the widget cannot launch, report the step and error code.

**Fan test**　Look for `[Fan diagnostics v2]` in the report. Save it even if that section is missing. If an existing vendor utility shows fans, include the names and approximate speeds. No extra tools or stress tests are needed. An empty fan list differs from a channel reporting 0 RPM. The widget displays the same sensors as before.

**Rollback**　Quit and uninstall Glass Monitor from Windows Settings → Apps → Installed apps. Decline deletion of settings. Follow the [stable guide](https://github.com/whitetea713/GlassMonitor/blob/main/docs/Getting-started.en.md) and approve host setup again if needed. Removing a shared host affects portable copies. Direct downgrade is unsupported.

## 校验文件 / Verify the Preview installer

在下载目录打开 PowerShell 运行以下命令，核对下方哈希值。正式版文件同名，校验值不同。

Run this command in PowerShell in the download folder. Compare the entire hash with the value below. Stable uses the same filename with a different checksum.

```powershell
Get-FileHash .\GlassMonitor-Setup.exe -Algorithm SHA256
```

**v0.4.6-preview.2** · `5c03ce8de48a31dc3c0b4138b82e181b697d8a7658dc25f3713449e254f44361`

[备用 ZIP 及校验文件 / Portable ZIP and checksums](https://github.com/whitetea713/GlassMonitor/releases/tag/v0.4.6-preview.2)
