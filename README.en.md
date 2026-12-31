# Glass Monitor

[简体中文](README.md) · **English**

A compact hardware monitor for your Windows desktop. It stays monochrome until you hover. CPU and GPU history show changes over time, while the bars reveal whether a few logical processors are carrying most of the load.

### [Download Glass Monitor](https://github.com/whitetea713/GlassMonitor/releases/latest/download/GlassMonitor-Setup.exe)

Windows x64 · .NET Framework 4.8 · About 3.3 MB

Use **GlassMonitor-Setup.exe** for both installation and updates. No extraction needed. To update, right-click the widget, choose **Quit Glass Monitor**, then run the installer. Your preferences are kept.

The installer is unsigned. Windows may warn about an unknown publisher. [Verify the download](docs/Getting-started.en.md#verify) · [User guide](docs/Getting-started.en.md) · [Changelog](CHANGELOG.md) · [Known limitations](docs/Limitations.en.md)

| On the desktop | On hover |
| :---: | :---: |
| ![Monochrome widget with CPU and GPU graphs and memory rings](docs/images/idle.png) | ![Color view with temperatures, power, voltage and fan speeds](docs/images/hover.png) |

*Earlier Windows 11 screenshots with Enhanced Sensors. The current version uses GiB. Available readings depend on your hardware.*

## Get started

1. Run the installer for your Windows account. You can reopen the widget by searching for **Glass Monitor** in Start.
2. Basic monitoring needs no administrator rights or extra drivers. Drag to move the widget. Right-click for settings, including **Launch at Login**.
3. For additional temperature, power, voltage and fan readings, turn on **Enhanced Sensors**. First-time host setup requires elevation under the same account. Some readings require [PawnIO](https://pawnio.eu/). Glass Monitor does not install drivers automatically.

## Desktop controls

![English context menu with automatic GPU selection and two graphics adapters](docs/images/menu.en.png)

- **Hover over a bar** to see the physical core, logical processor and usage. Core types appear only when Windows provides reliable topology information.
- **Lock Position** prevents accidental dragging. **Always on Top** keeps the widget above regular windows.
- **GPU → Automatic** selects an adapter based on activity and power state. You can also choose a device. Laptops and sleeping GPUs may have fewer readings.
- **Language** offers System Default, 简体中文 and English. Unsupported languages fall back to English.
- **Shift + right-click** to export local diagnostics. Review the file before sharing. There is no automatic upload.

[Update or uninstall](docs/Getting-started.en.md#update) · [Other download options](docs/Getting-started.en.md#portable)

## Development and privacy

Run `build.cmd basic` from the repository root on Windows 11 x64 for an offline client build. Use `build.cmd` for the full build. It downloads and verifies pinned dependencies on the first run. [Development notes (中文)](docs/Development.md) · [Deployment (中文)](docs/Deployment.md) · [SensorHost protocol (中文)](docs/SensorHost.md)

Glass Monitor does not upload monitoring data or check for updates in the background. Settings may contain display and GPU identifiers. Avoid sharing your working directory. [Privacy](PRIVACY.md#privacy-and-local-data) · [Security](SECURITY.md#security-notes)

Original project code is licensed under [MPL-2.0](LICENSE). [Third-party components](THIRD-PARTY-NOTICES.md) retain their own licenses and attribution.
