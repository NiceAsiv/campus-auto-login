using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using Forms = System.Windows.Forms;

namespace CampusAutoLogin {
    sealed class DesktopUi : IDisposable {
        internal readonly Window View;
        readonly bool preview;
        readonly DockPanel[] settingsRows;
        bool exiting, busy, notified;
        int page;
        Forms.NotifyIcon tray;
        Forms.ContextMenuStrip menu;
        DispatcherTimer timer;
        HwndSource hwnd;
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string text);
        internal static readonly uint RestoreMessage=RegisterWindowMessage("CampusAutoLogin.ShowSettings.v1");
        T Get<T>(string name) where T : class { return (T)View.FindName(name); }
        TextBox Text(string name) { return Get<TextBox>(name); }
        ComboBox Combo(string name) { return Get<ComboBox>(name); }
        bool Wired { get { return Get<CheckBox>("Wired").IsChecked==true; } }
        public DesktopUi(bool isPreview) {
            preview=isPreview;
            using(var stream=typeof(Store).Assembly.GetManifestResourceStream("MainWindow.xaml")) View=(Window)XamlReader.Load(stream);
            settingsRows=FindSettingsRows(Get<Grid>("Root")).ToArray();
            using(var stream=typeof(Store).Assembly.GetManifestResourceStream("logo.png")) {
                var image=new BitmapImage(); image.BeginInit(); image.CacheOption=BitmapCacheOption.OnLoad; image.StreamSource=stream; image.EndInit(); image.Freeze(); Get<Image>("BrandImage").Source=image; View.Icon=image;
            }
            Load(new Configuration());
            if(!preview && File.Exists(Store.ConfigFile)) try { Load(Store.Load()); } catch { Get<TextBlock>("FooterNote").Text="旧配置无法读取，请检查后重新保存。"; }
            Bind("NavConnection",delegate { ShowPage(0); }); Bind("NavAdapter",delegate { ShowPage(1); }); Bind("NavStatus",delegate { ShowPage(2); });
            Bind("StatusLink",delegate { ShowPage(2); });
            Bind("SaveButton",Save); Bind("StartButton",delegate { Run(Installation.Start); }); Bind("StopButton",delegate { Run(Installation.Stop); });
            Bind("ExitButton",Exit); Bind("ExportButton",Export);
            Bind("RemoveButton",delegate { if(MessageBox.Show(View,"删除后台服务和保存的认证凭据？","卸载服务",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes) Run(Installation.Remove); });
            Combo("WifiMode").SelectionChanged+=delegate { UpdateEnabled(); }; Combo("Adapter").SelectionChanged+=delegate { UpdateEnabled(); };
            Get<CheckBox>("Wired").Checked+=delegate { UpdateEnabled(); }; Get<CheckBox>("Wired").Unchecked+=delegate { UpdateEnabled(); };
            Get<ScrollViewer>("PageScroll").SizeChanged+=delegate { Responsive(); };
            View.StateChanged+=delegate { if(View.WindowState==WindowState.Minimized) Hide(); };
            View.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e) { if(!exiting) { e.Cancel=true; Hide(); } };
            View.SourceInitialized+=delegate { hwnd=HwndSource.FromHwnd(new WindowInteropHelper(View).Handle); hwnd.AddHook(Hook); };
            ShowPage(0); UpdateEnabled();
            if(!preview) {
                menu=new Forms.ContextMenuStrip(); menu.Items.Add("打开配置",null,delegate { Restore(); }); menu.Items.Add("启动 / 重试",null,delegate { Run(Installation.Start); }); menu.Items.Add("停止检测",null,delegate { Run(Installation.Stop); }); menu.Items.Add(new Forms.ToolStripSeparator()); menu.Items.Add("彻底退出（停止检测）",null,delegate { Exit(); });
                using(var stream=typeof(Store).Assembly.GetManifestResourceStream("app.ico")) tray=new Forms.NotifyIcon { Icon=new System.Drawing.Icon(stream), Text="校园网自动连接", ContextMenuStrip=menu, Visible=true };
                tray.DoubleClick+=delegate { Restore(); };
                timer=new DispatcherTimer { Interval=TimeSpan.FromSeconds(3) }; timer.Tick+=delegate { if(!busy) Refresh(); }; timer.Start(); Refresh();
            } else { Get<TextBlock>("StatusDetail").Text="保存配置后启用服务。"; Text("Logs").Text="暂无日志"; }
        }
        void Bind(string name,Action action) { Get<Button>(name).Click+=delegate { action(); }; }
        void Load(Configuration c) {
            Text("Ssid").Text=c.Ssid; Combo("WifiMode").SelectedIndex=Array.IndexOf(new[]{"saved","open","wpa2","wpa3"},c.WifiMode);
            Get<PasswordBox>("WifiPassword").Password=c.WifiPassword; Text("Username").Text=c.Username; Get<PasswordBox>("Password").Password=c.Password;
            Text("PortalUrl").Text=c.PortalUrl; Get<CheckBox>("Wired").IsChecked=c.Wired; Combo("Adapter").SelectedIndex=c.Adapter=="form"?1:0;
            Text("LoginPath").Text=c.LoginPath; Text("UsernameField").Text=c.UsernameField; Text("PasswordField").Text=c.PasswordField; Text("ExtraFields").Text=c.ExtraFields;
            Text("ProbeUrl").Text=c.ProbeUrl; Text("ProbeExpected").Text=c.ProbeExpected; Text("Interval").Text=c.Interval.ToString();
        }
        Configuration Read() {
            int interval; if(!Int32.TryParse(Text("Interval").Text,out interval)) throw new ArgumentException("检测间隔须为 15–3600 之间的整数。");
            return new Configuration { Ssid=Text("Ssid").Text.Trim(), WifiMode=new[]{"saved","open","wpa2","wpa3"}[Combo("WifiMode").SelectedIndex], WifiPassword=Get<PasswordBox>("WifiPassword").Password, Username=Text("Username").Text.Trim(), Password=Get<PasswordBox>("Password").Password, PortalUrl=Text("PortalUrl").Text.Trim(), Interval=interval, Wired=Wired, Adapter=Combo("Adapter").SelectedIndex==1?"form":"portalserver", LoginPath=Text("LoginPath").Text.Trim(), UsernameField=Text("UsernameField").Text.Trim(), PasswordField=Text("PasswordField").Text.Trim(), ExtraFields=Text("ExtraFields").Text, ProbeUrl=Text("ProbeUrl").Text.Trim(), ProbeExpected=Text("ProbeExpected").Text };
        }
        void UpdateEnabled() {
            Visibility wifi = Wired ? Visibility.Collapsed : Visibility.Visible;
            Get<Border>("WifiNameRow").Visibility = wifi;
            var security = Get<Border>("WifiModeRow");
            security.Visibility = wifi;
            bool needsKey = !Wired && Combo("WifiMode").SelectedIndex >= 2;
            security.BorderThickness = needsKey ? new Thickness(0, 0, 0, 1) : new Thickness(0);
            Get<Border>("WifiPasswordRow").Visibility = needsKey ? Visibility.Visible : Visibility.Collapsed;
            Get<StackPanel>("FormFields").Visibility = Combo("Adapter").SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        }
        internal void ShowPage(int index) {
            page=index;
            string[] pages={"ConnectionPage","AdapterPage","StatusPage"}, buttons={"NavConnection","NavAdapter","NavStatus"};
            string[] titles = { "连接设置", "认证设置", "状态与诊断" };
            for(int i=0;i<3;i++) {
                bool selected = i == index;
                Get<StackPanel>(pages[i]).Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
                var button = Get<Button>(buttons[i]);
                button.Background = selected ? (Brush)View.Resources["Selected"] : Brushes.Transparent;
                button.BorderBrush = selected ? Brushes.Gainsboro : Brushes.Transparent;
                button.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            }
            Get<TextBlock>("PageTitle").Text = titles[index];
            Get<Button>("SaveButton").Visibility=index==2?Visibility.Collapsed:Visibility.Visible;
            Get<Button>("ExitButton").Visibility=index==2?Visibility.Visible:Visibility.Collapsed;
            Get<ScrollViewer>("PageScroll").ScrollToTop(); Responsive();
            if(index==2 && !preview && !busy) Refresh();
        }
        void Responsive() {
            bool narrow = Get<ScrollViewer>("PageScroll").ActualWidth < 600;
            foreach(var row in settingsRows) {
                var label = (TextBlock)row.Children[0];
                if(narrow) {
                    DockPanel.SetDock(label, Dock.Top);
                    label.Width = Double.NaN;
                    label.Margin = new Thickness(0, 0, 0, 6);
                } else {
                    label.ClearValue(DockPanel.DockProperty);
                    label.ClearValue(FrameworkElement.WidthProperty);
                    label.ClearValue(FrameworkElement.MarginProperty);
                }
            }
        }
        static IEnumerable<DockPanel> FindSettingsRows(DependencyObject root) {
            var row = root as DockPanel;
            if(row != null && Equals(row.Tag, "setting")) yield return row;
            foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()) {
                foreach(var settingsRow in FindSettingsRows(child)) yield return settingsRow;
            }
        }
        void Save() { try { Configuration c=Read(); Store.Validate(c); Run(delegate { Installation.Install(c); }); } catch(Exception e) { Error(e.Message); } }
        async void Run(Action action) {
            if(busy) return; busy=true; SetBusy(true); Get<TextBlock>("FooterNote").Text="正在处理，请稍候…";
            try { await Task.Run(action); Refresh(); Get<TextBlock>("FooterNote").Text="操作已完成"; }
            catch(Exception e) { Error(e.Message); Get<TextBlock>("FooterNote").Text="操作未完成，请查看提示后重试。"; }
            finally { busy=false; SetBusy(false); }
        }
        void SetBusy(bool value) { foreach(string name in new[]{"SaveButton","StartButton","StopButton","RemoveButton","ExportButton","ExitButton"}) Get<Button>(name).IsEnabled=!value; if(menu!=null) menu.Enabled=!value; }
        void Refresh() {
            try {
                string service="未安装";
                if(Installation.Exists()) using(var s=new ServiceController(Store.ServiceName)) service=s.Status==ServiceControllerStatus.Running?"运行中":s.Status==ServiceControllerStatus.Stopped?"已停止":s.Status.ToString();
                bool paused=File.Exists(Path.Combine(Store.DataDir,"paused"));
                Get<TextBlock>("StatusBadge").Text = paused ? "认证已暂停，请检查账号后重试" : service == "未安装" ? "待启用" : service;
                Get<TextBlock>("StatusDetail").Text="系统服务："+service+(paused?" · 检测已暂停":"")+"\n"+(File.Exists(Store.StatusFile)?File.ReadAllText(Store.StatusFile,Encoding.UTF8):"填写配置并保存后启用。");
                string path=Path.Combine(Store.DataDir,"monitor.log");
                if(page==2 && View.IsVisible && File.Exists(path)) { string value=ReadLogTail(path); if(Text("Logs").Text!=value) { Text("Logs").Text=value; Text("Logs").ScrollToEnd(); } }
            } catch { Get<TextBlock>("FooterNote").Text="状态暂不可读取，请确认以管理员身份运行。"; }
        }
        static string ReadLogTail(string path) {
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) { bool partial=file.Length>32768; if(partial) file.Seek(-32768,SeekOrigin.End); using(var reader=new StreamReader(file,Encoding.UTF8,true)) { if(partial) reader.ReadLine(); return String.Join(Environment.NewLine,reader.ReadToEnd().Split(new[]{"\r\n","\n"},StringSplitOptions.None).Reverse().Take(60).Reverse()); } }
        }
        void Export() {
            var dialog=new Microsoft.Win32.SaveFileDialog { Filter="诊断报告|*.txt",FileName="CampusAutoLogin-diagnostics.txt" };
            if(dialog.ShowDialog(View)!=true) return;
            try { File.WriteAllText(dialog.FileName,"CampusAutoLogin "+typeof(Store).Assembly.GetName().Version+"\r\nWindows "+Environment.OSVersion.Version+"\r\n"+Get<TextBlock>("StatusDetail").Text+"\r\n不包含账号配置、密码、日志或原始响应。",Encoding.UTF8); } catch(Exception e) { Error(e.Message); }
        }
        void Error(string message) { MessageBox.Show(View,message,"请检查",MessageBoxButton.OK,MessageBoxImage.Warning); }
        internal void Hide() { View.Hide(); if(!preview&&!notified) { tray.ShowBalloonTip(2500,"已隐藏到后台","检测继续运行，双击托盘图标恢复。",Forms.ToolTipIcon.Info); notified=true; } }
        internal void Restore() { View.Show(); View.WindowState=WindowState.Normal; View.Activate(); }
        async void Exit() { if(busy) return; busy=true; SetBusy(true); try { await Task.Run((Action)Installation.Stop); exiting=true; View.Close(); } catch(Exception e) { Error(e.Message); } finally { busy=false; SetBusy(false); } }
        IntPtr Hook(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled) { if((uint)msg==RestoreMessage) { Restore(); handled=true; } return IntPtr.Zero; }
        internal void EndSession() { exiting=true; }
        public void Dispose() { exiting=true; if(timer!=null)timer.Stop(); if(hwnd!=null)hwnd.RemoveHook(Hook); if(tray!=null) { tray.Visible=false; tray.Icon.Dispose(); tray.Dispose(); } if(menu!=null)menu.Dispose(); View.Close(); }
        internal void Render(string path,int index,double width,double height,double dpi) {
            ShowPage(index);
            var root=Get<Grid>("Root");
            root.Measure(new Size(width,height)); root.Arrange(new Rect(0,0,width,height)); root.UpdateLayout(); Responsive();
            root.Measure(new Size(width,height)); root.Arrange(new Rect(0,0,width,height)); root.UpdateLayout();
            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(width*dpi/96),(int)Math.Ceiling(height*dpi/96),dpi,dpi,PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using(var f=File.Create(path)) encoder.Save(f);
        }
        internal int CheckLayouts(string output) {
            int count=0;
            foreach(double width in new[]{560.0,760.0,900.0}) foreach(double dpi in new[]{96.0,120.0,144.0,192.0}) foreach(int index in new[]{0,1,2}) {
                string name="layout-"+width+"-"+dpi+"-"+index+".png";
                Render(Path.Combine(output,name),index,width,680,dpi);
                ValidatePanels(Get<Grid>("Root"));
                ValidateSettingRows(width < 600);
                var save=Get<Button>("SaveButton"); if(index!=2 && (save.ActualHeight<40 || !save.IsVisible && View.IsVisible)) throw new Exception("Save action is inaccessible.");
                count++;
            }
            // The shortest supported viewport must retain a separate save/footer region.
            Render(Path.Combine(output,"layout-minimum-560-520.png"),0,560,520,96);
            ValidatePanels(Get<Grid>("Root"));
            var scroll=Get<ScrollViewer>("PageScroll"); var button=Get<Button>("SaveButton");
            Point scrollBottom=scroll.TranslatePoint(new Point(0,scroll.ActualHeight),Get<Grid>("Root"));
            Point saveTop=button.TranslatePoint(new Point(0,0),Get<Grid>("Root"));
            if(saveTop.Y<scrollBottom.Y || saveTop.Y+button.ActualHeight>520.5) throw new Exception("Footer overlaps scroll region at minimum viewport.");
            CheckConditionalRows(output);
            return count;
        }
        void ValidateSettingRows(bool narrow) {
            if(settingsRows.Length == 0) throw new Exception("No settings rows found.");
            foreach(var row in settingsRows.Where(r => r.ActualHeight > 0 && IsLayoutVisible(r))) {
                var label = (FrameworkElement)row.Children[0];
                var field = (FrameworkElement)row.Children[1];
                Point fieldStart = field.TranslatePoint(new Point(0, 0), row);
                Point labelEnd = label.TranslatePoint(new Point(label.ActualWidth, label.ActualHeight), row);
                if(narrow ? fieldStart.Y < labelEnd.Y - 0.5 : fieldStart.X < labelEnd.X - 0.5) throw new Exception("Setting label overlaps field: " + field.Name);
            }
        }
        static bool IsLayoutVisible(FrameworkElement element) {
            for(var current = element; current != null; current = current.Parent as FrameworkElement) {
                if(current.Visibility != Visibility.Visible) return false;
            }
            return true;
        }
        void CheckConditionalRows(string output) {
            var mode = Combo("WifiMode");
            var wired = Get<CheckBox>("Wired");
            mode.SelectedIndex = 2;
            if(Get<Border>("WifiPasswordRow").Visibility != Visibility.Visible) throw new Exception("Wi-Fi password row missing for WPA2.");
            Render(Path.Combine(output,"layout-wpa2-560.png"),0,560,680,120);
            ValidateSettingRows(true);
            wired.IsChecked = true;
            if(Get<Border>("WifiNameRow").Visibility != Visibility.Collapsed || Get<Border>("WifiPasswordRow").Visibility != Visibility.Collapsed) throw new Exception("Wi-Fi fields shown in wired mode.");
            Combo("Adapter").SelectedIndex = 1;
            if(Get<StackPanel>("FormFields").Visibility != Visibility.Visible) throw new Exception("Custom POST settings are hidden.");
            Render(Path.Combine(output,"layout-post-760.png"),1,760,740,96);
            ValidateSettingRows(false);
            Combo("Adapter").SelectedIndex = 0;
            wired.IsChecked = false;
            mode.SelectedIndex = 0;
        }
        static void ValidatePanels(DependencyObject node) {
            var stack=node as StackPanel;
            if(stack!=null && stack.Visibility==Visibility.Visible && stack.Orientation==Orientation.Vertical) {
                double bottom=-1;
                foreach(FrameworkElement child in stack.Children) {
                    if(child.Visibility!=Visibility.Visible || child.ActualHeight==0)continue;
                    double top=child.TranslatePoint(new Point(0,0),stack).Y;
                    if(top<bottom-0.5) throw new Exception("Vertical controls overlap: "+child.Name);
                    bottom=top+child.ActualHeight;
                }
            }
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++) ValidatePanels(VisualTreeHelper.GetChild(node,i));
        }
    }
}
