using System;
using System.Windows;
using System.Threading;

namespace GlassMonitor
{
    internal partial class Glass : Window
    {
        [STAThread]
        static void Main()
        {
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
            bool first;
            using (var instance = new Mutex(false, @"Local\GlassMonitor.Basic.v1", out first))
            {
                if (first)
                    new Application().Run(new Glass());
            }
        }
    }
}
