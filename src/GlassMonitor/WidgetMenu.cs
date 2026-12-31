using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace GlassMonitor
{
    internal partial class Glass : Window
    {
        string headerKey, deviceKey;

        static string CardName(Frame[] cards, Frame frame)
        {
            string name = frame.card.Name;
            string prefix = Array.FindAll(cards, f => f.card.Name == name).Length > 1 ?
                "#" + (Array.IndexOf(cards, frame) + 1) + " " : "";
            return prefix + name.Replace("NVIDIA GeForce ", "").Replace("Intel(R) ", "Intel ").Replace("AMD Radeon ", "Radeon ");
        }

        static string CardStatus(Frame f)
        {
            return f.asleep ? UiLanguage.Sleeping : f.power == 1 ? UiLanguage.Text("运行", "Active") : UiLanguage.Text("状态未知", "Unknown");
        }

        // ContextMenu items can activate on right-button release. Filter before
        // WPF toggles IsChecked or raises Click, including items in a child popup.
        static void FilterMenuButton(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.ChangedButton != System.Windows.Input.MouseButton.Left)
                e.Handled = true;
        }

        static void BindMenuButtons(MenuItem item)
        {
            item.PreviewMouseDown += FilterMenuButton;
            item.PreviewMouseUp += FilterMenuButton;
        }

        void AddChoice(MenuItem parent, string id, string name, bool automatic)
        {
            var lines = new StackPanel();
            lines.Children.Add(new TextBlock { Text = name, FontSize = 11.7,
                FontWeight = automatic ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis });
            if (!automatic)
                lines.Children.Add(new TextBlock { FontSize = 10, Foreground = B(label) });
            var choice = new MenuItem { Header = lines, Tag = automatic ? "automatic" : "adapter",
                CommandParameter = id, StaysOpenOnClick = true };
            BindMenuButtons(choice);
            choice.Click += delegate
            {
                if (id.Length != 0 && !Array.Exists(devices, f => string.Equals(f.card.Id, id, StringComparison.OrdinalIgnoreCase)))
                    return;
                if (!string.Equals(chosen, id, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        // A LUID-only identity can be reassigned after a restart.
                        WriteSetting(DeviceFile, id.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase) < 0 ? id : "");
                    }
                    catch (Exception e) { LocalizedDialog.Show(UiLanguage.Error(UiLanguage.Text("无法保存显卡选择。", "Could not save the GPU selection."), e)); return; }
                    chosen = id;
                    skipPoll = false;
                    SelectCard(true);
                    PollAdapters();
                }
                parent.IsSubmenuOpen = false;
                GpuHeader();
            };
            parent.Items.Add(choice);
        }

        void GpuHeader()
        {
            if (controls == null) return;
            var item = Option(4);
            bool available = devices.Length > 0;
            item.Visibility = available || chosen.Length != 0 ? Visibility.Visible : Visibility.Collapsed;
            string list = string.Join("|", Array.ConvertAll(devices, f => f.card.Id + ":" + f.card.Name));
            string key = list + "|" + chosen + "|" + (current == null ? "" : current.card.Id) +
                "|" + string.Join(",", Array.ConvertAll(devices, f => f.power.ToString()));
            if (headerKey == key) return;
            headerKey = key;
            if (deviceKey != list)
            {
                item.IsSubmenuOpen = false;
                item.Items.Clear();
                AddChoice(item, "", UiLanguage.Text("自动选择", "Automatic"), true);
                if (available) item.Items.Add(new Separator());
                foreach (var frame in devices) AddChoice(item, frame.card.Id, CardName(devices, frame), false);
                deviceKey = list;
            }
            var check = Geometry.Parse("M3,9 L7,13 L15,5");
            bool missing = chosen.Length != 0;
            foreach (object entry in item.Items)
            {
                var choice = entry as MenuItem;
                if (choice == null) continue;
                string id = (string)choice.CommandParameter;
                bool selected = string.Equals(chosen, id, StringComparison.OrdinalIgnoreCase);
                choice.Icon = selected ? check : null;
                if (selected) missing = false;
                if (id.Length == 0) continue;
                var frame = Array.Find(devices, f => f.card.Id == id);
                var lines = (StackPanel)choice.Header;
                ((TextBlock)lines.Children[1]).Text = frame.Mode + " · " + CardStatus(frame);
            }
            var header = new StackPanel();
            string mode = missing ? UiLanguage.Text("临时自动", "Fallback") : chosen.Length == 0 || current == null ? UiLanguage.Text("自动", "Auto") : current.Mode;
            header.Children.Add(new TextBlock { Text = "GPU  " + mode + (current == null ? "" : " · " + CardStatus(current)), FontSize = 11.4 });
            header.Children.Add(new TextBlock { Text = current == null ? UiLanguage.Text("设备已断开", "Device disconnected") : CardName(devices, current),
                FontSize = 9.6, Foreground = B(label), TextTrimming = TextTrimming.CharacterEllipsis });
            item.Header = header;
        }

        const string MenuDesign = @"<ContextMenu xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
 xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml""
 FontFamily=""Microsoft YaHei UI"" FontSize=""12.5"" Foreground=""#F6F9FD""
 HasDropShadow=""False"" SnapsToDevicePixels=""True"" UseLayoutRounding=""True""
 Width=""206"" FocusVisualStyle=""{x:Null}"" TextOptions.TextFormattingMode=""Ideal"">
 <ContextMenu.Template>
  <ControlTemplate TargetType=""ContextMenu"">
   <Grid Background=""Transparent"">
    <Border CornerRadius=""15"" Margin=""9,7,9,11"" Background=""#80070D17"">
     <Border.Effect><DropShadowEffect BlurRadius=""14"" ShadowDepth=""3"" Opacity=""0.38"" Color=""#040810""/></Border.Effect>
    </Border>
    <Border CornerRadius=""15"" Margin=""9,7,9,11"" BorderThickness=""0.8"" Padding=""5"">
     <Border.BorderBrush>
      <LinearGradientBrush StartPoint=""0,0"" EndPoint=""0.35,1""><GradientStop Offset=""0"" Color=""#60FFFFFF""/><GradientStop Offset=""1"" Color=""#1FFFFFFF""/></LinearGradientBrush>
     </Border.BorderBrush>
     <Border.Background>
      <LinearGradientBrush StartPoint=""0,0"" EndPoint="".55,1""><GradientStop Offset=""0"" Color=""#B9324355""/><GradientStop Offset=""1"" Color=""#BE161F2C""/></LinearGradientBrush>
     </Border.Background>
     <ItemsPresenter/>
    </Border>
   </Grid>
  </ControlTemplate>
 </ContextMenu.Template>
 <ContextMenu.Resources>
  <Style TargetType=""Separator"" x:Key=""{x:Static MenuItem.SeparatorStyleKey}"">
   <Setter Property=""Template""><Setter.Value><ControlTemplate TargetType=""Separator"">
    <Border Height=""0.8"" Margin=""9,4"" Background=""#23E8F1FC""/>
   </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType=""MenuItem"">
   <Setter Property=""Foreground"" Value=""#F1F5FB""/>
   <Setter Property=""FocusVisualStyle"" Value=""{x:Null}""/>
   <Setter Property=""Template"">
    <Setter.Value>
     <ControlTemplate TargetType=""MenuItem"">
      <Border x:Name=""tile"" Background=""Transparent"" CornerRadius=""9"" Height=""33"" Padding=""9,0"">
       <Grid>
        <Grid.ColumnDefinitions><ColumnDefinition Width=""27""/><ColumnDefinition/><ColumnDefinition Width=""28""/></Grid.ColumnDefinitions>
        <Path x:Name=""sigil"" Data=""{Binding Icon,RelativeSource={RelativeSource TemplatedParent}}"" Stroke=""#CBD8E6"" StrokeThickness=""1.35"" StrokeLineJoin=""Round"" StrokeStartLineCap=""Round"" StrokeEndLineCap=""Round"" Width=""18"" Height=""18"" VerticalAlignment=""Center"" HorizontalAlignment=""Left""/>
        <ContentPresenter x:Name=""caption"" ContentSource=""Header"" Grid.Column=""1"" VerticalAlignment=""Center"" RecognizesAccessKey=""True""/>
        <Path x:Name=""chevron"" Grid.Column=""2"" Stroke=""#C9E1EF"" StrokeThickness=""1.2"" Data=""M2 1 L7 6 L2 11"" HorizontalAlignment=""Center"" VerticalAlignment=""Center"" Visibility=""Collapsed""/>
        <Border x:Name=""track"" Grid.Column=""2"" CornerRadius=""8"" Width=""26"" Height=""15"" Background=""#4ABBC9DA"" Visibility=""Collapsed"">
         <Ellipse x:Name=""knob"" Height=""11"" Width=""11"" Margin=""2,0"" HorizontalAlignment=""Left"" Fill=""#F2FAFF""/>
        </Border>
        <Popup x:Name=""PART_Popup"" Grid.ColumnSpan=""3"" Placement=""Right"" HorizontalOffset=""-4""
               PlacementTarget=""{Binding ElementName=tile}"" IsOpen=""{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}""
               AllowsTransparency=""True"" PopupAnimation=""None"" Focusable=""False"">
         <Border CornerRadius=""14"" BorderThickness=""0.8"" BorderBrush=""#46DFEBFA"" MinWidth=""{DynamicResource SubmenuWidth}"" MaxWidth=""340""
                 Padding=""5"" TextElement.Foreground=""#F1F5FB"" SnapsToDevicePixels=""True"">
          <Border.Background>
           <LinearGradientBrush StartPoint=""0,0"" EndPoint="".5,1""><GradientStop Color=""#F5334456""/><GradientStop Offset=""1"" Color=""#FA18212F""/></LinearGradientBrush>
          </Border.Background>
          <ScrollViewer MaxHeight=""340"" VerticalScrollBarVisibility=""Auto"" HorizontalScrollBarVisibility=""Disabled"" CanContentScroll=""False"">
           <ItemsPresenter KeyboardNavigation.DirectionalNavigation=""Cycle""/>
          </ScrollViewer>
         </Border>
        </Popup>
       </Grid>
      </Border>
      <ControlTemplate.Triggers>
       <Trigger Property=""Tag"" Value=""language""><Setter TargetName=""chevron"" Property=""Visibility"" Value=""Visible""/></Trigger>
       <Trigger Property=""Tag"" Value=""device""><Setter TargetName=""chevron"" Property=""Visibility"" Value=""Visible""/><Setter TargetName=""tile"" Property=""Height"" Value=""39""/></Trigger>
       <Trigger Property=""Tag"" Value=""adapter""><Setter TargetName=""caption"" Property=""Grid.ColumnSpan"" Value=""2""/><Setter TargetName=""tile"" Property=""Height"" Value=""41""/></Trigger>
       <Trigger Property=""Tag"" Value=""automatic""><Setter Property=""Foreground"" Value=""#A6DFFF""/></Trigger>
       <Trigger Property=""Tag"" Value=""mode""><Setter TargetName=""tile"" Property=""Height"" Value=""39""/></Trigger>
       <Trigger Property=""IsCheckable"" Value=""True""><Setter TargetName=""track"" Property=""Visibility"" Value=""Visible""/></Trigger>
       <Trigger Property=""IsChecked"" Value=""True"">
        <Setter TargetName=""track"" Property=""Background"" Value=""#86D4FA""/>
        <Setter TargetName=""knob"" Property=""Fill"" Value=""#152A3C""/>
        <Setter TargetName=""knob"" Property=""HorizontalAlignment"" Value=""Right""/>
       </Trigger>
       <Trigger Property=""IsHighlighted"" Value=""True"">
        <Setter TargetName=""tile"" Property=""Background"" Value=""#337CCAFC""/>
        <Setter TargetName=""sigil"" Property=""Stroke"" Value=""#9DDEFF""/>
        <Setter Property=""Foreground"" Value=""White""/>
       </Trigger>
       <MultiTrigger><MultiTrigger.Conditions>
        <Condition Property=""Tag"" Value=""quit""/><Condition Property=""IsHighlighted"" Value=""True""/>
       </MultiTrigger.Conditions>
        <Setter TargetName=""tile"" Property=""Background"" Value=""#24FF867B""/>
        <Setter TargetName=""sigil"" Property=""Stroke"" Value=""#FFB0A5""/>
        <Setter Property=""Foreground"" Value=""#FFD4CE""/>
       </MultiTrigger>
      </ControlTemplate.Triggers>
     </ControlTemplate>
    </Setter.Value>
   </Setter>
  </Style>
 </ContextMenu.Resources>
 <MenuItem IsCheckable=""True"" StaysOpenOnClick=""True""/>
 <MenuItem Tag=""topmost"" IsCheckable=""True"" StaysOpenOnClick=""True""/>
 <Separator/>
 <MenuItem IsCheckable=""True"" StaysOpenOnClick=""True""/>
 <MenuItem Header=""GPU"" Tag=""device"" StaysOpenOnClick=""True""/>
 <MenuItem Tag=""mode"" IsCheckable=""True"" StaysOpenOnClick=""True""/>
 <MenuItem Tag=""language"" StaysOpenOnClick=""True""/>
 <MenuItem Tag=""diagnostics"" Visibility=""Collapsed""/>
 <Separator/>
 <MenuItem Tag=""quit""/>
