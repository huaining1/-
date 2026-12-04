using System;
using System.Web.Script.Serialization;
using DramaAdPopup;

public class CropMathTests
{
    public static int Main()
    {
        TestCropClamping();
        TestComputeSourceRect();
        TestComputeFitDestinationRect();
        TestMapDestClickToSourcePoint();
        TestCenteredAspectCrop();
        TestConfigNormalize();
        TestMuMuJsonParsing();
        TestLegacyConfigBackwardsCompatibility();
        Console.WriteLine("All CropMathTests passed.");
        return 0;
    }

    private static void TestLegacyConfigBackwardsCompatibility()
    {
        string legacyJson = "{\"PopupWidth\":340,\"MaxVideoHeight\":460,\"TopMost\":true,\"DarkTheme\":false,\"BadgeText\":\"短剧推荐\",\"Crop\":{\"Left\":0,\"Top\":0,\"Right\":1,\"Bottom\":1}}";
        var serializer = new JavaScriptSerializer();
        var cfg = serializer.Deserialize<PopupConfig>(legacyJson);
        cfg.Normalize();
        AssertTrue(cfg.AutoConnectMuMu, "Legacy config should keep AutoConnectMuMu default true");
        AssertTrue(cfg.PreventTargetMinimize, "Legacy config should keep PreventTargetMinimize default true");
        AssertTrue(!cfg.StealthMoveOffScreen, "Legacy config should keep StealthMoveOffScreen default false");
    }

    private static void TestMuMuJsonParsing()
    {
        string nestedJson = "{\"0\":{\"adb_host_ip\":\"127.0.0.1\",\"adb_port\":16384,\"is_android_started\":true,\"is_process_started\":true,\"main_wnd\":\"01031E66\",\"render_wnd\":\"006018F0\",\"player_state\":\"start_finished\",\"pid\":23444}}";
        var info = MuMuBridge.ParseInstanceInfoJson(nestedJson, "0");
        AssertTrue(info != null, "Nested MuMu JSON should parse");
        AssertTrue(info.IsAndroidStarted && info.IsProcessStarted, "Started flags should be true");
        AssertEqual(16384, info.AdbPort, "ADB port");
        AssertTrue(info.MainWnd == new IntPtr(0x01031E66), "MainWnd hex parsed");
        AssertTrue(info.RenderWnd == new IntPtr(0x006018F0), "RenderWnd hex parsed");
        AssertTrue(info.AdbEndpoint == "127.0.0.1:16384", "ADB endpoint formatted");

        string flatJson = "{\"adb_host_ip\":\"127.0.0.1\",\"adb_port\":16416,\"is_android_started\":false,\"main_wnd\":\"0x001234\",\"player_state\":\"starting\"}";
        var flat = MuMuBridge.ParseInstanceInfoJson(flatJson, "0");
        AssertTrue(flat != null, "Flat MuMu JSON should parse");
        AssertEqual(16416, flat.AdbPort, "Flat ADB port");
        AssertTrue(flat.MainWnd == new IntPtr(0x001234), "Flat hex with 0x parsed");
    }

    private static void TestCropClamping()
    {
        var reversed = new CropRectRatio(0.8, 0.9, 0.2, 0.3).Clamped();
        AssertTrue(Math.Abs(reversed.Left - 0.2) < 1e-6, "Reversed left should swap");
        AssertTrue(Math.Abs(reversed.Right - 0.8) < 1e-6, "Reversed right should swap");
        AssertTrue(Math.Abs(reversed.Top - 0.3) < 1e-6, "Reversed top should swap");
        AssertTrue(Math.Abs(reversed.Bottom - 0.9) < 1e-6, "Reversed bottom should swap");

        var tiny = new CropRectRatio(0.99, 0.99, 0.991, 0.991).Clamped(0.05);
        AssertTrue(tiny.Right - tiny.Left >= 0.0499, "Min horizontal span enforced");
        AssertTrue(tiny.Bottom - tiny.Top >= 0.0499, "Min vertical span enforced");
        AssertTrue(tiny.Left >= 0.0 && tiny.Right <= 1.0, "Horizontal bounds within [0,1]");
    }

