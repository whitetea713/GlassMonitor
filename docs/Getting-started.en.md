# Your first run

[Home](../README.en.md) · [简体中文](Getting-started.md) · [Download v0.4.6-preview.1](https://github.com/whitetea713/GlassMonitor/releases/tag/v0.4.6-preview.1)

Use Windows x64 with .NET Framework 4.8. Most testing has been on Windows 11.

## 1. Verify the download

Under **Assets** download **GlassMonitor-Setup.exe** or the portable ZIP and [SHA256SUMS.txt](https://github.com/whitetea713/GlassMonitor/releases/download/v0.4.6-preview.1/SHA256SUMS.txt). The source archives are for developers. Open PowerShell in the download folder.

```powershell
Get-FileHash .\GlassMonitor-Setup.exe -Algorithm SHA256
# Portable
# Get-FileHash .\GlassMonitor-0.4.6-preview.1-win-x64.zip -Algorithm SHA256
```

Compare the entire hash, ignoring case. Stop if it differs. The release is unsigned. Checksums verify integrity but cannot independently establish publisher identity.

## 2. Open the widget

Run the EXE directly. For the portable ZIP, extract everything into a private writable folder.

- **GlassMonitor-Setup.exe** (or Install.exe in the ZIP) installs for your account and adds a Start shortcut without elevation. Launch at Login is off by default.
- **GlassMonitor.exe** runs portably. Keep portable.flag. Portable startup does not install a host, shortcut or uninstall entry.

Drag with the left mouse button. Right-click the widget to open the menu, then left-click to choose. Switches leave the menu open. Click outside to dismiss it.

**Language** changes the interface immediately. System Default follows the Windows display language at startup. Simplified Chinese displays Chinese. English and all unsupported languages use English. To switch from Chinese, choose **语言 → English**.

| Menu item | Action |
| --- | --- |
| Lock Position | Lock or unlock the widget position |
| Always on Top | Keep the widget above regular windows. Off by default. Changes apply immediately and persist across restarts. Exclusive full-screen apps may cover the widget. |
| Launch at Login | Start at sign-in using the current path |
| GPU → Automatic | Choose automatically or pick an adapter by name |
| Enhanced Sensors | Connect to the optional sensor host |
| Language | System Default, 简体中文 or English |
| Quit Glass Monitor | Reopen from Start or your portable folder |

## 3. Optional enhanced sensors

1. Turn on **Enhanced Sensors** in the widget menu. An existing usable host connects directly. If one is missing, the portable copy asks before switching to an installed copy. Choose No to stay portable.
2. Follow setup. If prompted, import the adjacent portable settings and its matching login entry. Existing installed preferences take priority. The guided flow switches to the installed copy.
3. Approve the optional host and UAC under the same account. Another administrator account cannot approve on your behalf. Cancellation leaves basic readings available. The host lives in Program Files and uses an on-demand task shared across copies under your account.
4. If PawnIO is missing, stopped or cannot be checked, choose No to keep using the widget without it, or visit the [official website](https://pawnio.eu/) to learn about the signed driver. The app does not install, start or remove drivers. Even with a driver, readings depend on the hardware.
5. Allow a few seconds for initialization. Turning the switch off stops requests without removing the host.

## Export diagnostics

Hold **Shift** and right-click the widget. Left-click **Export Diagnostics…** and save a local `.txt` file. The normal menu is unchanged. Review the file before sharing. There is no automatic upload.

Basic mode works too. For raw candidates enable Enhanced Sensors and wait for a connection. Raw diagnostics require host 0.4.5 or later. If offline, the report checks version, task state, communication and recent matching Windows Code Integrity events separately. A failed check still leaves the other results available. Keep system protections enabled.

Widget, live channel and next-sample values can differ. Candidates may be filtered before publication. Unrecognized labels appear as [unlisted]. A missing value does not establish that the device is absent.

## Troubleshooting

- **Offline** — after 20 seconds, reopen the menu, note the status and Shift + right-click to export diagnostics. Do not edit its action or relax permissions. [Known limitations](Limitations.en.md)

- **No second window** — only one copy runs per session. Check other monitors or quit the previous copy.
- **Missing temperatures or fan speeds** — some readings require compatible hardware, permissions and an existing driver. Values may be blank or hidden. A confirmed stopped fan can show 0 RPM.
- **Sleeping GPU** — laptops and systems with uncertain power status use passive readings. Manual selection preserves these restrictions.
- **Settings do not stick** — check the folder is writable and contains portable.flag. Without it, settings go to `%LocalAppData%\GlassMonitor`.

## Upgrade or remove

- **Installed update** · Download and verify [Preview](https://github.com/whitetea713/GlassMonitor/blob/preview/docs/Preview.md). Run GlassMonitor-Setup.exe and confirm closing the installed widget to reopen it after setup. Quit manually if prompted. Setup keeps settings and may offer an update for a compatible older host. Preview and stable share one installation. See [rollback instructions](Preview.md).
- **Portable update** · Quit and replace the package files in the same location, keeping Glass.ini, Glass.ini.gpu, Glass.ini.mode and Glass.ini.language. Disable Launch at Login before moving folders. To migrate an older version, put those files beside the new Install.exe before installing. Only a startup entry pointing at the adjacent portable executable can be migrated.
- **Installed removal** · Quit and select Glass Monitor under Windows Settings → Apps → Installed apps → Uninstall. If a shared host is present, removal needs confirmation and UAC. Other portable copies lose access to that host. Choose whether to keep installed settings. Only a login entry pointing at the installed widget is removed.
- **Portable removal** · Disable Launch at Login, quit and delete the extracted folder. Installed copies do not remove downloaded or portable files. Legacy standalone hosts can also be removed with their original EnhancedSetup.exe.

Installed preferences live in `%LocalAppData%\GlassMonitor`. Redact hardware IDs and user paths before sharing diagnostics.
