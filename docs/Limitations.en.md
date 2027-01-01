# Known limitations in v0.5.4

[Hybrid graphics testing](Testing.md) enables guarded NVIDIA queries on eligible laptops on AC with sustained external GPU work. Windows power information can lag. Sleep timing still needs real laptop testing. Laptop GPU voltage stays disabled.

Paired bars and processor group layouts have passed simulated replay. Testing on physical SMT and multi-group systems is still needed. Uncertain mappings keep separate bars.

History contains at most 60 real samples from the last 60 seconds. Package thermal flags require a supported Intel CPU and a successful read. Sampling may miss transients and sticky status may predate the window. High temperature, zero headroom or a lower clock alone cannot prove thermal throttling. Without a valid supply reading the CPU field can show the highest current Intel per-core voltage code. This reference is marked IntelCodeMax_V and Vsrc=13 in diagnostics. Values from different sources may not be comparable.

Lenovo and ASUS firmware support needs real hardware tests. A fan first seen at zero may remain hidden until it spins. Numbered fans do not imply physical positions. When desktop sources may overlap, preferring the named group can also hide an independent numbered channel. Its reading remains in diagnostics. A laptop or compact PC may control cooling at the system level. An empty GPU fan list gives no evidence that a fan has stopped. NVML expected RPM can differ from a board tachometer reading. Diagnostics do not activate a sleeping GPU. An older, unauthorized or offline host may leave out enhanced details.

Setup updates the existing installation for the current account. Quit manually if setup cannot confirm the widget's account, session and installed path. The app respects Windows policy. A recent event or last task result alone cannot establish the current cause. Missing evidence does not rule out a block.

[简体中文](Limitations.md) · [First run](Getting-started.en.md) · [Home](../README.en.md)

## Test coverage

Always on Top applies to regular windows. Exclusive full-screen apps and other topmost windows can still cover the widget.

Local Windows 11 x64 testing of v0.4.2 covered installation, the Start shortcut, reinstall, uninstall registration and updating an existing v0.4.0 host. The test system has a hybrid Intel CPU, Intel integrated graphics and an NVIDIA discrete GPU. A hosted runner cannot validate interactive UAC or physical hardware coverage.

During a 24-hour run on this PC, memory use and thread counts dropped after AR glasses were disconnected. One sample expired in single-display mode. The next check 10 seconds later was healthy. The cause is unknown.

AMD hardware, other motherboards, multiple discrete GPUs, laptop battery life, sleep and resume, mixed-DPI dragging and other external display configurations need more testing. Multiple processor groups were tested with simulated data. CPU usage across groups is unavailable if any logical processor lacks a valid reading.

## Installation

- **Unsigned binaries.** There is no automatic updater. Check the [download and upgrade instructions](Getting-started.en.md). Installing or removing Enhanced Sensors requires elevation by the same signed-in account. Setup offers the included official PawnIO installer only when the driver is missing and the user opts in.
- Copies under the same account share the installed host. Turn off Launch at Login before moving the portable folder because the startup entry stores its full path.
- If the host stays offline for 20 seconds, check the menu status and export diagnostics. Verify installation and task availability. Do not change the elevated task's action.

## Sensor coverage

- Missing, ambiguous or unsupported readings can be blank. Multiple CPU sockets are not supported for enhanced CPU readings. The host skips ambiguous AMD temperature sources and skips GPU voltage when AMD integrated graphics are present.
- Passive GPU readings can lag. Sleeping GPUs are not forced awake. On laptops or when power status is uncertain, extra GPU readings may be unavailable.
- Vcore uses named hardware channels without independent electrical calibration. Firmware, bus contention and other monitoring tools can interrupt readings. Recovery may affect other tools polling the same chip.
- A pump is shown only after a positive reading in the current session. A zero reading alone cannot distinguish a stopped pump from an unused header. The widget does not control cooling or provide thermal protection.
