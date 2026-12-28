# Glass Monitor

**简体中文** · [English](README.en.md)　|　Windows x64 · .NET Framework 4.8 · [MPL-2.0](LICENSE)

一张常驻 Windows 桌面的硬件监控卡片。平时以低对比度单色显示，鼠标移入时恢复彩色。看一眼曲线和核心负载，就能分清整机繁忙还是少数核心在工作。

[下载 v0.3.4](https://github.com/whitetea713/GlassMonitor/releases/tag/v0.3.4) · [首次使用](docs/Getting-started.md) · [更新日志](CHANGELOG.md) · [已知限制](docs/Limitations.md)

| 常驻桌面 | 鼠标悬停 |
| :---: | :---: |
| ![单色卡片显示 CPU 和 GPU 曲线、逻辑处理器负载与内存圆环](docs/images/idle.png) | ![悬停后的彩色卡片，包含温度、功耗、电压与风扇读数](docs/images/hover.png) |

*截图来自 Windows 11 的增强模式。图中为早期版本，v0.3.4 已将内存和显存单位从 GB 更正为 GiB。可用读数取决于硬件。*

## 第一次使用

建议先下载 [Basic.zip](https://github.com/whitetea713/GlassMonitor/releases/download/v0.3.4/GlassMonitor-0.3.4-win-x64-Basic.zip)。[核对 SHA-256](docs/Getting-started.md)，将整个 ZIP 解压到固定、可写的个人目录，双击 **GlassMonitor.exe**。卡片默认出现在主屏右上角，无需安装或管理员权限。

| 你想看到什么 | 选择哪个包 |
| --- | --- |
| CPU 与 GPU 负载、历史曲线、核心分布、RAM 和显存。部分 NVIDIA 台式机还能直接显示温度、功耗与转速 | **Basic**，直接运行 |
| 还想读取 CPU 温度、功耗、核心电压、主板风扇等硬件传感器 | [Enhanced.zip](https://github.com/whitetea713/GlassMonitor/releases/download/v0.3.4/GlassMonitor-0.3.4-win-x64-Enhanced.zip)，内含相同卡片及可选安装工具 |

**两个包只选一个。** 增强组件需同一账户确认 UAC，创建按需任务。不会安装驱动。缺少传感器、权限或兼容驱动时，部分读数会留空。当前版本未签名，请从本仓库下载。

**验证范围**　v0.3.4 已在 Windows 11 x64 的 Intel 混合架构、Intel 核显与 NVIDIA 独显组合上测试。AMD、笔记本续航、多独显、真实多处理器组和混合缩放跨屏仍需更多实测。[查看限制和未验证场景](docs/Limitations.md)

## 桌面操作

![右键菜单及 GPU 子菜单，可选择自动模式、独显或核显](docs/images/menu.png)

- **左键拖动**调整位置。右键卡片打开菜单，左键选择菜单项。可锁定位置、移回右上角或开启登录启动。
- **悬停核心柱**查看逻辑处理器、物理核心与负载。Windows 能可靠区分核心类型时才显示分组。
- **GPU → 自动选择**会考虑设备状态与负载。也可手动选卡。笔记本采用保守的被动采集策略，休眠显卡可能没有实时数据。
- **语言**可选跟随系统、简体中文和 English，切换后立即生效。默认跟随 Windows 显示语言，未支持的语言回退英文。
- **退出小组件**后再次双击 GlassMonitor.exe 即可恢复。移动目录前请先关闭登录启动。

## 进一步了解

[安装、升级与移除](docs/Getting-started.md) · [部署细节](docs/Deployment.md) · [构建与采集策略](docs/Development.md) · [SensorHost 协议](docs/SensorHost.md)

在 Windows 11 x64 仓库根目录运行 `build.cmd basic` 可离线构建基础客户端。完整构建使用 `build.cmd`，首次运行会下载并校验锁定依赖。

## 隐私与许可

项目自有运行代码不上传监控数据。便携配置可能包含显示设备和显卡标识，请勿上传整个运行目录。参阅[隐私说明](PRIVACY.md)和[安全边界与问题反馈](SECURITY.md)。

项目自有源码采用 [MPL-2.0](LICENSE)。第三方材料保留[各自许可和署名](THIRD-PARTY-NOTICES.md)。

This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.
