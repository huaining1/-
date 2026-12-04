using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DramaAdPopup
{
    public enum SourceHideMode
    {
        None = 0,
        SendToBottom = 1,
        MoveOffScreen = 2,
        StealthBackground = 3
    }

    public class CropRectRatio
    {
        public double Left { get; set; }
        public double Top { get; set; }
        public double Right { get; set; }
        public double Bottom { get; set; }

        public CropRectRatio()
        {
            Left = 0.0;
            Top = 0.0;
            Right = 1.0;
            Bottom = 1.0;
        }

        public CropRectRatio(double left, double top, double right, double bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        public CropRectRatio Clone()
        {
            return new CropRectRatio(Left, Top, Right, Bottom);
        }

        public CropRectRatio Clamped(double minSpan = 0.05)
        {
            double l = Clamp01(Left);
            double t = Clamp01(Top);
            double r = Clamp01(Right);
            double b = Clamp01(Bottom);

            if (r < l)
            {
                double tmp = l;
                l = r;
                r = tmp;
            }
            if (b < t)
            {
                double tmp = t;
                t = b;
                b = tmp;
            }

            if (r - l < minSpan)
            {
                if (l + minSpan <= 1.0)
                    r = l + minSpan;
                else
                    l = Math.Max(0.0, r - minSpan);
            }

            if (b - t < minSpan)
            {
                if (t + minSpan <= 1.0)
                    b = t + minSpan;
                else
                    t = Math.Max(0.0, b - minSpan);
            }

            return new CropRectRatio(l, t, r, b);
        }

        private static double Clamp01(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return 0.0;
            if (value < 0.0) return 0.0;
            if (value > 1.0) return 1.0;
            return value;
        }
    }

    public class PopupConfig
    {
        public double PopupWidth { get; set; }
        public double MaxVideoHeight { get; set; }
        public bool TopMost { get; set; }
        public bool DarkTheme { get; set; }
        public string BadgeText { get; set; }
        public string Headline { get; set; }
        public string Subhead { get; set; }
        public string CtaText { get; set; }
        public bool ForwardVideoClick { get; set; }
        public bool AutoConnectMuMu { get; set; }
        public bool AutoSendMuMuToBottom { get; set; }
        public bool PreventTargetMinimize { get; set; }
        public bool StealthMoveOffScreen { get; set; }
        public bool HasCustomCrop { get; set; }
        public string MuMuManagerPath { get; set; }
        public int MuMuVmIndex { get; set; }
        public string LastProcessName { get; set; }
        public string LastWindowTitle { get; set; }
        public double WindowLeft { get; set; }
        public double WindowTop { get; set; }
        public CropRectRatio Crop { get; set; }

        public PopupConfig()
        {
            PopupWidth = 340.0;
            MaxVideoHeight = 460.0;
            TopMost = true;
            DarkTheme = false;
            BadgeText = "短剧推荐";
            Headline = "《红果免费短剧》精彩抢先看";
            Subhead = "同源客户端实时画面 · 点击右侧按钮立即跳转原窗";
            CtaText = "立即观看全集";
            ForwardVideoClick = false;
            AutoConnectMuMu = true;
            AutoSendMuMuToBottom = false;
            PreventTargetMinimize = true;
            StealthMoveOffScreen = false;
            HasCustomCrop = false;
            MuMuManagerPath = "";
            MuMuVmIndex = 0;
            LastProcessName = "";
            LastWindowTitle = "";
            WindowLeft = double.NaN;
            WindowTop = double.NaN;
            Crop = new CropRectRatio(0.0, 0.0, 1.0, 1.0);
        }

        public void Normalize()
        {
            if (double.IsNaN(PopupWidth) || PopupWidth < 240.0) PopupWidth = 240.0;
            if (PopupWidth > 720.0) PopupWidth = 720.0;

            if (double.IsNaN(MaxVideoHeight) || MaxVideoHeight < 140.0) MaxVideoHeight = 140.0;
            if (MaxVideoHeight > 900.0) MaxVideoHeight = 900.0;

            if (MuMuVmIndex < 0) MuMuVmIndex = 0;

            if (string.IsNullOrWhiteSpace(BadgeText)) BadgeText = "短剧推荐";
            if (string.IsNullOrWhiteSpace(Headline)) Headline = "《红果免费短剧》精彩抢先看";
            if (string.IsNullOrWhiteSpace(Subhead)) Subhead = "同源客户端实时画面 · 点击下方按钮跳转";
            if (string.IsNullOrWhiteSpace(CtaText)) CtaText = "立即观看全集";

            Crop = (Crop ?? new CropRectRatio()).Clamped();
        }
    }

    public class WindowEntry
    {
        public IntPtr Hwnd { get; set; }
        public string Title { get; set; }
        public string ProcessName { get; set; }
        public uint ProcessId { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }

        public string DisplayLabel
        {
            get { return string.Format("[{0}] {1} ({2}x{3})", ProcessName, Title, Width, Height); }
        }
    }

    public class ConfigService
    {
        private readonly string _configPath;
        private readonly JavaScriptSerializer _serializer = new JavaScriptSerializer();

        public ConfigService()
        {
            _configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "popup_config.json");
        }

        public PopupConfig Load()
        {
            try
            {
                if (File.Exists(_configPath))
                {
                    string json = File.ReadAllText(_configPath, Encoding.UTF8);
                    var cfg = _serializer.Deserialize<PopupConfig>(json);
                    if (cfg != null)
                    {
                        cfg.Normalize();
                        return cfg;
                    }
                }
            }
            catch
            {
                // Fall back to defaults on corrupted config.
            }

            var fallback = new PopupConfig();
            fallback.Normalize();
            return fallback;
        }

        public void Save(PopupConfig config)
        {
            if (config == null) return;
            config.Normalize();
            try
            {
                string json = _serializer.Serialize(config);
                File.WriteAllText(_configPath, json, Encoding.UTF8);
            }
            catch
            {
                // Ignore non-fatal save errors.
            }
        }
    }
}