</ContextMenu>";
        XY menuPoint, restPoint;
        Bounds menuArea;
        double menuScale;
        bool quiet;
        long closedAt;
        static XY MenuLocation(XY at, Bounds area, int w, int h, double scale)
        {
            int margin = (int)Math.Ceiling(8 * scale);
            int x = at.x - (int)Math.Round(6 * scale), y = at.y - (int)Math.Round(4 * scale);
            if (x + w > area.right - margin)
                x = at.x - w + (int)Math.Round(6 * scale);
            if (y + h > area.bottom - margin)
                y = at.y - h + (int)Math.Round(8 * scale);
            return new XY
            {
                x = Keep(x, area.left, area.right, w, margin),
                y = Keep(y, area.top, area.bottom, h, margin)
            };
        }

        void PositionMenu(XY at)
        {
            menuPoint = at;
            IntPtr mon = MonitorFromPoint(at, 2);
            menuArea = WorkBounds(mon);
            menuScale = MonitorScale(mon);
        }

        System.Windows.Controls.Primitives.CustomPopupPlacement[] PlacePopup(Size popup, Size target, Point offset)
        {
            // WPF custom placement already supplies device pixels.
            XY dest = MenuLocation(menuPoint, menuArea, (int)Math.Round(popup.Width), (int)Math.Round(popup.Height), menuScale);
            Point origin = PointToScreen(new Point(0, 0));
            return new[]
            {
                new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(dest.x - origin.X, dest.y - origin.Y), System.Windows.Controls.Primitives.PopupPrimaryAxis.None)
            };
        }

        void Dismiss()
        {
            if (!inMenu)
                return;
            HideBar();
            if (controls.IsOpen)
                controls.IsOpen = false;
        }

        void ResumeHover()
        {
            if (!quiet || inMenu)
                return;
            XY p;
            if (GetCursorPos(out p) && (Math.Abs(p.x - restPoint.x) > 3 || Math.Abs(p.y - restPoint.y) > 3))
            {
                quiet = false;
                Tone();
            }
        }

        bool inMenu;
        ContextMenu controls;
        Window menuLayer;
        Backdrop menuFrost;
        MenuItem Option(int n)
        {
            return (MenuItem)controls.Items[n];
        }

        static Geometry Padlock(bool closed)
        {
            return Geometry.Parse("M5,8 H13 Q15,8 15,10 V14 Q15,16 13,16 H5 Q3,16 3,14 V10 Q3,8 5,8 M9,11 V13 " + (closed ? "M5.5,8 V5.5 A3.5,3.5 0 0 1 12.5,5.5 V8" : "M5.5,8 V5.5 A3.5,3.5 0 0 1 12.5,5.5"));
        }

        TextBlock modeTitle, modeStatus;

        void AddLanguage(string preference)
        {
            var choice = new MenuItem { CommandParameter = preference, StaysOpenOnClick = true };
            BindMenuButtons(choice);
            choice.Click += delegate
            {
                Option(6).IsSubmenuOpen = false;
                if (preference == UiLanguage.Preference) return;
                try { WriteSetting(pref + UiLanguage.Suffix, preference); }
                catch (Exception e)
                {
                    LocalizedDialog.Show(UiLanguage.Error(UiLanguage.Text("无法保存语言设置。", "Could not save the language preference."), e));
                    return;
                }

                UiLanguage.Select(preference);
                RefreshLanguage();
                if (controls.IsOpen)
                {
                    controls.UpdateLayout();
                    Dispatcher.BeginInvoke(new Action(ShowMenuGlass), DispatcherPriority.Loaded);
                }
            };
            Option(6).Items.Add(choice);
        }

        void RefreshLanguage()
        {
            controls.Width = UiLanguage.IsChinese ? 206 : 258;
            controls.Resources["SubmenuWidth"] = controls.Width - 18;
            Option(0).Header = UiLanguage.Text("锁定位置", "Lock Position");
            Option(1).Header = UiLanguage.Text("始终置顶", "Always on Top");
            Option(3).Header = UiLanguage.Text("登录后自动启动", "Launch at Login");
            modeTitle.Text = UiLanguage.Sensors;
            Option(6).Header = UiLanguage.Text("语言", "Language");
            Option(7).Header = UiLanguage.Text("导出诊断报告…", "Export Diagnostics…");
            Option(9).Header = UiLanguage.Text("退出小组件", "Quit Glass Monitor");
            var check = Geometry.Parse("M3,9 L7,13 L15,5");
            foreach (MenuItem choice in Option(6).Items)
            {
                string key = (string)choice.CommandParameter;
                choice.Header = key == UiLanguage.SystemDefault ? UiLanguage.Text("跟随系统", "System Default") :
                    key == UiLanguage.Chinese ? "简体中文" : "English";
                choice.Icon = key == UiLanguage.Preference ? check : null;
            }
            headerKey = deviceKey = null;
            GpuHeader();
            UpdateMode();
            BarText();
            InvalidateVisual();
        }

        Task<int> hostProbe;

        string OfflineStatus()
        {
            // Check the scheduled task at most once per menu opening, off the UI thread.
            if (hostProbe == null)
                hostProbe = Task.Run(() => HostDiagnostics.TaskResult(null, false));
            int code = enhanced.StartError;
            if (code == 0 && hostProbe.Status == TaskStatus.RanToCompletion) code = hostProbe.Result;
            return HostDiagnostics.OfflineLabel(code, UiLanguage.IsChinese);
        }

        void UpdateMode()
        {
            var item = Option(5);
            item.IsChecked = enhanced != null;
            item.IsEnabled = !installing;
            modeStatus.Text = installing ? UiLanguage.Text("正在安装…", "Setting up…") : enhanced == null ? UiLanguage.Text("基础模式", "Basic mode") :
                link == LinkState.Ready ? UiLanguage.Text("增强模式", "Enhanced mode") :
                enhanced.ConnectionDelayed ? OfflineStatus() :
                link == LinkState.Denied ? HostDiagnostics.OfflineLabel(5, UiLanguage.IsChinese) :
                link == LinkState.Incompatible ? UiLanguage.Text("采集器版本不兼容", "Incompatible host") :
                link == LinkState.Initializing || link == LinkState.Offline ? UiLanguage.Text("等待连接", "Connecting…") : UiLanguage.Text("增强数据不可用", "Sensor data unavailable");
        }

        void BuildMenu()
        {
            controls = (ContextMenu)System.Windows.Markup.XamlReader.Parse(MenuDesign);
            foreach (object entry in controls.Items)
                if (entry is MenuItem) BindMenuButtons((MenuItem)entry);
            controls.PlacementTarget = this;
            // Calculate placement with the measured popup size before the first visible frame.
            controls.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;
            controls.CustomPopupPlacementCallback = PlacePopup;
            controls.Resources[SystemParameters.MenuPopupAnimationKey] = System.Windows.Controls.Primitives.PopupAnimation.None;
            Option(1).Icon = Geometry.Parse("M5,2 H13 M6,2 V7 L3,10 V11 H15 V10 L12,7 V2 M9,11 V16");
            Option(3).Icon = Geometry.Parse("M4,3 H14 Q16,3 16,5 V12 Q16,14 14,14 H4 Q2,14 2,12 V5 Q2,3 4,3 M5,16 H13 M6,9 L9,6 L12,9 M9,6 V11.5");
            Option(7).Icon = Geometry.Parse("M9,2 V11 M5,7 L9,11 L13,7 M3,11 V15 H15 V11");
            Option(7).Click += delegate
            {
                controls.IsOpen = false;
                Dispatcher.BeginInvoke(new Action(ExportDiagnostics), DispatcherPriority.ApplicationIdle);
            };
            Option(9).Icon = Geometry.Parse("M9,1.8 V8.2 M5.3,4.1 A6.5,6.5 0 1 0 12.7,4.1");
            Option(4).Icon = Geometry.Parse("M3,4 H15 V14 H3 Z M6,2 V4 M9,2 V4 M12,2 V4 M6,14 V16 M9,14 V16 M12,14 V16 M6,7 H12 V11 H6 Z");
            Option(5).Icon = Geometry.Parse("M1.5,9 H5 L7,3 L11,15 L13,9 H16.5");
            var mode = new StackPanel();
            modeTitle = new TextBlock { FontSize = 11.4 };
            mode.Children.Add(modeTitle);
            modeStatus = new TextBlock { FontSize = 9.6, Foreground = B(label) };
            mode.Children.Add(modeStatus);
            Option(5).Header = mode;
            Option(5).Click += delegate
            {
                if (Option(5).IsChecked) GuideSensors();
                else SetEnhanced(false);
                UpdateMode();
            };
            Option(6).Icon = Geometry.Parse("M1.8,9 A7.2,7.2 0 1 0 16.2,9 A7.2,7.2 0 1 0 1.8,9 M1.8,9 H16.2 M9,1.8 C4,5 4,13 9,16.2 C14,13 14,5 9,1.8");
            AddLanguage(UiLanguage.SystemDefault);
            AddLanguage(UiLanguage.Chinese);
            AddLanguage(UiLanguage.English);
            RefreshLanguage();
            Option(0).Click += delegate
            {
                bool before = locked;
                locked = Option(0).IsChecked;
                if (!SavePosition())
                {
                    locked = before;
                    Option(0).IsChecked = before;
                }

                Option(0).Icon = Padlock(locked);
            };
            Option(1).Click += delegate
            {
                var pin = Option(1);
                if (!Save(pin.IsChecked))
                {
                    pin.IsChecked = Topmost;
                    LocalizedDialog.Show(UiLanguage.Text("无法保存置顶设置，请检查设置目录是否可写。",
                        "Could not save Always on Top. Check that the settings folder is writable."));
                    return;
                }
                Topmost = pin.IsChecked;
                // The active menu can leave the HWND in the normal band even
                // after WPF reports Topmost. Correct it before placing the pane.
                if (Topmost && (GetWindowLong(hw, -20) & 8) == 0)
                    SetWindowPos(hw, new IntPtr(-1), 0, 0, 0, 0, 1 | 2 | 16 | 0x200);
                if (pane != IntPtr.Zero) layer.Topmost = Topmost;
                Bottom();

                // WPF raises the card when it changes bands. Keep the open popup
                // and its glass ahead of it without activating either window.
                var popup = PresentationSource.FromVisual(controls) as HwndSource;
                if (controls.IsOpen && popup != null)
                {
                    const int noMoveSizeActivate = 1 | 2 | 16 | 0x200;
                    SetWindowPos(popup.Handle, new IntPtr(-1), 0, 0, 0, 0, noMoveSizeActivate);
                    if (menuLayer != null && menuLayer.IsVisible)
                        SetWindowPos(new WindowInteropHelper(menuLayer).Handle, popup.Handle, 0, 0, 0, 0, noMoveSizeActivate);
                }
            };
            Option(3).Click += delegate
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(runKey))
                    {
                        if (Option(3).IsChecked)
                            k.SetValue(runValue, startupCmd);
                        else if (AutoRun())
                            k.DeleteValue(runValue, false);
                    }
                }
                catch (Exception e)
                {
                    LocalizedDialog.Show(UiLanguage.Error(UiLanguage.Text("无法更改登录启动设置。", "Could not change the launch-at-login setting."), e));
                }

                Option(3).IsChecked = AutoRun();
            };
            Option(9).Click += delegate
            {
                controls.IsOpen = false;
                Dispatcher.BeginInvoke(new Action(Close), DispatcherPriority.ApplicationIdle);
            };
            controls.PreviewKeyDown += delegate (object sender, System.Windows.Input.KeyEventArgs e)
            {
                if (e.Key == System.Windows.Input.Key.Escape)
                {
                    e.Handled = true;
                    if (Option(4).IsSubmenuOpen) Option(4).IsSubmenuOpen = false;
                    else if (Option(6).IsSubmenuOpen) Option(6).IsSubmenuOpen = false;
                    else Dismiss();
                }
            };
            controls.AddHandler(System.Windows.Input.Mouse.PreviewMouseDownOutsideCapturedElementEvent, new System.Windows.Input.MouseButtonEventHandler(delegate (object sender, System.Windows.Input.MouseButtonEventArgs e)
            {
                var parent = Option(6).IsSubmenuOpen ? Option(6) : Option(4);
                if (parent.IsSubmenuOpen)
                {
                    var popup = parent.Template.FindName("PART_Popup", parent) as System.Windows.Controls.Primitives.Popup;
                    if (popup != null && popup.Child != null && popup.Child.IsMouseOver) return;
                }
                if (inMenu)
                {
                    e.Handled = true;
                    Dismiss();
                }
            }), true);
            controls.Opened += delegate
            {
                ShowMenuGlass();
            };
            controls.Closed += delegate
            {
                FinishMenu();
            };
            Deactivated += delegate
            {
                Dismiss();
            };
            Closing += delegate
            {
                if (controls.IsOpen)
                    controls.IsOpen = false;
                ClearMenuGlass();
            };
        }

        void ShowMenuGlass()
        {
            if (!inMenu || !controls.IsOpen)
                return;
            try
            {
                var source = PresentationSource.FromVisual(controls) as HwndSource;
                if (source == null)
                    return;
                var popup = controls.Parent as System.Windows.Controls.Primitives.Popup;
                if (popup != null)
                    popup.PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.None;
                var dpi = VisualTreeHelper.GetDpi(controls);
                double dx = dpi.DpiScaleX, dy = dpi.DpiScaleY;
                int[] bounds = new int[4];
                if (!GetWindowRect(source.Handle, bounds))
                    return;
                int width = bounds[2] - bounds[0], height = bounds[3] - bounds[1];
                XY dest = MenuLocation(menuPoint, menuArea, width, height, dx);
                if (dest.x != bounds[0] || dest.y != bounds[1])
                {
                    SetWindowPos(source.Handle, IntPtr.Zero, dest.x, dest.y, 0, 0, 1 | 4 | 16);
                    GetWindowRect(source.Handle, bounds);
                }

                int x = bounds[0] + (int)Math.Ceiling(10 * dx), y = bounds[1] + (int)Math.Ceiling(8 * dy);
                int w = bounds[2] - x - (int)Math.Ceiling(10 * dx), h = bounds[3] - y - (int)Math.Ceiling(12 * dy);
                if (w < 1 || h < 1)
                    return;
                // Keep a single composition target for repeat opens, hidden between menu sessions.
                if (menuLayer == null)
                {
                    menuLayer = new Window
                    {
                        Title = "Glass Menu Layer",
                        WindowStyle = WindowStyle.None,
                        ResizeMode = ResizeMode.NoResize,
                        ShowActivated = false,
                        ShowInTaskbar = false,
                        Left = x / dx,
                        Top = y / dy,
                        Width = w / dx,
                        Height = h / dy,
                        AllowsTransparency = true,
                        Background = Brushes.Transparent
                    };
                    var init = new WindowInteropHelper(menuLayer).EnsureHandle();
                    SetWindowLong(init, -20, GetWindowLong(init, -20) | 128 | 32 | 0x08000000);
                    menuFrost = new Backdrop(init, w, h, (float)(14 * dx));
                }
                else
                {
                    menuLayer.Width = w / dx;
                    menuLayer.Height = h / dy;
                    menuFrost.Resize(w, h, (float)(14 * dx));
                }

                var handle = new WindowInteropHelper(menuLayer).Handle;
                menuFrost.Fade(0);
                SetWindowPos(handle, IntPtr.Zero, x, y, w, h, 4 | 16);
                menuLayer.Show();
                SetWindowPos(handle, source.Handle, x, y, w, h, 16 | 0x200);
            }
            catch
            {
                ClearMenuGlass();
            }
            finally
            {
                if (inMenu && controls.IsOpen)
                {
                    controls.Opacity = 1;
                    if (SystemParameters.ClientAreaAnimation)
                        controls.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(.68, 1, TimeSpan.FromMilliseconds(90)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop });
                    if (menuFrost != null)
                        menuFrost.Fade(1);
                }
            }
        }

        void ClearMenuGlass()
        {
            if (menuFrost != null) menuFrost.Dispose();
            if (menuLayer != null)
            {
                menuLayer.Close();
                menuLayer = null;
            }

            menuFrost = null;
        }

        void FinishMenu()
        {
            if (!inMenu)
                return;
            HideBar();
            closedAt = DateTime.UtcNow.Ticks;
            quiet = GetCursorPos(out restPoint);
            inMenu = false;
            if (menuLayer != null)
                menuLayer.Hide();
            hover = false;
            Transition();
            if (!IsLoaded)
                return;
            // Restore only WS_EX_NOACTIVATE. Topmost may have changed inside the menu.
            SetWindowLong(hw, -20, GetWindowLong(hw, -20) | 0x08000000);
            Bottom();
            Tone();
            Dispatcher.BeginInvoke(new Action(Tone), DispatcherPriority.ApplicationIdle);
        }

        void ShowMenu(bool diagnostics)
        {
            if (inMenu)
                return;
            HideBar();
            if (controls == null)
                BuildMenu();
            else if (hostProbe != null && hostProbe.IsCompleted)
                hostProbe = null;
            Option(7).Visibility = diagnostics ? Visibility.Visible : Visibility.Collapsed;
            Option(7).IsEnabled = !exporting;
            GpuHeader();
            UpdateMode();
            Option(0).IsChecked = locked;
            Option(1).IsChecked = Topmost;
            Option(0).Icon = Padlock(locked);
            Option(3).IsChecked = AutoRun();
            XY at;
            if (!GetCursorPos(out at))
                return;
            PositionMenu(at);
            inMenu = true;
            SetWindowLong(hw, -20, GetWindowLong(hw, -20) & ~0x08000000);
            SetForegroundWindow(hw);
            SyncLayer();
            try
            {
                controls.BeginAnimation(OpacityProperty, null);
                controls.Opacity = 0;
                controls.IsOpen = true;
            }
            catch (Exception error)
            {
                FinishMenu();
                LocalizedDialog.Show(UiLanguage.Error(UiLanguage.Text("无法打开菜单。", "Could not open the menu."), error));
            }
        }
    }
}
