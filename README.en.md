# Glass Monitor

[简体中文](README.md) · **English**　|　Windows x64 · .NET Framework 4.8 · [MPL-2.0](LICENSE)

A compact hardware monitor that lives on your Windows desktop. It stays monochrome until you hover. CPU and GPU history show changes over time, while the bars reveal whether a few logical processors are carrying most of the load.

[**Install or update · v0.4.6-preview.1**](https://github.com/whitetea713/GlassMonitor/releases/download/v0.4.6-preview.1/GlassMonitor-Setup.exe) · [ZIP](https://github.com/whitetea713/GlassMonitor/releases/download/v0.4.6-preview.1/GlassMonitor-0.4.6-preview.1-win-x64.zip) · [Checksums](https://github.com/whitetea713/GlassMonitor/releases/download/v0.4.6-preview.1/SHA256SUMS.txt) · [First run](docs/Getting-started.en.md) · [Changelog](CHANGELOG.md) · [Known limitations](docs/Limitations.en.md)

| On the desktop | On hover |
| :---: | :---: |
| ![Monochrome widget with CPU and GPU graphs and memory rings](docs/images/idle.png) | ![Color view with temperatures, power, voltage and fan speeds](docs/images/hover.png) |

*Earlier Windows 11 screenshots with Enhanced Sensors. The current version uses GiB. Available readings depend on your hardware.*

[**Preview guide**](docs/Preview.md) · This build updates your installed copy in place and keeps preferences. For daily use, choose [stable](https://github.com/whitetea713/GlassMonitor/releases/latest). To troubleshoot Enhanced Sensors, Shift + right-click the widget and choose **Export Diagnostics…**. Review the local file before sharing.

## Get started

Download the standalone installer or extract the portable ZIP into a folder only you can write to. The binaries are unsigned. [Check SHA-256](docs/Getting-started.en.md).

| Use | Open | Remove |
| --- | --- | --- |
| Everyday use | **GlassMonitor-Setup.exe** (also in the ZIP as Install.exe) installs for your account and adds a Start shortcut | Quit and uninstall Glass Monitor from Windows Settings → Apps → Installed apps |
| Portable | **GlassMonitor.exe** runs directly. Keep portable.flag | Disable Launch at Login, quit and delete the extracted folder |

Basic readings include CPU, GPU, per-thread activity, history and memory. For supported temperatures, power, voltage and fan speeds, right-click the widget and enable **Enhanced Sensors**. If the host is missing, the portable app asks before switching to an installed copy. Choose No to stay portable.

Installing the widget does not need elevation. The optional sensor host requires UAC under the same account. Some readings need [PawnIO](https://pawnio.eu/). The app does not install or start drivers. You can skip the driver prompt.

## Desktop controls

![English context menu with automatic GPU selection and two graphics adapters](docs/images/menu.en.png)

- **Drag** to move the widget. Right-click it to open the menu, then left-click an item. Lock its position or enable startup at sign-in.
- **Hover over a bar** to see the logical processor, physical core and usage. Core types appear only when Windows provides enough topology information.
- **GPU → Automatic** selects an adapter based on activity and power state. You can also select a device manually. Laptops use passive monitoring, so sleeping GPUs may have no readings.
- **Language** switches between System Default, 简体中文 and English immediately. The default follows the Windows display language, falling back to English for unsupported languages.
- Download the installer from the [Preview page](https://github.com/whitetea713/GlassMonitor/blob/preview/docs/Preview.md) and follow the prompts to close and update the installed widget. No background update service is used.
- **Quit Glass Monitor** exits the widget. Reopen from Start or the portable folder. Disable Launch at Login before moving the portable folder.

[Installation, upgrade and removal](docs/Getting-started.en.md) · [Hardware coverage](docs/Limitations.en.md)

## Build and privacy

Run `build.cmd basic` from the repository root on Windows 11 x64 for an offline client build. Use `build.cmd` for the full build. It downloads and verifies pinned NuGet packages on the first run. [Development notes (中文)](docs/Development.md)

Glass Monitor does not upload monitoring data. Portable settings may contain display and GPU identifiers. Avoid sharing your working directory. [Privacy](PRIVACY.md#privacy-and-local-data) · [Security](SECURITY.md#security-notes)

Original project code is licensed under [MPL-2.0](LICENSE). [Third-party components](THIRD-PARTY-NOTICES.md) retain their own licenses and attribution.
