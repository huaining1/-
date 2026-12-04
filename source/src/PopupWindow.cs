using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace DramaAdPopup
{
    /// <summary>
    /// Borderless ad-popup style desktop window. Uses an opaque top-level HWND so DwmRegisterThumbnail
    /// renders cleanly in the upper video slot, while VideoOverlayWindow renders floating corner pills above it.
    /// </summary>
    public class PopupWindow : Window
    {
        private readonly ConfigService _configService;
        private readonly PopupConfig _config;
        private readonly DispatcherTimer _syncTimer;

        private readonly Border _outerContainer;
        private readonly Border _videoHostBorder;
        private readonly StackPanel _placeholderPanel;
        private readonly TextBlock _placeholderTitle;
        private readonly TextBlock _placeholderSub;
        private readonly Button _placeholderActionBtn;

        private readonly Border _footerBorder;
        private readonly TextBlock _headlineText;
        private readonly TextBlock _subheadText;
        private readonly Button _ctaButton;
        private readonly Border _dividerLine;
        private readonly TextBlock _sourceStatusText;
        private readonly Button _bottomBtn;
        private readonly Button _offscreenBtn;
        private readonly Button _restoreBtn;
        private readonly Button _settingsBtn;

        private readonly Border _mumuControlBar;
        private readonly Button _mumuPauseBtn;
        private readonly Button _mumuPrevBtn;
        private readonly Button _mumuNextBtn;
        private readonly Button _mumuBackBtn;
        private readonly Button _mumuAutoCropBtn;

        private VideoOverlayWindow _overlayWindow;
        private WinForms.NotifyIcon _notifyIcon;

        private IntPtr _selfHwnd = IntPtr.Zero;
        private IntPtr _targetHwnd = IntPtr.Zero;
        private IntPtr _thumbHandle = IntPtr.Zero;

        private bool _isBoundToMuMu;
        private volatile bool _mumuConnecting;
        private string _mumuManagerPath;
        private string _mumuAdbPath;
        private string _mumuAdbEndpoint;
        private IntPtr _mumuRenderWnd = IntPtr.Zero;
        private int _mumuScreenW = 900;
        private int _mumuScreenH = 1600;

        private IntRect _lastDestRect;
        private IntRect _lastSrcRect;
        private double _currentVideoHeightDip = 240;
        private bool _isExiting;

        private IntPtr _movedOffscreenHwnd = IntPtr.Zero;
        private NativeMethods.RECT _savedOffscreenRect;
        private IntPtr _stealthTaskbarHwnd = IntPtr.Zero;
        private bool _isInStealthMode;
        private DateTime _lastAutoRestoreUtc = DateTime.MinValue;
        private int _autoRestoreFailCount;

        private System.Windows.Point _videoMouseDownDip;
        private bool _videoDragPending;

        public PopupWindow()
        {
            _configService = new ConfigService();
            _config = _configService.Load();

            Title = "短剧广告弹窗";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = _config.PopupWidth;
            Topmost = _config.TopMost;
            Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(13, 16, 23));

            if (!double.IsNaN(_config.WindowLeft) && !double.IsNaN(_config.WindowTop))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = _config.WindowLeft;
                Top = _config.WindowTop;
            }
            else
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            _outerContainer = new Border
            {
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(45, 255, 255, 255))
            };

            var mainStack = new StackPanel { Orientation = Orientation.Vertical };

            // 1. Upper DWM video host region
            _videoHostBorder = new Border
            {
                Height = _currentVideoHeightDip,
                Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(13, 16, 23)),
                Cursor = Cursors.SizeAll
            };

            _placeholderPanel = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(20, 40, 20, 20)
            };

            var iconCircle = new Border
            {
                Width = 48,
                Height = 48,
                CornerRadius = new CornerRadius(24),
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(36, 255, 90, 54)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 12)
            };
            iconCircle.Child = new TextBlock
            {
                Text = "▶",
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 110, 74)),
                FontSize = 20,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0, 0, 0)
            };

            _placeholderTitle = new TextBlock
            {
                Text = "暂未绑定红果短剧 / 播放窗口",
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            };

            _placeholderSub = new TextBlock
            {
                Text = "请先打开官方客户端或播放窗口，再点击下方按钮选窗并框选视频区",
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(156, 163, 175)),
                FontSize = 11.5,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 14)
            };

            _placeholderActionBtn = CreatePrimaryButton("选择目标窗口", 12, 16, 7);
            _placeholderActionBtn.HorizontalAlignment = HorizontalAlignment.Center;
            _placeholderActionBtn.Click += (s, e) => HandlePlaceholderButtonClick();

            _placeholderPanel.Children.Add(iconCircle);
            _placeholderPanel.Children.Add(_placeholderTitle);
            _placeholderPanel.Children.Add(_placeholderSub);
            _placeholderPanel.Children.Add(_placeholderActionBtn);
            _videoHostBorder.Child = _placeholderPanel;

            _videoHostBorder.MouseLeftButtonDown += OnVideoHostMouseDown;
            _videoHostBorder.MouseMove += OnVideoHostMouseMove;
            _videoHostBorder.MouseLeftButtonUp += OnVideoHostMouseUp;

            // 2. Lower Ad-Popup CTA Card
            _footerBorder = new Border
            {
                Padding = new Thickness(14, 12, 14, 10)
            };
            _footerBorder.MouseLeftButtonDown += (s, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed && !(e.OriginalSource is Button))
                {
                    SafeDragMove();
                }
            };

            var footerStack = new StackPanel { Orientation = Orientation.Vertical };

            // Row A: App badge + Title/Sub + CTA button
            var adCardGrid = new Grid();
            adCardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            adCardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            adCardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var appLogo = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(10),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
                Background = CreateAccentGradient()
            };
            appLogo.Child = new TextBlock
            {
                Text = "剧",
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(appLogo, 0);

            var copyStack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            _headlineText = new TextBlock
            {
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _subheadText = new TextBlock
            {
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0)
            };
            copyStack.Children.Add(_headlineText);
            copyStack.Children.Add(_subheadText);
            Grid.SetColumn(copyStack, 1);

            _ctaButton = CreatePrimaryButton(_config.CtaText, 12, 14, 8);
            _ctaButton.VerticalAlignment = VerticalAlignment.Center;
            _ctaButton.Click += (s, e) => BringTargetToFront();
            Grid.SetColumn(_ctaButton, 2);

            adCardGrid.Children.Add(appLogo);
            adCardGrid.Children.Add(copyStack);
            adCardGrid.Children.Add(_ctaButton);

            // Row B: Subtle utility bar
            _dividerLine = new Border
            {
                Height = 1,
                Margin = new Thickness(0, 10, 0, 8)
            };

            var utilGrid = new Grid();
            utilGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            utilGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _sourceStatusText = new TextBlock
            {
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetColumn(_sourceStatusText, 0);

            var toolsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _bottomBtn = CreateUtilityChip("隐身", "沉底并从任务栏隐藏原窗口，保持画面继续播放");
            _bottomBtn.Click += (s, e) => ApplySourceHideMode(SourceHideMode.StealthBackground);

            _offscreenBtn = CreateUtilityChip("移出", "从任务栏隐藏并移出屏幕（退出或还原时自动恢复）");
            _offscreenBtn.Click += (s, e) => ApplySourceHideMode(SourceHideMode.MoveOffScreen);

            _restoreBtn = CreateUtilityChip("还原", "恢复原窗口位置并前置");
            _restoreBtn.Click += (s, e) => BringTargetToFront();

            _settingsBtn = CreateUtilityChip("样式", "自定义广告文案、弹窗宽度、主题与点击穿透");
            _settingsBtn.Click += (s, e) => OpenSettingsDialog();

            toolsRow.Children.Add(_bottomBtn);
            toolsRow.Children.Add(_offscreenBtn);
            toolsRow.Children.Add(_restoreBtn);
            toolsRow.Children.Add(_settingsBtn);
            Grid.SetColumn(toolsRow, 1);

            utilGrid.Children.Add(_sourceStatusText);
            utilGrid.Children.Add(toolsRow);

            // Row C: MuMu ADB background control bar (visible when bound to MuMu)
            _mumuControlBar = new Border
            {
                Margin = new Thickness(0, 7, 0, 0),
                Visibility = Visibility.Collapsed
            };
            var mumuRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _mumuPauseBtn = CreateUtilityChip("⏯ 暂停/播", "后台点击视频中心暂停或继续播放");
            _mumuPauseBtn.Click += (s, e) => SendMuMuTapRatio(0.5, 0.5);

            _mumuPrevBtn = CreateUtilityChip("⬆ 上一条", "后台下滑切换到上一条短剧");
            _mumuPrevBtn.Click += (s, e) => SendMuMuSwipeRatio(0.5, 0.30, 0.5, 0.76, 260);

            _mumuNextBtn = CreateUtilityChip("⬇ 下一条", "后台上滑切换到下一条短剧");
            _mumuNextBtn.Click += (s, e) => SendMuMuSwipeRatio(0.5, 0.74, 0.5, 0.28, 260);

            _mumuBackBtn = CreateUtilityChip("◀ 返回", "发送 Android 返回键");
            _mumuBackBtn.Click += (s, e) => SendMuMuKey(4);

            _mumuAutoCropBtn = CreateUtilityChip("🎯 去边框", "自动按 MuMu 安卓画面区裁剪，去掉标题栏与工具条");
            _mumuAutoCropBtn.Click += (s, e) => ResetToMuMuAutoCrop();

            mumuRow.Children.Add(_mumuPauseBtn);
            mumuRow.Children.Add(_mumuPrevBtn);
            mumuRow.Children.Add(_mumuNextBtn);
            mumuRow.Children.Add(_mumuBackBtn);
            mumuRow.Children.Add(_mumuAutoCropBtn);
            _mumuControlBar.Child = mumuRow;

            footerStack.Children.Add(adCardGrid);
            footerStack.Children.Add(_dividerLine);
            footerStack.Children.Add(utilGrid);
            footerStack.Children.Add(_mumuControlBar);
            _footerBorder.Child = footerStack;

            mainStack.Children.Add(_videoHostBorder);
            mainStack.Children.Add(_footerBorder);
            _outerContainer.Child = mainStack;
            Content = _outerContainer;

            BuildContextMenu();
            InitTrayIcon();

            _syncTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(380)
            };
            _syncTimer.Tick += (s, e) => RefreshLiveFeed();

            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            LocationChanged += (s, e) =>
            {
                _config.WindowLeft = Left;
                _config.WindowTop = Top;
                SyncOverlayPosition();
            };
            SizeChanged += (s, e) =>
            {
                ApplyWindowShape();
                SyncOverlayPosition();
                UpdateThumbnailPlacement();
            };
            IsVisibleChanged += (s, e) => SyncOverlayVisibility();
            StateChanged += (s, e) => SyncOverlayVisibility();
            Closing += (s, e) =>
            {
                if (!_isExiting)
                {
                    e.Cancel = true;
                    HideToTray();
                }
            };

            ApplyConfigToUi();
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _selfHwnd = new WindowInteropHelper(this).Handle;
            _overlayWindow = new VideoOverlayWindow { Owner = this };
            _overlayWindow.PickWindowRequested += OpenWindowPicker;
            _overlayWindow.CropRequested += OpenWindowPicker;
            _overlayWindow.ToggleTopmostRequested += ToggleTopmost;
            _overlayWindow.CloseRequested += HideToTray;

            ApplyWindowShape();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            EnsureOnScreen();
            SyncOverlayVisibility();
            SyncOverlayPosition();
            UpdateOverlayStatus();
            if (_config.AutoConnectMuMu)
            {
                ConnectOrLaunchMuMuAsync(true);
            }
            else
            {
                TryAutoRebindLastWindow();
            }
            _syncTimer.Start();
        }

        private void EnsureOnScreen()
        {
            double maxLeft = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100;
            double maxTop = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100;
            if (Left < SystemParameters.VirtualScreenLeft - 50 || Left > maxLeft ||
                Top < SystemParameters.VirtualScreenTop - 20 || Top > maxTop)
            {
                Left = SystemParameters.WorkArea.Right - Width - 36;
                Top = SystemParameters.WorkArea.Bottom - Math.Max(380, ActualHeight) - 36;
            }
        }

        private void TryAutoRebindLastWindow()
        {
            if (string.IsNullOrEmpty(_config.LastProcessName) && string.IsNullOrEmpty(_config.LastWindowTitle))
            {
                return;
            }

            uint selfPid = (uint)Process.GetCurrentProcess().Id;
            var list = NativeMethods.EnumerateVisibleAppWindows(selfPid);

            WindowEntry exact = list.Find(w =>
                string.Equals(w.ProcessName, _config.LastProcessName, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(w.Title, _config.LastWindowTitle, StringComparison.OrdinalIgnoreCase));

            if (exact == null && !string.IsNullOrEmpty(_config.LastProcessName))
            {
                exact = list.Find(w =>
                    string.Equals(w.ProcessName, _config.LastProcessName, StringComparison.OrdinalIgnoreCase));
            }

            if (exact != null)
            {
                BindTargetWindow(exact);
            }
        }

        public void OpenWindowPicker()
        {
            RunModalDialog(() =>
            {
                var dlg = new WindowPickerDialog(_targetHwnd, _config.Crop)
                {
                    Owner = this
                };

                if (dlg.ShowDialog() == true && dlg.SelectedWindow != null)
                {
                    if (dlg.CropWasModified)
                    {
                        _config.HasCustomCrop = true;
                    }
                    _config.Crop = dlg.SelectedCrop.Clamped();
                    bool stillMuMu = _isBoundToMuMu && dlg.SelectedWindow.Hwnd == _targetHwnd;
                    if (!stillMuMu)
                    {
                        ClearMuMuBindingState();
                    }
                    BindTargetWindow(dlg.SelectedWindow);
                    _configService.Save(_config);
                }
            });
        }

        private void ClearMuMuBindingState()
        {
            _isBoundToMuMu = false;
            _mumuRenderWnd = IntPtr.Zero;
            if (_mumuControlBar != null)
            {
                _mumuControlBar.Visibility = Visibility.Collapsed;
            }
        }

        public void ConnectOrLaunchMuMuAsync(bool launchIfStopped)
        {
            if (_mumuConnecting || _isExiting) return;
            _mumuConnecting = true;

            ShowPlaceholderMessage(
                "正在连接 MuMu 红果短剧...",
                "自动检测模拟器并拉起《红果免费短剧》客户端，请稍候",
                "手动选择其他窗口");
            _sourceStatusText.Text = "正在连接 MuMu...";

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string mgrPath = MuMuBridge.FindMuMuManagerPath(_config.MuMuManagerPath);
                    if (string.IsNullOrEmpty(mgrPath))
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            _mumuConnecting = false;
                            ShowPlaceholderMessage(
                                "未检测到 MuMu 模拟器",
                                "请先安装 MuMu 模拟器，或点击下方手动选择其他窗口",
                                "选择目标窗口");
                            TryAutoRebindLastWindow();
                        }));
                        return;
                    }

                    _config.MuMuManagerPath = mgrPath;
                    int vmIdx = _config.MuMuVmIndex;
                    MuMuInstanceInfo info = MuMuBridge.QueryInstanceInfo(mgrPath, vmIdx);

                    if ((info == null || !info.IsProcessStarted || !info.IsAndroidStarted) && launchIfStopped)
                    {
                        MuMuBridge.LaunchPlayer(mgrPath, vmIdx);
                        for (int i = 0; i < 40; i++)
                        {
                            if (_isExiting) return;
                            Thread.Sleep(1000);
                            info = MuMuBridge.QueryInstanceInfo(mgrPath, vmIdx);
                            if (info != null && info.IsAndroidStarted && info.MainWnd != IntPtr.Zero)
                            {
                                break;
                            }
                        }
                    }

                    if (info == null || !info.IsAndroidStarted || info.MainWnd == IntPtr.Zero)
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            _mumuConnecting = false;
                            ShowPlaceholderMessage(
                                "MuMu 尚未就绪",
                                "请确认 MuMu 模拟器已启动完成，点击下方重试或手动选窗",
                                "重试连接 MuMu");
                            _sourceStatusText.Text = "MuMu 未就绪";
                        }));
                        return;
                    }

                    string appState = MuMuBridge.GetAppState(mgrPath, MuMuBridge.HongguoPackage, vmIdx);
                    bool hongguoInstalled = !string.IsNullOrEmpty(appState) &&
                                            !string.Equals(appState, "not_installed", StringComparison.OrdinalIgnoreCase);
                    if (hongguoInstalled && !string.Equals(appState, "running", StringComparison.OrdinalIgnoreCase))
                    {
                        MuMuBridge.LaunchApp(mgrPath, MuMuBridge.HongguoPackage, vmIdx);
                        Thread.Sleep(600);
                        MuMuInstanceInfo refreshed = MuMuBridge.QueryInstanceInfo(mgrPath, vmIdx);
                        if (refreshed != null && refreshed.MainWnd != IntPtr.Zero)
                        {
                            info = refreshed;
                        }
                    }

                    string adbPath = MuMuBridge.FindAdbPath(mgrPath);
                    int sw = 900;
                    int sh = 1600;
                    if (!string.IsNullOrEmpty(adbPath))
                    {
                        MuMuBridge.EnsureAdbConnected(adbPath, info.AdbEndpoint);
                        MuMuBridge.TryGetAndroidScreenSize(adbPath, info.AdbEndpoint, out sw, out sh);
                    }

                    MuMuInstanceInfo finalInfo = info;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _mumuConnecting = false;
                        BindMuMuInstance(mgrPath, adbPath, finalInfo, sw, sh, hongguoInstalled);
                    }));
                }
                catch
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _mumuConnecting = false;
                        TryAutoRebindLastWindow();
                    }));
                }
            });
        }

        private void BindMuMuInstance(
            string mgrPath,
            string adbPath,
            MuMuInstanceInfo info,
            int screenW,
            int screenH,
            bool hongguoInstalled)
        {
            if (_isExiting || info == null) return;

            _mumuManagerPath = mgrPath;
            _mumuAdbPath = adbPath;
            _mumuAdbEndpoint = info.AdbEndpoint;
            _mumuScreenW = screenW;
            _mumuScreenH = screenH;
            _mumuRenderWnd = info.RenderWnd;

            bool useRenderDirect = NativeMethods.IsTopLevelWindow(info.RenderWnd);
            IntPtr targetHwnd = useRenderDirect ? info.RenderWnd : info.MainWnd;

            if (targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(targetHwnd))
            {
                ShowPlaceholderMessage(
                    "未找到 MuMu 可视窗口",
                    "请检查 MuMu 窗口是否被关闭或隐藏，点击下方重试",
                    "重试连接 MuMu");
                return;
            }

            _isBoundToMuMu = true;
            if (!_config.HasCustomCrop)
            {
                if (useRenderDirect)
                {
                    _config.Crop = new CropRectRatio(0, 0, 1, 1);
                }
                else
                {
                    CropRectRatio rel = NativeMethods.TryComputeChildRelativeCrop(info.MainWnd, info.RenderWnd);
                    if (rel != null)
                    {
                        _config.Crop = rel;
                    }
                }
            }

            _mumuControlBar.Visibility = Visibility.Visible;
            BindTargetWindow(new WindowEntry
            {
                Hwnd = targetHwnd,
                ProcessName = hongguoInstalled ? "MuMu·红果短剧" : "MuMu模拟器",
                Title = hongguoInstalled ? "红果免费短剧" : "MuMu安卓设备"
            });

            if (_config.AutoSendMuMuToBottom)
            {
                ApplySourceHideMode(SourceHideMode.StealthBackground);
            }
        }

        private void ResetToMuMuAutoCrop()
        {
            _config.HasCustomCrop = false;
            if (_targetHwnd != IntPtr.Zero && _targetHwnd == _mumuRenderWnd)
            {
                _config.Crop = new CropRectRatio(0, 0, 1, 1);
            }
            else if (_targetHwnd != IntPtr.Zero && _mumuRenderWnd != IntPtr.Zero)
            {
                CropRectRatio rel = NativeMethods.TryComputeChildRelativeCrop(_targetHwnd, _mumuRenderWnd);
                if (rel != null) _config.Crop = rel;
            }
            _configService.Save(_config);
            UpdateThumbnailPlacement();
        }

        private void SendMuMuTapRatio(double xRatio, double yRatio)
        {
            if (!_isBoundToMuMu || string.IsNullOrEmpty(_mumuAdbPath)) return;
            string adb = _mumuAdbPath;
            string ep = _mumuAdbEndpoint;
            int w = _mumuScreenW;
            int h = _mumuScreenH;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                MuMuBridge.TryGetAndroidScreenSize(adb, ep, out w, out h);
                _mumuScreenW = w;
                _mumuScreenH = h;
                MuMuBridge.SendAdbTap(adb, ep, (int)Math.Round(w * xRatio), (int)Math.Round(h * yRatio));
            });
        }

        private void SendMuMuSwipeRatio(double x1Ratio, double y1Ratio, double x2Ratio, double y2Ratio, int durationMs)
        {
            if (!_isBoundToMuMu || string.IsNullOrEmpty(_mumuAdbPath)) return;
            string adb = _mumuAdbPath;
            string ep = _mumuAdbEndpoint;
            int w = _mumuScreenW;
            int h = _mumuScreenH;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                MuMuBridge.TryGetAndroidScreenSize(adb, ep, out w, out h);
                _mumuScreenW = w;
                _mumuScreenH = h;
                MuMuBridge.SendAdbSwipe(
                    adb,
                    ep,
                    (int)Math.Round(w * x1Ratio),
                    (int)Math.Round(h * y1Ratio),
                    (int)Math.Round(w * x2Ratio),
                    (int)Math.Round(h * y2Ratio),
                    durationMs);
            });
        }

        private void SendMuMuKey(int keyCode)
        {
            if (!_isBoundToMuMu || string.IsNullOrEmpty(_mumuAdbPath)) return;
            string adb = _mumuAdbPath;
            string ep = _mumuAdbEndpoint;
            ThreadPool.QueueUserWorkItem(_ => MuMuBridge.SendAdbKey(adb, ep, keyCode));
        }

        private void OpenSettingsDialog()
        {
            RunModalDialog(() =>
            {
                var dlg = new PopupSettingsDialog(_config) { Owner = this };
                if (dlg.ShowDialog() == true)
                {
                    _config.Normalize();
                    _configService.Save(_config);
                    ApplyConfigToUi();
                    UpdateThumbnailPlacement();
                }
            });
        }

        private void RunModalDialog(Action showModal)
        {
            bool wasTopmost = Topmost;
            if (wasTopmost)
            {
                Topmost = false;
                if (_overlayWindow != null) _overlayWindow.Topmost = false;
            }

            try
            {
                showModal();
            }
            finally
            {
                Topmost = wasTopmost;
                _config.TopMost = wasTopmost;
                if (_overlayWindow != null) _overlayWindow.Topmost = wasTopmost;
                UpdateOverlayStatus();
            }
        }

        private void BindTargetWindow(WindowEntry entry)
        {
            if (entry == null || entry.Hwnd == IntPtr.Zero || !NativeMethods.IsWindow(entry.Hwnd))
            {
                return;
            }

            if (_targetHwnd != entry.Hwnd)
            {
                RestoreStealthAndOffscreenWindow();
                UnregisterThumbnail();
                _targetHwnd = entry.Hwnd;
                _autoRestoreFailCount = 0;
            }

            _config.LastProcessName = entry.ProcessName ?? "";
            _config.LastWindowTitle = entry.Title ?? "";
            _configService.Save(_config);

            if (_selfHwnd != IntPtr.Zero)
            {
                IntPtr thumb;
                int hr = NativeMethods.DwmRegisterThumbnail(_selfHwnd, _targetHwnd, out thumb);
                if (hr == 0 && thumb != IntPtr.Zero)
                {
                    _thumbHandle = thumb;
                }
                else
                {
                    _thumbHandle = IntPtr.Zero;
                    ShowPlaceholderMessage(
                        "无法绑定该窗口画面",
                        string.Format("DWM 返回错误码 0x{0:X8}（可能是权限更高或受保护窗口）", hr),
                        "重新选择窗口");
                }
            }

            RefreshLiveFeed();
        }

        private void UnregisterThumbnail()
        {
            if (_thumbHandle != IntPtr.Zero)
            {
                NativeMethods.DwmUnregisterThumbnail(_thumbHandle);
                _thumbHandle = IntPtr.Zero;
            }
        }

        private void RefreshLiveFeed()
        {
            if (_targetHwnd == IntPtr.Zero)
            {
                UpdateOverlayStatus();
                return;
            }

            if (!NativeMethods.IsWindow(_targetHwnd))
            {
                _movedOffscreenHwnd = IntPtr.Zero;
                _stealthTaskbarHwnd = IntPtr.Zero;
                _isInStealthMode = false;
                _targetHwnd = IntPtr.Zero;
                ClearMuMuBindingState();
                UnregisterThumbnail();
                ShowPlaceholderMessage(
                    "源窗口已关闭",
                    "原播放客户端已关闭或句柄失效，点击下方可重新一键拉起 MuMu",
                    "重试连接 MuMu");
                _sourceStatusText.Text = "未绑定窗口";
                UpdateOverlayStatus();
                return;
            }

            if (_thumbHandle == IntPtr.Zero && _selfHwnd != IntPtr.Zero)
            {
                IntPtr thumb;
                if (NativeMethods.DwmRegisterThumbnail(_selfHwnd, _targetHwnd, out thumb) == 0 && thumb != IntPtr.Zero)
                {
                    _thumbHandle = thumb;
                }
            }

            if (NativeMethods.IsIconic(_targetHwnd))
            {
                if (_config.PreventTargetMinimize && _autoRestoreFailCount < 3)
                {
                    DateTime now = DateTime.UtcNow;
                    if ((now - _lastAutoRestoreUtc).TotalMilliseconds >= 450)
                    {
                        _lastAutoRestoreUtc = now;
                        if (NativeMethods.RestoreWindowWithoutFocus(_targetHwnd))
                        {
                            _autoRestoreFailCount = 0;
                            EnterStealthMode(_config.StealthMoveOffScreen);
                        }
                        else
                        {
                            _autoRestoreFailCount++;
                        }
                    }
                }

                if (NativeMethods.IsIconic(_targetHwnd))
                {
                    SetThumbnailHidden();
                    ShowPlaceholderMessage(
                        "原窗口已最小化 · DWM 暂停渲染",
                        "Windows 最小化窗口后系统会停止输出画面；可点下方按钮恢复，或改用「隐身」隐藏",
                        "恢复原窗并继续");
                    _sourceStatusText.Text = string.Format("已暂停: {0}", _config.LastProcessName);
                    UpdateOverlayStatus(true);
                    return;
                }
            }
            else
            {
                _autoRestoreFailCount = 0;
            }

            if (_isBoundToMuMu && !_config.HasCustomCrop &&
                _mumuRenderWnd != IntPtr.Zero && _targetHwnd != _mumuRenderWnd &&
                NativeMethods.IsWindow(_mumuRenderWnd))
            {
                CropRectRatio rel = NativeMethods.TryComputeChildRelativeCrop(_targetHwnd, _mumuRenderWnd);
                if (rel != null &&
                    (Math.Abs(rel.Left - _config.Crop.Left) > 0.005 ||
                     Math.Abs(rel.Top - _config.Crop.Top) > 0.005 ||
                     Math.Abs(rel.Right - _config.Crop.Right) > 0.005 ||
                     Math.Abs(rel.Bottom - _config.Crop.Bottom) > 0.005))
                {
                    _config.Crop = rel;
                    if (_isInStealthMode && _stealthTaskbarHwnd == _targetHwnd)
                    {
                        NativeMethods.RemoveFromTaskbar(_targetHwnd);
                    }
                }
            }

            _placeholderPanel.Visibility = Visibility.Collapsed;
            UpdateThumbnailPlacement();

            string name = string.IsNullOrEmpty(_config.LastProcessName) ? "已连接" : _config.LastProcessName;
            _sourceStatusText.Text = _isInStealthMode
                ? string.Format("源: {0} (隐身)", name)
                : string.Format("源: {0}", name);
            UpdateOverlayStatus(false);
        }

        private void UpdateThumbnailPlacement()
        {
            if (_thumbHandle == IntPtr.Zero || _targetHwnd == IntPtr.Zero || NativeMethods.IsIconic(_targetHwnd))
            {
                return;
            }

            NativeMethods.PSIZE srcSize;
            if (NativeMethods.DwmQueryThumbnailSourceSize(_thumbHandle, out srcSize) != 0 ||
                srcSize.cx <= 0 || srcSize.cy <= 0)
            {
                return;
            }

            IntRect srcRect = CropMath.ComputeSourceRect(srcSize.cx, srcSize.cy, _config.Crop);
            double desiredVideoHeightDip = CropMath.ComputeVideoAreaHeightDip(
                srcRect.Width,
                srcRect.Height,
                _config.PopupWidth,
                140.0,
                _config.MaxVideoHeight);

            if (Math.Abs(_currentVideoHeightDip - desiredVideoHeightDip) > 0.5 ||
                Math.Abs(_videoHostBorder.Height - desiredVideoHeightDip) > 0.5)
            {
                _currentVideoHeightDip = desiredVideoHeightDip;
                _videoHostBorder.Height = desiredVideoHeightDip;
                UpdateLayout();
                ApplyWindowShape();
                SyncOverlayPosition();
            }

            double dpiX, dpiY;
            GetDpiScale(out dpiX, out dpiY);

            System.Windows.Point hostTopLeftDip = _videoHostBorder.TranslatePoint(new System.Windows.Point(0, 0), this);
            double hostW = _videoHostBorder.ActualWidth > 1 ? _videoHostBorder.ActualWidth : Math.Max(1, _config.PopupWidth - 2);
            double hostH = _videoHostBorder.ActualHeight > 1 ? _videoHostBorder.ActualHeight : _currentVideoHeightDip;

            int containerPxX = Math.Max(0, (int)Math.Round(hostTopLeftDip.X * dpiX));
            int containerPxY = Math.Max(0, (int)Math.Round(hostTopLeftDip.Y * dpiY));
            int containerPxW = Math.Max(1, (int)Math.Round(hostW * dpiX));
            int containerPxH = Math.Max(1, (int)Math.Round(hostH * dpiY));
            IntRect destRect = CropMath.ComputeFitDestinationRect(
                containerPxX, containerPxY, containerPxW, containerPxH, srcRect.Width, srcRect.Height);

            _lastSrcRect = srcRect;
            _lastDestRect = destRect;

            var props = new NativeMethods.DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = NativeMethods.DWM_TNP_RECTDESTINATION |
                          NativeMethods.DWM_TNP_RECTSOURCE |
                          NativeMethods.DWM_TNP_OPACITY |
                          NativeMethods.DWM_TNP_VISIBLE |
                          NativeMethods.DWM_TNP_SOURCECLIENTAREAONLY,
                rcDestination = NativeMethods.ToNativeRect(destRect),
                rcSource = NativeMethods.ToNativeRect(srcRect),
                opacity = 255,
                fVisible = true,
                fSourceClientAreaOnly = false
            };

            NativeMethods.DwmUpdateThumbnailProperties(_thumbHandle, ref props);
        }

        private void SetThumbnailHidden()
        {
            if (_thumbHandle == IntPtr.Zero) return;
            var props = new NativeMethods.DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = NativeMethods.DWM_TNP_VISIBLE,
                fVisible = false
            };
            NativeMethods.DwmUpdateThumbnailProperties(_thumbHandle, ref props);
        }

        private void ShowPlaceholderMessage(string title, string sub, string actionText)
        {
            _placeholderTitle.Text = title;
            _placeholderSub.Text = sub;
            _placeholderActionBtn.Content = actionText;
            _placeholderPanel.Visibility = Visibility.Visible;
        }

        private void HandlePlaceholderButtonClick()
        {
            if (_targetHwnd != IntPtr.Zero && NativeMethods.IsWindow(_targetHwnd) && NativeMethods.IsIconic(_targetHwnd))
            {
                BringTargetToFront();
            }
            else if (string.Equals(_placeholderActionBtn.Content as string, "重试连接 MuMu", StringComparison.Ordinal))
            {
                ConnectOrLaunchMuMuAsync(true);
            }
            else
            {
                OpenWindowPicker();
            }
        }

        private void ApplySourceHideMode(SourceHideMode mode)
        {
            if (_targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(_targetHwnd))
            {
                OpenWindowPicker();
                return;
            }

            if (mode == SourceHideMode.StealthBackground)
            {
                EnterStealthMode(_config.StealthMoveOffScreen);
            }
            else if (mode == SourceHideMode.SendToBottom)
            {
                RestoreStealthAndOffscreenWindow();
                NativeMethods.RestoreWindowWithoutFocus(_targetHwnd);
                NativeMethods.SendWindowToBottom(_targetHwnd);
            }
            else if (mode == SourceHideMode.MoveOffScreen)
            {
                EnterStealthMode(true);
            }

            RefreshLiveFeed();
        }

        private void EnterStealthMode(bool moveOffScreenToo)
        {
            if (_targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(_targetHwnd)) return;

            if (NativeMethods.IsIconic(_targetHwnd))
            {
                NativeMethods.RestoreWindowWithoutFocus(_targetHwnd);
            }

            if (NativeMethods.RemoveFromTaskbar(_targetHwnd))
            {
                _stealthTaskbarHwnd = _targetHwnd;
            }
            _isInStealthMode = true;

            if (moveOffScreenToo)
            {
                if (_movedOffscreenHwnd != _targetHwnd)
                {
                    NativeMethods.RECT rect;
                    if (NativeMethods.TryGetWindowBounds(_targetHwnd, out rect))
                    {
                        _savedOffscreenRect = rect;
                        _movedOffscreenHwnd = _targetHwnd;
                    }
                }

                double dpiX, dpiY;
                GetDpiScale(out dpiX, out dpiY);
                int offX = (int)Math.Round((SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth + 80) * dpiX);
                int offY = (int)Math.Round(SystemParameters.VirtualScreenTop * dpiY);
                NativeMethods.MoveWindowPosition(_targetHwnd, offX, offY, sendToBottom: true);
            }
            else
            {
                RestoreMovedSourceWindow();
                NativeMethods.SendWindowToBottom(_targetHwnd);
            }
        }

        private void RestoreMovedSourceWindow()
        {
            if (_movedOffscreenHwnd != IntPtr.Zero && NativeMethods.IsWindow(_movedOffscreenHwnd))
            {
                NativeMethods.MoveWindowPosition(_movedOffscreenHwnd, _savedOffscreenRect.Left, _savedOffscreenRect.Top);
            }
            _movedOffscreenHwnd = IntPtr.Zero;
        }

        private void RestoreStealthAndOffscreenWindow()
        {
            RestoreMovedSourceWindow();
            if (_stealthTaskbarHwnd != IntPtr.Zero && NativeMethods.IsWindow(_stealthTaskbarHwnd))
            {
                NativeMethods.AddToTaskbar(_stealthTaskbarHwnd);
            }
            _stealthTaskbarHwnd = IntPtr.Zero;
            _isInStealthMode = false;
        }

        private void BringTargetToFront()
        {
            if (_targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(_targetHwnd))
            {
                OpenWindowPicker();
                return;
            }

            RestoreStealthAndOffscreenWindow();
            NativeMethods.BringWindowToFront(_targetHwnd);
            RefreshLiveFeed();
        }

        private void OnVideoHostMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;

            if (e.ClickCount == 2 && _targetHwnd != IntPtr.Zero)
            {
                _videoDragPending = false;
                BringTargetToFront();
                return;
            }

            if (_config.ForwardVideoClick && _targetHwnd != IntPtr.Zero && !NativeMethods.IsIconic(_targetHwnd))
            {
                _videoMouseDownDip = e.GetPosition(_videoHostBorder);
                _videoDragPending = true;
            }
            else
            {
                _videoDragPending = false;
                SafeDragMove();
            }
        }

        private void OnVideoHostMouseMove(object sender, MouseEventArgs e)
        {
            if (!_videoDragPending || e.LeftButton != MouseButtonState.Pressed) return;

            System.Windows.Point current = e.GetPosition(_videoHostBorder);
            double dx = current.X - _videoMouseDownDip.X;
            double dy = current.Y - _videoMouseDownDip.Y;
            if (dx * dx + dy * dy > 25.0)
            {
                _videoDragPending = false;
                SafeDragMove();
            }
        }

        private void OnVideoHostMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_videoDragPending) return;
            _videoDragPending = false;

            if (_targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(_targetHwnd)) return;

            System.Windows.Point clickDip = e.GetPosition(this);
            double dpiX, dpiY;
            GetDpiScale(out dpiX, out dpiY);
            int px = (int)Math.Round(clickDip.X * dpiX);
            int py = (int)Math.Round(clickDip.Y * dpiY);

            int srcX, srcY;
            if (CropMath.MapDestClickToSourcePoint(px, py, _lastDestRect, _lastSrcRect, out srcX, out srcY))
            {
                NativeMethods.TryForwardLeftClick(_targetHwnd, srcX, srcY);
            }
        }

        private void SafeDragMove()
        {
            try
            {
                DragMove();
                _config.WindowLeft = Left;
                _config.WindowTop = Top;
                _configService.Save(_config);
            }
            catch
            {
                // Ignore if mouse button was released before DragMove started.
            }
        }

        private void ToggleTopmost()
        {
            Topmost = !Topmost;
            _config.TopMost = Topmost;
            _configService.Save(_config);
            if (_overlayWindow != null) _overlayWindow.Topmost = Topmost;
            UpdateOverlayStatus();
        }

        private void ApplyConfigToUi()
        {
            Width = _config.PopupWidth;
            Topmost = _config.TopMost;

            _headlineText.Text = _config.Headline;
            _subheadText.Text = _config.Subhead;
            _ctaButton.Content = _config.CtaText;

            bool dark = _config.DarkTheme;
            _footerBorder.Background = new SolidColorBrush(dark
                ? System.Windows.Media.Color.FromRgb(24, 27, 35)
                : System.Windows.Media.Colors.White);
            _headlineText.Foreground = new SolidColorBrush(dark
                ? System.Windows.Media.Colors.White
                : System.Windows.Media.Color.FromRgb(22, 24, 35));
            _subheadText.Foreground = new SolidColorBrush(dark
                ? System.Windows.Media.Color.FromRgb(156, 163, 175)
                : System.Windows.Media.Color.FromRgb(107, 114, 128));
            _sourceStatusText.Foreground = new SolidColorBrush(dark
                ? System.Windows.Media.Color.FromRgb(138, 145, 160)
                : System.Windows.Media.Color.FromRgb(120, 126, 138));
            _dividerLine.Background = new SolidColorBrush(dark
                ? System.Windows.Media.Color.FromArgb(26, 255, 255, 255)
                : System.Windows.Media.Color.FromRgb(236, 238, 243));

            StyleUtilityChip(_bottomBtn, dark);
            StyleUtilityChip(_offscreenBtn, dark);
            StyleUtilityChip(_restoreBtn, dark);
            StyleUtilityChip(_settingsBtn, dark);
            StyleUtilityChip(_mumuPauseBtn, dark);
            StyleUtilityChip(_mumuPrevBtn, dark);
            StyleUtilityChip(_mumuNextBtn, dark);
            StyleUtilityChip(_mumuBackBtn, dark);
            StyleUtilityChip(_mumuAutoCropBtn, dark);

            _videoHostBorder.Cursor = _config.ForwardVideoClick ? Cursors.Hand : Cursors.SizeAll;

            if (_overlayWindow != null) _overlayWindow.Topmost = Topmost;
            if (IsLoaded) UpdateLayout();
            UpdateOverlayStatus();
            ApplyWindowShape();
            SyncOverlayPosition();
        }

        private void UpdateOverlayStatus(bool isPaused = false)
        {
            if (_overlayWindow == null) return;
            bool hasTarget = _targetHwnd != IntPtr.Zero && NativeMethods.IsWindow(_targetHwnd);
            _overlayWindow.UpdateStatus(_config.BadgeText, hasTarget, isPaused, Topmost, _config.ForwardVideoClick);
        }

        private void SyncOverlayPosition()
        {
            if (_overlayWindow == null || !IsLoaded) return;
            _overlayWindow.SyncBounds(Left, Top, Width, _currentVideoHeightDip);
        }

        private void SyncOverlayVisibility()
        {
            if (_overlayWindow == null) return;
            if (IsVisible && WindowState != WindowState.Minimized)
            {
                _overlayWindow.Topmost = Topmost;
                if (!_overlayWindow.IsVisible)
                {
                    _overlayWindow.Show();
                }
                SyncOverlayPosition();
            }
            else if (_overlayWindow.IsVisible)
            {
                _overlayWindow.Hide();
            }
        }

        private void ApplyWindowShape()
        {
            if (_selfHwnd == IntPtr.Zero || ActualWidth <= 0 || ActualHeight <= 0) return;
            double dpiX, dpiY;
            GetDpiScale(out dpiX, out dpiY);
            int wPx = (int)Math.Round(ActualWidth * dpiX);
            int hPx = (int)Math.Round(ActualHeight * dpiY);
            int rPx = (int)Math.Round(16 * dpiX);
            NativeMethods.ApplyRoundedCorners(_selfHwnd, wPx, hPx, rPx);
        }

        private void GetDpiScale(out double scaleX, out double scaleY)
        {
            var src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                scaleX = src.CompositionTarget.TransformToDevice.M11;
                scaleY = src.CompositionTarget.TransformToDevice.M22;
                return;
            }
            scaleX = 1.0;
            scaleY = 1.0;
        }

        private void BuildContextMenu()
        {
            var menu = new ContextMenu();

            var mumuItem = new MenuItem { Header = "一键连接 MuMu 并打开红果短剧" };
            mumuItem.Click += (s, e) => ConnectOrLaunchMuMuAsync(true);

            var pickItem = new MenuItem { Header = "选择 / 切换其他目标窗口..." };
            pickItem.Click += (s, e) => OpenWindowPicker();

            var cropItem = new MenuItem { Header = "框选视频裁剪区域..." };
            cropItem.Click += (s, e) => OpenWindowPicker();

            var settingsItem = new MenuItem { Header = "广告文案与外观设置..." };
            settingsItem.Click += (s, e) => OpenSettingsDialog();

            var bottomItem = new MenuItem { Header = "将原窗口隐身后台（沉底 + 隐藏任务栏）" };
            bottomItem.Click += (s, e) => ApplySourceHideMode(SourceHideMode.StealthBackground);

            var offscreenItem = new MenuItem { Header = "将原窗口移出屏幕" };
            offscreenItem.Click += (s, e) => ApplySourceHideMode(SourceHideMode.MoveOffScreen);

            var restoreItem = new MenuItem { Header = "恢复并显示原窗口" };
            restoreItem.Click += (s, e) => BringTargetToFront();

            var exitItem = new MenuItem { Header = "退出程序（自动恢复原窗口）" };
            exitItem.Click += (s, e) => ExitApplication();

            menu.Items.Add(mumuItem);
            menu.Items.Add(pickItem);
            menu.Items.Add(cropItem);
            menu.Items.Add(settingsItem);
            menu.Items.Add(new Separator());
            menu.Items.Add(bottomItem);
            menu.Items.Add(offscreenItem);
            menu.Items.Add(restoreItem);
            menu.Items.Add(new Separator());
            menu.Items.Add(exitItem);

            ContextMenu = menu;
        }

        private void InitTrayIcon()
        {
            var trayMenu = new WinForms.ContextMenu();
            trayMenu.MenuItems.Add("显示弹窗", (s, e) => ShowFromTray());
            trayMenu.MenuItems.Add("一键连接 MuMu 红果短剧", (s, e) => { ShowFromTray(); ConnectOrLaunchMuMuAsync(true); });
            trayMenu.MenuItems.Add("选择其他目标窗口...", (s, e) => { ShowFromTray(); OpenWindowPicker(); });
            trayMenu.MenuItems.Add("恢复原窗口位置", (s, e) => BringTargetToFront());
            trayMenu.MenuItems.Add("-");
            trayMenu.MenuItems.Add("退出", (s, e) => ExitApplication());

            Icon appIcon = null;
            try
            {
                appIcon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
            }
            catch
            {
                appIcon = SystemIcons.Application;
            }

            _notifyIcon = new WinForms.NotifyIcon
            {
                Icon = appIcon ?? SystemIcons.Application,
                Text = "短剧广告弹窗",
                Visible = true,
                ContextMenu = trayMenu
            };
            _notifyIcon.DoubleClick += (s, e) => ShowFromTray();
        }

        public void ShowFromTray()
        {
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            SyncOverlayVisibility();
        }

        private void HideToTray()
        {
            Hide();
            if (_overlayWindow != null && _overlayWindow.IsVisible)
            {
                _overlayWindow.Hide();
            }
        }

        public void ExitApplication()
        {
            if (_isExiting) return;
            _isExiting = true;

            _syncTimer.Stop();
            RestoreStealthAndOffscreenWindow();
            UnregisterThumbnail();
            _configService.Save(_config);

            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
                _notifyIcon = null;
            }

            if (_overlayWindow != null)
            {
                _overlayWindow.Close();
                _overlayWindow = null;
            }

            Close();
            Application.Current.Shutdown();
        }

        private static System.Windows.Media.LinearGradientBrush CreateAccentGradient()
        {
            return new System.Windows.Media.LinearGradientBrush(
                System.Windows.Media.Color.FromRgb(255, 90, 54),
                System.Windows.Media.Color.FromRgb(245, 45, 86),
                new System.Windows.Point(0, 0),
                new System.Windows.Point(1, 1));
        }

        private static Button CreatePrimaryButton(string text, double fontSize, double padH, double padV)
        {
            var btn = new Button
            {
                Content = text,
                Foreground = System.Windows.Media.Brushes.White,
                Background = CreateAccentGradient(),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(padH, padV, padH, padV),
                FontSize = fontSize,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };

            var template = new ControlTemplate(typeof(Button));
            var borderFactory = new FrameworkElementFactory(typeof(Border), "bd");
            borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(17));
            borderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            var contentFactory = new FrameworkElementFactory(typeof(ContentPresenter));
            contentFactory.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            contentFactory.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(contentFactory);
            template.VisualTree = borderFactory;

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.9, "bd"));
            template.Triggers.Add(hover);

            btn.Template = template;
            return btn;
        }

        private static Button CreateUtilityChip(string text, string tooltip)
        {
            var btn = new Button
            {
                Content = text,
                ToolTip = tooltip,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(7, 3, 7, 3),
                Margin = new Thickness(4, 0, 0, 0),
                FontSize = 10.5,
                FontWeight = FontWeights.Medium,
                Cursor = Cursors.Hand
            };

            var template = new ControlTemplate(typeof(Button));
            var borderFactory = new FrameworkElementFactory(typeof(Border), "bd");
            borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            borderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            var contentFactory = new FrameworkElementFactory(typeof(ContentPresenter));
            contentFactory.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            contentFactory.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(contentFactory);
            template.VisualTree = borderFactory;

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.82, "bd"));
            template.Triggers.Add(hover);

            btn.Template = template;
            return btn;
        }

        private static void StyleUtilityChip(Button btn, bool dark)
        {
            btn.Background = new SolidColorBrush(dark
                ? System.Windows.Media.Color.FromRgb(40, 45, 58)
                : System.Windows.Media.Color.FromRgb(242, 244, 248));
            btn.Foreground = new SolidColorBrush(dark
                ? System.Windows.Media.Color.FromRgb(209, 213, 219)
                : System.Windows.Media.Color.FromRgb(75, 85, 99));
        }
    }
}
