# SensorHost · 0.4.2 硬件采集与 v1 协议

采集器通过 HardwareAdded 和 SensorAdded 将本进程传感器的 ValuesTimeWindow 设为零，避免保留未使用的历史样本。桌面曲线独立维护，采集端仍使用当前值和最小值判断本轮是否刷新。升级 LibreHardwareMonitor 时，须验证 ResetMin 后未刷新通道的 Min 仍为空、真实刷新后重新出现。复测 AMD 温度来源歧义、主板冲突避让和独显休眠。System.Management 的锁定包保留供依赖及许可校验，运行时使用 Framework 自带程序集。

SensorHost 是独立的 x64 进程，开发版保留控制台，可选安装包使用无控制台构建。受管模式由用户单独授权的任务启动，详见[部署说明](Deployment.md)。基础版默认不轮询，不启动子进程，不显示模拟值。两个项目按源码链接共享模型和协议，无需附带 Shared.dll。

## 构建与依赖

在仓库根目录用 PowerShell 运行以下命令即可单独构建并测试。

    .\src\SensorHost\Restore.ps1
    & "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" src\SensorHost\SensorHost.csproj /t:Rebuild /p:Configuration=Release /p:Platform=x64
    .\tests\Protocol.ps1
    .\tests\Cpu.ps1
    .\tests\Hardware.ps1

- 目标框架固定为 .NET Framework 4.8，优先使用 v4.8 引用程序集，缺少开发包时沿用基础版的系统 Framework64 构建路径。
- mscorlib、System、System.Core 的程序集版本均为 4.0.0.0。系统补丁版本由 Windows 管理。
- [依赖锁](../src/SensorHost/dependencies.json) 固定 NuGet 包版本、SHA-256 和运行时文件。使用 LibreHardwareMonitorLib 0.9.6 读取 CPU 及受条件限制的主板和 GPU 传感器，详见[第三方声明](../THIRD-PARTY-NOTICES.md)。不捆绑或安装 PawnIO。首次还原后可用本地缓存离线重建。

## 显式运行

- SensorHost.exe --simulate 加非零的 32 位十六进制 GUID，写一帧模拟数据，回车或 EOF 退出。
- SensorHost.exe --probe 读取真实 CPU，预热后每秒发一帧，三帧后退出。运行 tests\Cpu.ps1 -Probe 可从另一个进程核对正式通道，要求没有其他发布者，且至少有一个可识别的传感器。无有效数值时也检查状态传输。仅运行 tests\Cpu.ps1 则只测内存中的映射与降级。
- tests\Hardware.ps1 -Probe 使用随机 GUID 单独采集 10 帧。增加 -Soak 后改用 --soak-hardware 采集 300 帧，增加 -Elevate 才会请求 UAC。探针与正式通道隔离，但共享物理芯片，勿并发运行多个探针。测试目录保存逐帧数据。分别检查收到的帧数、通过接收端校验的主板 Vcore 数、其中来自本机库的帧数、最大时间间隔和最长连续缺失。没有该传感器的平台允许电压缺失，通信通过不代表硬件覆盖。
- SensorHost.exe --cpu 按相同节拍持续采集，Ctrl+C 退出。运行前检查是否有其他底层监控软件占用硬件。程序不安装驱动，不尝试提升权限，不主动配置主板、风扇或传感器。
- 开发版可用 GlassMonitor.exe --enhanced 读取正式通道。当前用户安装组件后可在菜单中切换模式。Glass.ini.mode 优先于 enhanced.flag 和启动参数，基础模式不访问该通道。启动参数不合法时 SensorHost 返回 2，采集失败时返回 1 并关闭通道。

## 单插槽来源约定

v1 布局保持不变。下列实例号固定指向 LHM 的硬件标识、类型和原始名称。每次读数保留来源 ID、有效状态和时间。探测输出同时列出原始路径和原始数值。只支持单插槽，不合并多个 CPU。无匹配时不补猜测值。

| 实例 | 设备 | LHM 原名 | 含义 |
| --- | --- | --- | --- |
| 1 | /intelcpu/0 | CPU Package | 封装温度 °C |
| 2 | /intelcpu/0 | CPU Package | 封装功耗 W |
| 3 | /amdcpu/0 | Core (Tctl/Tdie) | 合并温度 °C |
| 4 | /amdcpu/0 | Core (Tdie) | 芯片温度 °C |
| 5 | /amdcpu/0 | Package | 封装功耗 W |
| 6 | /amdcpu/0 | Core (SVI2 TFN) | 核心遥测电压 V |

温度和功耗分别要求 (0, 150] °C 和 (0, 1500] W，核心电压要求 [0.2, 2) V。这是保守的显示过滤范围。运行中每次更新前清空本进程 LHM 传感器的 Min，用本轮是否生成新极值区分真实更新与残留 Value。该操作仅改变内存统计。空值、零功耗与越界值不作为有效样本。功耗由库计算，无法据此确定无效读数究竟来自权限、驱动还是硬件差异。

