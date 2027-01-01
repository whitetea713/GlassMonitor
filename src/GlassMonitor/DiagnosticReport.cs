using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace GlassMonitor
{
    internal partial class Glass
    {
        bool exporting;

        static string Number(double n)
        {
            return double.IsNaN(n) || double.IsInfinity(n) ? "N/A" : n.ToString("0.####", CultureInfo.InvariantCulture);
        }

        // Extract model families only. Never export a registry value or adapter ID verbatim.
        internal static string Model(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 256) return "unknown";
            var m = Regex.Match(value,
                @"\b(?:Core(?:\(TM\))? (?:Ultra )?[3579][ -]\d{3,5}[A-Z]{0,3}|i[3579]-\d{4,5}[A-Z]{0,3}|Ryzen(?: AI)? [3579] (?:HX )?\d{3,5}[A-Z0-9]{0,4}|(?:RTX|GTX|RX|Arc) [AB]?\d{3,5}(?: Ti| XT| SUPER)?(?: Laptop)?|(?:Iris|UHD|Radeon) Graphics)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return m.Success ? m.Value : "unknown";
        }

        static void AddReading(StringBuilder text, string key, Reading reading, DateTime now)
        {
            var r = reading.At(now);
            text.AppendLine(key + " " + r.Source + " " + Number(r.Value) + " " + r.Unit + " " + r.Status);
        }

        // v1 encodes the board source in the instance. Only stable role names
        // and numeric slots are printed, never hardware identifiers.
        static string BoardSource(int origin)
        {
            switch (origin)
            {
                case 0: return "Board.Library";
                case 1: return "Board.Shared";
                case 2: return "Board.Vendor";
                default: return "unknown";
            }
        }

        void DescribeFanDisplay(StringBuilder b)
        {
            b.AppendLine("[Fan display] visible=" + state.Fans.Count);
            b.AppendLine(UiLanguage.Text("接口返回风扇数量 0 只表示未枚举到。0 rpm 表示该通道报告零转速。独显和整机风扇可能来自不同接口。",
                "A fan count of 0 means none were reported. A 0 rpm reading belongs to a channel. System fans may use a separate interface."));
            foreach (var fan in state.Fans)
                b.AppendLine(fan.name + " " + Number(fan.speed) + " rpm" +
                    (fan == state.GpuFan ? " | NVML group" : " | SensorHost") +
                    (double.IsNaN(fan.speed) ? " | temporarily unavailable" : ""));
            if (state.HidingNvmlFan)
                b.AppendLine("NVML group hidden: possible overlap with system fan channels");
            if (state.DisplayedFanFrame == null) return;
            foreach (var item in state.DisplayedFanFrame.Entries)
            {
                if (item.Metric != Metric.FanSpeed) continue;
                int slot = BoardSlots.Header(item.Instance);
                if (item.Reading.Valid && state.HidingNumberedFan(item.Instance))
                    b.AppendLine(BoardSlots.Label(slot) + " " + Number(item.Reading.Value) + " rpm | " +
                        BoardSource(item.Instance / BoardSlots.Stride) +
                        " | hidden: named desktop headers preferred (possible overlap)");
                if (BoardSlots.IsPump(slot) && item.Reading.Valid && item.Reading.Value == 0 && !state.PumpActive(slot))
                    b.AppendLine(BoardSlots.Label(slot) + " 0 rpm | " + BoardSource(item.Instance / BoardSlots.Stride) +
                        " | hidden: unconfirmed pump header");
            }
        }

        static string SampleTime(DateTime utc)
        {
            return utc == default(DateTime) ? "-" : utc.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
        }

        void AppendHistory(StringBuilder b, DateTime now)
        {
            b.AppendLine("[Widget history 60s] UTC");
            b.AppendLine(UiLanguage.Text(
                "相同 HostUTC 表示同一帧。温度是瞬时值，功耗为区间均值。增强历史中 Now 是当前封装热限制，Margin_C 是封装温度余量，Sticky 可能早于本窗口，? 表示未知。样本数不等于秒数。",
                "Repeated HostUTC means the same sample. Power is an interval average. Temperature and GPU sample times can differ."));
            b.AppendLine(UiLanguage.Text(
                "Vsrc=13 表示本轮 Intel 有效逐核电压码中的最高值，仅供参考，不代表实测 Vcore。CodeMin/Max 为本轮电压码范围。",
                "Vsrc=13 is the highest fresh Intel per-core voltage code in the sample, not measured Vcore. CodeMin/Max give the range."));
            b.AppendLine("NVML_RPM is the driver estimate. Board_RPM uses role@sourceSlot=RPM before display filtering. - means unavailable.");
            b.AppendLine("UTC CPU_pct GHz HostUTC CPU_C CPU_W GPU State GPU_pct NVML_UTC GPU_C GPU_W NVML_RPM Board_RPM");
            foreach (var p in state.History(now))
            {
                b.Append(SampleTime(p.Utc)).Append(' ').Append(Number(p.Load)).Append(' ').Append(Number(p.GHz))
                    .Append(' ').Append(SampleTime(p.SensorUtc)).Append(' ').Append(Number(p.CpuC)).Append(' ').Append(Number(p.CpuW))
                    .Append(p.HasGpu ? p.Integrated ? " iGPU " : " dGPU " : " - ").Append(p.Activity)
                    .Append(' ').Append(Number(p.GpuLoad)).Append(' ').Append(SampleTime(p.NvmlUtc))
                    .Append(' ').Append(Number(p.GpuC)).Append(' ').Append(Number(p.GpuW)).Append(' ').Append(Number(p.NvmlRpm));
                bool hasFan = false;
                if (p.Board != null)
                    foreach (var e in p.Board.Entries)
                    {
                        if (e.Metric != Metric.FanSpeed || e.Reading.Source != Source.SensorHost ||
                            e.Reading.Unit != Unit.Rpm || !e.Reading.At(p.Utc).Valid ||
                            e.Reading.Value < 0 || e.Reading.Value >= 30000) continue;
                        int slot = BoardSlots.Header(e.Instance);
                        if (slot == 0) continue;
                        b.Append(hasFan ? ',' : ' ').Append(BoardSlots.Label(slot)).Append('@')
                            .Append(e.Instance).Append('=').Append(Number(e.Reading.Value));
                        hasFan = true;
                    }
                if (!hasFan) b.Append(" -");
                b.AppendLine();
            }
        }

        // Copy UI-owned state on the dispatcher. No hardware refresh or adapter enumeration.
        string WidgetSnapshot()
        {
            var b = new StringBuilder();
            var now = DateTime.UtcNow;
            var assembly = typeof(Glass).Assembly;
            var product = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
            b.AppendLine("Glass Monitor " + (product == null ? "" : product.InformationalVersion + " ") +
                "(" + assembly.GetName().Version + ") | " +
                now.ToString("u", CultureInfo.InvariantCulture));
            b.AppendLine(UiLanguage.Text("仅供本地排查，分享前请检查内容。未列出的名称已隐藏。",
                "Local diagnostics. Review before sharing. Unlisted names are hidden."));
            b.AppendLine("[Widget] " + (Installed ? "installed" : "portable") +
                " | Enhanced=" + (enhanced == null ? "off" : link.ToString()));
            b.AppendLine("CPU threads=" + logicalCount + " load=" + (state.Cpu[59] < 0 ? "N/A" : Number(state.Cpu[59])) +
                "% GHz=" + Number(state.CpuGHz) + " Celsius=" + F(state.CpuTemperature, "0") + " Watts=" + F(state.CpuPower, "0") +
                (state.CpuVoltageReference ? " Vcore=N/A IntelCodeMax_V=" : " Vcore=") + Number(state.CpuVoltage));
            b.AppendLine("RAM GiB=" + Number(state.Ram) + "/" + Number(state.RamMax));
            b.AppendLine("GPU selection=" + (chosen.Length == 0 ? "automatic" : "manual") +
                " desktopEligible=" + profile.Desktop + " economy=" + profile.Economy + " mobile=" + profile.Mobile +
                " mobileAcEligible=" + profile.MobileAc);
            foreach (var device in devices)
                b.AppendLine((device == current ? "* " : "  ") + Model(device.card.Name) +
                    " vendor=" + (device.card.Vendor == 1 ? "NVIDIA" : device.card.Vendor == 2 ? "AMD" :
                    device.card.Vendor == 3 ? "Intel" : "other") + " " + CardMode(device) + " " + CardStatus(device) +
                    " power=" + (device.power == 0 ? "unknown" : "D" + (device.power - 1)) +
                    " display=" + device.Activity);
            if (current == null) b.AppendLine("GPU: no adapter selected");
            else
            {
                AddReading(b, "GPU load", current.Usage, now);
                AddReading(b, "GPU memory", current.Used, now);
                b.AppendLine("GPU voltage=" + Number(state.GpuVoltage) + " V");
                if (profile.Mobile && !current.card.Integrated)
                    b.AppendLine("Mobile NVML: externalWork=" + current.ExternalWork +
                        " confirmed=" + current.MobileConfirmed + " | GPU voltage disabled on mobile");
                var d = current.details;
                if (current.asleep) b.AppendLine("NVML skipped: adapter sleeping");
                else if (d == null) b.AppendLine("NVML skipped: " + (current.NvmlSkip ?? "no sample"));
                else
                {
                    AddReading(b, "clock", d.Clock, now);
                    AddReading(b, "temperature", d.Temperature, now);
                    AddReading(b, "power", d.Power, now);
                    b.AppendLine("NVML result codes clock=" + d.ClockCode + " temperature=" + d.TemperatureCode +
                        " power=" + d.PowerCode);
                    b.AppendLine("NVML fan sample UTC " + d.Fan.TimestampUtc.ToString("u", CultureInfo.InvariantCulture) +
                        " | driver expected speed, not a tachometer reading");
                    d.AppendFanDiagnostics(b);
                    AddReading(b, "fan mean", d.Fan, now);
                }
            }
            DescribeFanDisplay(b);
            AppendHistory(b, now);
            b.AppendLine("[Widget events UTC]\r\n" + Diagnostics.Events());
            return b.ToString();
        }

        static string BuildReport(string widget, bool enabled, bool zh)
        {
            var b = new StringBuilder(widget);
            b.AppendLine("[Environment]");
            try
            {
                const string machine = @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\";
                var cpuName = Registry.GetValue(machine + @"CentralProcessor\0", "ProcessorNameString", null) as string;
                b.AppendLine("CPU model=" + Model(cpuName));
                var vendor = Registry.GetValue(machine + "BIOS", "SystemManufacturer", null) as string;
                var known = new[] { "ASUS", "ASUSTeK COMPUTER INC.", "Dell Inc.", "LENOVO", "HP", "Acer",
                    "Micro-Star International Co., Ltd.", "Gigabyte Technology Co., Ltd.", "Microsoft Corporation" };
                b.AppendLine("System vendor=" + (Array.Find(known, v => string.Equals(v, vendor, StringComparison.OrdinalIgnoreCase)) ?? "unknown"));
                // Extract a platform family, never a full OEM asset tag or serial-like suffix.
                foreach (string field in new[] { "SystemProductName", "BaseBoardProduct" })
                {
                    string product = Registry.GetValue(machine + "BIOS", field, null) as string;
                    var family = Regex.Matches(product != null && product.Length <= 128 ? product : "",
                        @"\b(?:[ABXZH]\d{3}(?:E|M|I)?(?:-[A-Z])?|[A-Z]{1,2}\d{3}[A-Z]{1,3}|(?:ThinkPad|Legion|Pavilion|Inspiron|Vivobook|Zenbook|Notebook|Laptop|ROG|TUF|Predator|Nitro|Surface))\b",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    b.Append(field + " family=");
                    if (family.Count == 0) b.Append("unknown");
                    for (int i = 0; i < Math.Min(3, family.Count); i++)
                        b.Append((i == 0 ? "" : " ") + family[i].Value);
                    b.AppendLine();
                }
                var build = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", null);
                int version;
                if (int.TryParse(build as string, out version)) b.AppendLine("Windows build=" + version);
            }
            catch (Exception ex) { b.AppendLine("System metadata unavailable " + ex.HResult.ToString("X8")); }
            try { b.AppendLine(DriverSummary()); }
            catch (Exception ex) { b.AppendLine("Driver status unavailable 0x" + UiLanguage.ErrorCode(ex).ToString("X8")); }
            b.AppendLine("[SensorHost]");
            bool ready = false;
            try
            {
                if (enabled)
                {
                    var frame = new SensorReader().CollectLive();
                    ready = frame.State == LinkState.Ready;
                    b.AppendLine("Live channel=" + frame.State);
                    if (frame.Entries.Length > 0)
                        b.AppendLine("Sample age ms=" + Number((DateTime.UtcNow - frame.Entries[0].Reading.TimestampUtc).TotalMilliseconds));
                    foreach (var item in frame.Entries)
                    {
                        string key = item.Metric.ToString();
                        if (item.Metric == Metric.FanSpeed)
                        {
                            int slot = BoardSlots.Header(item.Instance);
                            key += slot == 0 ? " unsupported header" :
                                " " + BoardSlots.Label(slot) + " " + BoardSource(item.Instance / BoardSlots.Stride) + " slot=" + slot;
                        }
                        if (item.Metric == Metric.CpuVoltage)
                        {
                            int origin = item.Instance - BoardSlots.Vcore;
                            var cpu = Array.Find(CpuSource.Known, c => c.Metric == item.Metric && c.Id == item.Instance);
                            key += cpu != null ? " " + cpu.Name :
                                origin >= 0 && origin <= 2 ? " Vcore " + BoardSource(origin) : " unknown source";
                        }
                        AddReading(b, key, item.Reading, DateTime.UtcNow);
                    }
                    if (!ready)
                        b.AppendLine(zh ? "增强通道未就绪，无法据此判断风扇是否存在。" :
                            "Host channel not ready. Fan availability is unknown.");
                    else if (!Array.Exists(frame.Entries, e => e.Metric == Metric.FanSpeed && e.Reading.Valid))
                        b.AppendLine("Board fans: no valid RPM in live frame. Check next-sample diagnostics.");
                    if (frame.State == LinkState.Ready)
                        foreach (Metric metric in new[] { Metric.CpuTemperature, Metric.CpuPower, Metric.CpuVoltage })
                        {
                            int valid = 0;
                            foreach (var item in frame.Entries)
                                if (item.Metric == metric && item.Reading.Valid) valid++;
                            if (valid > 1) b.AppendLine(metric + " multiple sources: ambiguous");
                        }
                }
            }
            catch (Exception ex) { b.AppendLine("Live channel unavailable 0x" + UiLanguage.ErrorCode(ex).ToString("X8")); }
            // A failed version or task probe must never prevent a raw diagnostic request.
            var host = HostDiagnostics.ReadVersion(HostInstallation.Image, b, zh);
            if (enabled)
            {
                HostDiagnostics.TaskResult(b, zh);
                if (!ready) HostDiagnostics.IntegrityHistory(b, zh);
            }
            try
            {
                if (!enabled) b.AppendLine(zh ? "增强采集关闭，未请求原始数据。" : "Enhanced Sensors off. No raw data requested.");
                else if (host != null && host < new Version(0, 4, 5, 0))
                    b.AppendLine(zh ? "旧版采集器不支持原始诊断，请更新增强组件。" : "Older host. Update Enhanced Sensors for raw data.");
                else
                {
                    string data;
                    using (var channel = new DiagnosticChannel(new SensorChannel(Guid.Empty))) data = channel.Request();
                    if (data == null) b.AppendLine(zh ? "采集器未在 4 秒内响应，可能离线、繁忙或不支持诊断。" :
                        "No response within 4 s. Host offline, busy or unsupported.");
                    else
                    {
                        b.AppendLine(zh ? "下一轮采样。来源 | 名称 | 原始值 | 筛选结果。candidate 为候选，published 为已发布。" :
                            "Next sample. Source | name | raw value | filter. Candidates may not be published.");
                        if (!data.StartsWith("[Fan diagnostics v2]", StringComparison.Ordinal))
                            b.AppendLine(zh ? "采集器未提供新版风扇诊断。请运行新版安装程序并同意更新增强采集器。" :
                                "No detailed fan diagnostics from this host. Run the new installer and accept the host update.");
                        else b.AppendLine(zh ? "diagnostic only 仅供诊断，not mapped 为用途未确认，raw 为单位未确认。未提供读数不代表没有风扇。" :
                            "Diagnostic-only values stay off the widget. Not mapped means no confirmed role. Raw means unit unknown.");
                        if (!data.Contains("[SensorHost history 60s]"))
                            b.AppendLine(zh ? "未收到增强历史，需使用 0.5.3 或更新的采集器。热限制状态未知。" :
                                "No host history. SensorHost 0.5.3 or later is required. Thermal status unknown.");
                        b.Append(data);
                    }
                }
            }
            catch (Exception ex) { b.AppendLine("Host diagnostics unavailable HRESULT=0x" + ex.HResult.ToString("X8")); }
            return b.ToString();
        }

        async void ExportDiagnostics()
        {
            if (exporting || !IsLoaded) return;
            exporting = true;
            try
            {
                var save = new SaveFileDialog {
                    Title = UiLanguage.Text("保存诊断报告（仅本地，分享前请检查）", "Save Diagnostics (local only, review before sharing)"),
                    FileName = "GlassMonitor-Diagnostics-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture),
                    Filter = UiLanguage.Text("文本文件 (*.txt)|*.txt", "Text file (*.txt)|*.txt"),
                    DefaultExt = ".txt", AddExtension = true, OverwritePrompt = true
                };
                if (save.ShowDialog(this) != true) return;
                string path = save.FileName;
                if (!string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                string snapshot = WidgetSnapshot();
                bool enabled = enhanced != null, zh = UiLanguage.IsChinese;
                await Task.Run(delegate { File.WriteAllText(path, BuildReport(snapshot, enabled, zh), Encoding.UTF8); });
                if (IsLoaded) LocalizedDialog.Show(UiLanguage.Text("诊断报告已保存。分享前请检查内容。", "Report saved. Review it before sharing."));
            }
            catch (Exception ex)
            {
                Diagnostics.Fault("export", ex);
                if (IsLoaded) LocalizedDialog.Show(UiLanguage.Text("无法导出诊断报告。请选择可写入的 .txt 文件。", "Could not export diagnostics. Choose a writable .txt file."));
            }
            finally { exporting = false; }
        }
    }
}
