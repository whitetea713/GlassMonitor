using System;
using System.Windows;
using System.Threading;

namespace GlassMonitor
{
    internal partial class Glass : Window
    {
        [STAThread]
        static void Main(string[] args)
        {
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
            bool first, migrate = false;
            using (var instance = new Mutex(false, @"Local\GlassMonitor.Basic.v1", out first))
            {
                if (!first) return;
                var app = new Application();
                var card = new Glass();
                if (Installed && Array.IndexOf(args, "--enable") >= 0)
                    card.Loaded += delegate { card.Dispatcher.BeginInvoke(new Action(card.GuideSensors)); };
                app.Run(card);
                migrate = card.SwitchToInstalled;
            }
            if (migrate)
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(InstalledApp, "--enable")
                        { UseShellExecute = false, WorkingDirectory = System.IO.Path.GetDirectoryName(InstalledApp) });
                }
                catch (Exception e) { LocalizedDialog.Show(UiLanguage.Error(UiLanguage.Text("请从开始菜单打开 Glass Monitor。", "Open Glass Monitor from Start."), e)); }
            }
        }
    }
}
