# Glass Monitor

**简体中文** · [English](README.en.md)　|　Windows x64 · .NET Framework 4.8 · [MPL-2.0](LICENSE)

一张常驻 Windows 桌面的硬件监控卡片。平时以低对比度单色显示，鼠标移入时恢复彩色。看一眼曲线和核心负载，就能分清整机繁忙还是少数核心在工作。

[**安装或更新 · v0.4.6-preview.1**](https://github.com/whitetea713/GlassMonitor/releases/download/v0.4.6-preview.1/GlassMonitor-Setup.exe) · [ZIP](https://github.com/whitetea713/GlassMonitor/releases/download/v0.4.6-preview.1/GlassMonitor-0.4.6-preview.1-win-x64.zip) · [校验文件](https://github.com/whitetea713/GlassMonitor/releases/download/v0.4.6-preview.1/SHA256SUMS.txt) · [首次使用](docs/Getting-started.md) · [更新日志](CHANGELOG.md) · [已知限制](docs/Limitations.md)

| 常驻桌面 | 鼠标悬停 |
| :---: | :---: |
| ![单色卡片显示 CPU 和 GPU 曲线、逻辑处理器负载与内存圆环](docs/images/idle.png) | ![悬停后的彩色卡片，包含温度、功耗、电压与风扇读数](docs/images/hover.png) |

*早期 Windows 11 增强模式截图。当前版本内存单位为 GiB。读数取决于硬件。*

[**Preview 测试说明**](docs/Preview.md) · 本版会覆盖已安装的正式版并保留设置。只想日常使用请下载[正式版](https://github.com/whitetea713/GlassMonitor/releases/latest)。增强采集异常时按住 Shift 右键点击卡片，选择「导出诊断报告…」。分享前请检查内容。

## 第一次使用

推荐直接运行独立安装程序。便携用户请完整解压 ZIP 到仅自己可写的目录。文件未签名，请[核对 SHA-256](docs/Getting-started.md)。

| 使用方式 | 运行文件 | 如何移除 |
| --- | --- | --- |
| 推荐日常使用 | **GlassMonitor-Setup.exe**（与 ZIP 中的 Install.exe 相同）为当前用户安装，添加开始菜单入口 | 退出卡片，在 Windows 设置 → 应用 → 已安装的应用中卸载 Glass Monitor |
| 想先试试或随身携带 | **GlassMonitor.exe** 直接运行。保留 portable.flag | 关闭登录启动，退出卡片，删除便携目录 |

首次默认显示基础读数，包括 CPU、GPU、内存、历史曲线及核心负载。右键打开 **增强采集**，按提示启用可选的温度、功耗、电压和风扇读数。没有可用采集器时，便携版会先询问是否切换到安装版。保留纯便携模式可选择「否」。

安装主程序无需管理员权限。增强组件需要同一账户确认 UAC。部分读数依赖 [PawnIO](https://pawnio.eu/)，程序不会安装或启动驱动。缺失时可跳过，继续使用现有读数。

## 桌面操作

![右键菜单及 GPU 子菜单，可选择自动模式、独显或核显](docs/images/menu.png)

- **左键拖动**调整位置。右键卡片打开菜单，左键选择菜单项。可锁定位置或开启登录启动。
- **悬停核心柱**查看逻辑处理器、物理核心与负载。Windows 能可靠区分核心类型时才显示分组。
- **GPU → 自动选择**会考虑设备状态与负载。也可手动选卡。笔记本采用保守的被动采集策略，休眠显卡可能没有实时数据。
- **语言**可选跟随系统、简体中文和 English，切换后立即生效。默认跟随 Windows 显示语言，未支持的语言回退英文。
- 从 [Preview 下载页](https://github.com/whitetea713/GlassMonitor/blob/preview/docs/Preview.md) 下载新版独立安装程序，按提示关闭卡片并更新。没有自动下载或后台更新服务。
- **退出小组件**后，从开始菜单或原便携目录重新打开。移动便携目录前先关闭登录启动。

## 进一步了解

[安装、升级与移除](docs/Getting-started.md) · [部署细节](docs/Deployment.md) · [构建与采集策略](docs/Development.md) · [SensorHost 协议](docs/SensorHost.md)

在 Windows 11 x64 仓库根目录运行 `build.cmd basic` 可离线构建基础客户端。完整构建使用 `build.cmd`，首次运行会下载并校验锁定依赖。

## 隐私与许可

项目自有运行代码不上传监控数据。便携配置可能包含显示设备和显卡标识，请勿上传整个运行目录。参阅[隐私说明](PRIVACY.md)和[安全边界与问题反馈](SECURITY.md)。

项目自有源码采用 [MPL-2.0](LICENSE)。第三方材料保留[各自许可和署名](THIRD-PARTY-NOTICES.md)。

This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.
