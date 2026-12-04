using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace DramaAdPopup
{
    public class MuMuInstanceInfo
    {
        public string Index { get; set; }
        public bool IsProcessStarted { get; set; }
        public bool IsAndroidStarted { get; set; }
        public string PlayerState { get; set; }
        public IntPtr MainWnd { get; set; }
        public IntPtr RenderWnd { get; set; }
        public string AdbHostIp { get; set; }
        public int AdbPort { get; set; }
        public int Pid { get; set; }

        public string AdbEndpoint
        {
            get
            {
                string ip = string.IsNullOrWhiteSpace(AdbHostIp) ? "127.0.0.1" : AdbHostIp;
                int port = AdbPort > 0 ? AdbPort : 16384;
                return string.Format("{0}:{1}", ip, port);
            }
        }
    }

    public static class MuMuBridge
    {
        public const string HongguoPackage = "com.phoenix.read";
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        /// <summary>
        /// Locates MuMuManager.exe from config override, running MuMu processes, Uninstall registry, or standard drives.
        /// </summary>
        public static string FindMuMuManagerPath(string configuredPath)
        {
            if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath))
            {
                return configuredPath;
            }

            // 1. Check running MuMu processes
            try
            {
                foreach (var procName in new[] { "MuMuNxMain", "MuMuNxDevice", "MuMuPlayer" })
                {
                    foreach (var p in Process.GetProcessesByName(procName))
                    {
                        try
                        {
                            string exePath = p.MainModule != null ? p.MainModule.FileName : null;
                            string candidate = ResolveManagerFromSibling(exePath);
                            if (candidate != null) return candidate;
                        }
                        catch
                        {
                            // Ignore access denied on elevated/protected process module.
                        }
                        finally
                        {
                            p.Dispose();
                        }
                    }
                }
            }
            catch
            {
            }

            // 2. Check Windows Uninstall registry
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                foreach (var sub in new[]
                {
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                    @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
                })
                {
                    try
                    {
                        using (var key = root.OpenSubKey(sub))
                        {
                            if (key == null) continue;
                            foreach (var name in key.GetSubKeyNames())
                            {
                                using (var appKey = key.OpenSubKey(name))
                                {
                                    if (appKey == null) continue;
                                    string display = appKey.GetValue("DisplayName") as string;
                                    if (string.IsNullOrEmpty(display) ||
                                        display.IndexOf("MuMu", StringComparison.OrdinalIgnoreCase) < 0)
                                    {
                                        continue;
                                    }

                                    string installLoc = appKey.GetValue("InstallLocation") as string;
                                    string candidate = ResolveManagerFromRoot(installLoc);
                                    if (candidate != null) return candidate;
                                }
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }

            // 3. Probe common installation folders across fixed drives
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.DriveType != DriveType.Fixed) continue;
                foreach (var rel in new[]
                {
                    @"Program Files\Netease\MuMu",
                    @"Program Files\Netease\MuMuPlayer-12.0",
                    @"Netease\MuMu",
                    @"MuMu"
                })
                {
                    string candidate = ResolveManagerFromRoot(Path.Combine(drive.RootDirectory.FullName, rel));
                    if (candidate != null) return candidate;
                }
            }

            return null;
        }

        public static string FindAdbPath(string managerPath)
        {
            if (string.IsNullOrWhiteSpace(managerPath)) return null;
            string dir = Path.GetDirectoryName(managerPath);
            if (string.IsNullOrEmpty(dir)) return null;

            string direct = Path.Combine(dir, "adb.exe");
            if (File.Exists(direct)) return direct;

            return null;
        }

        private static string ResolveManagerFromSibling(string exePath)
        {
            if (string.IsNullOrWhiteSpace(exePath)) return null;
            string dir = Path.GetDirectoryName(exePath);
            if (string.IsNullOrEmpty(dir)) return null;

            string direct = Path.Combine(dir, "MuMuManager.exe");
            if (File.Exists(direct)) return direct;

            // If exe is inside ...\MuMu\nx_device\15.0\shell\MuMuNxDevice.exe, walk up to MuMu root.
            DirectoryInfo cur = new DirectoryInfo(dir);
            for (int i = 0; i < 4 && cur != null; i++)
            {
                string candidate = ResolveManagerFromRoot(cur.FullName);
                if (candidate != null) return candidate;
                cur = cur.Parent;
            }
            return null;
        }

        private static string ResolveManagerFromRoot(string rootDir)
        {
            if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir)) return null;
            foreach (var rel in new[]
            {
                @"nx_main\MuMuManager.exe",
                @"shell\MuMuManager.exe",
                @"MuMuManager.exe"
            })
            {
                string p = Path.Combine(rootDir, rel);
                if (File.Exists(p)) return p;
            }
            return null;
        }

        public static MuMuInstanceInfo QueryInstanceInfo(string managerPath, int vmIndex = 0)
        {
            if (string.IsNullOrWhiteSpace(managerPath) || !File.Exists(managerPath)) return null;

            string output;
            int code = RunProcess(managerPath, string.Format("info -v {0}", vmIndex), 6000, out output);
            if (code != 0 || string.IsNullOrWhiteSpace(output))
            {
                // Fallback to info -v all in case -v 0 is nested differently
                code = RunProcess(managerPath, "info -v all", 6000, out output);
                if (code != 0 || string.IsNullOrWhiteSpace(output)) return null;
            }

            return ParseInstanceInfoJson(output, vmIndex.ToString(CultureInfo.InvariantCulture));
        }

        public static MuMuInstanceInfo ParseInstanceInfoJson(string json, string preferredIndex = "0")
        {
            if (string.IsNullOrWhiteSpace(json)) return null;

            int braceIdx = json.IndexOf('{');
            if (braceIdx > 0) json = json.Substring(braceIdx);

            try
            {
                var dict = Serializer.Deserialize<Dictionary<string, object>>(json);
                if (dict == null) return null;

                // Handle either flat object or {"0": { ... }} map
                Dictionary<string, object> node = dict;
                if (!dict.ContainsKey("main_wnd") && !dict.ContainsKey("player_state"))
                {
                    if (dict.ContainsKey(preferredIndex) && dict[preferredIndex] is Dictionary<string, object>)
                    {
                        node = (Dictionary<string, object>)dict[preferredIndex];
                    }
                    else
                    {
                        foreach (var kv in dict)
                        {
                            var sub = kv.Value as Dictionary<string, object>;
                            if (sub != null)
                            {
                                node = sub;
                                break;
                            }
                        }
                    }
                }

                return new MuMuInstanceInfo
                {
                    Index = GetString(node, "index", preferredIndex),
                    IsProcessStarted = GetBool(node, "is_process_started"),
                    IsAndroidStarted = GetBool(node, "is_android_started"),
                    PlayerState = GetString(node, "player_state", ""),
                    MainWnd = ParseHexPtr(GetString(node, "main_wnd", "")),
                    RenderWnd = ParseHexPtr(GetString(node, "render_wnd", "")),
                    AdbHostIp = GetString(node, "adb_host_ip", "127.0.0.1"),
                    AdbPort = GetInt(node, "adb_port", 16384),
                    Pid = GetInt(node, "pid", 0)
                };
            }
            catch
            {
                return null;
            }
        }

        public static bool LaunchPlayer(string managerPath, int vmIndex = 0)
        {
            if (string.IsNullOrWhiteSpace(managerPath) || !File.Exists(managerPath)) return false;
            string output;
            int code = RunProcess(managerPath, string.Format("control -v {0} launch", vmIndex), 15000, out output);
            return code == 0;
        }

        public static string GetAppState(string managerPath, string packageName, int vmIndex = 0)
        {
            if (string.IsNullOrWhiteSpace(managerPath) || !File.Exists(managerPath)) return "";
            string output;
            int code = RunProcess(managerPath,
                string.Format("control -v {0} app info -pkg {1}", vmIndex, packageName),
                8000,
                out output);
            if (code != 0 || string.IsNullOrWhiteSpace(output)) return "";

            int braceIdx = output.IndexOf('{');
            if (braceIdx > 0) output = output.Substring(braceIdx);

            try
            {
                var dict = Serializer.Deserialize<Dictionary<string, object>>(output);
                return GetString(dict, "state", "");
            }
            catch
            {
                return "";
            }
        }

        public static bool IsPackageInstalled(string managerPath, string packageName, int vmIndex = 0)
        {
            string state = GetAppState(managerPath, packageName, vmIndex);
            return !string.IsNullOrEmpty(state) &&
                   !string.Equals(state, "not_installed", StringComparison.OrdinalIgnoreCase);
        }

        public static bool LaunchApp(string managerPath, string packageName, int vmIndex = 0)
        {
            if (string.IsNullOrWhiteSpace(managerPath) || !File.Exists(managerPath)) return false;
            string output;
            int code = RunProcess(managerPath,
                string.Format("control -v {0} app launch -pkg {1}", vmIndex, packageName),
                10000,
                out output);
            return code == 0;
        }

        public static bool EnsureAdbConnected(string adbPath, string endpoint)
        {
            if (string.IsNullOrWhiteSpace(adbPath) || !File.Exists(adbPath)) return false;
            string output;
            int code = RunProcess(adbPath, string.Format("connect {0}", endpoint), 6000, out output);
            return code == 0 && output != null &&
                   (output.IndexOf("connected", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public static bool TryGetAndroidScreenSize(string adbPath, string endpoint, out int width, out int height)
        {
            width = 900;
            height = 1600;
            if (string.IsNullOrWhiteSpace(adbPath) || !File.Exists(adbPath)) return false;

            string output;
            int code = RunProcess(adbPath, string.Format("-s {0} shell wm size", endpoint), 5000, out output);
            if (code != 0 || string.IsNullOrWhiteSpace(output)) return false;

            // Prefer Override size if present, else Physical size
            var matches = Regex.Matches(output, @"(\d+)\s*x\s*(\d+)");
            if (matches.Count > 0)
            {
                var last = matches[matches.Count - 1];
                int w, h;
                if (int.TryParse(last.Groups[1].Value, out w) &&
                    int.TryParse(last.Groups[2].Value, out h) &&
                    w > 0 && h > 0)
                {
                    width = w;
                    height = h;
                    return true;
                }
            }
            return false;
        }

        public static void SendAdbTap(string adbPath, string endpoint, int x, int y)
        {
            RunAdbWithReconnect(adbPath, endpoint, string.Format("shell input tap {0} {1}", x, y));
        }

        public static void SendAdbSwipe(string adbPath, string endpoint, int x1, int y1, int x2, int y2, int durationMs)
        {
            RunAdbWithReconnect(adbPath, endpoint,
                string.Format("shell input swipe {0} {1} {2} {3} {4}", x1, y1, x2, y2, durationMs));
        }

        public static void SendAdbKey(string adbPath, string endpoint, int keyCode)
        {
            RunAdbWithReconnect(adbPath, endpoint, string.Format("shell input keyevent {0}", keyCode));
        }

        private static void RunAdbWithReconnect(string adbPath, string endpoint, string adbArgs)
        {
            if (string.IsNullOrWhiteSpace(adbPath) || !File.Exists(adbPath) || string.IsNullOrWhiteSpace(endpoint))
            {
                return;
            }

            string output;
            int code = RunProcess(adbPath, string.Format("-s {0} {1}", endpoint, adbArgs), 4000, out output);
            if (code != 0)
            {
                if (EnsureAdbConnected(adbPath, endpoint))
                {
                    RunProcess(adbPath, string.Format("-s {0} {1}", endpoint, adbArgs), 4000, out output);
                }
            }
        }

        private static int RunProcess(string exe, string args, int timeoutMs, out string stdout)
        {
            stdout = "";
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = args,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(psi))
                {
                    if (proc == null) return -1;
                    string outText = proc.StandardOutput.ReadToEnd();
                    if (!proc.WaitForExit(timeoutMs))
                    {
                        try { proc.Kill(); } catch { }
                        return -2;
                    }
                    stdout = outText ?? "";
                    return proc.ExitCode;
                }
            }
            catch
            {
                return -1;
            }
        }

        private static IntPtr ParseHexPtr(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return IntPtr.Zero;
            hex = hex.Trim();
            if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) hex = hex.Substring(2);
            long val;
            if (long.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val))
            {
                return new IntPtr(val);
            }
            return IntPtr.Zero;
        }

        private static string GetString(Dictionary<string, object> dict, string key, string fallback)
        {
            object v;
            if (dict != null && dict.TryGetValue(key, out v) && v != null)
            {
                return v.ToString();
            }
            return fallback;
        }

        private static bool GetBool(Dictionary<string, object> dict, string key)
        {
            object v;
            if (dict != null && dict.TryGetValue(key, out v) && v != null)
            {
                if (v is bool) return (bool)v;
                bool parsed;
                if (bool.TryParse(v.ToString(), out parsed)) return parsed;
            }
            return false;
        }

        private static int GetInt(Dictionary<string, object> dict, string key, int fallback)
        {
            object v;
            if (dict != null && dict.TryGetValue(key, out v) && v != null)
            {
                int parsed;
                if (int.TryParse(v.ToString(), out parsed)) return parsed;
            }
            return fallback;
        }
    }
}