混合平台帧、重复来源、同时出现两类 AMD 温度均不覆盖对应基础值。单独的 Tctl、核心最高温、Intel CPU Core、各核心 VID 不作为替代值。主程序的 GPU 风扇仍由 NVML 汇总。AMD 映射仅经模拟验证。

## 通道与生命周期

正式名称为 `Local\GlassMonitor.SensorHost.<用户 SID>.<Windows 会话 ID>.Live`。模拟通道将末尾的 `.Live` 换成 `.Test.<GUID 的 N 格式>`。互斥量在映射名后追加 `.Gate`。名称不随版本改变，读端可识别版本冲突。

发行包中的采集器只接受 --managed，其他命令仅适用于开发构建。发布端只创建新对象，访问控制列表只授予当前用户重新打开映射所需的读取权限及互斥量的等待和释放权限。写端最多等锁 100 ms，先清除魔数，写完后再提交魔数。读端不等锁，以只读方式打开映射，每次读取后释放句柄。同用户同会话内的其他进程仍可能伪造数据，不能据此认证发布者或授予权限。通道不传递控制指令。

## 主板与 GPU

v1 的字段、最大长度、来源枚举和时间戳规则不变。旧读端能跳过未识别的实例。新读端收到旧发布者的数据时，不为缺失的新指标补值。

