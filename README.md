# Glass Monitor

[English](README.en.md) · [使用说明](docs/Getting-started.md) · [更新日志](CHANGELOG.md)

我挺喜欢 macOS 的桌面小组件，就给自己的 Windows 桌面也做了一张监控卡片。风扇突然响起来的时候，瞄一眼右上角的两条曲线，就知道刚才是 CPU 忙，还是显卡忙。

**[下载正式版 v0.5.4 · Windows x64](https://github.com/whitetea713/GlassMonitor/releases/latest/download/GlassMonitor-Setup.exe)**　约 7.1 MB · 需要 .NET Framework 4.8

安装和更新都用 `GlassMonitor-Setup.exe`。从旧版升级时，按提示允许安装程序关闭并重新打开卡片，原来的设置会保留。安装包尚未签名，Windows 可能提示发布者未知。[如何校验文件](docs/Getting-started.md#verify)

![左边是常驻桌面的单色卡片，右边是鼠标悬停后的彩色卡片。两边显示相同的 CPU、GPU、内存和风扇示例数据。](docs/images/desktop.png)

*平时是左边的样子，鼠标移上去就有了颜色。两边用的是同一组增强采集示例数据。*

我最喜欢的是 CPU 下面那排小柱子。看上图，CPU 总占用只有 **28%**，P 组第三根却快到顶了。图中是 v0.5.0 的显示方式，鼠标停上去就能看每个逻辑处理器的占用率和所属的物理核心。

**[v0.5.4 更新了什么？](CHANGELOG.md)** 现在，同一颗物理核心的两个线程共用一格。比如两路负载分别是 95% 和 44%，亮色会填到 44%，再用浅色延伸到 95%。鼠标停上去就能分开看读数。这一版还改进了笔记本独显、风扇和电压读取，诊断报告能回看最近 60 秒的采样。

## 第一次用

装好后，从开始菜单打开 **Glass Monitor**。按住左键把卡片拖到顺眼的位置，右键就能锁定位置、切换显卡，或打开「登录后自动启动」。想让卡片浮在其他窗口上面，可以打开「始终置顶」。

默认就能看 CPU、GPU 负载和内存占用，无需管理员权限或额外驱动。

想看温度、功耗、电压或风扇转速，再右键打开[「增强采集」](docs/Getting-started.md#sensors)。首次安装增强组件需要用当前账户确认管理员授权。部分读数依赖 [PawnIO](https://pawnio.eu/)。缺少驱动时，可以选择一并安装随包提供的官方驱动，也可以只安装采集器。

[更新与卸载](docs/Getting-started.md#update) · [便携版](docs/Getting-started.md#portable) · [已知限制](docs/Limitations.md)

## 在你的电脑上用着怎么样？

我主要在自己的台式机上测试。换到笔记本或小主机，有些风扇由整机控制，显卡未必能读到转速。转速没显示时，先别急着判断风扇停了。

少了哪项读数，或者数值看着不对，欢迎[开个 Issue](https://github.com/whitetea713/GlassMonitor/issues/new)，告诉我电脑型号、Windows 和 Glass Monitor 版本，以及你原本想看到什么、实际看到了什么。如果厂商软件里能看到那把风扇，顺手告诉我它叫什么，会很有帮助。

按住 **Shift** 右键点击卡片，再选「导出诊断报告…」，就能保存一份本地报告。程序不会上传监控数据，也不会在后台检查更新。公开反馈时请只摘录必要的信息，别贴整份报告、配置文件或完整桌面截图。

[隐私说明](PRIVACY.md) · [私下报告安全问题](SECURITY.md)

<details>
<summary>从源码构建</summary>

在 Windows 11 x64 上，从仓库根目录运行 `build.cmd basic` 可离线构建基础客户端。完整构建使用 `build.cmd`，首次运行会下载并校验固定版本的依赖。

[开发说明](docs/Development.md) · [部署](docs/Deployment.md) · [SensorHost 协议](docs/SensorHost.md)

</details>

项目源码采用 [MPL-2.0](LICENSE)。第三方组件保留[各自的许可和署名](THIRD-PARTY-NOTICES.md)。

<!--
This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.
-->
