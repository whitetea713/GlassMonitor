# Your first run

[Home](../README.en.md) · [简体中文](Getting-started.md) · [Download v0.3.4](https://github.com/whitetea713/GlassMonitor/releases/tag/v0.3.4)

Use Windows x64 with .NET Framework 4.8. Most testing has been on Windows 11. Start in basic mode to see what your hardware reports.

## 1. Verify the download

Under **Assets**, download one ZIP and [SHA256SUMS.txt](https://github.com/whitetea713/GlassMonitor/releases/download/v0.3.4/SHA256SUMS.txt). The automatically generated Source code archives are for development.

Open PowerShell in the download folder and run the line matching your ZIP.

```powershell
Get-FileHash .\GlassMonitor-0.3.4-win-x64-Basic.zip -Algorithm SHA256
Get-FileHash .\GlassMonitor-0.3.4-win-x64-Enhanced.zip -Algorithm SHA256
```

Compare the full hash with the line for that filename, ignoring case. Stop if they differ. The release is unsigned. Checksums help detect damaged files but cannot establish publisher identity.

## 2. Open the widget

Extract **all files** to a permanent folder only you can write to. Keep portable.flag in place. Run **GlassMonitor.exe** as a normal user. The widget appears at the top right of your primary screen. History fills in as samples arrive. You can use either ZIP without running the installer.

Drag with the left mouse button. Right-click the widget to open the menu, then left-click to choose. Switches leave the menu open. Click outside to dismiss it.

**Language** changes the interface immediately. System Default follows the Windows display language at startup. Simplified Chinese displays Chinese. English and all unsupported languages use English. To switch from Chinese, choose **语言 → English**.

The installer uses the preference saved by the widget in the same folder. To change it before installation, open GlassMonitor.exe there, select a language, quit and then start EnhancedSetup.exe. A separate portable folder has its own settings. Windows controls the language of UAC prompts.

| Menu item | Action |
| --- | --- |
| Lock Position | Lock or unlock the widget position |
| Reset Position | Return to the top right of the primary screen |
| Launch at Login | Start at sign-in using the current path |
| GPU → Automatic | Choose automatically or pick an adapter by name |
| Enhanced Sensors | Connect to the optional sensor host |
| Language | System Default, 简体中文 or English |
| Quit Glass Monitor | Quit. Run GlassMonitor.exe again to reopen |

## 3. Optional enhanced sensors

Skip this section if the basic readings are enough. The installer creates a protected folder under Program Files and a per-account elevated task that runs on demand. All copies under the same account share the component. It does not install a driver.

1. Quit the widget. Extract the Enhanced ZIP to a separate, trusted folder. Keep it for removal.
2. Run **EnhancedSetup.exe**. Choose **Yes** to enable Enhanced Sensors and approve UAC with the same account. If asked to remove the sensor host, it found an existing installation or a leftover task or folder. Cancel and check the installed version before proceeding. A different administrator account cannot approve on your behalf.
3. Open the widget normally and check **Enhanced Sensors**. With no saved preference, the Enhanced folder connects to an installed host automatically. A Basic folder can use it by switching the option on. A saved setting takes priority.
4. Allow a few seconds for initialization. Turning the switch off stops requesting data but leaves the component installed.

## Troubleshooting

- **Check sensor host** — if the host has been offline for 20 seconds, check the installation and whether the task is enabled. Do not edit its action or relax permissions. [Known limitations](Limitations.en.md)

- **No second window** — only one copy runs per session. Check other monitors or quit the previous copy.
- **Missing temperatures or fan speeds** — some readings require compatible hardware, permissions and an existing driver. Values may be blank or hidden. A confirmed stopped fan can show 0 RPM.
- **Sleeping GPU** — laptops and systems with uncertain power status use passive readings. Manual selection preserves these restrictions.
- **Settings do not stick** — check the folder is writable and contains portable.flag. Without it, settings go to `%LocalAppData%\GlassMonitor`.

## Upgrade or remove

Turn off startup at sign-in and quit first. Back up the portable folder. To upgrade an installed sensor host, wait for it to exit, use the old EnhancedSetup.exe to confirm removal, then use the new installer to enable it. Updating the widget alone leaves the host unchanged.

If setup was interrupted, quit the widget and wait for the host to stop. Run the v0.3.4 installer to remove a verified leftover folder or task. Then run it again to install. Stop if the safety checks fail.

To migrate preferences, copy Glass.ini, Glass.ini.gpu, Glass.ini.mode and Glass.ini.language if present into the new portable folder before starting it. Re-enable startup if desired. These files may contain monitor names and GPU identifiers. Redact them before sharing a report.

To uninstall, follow the removal step above if you installed the host. Delete the portable folder only after saving any settings you want to keep. The installer leaves personal settings and drivers in place.
