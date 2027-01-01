# 0.5.4 · Windows x64 源码与打包

当前源码的卡片、用户安装器、增强工具和采集器产品版本均为 0.5.4，Windows 文件版本为 0.5.4.0。实时协议保持 v1。要取得完整的风扇、电压及热限制诊断，需同步更新增强采集器。安装、覆盖更新和卸载请参考[使用指南](Getting-started.md)。

在 Windows x64 仓库根目录运行以下命令。完整打包需要 .NET Framework 4.8 和系统 PowerShell，首次下载锁定的 NuGet 依赖及 Inno Setup 编译器。

    .\packaging\Build.ps1 -PrepareAcceptance
    .\tests\Package.ps1 -Release <本次构建的release目录>
    .\tests\UserSetup.ps1 -Stage <包含release目录的本次构建目录>

发布 release 下的 GlassMonitor-Setup.exe、便携 ZIP、SHA256SUMS.txt。EXE 与 ZIP 内 Install.exe 字节相同。正式版标记为 Latest，手动工作流需同步更新标签和两个文件的 SHA-256。源码更新直接进入 main，实机验证参考[测试指南](Testing.md)。源码推送不会自动发布安装包。-BasicOnly 只用于离线开发。发行包未签名，用户应检查来源和 SHA-256。卡片在调用相邻安装工具前检查内嵌哈希。校验不替代签名。

## 入口与权限

- 直接运行 GlassMonitor.exe 为便携模式。Install.exe 使用 Inno Setup 7.1.1，安装到当前账户的 %LocalAppData%\Programs\GlassMonitor，添加开始菜单和 Windows 卸载入口。设置单独保存在 %LocalAppData%\GlassMonitor。具体迁移、升级及卸载步骤见[使用指南](Getting-started.md)。
- 增强采集须用户主动启用。缺少组件时，便携用户先确认切换安装版，再由 EnhancedSetup.exe 提示授权。关闭开关不卸载。检测到缺少驱动时，可选择同时安装随包提供的官方 PawnIO，或只安装采集器。
- 兼容更新仅在已安装组件通过目录与任务校验、没有额外文件、全部依赖与本版一致且旧主机版本较低时替换 SensorHost.exe。不会更改任务或驱动。损坏组件修复须单独确认，移除后重新安装。安装与任务注册不构成跨系统事务。
- UserSetup.ps1 仅针对编译时隔离的名称、目录、启动项和卸载项。它验证安装、覆盖更新和卸载，跳过真实增强组件。不要在生产目录使用测试包。

## 权限与生命周期

