# Glass Monitor · 0.3.4 · 增强组件安装包

Glass Monitor 自有源码采用 MPL-2.0，全文见 LICENSE。[获取本版本源码](https://github.com/whitetea713/GlassMonitor/tree/v0.3.4)（Code → Download ZIP）。数据处理与清理见 PRIVACY.md。

先解压到个人可写的固定目录。启动 GlassMonitor.exe，右键菜单的「增强采集」开关可以在基础和增强模式之间切换。未安装组件时使用基础模式。便携配置留在本目录，增强组件单独安装。请勿同时运行多个版本。

## 启用

1. 退出已有卡片。确认来源并核对发布包哈希。本版本尚未签名。
2. 双击 EnhancedSetup.exe，选择启用，使用当前登录账户确认 UAC。仅支持本身具有管理员资格的同一账户。不同账户代为授权会被拒绝。
3. 正常双击 GlassMonitor.exe，无需以管理员身份运行。确认右键「增强采集」已打开。关闭开关即可回到基础模式，保留已安装的组件和授权。模式选择保存在当前目录 Glass.ini.mode 中。可用现有右键开关设置登录启动。安装工具不会替你打开此开关。

安装会在 Program Files 创建当前用户专属的受保护目录和一个按需计划任务。其他同账户增强包也可使用该组件。无服务、无自动提权提示、无密码存储。不捆绑 PawnIO 驱动安装器，不安装或修改驱动。硬件库内含 PawnIO.Modules，许可与对应源码随包提供。硬件、驱动或策略不支持时，增强读数可能留空。采集器离线时基础数据仍可用。

主板 Vcore 只采用明确命名的电压，拒绝 VID 和 VRM 输入电压。本次运行中从未报告正转速的水泵接头默认隐藏，识别后停转仍显示 0 RPM。GPU 电压仅支持条件明确的单独显台式环境。传感器缺失或有冲突时会隐藏。

## 停用、升级与移除

安装或移除中断后，退出卡片并重新运行本版安装器。若只有受保护的专属任务或目录残留，确认移除后可再次安装。检查未通过时请勿手动放宽权限。

退出卡片后等待几秒，再运行原包的 EnhancedSetup.exe，确认移除。更新前先用旧包移除，随后安装新版。移除保留配置及登录启动选项。彻底删除时请先在菜单关闭登录启动。请保留本工具用于移除。

许可证及上游源码见 THIRD-PARTY-NOTICES.md 和 licenses 目录。

## Language · 语言

右键卡片 → 语言 → 跟随系统 / 简体中文 / English。选择立即生效，保存在 Glass.ini.language。同一便携目录的安装器下次启动时沿用该设置。

Right-click the widget and choose **Language** to switch immediately. System Default follows the Windows display language and falls back to English. The installer reads the same preference when opened from this folder. Windows controls its own UAC prompts.

## Getting started

Verify SHA256SUMS.txt before use. This package is unsigned. Extract all files to a permanent, writable folder and open GlassMonitor.exe as a normal user. Right-click to open the menu and left-click to select. Disable Launch at Login before moving the folder. Settings stay in this folder.

[English guide](https://github.com/whitetea713/GlassMonitor/blob/v0.3.4/docs/Getting-started.en.md) · [MPL-2.0 source](https://github.com/whitetea713/GlassMonitor/tree/v0.3.4)

To install Enhanced Sensors, quit the widget and run EnhancedSetup.exe. Approve with the same account. This creates a protected folder and an elevated on-demand task. No driver is installed. Open the widget again to check Enhanced Sensors. To remove the component, quit the widget, wait a few seconds and run the same setup tool again. After an interrupted installation or removal, rerun this version of setup to remove a verified leftover task or folder before reinstalling. Do not bypass permission checks. See THIRD-PARTY-NOTICES.md for bundled components.
