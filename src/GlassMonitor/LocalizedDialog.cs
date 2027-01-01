using System.Drawing;
using System.Windows.Forms;

namespace GlassMonitor
{
    // Native message-box buttons follow Windows, even after a manual language change.
    internal static class LocalizedDialog
    {
        // Use the native icon of the client or EnhancedSetup hosting this dialog.
        internal static Icon AppIcon()
        {
            try { return Icon.ExtractAssociatedIcon(typeof(LocalizedDialog).Assembly.Location); }
            catch (System.Exception) { return null; } // A portable network path may not support extraction.
        }

        public static bool Show(string text, string title = "Glass Monitor", bool confirm = false, bool showInTaskbar = false)
        {
            using (var icon = AppIcon())
            using (var form = new Form())
            {
                form.Icon = icon;
                form.Text = title;
                form.Font = SystemFonts.MessageBoxFont;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.MinimizeBox = form.MaximizeBox = false;
                form.ShowInTaskbar = showInTaskbar;
                form.AutoSize = true;
                form.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(14) };
                layout.Controls.Add(new Label { AutoSize = true, UseMnemonic = false, Text = text,
                    MaximumSize = new Size(form.Font.Height * 26, 0), Margin = new Padding(5, 6, 5, 17) });
                var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, WrapContents = false };
                var ok = new Button { AutoSize = true, Text = confirm ? UiLanguage.Text("是", "Yes") : UiLanguage.Text("确定", "OK"),
                    DialogResult = confirm ? DialogResult.Yes : DialogResult.OK };
                buttons.Controls.Add(ok);
                if (confirm)
                {
                    var no = new Button { AutoSize = true, Text = UiLanguage.Text("否", "No"), DialogResult = DialogResult.No };
                    buttons.Controls.Add(no);
                    form.AcceptButton = no;
                    form.CancelButton = no;
                }
                else form.AcceptButton = form.CancelButton = ok;
                layout.Controls.Add(buttons);
                form.Controls.Add(layout);
                form.ActiveControl = (Button)form.AcceptButton;
                return form.ShowDialog() == DialogResult.Yes;
            }
        }
    }
}
