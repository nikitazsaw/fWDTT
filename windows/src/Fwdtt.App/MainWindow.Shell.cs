using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Microsoft.UI.Windowing;
using Windows.Foundation;

namespace Fwdtt.App;

internal sealed partial class MainWindow
{
    private readonly TextBlock versionCardLabel = new()
    {
        Text = "v22.0.0", FontSize = 9.9, FontWeight = Microsoft.UI.Text.FontWeights.Bold,
        Foreground = ThemeBrush("QwdttTextPrimaryBrush"), VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock versionCardStatusText = new()
    {
        Text = "Проверка обновлений…", FontSize = 9, Foreground = ThemeBrush("QwdttTextSecondaryBrush"),
        TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap
    };
    private readonly Ellipse versionCardDot = new() { Width = 5, Height = 5, Fill = ThemeBrush("QwdttSuccessBrush"), VerticalAlignment = VerticalAlignment.Center };
    private Grid? titleBarDragRegion;

    internal static FrameworkElement BrandShield(double width, double height)
    {
        // Rounded-corner-free shield outline drawn on a 30x36 design canvas and
        // scaled by a Viewbox; the bolt uses a light violet gradient.
        var canvas = new Canvas { Width = 30, Height = 36 };
        static Point P(double x, double y) => new(x, y);
        static LinearGradientBrush Gradient((double Offset, byte R, byte G, byte B)[] stops)
        {
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            foreach (var (offset, r, g, b) in stops)
                brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(255, r, g, b), Offset = offset });
            return brush;
        }

