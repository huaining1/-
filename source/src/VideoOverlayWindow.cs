using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DramaAdPopup
{
    /// <summary>
    /// Transparent owned overlay positioned over the DWM video region so floating ad badges
    /// and controls never suffer from DWM/WPF airspace occlusion. Empty space stays click-through.
    /// </summary>
    public class VideoOverlayWindow : Window
    {
        private readonly Ellipse _statusDot;
        private readonly TextBlock _badgeText;
        private readonly Button _pinButton;
        private readonly Border _clickForwardBadge;

        public event Action PickWindowRequested;
        public event Action CropRequested;
        public event Action ToggleTopmostRequested;
        public event Action CloseRequested;

        public VideoOverlayWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = null;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            ShowActivated = false;

            SourceInitialized += (s, e) =>
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                NativeMethods.HideFromAltTab(hwnd);
            };

            var root = new Grid
            {
                Background = null,
                Margin = new Thickness(10)
            };

            // Top-left ad/drama badge pill
            var badgePill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromArgb(175, 16, 19, 26)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(8, 3, 9, 3)
            };

            var badgeStack = new StackPanel { Orientation = Orientation.Horizontal };
            _statusDot = new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = new SolidColorBrush(Color.FromRgb(156, 163, 175)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            _badgeText = new TextBlock
            {
                Text = "短剧推荐",
                Foreground = Brushes.White,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            badgeStack.Children.Add(_statusDot);
            badgeStack.Children.Add(_badgeText);
            badgePill.Child = badgeStack;

            // Top-right floating action bar
            var actionsPill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromArgb(175, 16, 19, 26)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(4, 2, 4, 2)
            };

            var actionsRow = new StackPanel { Orientation = Orientation.Horizontal };

            var cropBtn = CreateOverlayButton("框选", "可视化框选视频裁剪区域");
            cropBtn.Click += (s, e) => { if (CropRequested != null) CropRequested(); };

            var pickBtn = CreateOverlayButton("换源", "选择红果短剧或其他运行中窗口");
            pickBtn.Click += (s, e) => { if (PickWindowRequested != null) PickWindowRequested(); };

            _pinButton = CreateOverlayButton("置顶", "切换弹窗置顶状态");
            _pinButton.Click += (s, e) => { if (ToggleTopmostRequested != null) ToggleTopmostRequested(); };

            var closeBtn = CreateOverlayButton("×", "隐藏弹窗到系统托盘");
            closeBtn.FontSize = 13;
            closeBtn.Padding = new Thickness(6, 1, 6, 2);
            closeBtn.Click += (s, e) => { if (CloseRequested != null) CloseRequested(); };

            actionsRow.Children.Add(cropBtn);
            actionsRow.Children.Add(CreateSeparator());
            actionsRow.Children.Add(pickBtn);
            actionsRow.Children.Add(CreateSeparator());
            actionsRow.Children.Add(_pinButton);
            actionsRow.Children.Add(CreateSeparator());
            actionsRow.Children.Add(closeBtn);
            actionsPill.Child = actionsRow;

            // Bottom-left optional click-forwarding indicator
            _clickForwardBadge = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = new SolidColorBrush(Color.FromArgb(165, 245, 45, 86)),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 2, 7, 2),
                Visibility = Visibility.Collapsed
            };
            _clickForwardBadge.Child = new TextBlock
            {
                Text = "单击穿透已开启",
                Foreground = Brushes.White,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold
            };

            root.Children.Add(badgePill);
            root.Children.Add(actionsPill);
            root.Children.Add(_clickForwardBadge);

            Content = root;
        }

        public void UpdateStatus(string badgeText, bool hasTarget, bool isPaused, bool isTopmost, bool forwardClick)
        {
            _badgeText.Text = string.IsNullOrWhiteSpace(badgeText) ? "短剧推荐" : badgeText;

            if (!hasTarget)
            {
                _statusDot.Fill = new SolidColorBrush(Color.FromRgb(156, 163, 175));
            }
            else if (isPaused)
            {
                _statusDot.Fill = new SolidColorBrush(Color.FromRgb(245, 158, 11));
            }
            else
            {
                _statusDot.Fill = new SolidColorBrush(Color.FromRgb(34, 197, 94));
            }

            _pinButton.Foreground = isTopmost
                ? new SolidColorBrush(Color.FromRgb(255, 138, 101))
                : Brushes.White;

            _clickForwardBadge.Visibility = (hasTarget && forwardClick) ? Visibility.Visible : Visibility.Collapsed;
        }

        public void SyncBounds(double leftDip, double topDip, double widthDip, double videoHeightDip)
        {
            if (widthDip < 40 || videoHeightDip < 40) return;
            Left = leftDip;
            Top = topDip;
            Width = widthDip;
            Height = videoHeightDip;
        }

        private static Button CreateOverlayButton(string text, string tooltip)
        {
            var btn = new Button
            {
                Content = text,
                ToolTip = tooltip,
                Foreground = Brushes.White,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(6, 2, 6, 2),
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                Cursor = Cursors.Hand,
                Focusable = false
            };

            var template = new ControlTemplate(typeof(Button));
            var borderFactory = new FrameworkElementFactory(typeof(Border), "bd");
            borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            borderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            var contentFactory = new FrameworkElementFactory(typeof(ContentPresenter));
            contentFactory.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            contentFactory.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(contentFactory);

            template.VisualTree = borderFactory;

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty,
                new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)), "bd"));
            template.Triggers.Add(hoverTrigger);

            btn.Template = template;
            return btn;
        }

        private static Border CreateSeparator()
        {
            return new Border
            {
                Width = 1,
                Height = 10,
                Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center
            };
        }
    }
}
