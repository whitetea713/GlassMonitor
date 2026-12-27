# Glass Monitor · Basic 0.1.0

Windows x64 常驻桌面监控卡片，WPF，.NET Framework 4.8。基础版仅使用 Windows 系统接口。NuGet 依赖为 0，构建和运行无需联网、管理员权限、第三方驱动或计划任务。

## 构建

在 Windows 11 x64 上运行仓库根目录的 build.cmd。脚本调用系统的 64 位 .NET Framework MSBuild。也可以在具备 .NET Framework 4.8 桌面开发工具的 Visual Studio 中打开 GlassMonitor.sln，选择 Release / x64。项目使用 Windows 自带的 WinMetadata 编译玻璃背景。

    .\build.cmd
    .\src\GlassMonitor\bin\Release\GlassMonitor.exe

Release 目录只需要 GlassMonitor.exe。软件使用 asInvoker 和 Per-Monitor DPI Awareness V2。右键卡片可锁定、移回主屏、设置本版本的登录启动、切换显卡或退出。右键开关保持菜单展开。退出后再次打开 EXE 即可。

## 配置

- 普通模式使用 %LocalAppData%\GlassMonitor\Glass.ini 和 Glass.ini.gpu。前者保存位置和锁定状态，后者仅在选择 GPU 后写入。
- 便携模式在 EXE 同目录放一个空文件 portable.flag。配置写入 EXE 所在目录，该目录需要可写。两种模式共享基础版单实例限制，切换模式前请先退出。
- 如需手动导入旧设置，请先退出基础版，将自己备份中的两个配置文件复制到目标配置目录。程序不会搜索其他安装目录，也不会自动启用开机启动。
- 登录启动由用户显式切换，使用当前用户 Run 下独立的 GlassMonitor.Basic 值。移动或移除 EXE 前先关闭本版本的登录启动。便携模式开启登录启动时也会写入此项。
- 配置可能包含显示器名称和显卡实例标识，请勿随源码或故障截图公开。

## 数据范围

CPU 总占用与 RAM 由系统 API 读取。按逻辑处理器读取 Windows 性能计数器获取负载和频率。按 Windows 拓扑排列核心。GPU 使用 DXCore 和 Windows GPU 计数器获取忙碌引擎负载及专用或共享显存。不同驱动提供的数据可能不同，休眠或不支持计数器的设备可能没有读数。

保留原来的缺数据布局。没有高级采集器时，CPU 电压、温度和功耗显示横线，GPU 参数行显示设备名称，空风扇行收起。基础版不会读取其他版本的共享内存或尝试启动采集器。

## 工程结构

单个项目使用 partial class Glass 划分窗口职责，保留原有绘制方式和菜单 XAML。

| 文件 | 负责内容 |
| --- | --- |
| App.cs / AssemblyInfo.cs | 单实例、启动与版本 |
| WidgetWindow.cs | 窗口生命周期、悬停、采样节拍 |
| WidgetRenderer.cs | 图表、文字、缺数据时的布局 |
| WidgetMenu.cs | 菜单、开关和显卡选择 |
| Display.cs / Backdrop.cs | 工作区、DPI、避让和系统玻璃 |
| CpuTopology.cs / CoreBars.cs | 逻辑核心、分组、柱状图和提示 |
| CpuMonitor.cs / GpuMonitor.cs / Adapters.cs | Windows 计数器与显卡识别 |
| Settings.cs | 配置、便携模式和当前用户登录启动 |

## 自检

关闭测试中的基础版，在普通权限 PowerShell 里执行。脚本用 tests\bin 下的独立便携配置打开新版卡片约 7 秒，检查实时采样、菜单开关和锁定配置，不更改真实登录启动项。GPU 不可用时输出提示。测试目录不属于发行物。

    .\build.cmd
    .\tests\Smoke.ps1

正式发行前还需在从未安装任何传感器组件的干净 Windows 电脑上运行一次，确认无 UAC、无新增后台任务、数据随负载变化、退出无残留。当前工程用于基础版验证，未签名。
