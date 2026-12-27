# Your first run

[Home](../README.en.md) · [简体中文](Getting-started.md) · [Download v0.3.2](https://github.com/whitetea713/GlassMonitor/releases/tag/v0.3.2)

Use Windows x64 with .NET Framework 4.8. Most testing has been on Windows 11. Start in basic mode to see what your hardware reports.

## 1. Verify the download

Under **Assets**, download one ZIP and [SHA256SUMS.txt](https://github.com/whitetea713/GlassMonitor/releases/download/v0.3.2/SHA256SUMS.txt). The automatically generated Source code archives are for development.

Open PowerShell in the download folder and run the line matching your ZIP.

```powershell
Get-FileHash .\GlassMonitor-0.3.2-win-x64-Basic.zip -Algorithm SHA256
Get-FileHash .\GlassMonitor-0.3.2-win-x64-Enhanced.zip -Algorithm SHA256
```

Compare the full hash with the line for that filename, ignoring case. Stop if they differ. The release is unsigned. Checksums help detect damaged files but cannot establish publisher identity.

## 2. Open the widget

Extract **all files** to a permanent folder only you can write to. Keep portable.flag in place. Run **GlassMonitor.exe** as a normal user. The widget appears at the top right of your primary screen. History fills in as samples arrive. You can use either ZIP without running the installer.

Drag with the left mouse button. Right-click the widget to open the menu, then left-click to choose. Switches leave the menu open. Click outside to dismiss it.

| Chinese label | Action |
| --- | --- |
| 锁定位置 | Lock or unlock the widget position |
| 移回右上角 | Return to the top right of the primary screen |
| 登录后自动启动 | Start at sign-in using the current path |
| GPU → 自动选择 | Choose automatically or pick an adapter by name |
| 增强采集 | Connect to the optional sensor host |
| 退出小组件 | Quit. Run GlassMonitor.exe again to reopen |

## 3. Optional enhanced sensors

Skip this section if the basic readings are enough. The installer creates a protected folder under Program Files and a per-account elevated task that runs on demand. All copies under the same account share the component. It does not install a driver.

1. Quit the widget. Extract the Enhanced ZIP to a separate, trusted folder. Keep it for removal.
2. Run **EnhancedSetup.exe**. Confirm **启用** (enable) and approve UAC with the same account. If you see **移除** (remove), an installation already exists. Cancel and check the installed version before proceeding. A different administrator account cannot approve on your behalf.
3. Open the widget normally and check **增强采集**. With no saved preference, the Enhanced folder connects to an installed host automatically. A Basic folder can use it by switching the option on. A saved setting takes priority.
4. Allow a few seconds for initialization. Turning the switch off stops requesting data but leaves the component installed.

## Troubleshooting

- **No second window** — only one copy runs per session. Check other monitors or quit the previous copy.
- **Missing temperatures or fan speeds** — some readings require compatible hardware, permissions and an existing driver. Values may be blank or hidden. A confirmed stopped fan can show 0 RPM.
- **Sleeping GPU** — laptops and systems with uncertain power status use passive readings. Manual selection preserves these restrictions.
- **Settings do not stick** — check the folder is writable and contains portable.flag. Without it, settings go to `%LocalAppData%\GlassMonitor`.

## Upgrade or remove

Turn off startup at sign-in and quit first. Back up the portable folder. To upgrade an installed sensor host, wait for it to exit, use the old EnhancedSetup.exe to confirm **移除**, then use the new installer to enable it. Updating the widget alone leaves the host unchanged.

To migrate preferences, copy Glass.ini, Glass.ini.gpu and Glass.ini.mode if present into the new portable folder before starting it. Re-enable startup if desired. These files may contain monitor names and GPU identifiers. Redact them before sharing a report.

To uninstall, follow the removal step above if you installed the host. Delete the portable folder only after saving any settings you want to keep. The installer leaves personal settings and drivers in place.