- CPU 电压优先保留可确认的 CPU 遥测。主板只匹配 Vcore、CPU Vcore、CPU Core Voltage。实例 7、8、9 依次表示本机 LHM、LHM/OHM 共享 WMI、可选厂商接口。厂商电压还须明确标注 mV。Actual VRM Core Input Voltage、VID、CPU Core 和编号电压均不替代 Vcore。Vcore 仅表示上游标注的主板通道，未校准物理测点。[锁定版本 Nuvoton 读数](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/3d331e3370efb858411f19511373eff65a218701/LibreHardwareMonitorLib/Hardware/Motherboard/Lpc/Nct677X.cs#L674)可能返回 2.040 V 满量程值。采集端和接收端都拒绝越界电压。普通无效值连续两次后，至多每分钟通过库重新打开一次主板组。
- 同一芯片、同一更新中，具名 Vcore 呈 2.040 V 且至少另外两路同时呈 2.040 或 4.080 V，视为整组读取异常。丢弃该芯片当帧数据，包括可疑的零转速。仅通过库的公开开关重新枚举主板组，当帧最多重试一次，重新检查读数新鲜度。无旧值填充，无寄存器直写或自定义解锁。该特征用于识别一类故障，不能确定外部进程责任。
- 重试失败后等待 5、10、20、40、60 秒，最长 60 秒。成功但重枚举耗时超过 200 ms 则暂停重试 10 秒。正常扫描监控进程间隔 10 秒，重试前若扫描结果已满 2 秒则提前复查。进程名避让仅为尽力检测，不保证发现所有监控程序或服务。
- 风扇实例为来源偏移（LHM 0、共享 WMI 1000、厂商 2000）加接口类别（CPU 100、CPU OPT 200、机箱 300、AIO 400、Pump 500、W_PUMP 600）再加 1 至 99 的接口序号。按接口独立选源。同一路径去重，不同路径在同一来源内争用同一个槽时放弃该层。0 RPM 是有效值。卡片在本次运行中首次收到正转速后才显示对应的水泵接口，之后停转仍显示 0 RPM。未接水泵与启动时就停转的水泵无法仅凭零读数区分。编号 Fan #1 等没有接线语义，不按转速、序号或风扇数量猜用途。短时掉线保留位置并清空读数，超过 5 秒收起。未找到有效增强电压时留空，不挪动其他仪表。
- 在确认的台式供电条件下尝试本机主板库和可选的 aaHM.acpiHmData2.1 进程外只读接口。只请求 Refresh 与名称、标识、当前值。未安装或失败会退避。不注册 COM。检测到已运行的 LibreHardwareMonitor 或 OpenHardwareMonitor 时，读取其公开 WMI Sensor 数据，并避免再次直接探测芯片。对部分常见监控工具也暂停直接主板访问。外部 WMI 没有统一采集时间，记录的是本次查询时间。不支持未公开 WMI 的其他共享格式。
- GPU 电压按 PCI 总线、插槽和功能编码为 16 位实例。普通权限卡片用同一会话的具名事件表明当前需要的 GPU，采集器独立验证设备、供电及 D0 状态。仅在可唯一识别的台式 NVIDIA 或 AMD 独显上读取 GPU Core Voltage 或电压类型的 GPU Core。缺失、歧义、休眠、换卡时不沿用旧值。为避免隐式枚举 Intel 核显，首次加载 GPU 组时需重建 LHM CPU 组并重新预热，可能跳过一拍。未使用厂商写入或风扇控制 API。第三方库内部的芯片初始化由上游实现决定。

## 隔离测试

    .\tests\Hardware.ps1
    .\tests\Hardware.ps1 -Probe
    .\tests\Hardware.ps1 -Probe -Elevate

第一条为纯数据测试。后两条显式打开独立的 --probe-hardware 探测进程，采集 10 帧，最后一条需要 UAC。使用带随机 GUID 的 .Probe. 通道，和 .Live 或 .Test. 分离，测量结束后退出。使用 tests\Smoke.ps1 -Replay <sample.bin> 可回放含 CPU、机箱与 AIO 风扇的实测帧，验证原有布局。回放与探测文件只保存在本地测试目录，不随包分发。

## 预热与采样节拍

映射存在且整个固定容量均为零时，读端返回 Initializing，保留基础数据。只清空了魔数的半写帧仍然无效。首帧提交后按 v1 验证。该状态只存在于读端，不占用协议字段。

CPU 采集用 Stopwatch 的单调时间安排每秒一次的开始时刻。采集和发布耗时计入该周期，超时跳过已错过的节拍，不并发、不追赶。数据帧仍用 UTC 记录本次开始时间。探测模式在最后一帧发布后保留一秒，供跨进程验证。

## 二进制 v1

全部采用小端。映射容量 1048 字节，实际长度为 24 + 16 × 条数，忽略长度之外的尾部。

| 帧头偏移 | 类型 | 含义 |
| --- | --- | --- |
| 0 | u32 | GMSH，0x48534D47 |
| 4 | u16 | 协议版本 1，严格匹配 |
| 6 | u16 | 正式 0，模拟 1，必须匹配通道 |
| 8 | i32 | 含帧头的实际字节数 |
| 12 | i32 | 0 至 64 条 |
| 16 | i64 | 全批次 UTC DateTime.Ticks，每单位 100 ns，起点为公元 1 年 1 月 1 日 |

| 条目偏移 | 类型 | 含义 |
| --- | --- | --- |
| 0 | u16 | CPU 温度 1、CPU 功耗 2、CPU 电压 3、GPU 电压 4、风扇转速 5 |
| 2 | u16 | 实例号，同帧内指标与实例的组合唯一 |
| 4 | u8 | 摄氏度 3、瓦 4、rpm 5、伏 6，须与指标一致 |
| 5 | u8 | 不可用 0、有效 1、休眠 2、过期 3 |
| 6 | u8 | SensorHost 4、模拟 5，须与通道一致 |
| 7 | u8 | 保留为 0 |
| 8 | f64 | 有效时必须有限，其他状态必须为 NaN。转速不得为负，零代表停转 |

版本不匹配返回 Incompatible。未来时间、格式错误或重复条目整帧拒绝。时间差恰好 5 秒仍有效，超过则为 Expired。离线、忙、拒绝访问或坏帧均不提供增强值。Resolve 仅选用指标、实例和单位匹配的有效新鲜读数，否则重新检查基础读数的时效。采集器退出后，读端下一次采样重新打开通道，不缓存上次增强值。

协议测试只启动测试目录内的模拟进程，覆盖错误帧、锁竞争、超时、正常退出、异常终止及同名重连。真实 CPU 测试需显式传入 -Probe。不支持跨用户部署和服务化。

## 按需诊断（自 v0.4.5 起）

0.4.6 Preview 将文件版本、任务和通道检查分开执行。版本信息仅读取文件资源，读取失败时仍请求原始采样。增强采集未就绪时，导出会尝试查询最近 24 小时内最多 128 条代码完整性事件。仅匹配本账户 SensorHost.exe 的完整路径。事件 3077 表示发生过策略拦截，3033 表示签名相关问题。历史事件不能证明本次离线的原因，未能读取日志也不表示策略允许。[Microsoft 事件说明](https://learn.microsoft.com/en-us/windows/security/application-security/application-control/app-control-for-business/operations/event-id-explanations)

实时协议仍为 v1。按住 Shift 右键后选择导出并确认文件名，普通权限卡片在后台请求当前会话下一轮采样。请求使用 SensorChannel 名下的 .Diagnostic1.Request 自动重置事件。采集器只检查信号，不接受参数、路径或命令，不改变硬件访问策略。响应使用独立的 .Diagnostic1.Response 映射，仅为当前用户开放读取权限，约 5 秒后或收到下一次请求时释放。卡片等待约 4 秒，检查长度、标记、时间及字符范围。与实时通道一样，同账户进程可能干扰结果。报告仅供排查。

诊断文本最多占用 32 KiB 响应映射，超限候选列表会标记截断。卡片快照、实时通道、原始采样分属不同时间点。候选值不等于最终显示值。未映射的传感器没有额外执行新鲜度校验。每个进程只保留最近 16 条选定事件，重启后清空，不包含崩溃转储或完整调用栈。导出文件由普通权限卡片写入。开发机运行 tests/Hardware.ps1 可验证诊断回环、脱敏与过期处理，tests/Smoke.ps1 验证菜单与基础报告。
