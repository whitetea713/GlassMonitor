# Known limitations in v0.3.4

[简体中文](Limitations.md) · [First run](Getting-started.en.md) · [Home](../README.en.md)

## Test coverage

The physical test system ran Windows 11 x64 with a hybrid Intel CPU, Intel integrated graphics and an NVIDIA discrete GPU. Local tests covered installation, removal, cleanup of a leftover folder or task, and recovery after a host restart. The last clean hosted Windows test covered [v0.3.3](https://github.com/whitetea713/GlassMonitor/actions/runs/52164087670). Clean-system verification and a continuous 24-hour test are still outstanding for v0.3.4.

AMD hardware, other motherboards, multiple discrete GPUs, laptop battery life, sleep and resume, mixed-DPI dragging and AR display hot-plugging need more testing. Multiple processor groups were tested with simulated data. CPU usage across groups is unavailable if any logical processor lacks a valid reading.

## Installation

- **Unsigned binaries.** There is no automatic updater. Check the [download and upgrade instructions](Getting-started.en.md). Installing or removing Enhanced Sensors requires elevation by the same signed-in account. Setup does not install the PawnIO driver.
- Copies under the same account share the installed host. Turn off Launch at Login before moving the portable folder because the startup entry stores its full path.
- If the menu says **Check sensor host**, verify installation and task availability. Do not change the elevated task's action.

## Sensor coverage

- Missing, ambiguous or unsupported readings can be blank. Multiple CPU sockets are not supported for enhanced CPU readings. The host skips ambiguous AMD temperature sources and skips GPU voltage when AMD integrated graphics are present.
- Passive GPU readings can lag. Sleeping GPUs are not forced awake. On laptops or when power status is uncertain, extra GPU readings may be unavailable.
- Vcore uses named hardware channels without independent electrical calibration. Firmware, bus contention and other monitoring tools can interrupt readings. Recovery may affect other tools polling the same chip.
- A pump is shown only after a positive reading in the current session. A zero reading alone cannot distinguish a stopped pump from an unused header. The widget does not control cooling or provide thermal protection.