1. 单独为当前 SID 创建 Program Files 下的 GlassMonitor.SensorHost.v1.<SID> 目录。目录访问控制授予管理员和系统完全控制，普通用户只读及执行。安装器只提取内嵌资源，不从便携配置读取路径，初次安装不覆盖同名目录或任务。安装失败会尝试回滚新文件。
2. 使用 [Task Scheduler 注册接口](https://learn.microsoft.com/en-us/windows/win32/taskschd/taskfolder-registertaskdefinition) 创建同名按需任务。交互令牌、最高可用权限，无密码、无触发器、禁止唤醒、忽略并发请求。固定执行受保护目录下 SensorHost.exe --managed。普通用户只获得此任务的读取与执行权限。无服务或常驻安装程序。
3. 客户端在普通权限下检查任务身份、参数、工作目录、执行文件和触发器，再通过 [RunEx](https://learn.microsoft.com/en-us/windows/win32/taskschd/registeredtask-runex) 请求当前会话启动。不会自行弹出授权或在任务不可用时改为从下载目录提升。命令行 --enhanced 可在开发模式显式请求已安装组件，未安装时只读取手工启动的发布者。
4. 卡片按原有采样节拍向会话内的自动重置事件发送心跳。采集器不持有长期客户端句柄，启动前和采集前检查心跳。最后一个客户端退出或崩溃导致事件消失，正常情况下下一次检查即退出。卡片卡住超过 12 秒也会释放采集器。托管采集器另有 30 秒无进展退出计时器，操作系统或内核层面的挂死无法保证按时中断。
5. 离线时保留基础数据，启动请求间隔按 5、10、20、40、60 秒退避。持续健康 30 秒后重置。预热、过期、通信忙、拒绝访问和版本不符均不再拉起第二个进程。协议和心跳不提供命令、文件或插件参数。同账户进程仍能模拟心跳或数据，不以这些数据作为授权依据。

## 验收

    .\tests\Lifecycle.ps1
    .\tests\Lifecycle.ps1 -ProbeHost <本次构建的 host\SensorHost.exe>

第一条只验证策略和内存中的 Windows 任务定义。第二条会使用真实 CPU 提供器和共享内存，普通权限子进程代替任务调度。仅在没有其他增强采集进程时运行。测试只会结束各自创建的测试子进程。

要验收真实任务，请先在独立 Windows 测试账户确认允许创建临时任务和受保护目录。运行 packaging\Build.ps1 -PrepareAcceptance 只编译，不自动提权。显式运行同次构建 test 目录下的 DeploymentAcceptance.exe 才会请求一次 UAC。测试使用 GlassMonitor.TestHost.v1.<SID> 前缀，只操作本次创建的测试任务，验证运行、停止后恢复以及客户端退出，再尝试移除。测试和正式包共用会话级数据通道，请勿同时启动。测试期间如强制终止提权测试程序或断电，应核对测试目录与任务是否残留。此测试工具不随 ZIP 发行。

### v0.5.4 本机验证

隔离安装验证了 v0.5.0 覆盖升级到 v0.5.4、同版本重装与卸载，设置、登录启动和开始菜单入口均符合预期。已核对 ZIP 内外安装器一致、增强工具的驱动安装器签名与校验值、B3 图标、对应源码及双语提示。本轮未在全新 Windows 环境中安装驱动或重新验证增强组件的交互式授权。

### v0.5.0 本机验证

已核对独立安装包与 ZIP 内安装器一致，验证中英文提示、隔离安装、覆盖更新和卸载。独立的便携测试覆盖双显卡切换、菜单输入、诊断导出和动画回放。隔离安装使用专用名称和目录，未操作生产采集任务。本轮未在全新 Windows 上复测 UAC、驱动安装和硬件组合。

### v0.4.2 本机验证

已验证发行包校验、隔离安装与卸载、覆盖更新和增强采集器升级。单机 24 小时回归结果见[已知限制](Limitations.md)。本版未重新运行 GitHub 托管 Windows 验收。

### v0.3.3 发行附件验证

[Windows 托管运行记录](https://github.com/whitetea713/GlassMonitor/actions/runs/52164087670) 包括下载、校验、首次启动、安装和卸载。此记录不覆盖 0.3.4 的新恢复路径。

### v0.3.2 发行附件验证

[Windows 托管运行记录](https://github.com/whitetea713/GlassMonitor/actions/runs/52160713627) · [手动验证工作流](../.github/workflows/verify-release.yml)

在临时 Windows Server 2025 Datacenter（26100）环境中直接下载两个发行 ZIP，核对固定哈希。开始时未检测到 Glass Monitor 安装目录、进程、任务、用户配置目录、登录启动值或 PawnIO 驱动。基础包显示窗口、生成便携设置并正常退出，没有创建系统安装。增强安装工具写入 14 个文件并创建按需任务。增强卡片成功打开，任务进入 Running 状态。退出并卸载后，复查上述项目未发现残留，便携设置仍保留。

运行器使用已有管理员权限，直接调用安装器的安装和移除入口。该测试不涵盖交互式 UAC、普通用户首次提权、真实硬件读数或 Windows 11 全新桌面体验。此记录仅对应 0.3.2。工作流只允许手动运行，更新发行版时应同步核对版本号和哈希。