    private static void TestComputeSourceRect()
    {
        var crop = new CropRectRatio(0.25, 0.1, 0.75, 0.9);
        var rect = CropMath.ComputeSourceRect(1000, 800, crop);
        AssertEqual(250, rect.Left, "Left px");
        AssertEqual(80, rect.Top, "Top px");
        AssertEqual(750, rect.Right, "Right px");
        AssertEqual(720, rect.Bottom, "Bottom px");
        AssertEqual(500, rect.Width, "Width px");
        AssertEqual(640, rect.Height, "Height px");
    }

    private static void TestComputeFitDestinationRect()
    {
        // Portrait 9:16 video inside 340x340 square container -> centered horizontally
        var fit = CropMath.ComputeFitDestinationRect(0, 0, 340, 340, 900, 1600);
        AssertEqual(340, fit.Height, "Fit height fills container height");
        AssertEqual(191, fit.Width, "Fit width maintains 9:16");
        AssertTrue(fit.Left > 0 && fit.Right < 340, "Centered horizontally");

        // Landscape 16:9 inside 340x340 -> centered vertically
        var fitLand = CropMath.ComputeFitDestinationRect(0, 0, 340, 340, 1600, 900);
        AssertEqual(340, fitLand.Width, "Landscape fills container width");
        AssertEqual(191, fitLand.Height, "Landscape height maintains 16:9");
        AssertTrue(fitLand.Top > 0 && fitLand.Bottom < 340, "Centered vertically");
    }

    private static void TestMapDestClickToSourcePoint()
    {
        var dest = new IntRect(20, 10, 220, 410); // 200x400
        var src = new IntRect(100, 50, 500, 850); // 400x800 (2x scale)

        int sx, sy;
        bool outside = CropMath.MapDestClickToSourcePoint(10, 20, dest, src, out sx, out sy);
        AssertTrue(!outside, "Outside click must return false");

        bool center = CropMath.MapDestClickToSourcePoint(120, 210, dest, src, out sx, out sy);
        AssertTrue(center, "Inside center click must succeed");
        AssertEqual(300, sx, "Mapped center X");
        AssertEqual(450, sy, "Mapped center Y");
    }

    private static void TestCenteredAspectCrop()
    {
        // 1920x1080 window cropped to 9:16 portrait
        var crop = CropMath.ComputeCenteredAspectCrop(1920, 1080, 9.0 / 16.0);
        var src = CropMath.ComputeSourceRect(1920, 1080, crop);
        AssertEqual(1080, src.Height, "Full height kept");
        AssertTrue(Math.Abs(src.Width - 608) <= 2, "Width matches ~9:16 of 1080");
    }

    private static void TestConfigNormalize()
    {
        var cfg = new PopupConfig
        {
            PopupWidth = 50,
            MaxVideoHeight = 5000,
            BadgeText = "  ",
            Crop = new CropRectRatio(-1, 2, 0.5, 0.5)
        };
        cfg.Normalize();
        AssertEqual(240, (int)cfg.PopupWidth, "Min popup width clamped");
        AssertEqual(900, (int)cfg.MaxVideoHeight, "Max video height clamped");
        AssertTrue(cfg.BadgeText == "短剧推荐", "Blank badge resets to default");
        AssertTrue(cfg.Crop.Left >= 0.0 && cfg.Crop.Right <= 1.0, "Crop normalized");
    }

    private static void AssertTrue(bool cond, string msg)
    {
        if (!cond) throw new Exception("Assertion failed: " + msg);
    }

    private static void AssertEqual(int expected, int actual, string msg)
    {
        if (expected != actual)
            throw new Exception(string.Format("Assertion failed ({0}): expected {1}, got {2}", msg, expected, actual));
    }
}
