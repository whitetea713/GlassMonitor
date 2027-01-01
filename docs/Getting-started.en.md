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

**v0.5.4 installer** · `57c1a3cb359fd21babf6059964bd2aebe60e9aebe3ee5c074f314edfe283d362`

<a name="update"></a>
## Update or uninstall

- **Update** · Download and run the latest **GlassMonitor-Setup.exe**. If setup recognizes the installed widget for your account, allow it to close and reopen the widget. If asked to quit manually, right-click the widget and choose **Quit Glass Monitor**. Setup updates in place and keeps the widget position, login preference and other settings. If you use Enhanced Sensors, accept the host update to 0.5.4 and approve UAC when prompted for full fan, voltage and thermal diagnostics. There are no background downloads.
- **Uninstall** · Quit the widget. Open Windows Settings → Apps → Installed apps and uninstall **Glass Monitor**. If a shared host is installed, confirm its removal and approve UAC to continue. Other portable copies will lose that host. Setup removes the installed app's login entry and offers to keep or delete settings. PawnIO and portable folders remain.
- **Settings** · The installed app uses `%LocalAppData%\GlassMonitor`. Direct downgrades are unsupported.

<a name="menu"></a>
## Right-click menu

Hover over a CPU bar to see each logical processor’s usage. Two threads confirmed to share a physical core occupy one cell. The bright fill reaches the lower reading and a softer band extends to the higher one. Uncertain pairs stay separate.

Drag with the left mouse button. Right-click to open the menu, then left-click to select an item. Switches leave the menu open. Click outside to dismiss it. Only one copy runs per Windows session.

Left-click **GPU** or **Language** to open its page inside the menu. Choosing an option takes you back automatically. Click the back row or press `Esc` or `←` to return without changing anything. Press `Esc` again to close the menu.

<img src="images/menu.en.png" width="600" alt="Right-click menu with Enhanced Sensors on, Always on Top and Launch at Login off">

*This earlier menu shows sample readings. The Language row now shows your selection. Enhanced Sensors is off on a fresh install.*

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

1. Right-click the widget and turn on **Enhanced Sensors**. Follow the prompts to install the sensor host for your account if needed.
2. If PawnIO is missing, choose **Install both** to include the bundled, officially signed PawnIO 2.2.0 driver. No separate download is needed. Choose **Host only** to skip it. Some readings may be unavailable. To add the driver later, turn Enhanced Sensors off and on in the installed app and choose **Install driver**.
3. Approve UAC with the **current Windows account**. Cancelling leaves basic monitoring available. The host lives in Program Files and runs through an on-demand task for your account. Turning the switch off stops requests and keeps the host installed.
4. Give the sensors a few seconds to initialize. Temperature, power, voltage and fan readings depend on hardware, drivers, permissions and power state.

<a name="help"></a>
## Troubleshooting

| Symptom | What to check |
| --- | --- |
| No second widget | Check other displays and running copies. Quit the previous copy before switching between installed and portable modes |
| GPU asleep or partial readings | On eligible laptops, extra NVIDIA readings require AC power, battery saver off and sustained GPU work from another app. Selecting the GPU manually keeps these safeguards. Laptop GPU voltage stays disabled |
| Missing fan speeds | Some firmware does not expose RPM. A new channel reporting zero may need to spin up before it appears. Confirmed fans can show 0 RPM. Channel numbers do not indicate left or right |
| Host stays offline | Wait about 20 seconds and reopen the menu. If you see **Check sensor host**, follow the steps below to export a report. Keep system protections and task permissions intact |
| Portable preferences disappear | Check that the folder is writable, `portable.flag` is present and you opened the intended copy |

## Export diagnostics

Hold **Shift** and right-click the widget, then left-click **Export Diagnostics…**. Choose a local TXT file. This works in basic mode too. Reports are never uploaded automatically. Review the text before sharing and keep device IDs and personal paths private.

Export while the issue is happening. The report includes up to 60 seconds of real samples. With sensor host 0.5.4, check `[SensorHost history 60s]`. On supported Intel processors, `Now` reports package thermal limiting at the time of sampling. `Margin_C` shows thermal headroom. `Sticky` may predate the window. A `?` means unknown.

Measured CPU supply readings take priority. If you see `IntelCodeMax_V` or `Vsrc=13`, the widget shows the highest current Intel per-core voltage code. Treat this as a reference only. It does not measure Vcore.

With Enhanced Sensors connected, export requests the next sample and waits about four seconds for a response. The widget snapshot, live channel and next sample can differ in time. A candidate may be filtered before publication. Unrecognized names appear as `[unlisted]`.

For missing fan readings, update the sensor host and look for `[Fan diagnostics v2]`. No enumerated channels, missing readings and 0 RPM are separate outcomes. Even when the host is offline, reports can include version, task and connection status and relevant Windows policy events.

<a name="portable"></a>
## Other download options

For portable use, download the [v0.5.4 ZIP](https://github.com/whitetea713/GlassMonitor/releases/download/v0.5.4/GlassMonitor-0.5.4-win-x64.zip). The v0.5.4 [SHA256SUMS.txt](https://github.com/whitetea713/GlassMonitor/releases/download/v0.5.4/SHA256SUMS.txt) covers both the standalone installer and the portable ZIP.

1. Run `Get-FileHash .\GlassMonitor-0.5.4-win-x64.zip -Algorithm SHA256` in the download folder. Verify the hash and extract all files to a private writable folder.
2. Open **GlassMonitor.exe** directly. Keep `portable.flag` so your settings stay with the app. You can leave `Install.exe` unused.
3. To switch manually, quit the widget first, then run `Install.exe` inside the portable folder and confirm migration. Enabling Enhanced Sensors without an existing host also offers this switch. Choose **No** to stay portable. Existing installed preferences take priority. Only a login entry pointing to the adjacent portable app can migrate.

**Portable update** · Quit the widget. Replace the package files in the same directory, keeping `Glass.ini`, `Glass.ini.gpu`, `Glass.ini.mode` and `Glass.ini.language`. Disable Launch at Login before moving folders.

**Portable removal** · Disable Launch at Login, quit and delete the extracted folder. Remove a separately installed host through the installed app's uninstaller or its original legacy setup tool.

[Known limitations](Limitations.en.md) · [Privacy](../PRIVACY.md#privacy-and-local-data)
