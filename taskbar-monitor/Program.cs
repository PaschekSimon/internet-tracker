using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RouterTaskbarMonitor
{
    // Metric Options Enum
    public enum MetricType
    {
        DownloadSpeed,
        UploadSpeed,
        CombinedSpeed,
        RsrpSignal,
        RsrqSignal,
        CombinedSignal,
        RssiAndBand,
        ConnectedClients,
        RouterUptime,
        WanIpAddress,
        CarrierAggregation
    }

    public enum LinkState
    {
        Connecting,
        Online,
        Problem
    }

    public class AppConfig
    {
        public string RouterUrl { get; set; }
        public string RouterPassword { get; set; }
        public int RefreshIntervalSeconds { get; set; }
        public MetricType Line1Metric { get; set; }
        public MetricType Line2Metric { get; set; }
        public bool ShowTaskbarBar { get; set; }
        public int WindowX { get; set; }
        public int WindowY { get; set; }
        public bool StartWithWindows { get; set; }

        public AppConfig()
        {
            RouterUrl = "http://192.168.0.1";
            RouterPassword = Environment.GetEnvironmentVariable("ROUTER_PASSWORD") ?? "";
            RefreshIntervalSeconds = 2;
            Line1Metric = MetricType.CombinedSpeed;
            Line2Metric = MetricType.CombinedSignal;
            ShowTaskbarBar = true;
            WindowX = -1; // Default auto-position near taskbar
            WindowY = -1;
            StartWithWindows = false;
        }

        public static string ConfigPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RouterTaskbarMonitor");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return Path.Combine(dir, "config.json");
            }
        }

        public static AppConfig Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    string json = File.ReadAllText(ConfigPath);
                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    AppConfig cfg = serializer.Deserialize<AppConfig>(json);
                    if (cfg != null) return cfg;
                }
            }
            catch { }
            return new AppConfig();
        }

        public void Save()
        {
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                string json = serializer.Serialize(this);
                File.WriteAllText(ConfigPath, json);
            }
            catch { }
        }
    }

    public class RouterMetrics
    {
        public bool IsConnected { get; set; }
        public string ErrorMessage { get; set; }

        public double RxBytesPerSec { get; set; }
        public double TxBytesPerSec { get; set; }
        public int Rsrp { get; set; }
        public double Rsrq { get; set; }
        public int Rssi { get; set; }
        public string Band { get; set; }
        public string CaStatus { get; set; }
        public int ConnectedClients { get; set; }
        public int UptimeSeconds { get; set; }
        public string WanIp { get; set; }
        public string NetworkType { get; set; }

        // True until the first poll has finished: the bar shows "Connecting", not a problem.
        public bool IsPending { get; set; }

        public LinkState State
        {
            get
            {
                if (IsConnected) return LinkState.Online;
                return IsPending ? LinkState.Connecting : LinkState.Problem;
            }
        }

        // Signal strength as 1-4 bars from RSRP; 4 when the router reports none.
        public int SignalBars
        {
            get
            {
                if (Rsrp == 0 || Rsrp >= -85) return 4;
                if (Rsrp >= -95) return 3;
                if (Rsrp >= -105) return 2;
                return 1;
            }
        }

        public RouterMetrics()
        {
            IsConnected = false;
            IsPending = true;
            ErrorMessage = "Connecting";
            Band = "N/A";
            CaStatus = "Off";
            WanIp = "N/A";
            NetworkType = "N/A";
        }

        public string FormatSpeed(double bytesPerSec)
        {
            double bitsPerSec = bytesPerSec * 8;
            if (bitsPerSec >= 10000000) // >= 10 Mbps
                return string.Format("{0:F1} Mb/s", bitsPerSec / 1000000.0);
            if (bitsPerSec >= 1000000) // >= 1 Mbps
                return string.Format("{0:F2} Mb/s", bitsPerSec / 1000000.0);
            if (bytesPerSec >= 1024 * 1024)
                return string.Format("{0:F1} MB/s", bytesPerSec / (1024.0 * 1024.0));
            if (bytesPerSec >= 1024)
                return string.Format("{0:F0} KB/s", bytesPerSec / 1024.0);
            return string.Format("{0:F0} B/s", bytesPerSec);
        }

        public string FormatUptime(int seconds)
        {
            TimeSpan t = TimeSpan.FromSeconds(seconds);
            if (t.TotalHours >= 1)
                return string.Format("{0:D2}:{1:D2}:{2:D2}", (int)t.TotalHours, t.Minutes, t.Seconds);
            return string.Format("{0:D2}:{1:D2}", t.Minutes, t.Seconds);
        }

        public string GetMetricValue(MetricType metric)
        {
            if (!IsConnected) return ErrorMessage;

            switch (metric)
            {
                case MetricType.DownloadSpeed:
                    return string.Format("↓ {0}", FormatSpeed(RxBytesPerSec));
                case MetricType.UploadSpeed:
                    return string.Format("↑ {0}", FormatSpeed(TxBytesPerSec));
                case MetricType.CombinedSpeed:
                    return string.Format("↓ {0}   ↑ {1}", FormatSpeed(RxBytesPerSec), FormatSpeed(TxBytesPerSec));
                case MetricType.RsrpSignal:
                    return string.Format("RSRP {0} dBm", Rsrp);
                case MetricType.RsrqSignal:
                    return string.Format("RSRQ {0:F1} dB", Rsrq);
                case MetricType.CombinedSignal:
                    return string.Format("RSRP {0} · RSRQ {1:F1}", Rsrp, Rsrq);
                case MetricType.RssiAndBand:
                    return string.Format("{0} · {1} dBm", Band, Rssi);
                case MetricType.ConnectedClients:
                    return string.Format(ConnectedClients == 1 ? "{0} device" : "{0} devices", ConnectedClients);
                case MetricType.RouterUptime:
                    return string.Format("Up {0}", FormatUptime(UptimeSeconds));
                case MetricType.WanIpAddress:
                    return string.Format("WAN {0}", WanIp);
                case MetricType.CarrierAggregation:
                    return string.Format("CA {0}", CaStatus.ToLowerInvariant());
                default:
                    return "N/A";
            }
        }
    }

    public class RouterApiClient
    {
        private readonly AppConfig _config;
        private bool _isLoggedIn = false;
        private string _cookieHeader = null;

        public RouterApiClient(AppConfig config)
        {
            _config = config;
        }

        public void ResetSession()
        {
            _isLoggedIn = false;
            _cookieHeader = null;
        }

        private static string ComputePasswordHash(string rawPassword)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(rawPassword);
            string base64 = Convert.ToBase64String(bytes);

            using (SHA256 sha = SHA256.Create())
            {
                byte[] hashBytes = sha.ComputeHash(Encoding.UTF8.GetBytes(base64));
                StringBuilder sb = new StringBuilder();
                foreach (byte b in hashBytes) sb.Append(b.ToString("X2"));
                return sb.ToString();
            }
        }

        public bool Login()
        {
            try
            {
                string hashedPwd = ComputePasswordHash(_config.RouterPassword);
                string postData = string.Format("isTest=false&goformId=LOGIN&password={0}", hashedPwd);
                byte[] data = Encoding.UTF8.GetBytes(postData);

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(_config.RouterUrl + "/goform/goform_set_cmd_process");
                req.Method = "POST";
                req.ContentType = "application/x-www-form-urlencoded; charset=UTF-8";
                req.Accept = "application/json, text/javascript, */*; q=0.01";
                req.Referer = _config.RouterUrl + "/index.html";
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/151.0.0.0 Safari/537.36";
                req.Headers.Add("Origin", _config.RouterUrl);
                req.Headers.Add("X-Requested-With", "XMLHttpRequest");
                req.Timeout = 4000;

                using (Stream stream = req.GetRequestStream())
                {
                    stream.Write(data, 0, data.Length);
                }

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    string rawSetCookie = resp.Headers["Set-Cookie"];
                    if (!string.IsNullOrEmpty(rawSetCookie))
                    {
                        string[] parts = rawSetCookie.Split(';');
                        if (parts.Length > 0)
                        {
                            _cookieHeader = parts[0].Trim();
                        }
                    }

                    using (StreamReader reader = new StreamReader(resp.GetResponseStream()))
                    {
                        string json = reader.ReadToEnd();
                        JavaScriptSerializer serializer = new JavaScriptSerializer();
                        Dictionary<string, object> dict = serializer.Deserialize<Dictionary<string, object>>(json);
                        if (dict != null && dict.ContainsKey("result") && dict["result"].ToString() == "0")
                        {
                            _isLoggedIn = true;
                            return true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _isLoggedIn = false;
            }
            return false;
        }

        public RouterMetrics FetchMetrics()
        {
            RouterMetrics metrics = new RouterMetrics();
            metrics.IsPending = false;
            metrics.ErrorMessage = "No response";
            if (!_isLoggedIn || string.IsNullOrEmpty(_cookieHeader))
            {
                if (!Login())
                {
                    metrics.ErrorMessage = "Login failed";
                    return metrics;
                }
            }

            try
            {
                // Request 1: Signal Info
                string signalUrl = _config.RouterUrl + "/goform/goform_get_cmd_process?isTest=false&cmd=network_type,rssi,rscp,lte_rsrp,Z_rssi,Z_rscp,Z_rsrp,Z_rsrq,wan_lte_ca,lte_ca_pcell_bandwidth,lte_ca_pcell_band,lte_ca_scell_bandwidth,lte_ca_scell_band,ZCELLINFO_band&multi_data=1&_=" + DateTime.Now.Ticks;
                Dictionary<string, object> sigDict = GetJson(signalUrl);

                bool isLoggedOut = sigDict == null ||
                                   (sigDict.ContainsKey("loginfo") && sigDict["loginfo"].ToString() == "logout") ||
                                   (sigDict.ContainsKey("lte_rsrp") && string.IsNullOrEmpty(sigDict["lte_rsrp"].ToString()) &&
                                    sigDict.ContainsKey("Z_rsrp") && string.IsNullOrEmpty(sigDict["Z_rsrp"].ToString()));

                if (isLoggedOut)
                {
                    _isLoggedIn = false;
                    if (Login())
                    {
                        sigDict = GetJson(signalUrl);
                    }
                }

                if (sigDict != null)
                {
                    metrics.IsConnected = true;
                    metrics.NetworkType = sigDict.ContainsKey("network_type") ? sigDict["network_type"].ToString() : "";
                    metrics.Band = sigDict.ContainsKey("ZCELLINFO_band") ? sigDict["ZCELLINFO_band"].ToString() : (sigDict.ContainsKey("lte_ca_pcell_band") ? "B" + sigDict["lte_ca_pcell_band"] : "");
                    metrics.CaStatus = (sigDict.ContainsKey("wan_lte_ca") && sigDict["wan_lte_ca"].ToString() == "ca_activated") ? "Active" : "Off";

                    int rsrp;
                    if (sigDict.ContainsKey("lte_rsrp") && int.TryParse(sigDict["lte_rsrp"].ToString(), out rsrp)) metrics.Rsrp = rsrp;
                    else if (sigDict.ContainsKey("Z_rsrp") && int.TryParse(sigDict["Z_rsrp"].ToString(), out rsrp)) metrics.Rsrp = rsrp;

                    double rsrq;
                    if (sigDict.ContainsKey("Z_rsrq") && double.TryParse(sigDict["Z_rsrq"].ToString().Replace(',', '.'), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out rsrq)) metrics.Rsrq = rsrq;

                    int rssi;
                    if (sigDict.ContainsKey("Z_rssi") && int.TryParse(sigDict["Z_rssi"].ToString(), out rssi)) metrics.Rssi = rssi;
                    else if (sigDict.ContainsKey("rssi") && int.TryParse(sigDict["rssi"].ToString(), out rssi)) metrics.Rssi = rssi;
                }

                // Request 2: Speed & Status Info
                string speedUrl = _config.RouterUrl + "/goform/goform_get_cmd_process?multi_data=1&isTest=false&sms_received_flag_flag=0&sts_received_flag_flag=0&cmd=realtime_tx_bytes,realtime_rx_bytes,realtime_time,realtime_tx_thrpt,realtime_rx_thrpt,wifi_access_sta_num,wifi_mesh_lan_access_num,wan_ipaddr&_=" + DateTime.Now.Ticks;
                Dictionary<string, object> spdDict = GetJson(speedUrl);

                if (spdDict != null)
                {
                    double rxThrpt, txThrpt;
                    if (spdDict.ContainsKey("realtime_rx_thrpt") && double.TryParse(spdDict["realtime_rx_thrpt"].ToString(), out rxThrpt)) metrics.RxBytesPerSec = rxThrpt;
                    if (spdDict.ContainsKey("realtime_tx_thrpt") && double.TryParse(spdDict["realtime_tx_thrpt"].ToString(), out txThrpt)) metrics.TxBytesPerSec = txThrpt;

                    int uptime;
                    if (spdDict.ContainsKey("realtime_time") && int.TryParse(spdDict["realtime_time"].ToString(), out uptime)) metrics.UptimeSeconds = uptime;

                    if (spdDict.ContainsKey("wan_ipaddr")) metrics.WanIp = spdDict["wan_ipaddr"].ToString();

                    int wifiNum = 0, lanNum = 0;
                    if (spdDict.ContainsKey("wifi_access_sta_num")) int.TryParse(spdDict["wifi_access_sta_num"].ToString(), out wifiNum);
                    if (spdDict.ContainsKey("wifi_mesh_lan_access_num")) int.TryParse(spdDict["wifi_mesh_lan_access_num"].ToString(), out lanNum);
                    metrics.ConnectedClients = wifiNum + lanNum;
                }
            }
            catch (Exception ex)
            {
                metrics.IsConnected = false;
                metrics.ErrorMessage = ex.Message;
            }

            return metrics;
        }

        private Dictionary<string, object> GetJson(string url)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Accept = "application/json, text/javascript, */*; q=0.01";
                req.Referer = _config.RouterUrl + "/index.html";
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/151.0.0.0 Safari/537.36";
                req.Headers.Add("X-Requested-With", "XMLHttpRequest");
                if (!string.IsNullOrEmpty(_cookieHeader))
                {
                    req.Headers.Add("Cookie", _cookieHeader);
                }
                req.Timeout = 3000;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader reader = new StreamReader(resp.GetResponseStream()))
                {
                    string json = reader.ReadToEnd();
                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    return serializer.Deserialize<Dictionary<string, object>>(json);
                }
            }
            catch
            {
                return null;
            }
        }
    }

    // Win32 / DWM helpers. Every call is best effort: on older Windows the attribute is
    // simply ignored and the app falls back to square corners and its own border.
    internal static class Native
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;

        public const int CornerRound = 2;
        public const int CornerRoundSmall = 3;

        private static bool? _isWin11;

        // Environment.OSVersion lies without a manifest, so read the build number.
        public static bool IsWin11
        {
            get
            {
                if (_isWin11 == null)
                {
                    int build = 0;
                    try
                    {
                        using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                        {
                            if (k != null) int.TryParse(Convert.ToString(k.GetValue("CurrentBuildNumber")), out build);
                        }
                    }
                    catch { }
                    _isWin11 = build >= 22000;
                }
                return _isWin11.Value;
            }
        }

        private static void Set(IntPtr hwnd, int attr, int value)
        {
            try { DwmSetWindowAttribute(hwnd, attr, ref value, 4); }
            catch { }
        }

        public static void SetCorners(IntPtr hwnd, int preference) { Set(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, preference); }
        public static void SetDarkTitleBar(IntPtr hwnd, bool dark) { Set(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, dark ? 1 : 0); }
        public static void SetBorderColor(IntPtr hwnd, Color c) { Set(hwnd, DWMWA_BORDER_COLOR, c.R | (c.G << 8) | (c.B << 16)); }
    }

    // One small palette, close to the Windows 11 taskbar and flyouts, in a dark and a light
    // version. Status colours are muted so the bar never shouts.
    public sealed class Theme
    {
        public bool IsDark;
        public Color Surface, SurfaceHover, Border, Text, TextDim, Ok, Busy, Problem, Accent, AccentText, Input, MenuSurface, MenuHover;

        private static readonly Theme Dark = new Theme
        {
            IsDark = true,
            Surface = Color.FromArgb(32, 32, 32),
            SurfaceHover = Color.FromArgb(43, 43, 43),
            Border = Color.FromArgb(58, 58, 58),
            Text = Color.FromArgb(232, 232, 232),
            TextDim = Color.FromArgb(150, 150, 150),
            Ok = Color.FromArgb(108, 196, 120),
            Busy = Color.FromArgb(128, 128, 128),
            Problem = Color.FromArgb(226, 128, 112),
            Accent = Color.FromArgb(76, 194, 255),
            AccentText = Color.FromArgb(0, 0, 0),
            Input = Color.FromArgb(45, 45, 45),
            MenuSurface = Color.FromArgb(44, 44, 44),
            MenuHover = Color.FromArgb(58, 58, 58)
        };

        private static readonly Theme Light = new Theme
        {
            IsDark = false,
            Surface = Color.FromArgb(243, 243, 243),
            SurfaceHover = Color.FromArgb(233, 233, 233),
            Border = Color.FromArgb(214, 214, 214),
            Text = Color.FromArgb(27, 27, 27),
            TextDim = Color.FromArgb(96, 96, 96),
            Ok = Color.FromArgb(16, 124, 16),
            Busy = Color.FromArgb(140, 140, 140),
            Problem = Color.FromArgb(196, 43, 28),
            Accent = Color.FromArgb(0, 95, 184),
            AccentText = Color.FromArgb(255, 255, 255),
            Input = Color.FromArgb(255, 255, 255),
            MenuSurface = Color.FromArgb(249, 249, 249),
            MenuHover = Color.FromArgb(234, 234, 234)
        };

        private static bool ReadLight(string valueName)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k != null ? k.GetValue(valueName) : null;
                    return v is int && (int)v != 0;
                }
            }
            catch { return false; }
        }

        // The bar, tray icon and tray menu live on the taskbar, so they follow its theme.
        public static Theme ForTaskbar() { return ReadLight("SystemUsesLightTheme") ? Light : Dark; }

        // The settings window is an ordinary app window.
        public static Theme ForApps() { return ReadLight("AppsUseLightTheme") ? Light : Dark; }

        public Color StatusColor(LinkState state)
        {
            switch (state)
            {
                case LinkState.Online: return Ok;
                case LinkState.Problem: return Problem;
                default: return Busy;
            }
        }

        private static string _family;

        public static string FontFamilyName
        {
            get
            {
                if (_family == null)
                {
                    using (Font f = new Font("Segoe UI Variable Text", 9f))
                    {
                        _family = f.Name == "Segoe UI Variable Text" ? f.Name : "Segoe UI";
                    }
                }
                return _family;
            }
        }

        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = radius * 2;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // The bar: a small, quiet two-line readout that sits wherever it was dropped.
    public class TaskbarInfoForm : Form
    {
        private const TextFormatFlags TextFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        private readonly AppConfig _config;
        private readonly Font _primaryFont;
        private readonly Font _secondaryFont;
        private readonly float _scale;
        private RouterMetrics _metrics = new RouterMetrics();
        private Theme _theme;
        private bool _isDragging = false;
        private bool _isHovered = false;
        private Point _dragStartPoint;
        private string _sizeKey;

        public TaskbarInfoForm(AppConfig config)
        {
            _config = config;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            StartPosition = FormStartPosition.Manual;

            _theme = Theme.ForTaskbar();
            // Screen DC, not CreateGraphics(): that would create the handle before setup is done.
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) _scale = g.DpiX / 96f;
            _primaryFont = new Font(Theme.FontFamilyName, 9f, FontStyle.Regular);
            _secondaryFont = new Font(Theme.FontFamilyName, 8.25f, FontStyle.Regular);

            Height = S(38);
            Width = S(128);
            ApplyTheme(_theme);
            PositionWindow();

            MouseDown += TaskbarInfoForm_MouseDown;
            MouseMove += TaskbarInfoForm_MouseMove;
            MouseUp += TaskbarInfoForm_MouseUp;
            MouseEnter += (s, e) => { _isHovered = true; Invalidate(); };
            MouseLeave += (s, e) => { _isHovered = false; Invalidate(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetCorners(Handle, Native.CornerRound);
            Native.SetBorderColor(Handle, _theme.Border);
        }

        private int S(float v)
        {
            return (int)Math.Round(v * _scale);
        }

        public void ApplyTheme(Theme theme)
        {
            _theme = theme;
            BackColor = theme.Surface;
            if (IsHandleCreated) Native.SetBorderColor(Handle, theme.Border);
            Invalidate();
        }

        public void UpdateMetrics(RouterMetrics metrics)
        {
            _metrics = metrics;
            RefreshLayout();
        }

        // Called on the UI thread after new metrics or a different line choice.
        public void RefreshLayout()
        {
            string line1, line2;
            GetLines(out line1, out line2);

            int w1 = TextRenderer.MeasureText(line1, _primaryFont, Size.Empty, TextFlags).Width;
            int w2 = Math.Min(S(220), TextRenderer.MeasureText(line2, _secondaryFont, Size.Empty, TextFlags).Width);
            int needed = TextLeft + Math.Max(S(92), Math.Max(w1, w2)) + S(12);

            // Within one state and line choice the bar only grows, so it does not twitch
            // every time a speed changes by a digit.
            string key = string.Format("{0}|{1}|{2}", _config.Line1Metric, _config.Line2Metric, _metrics.State);
            if (key != _sizeKey || needed > Width)
            {
                _sizeKey = key;
                Width = needed;
            }
            Invalidate();
        }

        private int TextLeft
        {
            get { return S(12) + S(6) + S(9); }
        }

        private void GetLines(out string line1, out string line2)
        {
            switch (_metrics.State)
            {
                case LinkState.Online:
                    line1 = _metrics.GetMetricValue(_config.Line1Metric);
                    line2 = _metrics.GetMetricValue(_config.Line2Metric);
                    break;
                case LinkState.Connecting:
                    line1 = "Connecting";
                    line2 = RouterHost();
                    break;
                default:
                    line1 = "Router offline";
                    line2 = string.IsNullOrEmpty(_metrics.ErrorMessage) ? RouterHost() : _metrics.ErrorMessage;
                    break;
            }
        }

        private string RouterHost()
        {
            Uri uri;
            return Uri.TryCreate(_config.RouterUrl, UriKind.Absolute, out uri) ? uri.Host : _config.RouterUrl;
        }

        public void PositionWindow()
        {
            if (_config.WindowX >= 0 && _config.WindowY >= 0 && IsOnScreen(new Rectangle(_config.WindowX, _config.WindowY, Width, Height)))
            {
                Location = new Point(_config.WindowX, _config.WindowY);
                return;
            }

            // Default: on the taskbar, left of the notification area, vertically centred.
            Screen screen = Screen.PrimaryScreen;
            Rectangle work = screen.WorkingArea;
            Rectangle bounds = screen.Bounds;
            int taskbarHeight = bounds.Bottom - work.Bottom;
            int x = bounds.Right - Width - S(240);
            int y = taskbarHeight > Height
                ? work.Bottom + (taskbarHeight - Height) / 2
                : work.Bottom - Height - S(8);
            Location = new Point(x, y);
        }

        private static bool IsOnScreen(Rectangle r)
        {
            foreach (Screen s in Screen.AllScreens)
            {
                if (s.Bounds.Contains(r)) return true;
            }
            return false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;

            if (_isHovered || _isDragging)
            {
                using (SolidBrush b = new SolidBrush(_theme.SurfaceHover)) g.FillRectangle(b, ClientRectangle);
            }

            // Windows 11 draws a rounded hairline border for us; older Windows gets a plain one.
            if (!Native.IsWin11)
            {
                using (Pen p = new Pen(_theme.Border)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            }

            string line1, line2;
            GetLines(out line1, out line2);

            Size s1 = TextRenderer.MeasureText(g, line1, _primaryFont, Size.Empty, TextFlags);
            Size s2 = TextRenderer.MeasureText(g, line2, _secondaryFont, Size.Empty, TextFlags);
            int gap = S(2);
            int top = (Height - (s1.Height + gap + s2.Height)) / 2;
            int left = TextLeft;

            // Status dot, centred on the first line.
            int dot = S(6);
            int dotY = top + (s1.Height - dot) / 2 + S(1);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(_theme.StatusColor(_metrics.State)))
            {
                g.FillEllipse(b, S(12), dotY, dot, dot);
            }
            g.SmoothingMode = SmoothingMode.None;

            int textWidth = Width - left - S(10);
            TextRenderer.DrawText(g, line1, _primaryFont, new Rectangle(left, top, textWidth, s1.Height), _theme.Text, TextFlags | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, line2, _secondaryFont, new Rectangle(left, top + s1.Height + gap, textWidth, s2.Height), _theme.TextDim, TextFlags | TextFormatFlags.EndEllipsis);
        }

        private void TaskbarInfoForm_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _isDragging = true;
                _dragStartPoint = e.Location;
            }
        }

        private void TaskbarInfoForm_MouseMove(object sender, MouseEventArgs e)
        {
            if (_isDragging)
            {
                Point currentScreenPos = PointToScreen(e.Location);
                Location = new Point(currentScreenPos.X - _dragStartPoint.X, currentScreenPos.Y - _dragStartPoint.Y);
            }
        }

        private void TaskbarInfoForm_MouseUp(object sender, MouseEventArgs e)
        {
            if (_isDragging)
            {
                _isDragging = false;
                _config.WindowX = Location.X;
                _config.WindowY = Location.Y;
                _config.Save();
                Invalidate();
            }
        }
    }

    // Tray icon: four signal bars drawn in the taskbar's own ink, like the system icons
    // next to it. Bars fill with signal strength; a small dot marks a problem.
    internal static class TrayGlyph
    {
        public static Icon Create(Theme theme, LinkState state, int bars, out IntPtr handle)
        {
            Size size = SystemInformation.SmallIconSize;
            int n = size.Width;
            Color ink = theme.IsDark ? Color.White : Color.FromArgb(27, 27, 27);
            Color dim = Color.FromArgb(theme.IsDark ? 80 : 70, ink);

            using (Bitmap bmp = new Bitmap(n, n, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    float u = n / 16f;
                    int bw = Math.Max(2, (int)Math.Round(2.5f * u));
                    int gap = Math.Max(1, (int)Math.Round(1.2f * u));
                    int total = bw * 4 + gap * 3;
                    int x0 = (n - total) / 2;
                    int bottom = n - Math.Max(1, (int)Math.Round(1.5f * u));
                    float[] heights = { 0.28f, 0.47f, 0.66f, 0.85f };
                    int lit = state == LinkState.Online ? bars : 0;

                    for (int i = 0; i < 4; i++)
                    {
                        int h = (int)Math.Round(n * heights[i]);
                        using (SolidBrush b = new SolidBrush(i < lit ? ink : dim))
                        {
                            g.FillRectangle(b, x0 + i * (bw + gap), bottom - h, bw, h);
                        }
                    }

                    if (state == LinkState.Problem)
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        float d = 6f * u;
                        using (SolidBrush b = new SolidBrush(theme.Problem))
                        {
                            g.FillEllipse(b, x0 - 0.5f * u, bottom - n * heights[3], d, d);
                        }
                    }
                }
                handle = bmp.GetHicon();
                return Icon.FromHandle(handle);
            }
        }
    }

    // Context menu painted in the taskbar's palette, with rounded hover rows like Windows 11.
    internal class QuietMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly Theme _t;

        public QuietMenuRenderer(Theme t) : base(new QuietColors(t))
        {
            _t = t;
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(_t.MenuSurface)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (Native.IsWin11) return; // DWM draws the rounded border
            using (Pen p = new Pen(_t.Border)) e.Graphics.DrawRectangle(p, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(4, 1, e.Item.Width - 8, e.Item.Height - 2);
            using (GraphicsPath path = Theme.RoundedRect(r, 4))
            using (SolidBrush b = new SolidBrush(_t.MenuHover))
            {
                g.FillPath(b, path);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? _t.Text : _t.TextDim;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = _t.TextDim;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = e.ImageRectangle;
            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;
            float s = Math.Min(r.Width, r.Height) / 2.6f;
            using (Pen p = new Pen(_t.Text, Math.Max(1.2f, s / 3.5f)))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                g.DrawLines(p, new[]
                {
                    new PointF(cx - s, cy),
                    new PointF(cx - s * 0.35f, cy + s * 0.65f),
                    new PointF(cx + s, cy - s * 0.7f)
                });
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (Pen p = new Pen(_t.Border)) e.Graphics.DrawLine(p, 0, y, e.Item.Width, y);
        }

        private class QuietColors : ProfessionalColorTable
        {
            private readonly Theme _t;
            public QuietColors(Theme t) { _t = t; UseSystemColors = false; }
            public override Color ToolStripDropDownBackground { get { return _t.MenuSurface; } }
            public override Color ImageMarginGradientBegin { get { return _t.MenuSurface; } }
            public override Color ImageMarginGradientMiddle { get { return _t.MenuSurface; } }
            public override Color ImageMarginGradientEnd { get { return _t.MenuSurface; } }
            public override Color MenuBorder { get { return _t.Border; } }
            public override Color MenuItemBorder { get { return Color.Transparent; } }
            public override Color MenuItemSelected { get { return _t.MenuHover; } }
            public override Color SeparatorDark { get { return _t.Border; } }
            public override Color SeparatorLight { get { return _t.Border; } }
        }
    }

    // A text box with a flat fill, a hairline border and an accent underline while focused.
    internal class FlatField : Panel
    {
        public readonly TextBox Box;
        private readonly Theme _t;

        public FlatField(Theme t, string text, bool password)
        {
            _t = t;
            BackColor = t.Input;
            Padding = new Padding(9, 7, 9, 0);
            Box = new TextBox
            {
                Text = text,
                BorderStyle = BorderStyle.None,
                BackColor = t.Input,
                ForeColor = t.Text,
                Dock = DockStyle.Fill
            };
            if (password) Box.UseSystemPasswordChar = true;
            Box.GotFocus += (s, e) => Invalidate();
            Box.LostFocus += (s, e) => Invalidate();
            Click += (s, e) => Box.Focus();
            Controls.Add(Box);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(_t.Border)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            if (Box.Focused)
            {
                using (SolidBrush b = new SolidBrush(_t.Accent)) e.Graphics.FillRectangle(b, 0, Height - 2, Width, 2);
            }
        }
    }

    // Settings: four plain fields, labels above, one primary button.
    public class SettingsForm : Form
    {
        private readonly AppConfig _config;
        private readonly Theme _t;
        private FlatField txtUrl;
        private FlatField txtPassword;
        private ComboBox cbRefresh;
        private CheckBox chkStartWithWindows;

        public SettingsForm(AppConfig config)
        {
            _config = config;
            _t = Theme.ForApps();

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Router monitor";
            ClientSize = new Size(340, 306);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowIcon = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = _t.Surface;
            ForeColor = _t.Text;
            Font = new Font(Theme.FontFamilyName, 9f);

            InitializeControls();
            ResumeLayout(false);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetDarkTitleBar(Handle, _t.IsDark);
        }

        private Label FieldLabel(string text, int y)
        {
            return new Label { Text = text, Location = new Point(20, y), AutoSize = true, ForeColor = _t.TextDim, BackColor = Color.Transparent };
        }

        private void InitializeControls()
        {
            txtUrl = new FlatField(_t, _config.RouterUrl, false) { Location = new Point(20, 40), Size = new Size(300, 30) };
            txtPassword = new FlatField(_t, _config.RouterPassword, true) { Location = new Point(20, 102), Size = new Size(300, 30) };

            cbRefresh = new ComboBox
            {
                Location = new Point(20, 164),
                Width = 300,
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                BackColor = _t.Input,
                ForeColor = _t.Text
            };
            cbRefresh.Items.AddRange(new object[] { "Every second", "Every 2 seconds", "Every 3 seconds", "Every 5 seconds" });
            cbRefresh.SelectedIndex = Math.Min(3, Math.Max(0, _config.RefreshIntervalSeconds - 1));

            chkStartWithWindows = new CheckBox
            {
                Text = "Start with Windows",
                Location = new Point(20, 208),
                AutoSize = true,
                Checked = _config.StartWithWindows,
                ForeColor = _t.Text,
                BackColor = Color.Transparent
            };

            Button btnSave = new Button
            {
                Text = "Save",
                Location = new Point(136, 256),
                Size = new Size(88, 32),
                DialogResult = DialogResult.OK,
                FlatStyle = FlatStyle.Flat,
                BackColor = _t.Accent,
                ForeColor = _t.AccentText
            };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.FlatAppearance.MouseOverBackColor = ControlPaint.Light(_t.Accent, 0.1f);

            Button btnCancel = new Button
            {
                Text = "Cancel",
                Location = new Point(232, 256),
                Size = new Size(88, 32),
                DialogResult = DialogResult.Cancel,
                FlatStyle = FlatStyle.Flat,
                BackColor = _t.Input,
                ForeColor = _t.Text
            };
            btnCancel.FlatAppearance.BorderColor = _t.Border;
            btnCancel.FlatAppearance.MouseOverBackColor = _t.SurfaceHover;

            AcceptButton = btnSave;
            CancelButton = btnCancel;

            btnSave.Click += (s, e) =>
            {
                _config.RouterUrl = txtUrl.Box.Text.Trim();
                _config.RouterPassword = txtPassword.Box.Text.Trim();
                _config.RefreshIntervalSeconds = cbRefresh.SelectedIndex + 1;
                _config.StartWithWindows = chkStartWithWindows.Checked;
                _config.Save();

                SetAutoStart(_config.StartWithWindows);
            };

            Controls.Add(FieldLabel("Router address", 20));
            Controls.Add(txtUrl);
            Controls.Add(FieldLabel("Password", 82));
            Controls.Add(txtPassword);
            Controls.Add(FieldLabel("Refresh", 144));
            Controls.Add(cbRefresh);
            Controls.Add(chkStartWithWindows);
            Controls.Add(btnSave);
            Controls.Add(btnCancel);
        }

        private static void SetAutoStart(bool enable)
        {
            try
            {
                RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
                if (enable)
                {
                    rk.SetValue("RouterTaskbarMonitor", Application.ExecutablePath);
                }
                else
                {
                    rk.DeleteValue("RouterTaskbarMonitor", false);
                }
            }
            catch { }
        }
    }

    // System Tray Controller Context
    public class TrayApplicationContext : ApplicationContext
    {
        private readonly AppConfig _config;
        private readonly NotifyIcon _trayIcon;
        private readonly TaskbarInfoForm _infoForm;
        private readonly RouterApiClient _apiClient;
        private readonly System.Windows.Forms.Timer _pollTimer;
        private Theme _theme;
        private IntPtr _iconHandle = IntPtr.Zero;
        private string _iconKey;

        public TrayApplicationContext()
        {
            _config = AppConfig.Load();
            _theme = Theme.ForTaskbar();
            _apiClient = new RouterApiClient(_config);
            _infoForm = new TaskbarInfoForm(_config);

            _trayIcon = new NotifyIcon
            {
                Text = "Router monitor",
                Visible = true
            };
            UpdateTrayIcon(LinkState.Connecting, 0);

            // Left click toggles the bar
            _trayIcon.Click += TrayIcon_Click;

            RebuildContextMenu();

            if (_config.ShowTaskbarBar)
            {
                _infoForm.Show();
                QueuePoll();
            }
            else
            {
                SetTrayText("Router monitor · paused");
            }

            SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;

            _pollTimer = new System.Windows.Forms.Timer
            {
                Interval = _config.RefreshIntervalSeconds * 1000
            };
            _pollTimer.Tick += PollTimer_Tick;
            _pollTimer.Start();
        }

        // Follow light / dark switches without a restart.
        private void SystemEvents_UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (!_infoForm.IsHandleCreated) return;
            try
            {
                _infoForm.BeginInvoke(new Action(() =>
                {
                    Theme t = Theme.ForTaskbar();
                    if (t == _theme) return;
                    _theme = t;
                    _infoForm.ApplyTheme(t);
                    _iconKey = null;
                    UpdateTrayIcon(LinkState.Connecting, 0, true);
                    RebuildContextMenu();
                }));
            }
            catch (InvalidOperationException) { }
        }

        private LinkState _lastState = LinkState.Connecting;
        private int _lastBars = 0;

        private void UpdateTrayIcon(LinkState state, int bars, bool keepLast = false)
        {
            if (keepLast)
            {
                state = _lastState;
                bars = _lastBars;
            }
            _lastState = state;
            _lastBars = bars;

            string key = string.Format("{0}|{1}|{2}", state, bars, _theme.IsDark);
            if (key == _iconKey) return;
            _iconKey = key;

            IntPtr newHandle;
            Icon icon = TrayGlyph.Create(_theme, state, bars, out newHandle);
            Icon old = _trayIcon.Icon;
            _trayIcon.Icon = icon;
            if (old != null) old.Dispose();
            if (_iconHandle != IntPtr.Zero) Native.DestroyIcon(_iconHandle);
            _iconHandle = newHandle;
        }

        private void SetTrayText(string text)
        {
            if (text.Length > 63) text = text.Substring(0, 63);
            try { _trayIcon.Text = text; }
            catch { }
        }

        private void RebuildContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip
            {
                Renderer = new QuietMenuRenderer(_theme),
                Font = new Font(Theme.FontFamilyName, 9f),
                ShowImageMargin = false,
                ShowCheckMargin = true,
                Padding = new Padding(0, 4, 0, 4)
            };

            menu.Items.Add(new ToolStripMenuItem("Show bar", null, (s, e) => ToggleBar())
            {
                Checked = _config.ShowTaskbarBar
            });
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem line1Menu = new ToolStripMenuItem("Top line");
            AddMetricOptions(line1Menu, _config.Line1Metric, (selected) =>
            {
                _config.Line1Metric = selected;
                _config.Save();
                RebuildContextMenu();
                _infoForm.RefreshLayout();
            });
            menu.Items.Add(line1Menu);

            ToolStripMenuItem line2Menu = new ToolStripMenuItem("Bottom line");
            AddMetricOptions(line2Menu, _config.Line2Metric, (selected) =>
            {
                _config.Line2Metric = selected;
                _config.Save();
                RebuildContextMenu();
                _infoForm.RefreshLayout();
            });
            menu.Items.Add(line2Menu);

            menu.Items.Add(new ToolStripSeparator());

            menu.Items.Add(new ToolStripMenuItem("Move back to taskbar", null, (s, e) =>
            {
                _config.WindowX = -1;
                _config.WindowY = -1;
                _config.Save();
                _infoForm.PositionWindow();
            }));

            menu.Items.Add(new ToolStripMenuItem("Settings…", null, (s, e) =>
            {
                using (SettingsForm form = new SettingsForm(_config))
                {
                    if (form.ShowDialog() == DialogResult.OK)
                    {
                        _pollTimer.Interval = _config.RefreshIntervalSeconds * 1000;
                        QueuePoll();
                    }
                }
            }));

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Quit", null, (s, e) => ExitApp()));

            StyleMenu(menu);

            ContextMenuStrip old = _trayIcon.ContextMenuStrip;
            _trayIcon.ContextMenuStrip = menu;
            _infoForm.ContextMenuStrip = menu; // right-click the bar too
            if (old != null) old.Dispose();
        }

        // Taller rows, rounded popup corners, the same renderer on every submenu.
        private void StyleMenu(ToolStripDropDown dropDown)
        {
            dropDown.Opened += (s, e) => Native.SetCorners(dropDown.Handle, Native.CornerRound);
            foreach (ToolStripItem item in dropDown.Items)
            {
                if (item is ToolStripSeparator)
                {
                    item.Margin = new Padding(0, 2, 0, 2);
                    continue;
                }
                item.Padding = new Padding(0, 4, 12, 4);
                ToolStripMenuItem mi = item as ToolStripMenuItem;
                if (mi != null && mi.HasDropDownItems)
                {
                    ToolStripDropDownMenu sub = (ToolStripDropDownMenu)mi.DropDown;
                    sub.Renderer = new QuietMenuRenderer(_theme);
                    sub.ShowImageMargin = false;
                    sub.ShowCheckMargin = true;
                    sub.Padding = new Padding(0, 4, 0, 4);
                    sub.Font = dropDown.Font;
                    StyleMenu(sub);
                }
            }
        }

        private static void AddMetricOptions(ToolStripMenuItem parentMenu, MetricType current, Action<MetricType> onSelect)
        {
            Dictionary<MetricType, string> options = new Dictionary<MetricType, string>
            {
                { MetricType.CombinedSpeed, "Download and upload" },
                { MetricType.DownloadSpeed, "Download" },
                { MetricType.UploadSpeed, "Upload" },
                { MetricType.CombinedSignal, "Signal (RSRP and RSRQ)" },
                { MetricType.RsrpSignal, "RSRP" },
                { MetricType.RsrqSignal, "RSRQ" },
                { MetricType.RssiAndBand, "Band and RSSI" },
                { MetricType.ConnectedClients, "Connected devices" },
                { MetricType.RouterUptime, "Router uptime" },
                { MetricType.WanIpAddress, "WAN address" },
                { MetricType.CarrierAggregation, "Carrier aggregation" }
            };

            foreach (KeyValuePair<MetricType, string> kvp in options)
            {
                MetricType type = kvp.Key;
                ToolStripMenuItem item = new ToolStripMenuItem(kvp.Value, null, (s, e) => onSelect(type))
                {
                    Checked = (current == type)
                };
                parentMenu.DropDownItems.Add(item);
            }
        }

        private void TrayIcon_Click(object sender, EventArgs e)
        {
            MouseEventArgs me = e as MouseEventArgs;
            if (me != null && me.Button == MouseButtons.Left)
            {
                ToggleBar();
            }
        }

        private void ToggleBar()
        {
            _config.ShowTaskbarBar = !_config.ShowTaskbarBar;
            _config.Save();

            if (_config.ShowTaskbarBar)
            {
                _infoForm.Show();
                QueuePoll();
            }
            else
            {
                _infoForm.Hide();
                _apiClient.ResetSession();
                UpdateTrayIcon(LinkState.Connecting, 0);
                SetTrayText("Router monitor · paused");
            }
            RebuildContextMenu();
        }

        private void PollTimer_Tick(object sender, EventArgs e)
        {
            if (_config.ShowTaskbarBar)
            {
                QueuePoll();
            }
        }

        // Polls overlap (a fetch can outlast the refresh interval), so each one gets a
        // sequence number and its result is applied on the UI thread, where pausing also
        // happens. Only touched on the UI thread, so no locking is needed.
        private int _lastQueuedPoll = 0;
        private int _lastShownPoll = 0;

        private void QueuePoll()
        {
            int pollId = ++_lastQueuedPoll;
            ThreadPool.QueueUserWorkItem(o => DoPoll(pollId));
        }

        private void DoPoll(int pollId)
        {
            if (!_config.ShowTaskbarBar) return;

            RouterMetrics metrics = _apiClient.FetchMetrics();

            if (!_infoForm.IsHandleCreated) return;
            try
            {
                _infoForm.BeginInvoke(new Action(() => ShowPollResult(pollId, metrics)));
            }
            catch (InvalidOperationException) { } // form closed while fetching (app exiting)
        }

        private void ShowPollResult(int pollId, RouterMetrics metrics)
        {
            if (!_config.ShowTaskbarBar || pollId <= _lastShownPoll) return;
            _lastShownPoll = pollId;

            _infoForm.UpdateMetrics(metrics);
            UpdateTrayIcon(metrics.State, metrics.SignalBars);

            SetTrayText(metrics.IsConnected
                ? string.Format("Router online\n{0}\n{1}", metrics.GetMetricValue(MetricType.CombinedSpeed), metrics.GetMetricValue(MetricType.CombinedSignal))
                : string.Format("Router offline\n{0}", metrics.ErrorMessage));
        }

        private void ExitApp()
        {
            SystemEvents.UserPreferenceChanged -= SystemEvents_UserPreferenceChanged;
            _pollTimer.Stop();
            _trayIcon.Visible = false;
            _infoForm.Close();
            if (_iconHandle != IntPtr.Zero) Native.DestroyIcon(_iconHandle);
            Application.Exit();
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            // Crisp text and icons at 125 % / 150 % instead of a stretched bitmap.
            try { Native.SetProcessDPIAware(); }
            catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new TrayApplicationContext());
        }
    }
}
