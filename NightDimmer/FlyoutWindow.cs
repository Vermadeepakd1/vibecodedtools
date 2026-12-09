using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace NightDimmer
{
    public sealed class FlyoutWindow : Window
    {
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private static readonly Geometry SunGeometry = Geometry.Parse(
            "M12,7A5,5 0 0,1 17,12A5,5 0 0,1 12,17A5,5 0 0,1 7,12A5,5 0 0,1 12,7M12,9A3,3 0 0,0 9,12A3,3 0 0,0 12,15A3,3 0 0,0 15,12A3,3 0 0,0 12,9M12,2L14.39,5.42C13.65,5.15 12.84,5 12,5C11.16,5 10.35,5.15 9.61,5.42L12,2M3.34,7L7.5,6.65C6.9,7.16 6.36,7.78 5.94,8.5C5.5,9.24 5.25,10 5.11,10.79L3.34,7M3.36,17L5.12,13.23C5.26,14 5.53,14.78 5.95,15.5C6.37,16.24 6.91,16.86 7.5,17.37L3.36,17M20.65,7L18.88,10.79C18.74,10 18.47,9.23 18.05,8.5C17.63,7.78 17.1,7.15 16.5,6.64L20.65,7M20.64,17L16.5,17.36C17.09,16.85 17.62,16.22 18.04,15.5C18.46,14.77 18.73,14 18.87,13.21L20.64,17M12,22L9.59,18.56C10.33,18.83 11.14,19 12,19C12.82,19 13.63,18.83 14.37,18.56L12,22Z");

        private static readonly Geometry MoonGeometry = Geometry.Parse(
            "M12,3A9,9 0 1,0 21,12C21,11.5 20.96,11 20.88,10.5A7,7 0 0,1 13.5,3.12C13,3.04 12.5,3 12,3Z");

        private readonly Path _headerIcon;
        private readonly Slider _unifiedSlider;
        private readonly Grid _sliderContainer;
        private readonly Border _hwFillBar;
        private readonly Border _nightFillBar;
        private readonly Border _zeroTickMarker;
        private readonly Border _badgeBorder;
        private readonly TextBlock _valueBadge;
        private readonly TextBlock _subStatusText;
        private readonly ToggleButton _syncZeroToggle;
        private readonly ToggleButton _startupToggle;
        private readonly Button[] _presetButtons = new Button[4];
        private readonly int[] _presetValues = { 0, 25, 50, 75 };

        private bool _isUpdatingUi;
        private bool _isDraggingSlider;
        private bool _hardwareSupported = true;
        private DateTime _openedAtUtc = DateTime.MinValue;

        public DateTime LastDeactivatedUtc { get; private set; }
        public bool IsUserDragging { get { return _isDraggingSlider; } }

        public event Action<int> UnifiedLevelChanged;
        public event Action<int> PresetExtraDimSelected;
        public event Action<bool> SyncZeroToggled;
        public event Action<bool> StartupToggled;

        public FlyoutWindow()
        {
            Width = 368;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;

            LastDeactivatedUtc = DateTime.MinValue;

            var outerBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(247, 31, 31, 31)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(56, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16, 15, 16, 13),
                Margin = new Thickness(8)
            };

            outerBorder.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 18,
                ShadowDepth = 4,
                Opacity = 0.65
            };

            var rootStack = new StackPanel();

            // Header row
            var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            var titleStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            var iconContainer = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(35, 96, 205, 255)),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _headerIcon = new Path
            {
                Data = SunGeometry,
                Fill = new SolidColorBrush(Color.FromRgb(96, 205, 255)),
                Width = 15,
                Height = 15,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            iconContainer.Child = _headerIcon;

            var titleBlock = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleBlock.Children.Add(new TextBlock
            {
                Text = "Brightness & Night Dim",
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold
            });
            titleBlock.Children.Add(new TextBlock
            {
                Text = "Unified hardware + sub-zero control",
                Foreground = new SolidColorBrush(Color.FromRgb(154, 154, 154)),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 11
            });

            titleStack.Children.Add(iconContainer);
            titleStack.Children.Add(titleBlock);

            _badgeBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(38, 96, 205, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(75, 96, 205, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 3, 9, 3),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            _valueBadge = new TextBlock
            {
                Text = "100%",
                Foreground = new SolidColorBrush(Color.FromRgb(138, 217, 255)),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            };
            _badgeBorder.Child = _valueBadge;

            headerGrid.Children.Add(titleStack);
            headerGrid.Children.Add(_badgeBorder);
            rootStack.Children.Add(headerGrid);

            // Slider card
            var sliderCard = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(42, 42, 42)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(13, 10, 13, 10),
                Margin = new Thickness(0, 0, 0, 10)
            };

            var sliderStack = new StackPanel();

            var labelRow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            labelRow.Children.Add(new TextBlock
            {
                Text = "Night Dim (-85%)",
                Foreground = new SolidColorBrush(Color.FromRgb(196, 181, 253)),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Left
            });
            labelRow.Children.Add(new TextBlock
            {
                Text = "0%",
                Foreground = new SolidColorBrush(Color.FromRgb(140, 140, 140)),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 10.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(-14, 0, 0, 0)
            });
            labelRow.Children.Add(new TextBlock
            {
                Text = "Screen (100%)",
                Foreground = new SolidColorBrush(Color.FromRgb(145, 210, 255)),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Right
            });
            sliderStack.Children.Add(labelRow);

            _sliderContainer = new Grid { Height = 26 };
            _sliderContainer.SizeChanged += (s, e) => UpdateSliderTrackVisuals((int)Math.Round(_unifiedSlider.Value));

            var baseTrack = new Border
            {
                Height = 4,
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };

            _nightFillBar = new Border
            {
                Height = 4,
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(Color.FromRgb(167, 139, 250)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Width = 0,
                IsHitTestVisible = false
            };

            _hwFillBar = new Border
            {
                Height = 4,
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(Color.FromRgb(96, 205, 255)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Width = 0,
                IsHitTestVisible = false
            };

            _zeroTickMarker = new Border
            {
                Width = 2,
                Height = 14,
                CornerRadius = new CornerRadius(1),
                Background = new SolidColorBrush(Color.FromArgb(165, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };

            _unifiedSlider = new Slider
            {
                Minimum = -85,
                Maximum = 100,
                Value = 0,
                SmallChange = 5,
                LargeChange = 10,
                IsMoveToPointEnabled = true,
                VerticalAlignment = VerticalAlignment.Center,
                Style = CreateWin11SliderStyle()
            };
            _unifiedSlider.ValueChanged += OnSliderValueChanged;
            _unifiedSlider.PreviewMouseLeftButtonDown += (s, e) => { _isDraggingSlider = true; };
            _unifiedSlider.PreviewMouseLeftButtonUp += (s, e) => { _isDraggingSlider = false; };
            _unifiedSlider.LostMouseCapture += (s, e) => { _isDraggingSlider = false; };

            _sliderContainer.Children.Add(baseTrack);
            _sliderContainer.Children.Add(_nightFillBar);
            _sliderContainer.Children.Add(_hwFillBar);
            _sliderContainer.Children.Add(_zeroTickMarker);
            _sliderContainer.Children.Add(_unifiedSlider);
            sliderStack.Children.Add(_sliderContainer);

            _subStatusText = new TextBlock
            {
                Text = "Drag left of 0% to dim below laptop minimum",
                Foreground = new SolidColorBrush(Color.FromRgb(168, 168, 168)),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 11,
                Margin = new Thickness(0, 6, 0, 0)
            };
            sliderStack.Children.Add(_subStatusText);

            sliderCard.Child = sliderStack;
            rootStack.Children.Add(sliderCard);

            // Quick Settings Preset Tiles
            var presetsGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            for (int i = 0; i < 4; i++)
            {
                presetsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            string[] presetNames = { "Normal", "Study -25%", "Night -50%", "Deep -75%" };
            for (int i = 0; i < 4; i++)
            {
                _presetButtons[i] = AddPresetButton(presetsGrid, i, presetNames[i], _presetValues[i]);
            }
            rootStack.Children.Add(presetsGrid);

            // Toggles card (Windows 11 pill toggle switches)
            var optionsCard = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(42, 42, 42)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(13, 10, 13, 10),
                Margin = new Thickness(0, 0, 0, 9)
            };

            var optionsStack = new StackPanel();
            _syncZeroToggle = CreateToggleRow(
                optionsStack,
                "Auto-dim when Windows brightness hits 0%",
                "Activates extra dimming when Quick Settings slider reaches 0%",
                new Thickness(0, 0, 0, 10));
            _syncZeroToggle.Click += (s, e) =>
            {
                if (_isUpdatingUi) return;
                var handler = SyncZeroToggled;
                if (handler != null) handler(_syncZeroToggle.IsChecked == true);
            };

            _startupToggle = CreateToggleRow(
                optionsStack,
                "Start automatically with Windows",
                "Keeps NightDimmer ready in your system tray after sign-in",
                new Thickness(0));
            _startupToggle.Click += (s, e) =>
            {
                if (_isUpdatingUi) return;
                var handler = StartupToggled;
                if (handler != null) handler(_startupToggle.IsChecked == true);
            };

            optionsCard.Child = optionsStack;
            rootStack.Children.Add(optionsCard);

            // Hotkey footer
            var footer = new TextBlock
            {
                Text = "Shortcuts: Ctrl+Alt+Up/Down  •  Ctrl+Alt+N (Toggle)  •  Ctrl+Alt+0 (Reset)",
                Foreground = new SolidColorBrush(Color.FromRgb(136, 136, 136)),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 10.5,
                TextAlignment = TextAlignment.Center
            };
            rootStack.Children.Add(footer);

            outerBorder.Child = rootStack;
            Content = outerBorder;

            Deactivated += (s, e) =>
            {
                // Never hide right after opening (tray overflow closes after click) or while dragging slider.
                if (_isDraggingSlider || (DateTime.UtcNow - _openedAtUtc).TotalMilliseconds < 380)
                {
                    return;
                }
                LastDeactivatedUtc = DateTime.UtcNow;
                Hide();
            };

            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    _isDraggingSlider = false;
                    Hide();
                    e.Handled = true;
                }
            };
        }

        public IntPtr GetHandle()
        {
            return new WindowInteropHelper(this).EnsureHandle();
        }

        public void UpdateState(int unifiedLevel, bool hardwareSupported, bool syncZero, bool startupEnabled)
        {
            _isUpdatingUi = true;
            try
            {
                _hardwareSupported = hardwareSupported;
                if (hardwareSupported)
                {
                    _unifiedSlider.Minimum = -85;
                    _unifiedSlider.Maximum = 100;
                    _unifiedSlider.Value = SettingsManager.Clamp(unifiedLevel, -85, 100);
                    _zeroTickMarker.Visibility = Visibility.Visible;
                }
                else
                {
                    _unifiedSlider.Minimum = -85;
                    _unifiedSlider.Maximum = 0;
                    _unifiedSlider.Value = SettingsManager.Clamp(unifiedLevel, -85, 0);
                    _zeroTickMarker.Visibility = Visibility.Collapsed;
                }

                int current = (int)Math.Round(_unifiedSlider.Value);
                UpdateLabels(current);
                UpdateSliderTrackVisuals(current);
                UpdatePresetHighlights(current);

                _syncZeroToggle.IsChecked = syncZero;
                _syncZeroToggle.IsEnabled = hardwareSupported;
                _startupToggle.IsChecked = startupEnabled;
            }
            finally
            {
                _isUpdatingUi = false;
            }
        }

        public void PositionAndShow()
        {
            UpdateLayout();
            Rect workArea = SystemParameters.WorkArea;
            Left = workArea.Right - ActualWidth - 8;
            Top = workArea.Bottom - ActualHeight - 8;

            _openedAtUtc = DateTime.UtcNow;
            if (!IsVisible)
            {
                Show();
            }

            IntPtr hwnd = GetHandle();
            SetForegroundWindow(hwnd);
            Activate();
        }

        private void OnSliderValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isUpdatingUi) return;
            int val = (int)Math.Round(e.NewValue);
            UpdateLabels(val);
            UpdateSliderTrackVisuals(val);
            UpdatePresetHighlights(val);

            var handler = UnifiedLevelChanged;
            if (handler != null)
            {
                handler(val);
            }
        }

        private void UpdateSliderTrackVisuals(int unifiedLevel)
        {
            double w = _sliderContainer.ActualWidth;
            if (w <= 16) return;

            const double thumbHalf = 9.0;
            double usable = w - 2.0 * thumbHalf;

            if (_hardwareSupported)
            {
                double zeroX = thumbHalf + usable * (85.0 / 185.0);
                _zeroTickMarker.Margin = new Thickness(zeroX - 1.0, 0, 0, 0);

                if (unifiedLevel < 0)
                {
                    double thumbX = thumbHalf + usable * ((85.0 + unifiedLevel) / 185.0);
                    _nightFillBar.Margin = new Thickness(thumbX, 0, 0, 0);
                    _nightFillBar.Width = Math.Max(0, zeroX - thumbX);
                    _hwFillBar.Width = 0;
                }
                else
                {
                    double thumbX = thumbHalf + usable * ((85.0 + unifiedLevel) / 185.0);
                    _nightFillBar.Width = 0;
                    _hwFillBar.Margin = new Thickness(zeroX, 0, 0, 0);
                    _hwFillBar.Width = Math.Max(0, thumbX - zeroX);
                }
            }
            else
            {
                _hwFillBar.Width = 0;
                double rightX = w - thumbHalf;
                double thumbX = thumbHalf + usable * ((85.0 + unifiedLevel) / 85.0);
                _nightFillBar.Margin = new Thickness(thumbX, 0, 0, 0);
                _nightFillBar.Width = Math.Max(0, rightX - thumbX);
            }
        }

        private void UpdatePresetHighlights(int unifiedLevel)
        {
            for (int i = 0; i < _presetButtons.Length; i++)
            {
                bool active = (_presetValues[i] == 0 && unifiedLevel >= 0) ||
                              (_presetValues[i] > 0 && unifiedLevel == -_presetValues[i]);

                Button btn = _presetButtons[i];
                if (active)
                {
                    btn.Background = _presetValues[i] == 0
                        ? new SolidColorBrush(Color.FromArgb(55, 96, 205, 255))
                        : new SolidColorBrush(Color.FromArgb(65, 167, 139, 250));
                    btn.BorderBrush = _presetValues[i] == 0
                        ? new SolidColorBrush(Color.FromRgb(96, 205, 255))
                        : new SolidColorBrush(Color.FromRgb(167, 139, 250));
                }
                else
                {
                    btn.Background = new SolidColorBrush(Color.FromRgb(50, 50, 50));
                    btn.BorderBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
                }
            }
        }

        private void UpdateLabels(int unifiedLevel)
        {
            if (unifiedLevel < 0)
            {
                int dim = -unifiedLevel;
                _headerIcon.Data = MoonGeometry;
                _headerIcon.Fill = new SolidColorBrush(Color.FromRgb(180, 160, 255));
                _badgeBorder.Background = new SolidColorBrush(Color.FromArgb(42, 167, 139, 250));
                _badgeBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(85, 167, 139, 250));
                _valueBadge.Text = string.Format("Night -{0}%", dim);
                _valueBadge.Foreground = new SolidColorBrush(Color.FromRgb(196, 181, 253));
                _subStatusText.Text = _hardwareSupported
                    ? string.Format("Hardware at 0% + {0}% extra dark filter", dim)
                    : string.Format("{0}% extra dark filter active", dim);
            }
            else if (_hardwareSupported)
            {
                _headerIcon.Data = SunGeometry;
                _headerIcon.Fill = new SolidColorBrush(Color.FromRgb(96, 205, 255));
                _badgeBorder.Background = new SolidColorBrush(Color.FromArgb(38, 96, 205, 255));
                _badgeBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(75, 96, 205, 255));
                _valueBadge.Text = string.Format("{0}%", unifiedLevel);
                _valueBadge.Foreground = new SolidColorBrush(Color.FromRgb(138, 217, 255));
                _subStatusText.Text = unifiedLevel == 0
                    ? "At laptop minimum (drag left for extra dimming)"
                    : "Controlling laptop screen brightness";
            }
            else
            {
                _headerIcon.Data = MoonGeometry;
                _headerIcon.Fill = new SolidColorBrush(Color.FromRgb(96, 205, 255));
                _valueBadge.Text = "Off";
                _valueBadge.Foreground = new SolidColorBrush(Color.FromRgb(138, 217, 255));
                _subStatusText.Text = "External monitor mode (software dimming ready)";
            }
        }

        private Button AddPresetButton(Grid grid, int col, string label, int extraDimPercent)
        {
            var btn = new Button
            {
                Content = label,
                Margin = new Thickness(col == 0 ? 0 : 3, 0, col == 3 ? 0 : 3, 0),
                Padding = new Thickness(4, 7, 4, 7),
                Foreground = Brushes.White,
                Background = new SolidColorBrush(Color.FromRgb(50, 50, 50)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 11.2,
                FontWeight = FontWeights.Medium,
                Cursor = Cursors.Hand
            };

            const string xaml = @"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='Button'>
    <Border x:Name='bd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
            BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='7' Padding='{TemplateBinding Padding}'>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
    </Border>
    <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'>
            <Setter TargetName='bd' Property='Opacity' Value='0.88'/>
        </Trigger>
    </ControlTemplate.Triggers>
</ControlTemplate>";
            btn.Template = (ControlTemplate)XamlReader.Parse(xaml);

            btn.Click += (s, e) =>
            {
                var handler = PresetExtraDimSelected;
                if (handler != null) handler(extraDimPercent);
            };

            Grid.SetColumn(btn, col);
            grid.Children.Add(btn);
            return btn;
        }

        private static ToggleButton CreateToggleRow(StackPanel parent, string title, string subtitle, Thickness margin)
        {
            var row = new Grid { Margin = margin };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var textStack = new StackPanel { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            textStack.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = new SolidColorBrush(Color.FromRgb(240, 240, 240)),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.Medium
            });
            textStack.Children.Add(new TextBlock
            {
                Text = subtitle,
                Foreground = new SolidColorBrush(Color.FromRgb(150, 150, 150)),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 10.5,
                TextWrapping = TextWrapping.Wrap
            });
            Grid.SetColumn(textStack, 0);

            var toggle = new ToggleButton
            {
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Style = CreateWin11ToggleStyle()
            };
            Grid.SetColumn(toggle, 1);

            row.Children.Add(textStack);
            row.Children.Add(toggle);
            parent.Children.Add(row);
            return toggle;
        }

        private static Style CreateWin11ToggleStyle()
        {
            const string xaml = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='ToggleButton'>
    <Setter Property='Template'>
        <Setter.Value>
            <ControlTemplate TargetType='ToggleButton'>
                <Border x:Name='track' Width='38' Height='20' CornerRadius='10'
                        Background='#2A2A2A' BorderBrush='#8A8A8A' BorderThickness='1'>
                    <Ellipse x:Name='knob' Width='12' Height='12' Fill='#D0D0D0'
                             HorizontalAlignment='Left' Margin='3,0,3,0' VerticalAlignment='Center'/>
                </Border>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsChecked' Value='True'>
                        <Setter TargetName='track' Property='Background' Value='#60CDFF'/>
                        <Setter TargetName='track' Property='BorderBrush' Value='#60CDFF'/>
                        <Setter TargetName='knob' Property='Fill' Value='#111111'/>
                        <Setter TargetName='knob' Property='HorizontalAlignment' Value='Right'/>
                    </Trigger>
                    <Trigger Property='IsEnabled' Value='False'>
                        <Setter Property='Opacity' Value='0.45'/>
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>";
            return (Style)XamlReader.Parse(xaml);
        }

        private static Style CreateWin11SliderStyle()
        {
            const string xaml = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='Slider'>
    <Setter Property='Template'>
        <Setter.Value>
            <ControlTemplate TargetType='Slider'>
                <Grid Height='26' Background='Transparent'>
                    <Track x:Name='PART_Track'>
                        <Track.DecreaseRepeatButton>
                            <RepeatButton Command='Slider.DecreaseLarge' Opacity='0' Focusable='False'/>
                        </Track.DecreaseRepeatButton>
                        <Track.IncreaseRepeatButton>
                            <RepeatButton Command='Slider.IncreaseLarge' Opacity='0' Focusable='False'/>
                        </Track.IncreaseRepeatButton>
                        <Track.Thumb>
                            <Thumb Width='18' Height='18' Cursor='Hand'>
                                <Thumb.Template>
                                    <ControlTemplate TargetType='Thumb'>
                                        <Border Width='18' Height='18' CornerRadius='9'
                                                Background='#454545' BorderBrush='#30FFFFFF' BorderThickness='1'>
                                            <Ellipse x:Name='core' Width='10' Height='10' Fill='#60CDFF'
                                                     HorizontalAlignment='Center' VerticalAlignment='Center'/>
                                        </Border>
                                        <ControlTemplate.Triggers>
                                            <Trigger Property='IsMouseOver' Value='True'>
                                                <Setter TargetName='core' Property='Width' Value='12'/>
                                                <Setter TargetName='core' Property='Height' Value='12'/>
                                            </Trigger>
                                        </ControlTemplate.Triggers>
                                    </ControlTemplate>
                                </Thumb.Template>
                            </Thumb>
                        </Track.Thumb>
                    </Track>
                </Grid>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>";
            return (Style)XamlReader.Parse(xaml);
        }
    }
}