        var body = new Polygon
        {
            Points = new PointCollection
            {
                P(15, 0.5), P(29.5, 5.6), P(29.5, 17), P(27.4, 24.2),
                P(22.3, 30.4), P(15, 35.5), P(7.7, 30.4), P(2.6, 24.2), P(0.5, 17), P(0.5, 5.6)
            },
            Fill = Gradient(new[] { (0d, (byte)0xAA, (byte)0x7E, (byte)0xFF), (0.5d, (byte)0x8C, (byte)0x57, (byte)0xF7), (1d, (byte)0x73, (byte)0x3E, (byte)0xE8) })
        };
        canvas.Children.Add(body);
        canvas.Children.Add(new Polygon
        {
            Points = new PointCollection
            {
                P(15, 5.1), P(25.3, 8.8), P(25.3, 17), P(23.6, 22.4),
                P(19.4, 26.9), P(15, 30.5), P(10.6, 26.9), P(6.4, 22.4), P(4.7, 17), P(4.7, 8.8)
            },
            Fill = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x0E, (byte)0x0A, (byte)0x22))
        });
        canvas.Children.Add(new Polygon
        {
            Points = new PointCollection
            {
                P(17.4, 9.2), P(11.0, 18.9), P(14.9, 18.9), P(12.7, 26.6), P(19.4, 16.3), P(15.4, 16.3)
            },
            Fill = Gradient(new[] { (0d, (byte)0xD8, (byte)0xC2, (byte)0xFF), (1d, (byte)0xA0, (byte)0x76, (byte)0xFF) })
        });
        var viewbox = new Viewbox
        {
            Width = width, Height = height, Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Child = canvas
        };
        AutomationProperties.SetAccessibilityView(viewbox, AccessibilityView.Raw);
        return viewbox;
    }

    private FrameworkElement BuildVersionFooter()
    {
        var card = new Border
        {
            Background = ThemeBrush("QwdttVersionCardBrush"),
            BorderBrush = ThemeBrush("QwdttVersionCardStrokeBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 6, 9, 6),
            Margin = new Thickness(6, 0, 10, 0)
        };
        var text = new StackPanel { Spacing = 1 };
        var versionRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        versionCardLabel.Text = $"v{ApplicationVersion}";
        versionRow.Children.Add(versionCardLabel);
        versionRow.Children.Add(versionCardDot);
        text.Children.Add(versionRow);
        text.Children.Add(versionCardStatusText);
        card.Child = text;
        AutomationProperties.SetName(card, $"Версия FWDTT {ApplicationVersion}");
        return card;
    }

    private Button? captionMinimize, captionMaximize, captionClose;

    private void ConfigureTitleBar(FrameworkElement dragRegion)
    {
        try
        {
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(dragRegion);
        }
        catch { /* The custom top bar still works without a drag region. */ }
        try
        {
            var bar = AppWindow.TitleBar;
            // Скрываем нативные кнопки управления окном: вместо них свои,
            // отрисованные в верхней панели приложения (как в референсе).
            bar.PreferredHeightOption = Microsoft.UI.Windowing.TitleBarHeightOption.Collapsed;
            bar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
            bar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
            bar.ButtonForegroundColor = Microsoft.UI.Colors.Transparent;
            bar.ButtonInactiveForegroundColor = Microsoft.UI.Colors.Transparent;
            bar.ButtonHoverBackgroundColor = Microsoft.UI.Colors.Transparent;
            bar.ButtonHoverForegroundColor = Microsoft.UI.Colors.Transparent;
            bar.ButtonPressedBackgroundColor = Microsoft.UI.Colors.Transparent;
            bar.ButtonPressedForegroundColor = Microsoft.UI.Colors.Transparent;
        }
        catch { /* Custom caption colors are best-effort on older Windows builds. */ }
    }

    private Button CaptionButton(string glyph, string name, RoutedEventHandler click)
    {
        var button = new Button
        {
            Content = new FontIcon
            {
                Glyph = glyph,
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 9.5,
                Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xA6, 0xA1, 0xC0)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsTextScaleFactorEnabled = false
            },
            Width = 22, Height = 44,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0)
        };
        AutomationProperties.SetName(button, name);
        button.Click += click;
        return button;
    }

    private void RefreshVersionCard()
    {
        string status;
        string colorKey;
        if (updateChecking)
        {
            status = "Проверка обновлений…";
            colorKey = "QwdttSecondaryAccentBrush";
        }
        else if (availableApplicationUpdate != null)
        {
            status = updateRestartRequired ? "Установлено · перезапуск" : $"Доступно {availableApplicationUpdate.DisplayVersion}";
            colorKey = "QwdttSecondaryAccentBrush";
        }
        else if (updateCheckStatus.Text.StartsWith("Не удалось", StringComparison.Ordinal) ||
                 updateCheckStatus.Text.Contains("приостановлена", StringComparison.Ordinal))
        {
            status = "Ошибка проверки";
            colorKey = "QwdttErrorBrush";
        }
        else if (updateSettings.LastCheckedAt > 0)
        {
            status = "Актуальная версия";
            colorKey = "QwdttSuccessBrush";
        }
        else
        {
            status = "Проверка обновлений…";
            colorKey = "QwdttSuccessBrush";
        }
        if (versionCardStatusText.Text != status) versionCardStatusText.Text = status;
        versionCardDot.Fill = ThemeBrush(colorKey);
    }

    private FrameworkElement BuildCaptionButtons()
    {
        void Minimize(object sender, RoutedEventArgs e)
        {
            if (AppWindow.Presenter is OverlappedPresenter p) p.Minimize();
        }
        void MaximizeRestore(object sender, RoutedEventArgs e)
        {
            if (AppWindow.Presenter is not OverlappedPresenter p) return;
            if (p.State == OverlappedPresenterState.Maximized) p.Restore();
            else p.Maximize();
        }
        void CloseWindow(object sender, RoutedEventArgs e) => Close();

        captionMinimize = CaptionButton("\uE921", "Свернуть", Minimize);
        captionMaximize = CaptionButton("\uE922", "Развернуть", MaximizeRestore);
        captionClose = CaptionButton("\uE8BB", "Закрыть", CloseWindow);

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Stretch,
            Spacing = 0
        };
        row.Children.Add(captionMinimize);
        row.Children.Add(captionMaximize);
        row.Children.Add(captionClose);
        return row;
    }

    private void SyncCaptionMaximizeGlyph()
    {
        bool maximized = AppWindow.Presenter is OverlappedPresenter p && p.State == OverlappedPresenterState.Maximized;
        var glyph = maximized ? "\uE923" : "\uE922";
        if (captionMaximize != null && captionMaximize.Content is FontIcon fi && fi.Glyph != glyph)
            fi.Glyph = glyph;
        if (captionMaximize != null) AutomationProperties.SetName(captionMaximize, maximized ? "Восстановить" : "Развернуть");
    }
}
