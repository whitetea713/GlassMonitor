# Glass Monitor

**简体中文** · [English](README.en.md)

一张常驻 Windows 桌面的硬件监控卡片。平时以低对比度单色显示，鼠标移入时恢复彩色。看一眼曲线和核心负载，就能分清整机繁忙还是少数核心在工作。

### [下载 Glass Monitor](https://github.com/whitetea713/GlassMonitor/releases/latest/download/GlassMonitor-Setup.exe)

Windows x64 · .NET Framework 4.8 · 约 3.3 MB

首次安装和更新都用 **GlassMonitor-Setup.exe**，无需解压。更新前请从卡片右键菜单选择「退出小组件」，再运行安装程序。原有设置会保留。

文件尚未签名，Windows 可能提示无法识别发布者。[校验下载文件](docs/Getting-started.md#verify) · [使用说明](docs/Getting-started.md) · [更新日志](CHANGELOG.md) · [已知限制](docs/Limitations.md)

| 常驻桌面 | 鼠标悬停 |
| :---: | :---: |
| ![单色卡片显示 CPU 和 GPU 曲线、逻辑处理器负载与内存圆环](docs/images/idle.png) | ![悬停后的彩色卡片，包含温度、功耗、电压与风扇读数](docs/images/hover.png) |

*早期 Windows 11 增强模式截图。当前版本内存单位为 GiB。可用读数取决于硬件。*

## 开始使用

1. 双击安装程序，为当前用户安装。完成后可从开始菜单搜索 **Glass Monitor** 打开。
2. 基础监控无需管理员权限或额外驱动。左键拖动卡片，右键打开菜单。需要开机显示时，打开「登录后自动启动」。
3. 想看更多温度、功耗、电压和风扇转速时，右键开启「增强采集」。首次安装增强组件需要当前账户确认管理员授权。部分读数依赖 [PawnIO](https://pawnio.eu/)，程序不会自动安装驱动。

## 桌面操作

![右键菜单及 GPU 子菜单，可选择自动模式、独显或核显](docs/images/menu.png)

- **悬停核心柱**查看物理核心、逻辑处理器和占用率。Windows 能可靠区分核心类型时才显示分组。
- **锁定位置**可防止误拖动。**始终置顶**可让卡片显示在普通应用窗口上方。
- **GPU → 自动选择**会考虑设备状态和负载，也可手选。笔记本和休眠显卡可能缺少部分读数。
- **语言**支持跟随系统、简体中文和 English，未支持的语言回退英文。
- **Shift + 右键**可导出本地诊断报告。文件不会自动上传，分享前请检查内容。

[更新与卸载](docs/Getting-started.md#update) · [其他下载方式](docs/Getting-started.md#portable)

## 开发与隐私

在 Windows 11 x64 仓库根目录运行 `build.cmd basic` 可离线构建基础客户端。完整构建使用 `build.cmd`，首次运行会下载并校验锁定依赖。[构建与采集策略](docs/Development.md) · [部署细节](docs/Deployment.md) · [SensorHost 协议](docs/SensorHost.md)

项目自有运行代码不上传监控数据，也不在后台检查更新。设置文件可能包含显示设备和显卡标识，请勿上传整个运行目录。[隐私说明](PRIVACY.md) · [安全边界与问题反馈](SECURITY.md)

项目自有源码采用 [MPL-2.0](LICENSE)。第三方材料保留[各自许可和署名](THIRD-PARTY-NOTICES.md)。

This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.
