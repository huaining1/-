using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DramaAdPopup
{
    /// <summary>
    /// Transparent owned overlay drawn directly over the live preview box inside WindowPickerDialog,
    /// allowing WYSIWYG drag-selection of the video crop rectangle without DWM airspace bugs.
    /// </summary>
    public class CropOverlayWindow : Window
    {
        private readonly Path _maskPath;
        private readonly Border _selectionBox;
        private readonly TextBlock _coordBadge;

        private CropRectRatio _crop;
        private bool _isDragging;
        private Point _dragStart;

        public event Action<CropRectRatio> CropChanged;

        public CropOverlayWindow(CropRectRatio initialCrop)
        {
            _crop = (initialCrop ?? new CropRectRatio()).Clamped();

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            // 1/255 alpha ensures full area captures mouse drag events for drawing the crop rectangle.
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            ShowActivated = false;
            Cursor = Cursors.Cross;

            SourceInitialized += (s, e) =>
            {
                NativeMethods.HideFromAltTab(new WindowInteropHelper(this).Handle);
            };

            var canvas = new Canvas();

            _maskPath = new Path
            {
                Fill = new SolidColorBrush(Color.FromArgb(135, 8, 10, 15)),
                IsHitTestVisible = false
            };

            _selectionBox = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(255, 90, 54)),
                BorderThickness = new Thickness(2),
                IsHitTestVisible = false
            };

            var badgeBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(200, 255, 90, 54)),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 2, 6, 2),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(4)
            };
            _coordBadge = new TextBlock
            {
                Foreground = Brushes.White,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold
            };
            badgeBorder.Child = _coordBadge;
            _selectionBox.Child = badgeBorder;

            canvas.Children.Add(_maskPath);
            canvas.Children.Add(_selectionBox);
            Content = canvas;

            SizeChanged += (s, e) => RedrawOverlay();
            MouseLeftButtonDown += OnMouseDown;
            MouseMove += OnMouseMove;
            MouseLeftButtonUp += OnMouseUp;
        }

        public void SetCrop(CropRectRatio crop)
        {
            _crop = (crop ?? new CropRectRatio()).Clamped();
            RedrawOverlay();
        }

        public void SyncScreenBounds(double leftDip, double topDip, double widthDip, double heightDip)
        {
            if (widthDip < 10 || heightDip < 10) return;
            Left = leftDip;
            Top = topDip;
            Width = widthDip;
            Height = heightDip;
            RedrawOverlay();
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (ActualWidth < 10 || ActualHeight < 10) return;
            _dragStart = ClampToBounds(e.GetPosition(this));
            _isDragging = true;
            CaptureMouse();
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging || e.LeftButton != MouseButtonState.Pressed) return;
            Point cur = ClampToBounds(e.GetPosition(this));
            UpdateCropFromPoints(_dragStart, cur);
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging) return;
            _isDragging = false;
            ReleaseMouseCapture();

            Point cur = ClampToBounds(e.GetPosition(this));
            double dx = Math.Abs(cur.X - _dragStart.X);
            double dy = Math.Abs(cur.Y - _dragStart.Y);
            if (dx >= 6 || dy >= 6)
            {
                UpdateCropFromPoints(_dragStart, cur);
            }
        }

        private void UpdateCropFromPoints(Point a, Point b)
        {
            if (ActualWidth <= 0 || ActualHeight <= 0) return;
            double l = Math.Min(a.X, b.X) / ActualWidth;
            double t = Math.Min(a.Y, b.Y) / ActualHeight;
            double r = Math.Max(a.X, b.X) / ActualWidth;
            double d = Math.Max(a.Y, b.Y) / ActualHeight;

            _crop = new CropRectRatio(l, t, r, d).Clamped(0.05);
            RedrawOverlay();
            if (CropChanged != null) CropChanged(_crop);
        }

        private Point ClampToBounds(Point p)
        {
            double x = Math.Max(0, Math.Min(ActualWidth, p.X));
            double y = Math.Max(0, Math.Min(ActualHeight, p.Y));
            return new Point(x, y);
        }

        private void RedrawOverlay()
        {
            if (ActualWidth <= 0 || ActualHeight <= 0) return;

            double x = _crop.Left * ActualWidth;
            double y = _crop.Top * ActualHeight;
            double w = (_crop.Right - _crop.Left) * ActualWidth;
            double h = (_crop.Bottom - _crop.Top) * ActualHeight;

            Canvas.SetLeft(_selectionBox, x);
            Canvas.SetTop(_selectionBox, y);
            _selectionBox.Width = Math.Max(4, w);
            _selectionBox.Height = Math.Max(4, h);

            _coordBadge.Text = string.Format("{0:P0} × {1:P0}", _crop.Right - _crop.Left, _crop.Bottom - _crop.Top);

            var outer = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
            var inner = new RectangleGeometry(new Rect(x, y, Math.Max(1, w), Math.Max(1, h)));
            _maskPath.Data = new CombinedGeometry(GeometryCombineMode.Exclude, outer, inner);
        }
    }

    public class WindowPickerDialog : Window
    {
        private readonly IntPtr _initialTargetHwnd;
        private readonly TextBox _searchBox;
        private readonly ListBox _windowList;
        private readonly Border _previewHostBorder;
        private readonly TextBlock _previewHintText;
        private readonly TextBlock _cropSummaryText;
        private readonly Button _restoreSelectedBtn;

        private List<WindowEntry> _allWindows = new List<WindowEntry>();
        private IntPtr _dialogHwnd = IntPtr.Zero;
        private IntPtr _previewThumb = IntPtr.Zero;
        private WindowEntry _currentPreviewEntry;
        private int _previewSrcW;
        private int _previewSrcH;
        private CropOverlayWindow _cropOverlay;

        public WindowEntry SelectedWindow { get; private set; }
        public CropRectRatio SelectedCrop { get; private set; }
        public bool CropWasModified { get; private set; }

        public WindowPickerDialog(IntPtr initialTargetHwnd, CropRectRatio initialCrop)
        {
            _initialTargetHwnd = initialTargetHwnd;
            SelectedCrop = (initialCrop ?? new CropRectRatio()).Clamped();

            Title = "选择目标客户端窗口 & 框选视频区域";
            Width = 940;
            Height = 610;
            MinWidth = 760;
            MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = new SolidColorBrush(Color.FromRgb(245, 246, 250));
            AllowsTransparency = false;

            var rootGrid = new Grid { Margin = new Thickness(14) };
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(310) });
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left column: Window list
            var leftCard = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(10),
                BorderBrush = new SolidColorBrush(Color.FromRgb(229, 231, 235)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12)
            };
            var leftGrid = new Grid();
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var leftHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var refreshBtn = new Button
            {
                Content = "刷新列表",
                Padding = new Thickness(10, 4, 10, 4),
                Cursor = Cursors.Hand
            };
            refreshBtn.Click += (s, e) => LoadWindows();
            DockPanel.SetDock(refreshBtn, Dock.Right);
            leftHeader.Children.Add(refreshBtn);
            leftHeader.Children.Add(new TextBlock
            {
                Text = "运行中的桌面窗口",
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetRow(leftHeader, 0);

            _searchBox = new TextBox
            {
                Height = 30,
                Padding = new Thickness(8, 5, 8, 4),
                Margin = new Thickness(0, 0, 0, 8),
                ToolTip = "输入窗口标题或进程名过滤（例如：红果 / chrome / msedge）"
            };
            _searchBox.TextChanged += (s, e) => ApplyFilter();
            Grid.SetRow(_searchBox, 1);

            _windowList = new ListBox
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(229, 231, 235)),
                BorderThickness = new Thickness(1),
                DisplayMemberPath = "DisplayLabel"
            };
            _windowList.SelectionChanged += (s, e) =>
            {
                var entry = _windowList.SelectedItem as WindowEntry;
                AttachPreview(entry);
            };
            Grid.SetRow(_windowList, 2);

            leftGrid.Children.Add(leftHeader);
            leftGrid.Children.Add(_searchBox);
            leftGrid.Children.Add(_windowList);
            leftCard.Child = leftGrid;
            Grid.SetColumn(leftCard, 0);

            // Right column: Preview + Crop controls
            var rightCard = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(10),
                BorderBrush = new SolidColorBrush(Color.FromRgb(229, 231, 235)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12)
            };
            var rightGrid = new Grid();
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var presetBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            presetBar.Children.Add(CreatePresetButton("全窗口", () => SetCropPreset(new CropRectRatio(0, 0, 1, 1))));
            presetBar.Children.Add(CreatePresetButton("居中竖屏 9:16", () =>
                SetCropPreset(CropMath.ComputeCenteredAspectCrop(_previewSrcW, _previewSrcH, 9.0 / 16.0))));
            presetBar.Children.Add(CreatePresetButton("居中区域 60%", () =>
                SetCropPreset(new CropRectRatio(0.2, 0.12, 0.8, 0.88))));
            presetBar.Children.Add(CreatePresetButton("居中横屏 16:9", () =>
                SetCropPreset(CropMath.ComputeCenteredAspectCrop(_previewSrcW, _previewSrcH, 16.0 / 9.0))));

            _restoreSelectedBtn = CreatePresetButton("展开该窗口", () =>
            {
                if (_currentPreviewEntry != null)
                {
                    NativeMethods.BringWindowToFront(_currentPreviewEntry.Hwnd);
                    NativeMethods.BringWindowToFront(_dialogHwnd);
                    AttachPreview(_currentPreviewEntry);
                }
            });
            _restoreSelectedBtn.Visibility = Visibility.Collapsed;
            presetBar.Children.Add(_restoreSelectedBtn);
            Grid.SetRow(presetBar, 0);

            var tipText = new TextBlock
            {
                Text = "直接在下方实时预览画面中按住左键拖拽，框选要裁剪播放的视频区域：",
                Foreground = new SolidColorBrush(Color.FromRgb(75, 85, 99)),
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 8)
            };
            Grid.SetRow(tipText, 1);

            _previewHostBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(15, 18, 25)),
                CornerRadius = new CornerRadius(6)
            };
            _previewHintText = new TextBlock
            {
                Text = "请在左侧选择一个正在运行的窗口",
                Foreground = new SolidColorBrush(Color.FromRgb(180, 188, 200)),
                FontSize = 13,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(24)
            };
            _previewHostBorder.Child = _previewHintText;
            Grid.SetRow(_previewHostBorder, 2);

            var bottomRow = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var okBtn = new Button
            {
                Content = "应用到广告弹窗",
                Padding = new Thickness(16, 7, 16, 7),
                Background = new SolidColorBrush(Color.FromRgb(245, 45, 86)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                Margin = new Thickness(8, 0, 0, 0)
            };
            okBtn.Click += (s, e) => ConfirmSelection();

            var cancelBtn = new Button
            {
                Content = "取消",
                Padding = new Thickness(14, 7, 14, 7),
                Cursor = Cursors.Hand
            };
            cancelBtn.Click += (s, e) => { DialogResult = false; Close(); };

            DockPanel.SetDock(okBtn, Dock.Right);
            DockPanel.SetDock(cancelBtn, Dock.Right);
            bottomRow.Children.Add(okBtn);
            bottomRow.Children.Add(cancelBtn);

            _cropSummaryText = new TextBlock
            {
                Foreground = new SolidColorBrush(Color.FromRgb(107, 114, 128)),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            bottomRow.Children.Add(_cropSummaryText);
            Grid.SetRow(bottomRow, 3);

            rightGrid.Children.Add(presetBar);
            rightGrid.Children.Add(tipText);
            rightGrid.Children.Add(_previewHostBorder);
            rightGrid.Children.Add(bottomRow);
            rightCard.Child = rightGrid;
            Grid.SetColumn(rightCard, 2);

            rootGrid.Children.Add(leftCard);
            rootGrid.Children.Add(rightCard);
            Content = rootGrid;

            SourceInitialized += (s, e) =>
            {
                _dialogHwnd = new WindowInteropHelper(this).Handle;
                _cropOverlay = new CropOverlayWindow(SelectedCrop) { Owner = this };
                _cropOverlay.CropChanged += c =>
                {
                    SelectedCrop = c.Clamped();
                    CropWasModified = true;
                    UpdateCropSummaryText();
                };
            };

            Loaded += (s, e) =>
            {
                LoadWindows();
                UpdateCropSummaryText();
            };
            LocationChanged += (s, e) => UpdatePreviewPlacement();
            SizeChanged += (s, e) => UpdatePreviewPlacement();
            Closing += (s, e) =>
            {
                UnregisterPreview();
                if (_cropOverlay != null)
                {
                    _cropOverlay.Close();
                    _cropOverlay = null;
                }
            };
        }

        private void LoadWindows()
        {
            uint selfPid = (uint)Process.GetCurrentProcess().Id;
            _allWindows = NativeMethods.EnumerateVisibleAppWindows(selfPid);
            ApplyFilter();

            if (_initialTargetHwnd != IntPtr.Zero)
            {
                foreach (var item in _windowList.Items)
                {
                    var w = item as WindowEntry;
                    if (w != null && w.Hwnd == _initialTargetHwnd)
                    {
                        _windowList.SelectedItem = w;
                        _windowList.ScrollIntoView(w);
                        break;
                    }
                }
            }
            else if (_windowList.Items.Count > 0 && _windowList.SelectedItem == null)
            {
                _windowList.SelectedIndex = 0;
            }
        }

        private void ApplyFilter()
        {
            string kw = (_searchBox.Text ?? "").Trim();
            _windowList.Items.Clear();

            foreach (var w in _allWindows)
            {
                if (string.IsNullOrEmpty(kw) ||
                    w.Title.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    w.ProcessName.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _windowList.Items.Add(w);
                }
            }
        }

        private void AttachPreview(WindowEntry entry)
        {
            UnregisterPreview();
            _currentPreviewEntry = entry;
            _previewSrcW = 0;
            _previewSrcH = 0;

            if (entry == null || _dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(entry.Hwnd))
            {
                HideCropOverlay();
                _restoreSelectedBtn.Visibility = Visibility.Collapsed;
                _previewHintText.Text = "请在左侧选择一个运行中的窗口";
                _previewHintText.Visibility = Visibility.Visible;
                return;
            }

            if (NativeMethods.IsIconic(entry.Hwnd))
            {
                HideCropOverlay();
                _restoreSelectedBtn.Visibility = Visibility.Visible;
                _previewHintText.Text = "该窗口当前已最小化，DWM 无法预览画面。\n请先点击上方「展开该窗口」，再框选视频区域。";
                _previewHintText.Visibility = Visibility.Visible;
                return;
            }

            _restoreSelectedBtn.Visibility = Visibility.Collapsed;

            IntPtr thumb;
            int hr = NativeMethods.DwmRegisterThumbnail(_dialogHwnd, entry.Hwnd, out thumb);
            if (hr != 0 || thumb == IntPtr.Zero)
            {
                HideCropOverlay();
                _previewHintText.Text = string.Format("无法预览该窗口（DWM 错误码 0x{0:X8}）", hr);
                _previewHintText.Visibility = Visibility.Visible;
                return;
            }

            _previewThumb = thumb;
            _previewHintText.Visibility = Visibility.Collapsed;
            UpdatePreviewPlacement();
        }

        private void UpdatePreviewPlacement()
        {
            if (_previewThumb == IntPtr.Zero || _currentPreviewEntry == null ||
                !NativeMethods.IsWindow(_currentPreviewEntry.Hwnd) || NativeMethods.IsIconic(_currentPreviewEntry.Hwnd))
            {
                HideCropOverlay();
                return;
            }

            NativeMethods.PSIZE srcSize;
            if (NativeMethods.DwmQueryThumbnailSourceSize(_previewThumb, out srcSize) != 0 ||
                srcSize.cx <= 0 || srcSize.cy <= 0)
            {
                HideCropOverlay();
                return;
            }

            _previewSrcW = srcSize.cx;
            _previewSrcH = srcSize.cy;

            var src = PresentationSource.FromVisual(this);
            double dpiX = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformToDevice.M11 : 1.0;
            double dpiY = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformToDevice.M22 : 1.0;

            Point hostTopLeftDip = _previewHostBorder.TranslatePoint(new Point(0, 0), this);
            int hostPxX = (int)Math.Round(hostTopLeftDip.X * dpiX);
            int hostPxY = (int)Math.Round(hostTopLeftDip.Y * dpiY);
            int hostPxW = Math.Max(1, (int)Math.Round(_previewHostBorder.ActualWidth * dpiX));
            int hostPxH = Math.Max(1, (int)Math.Round(_previewHostBorder.ActualHeight * dpiY));

            IntRect fitPx = CropMath.ComputeFitDestinationRect(hostPxX, hostPxY, hostPxW, hostPxH, srcSize.cx, srcSize.cy);

            var props = new NativeMethods.DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = NativeMethods.DWM_TNP_RECTDESTINATION |
                          NativeMethods.DWM_TNP_RECTSOURCE |
                          NativeMethods.DWM_TNP_OPACITY |
                          NativeMethods.DWM_TNP_VISIBLE |
                          NativeMethods.DWM_TNP_SOURCECLIENTAREAONLY,
                rcDestination = NativeMethods.ToNativeRect(fitPx),
                rcSource = new NativeMethods.RECT { Left = 0, Top = 0, Right = srcSize.cx, Bottom = srcSize.cy },
                opacity = 255,
                fVisible = true,
                fSourceClientAreaOnly = false
            };
            NativeMethods.DwmUpdateThumbnailProperties(_previewThumb, ref props);

            if (_cropOverlay != null && IsVisible)
            {
                Point hostScreenPx = _previewHostBorder.PointToScreen(new Point(0, 0));
                double overlayLeftDip = hostScreenPx.X / dpiX + (fitPx.Left - hostPxX) / dpiX;
                double overlayTopDip = hostScreenPx.Y / dpiY + (fitPx.Top - hostPxY) / dpiY;
                double overlayWidthDip = fitPx.Width / dpiX;
                double overlayHeightDip = fitPx.Height / dpiY;

                if (!_cropOverlay.IsVisible)
                {
                    _cropOverlay.Show();
                }
                _cropOverlay.SyncScreenBounds(overlayLeftDip, overlayTopDip, overlayWidthDip, overlayHeightDip);
            }

            UpdateCropSummaryText();
        }

        private void HideCropOverlay()
        {
            if (_cropOverlay != null && _cropOverlay.IsVisible)
            {
                _cropOverlay.Hide();
            }
        }

        private void SetCropPreset(CropRectRatio preset)
        {
            SelectedCrop = preset.Clamped();
            CropWasModified = true;
            if (_cropOverlay != null) _cropOverlay.SetCrop(SelectedCrop);
            UpdateCropSummaryText();
        }

        private void UpdateCropSummaryText()
        {
            if (_previewSrcW > 0 && _previewSrcH > 0)
            {
                IntRect px = CropMath.ComputeSourceRect(_previewSrcW, _previewSrcH, SelectedCrop);
                _cropSummaryText.Text = string.Format("裁剪区域：{0}x{1} px（原窗口 {2}x{3}）",
                    px.Width, px.Height, _previewSrcW, _previewSrcH);
            }
            else
            {
                _cropSummaryText.Text = "提示：选择窗口后可在预览图上自由拖拽框选";
            }
        }

        private void UnregisterPreview()
        {
            if (_previewThumb != IntPtr.Zero)
            {
                NativeMethods.DwmUnregisterThumbnail(_previewThumb);
                _previewThumb = IntPtr.Zero;
            }
        }

        private void ConfirmSelection()
        {
            if (_currentPreviewEntry == null)
            {
                MessageBox.Show(this, "请先选择一个目标窗口。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            SelectedWindow = _currentPreviewEntry;
            DialogResult = true;
            Close();
        }

        private static Button CreatePresetButton(string text, Action onClick)
        {
            var btn = new Button
            {
                Content = text,
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 6, 4),
                FontSize = 11.5,
                Cursor = Cursors.Hand
            };
            btn.Click += (s, e) => onClick();
            return btn;
        }
    }
}
