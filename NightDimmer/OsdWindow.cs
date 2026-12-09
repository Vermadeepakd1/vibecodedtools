using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NightDimmer
{
    public sealed class OsdWindow : Window
    {
        private const int GwlExStyle = -20;
        private const int WsExTransparent = 0x00000020;
        private const int WsExToolWindow = 0x00000080;
        private const int WsExNoActivate = 0x08000000;

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

        private readonly Path _iconPath;
        private readonly TextBlock _labelText;
        private readonly TextBlock _percentText;
        private readonly Border _track;
        private readonly Border _progressFill;
        private readonly DispatcherTimer _hideTimer;

        private static readonly Geometry SunGeometry = Geometry.Parse(
            "M12,7A5,5 0 0,1 17,12A5,5 0 0,1 12,17A5,5 0 0,1 7,12A5,5 0 0,1 12,7M12,9A3,3 0 0,0 9,12A3,3 0 0,0 12,15A3,3 0 0,0 15,12A3,3 0 0,0 12,9M12,2L14.39,5.42C13.65,5.15 12.84,5 12,5C11.16,5 10.35,5.15 9.61,5.42L12,2M3.34,7L7.5,6.65C6.9,7.16 6.36,7.78 5.94,8.5C5.5,9.24 5.25,10 5.11,10.79L3.34,7M3.36,17L5.12,13.23C5.26,14 5.53,14.78 5.95,15.5C6.37,16.24 6.91,16.86 7.5,17.37L3.36,17M20.65,7L18.88,10.79C18.74,10 18.47,9.23 18.05,8.5C17.63,7.78 17.1,7.15 16.5,6.64L20.65,7M20.64,17L16.5,17.36C17.09,16.85 17.62,16.22 18.04,15.5C18.46,14.77 18.73,14 18.87,13.21L20.64,17M12,22L9.59,18.56C10.33,18.83 11.14,19 12,19C12.82,19 13.63,18.83 14.37,18.56L12,22Z");

        private static readonly Geometry MoonGeometry = Geometry.Parse(
            "M12,3A9,9 0 1,0 21,12C21,11.5 20.96,11 20.88,10.5A7,7 0 0,1 13.5,3.12C13,3.04 12.5,3 12,3Z");

        public event Action OsdShown;

        public OsdWindow()
        {
            Width = 252;
            Height = 58;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;

            var root = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(245, 32, 32, 32)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(64, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10, 14, 10)
            };

            var stack = new StackPanel();

            var topRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _iconPath = new Path
            {
                Data = SunGeometry,
                Fill = new SolidColorBrush(Color.FromRgb(96, 205, 255)),
                Width = 15,
                Height = 15,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_iconPath, 0);

            _labelText = new TextBlock
            {
                Text = "Brightness",
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_labelText, 1);

            _percentText = new TextBlock
            {
                Text = "0%",
                Foreground = new SolidColorBrush(Color.FromRgb(200, 200, 200)),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_percentText, 2);

            topRow.Children.Add(_iconPath);
            topRow.Children.Add(_labelText);
            topRow.Children.Add(_percentText);

            _track = new Border
            {
                Height = 5,
                Width = 222,
                CornerRadius = new CornerRadius(2.5),
                Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            _progressFill = new Border
            {
                Height = 5,
                CornerRadius = new CornerRadius(2.5),
                Background = new SolidColorBrush(Color.FromRgb(96, 205, 255)),
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 0
            };

            _track.Child = _progressFill;

            stack.Children.Add(topRow);
            stack.Children.Add(_track);
            root.Child = stack;
            Content = root;

            _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1350) };
            _hideTimer.Tick += (s, e) =>
            {
                _hideTimer.Stop();
                Hide();
            };
        }

        public IntPtr GetHandle()
        {
            return new WindowInteropHelper(this).EnsureHandle();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int style = GetWindowLong(hwnd, GwlExStyle);
            SetWindowLong(hwnd, GwlExStyle, style | WsExTransparent | WsExToolWindow | WsExNoActivate);
        }

        public void ShowStatus(int unifiedLevel, bool hardwareSupported)
        {
            double trackWidth = _track.Width;

            if (unifiedLevel < 0)
            {
                int dim = -unifiedLevel;
                _iconPath.Data = MoonGeometry;
                _iconPath.Fill = new SolidColorBrush(Color.FromRgb(180, 160, 255));
                _labelText.Text = "Night Dim";
                _percentText.Text = string.Format("-{0}%", dim);
                _percentText.Foreground = new SolidColorBrush(Color.FromRgb(196, 181, 253));
                _progressFill.Background = new SolidColorBrush(Color.FromRgb(167, 139, 250));
                _progressFill.Width = Math.Max(6.0, trackWidth * (dim / 85.0));
            }
            else if (hardwareSupported)
            {
                _iconPath.Data = SunGeometry;
                _iconPath.Fill = new SolidColorBrush(Color.FromRgb(96, 205, 255));
                _labelText.Text = "Brightness";
                _percentText.Text = string.Format("{0}%", unifiedLevel);
                _percentText.Foreground = new SolidColorBrush(Color.FromRgb(165, 224, 255));
                _progressFill.Background = new SolidColorBrush(Color.FromRgb(96, 205, 255));
                _progressFill.Width = unifiedLevel == 0 ? 0 : Math.Max(4.0, trackWidth * (unifiedLevel / 100.0));
            }
            else
            {
                _iconPath.Data = MoonGeometry;
                _iconPath.Fill = new SolidColorBrush(Color.FromRgb(96, 205, 255));
                _labelText.Text = "Night Dim";
                _percentText.Text = "Off";
                _percentText.Foreground = new SolidColorBrush(Color.FromRgb(180, 180, 180));
                _progressFill.Background = new SolidColorBrush(Color.FromRgb(96, 205, 255));
                _progressFill.Width = 0;
            }

            Rect workArea = SystemParameters.WorkArea;
            Left = workArea.Left + (workArea.Width - Width) / 2.0;
            Top = workArea.Bottom - Height - 26;

            if (!IsVisible)
            {
                Show();
            }

            var handler = OsdShown;
            if (handler != null) handler();

            _hideTimer.Stop();
            _hideTimer.Start();
        }
    }
}
