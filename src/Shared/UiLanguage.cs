using System;
using System.Globalization;
using System.IO;

namespace GlassMonitor
{
    // Only the client and setup link this file. Never change the numeric culture.
    internal static class UiLanguage
    {
        public const string SystemDefault = "system", Chinese = "zh-Hans", English = "en";
        public const string Suffix = ".language";
        public static string Preference { get; private set; }
        public static bool IsChinese { get; private set; }

        static UiLanguage() { Select(SystemDefault); }

        internal static bool UsesChinese(string preference, CultureInfo display)
        {
            if (preference == Chinese) return true;
            if (preference == English) return false;
            for (var c = display; c.Name.Length != 0; c = c.Parent)
                if (c.Name == "zh-Hans" || c.Name == "zh-CHS" || c.Name == "zh-CN" || c.Name == "zh-SG")
                    return true;
            return false;
        }

        public static void Select(string value)
        {
            Preference = value == English || value == Chinese ? value : SystemDefault;
            IsChinese = UsesChinese(Preference, CultureInfo.CurrentUICulture);
        }

        public static string SettingsDirectory()
        {
            string app = AppDomain.CurrentDomain.BaseDirectory;
            if (File.Exists(Path.Combine(app, "portable.flag"))) return app;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GlassMonitor");
        }

        public static void Load(string settingsFile)
        {
            string value = null;
            try
            {
                var file = new FileInfo(settingsFile + Suffix);
                if (file.Exists && file.Length <= 32)
                    using (var reader = file.OpenText())
                        value = reader.ReadLine();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Select(value);
        }

        public static string Text(string zh, string en) { return IsChinese ? zh : en; }
        public static string Sleeping { get { return Text("休眠", "Sleeping"); } }
        public static string Sensors { get { return Text("增强采集", "Enhanced Sensors"); } }

        public static int ErrorCode(Exception e)
        {
            var win32 = e as System.ComponentModel.Win32Exception;
            if (win32 != null && win32.NativeErrorCode > 0 && win32.NativeErrorCode <= 65535)
                return unchecked((int)0x80070000) | win32.NativeErrorCode;
            return win32 != null && win32.NativeErrorCode < 0 ? win32.NativeErrorCode : e.HResult;
        }

        public static string Error(string context, Exception e)
        {
            return context + "\n\n" + Text("错误代码", "Error code") + " 0x" + ErrorCode(e).ToString("X8");
        }
    }
}
