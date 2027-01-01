# Glass Monitor 使用说明

[首页](../README.md) · [English](Getting-started.en.md)

适用于 Windows x64 和 .NET Framework 4.8，主要测试环境为 Windows 11。

[更新与卸载](#update) · [右键菜单](#menu) · [增强采集](#sensors) · [排查问题](#help) · [便携版](#portable)

## 下载与安装

1. [下载 Glass Monitor](https://github.com/whitetea713/GlassMonitor/releases/latest/download/GlassMonitor-Setup.exe)，保存 **GlassMonitor-Setup.exe**。首次安装和更新使用同一个文件，无需解压。已有安装版请先看[更新步骤](#update)。
2. [核对文件](#verify)后双击运行，按向导完成安装。普通安装无需管理员权限，默认关闭登录启动。
3. 首次打开时卡片出现在主屏右上角。若未出现，请在开始菜单搜索 **Glass Monitor**。基础监控可直接使用，无需安装 PawnIO。

<a name="verify"></a>
### 校验下载文件

安装程序尚未签名，Windows 可能显示 SmartScreen 提示。请确认文件来自本项目的 [GitHub 发行页](https://github.com/whitetea713/GlassMonitor/releases/latest)。如遇策略拦截，请保留系统防护并记录提示。

在下载目录打开 PowerShell，运行以下命令。浏览器若在文件名中加了序号，请替换成实际文件名。

```powershell
Get-FileHash .\GlassMonitor-Setup.exe -Algorithm SHA256
```

将完整哈希值与对应版本发行说明中的安装程序 SHA-256 比较，忽略大小写。值不同请停止。校验用于检查文件一致性，无法独立证明发布者身份。

**v0.4.5 安装程序** · `689b7539cc50a4803c42bd08007add5c93a270fef30d1a7f26fbd0a09bbea9e9`

<a name="update"></a>
## 更新与卸载

- **更新**　从首页重新下载最新安装程序。右键卡片选择「退出小组件」，再双击 **GlassMonitor-Setup.exe** 覆盖安装。无需卸载，原有位置、登录启动和偏好设置会保留。若有兼容的旧采集器需要升级，向导会另行询问。应用不会在后台下载更新。
- **卸载**　退出卡片，打开 Windows 设置 → 应用 → 已安装的应用，找到 **Glass Monitor** 并卸载。有共享采集器时，确认移除并完成 UAC 授权后才会继续。其他便携副本也会失去该采集器。安装版登录启动项会清理，个人设置可以保留或删除。PawnIO 和便携目录会保留。
- **设置位置**　安装版保存在 `%LocalAppData%\GlassMonitor`。安装程序不支持直接覆盖降级。

<a name="menu"></a>
## 右键菜单

左键拖动卡片，右键打开菜单，左键选择选项。切换开关时菜单会保持打开，点击外部关闭菜单。同一 Windows 会话只运行一个副本。

<img src="images/menu.png" width="548" alt="右键菜单示例，增强采集已开启，始终置顶和登录后自动启动已关闭">

*图中用的是示例读数。刚安装时「增强采集」默认关闭。*

| 菜单项 | 用途 |
| --- | --- |
| 锁定位置 | 防止拖动。解除锁定后可重新定位 |
| 始终置顶 | 默认关闭。开启后显示在普通应用上方，独占全屏可能遮挡卡片 |
| GPU → 自动选择 | 跟随显卡活动和电源状态，也可以手选显卡 |
| 登录后自动启动 | 默认关闭。打开后，下次登录时自动启动 |
| 增强采集 | 按需连接或安装增强组件 |
| 语言 | 立即切换简体中文、English 或跟随系统。未支持的语言回退英文 |
| 退出小组件 | 退出后可从开始菜单重新打开 |

<a name="sensors"></a>
## 可选的增强采集

1. 右键卡片，开启「增强采集」。如果本账户已经安装可用的采集器，卡片会直接连接。
2. 首次安装增强组件时，按提示使用**当前登录账户**确认管理员授权。授权取消后仍能使用基础功能。增强组件安装到 Program Files，通过当前账户的按需计划任务运行。关闭开关会停止请求，组件保留。
3. 如果提示缺少 PawnIO、驱动未运行或状态不明，可以选「否」继续，也可以前往 [PawnIO 官网](https://pawnio.eu/)了解驱动。Glass Monitor 不会自动安装、启动或卸载它。
4. 等待几秒钟让传感器就绪。温度、功耗、电压和转速的可用性取决于硬件、驱动、权限与电源状态。

<a name="help"></a>
## 排查问题

| 现象 | 处理 |
| --- | --- |
| 打开后没有第二张卡片 | 检查其他屏幕及已启动的副本。切换安装版和便携版前，请先退出原卡片 |
| GPU 休眠或部分参数缺失 | 查看 GPU 子菜单。笔记本和供电状态不明确时采用保守的采集策略，手选显卡也会遵循这些限制 |
| 风扇转速未显示 | 整机风扇可能由主板或固件管理。程序只显示能识别的读数。缺失不等于停转，已识别的风扇停转时可显示 0 RPM |
| 增强采集持续离线 | 等待约 20 秒后重新打开菜单。如果显示「请检查增强组件」，可按下方步骤导出报告。请勿降低系统防护或改写任务权限 |
| 便携设置没有保存 | 确认目录可写且保留了 `portable.flag`，检查是否打开了另一份程序 |

## 导出诊断报告

按住 **Shift** 右键点击卡片，松开后左键选择「导出诊断报告…」，再选一个位置保存 TXT 文件。基础模式也能导出。报告不会自动上传，分享前请检查内容，避免公开设备标识和个人路径。

增强传感器原始数据需要 0.4.5 或更高版本的采集器。开启增强采集并连接后，报告会请求下一轮采样，等待响应约 4 秒。界面快照、实时通道和下一轮样本的时间不同，数值可能略有差异。报告中 `candidate` 表示候选，`published` 表示已发布，`not mapped` 表示未映射，`stale` 表示过期，`ambiguous` 表示存在歧义。未识别的名称以 `[unlisted]` 代替。

<a name="portable"></a>
## 其他下载方式

如果需要随身携带或不想安装，可选用[便携 ZIP · v0.4.5](https://github.com/whitetea713/GlassMonitor/releases/download/v0.4.5/GlassMonitor-0.4.5-win-x64.zip)。v0.4.5 的 [SHA256SUMS.txt](https://github.com/whitetea713/GlassMonitor/releases/download/v0.4.5/SHA256SUMS.txt) 仅对应 ZIP。

1. 在下载目录运行 `Get-FileHash .\GlassMonitor-0.4.5-win-x64.zip -Algorithm SHA256`，核对后完整解压到仅自己可写的目录。
2. 直接运行 **GlassMonitor.exe**，保留 `portable.flag`。配置与程序保存在一起。无需运行包内的 `Install.exe`。
3. 要手动切换到安装版，先从右键菜单退出卡片，再到原便携目录运行 `Install.exe` 并确认迁移。若在便携版开启增强采集时缺少采集器，程序也会询问是否切换。选择「否」可保持便携模式。已有安装版配置优先，仅迁移指向该便携副本的登录启动项。

**便携版更新**　退出卡片，在原目录更新整套程序文件，保留 `Glass.ini`、`Glass.ini.gpu`、`Glass.ini.mode`、`Glass.ini.language`。更换目录前先关闭登录启动。

**便携版移除**　关闭登录启动，退出卡片后删除解压目录。另行安装的增强采集器需要通过安装版或对应的旧版增强安装工具移除。

[已知限制](Limitations.md) · [隐私说明](../PRIVACY.md)
