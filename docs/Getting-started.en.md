# Glass Monitor user guide

[Home](../README.en.md) · [简体中文](Getting-started.md)

Glass Monitor requires Windows x64 and .NET Framework 4.8. Most testing has been on Windows 11.

[Update or uninstall](#update) · [Right-click menu](#menu) · [Enhanced Sensors](#sensors) · [Troubleshooting](#help) · [Portable version](#portable)

## Download and install

1. [Download Glass Monitor](https://github.com/whitetea713/GlassMonitor/releases/latest/download/GlassMonitor-Setup.exe) and save **GlassMonitor-Setup.exe**. Use this same file for installation and updates. No extraction is needed. Already installed? Follow the [update steps](#update).
2. [Verify the file](#verify), double-click it and follow the wizard. Setup installs for your account without elevation. Launch at Login is off by default.
3. The widget first appears in the upper-right corner of the primary display. If you do not see it, search for **Glass Monitor** in Start. Basic monitoring works without PawnIO.

<a name="verify"></a>
### Verify the download

The installer is unsigned and Windows may display a SmartScreen warning. Confirm that you downloaded it from this project's [GitHub release](https://github.com/whitetea713/GlassMonitor/releases/latest). If Windows policy blocks the file, keep protections enabled and note the message.

Open PowerShell in the download folder and run the command below. If your browser added a number to the filename, use the actual filename.

```powershell
Get-FileHash .\GlassMonitor-Setup.exe -Algorithm SHA256
```

Compare the entire hash with the installer SHA-256 in the matching release notes. Ignore case. Stop if they differ. The checksum verifies integrity but cannot independently establish publisher identity.

**v0.5.0 installer** · `f556a81a94c48f75abf44399bf168a898dc6ef3be6ee0d73611878481b09ce64`

<a name="update"></a>
## Update or uninstall

- **Update** · Download and run the latest **GlassMonitor-Setup.exe**. If setup recognizes the installed widget for your account, allow it to close and reopen the widget. If asked to quit manually, right-click the widget and choose **Quit Glass Monitor**. Setup updates in place and keeps the widget position, login preference and other settings. A compatible older sensor host may prompt for a separate update. There are no background downloads.
- **Uninstall** · Quit the widget. Open Windows Settings → Apps → Installed apps and uninstall **Glass Monitor**. If a shared host is installed, confirm its removal and approve UAC to continue. Other portable copies will lose that host. Setup removes the installed app's login entry and offers to keep or delete settings. PawnIO and portable folders remain.
- **Settings** · The installed app uses `%LocalAppData%\GlassMonitor`. Direct downgrades are unsupported.

<a name="menu"></a>
## Right-click menu

Drag with the left mouse button. Right-click to open the menu, then left-click to select an item. Switches leave the menu open. Click outside to dismiss it. Only one copy runs per Windows session.

Left-click **GPU** or **Language** to open its page inside the menu. Choosing an option takes you back automatically. Click the back row or press `Esc` or `←` to return without changing anything. Press `Esc` again to close the menu.

<img src="images/menu.en.png" width="600" alt="Right-click menu with Enhanced Sensors on, Always on Top and Launch at Login off">

*This earlier menu shows sample readings. In v0.5.0 the Language row also shows your selection. Enhanced Sensors is off on a fresh install.*

| Menu item | What it does |
| --- | --- |
| Lock Position | Prevent accidental dragging. Unlock to move the widget again |
| Always on Top | Keep the widget above ordinary windows. Off by default. Exclusive full-screen apps may cover it |
| GPU → Automatic | Select an adapter based on activity and power state, or pick one by name |
| Launch at Login | Start at sign-in. Off by default |
| Enhanced Sensors | Connect to the optional sensor host or start setup |
| Language | Switch immediately between English, 简体中文 and System Default. Unsupported languages fall back to English |
| Quit Glass Monitor | Exit the widget. Open it again from Start |

To switch from Chinese, select **语言 → English**.

<a name="sensors"></a>
## Optional enhanced sensors

1. Right-click the widget and turn on **Enhanced Sensors**. If a usable host is already installed for this account, the widget connects to it.
2. For a new host, approve UAC with the **current Windows account**. Cancelling leaves basic monitoring available. The host lives in Program Files and runs through an on-demand task for your account. Turning the switch off stops requests and keeps the host installed.
3. If PawnIO is missing, stopped or cannot be checked, choose **No** to continue or visit the [PawnIO website](https://pawnio.eu/) to learn about the driver. Glass Monitor will not install, start or remove it automatically.
4. Give the sensors a few seconds to initialize. Temperature, power, voltage and fan readings depend on hardware, drivers, permissions and power state.

<a name="help"></a>
## Troubleshooting

| Symptom | What to check |
| --- | --- |
| No second widget | Check other displays and running copies. Quit the previous copy before switching between installed and portable modes |
| GPU asleep or partial readings | Check the GPU submenu. Laptops and systems with unknown power state use conservative monitoring even with manual selection |
| Missing fan speeds | The motherboard or firmware may manage cooling. Only identifiable readings appear. A missing value does not mean the fan has stopped. A known stopped fan can show 0 RPM |
| Host stays offline | Wait about 20 seconds and reopen the menu. If you see **Check sensor host**, follow the steps below to export a report. Keep system protections and task permissions intact |
| Portable preferences disappear | Check that the folder is writable, `portable.flag` is present and you opened the intended copy |

## Export diagnostics

Hold **Shift** and right-click the widget, then left-click **Export Diagnostics…**. Choose a local TXT file. This works in basic mode too. Reports are never uploaded automatically. Review the text before sharing and keep device IDs and personal paths private.

Raw sensor data requires host 0.4.5 or later. With Enhanced Sensors connected, export requests the next sample and waits about four seconds for a response. The widget snapshot, live channel and next sample can differ in time. A candidate may be filtered before publication. Unrecognized names appear as `[unlisted]`.

For missing fan readings, update the sensor host and look for `[Fan diagnostics v2]`. No enumerated channels, missing readings and 0 RPM are separate outcomes. Even when the host is offline, reports can include version, task and connection status and relevant Windows policy events.

<a name="portable"></a>
## Other download options

For portable use, download the [v0.5.0 ZIP](https://github.com/whitetea713/GlassMonitor/releases/download/v0.5.0/GlassMonitor-0.5.0-win-x64.zip). The v0.5.0 [SHA256SUMS.txt](https://github.com/whitetea713/GlassMonitor/releases/download/v0.5.0/SHA256SUMS.txt) covers both the standalone installer and the portable ZIP.

1. Run `Get-FileHash .\GlassMonitor-0.5.0-win-x64.zip -Algorithm SHA256` in the download folder. Verify the hash and extract all files to a private writable folder.
2. Open **GlassMonitor.exe** directly. Keep `portable.flag` so your settings stay with the app. You can leave `Install.exe` unused.
3. To switch manually, quit the widget first, then run `Install.exe` inside the portable folder and confirm migration. Enabling Enhanced Sensors without an existing host also offers this switch. Choose **No** to stay portable. Existing installed preferences take priority. Only a login entry pointing to the adjacent portable app can migrate.

**Portable update** · Quit the widget. Replace the package files in the same directory, keeping `Glass.ini`, `Glass.ini.gpu`, `Glass.ini.mode` and `Glass.ini.language`. Disable Launch at Login before moving folders.

**Portable removal** · Disable Launch at Login, quit and delete the extracted folder. Remove a separately installed host through the installed app's uninstaller or its original legacy setup tool.

[Known limitations](Limitations.en.md) · [Privacy](../PRIVACY.md#privacy-and-local-data)
