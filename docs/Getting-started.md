# 首次使用 Glass Monitor

[首页](../README.md) · [English](Getting-started.en.md) · [下载 v0.3.4](https://github.com/whitetea713/GlassMonitor/releases/tag/v0.3.4)

适用于 Windows x64 和 .NET Framework 4.8，主要测试环境为 Windows 11。建议先试基础模式，确认你需要哪些额外读数。

## 1. 下载和校验

在发行页的 **Assets** 下下载 Basic 或 Enhanced ZIP，再下载同一版本的 [SHA256SUMS.txt](https://github.com/whitetea713/GlassMonitor/releases/download/v0.3.4/SHA256SUMS.txt)。GitHub 自动生成的 Source code 是开发源码。

在下载目录打开 PowerShell，选择与你下载的文件对应的一行运行。

```powershell
Get-FileHash .\GlassMonitor-0.3.4-win-x64-Basic.zip -Algorithm SHA256
Get-FileHash .\GlassMonitor-0.3.4-win-x64-Enhanced.zip -Algorithm SHA256
```

将 Hash 一列与校验文件中同名 ZIP 的整串字符对比，忽略大小写。不一致时停止使用。当前版本未签名，哈希只用于核对文件完整性，请确认来源。

## 2. 启动卡片

1. 将整个 ZIP 解压到固定、仅自己可写的文件夹。保留 portable.flag 和其他随包文件。
2. 以普通权限运行 **GlassMonitor.exe**。首次运行在主屏右上角显示卡片，曲线随采样逐渐填满。无需运行安装器即可查看基础指标。
3. 左键拖动卡片。右键打开菜单，左键切换「锁定位置」或「登录后自动启动」。开关操作后菜单保持打开，点击空白处收起。若看不到卡片，请先检查是否已有实例在其他屏幕运行。
4. 退出后，双击原目录的 GlassMonitor.exe 重新打开。请保留固定目录，登录启动会记录此路径。

**语言切换**　右键卡片，选择「语言」或「Language」，可在跟随系统、简体中文和 English 之间即时切换。跟随系统时，启动时读取 Windows 显示语言，未支持的语言使用英文。

同一便携目录的安装器会沿用卡片的语言偏好。首次安装前也可先打开该目录的卡片，选好语言并退出，再运行 EnhancedSetup.exe。不同目录的便携副本各自保存设置。Windows 的 UAC 提示由系统决定语言。

## 3. 按需启用增强采集

只需要 CPU、GPU 负载和内存时可跳过。两个 ZIP 的主程序相同。已使用基础包的用户可先退出卡片，将 Enhanced 解压到独立干净目录，仅用它安装组件，再回到原卡片打开「增强采集」。保留 Enhanced 目录供卸载使用。

1. 从卡片菜单选择「退出小组件」。确保当前账户本身可以提升为管理员，不支持改用其他账户授权。
2. 运行 Enhanced 目录的 **EnhancedSetup.exe**。确认提示为启用，再确认 Windows 授权。若提示移除，说明存在已安装组件或中断后的残留，请先取消并核对。
3. 正常打开 GlassMonitor.exe，右键检查「增强采集」。未设置偏好时，增强包会尝试连接已安装的组件；基础包需手动开启。已保存的选择优先。
4. 等待数秒预热。没有可用数据的项目可能显示横线或隐藏。该组件不安装 PawnIO 驱动。硬件支持、驱动、供电策略、其他监控软件都会影响读数。

安装器在 Program Files 中创建当前账户的专用目录及按需高权限任务。同一账户的便携副本共享组件。关闭「增强采集」会停止请求数据，仍保留安装。详见[权限边界](../SECURITY.md)。

## 常见情况

| 现象 | 处理 |
| --- | --- |
| 只看到一张卡片 | 同一会话只运行一个实例。先退出旧卡片再打开新目录。 |
| GPU 显示休眠或缺少温度 | 查看 GPU 子菜单。笔记本和供电状态不明确时采用被动采集，手选显卡也不会放宽条件。 |
| 风扇栏少一项 | 只显示有可信来源的风扇。已识别的风扇停转可显示 0 RPM，未确认的接口可能隐藏。 |
| 配置没有保存 | 检查解压目录是否可写、portable.flag 是否存在，以及是否启动了另一份副本。 |

## 更新、移除与个人数据

- **更新**前关闭登录启动并退出，备份便携目录。升级增强采集器时用旧版 EnhancedSetup.exe 确认移除，再用新版启用。只替换卡片不会更新采集器。将备份的 Glass.ini、Glass.ini.gpu、Glass.ini.mode 和 Glass.ini.language 按需复制到新目录，再重新开启登录启动。
- **安装或移除中断**后，先退出卡片并等待采集器停止。重新运行 v0.3.4 的 EnhancedSetup.exe，确认移除已核实的残留目录或任务，再运行一次即可安装。若安全检查未通过，请勿手动放宽权限。[已知限制](Limitations.md)
- **卸载**时先关闭登录启动并退出，等待采集器结束。如安装过增强组件，运行原 EnhancedSetup.exe，确认提示为移除并授权。确认不再需要设置后再删除便携目录。驱动和个人设置不会被安装器删除。
- 便携包把设置写在程序目录。没有 portable.flag 时使用 `%LocalAppData%\GlassMonitor`。配置可能包含显示器名称和显卡标识，反馈问题时请先脱敏。
