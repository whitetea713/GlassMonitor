# 构建、配置与采集策略

[返回首页](../README.md)

## 发行包

运行 packaging\Build.ps1 生成独立安装程序、便携 ZIP 和 SHA-256 校验清单。打包时同时验证官方 PawnIO 2.2.0 安装器签名和 SHA-256，原样嵌入 EnhancedSetup，并随包提供当前源码。打包脚本从 NuGet 下载固定版本的 Inno Setup 工具并验证 SHA-256。安装版与便携版使用同一客户端源码，分别嵌入对应引导工具的哈希。开发构建不携带发行包哈希，不能自动调用安装工具。详见[部署说明](Deployment.md)。

## 构建

在 Windows 11 x64 上运行 build.cmd basic 可离线构建基础版。完整 build.cmd 还构建可选的 SensorHost，首次从 NuGet 下载[已锁定的依赖](../THIRD-PARTY-NOTICES.md)并校验 SHA-256。使用 Visual Studio 前先运行 src\SensorHost\Restore.ps1。脚本调用系统的 64 位 .NET Framework MSBuild。也可以在具备 .NET Framework 4.8 桌面开发工具的 Visual Studio 中打开 GlassMonitor.sln，选择 Release / x64。项目使用 Windows 自带的 WinMetadata 编译玻璃背景。

    .\build.cmd basic
    .\src\GlassMonitor\bin\Release\GlassMonitor.exe

Release 目录只需要 GlassMonitor.exe。软件使用 asInvoker 和 Per-Monitor DPI Awareness V2。右键卡片可锁定位置、设置本版本的登录启动、切换显卡或退出。左键点击开关时菜单保持展开。退出后再次打开 EXE 即可。

## 配置

- 普通模式使用 %LocalAppData%\GlassMonitor\Glass.ini、Glass.ini.gpu、Glass.ini.mode 和 Glass.ini.language，分别保存位置与锁定状态、显卡选择、采集模式和语言选择。
- 便携模式在 EXE 同目录放一个空文件 portable.flag。配置写入 EXE 所在目录，该目录需要可写。两种模式共享基础版单实例限制，切换模式前请先退出。
- 如需手动导入旧设置，请先退出基础版，将自己备份中的上述配置文件复制到目标配置目录。程序不会搜索其他安装目录，也不会自动启用开机启动。
- 登录启动由用户显式切换，使用当前用户 Run 下独立的 GlassMonitor.Basic 值。移动或移除 EXE 前先关闭本版本的登录启动。便携模式开启登录启动时也会写入此项。
- 配置可能包含显示器名称和显卡实例标识，请勿随源码或故障截图公开。

## 数据范围

CPU 总占用与 RAM 由系统 API 读取。按逻辑处理器读取 Windows 性能计数器获取负载和频率。按 Windows 拓扑排列核心。同组同核且可靠配对的两个逻辑处理器共用一格，先对当轮负载取高低值，再分别跟随曲线时钟做显示插值。悬停始终按逻辑处理器编号显示真实采样值。数据缺失时不补零，拓扑冲突时分开显示。GPU 使用 DXCore 和 Windows GPU 计数器获取忙碌引擎负载及专用或共享显存。不同驱动提供的数据可能不同，休眠或不支持计数器的设备可能没有读数。

### 多 GPU 和节电策略

- 自动模式优先 Windows 报告为 D0 的设备。同为 D0 时比较最忙引擎负载，空闲时倾向核显，电池供电或开启节电时进一步提高核显优先级。普通模式连续 4 次、低功耗模式连续 2 次领先才切换。当前卡休眠或掉线时可立即回退。
- 右键展开 GPU 子菜单选择设备，手动指定休眠卡时保留休眠状态。已选设备断开时临时自动选择，重新识别后恢复。PCI 身份不唯一时按 LUID 区分，同名卡附加序号，这种临时选择不跨进程保存。
- 电池供电、交流状态未知或系统节电时 GPU 查询约每 2 秒一次，常规设备重扫约每 120 秒一次。其他情况下分别约为 1 秒、30 秒。显示器、设备树变化或系统恢复时可提前重扫。CPU、界面和历史记录节拍不变，低频 GPU 读数在两次更新间复用。
- 笔记本独显的显示状态单独防抖。连续两个有效工作样本才显示运行，反复变动时显示待机，连续约 4 秒低功耗显示休眠。真实电源状态、采集权限和历史记录不延迟。手动选择不能放宽 NVML 条件。全部 GPU 休眠时关闭 GPU 性能计数器。硬件状态来自 Windows，报告可能滞后，未保证所有驱动或固件绝不会唤醒显卡。

### 可选的 NVIDIA 普通权限读数

台式机沿用 v0.5.0 的条件。只在当前选择的 NVIDIA 独显连续两次处于 D0、适配器身份可确认、只有一张 NVIDIA 显卡、Windows 报告台式平台且接通交流电、无电池、节电关闭时，才尝试使用系统目录中的 nvml.dll。通过 PCI 地址绑定显卡。接入 UPS 的台式机也可能跳过 NVML。

