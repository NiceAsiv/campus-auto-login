using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Windows.Forms;

namespace CampusAutoLogin {
    sealed class Surface : Panel {
        public Surface() { DoubleBuffered = true; BackColor = Color.White; Padding = new Padding(24); }
        protected override void OnPaintBackground(PaintEventArgs e) {
            e.Graphics.Clear(Color.FromArgb(246,247,249)); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using(var path = new GraphicsPath()) {
                path.AddArc(0,0,24,24,180,90); path.AddArc(Width-25,0,24,24,270,90); path.AddArc(Width-25,Height-25,24,24,0,90); path.AddArc(0,Height-25,24,24,90,90); path.CloseFigure();
                e.Graphics.FillPath(Brushes.White,path);
                using(var pen=new Pen(Color.FromArgb(231,234,239))) e.Graphics.DrawPath(pen,path);
            }
        }
    }
    sealed partial class SettingsForm {
        ComboBox adapter = new ComboBox();
        CheckBox wired = new CheckBox();
        TextBox loginPath = new TextBox(), userField = new TextBox(), passField = new TextBox(), extra = new TextBox(), probeUrl = new TextBox(), probeExpected = new TextBox();
        Label serviceBadge = new Label();
        Panel workspace;
        Color ink = Color.FromArgb(29, 34, 43), muted = Color.FromArgb(114, 122, 136), blue = Color.FromArgb(0, 113, 227);
        Control[] actions;
        void BuildModernInterface() {
            Text = "校园网自动连接 · 后台服务"; ClientSize = new Size(1080, 800); MinimumSize = new Size(1096, 839);
            Font = new Font("Microsoft YaHei UI", 9.5f); StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(246, 247, 249); ForeColor = ink; AutoScaleMode = AutoScaleMode.Dpi;
            var sidebar = new Panel { Dock = DockStyle.Left, Width = 212, BackColor = Color.FromArgb(238, 241, 245) }; Controls.Add(sidebar);
            var mark = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom };
            using(var stream=typeof(Store).Assembly.GetManifestResourceStream("logo.png")) using(var img=Image.FromStream(stream)) mark.Image=new Bitmap(img);
            mark.SetBounds(24, 30, 42, 42); sidebar.Controls.Add(mark);
            var brand = LabelFor("Campus\nAutoLogin", 24, 88, 170, 62, 18, true); sidebar.Controls.Add(brand);
            sidebar.Controls.Add(LabelFor("让连接，自然而然。", 24, 162, 174, 24, 9, false));
            workspace = new Panel { Location = new Point(240, 24), Size = new Size(812, 738), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom }; Controls.Add(workspace);
            string[] names = { "连接与账号", "认证适配", "状态与诊断" };
            for (int i = 0; i < names.Length; i++) {
                int index = i; var nav = new Button { Text = names[i], TextAlign = ContentAlignment.MiddleLeft, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(238, 241, 245), ForeColor = ink, Location = new Point(16, 226 + i * 52), Size = new Size(180, 42), Cursor = Cursors.Hand };
                nav.Tag = i; nav.FlatAppearance.BorderSize = 0; nav.Click += delegate { ShowPage(index); }; sidebar.Controls.Add(nav);
            }
            sidebar.Controls.Add(LabelFor("后台服务 · 开机自启\n关闭窗口后保持连接", 24, 640, 176, 50, 9, false));
            var quit = new LinkLabel { Text = "彻底退出", Location = new Point(24, 714), Size = new Size(150, 24), LinkColor = muted }; quit.LinkClicked += delegate { ExitCompletely(); }; sidebar.Controls.Add(quit);
            var first = Page("连接与账号", "一次配置，自动保持在线。", 0);
            serviceBadge = LabelFor("等待检测", 22, 92, 740, 30, 11, true); serviceBadge.ForeColor = blue; first.Controls.Add(serviceBadge);
            var network = Card(first, "01   网络连接", 136, 214);
            PutField(network, "Wi-Fi 名称", ssid, 60, 240); ssid.Text = new Configuration().Ssid;
            wired.Text = "使用有线网络（跳过 Wi-Fi 连接）"; wired.SetBounds(280, 61, 430, 30); network.Controls.Add(wired);
            mode.Name = "wifiMode"; mode.DropDownStyle = ComboBoxStyle.DropDownList;
            mode.Items.AddRange(new object[] { "使用 Windows 已保存配置", "开放网络（无密码）", "WPA2-Personal", "WPA3-Personal" }); mode.SelectedIndex = 0;
            PutField(network, "安全类型", mode, 130, 310); PutField(network, "Wi-Fi 密码", wifiPassword, 130, 360, 364); wifiPassword.UseSystemPasswordChar = true;
            var account = Card(first, "02   校园网认证", 366, 218);
            PutField(account, "认证账号", username, 60, 310); PutField(account, "认证密码", password, 60, 360, 364); password.UseSystemPasswordChar = true;
            PutField(account, "认证页面地址 · 可选", portal, 132, 700); portal.Text = new Configuration().PortalUrl;
            var reveal = new CheckBox { Text = "显示密码", Location = new Point(596, 14), Size = new Size(120, 26) }; account.Controls.Add(reveal);
            reveal.CheckedChanged += delegate { password.UseSystemPasswordChar = wifiPassword.UseSystemPasswordChar = !reveal.Checked; };
            var save = ModernButton("保存并启用", 22, 612, 176, true); first.Controls.Add(save); save.Click += delegate { SaveConfiguration(); };
            first.Controls.Add(LabelFor("凭据使用 Windows 加密保存，保留在本机。", 220, 623, 510, 24, 9, false));
            var second = Page("认证适配", "为不同网络选择合适的连接方式。", 1);
            var protocol = Card(second, "认证方式", 112, 352);
            adapter.DropDownStyle = ComboBoxStyle.DropDownList; adapter.Items.AddRange(new object[] { "PortalServer · 原有校园网", "自定义 POST 表单 · 高级" }); adapter.SelectedIndex = 0;
            PutField(protocol, "适配器", adapter, 62, 700);
            PutField(protocol, "登录接口路径", loginPath, 134, 700); loginPath.Text = "/login";
            PutField(protocol, "账号字段名", userField, 206, 310); userField.Text = "username";
            PutField(protocol, "密码字段名", passField, 206, 360, 364); passField.Text = "password";
            PutField(protocol, "附加参数 JSON · 不要填写密码", extra, 278, 700); extra.Text = "{}";
            var detection = Card(second, "联网检测", 480, 168);
            PutField(detection, "检测地址 · 留空使用默认", probeUrl, 54, 430);
            PutField(detection, "完整预期响应", probeExpected, 54, 230, 484);
            interval.Minimum = 15; interval.Maximum = 3600; interval.Value = 30; PutField(detection, "间隔（秒）", interval, 120, 130);
            detection.Controls.Add(LabelFor("自定义表单仅支持明文账号密码 POST；验证码、加密挑战需专门适配。", 178, 115, 530, 44, 9, false));
            var saveAdvanced=ModernButton("保存适配设置",22,672,176,true); second.Controls.Add(saveAdvanced); saveAdvanced.Click+=delegate { SaveConfiguration(); };
            var third = Page("状态与诊断", "查看当前运行情况，遇到问题有迹可循。", 2);
            status.SetBounds(22, 102, 752, 72); status.ForeColor = ink; third.Controls.Add(status);
            logs.SetBounds(22, 244, 752, 376); logs.Multiline = true; logs.ReadOnly = true; logs.ScrollBars = ScrollBars.Vertical; logs.BorderStyle = BorderStyle.None; logs.BackColor = Color.White; logs.Font = new Font("Consolas", 10); third.Controls.Add(logs);
            var start = ModernButton("启动 / 重试", 22, 186, 156, true); third.Controls.Add(start); start.Click += delegate { Act(Installation.Start); };
            var stop = ModernButton("停止检测", 190, 186, 134, false); third.Controls.Add(stop); stop.Click += delegate { Act(Installation.Stop); };
            var export = ModernButton("导出诊断", 336, 186, 134, false); third.Controls.Add(export); export.Click += delegate { ExportDiagnostics(); };
            var remove = ModernButton("卸载服务", 482, 186, 134, false); third.Controls.Add(remove); remove.Click += delegate { if (MessageBox.Show(this, "移除服务和保存的认证凭据？", "卸载服务", MessageBoxButtons.YesNo) == DialogResult.Yes) Act(Installation.Remove); };
            actions = new Control[] { save, saveAdvanced, start, stop, export, remove };
            adapter.SelectedIndexChanged += delegate { bool enabled = adapter.SelectedIndex == 1; foreach (Control c in new Control[] { loginPath, userField, passField, extra }) c.Enabled = enabled; };
            foreach (Control c in new Control[] { loginPath, userField, passField, extra }) c.Enabled = false;
            wired.CheckedChanged += delegate { ssid.Enabled = mode.Enabled = !wired.Checked; wifiPassword.Enabled = !wired.Checked && mode.SelectedIndex >= 2; };
            ShowPage(0);
        }
        Label LabelFor(string text, int x, int y, int w, int h, float size, bool bold) { return new Label { Text = text, Location = new Point(x,y), Size = new Size(w,h), Font = new Font(Font.FontFamily, size, bold ? FontStyle.Bold : FontStyle.Regular), ForeColor = bold ? ink : muted }; }
        Panel Page(string title, string description, int index) { var page = new Panel { Dock = DockStyle.Fill, Tag = index, AutoScroll = true }; page.Controls.Add(LabelFor(title,22,10,740,44,24,true)); page.Controls.Add(LabelFor(description,24,64,740,28,10,false)); workspace.Controls.Add(page); return page; }
        Panel Card(Panel parent, string title, int y, int height) { var card = new Surface(); card.SetBounds(22,y,752,height); card.Controls.Add(LabelFor(title,24,18,550,28,11,true)); parent.Controls.Add(card); return card; }
        void PutField(Panel parent, string title, Control field, int y, int width, int x = 24) { parent.Controls.Add(LabelFor(title,x,y-22,width,22,9,false)); field.SetBounds(x,y,width,30); field.Font = new Font(Font.FontFamily,10); parent.Controls.Add(field); }
        Button ModernButton(string text,int x,int y,int width,bool primary) { var b = new Button { Text=text, Location=new Point(x,y), Size=new Size(width,42), FlatStyle=FlatStyle.Flat, BackColor= primary ? blue : Color.White, ForeColor= primary ? Color.White : ink, Cursor=Cursors.Hand }; b.FlatAppearance.BorderSize=0; return b; }
        internal void ShowPage(int index) {
            foreach(Control page in workspace.Controls) page.Visible = (int)page.Tag == index;
            foreach(Control container in Controls) foreach(Control c in container.Controls) if(c is Button && c.Tag is int) { c.BackColor=(int)c.Tag==index?Color.FromArgb(220,232,249):Color.FromArgb(238,241,245); c.ForeColor=(int)c.Tag==index?blue:ink; }
        }
        void SetActionsEnabled(bool enabled) { if(actions != null) foreach(Control c in actions) c.Enabled = enabled; if(trayMenu != null) trayMenu.Enabled = enabled; }
        void SaveConfiguration() { Configuration c; try { c=ReadForm(); Store.Validate(c); } catch(Exception e) { MessageBox.Show(this,e.Message,"请检查配置"); return; } Act(delegate { Installation.Install(c); }); }
        void LoadAdvanced(Configuration c) { wired.Checked=c.Wired; adapter.SelectedIndex=c.Adapter=="form"?1:0; loginPath.Text=c.LoginPath; userField.Text=c.UsernameField; passField.Text=c.PasswordField; extra.Text=c.ExtraFields; probeUrl.Text=c.ProbeUrl; probeExpected.Text=c.ProbeExpected; }
        void ExportDiagnostics() {
            using(var dialog = new SaveFileDialog { Filter="诊断报告|*.txt", FileName="CampusAutoLogin-diagnostics.txt" }) {
                if(dialog.ShowDialog(this)!=DialogResult.OK) return;
                try { File.WriteAllText(dialog.FileName, "CampusAutoLogin " + typeof(Store).Assembly.GetName().Version + "\r\nWindows " + Environment.OSVersion.Version + "\r\n" + status.Text + "\r\n诊断不包含配置、账号、密码或原始网络响应。\r\n", System.Text.Encoding.UTF8); MessageBox.Show(this,"已导出版本与服务状态（不含凭据及日志）。"); } catch(Exception e) { MessageBox.Show(this,e.Message); }
            }
        }
        internal static string ReadLogTail(string path) {
            using(var file = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite | FileShare.Delete)) {
                bool partial=file.Length>32768; if(partial)file.Seek(-32768,SeekOrigin.End);
                using(var reader=new StreamReader(file,System.Text.Encoding.UTF8,true)) { if(partial)reader.ReadLine(); return String.Join(Environment.NewLine,reader.ReadToEnd().Split(new[]{"\r\n","\n"},StringSplitOptions.None).Reverse().Take(60).Reverse()); }
            }
        }
    }
}
