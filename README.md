# Glass Monitor · 0.3.2 · Windows x64

Windows x64 常驻桌面监控卡片，WPF，.NET Framework 4.8。使用 Windows 系统计数器，按需读取显卡驱动自带的 NVML。基础版 NuGet 依赖为 0，构建和运行无需联网、管理员权限、额外的硬件访问驱动或计划任务。

项目自有源码采用 [MPL-2.0](LICENSE)。第三方文件保留各自的许可与署名。

This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

[隐私说明](PRIVACY.md) · [安全边界与问题反馈](SECURITY.md) · [第三方许可](THIRD-PARTY-NOTICES.md)

## 快速开始

从[私有发行页](https://github.com/whitetea713/GlassMonitor/releases/tag/v0.3.2)下载一个 ZIP，在固定的可写目录解压。两个包使用相同的卡片，一次只运行一份。右键卡片打开菜单，左键选择菜单项。可以锁定位置、回到右上角、管理登录启动、选择显卡和切换采集模式。

| 包 | 使用方式 |
| --- | --- |
| Basic | 直接打开 GlassMonitor.exe。适合无需安装组件的场景。 |
| Enhanced | 另含 EnhancedSetup.exe 和第三方声明。首次启用前退出卡片，运行安装工具并确认授权，再以普通权限打开卡片。 |

[使用与卸载](docs/Deployment.md) · [更新日志](CHANGELOG.md) · [已知限制](docs/Limitations.md) · [第三方许可](THIRD-PARTY-NOTICES.md)

## 发行包

运行 packaging\Build.ps1 生成基础版、可选增强版和 SHA-256 校验清单。未安装增强组件时默认使用基础模式。首次安装需要同账户管理员授权。已有组件时，增强包默认连接，右键开关保存的选择优先。此后卡片仍以普通权限运行，登录启动沿用右键菜单开关。完整安装、移除、升级、验收及限制见 [部署说明](docs/Deployment.md)。

## 构建

在 Windows 11 x64 上运行 build.cmd basic 可离线构建基础版。完整 build.cmd 还构建可选的 SensorHost，首次从 NuGet 下载[已锁定的依赖](THIRD-PARTY-NOTICES.md)并校验 SHA-256。使用 Visual Studio 前先运行 src\SensorHost\Restore.ps1。脚本调用系统的 64 位 .NET Framework MSBuild。也可以在具备 .NET Framework 4.8 桌面开发工具的 Visual Studio 中打开 GlassMonitor.sln，选择 Release / x64。项目使用 Windows 自带的 WinMetadata 编译玻璃背景。

    .\build.cmd basic
    .\src\GlassMonitor\bin\Release\GlassMonitor.exe

Release 目录只需要 GlassMonitor.exe。软件使用 asInvoker 和 Per-Monitor DPI Awareness V2。右键卡片可锁定、移回主屏、设置本版本的登录启动、切换显卡或退出。右键开关保持菜单展开。退出后再次打开 EXE 即可。

## 配置

- 普通模式使用 %LocalAppData%\GlassMonitor\Glass.ini、Glass.ini.gpu 和 Glass.ini.mode，分别保存位置与锁定状态、显卡选择和采集模式。
- 便携模式在 EXE 同目录放一个空文件 portable.flag。配置写入 EXE 所在目录，该目录需要可写。两种模式共享基础版单实例限制，切换模式前请先退出。
- 如需手动导入旧设置，请先退出基础版，将自己备份中的上述配置文件复制到目标配置目录。程序不会搜索其他安装目录，也不会自动启用开机启动。
- 登录启动由用户显式切换，使用当前用户 Run 下独立的 GlassMonitor.Basic 值。移动或移除 EXE 前先关闭本版本的登录启动。便携模式开启登录启动时也会写入此项。
- 配置可能包含显示器名称和显卡实例标识，请勿随源码或故障截图公开。

## 数据范围

CPU 总占用与 RAM 由系统 API 读取。按逻辑处理器读取 Windows 性能计数器获取负载和频率。按 Windows 拓扑排列核心。GPU 使用 DXCore 和 Windows GPU 计数器获取忙碌引擎负载及专用或共享显存。不同驱动提供的数据可能不同，休眠或不支持计数器的设备可能没有读数。

### 多 GPU 和节电策略

- 自动模式优先 Windows 报告为 D0 的设备。同为 D0 时比较最忙引擎负载，空闲时倾向核显，电池供电或开启节电时进一步提高核显优先级。普通模式连续 4 次、低功耗模式连续 2 次领先才切换。当前卡休眠或掉线时可立即回退。
- 右键展开 GPU 子菜单选择设备，手动指定休眠卡时保留休眠状态。已选设备断开时临时自动选择，重新识别后恢复。PCI 身份不唯一时按 LUID 区分，同名卡附加序号，这种临时选择不跨进程保存。
- 电池供电、交流状态未知或系统节电时 GPU 查询约每 2 秒一次，常规设备重扫约每 120 秒一次。其他情况下分别约为 1 秒、30 秒。显示器、设备树变化或系统恢复时可提前重扫。CPU、界面和历史记录节拍不变，低频 GPU 读数在两次更新间复用。
- 笔记本即使接通交流电也只使用 Windows 被动路径。手动选择不能放宽 NVML 条件。全部 GPU 休眠时关闭 GPU 性能计数器。硬件状态来自 Windows，报告可能滞后，未保证所有驱动或固件绝不会唤醒显卡。

### 可选的 NVIDIA 普通权限读数

只在当前选择的 NVIDIA 独显连续两次处于 D0、适配器身份可确认、只有一张 NVIDIA 显卡、Windows 报告台式平台且接通交流电、无电池、节电关闭时，才尝试使用系统目录中的 nvml.dll。通过 PCI 地址绑定显卡。笔记本及状态未知的设备沿用被动采集。当前策略较保守，接入 UPS 的台式机也可能跳过 NVML。

支持时读取 GPU 核心频率、温度、功耗和风扇实际 RPM。多风扇转速取平均，0 表示停转，不把风扇百分比转换成 RPM。驱动缺失或调用失败时保留 Windows 的负载、显存与适配器选择。无可靠数据的电压和 CPU 高级参数仍显示横线。基础版不访问其他版本的共享内存或计划任务。

### 可选的电压与风扇

增强包可读取可确认来源的 CPU Vcore、GPU 核心电压和具名风扇、水泵。本次运行中从未报告正转速的水泵接口默认隐藏，已识别水泵停转后显示 0 RPM。详见[来源优先级及探测方法](docs/SensorHost.md)。从 2F 升级时需要同时更新用户端和受保护的 SensorHost，旧版任务和文件不会自动被替换。

### 数据模型

Readings.cs 中的 Reading 保存数值、单位、来源、有效状态及 UTC 时间戳。ICollector<T> 供系统和显卡批量采样共用。异步 GPU 读数超过 5 秒后按过期处理。UI 的数字格式、历史图和缺数据布局保持独立。

## 工程结构

解决方案包含独立构建的 GlassMonitor 和 SensorHost。基础版仍可单独分发，默认不启动或轮询 SensorHost。开发版可分别显式启动 SensorHost.exe --cpu 和 GlassMonitor.exe --enhanced。仅在新进程生效。通过命令行显式启用后再设置登录启动会保留该参数。详见 [SensorHost、来源对照与验证](docs/SensorHost.md)。

界面项目使用 partial class Glass 划分窗口职责，保留原有绘制方式和菜单 XAML。

| 文件 | 负责内容 |
| --- | --- |
| App.cs / AssemblyInfo.cs | 单实例、启动与版本 |
| WidgetWindow.cs | 窗口生命周期、悬停、采样节拍 |
| WidgetRenderer.cs | 图表、文字、缺数据时的布局 |
| WidgetMenu.cs | 菜单、开关和显卡选择 |
| Display.cs / Backdrop.cs | 工作区、DPI、避让和系统玻璃 |
| CpuTopology.cs / CoreBars.cs | 逻辑核心、分组、柱状图和提示 |
| CpuMonitor.cs / GpuMonitor.cs / GpuSelection.cs / Adapters.cs | Windows 计数器与显卡识别 |
| Shared/Readings.cs / Nvml.cs | 统一读数和采集接口、NVIDIA 只读查询及节电保护 |
| Settings.cs | 配置、便携模式和当前用户登录启动 |

## 自检

在普通权限 PowerShell 里执行。脚本用 tests\bin 下的独立便携配置打开新版卡片约 7 秒，检查实时采样、菜单开关和锁定配置，不更改真实登录启动项。GPU 不可用时输出提示。测试目录不属于发行物。

    .\build.cmd basic
    .\tests\Smoke.ps1

在支持上述 NVML 读数的台式机上，可运行 .\tests\Smoke.ps1 -RequireNvml 强制检查频率、温度与功耗。有可用 GPU 性能计数器且预计仅能被动采集时，使用 -ExpectPassive 检查回退。默认测试也会验证电源策略、停转、缺失和过期状态。

双卡机器可用 tests\Smoke.ps1 -CycleGpu 在独立便携测试目录中循环切换每张显卡，再返回自动模式。该选项会延长测试时间，每次切换后等待 4 秒。

正式发行前还需在从未安装任何传感器组件的干净 Windows 电脑上运行一次，确认无 UAC、无新增后台任务、数据随负载变化、退出无残留。0.3.2 为未签名的私有发行版。
