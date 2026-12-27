# Glass Monitor · 0.3.3 · 基础便携版

Glass Monitor 自有源码采用 MPL-2.0，全文见 LICENSE。[获取本版本源码](https://github.com/whitetea713/GlassMonitor/tree/v0.3.3)（Code → Download ZIP）。私有阶段仅向有仓库访问权的用户分发。数据处理与清理见 PRIVACY.md。

适用于 Windows x64 和 .NET Framework 4.8。文件未签名，请先比对 SHA256SUMS.txt。解压到当前用户可写的目录，启动 GlassMonitor.exe。无需管理员权限、传感器服务、计划任务或驱动安装。此包不包含增强采集器。若本账户已有已授权的采集器，可在右键菜单打开「增强采集」。关闭后回到基础模式，不会卸载组件。

右键退出后可再次打开 EXE。登录启动由右键开关单独控制。移动或删除文件前，请先关闭登录启动并退出。portable.flag 使配置保存在当前目录，请勿分享个人配置。

## Language · 语言

右键卡片 → 语言 → 跟随系统 / 简体中文 / English。选择立即生效，保存在 Glass.ini.language。同一便携目录的安装器下次启动时沿用该设置。

Right-click the widget and choose **Language** to switch immediately. System Default follows the Windows display language and falls back to English. The installer reads the same preference when opened from this folder. Windows controls its own UAC prompts.

## Getting started

Verify SHA256SUMS.txt before use. This package is unsigned. Extract all files to a permanent, writable folder and open GlassMonitor.exe as a normal user. Right-click to open the menu and left-click to select. Disable Launch at Login before moving the folder. Settings stay in this folder.

[English guide](https://github.com/whitetea713/GlassMonitor/blob/v0.3.3/docs/Getting-started.en.md) · [MPL-2.0 source](https://github.com/whitetea713/GlassMonitor/tree/v0.3.3)
