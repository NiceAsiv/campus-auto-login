using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Security.AccessControl;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Xml;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using System.Threading.Tasks;

[assembly: System.Reflection.AssemblyTitle("校园网自动连接")]

namespace CampusAutoLogin {
    public sealed class Configuration {
        public string Ssid = "XJTUEIE_5G";
        public string WifiMode = "saved";
        public string WifiPassword = "";
        public string Username = "";
        public string Password = "";
        public string PortalUrl = "http://10.182.0.3:8080/portal?ssid=XJTUEIE_5G&url=http%3A%2F%2Fwww.msftconnecttest.com%2Fredirect";
        public int Interval = 30;
        public bool Wired = false;
        public string Adapter = "portalserver";
        public string LoginPath = "/login";
        public string UsernameField = "username";
        public string PasswordField = "password";
        public string ExtraFields = "{}";
        public string ProbeUrl = "";
        public string ProbeExpected = "";
    }
    public static class Store {
        public const string ServiceName = "CampusAutoLogin";
        public static string DataDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), ServiceName); } }
        public static string InstallDir {
            get {
                string registered = null;
                using (RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32))
                using (RegistryKey key = machine.OpenSubKey(@"SOFTWARE\CampusAutoLogin")) {
                    if (key != null) registered = key.GetValue("InstallDir") as string;
                }
                return ResolveInstallDirectory(registered, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), ServiceName));
            }
        }
        public static string ResolveInstallDirectory(string registered, string fallback) {
            string directory = String.IsNullOrWhiteSpace(registered) ? fallback : registered;
            if (!Path.IsPathRooted(directory) || directory.StartsWith(@"\\") || directory.Length < 3 || directory[1] != ':' || (directory[2] != '\\' && directory[2] != '/'))
                throw new InvalidOperationException("安装路径必须是本机磁盘上的绝对路径。");
            directory = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (directory.Length <= 2) throw new InvalidOperationException("不能将磁盘根目录作为安装目录。");
            return directory;
        }
        public static void SecureInstallationDirectory() {
            RequireAdmin();
            string directory = InstallDir;
            DirectorySecurity acl = new DirectorySecurity();
            acl.SetAccessRuleProtection(true, false);
            acl.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
            foreach (WellKnownSidType id in new [] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
                acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(id, null), FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            Directory.SetAccessControl(directory, acl);
        }
        public static string ConfigFile { get { return Path.Combine(DataDir, "config.json"); } }
        public static string ExeFile { get { return Path.Combine(InstallDir, "CampusAutoLogin.exe"); } }
        public static string WorkerFile { get { return Path.Combine(InstallDir, "portal.ps1"); } }
        public static string StatusFile { get { return Path.Combine(DataDir, "status.txt"); } }
        public static JavaScriptSerializer Json = new JavaScriptSerializer();
        public static bool IsAdmin { get { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } }
        public static void RequireAdmin() { if (!IsAdmin) throw new InvalidOperationException("请以管理员身份运行配置程序。"); }
        public static void PrepareDirectory() {
            RequireAdmin();
            Directory.CreateDirectory(DataDir);
            DirectorySecurity acl = new DirectorySecurity();
            acl.SetAccessRuleProtection(true, false);
            foreach (WellKnownSidType id in new [] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid }) {
                SecurityIdentifier sid = new SecurityIdentifier(id, null);
                acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            }
            Directory.SetAccessControl(DataDir, acl);
        }
        public static string Protect(string value) {
            return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value ?? ""), null, DataProtectionScope.LocalMachine));
        }
        public static string Unprotect(string value) {
            return String.IsNullOrEmpty(value) ? "" : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value), null, DataProtectionScope.LocalMachine));
        }
        public static Configuration Load() {
            Configuration c = Json.Deserialize<Configuration>(File.ReadAllText(ConfigFile, Encoding.UTF8));
            c.Password = Unprotect(c.Password); c.WifiPassword = Unprotect(c.WifiPassword);
            Validate(c); return c;
        }
        public static void Save(Configuration c) {
            Validate(c); PrepareDirectory();
            Configuration stored = Json.Deserialize<Configuration>(Json.Serialize(c));
            stored.Password = Protect(c.Password); stored.WifiPassword = Protect(c.WifiPassword);
            string temp = ConfigFile + ".new";
            File.WriteAllText(temp, Json.Serialize(stored), new UTF8Encoding(false));
            if (File.Exists(ConfigFile)) File.Replace(temp, ConfigFile, null); else File.Move(temp, ConfigFile);
        }
        public static void Validate(Configuration c) {
            if (c == null || (!c.Wired && String.IsNullOrWhiteSpace(c.Ssid)) || Encoding.UTF8.GetByteCount(c.Ssid ?? "") > 32)
                throw new ArgumentException("Wi-Fi 名称必填，且 UTF-8 长度不能超过 32 字节。");
            if (!new [] { "saved", "open", "wpa2", "wpa3" }.Contains(c.WifiMode)) throw new ArgumentException("Wi-Fi 安全类型无效。");
            if (!c.Wired && (c.WifiMode == "wpa2" || c.WifiMode == "wpa3") && (c.WifiPassword.Length < 8 || c.WifiPassword.Length > 63 || c.WifiPassword.Any(ch => ch < 32 || ch > 126)))
                throw new ArgumentException("Wi-Fi 密码请填写 8–63 位可打印 ASCII 字符，或选择使用 Windows 已保存配置。");
            if (String.IsNullOrWhiteSpace(c.Username) || String.IsNullOrEmpty(c.Password)) throw new ArgumentException("请填写网页认证账号和密码。");
            if (!String.IsNullOrWhiteSpace(c.PortalUrl)) {
                Uri uri;
                if (!Uri.TryCreate(c.PortalUrl, UriKind.Absolute, out uri) || (uri.Scheme != "http" && uri.Scheme != "https") || !String.IsNullOrEmpty(uri.UserInfo))
                    throw new ArgumentException("认证地址必须是完整的 http:// 或 https:// 地址，不能含用户名密码。");
            }
            if (c.Interval < 15 || c.Interval > 3600) throw new ArgumentException("检测间隔须为 15–3600 秒。");
            if (c.Adapter != "portalserver" && c.Adapter != "form") throw new ArgumentException("认证适配器无效。");
            if (c.Adapter == "form") {
                if (String.IsNullOrWhiteSpace(c.PortalUrl)) throw new ArgumentException("自定义表单需要手动指定认证页面地址。");
                if (String.IsNullOrWhiteSpace(c.LoginPath) || !c.LoginPath.StartsWith("/") || c.LoginPath.StartsWith("//") || c.LoginPath.Contains("\\")) throw new ArgumentException("登录路径须以单个 / 开头，且必须位于认证网站同一源。");
                if (String.IsNullOrWhiteSpace(c.UsernameField) || String.IsNullOrWhiteSpace(c.PasswordField) || c.UsernameField == c.PasswordField) throw new ArgumentException("账号与密码字段名须填写且不能相同。");
                var extra = Json.DeserializeObject(c.ExtraFields ?? "{}") as System.Collections.Generic.Dictionary<string, object>;
                if (extra == null || extra.Any(x => x.Value != null && !(x.Value is string) && !(x.Value is bool) && !(x.Value is ValueType))) throw new ArgumentException("附加参数须为简单 JSON 对象，例如 {\"service\":\"internet\"}。");
                if (extra.ContainsKey(c.UsernameField) || extra.ContainsKey(c.PasswordField)) throw new ArgumentException("附加参数不能覆盖账号密码字段；请勿在其中保存密码。");
                Uri endpoint = new Uri(new Uri(c.PortalUrl), c.LoginPath);
                if (endpoint.GetLeftPart(UriPartial.Authority) != new Uri(c.PortalUrl).GetLeftPart(UriPartial.Authority)) throw new ArgumentException("登录路径不能跨网站。");
            }
            if (!String.IsNullOrWhiteSpace(c.ProbeUrl)) {
                Uri probe;
                if (!Uri.TryCreate(c.ProbeUrl, UriKind.Absolute, out probe) || (probe.Scheme != "http" && probe.Scheme != "https") || probe.UserInfo != "" || String.IsNullOrEmpty(c.ProbeExpected)) throw new ArgumentException("自定义检测须填写 HTTP(S) 地址和完整预期响应文本。");
            }
        }
        public static void Status(string value) {
            try { File.WriteAllText(StatusFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + value, new UTF8Encoding(false)); } catch { }
        }
        public static void LogWorkerFailure(int code, string stderr) {
            // Keep only error identifiers and source line numbers, never raw PowerShell text or credentials.
            Match category = Regex.Match(stderr ?? "", @"FullyQualifiedErrorId\s*:\s*([A-Za-z0-9_.:,\-]+)");
            Match line = Regex.Match(stderr ?? "", @"(?i)portal\.ps1:(\d+)");
            string message = "检测进程退出，退出码 " + code + "；错误标识 " + (category.Success ? category.Groups[1].Value : "unknown") + "；代码行 " + (line.Success ? line.Groups[1].Value : "unknown");
            try { File.AppendAllText(Path.Combine(DataDir, "monitor.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + message + Environment.NewLine, Encoding.UTF8); } catch { }
        }
    }

    public static class NativeWifi {
        static readonly System.Collections.Generic.Dictionary<Guid, DateTime> lastConnect = new System.Collections.Generic.Dictionary<Guid, DateTime>();
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct InterfaceInfo { public Guid Id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description; public int State; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ConnectionParameters {
            public int Mode; [MarshalAs(UnmanagedType.LPWStr)] public string Profile;
            public IntPtr Ssid; public IntPtr DesiredBssidList; public int BssType; public uint Flags;
        }
        [DllImport("wlanapi.dll")] static extern uint WlanOpenHandle(uint version, IntPtr reserved, out uint negotiated, out IntPtr handle);
        [DllImport("wlanapi.dll")] static extern uint WlanCloseHandle(IntPtr handle, IntPtr reserved);
        [DllImport("wlanapi.dll")] static extern uint WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr memory);
        [DllImport("wlanapi.dll")] static extern uint WlanQueryInterface(IntPtr handle, ref Guid id, int opcode, IntPtr reserved, out uint size, out IntPtr data, out int valueType);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern uint WlanSetProfile(IntPtr handle, ref Guid id, uint flags, string xml, string security, bool overwrite, IntPtr reserved, out uint reason);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern uint WlanConnect(IntPtr handle, ref Guid id, ref ConnectionParameters parameters, IntPtr reserved);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern uint WlanGetProfile(IntPtr handle, ref Guid id, string name, IntPtr reserved, out IntPtr xml, ref uint flags, out uint access);
        public static string ProfileName(string ssid) {
            using (SHA256 hash = SHA256.Create()) return "CampusAutoLogin-" + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(ssid))).Replace("-", "").Substring(0, 16);
        }
        public static string BuildProfile(string ssid, string password, string mode) {
            string auth = mode == "open" ? "open" : mode == "wpa3" ? "WPA3SAE" : "WPA2PSK";
            string cipher = mode == "open" ? "none" : "AES";
            string hex = BitConverter.ToString(Encoding.UTF8.GetBytes(ssid)).Replace("-", "");
            string key = mode == "open" ? "" : "<sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial>" + SecurityElement.Escape(password) + "</keyMaterial></sharedKey>";
            return "<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>" + ProfileName(ssid) + "</name><SSIDConfig><SSID><hex>" + hex + "</hex><name>" + SecurityElement.Escape(ssid) + "</name></SSID></SSIDConfig><connectionType>ESS</connectionType><connectionMode>auto</connectionMode><MSM><security><authEncryption><authentication>" + auth + "</authentication><encryption>" + cipher + "</encryption><useOneX>false</useOneX></authEncryption>" + key + "</security></MSM></WLANProfile>";
        }
        static string FindSavedProfile(IntPtr handle, Guid id, string ssid) {
            // Common Windows profiles use their SSID as the profile name. Also support our managed profile.
            foreach (string name in new [] { ssid, ProfileName(ssid) }) {
                uint flags = 0, access; IntPtr xml;
                if (WlanGetProfile(handle, ref id, name, IntPtr.Zero, out xml, ref flags, out access) == 0) {
                    WlanFreeMemory(xml);
                    // LocalSystem cannot rely on a profile that exists only in an interactive user's scope.
                    if ((flags & 2) == 0) return name;
                }
            }
            return null;
        }
        public static bool EnsureConnected(string ssid, string password, string mode) {
            IntPtr handle; uint version;
            uint code = WlanOpenHandle(2, IntPtr.Zero, out version, out handle);
            if (code != 0) throw new InvalidOperationException("无线服务不可用，错误码 " + code + "。请检查 WLAN AutoConfig 服务。");
            try {
                IntPtr list; code = WlanEnumInterfaces(handle, IntPtr.Zero, out list);
                if (code != 0) throw new InvalidOperationException("无法枚举无线网卡，错误码 " + code);
                try {
                    int count = Marshal.ReadInt32(list);
                    int itemSize = Marshal.SizeOf(typeof(InterfaceInfo));
                    InterfaceInfo[] interfaces = new InterfaceInfo[count];
                    bool accessDenied = false;
                    for (int i = 0; i < count; i++) {
                        interfaces[i] = (InterfaceInfo)Marshal.PtrToStructure(IntPtr.Add(list, 8 + i * itemSize), typeof(InterfaceInfo));
                        Guid id = interfaces[i].Id;
                        uint size; int type; IntPtr current;
                        code = WlanQueryInterface(handle, ref id, 7, IntPtr.Zero, out size, out current, out type);
                        if (code == 5) accessDenied = true;
                        if (code == 0) {
                            try {
                                // WLAN_CONNECTION_ATTRIBUTES: state(4), mode(4), profile WCHAR[256], then DOT11_SSID.
                                if (size >= 556 && Marshal.ReadInt32(current) == 1) {
                                    int length = Marshal.ReadInt32(current, 520);
                                    if (length >= 0 && length <= 32) {
                                        byte[] bytes = new byte[length]; Marshal.Copy(IntPtr.Add(current, 524), bytes, 0, length);
                                        if (Encoding.UTF8.GetString(bytes) == ssid) return true;
                                    }
                                }
                            } finally { WlanFreeMemory(current); }
                        }
                    }
                    if (accessDenied) throw new InvalidOperationException("Windows 拒绝读取 Wi-Fi 状态（错误 5），请在系统隐私设置中允许位置服务后重试。");
                    if (count == 0) throw new InvalidOperationException("未发现无线网卡，请检查网卡、飞行模式和无线开关。");
                    uint lastCode = 0;
                    foreach (InterfaceInfo info in interfaces) {
                        Guid id = info.Id;
                        DateTime last;
                        // Give an in-flight association time to finish; repeated WlanConnect can restart it.
                        if (lastConnect.TryGetValue(id, out last) && DateTime.UtcNow - last < TimeSpan.FromSeconds(45)) return false;
                        string profile;
                        if (mode == "saved") {
                            profile = FindSavedProfile(handle, id, ssid);
                            if (profile == null) { lastCode = 1168; continue; }
                        } else {
                            profile = ProfileName(ssid); uint reason;
                            code = WlanSetProfile(handle, ref id, 0, BuildProfile(ssid, password, mode), null, true, IntPtr.Zero, out reason);
                            if (code != 0) { lastCode = code; continue; }
                        }
                        ConnectionParameters p = new ConnectionParameters { Mode = 0, Profile = profile, BssType = 1 };
                        code = WlanConnect(handle, ref id, ref p, IntPtr.Zero);
                        if (code == 0) { lastConnect[id] = DateTime.UtcNow; return false; }
                        lastCode = code;
                    }
                    throw new InvalidOperationException(lastCode == 1168 ? "找不到系统范围的 Wi-Fi 配置，请选择开放网络或填写 Wi-Fi 密码后重新保存。" : "连接 Wi-Fi 失败，错误码 " + lastCode);
                } finally { WlanFreeMemory(list); }
            } finally { WlanCloseHandle(handle, IntPtr.Zero); }
        }
    }

    static class Installation {
        internal static bool Exists() { return ServiceController.GetServices().Any(x => x.ServiceName == Store.ServiceName); }
        internal static void Sc(string args) {
            using (Process p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "sc.exe"), args) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            })) {
                string output = p.StandardOutput.ReadToEnd(); string error = p.StandardError.ReadToEnd(); p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException("服务操作失败（" + p.ExitCode + "）：" + output + error);
            }
        }
        internal static void Stop() {
            Store.RequireAdmin();
            if (!Exists()) return;
            using (ServiceController service = new ServiceController(Store.ServiceName)) {
                if (service.Status != ServiceControllerStatus.Stopped) {
                    if (service.Status != ServiceControllerStatus.StopPending) service.Stop();
                    service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20));
                }
            }
        }
        internal static void Start() {
            Store.RequireAdmin();
            using (ServiceController service = new ServiceController(Store.ServiceName)) {
                service.Refresh();
                if (service.Status == ServiceControllerStatus.Running) Stop();
                string paused = Path.Combine(Store.DataDir, "paused");
                if (File.Exists(paused)) File.Delete(paused);
                service.Start(); service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
            }
        }
        internal static void Install(Configuration config) {
            Store.RequireAdmin(); Stop(); Store.Save(config);
            Directory.CreateDirectory(Store.InstallDir);
            string source = System.Reflection.Assembly.GetExecutingAssembly().Location;
            if (!String.Equals(source, Store.ExeFile, StringComparison.OrdinalIgnoreCase)) File.Copy(source, Store.ExeFile, true);
            using (Stream resource = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("portal.ps1"))
            using (FileStream file = File.Create(Store.WorkerFile)) resource.CopyTo(file);
            string bin = "\\\"" + Store.ExeFile + "\\\" --service";
            if (Exists()) Sc("config " + Store.ServiceName + " binPath= \"" + bin + "\" start= auto obj= LocalSystem depend= WlanSvc");
            else Sc("create " + Store.ServiceName + " binPath= \"" + bin + "\" start= auto obj= LocalSystem depend= WlanSvc DisplayName= \"Campus Wi-Fi Auto Login\"");
            Sc("description " + Store.ServiceName + " \"Monitor configured Wi-Fi and automatically authenticate the captive portal.\"");
            Sc("failure " + Store.ServiceName + " reset= 86400 actions= restart/30000/restart/60000/restart/120000");
            // SCM restarts on unexpected service process termination. Credential rejection remains paused.
            Start();
            string oldStartup = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "XJTUEIE-AutoLogin.vbs");
            if (File.Exists(oldStartup)) File.Delete(oldStartup);
            string oldCredential = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XJTUEIE-AutoLogin", "credential.xml");
            if (File.Exists(oldCredential)) File.Delete(oldCredential);
            Store.Status("服务已安装，正在启动检测。");
        }
        internal static void Remove() {
            Store.RequireAdmin(); Stop();
            if (Exists()) Sc("delete " + Store.ServiceName);
            foreach (string file in new [] { Store.ConfigFile, Store.ConfigFile + ".new" }) if (File.Exists(file)) File.Delete(file);
            Store.Status("服务已卸载，保存的认证账号和密码已删除。");
        }
    }

    public sealed class MonitorService : ServiceBase {
        Thread worker; volatile bool stopping; Process child;
        public MonitorService() { ServiceName = Store.ServiceName; CanStop = true; CanShutdown = true; AutoLog = true; }
        protected override void OnStart(string[] args) {
            stopping = false;
            worker = new Thread(Supervise) { IsBackground = true }; worker.Start();
        }
        void Supervise() {
            if (File.Exists(Path.Combine(Store.DataDir, "paused"))) { Store.Status("认证已暂停，请检查账号密码后点击“启动 / 重试”。"); return; }
            while (!stopping) {
                try {
                    Store.Status("后台检测已启动。");
                    string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
                    Process p = new Process();
                    p.StartInfo = new ProcessStartInfo(powershell, "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + Store.WorkerFile + "\" -ServiceMode") {
                        UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Store.InstallDir,
                        RedirectStandardOutput = true, RedirectStandardError = true
                    };
                    StringBuilder errors = new StringBuilder();
                    p.OutputDataReceived += delegate { };
                    p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null) lock (errors) { if (errors.Length < 12000) errors.AppendLine(e.Data); } };
                    lock (this) { if (stopping) { p.Dispose(); return; } child = p; p.Start(); }
                    p.BeginOutputReadLine(); p.BeginErrorReadLine(); p.WaitForExit();
                    int code = p.ExitCode;
                    lock (this) { child = null; } p.Dispose();
                    if (stopping) return;
                    if (code == 0) { Store.Status("认证已暂停，请检查账号密码后点击“启动 / 重试”。"); return; }
                    Store.LogWorkerFailure(code, errors.ToString());
                    Store.Status("检测进程异常结束，将在 60 秒后恢复。请查看日志。");
                } catch { if (stopping) return; Store.Status("启动检测进程失败，将在 60 秒后恢复。"); }
                for (int i = 0; i < 60 && !stopping; i++) Thread.Sleep(1000);
            }
        }
        protected override void OnStop() {
            stopping = true;
            lock (this) { if (child != null) { try { if (!child.HasExited) child.Kill(); } catch { } } }
            if (worker != null) worker.Join(10000);
            Store.Status("服务已停止。");
        }
        protected override void OnShutdown() { OnStop(); }
    }

    sealed partial class SettingsForm : Form {
        TextBox ssid = new TextBox(), wifiPassword = new TextBox(), username = new TextBox(), password = new TextBox(), portal = new TextBox();
        ComboBox mode = new ComboBox(); NumericUpDown interval = new NumericUpDown();
        Label status = new Label(); TextBox logs = new TextBox(); System.Windows.Forms.Timer timer;
        bool busy, exitRequested, notified;
        readonly bool previewMode;
        NotifyIcon tray;
        ContextMenuStrip trayMenu;
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        internal static readonly uint RestoreMessage = RegisterWindowMessage("CampusAutoLogin.ShowSettings.v1");
        public SettingsForm(bool preview) {
            previewMode = preview;
            using (Stream iconStream = typeof(SettingsForm).Assembly.GetManifestResourceStream("app.ico")) Icon = new Icon(iconStream);
            BuildModernInterface();
            trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("打开配置", null, delegate { RestoreFromTray(); });
            trayMenu.Items.Add("启动 / 重试", null, delegate { Act(Installation.Start); });
            trayMenu.Items.Add("停止检测", null, delegate { Act(Installation.Stop); });
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("彻底退出（停止检测）", null, delegate { ExitCompletely(); });
            tray = new NotifyIcon { Icon = Icon, Text = "校园网自动连接", ContextMenuStrip = trayMenu, Visible = !preview };
            tray.DoubleClick += delegate { RestoreFromTray(); };
            Resize += delegate { if (WindowState == FormWindowState.Minimized) HideToTray(); };
            mode.SelectedIndexChanged += delegate { wifiPassword.Enabled = mode.SelectedIndex >= 2; };
            wifiPassword.Enabled = false;
            if (!preview && File.Exists(Store.ConfigFile)) {
                try { Configuration c = Store.Load(); ssid.Text = c.Ssid; mode.SelectedIndex = Array.IndexOf(new [] { "saved", "open", "wpa2", "wpa3" }, c.WifiMode); wifiPassword.Text = c.WifiPassword; username.Text = c.Username; password.Text = c.Password; portal.Text = c.PortalUrl; interval.Value = c.Interval; LoadAdvanced(c); }
                catch { status.Text = "无法读取旧配置，请重新填写并保存。"; }
            }
            if (preview) { status.Text = "服务未安装 · 填写配置后点击“保存并启用服务”"; logs.Text = "运行日志将在这里显示。"; }
            else {
                RefreshStatus(); timer = new System.Windows.Forms.Timer { Interval = 2500 }; timer.Tick += delegate { if (!busy) RefreshStatus(); }; timer.Start();
            }
        }
        void AddLabel(string text, int x, int y, int w, int h) { Controls.Add(new Label { Text = text, Location = new Point(x, y), Size = new Size(w, h), ForeColor = Color.FromArgb(75, 88, 105) }); }
        void Field(TextBox box, int x, int y, int w) { box.SetBounds(x, y, w, 29); Controls.Add(box); }
        Button ButtonAt(string text, int x, int y, int w) { Button b = new Button { Text = text, Location = new Point(x, y), Size = new Size(w, 39), FlatStyle = FlatStyle.Flat }; Controls.Add(b); return b; }
        Configuration ReadForm() { return new Configuration { Ssid = ssid.Text.Trim(), WifiMode = new [] { "saved", "open", "wpa2", "wpa3" }[mode.SelectedIndex], WifiPassword = wifiPassword.Text, Username = username.Text.Trim(), Password = password.Text, PortalUrl = portal.Text.Trim(), Interval = (int)interval.Value, Wired = wired.Checked, Adapter = adapter.SelectedIndex == 1 ? "form" : "portalserver", LoginPath = loginPath.Text.Trim(), UsernameField = userField.Text.Trim(), PasswordField = passField.Text.Trim(), ExtraFields = extra.Text.Trim(), ProbeUrl = probeUrl.Text.Trim(), ProbeExpected = probeExpected.Text }; }
        async void Act(Action action) {
            if (busy) return;
            busy = true; UseWaitCursor = true;
            SetActionsEnabled(false);
            try { await Task.Run(action); if (!IsDisposed) RefreshStatus(); }
            catch (Exception e) { MessageBox.Show(this, e.Message, "操作未完成", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally { if (!IsDisposed) { UseWaitCursor = false; SetActionsEnabled(true); } busy = false; }
        }
        void RefreshStatus() {
            try {
                string serviceStatus = "未安装";
                if (Installation.Exists()) using (ServiceController s = new ServiceController(Store.ServiceName)) { serviceStatus = s.Status == ServiceControllerStatus.Running ? "运行中" : s.Status == ServiceControllerStatus.Stopped ? "已停止" : s.Status.ToString(); }
                bool paused = File.Exists(Path.Combine(Store.DataDir, "paused"));
                serviceBadge.Text = paused ? "●  认证已暂停 · 请检查账号后重试" : "●  服务" + serviceStatus;
                serviceBadge.ForeColor = paused ? Color.FromArgb(183,106,14) : blue;
                status.Text = "系统服务：" + serviceStatus + (paused ? " · 检测已暂停" : "") + "\n" + (File.Exists(Store.StatusFile) ? File.ReadAllText(Store.StatusFile, Encoding.UTF8) : "填写配置并保存后启用。");
                string path = Path.Combine(Store.DataDir, "monitor.log");
                if (File.Exists(path)) { string text = ReadLogTail(path); if (text != logs.Text) { logs.Text = text; logs.SelectionStart = logs.TextLength; logs.ScrollToCaret(); } }
            } catch { }
        }
        void HideToTray() {
            Hide();
            if (!previewMode && !notified) {
                tray.ShowBalloonTip(2500, "已隐藏到后台", "网络检测继续运行。双击托盘图标恢复；右键菜单可彻底退出。", ToolTipIcon.Info);
                notified = true;
            }
        }
        internal void RestoreFromTray() { Show(); WindowState = FormWindowState.Normal; ShowInTaskbar = true; BringToFront(); Activate(); }
        async void ExitCompletely() {
            if (busy) return;
            busy = true;
            try { await Task.Run((Action)Installation.Stop); }
            catch (Exception e) { MessageBox.Show(this, "未能停止后台检测，程序仍保留在托盘。\n" + e.Message, "无法彻底退出", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            finally { busy = false; }
            exitRequested = true; Close();
        }
        protected override void OnFormClosing(FormClosingEventArgs e) {
            if (!exitRequested && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; HideToTray(); return; }
            base.OnFormClosing(e);
        }
        protected override void WndProc(ref Message m) {
            if (m.Msg == RestoreMessage) { RestoreFromTray(); return; }
            base.WndProc(ref m);
        }
        protected override void Dispose(bool disposing) {
            if (disposing) {
                if (timer != null) timer.Dispose();
                if (tray != null) { tray.Visible = false; tray.Dispose(); }
                if (trayMenu != null) trayMenu.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    static class Program {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string className, string title);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        [STAThread] static int Main(string[] args) {
            if (args.Contains("--service")) { ServiceBase.Run(new MonitorService()); return 0; }
            if (args.Length == 2 && args[0] == "--selftest") return SelfTest.Run(args[1]);
            if (args.Length == 1 && new [] { "--stop-service", "--upgrade-service", "--uninstall-service", "--secure-install" }.Contains(args[0])) {
                try {
                    Store.RequireAdmin();
                    if (args[0] == "--stop-service") Installation.Stop();
                    else if (args[0] == "--uninstall-service") Installation.Remove();
                    else if (args[0] == "--secure-install") Store.SecureInstallationDirectory();
                    else if (File.Exists(Store.ConfigFile)) Installation.Install(Store.Load());
                    return 0;
                } catch { return 1; }
            }
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length == 2 && new [] { "--render", "--render-advanced", "--render-status" }.Contains(args[0])) {
                using (SettingsForm form = new SettingsForm(true)) { form.Show(); form.ShowPage(args[0]=="--render-advanced"?1:args[0]=="--render-status"?2:0); Application.DoEvents(); using (Bitmap b = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(b, new Rectangle(Point.Empty, form.Size)); b.Save(args[1]); } } return 0;
            }
            if (!Store.IsAdmin) {
                try { Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location) { Verb = "runas", UseShellExecute = true }); return 0; }
                catch { MessageBox.Show("安装或管理开机常驻服务需要 Windows 管理员授权。请右键程序，选择“以管理员身份运行”。", "需要管理员权限"); return 1; }
            }
            bool created;
            using (Mutex settingsMutex = new Mutex(true, "Local\\CampusAutoLogin.Settings", out created)) {
                if (!created) {
                    IntPtr window = FindWindow(null, "校园网自动连接 · 后台服务");
                    if (window != IntPtr.Zero) PostMessage(window, SettingsForm.RestoreMessage, IntPtr.Zero, IntPtr.Zero);
                    return 0;
                }
                try { Application.Run(new SettingsForm(false)); } finally { settingsMutex.ReleaseMutex(); }
            }
            return 0;
        }
    }

    static class SelfTest {
        static int count; static StringBuilder report = new StringBuilder();
        static void Check(bool condition, string name) { if (!condition) throw new Exception(name); count++; report.AppendLine("PASS " + name); }
        public static int Run(string output) {
            try {
                Configuration c = new Configuration { Username = "test", Password = "dummy" }; Store.Validate(c);
                Check(true, "default configuration valid");
                string secret = "dummy-p&a+密碼";
                Check(Store.Unprotect(Store.Protect(secret)) == secret, "machine DPAPI roundtrip");
                Check(!Store.Protect(secret).Contains(secret), "protected data excludes plaintext");
                var oldConfig=Store.Json.Deserialize<Configuration>("{\"Ssid\":\"test\",\"Username\":\"user\",\"Password\":\"dummy\"}");
                Store.Validate(oldConfig); Check(oldConfig.Adapter=="portalserver" && !oldConfig.Wired, "old configuration retains compatible defaults");
                var formConfig=new Configuration { Wired=true, Ssid="", Username="dummy", Password="dummy", Adapter="form", PortalUrl="https://portal.example.edu/auth", LoginPath="/api/login" };
                Store.Validate(formConfig); Check(true,"wired custom form configuration accepts empty SSID");
                formConfig.ExtraFields="{\"password\":\"override\"}";
                bool overrideRejected=false; try { Store.Validate(formConfig); } catch(ArgumentException) { overrideRejected=true; } Check(overrideRejected,"extra fields cannot override credentials");
                formConfig.ExtraFields="{}"; formConfig.LoginPath="//elsewhere.example/login";
                bool crossRejected=false; try { Store.Validate(formConfig); } catch(ArgumentException) { crossRejected=true; } Check(crossRejected,"form endpoint rejects scheme-relative origins");
                formConfig.LoginPath="/login"; formConfig.ProbeUrl="https://example.edu/test";
                bool probeRejected=false; try { Store.Validate(formConfig); } catch(ArgumentException) { probeRejected=true; } Check(probeRejected,"custom probe requires expected response text");
                foreach (string mode in new [] { "open", "wpa2", "wpa3" }) {
                    string xml = NativeWifi.BuildProfile("SSID<&中文", "abc&<>123", mode);
                    XmlDocument doc = new XmlDocument(); doc.LoadXml(xml);
                    XmlNamespaceManager ns = new XmlNamespaceManager(doc.NameTable); ns.AddNamespace("w", "http://www.microsoft.com/networking/WLAN/profile/v1");
                    Check(doc.SelectSingleNode("//w:SSID/w:name", ns).InnerText == "SSID<&中文", "profile XML SSID escaping " + mode);
                    Check(mode == "open" ? !xml.Contains("sharedKey") : doc.SelectSingleNode("//w:keyMaterial", ns).InnerText == "abc&<>123", "profile XML password " + mode);
                }
                c.PortalUrl = ""; Store.Validate(c); Check(true, "portal URL optional");
                foreach (string url in new [] { "file:///C:/secret", "http://user:password@10.0.0.1/", "not a URL" }) {
                    bool rejected = false; c.PortalUrl = url; try { Store.Validate(c); } catch (ArgumentException) { rejected = true; } Check(rejected, "reject invalid portal URL");
                }
                c.PortalUrl = ""; c.WifiMode = "wpa2"; c.WifiPassword = "short";
                bool invalid = false; try { Store.Validate(c); } catch (ArgumentException) { invalid = true; } Check(invalid, "reject short Wi-Fi password");
                c.WifiPassword = "12345678"; Store.Validate(c); Check(true, "accept WPA2 configuration");
                c.Ssid = new string('中', 11); invalid = false; try { Store.Validate(c); } catch (ArgumentException) { invalid = true; } Check(invalid, "SSID length measured in UTF8 bytes");
                Check(NativeWifi.ProfileName("test") == NativeWifi.ProfileName("test") && NativeWifi.ProfileName("test") != NativeWifi.ProfileName("other"), "stable per-SSID managed profile name");
                string defaultDirectory = @"C:\Program Files\CampusAutoLogin";
                Check(Store.ResolveInstallDirectory(null, defaultDirectory) == defaultDirectory, "legacy install path retained without registration");
                Check(Store.ResolveInstallDirectory(@"D:\应用程序\Campus Auto Login\", defaultDirectory) == @"D:\应用程序\Campus Auto Login", "custom install path supports spaces and Unicode");
                Check(Store.ResolveInstallDirectory(@"D:\Tools\CampusAutoLogin", defaultDirectory) != defaultDirectory, "registered install directory overrides Program Files");
                foreach (string invalidPath in new [] { @"D:\", @"D:relative", @"relative\app", @"\\server\share\app" }) {
                    bool rejected = false; try { Store.ResolveInstallDirectory(invalidPath, defaultDirectory); } catch (InvalidOperationException) { rejected = true; }
                    Check(rejected, "reject unsafe or ambiguous install directory");
                }
                using (SettingsForm form = new SettingsForm(true)) {
                    ComboBox combo = form.Controls.Find("wifiMode", true).OfType<ComboBox>().Single();
                    Check(combo.SelectedIndex == 0 && combo.Text.Contains("Windows"), "GUI initial Wi-Fi mode selected");
                    form.Show(); Application.DoEvents();
                    form.WindowState = FormWindowState.Minimized; Application.DoEvents();
                    Check(!form.Visible && !form.IsDisposed, "minimize hides window while preserving application");
                    form.RestoreFromTray(); Application.DoEvents();
                    Check(form.Visible && form.WindowState == FormWindowState.Normal, "tray restore reopens configuration");
                    form.Close(); Application.DoEvents();
                    Check(!form.Visible && !form.IsDisposed, "close button hides without disposing configuration");
                }
                report.AppendLine("All " + count + " tests passed."); File.WriteAllText(output, report.ToString()); return 0;
            } catch (Exception e) { report.AppendLine("FAIL " + e); File.WriteAllText(output, report.ToString()); return 1; }
        }
    }
}
