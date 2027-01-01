# Glass Monitor · SensorHost 第三方组件

仅增强采集进程依赖下表组件。便携主程序 GlassMonitor.exe 可独立运行，无需这些包。源代码仓库不包含第三方二进制文件。发行包中的 EnhancedSetup 另含可选的官方安装器。

## PawnIO 2.2.0

[PawnIO 官方安装器](https://github.com/namazso/PawnIO.Setup/releases/tag/2.2.0) © 2026 namazso，保留所有权利。按[官方分发条款](https://github.com/namazso/PawnIO.Modules/wiki/Using-PawnIO-Modules#licensing-considerations)原样随包提供。签名驱动使用专有许可，未经修改的完整安装器可再分发。用户明确选择时才安装。卸载 Glass Monitor 不移除共享驱动。

The complete official installer is redistributed unmodified. Copyright © 2026 namazso. All rights reserved. The signed driver is proprietary and separate from the modules and Glass Monitor's MPL-2.0 source. Installation is optional.

SHA-256 `1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032`

## 增强组件依赖

[依赖锁定清单](src/SensorHost/dependencies.json) 列出了直接和传递依赖、下载包 SHA-256、所选运行时文件与源码地址。各组件均使用未经修改的上游版本。点击包名可下载对应版本，源码列指向包元数据记录的提交或项目主页。System.Management 在 .NET Framework 下使用系统程序集。

| 包 | 版本 | 许可 | 源码 |
| --- | --- | --- | --- |
| [BlackSharp.Core](https://www.nuget.org/packages/BlackSharp.Core/1.0.7) | 1.0.7 | MPL-2.0 | [上游](https://github.com/Blacktempel/BlackSharp/tree/c70b735c6cec123ee8a046ac4a0bc6c606f52cf0) |
| [DiskInfoToolkit](https://www.nuget.org/packages/DiskInfoToolkit/1.1.2) | 1.1.2 | MPL-2.0 | [上游](https://github.com/Blacktempel/DiskInfoToolkit/tree/25319eae5781e75bcf141e844ceab2afe94d40ea) |
| [HidSharp](https://www.nuget.org/packages/HidSharp/2.6.4) | 2.6.4 | Apache-2.0 | [上游](https://software.seekye.com/hidsharp) |
| [LibreHardwareMonitorLib](https://www.nuget.org/packages/LibreHardwareMonitorLib/0.9.6) | 0.9.6 | MPL-2.0 | [上游](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/3d331e3370efb858411f19511373eff65a218701) |
| [RAMSPDToolkit-NDD](https://www.nuget.org/packages/RAMSPDToolkit-NDD/1.4.2) | 1.4.2 | MPL-2.0 | [上游](https://github.com/Blacktempel/RAMSPDToolkit/tree/3b47b960e0830fef344624ad5e389675d5f0a1ce) |
| [System.Buffers](https://www.nuget.org/packages/System.Buffers/4.6.1) | 4.6.1 | MIT | [上游](https://github.com/dotnet/maintenance-packages/tree/6b84308c9ad012f53240d72c1d716d7e42546483) |
| [System.CodeDom](https://www.nuget.org/packages/System.CodeDom/10.0.2) | 10.0.2 | MIT | [上游](https://github.com/dotnet/dotnet/tree/44525024595742ebe09023abe709df51de65009b) |
| [System.Management](https://www.nuget.org/packages/System.Management/10.0.2) | 10.0.2 | MIT | [上游](https://github.com/dotnet/dotnet/tree/44525024595742ebe09023abe709df51de65009b) |
| [System.Memory](https://www.nuget.org/packages/System.Memory/4.6.3) | 4.6.3 | MIT | [上游](https://github.com/dotnet/maintenance-packages/tree/f62ca0009b038cab4725a720f386623a969d73ad) |
| [System.Numerics.Vectors](https://www.nuget.org/packages/System.Numerics.Vectors/4.6.1) | 4.6.1 | MIT | [上游](https://github.com/dotnet/maintenance-packages/tree/6b84308c9ad012f53240d72c1d716d7e42546483) |
| [System.Runtime.CompilerServices.Unsafe](https://www.nuget.org/packages/System.Runtime.CompilerServices.Unsafe/6.1.2) | 6.1.2 | MIT | [上游](https://github.com/dotnet/maintenance-packages/tree/f62ca0009b038cab4725a720f386623a969d73ad) |
| [System.Security.AccessControl](https://www.nuget.org/packages/System.Security.AccessControl/6.0.0) | 6.0.0 | MIT | [上游](https://github.com/dotnet/runtime/tree/4822e3c3aa77eb82b2fb33c9321f923cf11ddde6) |
| [System.Security.Principal.Windows](https://www.nuget.org/packages/System.Security.Principal.Windows/5.0.0) | 5.0.0 | MIT | [上游](https://github.com/dotnet/runtime/tree/cf258a14b70ad9069470a108f13765e0e5988f51) |
| [System.Threading.AccessControl](https://www.nuget.org/packages/System.Threading.AccessControl/10.0.3) | 10.0.3 | MIT | [上游](https://github.com/dotnet/dotnet/tree/c2435c3e0f46de784341ac3ed62863ce77e117b4) |

## 许可与获取方式

- [MPL-2.0](https://www.mozilla.org/MPL/2.0/) 涵盖 LibreHardwareMonitorLib、BlackSharp.Core、DiskInfoToolkit 和 RAMSPDToolkit-NDD。可在对应提交页面选择 Code → Download ZIP 获取完整源码，也可克隆仓库并检出锁定清单中的提交。上述组件源码按 MPL-2.0 提供。
- HidSharp © 2010–2025 James F. Bellinger，采用 [Apache-2.0](https://www.apache.org/licenses/LICENSE-2.0)。包内 LICENSE.txt 包含版权声明与许可全文。
- System.* 包采用 [MIT](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT)，版权归 .NET Foundation 和相应贡献者所有。各包的许可证、版权与第三方声明以对应版本源码和包内文件为准。

发布增强版二进制时一并提供本说明、各组件适用的许可全文、版权及第三方声明。统一 ZIP 根目录的 LICENSE 提供 MPL-2.0，licenses 目录随附HidSharp 的 Apache-2.0 全文、.NET MIT 许可及包内第三方声明。BlackSharp.Core、DiskInfoToolkit、RAMSPDToolkit-NDD 的包署名为 Florian K.，LibreHardwareMonitorLib 署名为 LibreHardwareMonitor，System.* 包署名为 © Microsoft Corporation. All rights reserved. 本版本使用系统或显卡驱动提供的 NVML 和可选华硕服务，未再分发这些组件。

## 安装工具

Install.exe 使用 [Inno Setup](https://www.innosetup.com/) 构建。固定使用 [Tools.InnoSetup 7.1.1](https://www.nuget.org/packages/Tools.InnoSetup/7.1.1) 的编译器及中英文翻译。编译器包哈希见 packaging/Build.ps1，安装工具许可见发行包 licenses/InnoSetup-LICENSE.txt。Copyright © 1997–2026 Jordan Russell. Portions copyright © 2000–2026 Martijn Laan.

## 嵌入模块

LibreHardwareMonitorLib 0.9.6 内嵌 12 个 [PawnIO.Modules 0.2.2](https://github.com/namazso/PawnIO.Modules/tree/e12a858d952461ee2e919897cacbff7f905fe370) 模块，二进制与该版本上游发行附件逐一核对。它们与另行安装的驱动不同。模块按 LGPL-2.1-or-later 分发，头文件按各自声明（包括 0BSD）使用。保留各文件署名。Glass Monitor 自有代码的 MPL-2.0 不覆盖这些第三方材料。

统一包 licenses/PawnIO.Modules（仓库 packaging/third-party/PawnIO.Modules）随附对应的未修改模块源码、include、COPYING、上游说明及构建工作流文本 ci.yml.txt。编译器见上游同一提交的 _pawn 目录。要替换模块，可在锁定版本 LibreHardwareMonitor 的 LibreHardwareMonitorLib/Resources/PawnIo 中替换对应资源并重新构建该库，再用自建库重新构建和打包项目。官方构建会校验上游包，定制构建需更新自己的依赖清单。驱动对模块签名的要求独立于源码许可。

LHM-NOTICES.txt 保留硬件库上游完整第三方声明。附带上游声明不表示分发了上游图形界面或所有组件。