v0.5.1 对 Windows 报告为移动平台的笔记本单独判断。接通交流电、存在可识别的电池、未启用节电、唯一 NVIDIA 独显处于 D0，且同一设备连续两次被动采样都有小组件以外进程的引擎负载达到 2%，才允许尝试 NVML。采样间隔限 0.5–1.75 秒，最新样本超过 750 毫秒即停止访问。设备变化、供电不明或失去负载即回退，逐批释放驱动句柄。只复用常规计数器，不记录进程标识。增强采集器同步到 0.5.1，笔记本不直接访问主板芯片或调用独显电压接口。仅将明确的核心电压、风扇通道及其有效读数发布到共享内存。系统状态可能滞后，仍须在具体硬件上对比退出游戏后的休眠时间。

支持时读取 GPU 核心频率、温度、功耗和驱动报告的风扇 RPM。多风扇转速取平均，0 表示停转，不把风扇百分比转换成 RPM。驱动缺失或调用失败时保留 Windows 的负载、显存与适配器选择。无可靠数据的电压和 CPU 高级参数仍显示横线。基础版不访问其他版本的共享内存或计划任务。

### 可选的电压与风扇

开启增强采集可读取可确认来源的 CPU Vcore、GPU 核心电压和具名风扇、水泵。本次运行中从未报告正转速的水泵接口默认隐藏，识别后停转仍显示 0 RPM。详见[来源优先级及探测方法](SensorHost.md)。从 2F 升级时需要同时更新用户端和受保护的 SensorHost，旧版任务和文件不会自动被替换。

### 数据模型

Readings.cs 中的 Reading 保存数值、单位、来源、有效状态及 UTC 时间戳。ICollector<T> 供系统和显卡批量采样共用。异步 GPU 读数超过 5 秒后按过期处理。UI 的数字格式、历史图和缺数据布局保持独立。

## 工程结构

解决方案包含独立构建的 GlassMonitor 和 SensorHost。基础版仍可单独分发，默认不启动或轮询 SensorHost。开发版可分别显式启动 SensorHost.exe --cpu 和 GlassMonitor.exe --enhanced。仅在新进程生效。通过命令行显式启用后再设置登录启动会保留该参数。详见 [SensorHost、来源对照与验证](SensorHost.md)。

界面项目使用 partial class Glass 划分窗口职责，保留原有绘制方式和菜单 XAML。

| 文件 | 负责内容 |
| --- | --- |
| App.cs / AssemblyInfo.cs | 单实例、启动与版本 |
| WidgetWindow.cs | 窗口生命周期、悬停、采样节拍 |
| WidgetRenderer.cs | 图表、文字、缺数据时的布局 |
| MonitorSnapshot.cs / WidgetState.cs | 采集快照、显示状态和最近 60 个样本的历史 |
| WidgetMotion.cs / HistoryTrace.cs | 曲线滚动、核心柱与圆环动画。动画插值不会写回采样历史 |
| WidgetMenu.cs / MenuPages.cs / MenuMotion.cs | 菜单命令、GPU 和语言切页、开合与开关动画 |
| Display.cs / Backdrop.cs | 工作区、DPI、避让和系统玻璃 |
| CpuTopology.cs / CoreBars.cs | 逻辑核心、分组、柱状图和提示 |
| CpuMonitor.cs / GpuMonitor.cs / GpuSelection.cs / Adapters.cs | Windows 计数器与显卡识别 |
| Shared/Readings.cs / Nvml.cs | 统一读数和采集接口、NVIDIA 只读查询及节电保护 |
| Settings.cs | 配置、便携模式和当前用户登录启动 |

## 自检

在普通权限 PowerShell 里执行。脚本用 tests\bin 下的独立便携配置打开新版卡片约 7 秒，检查实时采样、菜单开关和锁定配置，不更改真实登录启动项。GPU 不可用时输出提示。测试目录不属于发行物。

    .\build.cmd basic
    .\tests\Smoke.ps1
    .\tests\WidgetReplay.ps1

WidgetReplay 先在无窗口环境下回放模拟采集快照，再验证 WPF 绘制、45 点可见窗口、核心柱与 CPU 曲线同步、菜单反向动画以及静止停帧。

在支持上述 NVML 读数的台式机上，可运行 .\tests\Smoke.ps1 -RequireNvml 强制检查频率、温度与功耗。有可用 GPU 性能计数器且预计仅能被动采集时，使用 -ExpectPassive 检查回退。默认测试也会验证电源策略、停转、缺失和过期状态。

双卡机器可用 tests\Smoke.ps1 -CycleGpu 在独立便携测试目录中循环切换每张显卡，再返回自动模式。该选项会延长测试时间，每次切换后等待 4 秒。
