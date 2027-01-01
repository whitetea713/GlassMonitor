# Glass Monitor

[简体中文](README.md) · [User guide](docs/Getting-started.en.md) · [Changelog](CHANGELOG.md)

I like the desktop widgets on macOS, so I made one for my Windows PC. When the fans suddenly spin up, I can glance at the two graphs in the corner and see what the CPU and GPU were doing a few seconds ago.

**[Download Glass Monitor v0.5.4 for Windows x64](https://github.com/whitetea713/GlassMonitor/releases/latest/download/GlassMonitor-Setup.exe)** · About 7.1 MB · Requires .NET Framework 4.8

Run `GlassMonitor-Setup.exe` to install or update. When updating, let setup close and reopen the widget when prompted. Your preferences are preserved. The installer is unsigned, so Windows may show an unknown publisher warning. [Verify the download](docs/Getting-started.en.md#verify)

![The same sample CPU, GPU, memory and fan readings in the monochrome desktop widget on the left and in color on hover on the right.](docs/images/desktop.png)

*The widget stays monochrome until you hover. Both views show the same sample readings with Enhanced Sensors on.*

My favorite part is the row of bars under CPU. Overall usage is only **28%** in the picture, yet the third bar in the P group is nearly full. In v0.5.0, shown here, each bar represents one logical processor. Hover over it to see its usage and which physical core it belongs to.

**[What's new in v0.5.4?](CHANGELOG.md)** Two threads on the same physical core now share a bar. At 95% and 44% load, the bright fill reaches 44% and a softer band extends to 95%. Hover to see both readings. This update also improves laptop GPU monitoring, fan and voltage readings, and adds up to 60 seconds of local diagnostic history.

## Make it yours

Open **Glass Monitor** from Start. Drag the widget where you want it, then right-click to lock it in place, pick a GPU or enable **Launch at Login**. Turn on **Always on Top** to keep it visible over regular windows.

The default setup shows CPU and GPU activity and memory usage without admin rights or extra drivers.

For temperatures, power, voltages and fan speeds, right-click and turn on [Enhanced Sensors](docs/Getting-started.en.md#sensors). The first time, approve the admin prompt with your current Windows account. Some readings require [PawnIO](https://pawnio.eu/). If it is missing, you can install the included official driver alongside the sensor host or install just the host.

[Update or uninstall](docs/Getting-started.en.md#update) · [Portable version](docs/Getting-started.en.md#portable) · [Known limitations](docs/Limitations.en.md)

## How does it work on your PC?

Most of my testing happens on my own desktop. On laptops and mini PCs, the system may manage cooling for the GPU. If a speed is missing, the fan may still be spinning.

If a reading is missing or looks wrong, please [open an issue](https://github.com/whitetea713/GlassMonitor/issues/new) with your PC model, Windows and Glass Monitor versions, what you expected to see and what appeared instead. If the manufacturer's utility shows that fan, its exact label is especially useful.

For a closer look, hold **Shift**, right-click the widget and choose **Export Diagnostics…**. The report stays on your PC. Glass Monitor doesn't upload readings or check for updates in the background. Share only the relevant lines in public and leave out full reports, configuration files and desktop screenshots.

[Privacy](PRIVACY.md#privacy-and-local-data) · [Report a security issue privately](SECURITY.md#security-notes)

<details>
<summary>Build from source</summary>

On Windows 11 x64, run `build.cmd basic` from the repository root for an offline client build. For a full build, run `build.cmd`. The first run downloads and verifies pinned dependencies.

[Development](docs/Development.md) · [Deployment](docs/Deployment.md) · [SensorHost protocol](docs/SensorHost.md) (in Chinese)

</details>

Glass Monitor is licensed under [MPL-2.0](LICENSE). [Third-party components](THIRD-PARTY-NOTICES.md) retain their own licenses and attribution.
