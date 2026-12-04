using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DramaAdPopup
{
    public class PopupSettingsDialog : Window
    {
        private readonly PopupConfig _config;
        private readonly TextBox _badgeBox;
        private readonly TextBox _headlineBox;
        private readonly TextBox _subheadBox;
        private readonly TextBox _ctaBox;
        private readonly TextBox _widthBox;
        private readonly TextBox _maxVideoHeightBox;
        private readonly CheckBox _darkThemeCheck;
        private readonly CheckBox _forwardClickCheck;
        private readonly CheckBox _autoMuMuCheck;
        private readonly CheckBox _autoBottomCheck;
        private readonly CheckBox _preventMinimizeCheck;
        private readonly CheckBox _stealthOffscreenCheck;

        public PopupSettingsDialog(PopupConfig config)
        {
            _config = config;

            Title = "广告弹窗外观与文案设置";
            Width = 430;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = new SolidColorBrush(Color.FromRgb(248, 249, 252));

            var panel = new StackPanel { Margin = new Thickness(18) };

            _badgeBox = AddLabeledField(panel, "左上角角标文案：", config.BadgeText);
            _headlineBox = AddLabeledField(panel, "弹窗主标题：", config.Headline);
            _subheadBox = AddLabeledField(panel, "弹窗副标题：", config.Subhead);
            _ctaBox = AddLabeledField(panel, "主按钮文案（CTA）：", config.CtaText);

            var sizeRow = new Grid { Margin = new Thickness(0, 4, 0, 10) };
            sizeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sizeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            sizeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var wStack = new StackPanel();
            wStack.Children.Add(CreateLabel("弹窗宽度（240~720）："));
            _widthBox = new TextBox { Text = config.PopupWidth.ToString("F0", CultureInfo.InvariantCulture), Height = 28, Padding = new Thickness(6, 4, 6, 4) };
            wStack.Children.Add(_widthBox);
            Grid.SetColumn(wStack, 0);

            var hStack = new StackPanel();
            hStack.Children.Add(CreateLabel("视频区最大高度（140~900）："));
            _maxVideoHeightBox = new TextBox { Text = config.MaxVideoHeight.ToString("F0", CultureInfo.InvariantCulture), Height = 28, Padding = new Thickness(6, 4, 6, 4) };
            hStack.Children.Add(_maxVideoHeightBox);
            Grid.SetColumn(hStack, 2);

            sizeRow.Children.Add(wStack);
            sizeRow.Children.Add(hStack);
            panel.Children.Add(sizeRow);

            var quickWidths = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            quickWidths.Children.Add(CreateWidthPreset("窄屏 280", 280, 420));
            quickWidths.Children.Add(CreateWidthPreset("标准 340", 340, 460));
            quickWidths.Children.Add(CreateWidthPreset("大窗 420", 420, 560));
            panel.Children.Add(quickWidths);

            _darkThemeCheck = new CheckBox
            {
                Content = "深色影院卡片风格（取消勾选为经典浅色广告风）",
                IsChecked = config.DarkTheme,
                Margin = new Thickness(0, 0, 0, 8)
            };
            panel.Children.Add(_darkThemeCheck);

            _forwardClickCheck = new CheckBox
            {
                Content = "开启视频区单击穿透（尝试映射点击到原窗口）",
                IsChecked = config.ForwardVideoClick,
                Margin = new Thickness(0, 0, 0, 8)
            };
            panel.Children.Add(_forwardClickCheck);

            _autoMuMuCheck = new CheckBox
            {
                Content = "启动时自动连接 MuMu 并打开红果短剧（免手动选窗）",
                IsChecked = config.AutoConnectMuMu,
                Margin = new Thickness(0, 0, 0, 8)
            };
            panel.Children.Add(_autoMuMuCheck);

            _autoBottomCheck = new CheckBox
            {
                Content = "自动连接 MuMu 后立即将模拟器窗口隐身后台",
                IsChecked = config.AutoSendMuMuToBottom,
                Margin = new Thickness(0, 0, 0, 8)
            };
            panel.Children.Add(_autoBottomCheck);

            _preventMinimizeCheck = new CheckBox
            {
                Content = "防最小化暂停（检测到原窗最小化时自动不抢焦点恢复并转隐身）",
                IsChecked = config.PreventTargetMinimize,
                Margin = new Thickness(0, 0, 0, 8)
            };
            panel.Children.Add(_preventMinimizeCheck);

            _stealthOffscreenCheck = new CheckBox
            {
                Content = "隐身时同时将原窗移出屏幕（不勾选则仅沉底+隐藏任务栏，帧率最稳）",
                IsChecked = config.StealthMoveOffScreen,
                Margin = new Thickness(0, 0, 0, 14)
            };
            panel.Children.Add(_stealthOffscreenCheck);

            var btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            var cancelBtn = new Button
            {
                Content = "取消",
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Cursor = Cursors.Hand
            };
            cancelBtn.Click += (s, e) => { DialogResult = false; Close(); };

            var saveBtn = new Button
            {
                Content = "保存并应用",
                Padding = new Thickness(16, 6, 16, 6),
                Background = new SolidColorBrush(Color.FromRgb(245, 45, 86)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            saveBtn.Click += (s, e) => SaveAndClose();

            btnRow.Children.Add(cancelBtn);
            btnRow.Children.Add(saveBtn);
            panel.Children.Add(btnRow);

            Content = panel;
        }

        private static TextBox AddLabeledField(Panel parent, string label, string value)
        {
            parent.Children.Add(CreateLabel(label));
            var tb = new TextBox
            {
                Text = value ?? "",
                Height = 28,
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(0, 0, 0, 8)
            };
            parent.Children.Add(tb);
            return tb;
        }

        private static TextBlock CreateLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(55, 65, 81)),
                Margin = new Thickness(0, 0, 0, 4)
            };
        }

        private Button CreateWidthPreset(string label, double w, double maxH)
        {
            var btn = new Button
            {
                Content = label,
                Padding = new Thickness(9, 3, 9, 3),
                Margin = new Thickness(0, 0, 6, 0),
                FontSize = 11,
                Cursor = Cursors.Hand
            };
            btn.Click += (s, e) =>
            {
                _widthBox.Text = w.ToString("F0", CultureInfo.InvariantCulture);
                _maxVideoHeightBox.Text = maxH.ToString("F0", CultureInfo.InvariantCulture);
            };
            return btn;
        }

        private void SaveAndClose()
        {
            double w;
            if (double.TryParse(_widthBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out w))
            {
                _config.PopupWidth = w;
            }

            double mh;
            if (double.TryParse(_maxVideoHeightBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out mh))
            {
                _config.MaxVideoHeight = mh;
            }

            _config.BadgeText = _badgeBox.Text;
            _config.Headline = _headlineBox.Text;
            _config.Subhead = _subheadBox.Text;
            _config.CtaText = _ctaBox.Text;
            _config.DarkTheme = _darkThemeCheck.IsChecked == true;
            _config.ForwardVideoClick = _forwardClickCheck.IsChecked == true;
            _config.AutoConnectMuMu = _autoMuMuCheck.IsChecked == true;
            _config.AutoSendMuMuToBottom = _autoBottomCheck.IsChecked == true;
            _config.PreventTargetMinimize = _preventMinimizeCheck.IsChecked == true;
            _config.StealthMoveOffScreen = _stealthOffscreenCheck.IsChecked == true;
            _config.Normalize();

            DialogResult = true;
            Close();
        }
    }
}
