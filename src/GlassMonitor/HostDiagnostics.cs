using System;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace GlassMonitor
{
    // Optional, read-only probes. Never copy paths, account names or event messages to the report.
    internal static class HostDiagnostics
    {
        static int Normalize(int code)
        {
            return code > 0 && code <= 0xffff ? unchecked((int)0x80070000) | code : code;
        }

        internal static bool IsPolicyBlock(int code)
        {
            code = Normalize(code);
            return code == unchecked((int)0x800711C7) || code == unchecked((int)0x800704EC);
        }

        internal static bool IsSignatureError(int code)
        {
            return code == unchecked((int)0xC0000428) || Normalize(code) == unchecked((int)0x80070241);
        }

        internal static string OfflineLabel(int code, bool zh)
        {
            if (IsPolicyBlock(code)) return zh ? "策略拦截 · Shift+右键" : "Policy block · Shift+right-click";
            if (IsSignatureError(code)) return zh ? "签名异常 · Shift+右键" : "Signature issue · Shift+right-click";
            if (Normalize(code) == unchecked((int)0x80070005))
                return zh ? "拒绝访问 · Shift+右键" : "Access denied · Shift+right-click";
            return zh ? "离线 · Shift+右键诊断" : "Offline · Shift+right-click";
        }

        static string Detail(int code, bool zh)
        {
            string hex = "0x" + code.ToString("X8");
            if (IsPolicyBlock(code)) return hex + (zh ? " Windows 策略阻止了此操作。" : " Windows policy blocked this operation.");
            if (IsSignatureError(code)) return hex + (zh ? " Windows 无法验证文件签名。" : " Windows could not verify the file signature.");
            return hex;
        }

        internal static Version ReadVersion(string path, StringBuilder report, bool zh)
        {
            try
            {
                // Read the version resource only. Loading assembly metadata may itself trigger a policy check.
                var info = FileVersionInfo.GetVersionInfo(path);
                var version = new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
                if (version == new Version(0, 0, 0, 0)) report.AppendLine("Installed=version unavailable");
                else
                {
                    report.AppendLine("Installed=" + version);
                    return version;
                }
            }
            catch (FileNotFoundException) { report.AppendLine("Installed=not detected"); }
            catch (Exception e) { report.AppendLine("Installed=version unavailable " + Detail(UiLanguage.ErrorCode(e), zh)); }
            return null;
        }

        // Only a verified task's last result is relevant. A failed query says nothing about execution.
        internal static int TaskResult(StringBuilder report, bool zh)
        {
            try
            {
                dynamic task = HostInstallation.Scheduler().GetFolder("\\").GetTask(HostInstallation.Name);
                if (!HostInstallation.MatchesDefinition(task.Definition))
                {
                    if (report != null) report.AppendLine("Task=definition mismatch");
                    return 0;
                }
                int state = (int)task.State;
                int result = (int)task.LastTaskResult;
                if (report != null)
                    report.AppendLine("Task=" + (state == 1 ? "disabled" : state == 2 ? "queued" :
                        state == 3 ? "ready" : state == 4 ? "running" : "unknown") +
                        " LastTaskResult=" + Detail(result, zh));
                return state == 3 ? result : 0;
            }
            catch (Exception e)
            {
                if (report != null) report.AppendLine("Task query unavailable " + Detail(UiLanguage.ErrorCode(e), zh));
                return 0;
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern uint QueryDosDevice(string drive, StringBuilder buffer, int size);

        // Export only. The matching event is historical evidence, not proof of the current failure.
        internal static void IntegrityHistory(StringBuilder report, bool zh)
        {
            report.Append("CodeIntegrity (SensorHost, 24h, max 128): ");
            try
            {
                string image = HostInstallation.Image;
                var buffer = new StringBuilder(1024);
                string devicePath = QueryDosDevice(image.Substring(0, 2), buffer, buffer.Capacity) == 0
                    ? null : buffer.ToString() + image.Substring(2);
                var query = new EventLogQuery("Microsoft-Windows-CodeIntegrity/Operational", PathType.LogName,
                    "*[System[(EventID=3077 or EventID=3033) and TimeCreated[timediff(@SystemTime) <= 86400000]]]")
                    { ReverseDirection = true };
                using (var reader = new EventLogReader(query) { BatchSize = 16 })
                using (var fields = new EventLogPropertySelector(new[] {
                    "Event/EventData/Data[@Name='File Name']", "Event/EventData/Data[@Name='FileNameBuffer']" }))
                {
                    for (int i = 0; i < 128; i++)
                    using (var record = (EventLogRecord)reader.ReadEvent(TimeSpan.FromMilliseconds(100)))
                    {
                        if (record == null) break;
                        foreach (var value in record.GetPropertyValues(fields))
                        {
                            var file = value as string;
                            if (file == null || (!file.Equals(image, StringComparison.OrdinalIgnoreCase) &&
                                !file.Equals(devicePath, StringComparison.OrdinalIgnoreCase))) continue;
                            var when = record.TimeCreated;
                            report.AppendLine(record.Id + (when.HasValue ? " " +
                                when.Value.ToUniversalTime().ToString("u", CultureInfo.InvariantCulture) : "") +
                                (record.Id == 3077 ? (zh ? " 历史策略拦截" : " Previous policy block") :
                                (zh ? " 历史签名异常" : " Previous signing issue")));
                            return;
                        }
                    }
                }
                report.AppendLine(zh ? "未找到匹配记录，不能排除拦截。" : "No match. A block is still possible.");
            }
            catch (Exception e) { report.AppendLine("unavailable 0x" + UiLanguage.ErrorCode(e).ToString("X8")); }
        }
    }
}
