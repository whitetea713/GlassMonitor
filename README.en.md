# Glass Monitor

[简体中文](README.md) · **English**　|　Windows x64 · .NET Framework 4.8 · [MPL-2.0](LICENSE)

A compact hardware monitor that lives on your Windows desktop. It stays monochrome until you hover. CPU and GPU history show changes over time, while the bars reveal whether a few logical processors are carrying most of the load.

[Download v0.3.4](https://github.com/whitetea713/GlassMonitor/releases/tag/v0.3.4) · [First run](docs/Getting-started.en.md) · [Changelog](CHANGELOG.md) · [Known limitations](docs/Limitations.en.md)

| On the desktop | On hover |
| :---: | :---: |
| ![Monochrome widget with CPU and GPU graphs and memory rings](docs/images/idle.png) | ![Color view with temperatures, power, voltage and fan speeds](docs/images/hover.png) |

*Captured in enhanced mode on Windows 11 with an earlier build. Version 0.3.4 labels RAM and GPU memory in GiB instead of GB. Available readings depend on your hardware. The widget and installer support English and Simplified Chinese.*

## Get started

Start with [Basic.zip](https://github.com/whitetea713/GlassMonitor/releases/download/v0.3.4/GlassMonitor-0.3.4-win-x64-Basic.zip). [Verify its SHA-256](docs/Getting-started.en.md), extract the entire archive into a permanent folder you can write to, then run **GlassMonitor.exe**. The widget appears at the top right of your primary display. Basic mode needs no installation or elevation.

| What you want to see | Package |
| --- | --- |
| CPU and GPU activity, history, per-thread load, RAM and GPU memory. Some NVIDIA desktops also report GPU temperature, power and fan speed | **Basic** |
| Additional CPU temperature, power, voltage and motherboard fan readings where supported | [Enhanced.zip](https://github.com/whitetea713/GlassMonitor/releases/download/v0.3.4/GlassMonitor-0.3.4-win-x64-Enhanced.zip) includes the same widget and an optional installer |

**Choose one archive.** Enhanced setup requires elevation under your own account and creates an on-demand task. It installs no driver. Some values may be unavailable without compatible hardware or drivers. This release is unsigned. Download it from this repository.

**Test coverage** · v0.3.4 was tested on Windows 11 x64 with a hybrid Intel CPU, Intel integrated graphics and an NVIDIA discrete GPU. AMD systems, laptop battery life, multiple discrete GPUs, multiple processor groups and mixed-DPI displays need more hardware testing. [See test coverage and limitations](docs/Limitations.en.md).

## Desktop controls

![English context menu with automatic GPU selection and two graphics adapters](docs/images/menu.en.png)

- **Drag** to move the widget. Right-click it to open the menu, then left-click an item. Lock its position, return it to the top right or enable startup at sign-in.
- **Hover over a bar** to see the logical processor, physical core and usage. Core types appear only when Windows provides enough topology information.
- **GPU → Automatic** selects an adapter based on activity and power state. You can also select a device manually. Laptops use passive monitoring, so sleeping GPUs may have no readings.
- **Language** switches between System Default, 简体中文 and English immediately. The default follows the Windows display language, falling back to English for unsupported languages.
- **Quit Glass Monitor** quits the widget. Run GlassMonitor.exe again to reopen it. Turn off startup at sign-in before moving the folder.

See the [English setup and removal guide](docs/Getting-started.en.md) for language settings, upgrade instructions and troubleshooting.

## Build and privacy

Run `build.cmd basic` from the repository root on Windows 11 x64 for an offline client build. Use `build.cmd` for the full build. It downloads and verifies pinned NuGet packages on the first run. [Development notes (中文)](docs/Development.md)

Glass Monitor does not upload monitoring data. Portable settings may contain display and GPU identifiers. Avoid sharing your working directory. [Privacy](PRIVACY.md#privacy-and-local-data) · [Security](SECURITY.md#security-notes)

Original project code is licensed under [MPL-2.0](LICENSE). [Third-party components](THIRD-PARTY-NOTICES.md) retain their own licenses and attribution.
