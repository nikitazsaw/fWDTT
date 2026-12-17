using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Fwdtt.Core;
using Fwdtt.Protocol;
using IOPath = System.IO.Path;

namespace Fwdtt.App;

internal sealed partial class MainWindow
{
    private readonly TextBlock statDownload = TrafficNumber(), statUpload = TrafficNumber(), statTime = TrafficNumber();
    private readonly TextBlock statDownloadHint = Paragraph(""), statUploadHint = Paragraph(""), statTimeHint = Paragraph("");
    private readonly TextBlock graphDownloadValue = new() { FontSize = 9, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly TextBlock graphUploadValue = new() { FontSize = 9, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly TextBlock graphPingValue = new() { FontSize = 9, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly TextBlock graphIntervals = Paragraph("");
    private readonly Sparkline downloadSpark = new(), uploadSpark = new(), downloadGraph = new(), uploadGraph = new();
    private readonly DispatcherTimer dashboardClockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly TextBlock dashboardIp = new() { Text = "—", FontSize = 12.5, FontWeight = Microsoft.UI.Text.FontWeights.Normal, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock dashboardIpHint = Paragraph("Нет активного подключения");
    private readonly TextBlock dashboardClockHint = Paragraph("Нет активного подключения");
    private Image? dashboardChipFlag;
    private FontIcon? dashboardChipFallback;
    private string? renderedChipFlagName;
    private int renderedVpnInterface = -1;
    private string renderedVpnAddress = "";
    private long renderedVpnAddressAt;
    private Guid renderedTrafficSession;
    private long renderedTrafficSampleAt = -1;

    private readonly Ellipse heroStatusHalo = new() { Width = 54, Height = 54, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Ellipse heroStatusRing = new() { Width = 45, Height = 45, StrokeThickness = 2.6, Fill = new SolidColorBrush(Microsoft.UI.Colors.Transparent), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Ellipse heroStatusDisc = new() { Width = 38, Height = 38, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly FontIcon heroStatusGlyph = new() { Glyph = "\uE72E", FontSize = 18.5, IsTextScaleFactorEnabled = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private static readonly Windows.UI.Color ButtonInk = Windows.UI.Color.FromArgb(255, 11, 6, 24);
    private readonly TextBlock connectButtonText = new() { Text = "Подключить", FontSize = 13.5, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = new SolidColorBrush(ButtonInk), VerticalAlignment = VerticalAlignment.Center };
    private readonly FontIcon connectButtonGlyph = new() { Glyph = "\uE768", FontSize = 13, Foreground = new SolidColorBrush(ButtonInk), VerticalAlignment = VerticalAlignment.Center, IsTextScaleFactorEnabled = false };
    private readonly StackPanel graphLegend = new() { Orientation = Orientation.Vertical, Spacing = 15, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly TextBlock graphEmptyHint = new()
    {
        Text = "Данные появятся после подключения", FontSize = 10.5,
        Foreground = ThemeBrush("QwdttTextSecondaryBrush"),
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        IsHitTestVisible = false, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center
    };
    private Button? graphTrafficTab, graphSpeedTab, graphPingTab;
    private ComboBox? graphIntervalPicker;
    private string dashboardGraphMode = "traffic";

    private void InitializeDashboardClock()
    {
        dashboardClockTimer.Tick += (_, _) => UpdateDashboardClock();
        dashboardClockTimer.Start();
        Closed += (_, _) => dashboardClockTimer.Stop();
    }

    private static SolidColorBrush Argb(byte a, byte r, byte g, byte b) => new(Windows.UI.Color.FromArgb(a, r, g, b));
    private static Windows.UI.Color ArgbColor(byte a, byte r, byte g, byte b) => Windows.UI.Color.FromArgb(a, r, g, b);

    private static FontIcon GlyphIcon(string glyph, double size, string colorKey) => new()
    {
        Glyph = glyph, FontSize = size, Foreground = ThemeBrush(colorKey),
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
        IsTextScaleFactorEnabled = false
    };

    private FrameworkElement BuildDashboardHero()
    {
        var textPrimary = ThemeBrush("QwdttTextPrimaryBrush");
        var textSecondary = ThemeBrush("QwdttTextSecondaryBrush");

        // ---- Open hero status: soft green ring + title + subtitle ----
        heroStatusHalo.Fill = ThemeBrush("QwdttSuccessSoftBrush");
        heroStatusHalo.Opacity = 0.55;
        heroStatusDisc.Fill = ThemeBrush("QwdttSuccessSoftBrush");
        heroStatusRing.Stroke = ThemeBrush("QwdttSecondaryAccentBrush");
        heroStatusGlyph.Foreground = ThemeBrush("QwdttSecondaryAccentBrush");
        var statusVisual = new Grid { Width = 45, Height = 45, VerticalAlignment = VerticalAlignment.Center };
        statusVisual.Children.Add(heroStatusHalo);
        statusVisual.Children.Add(heroStatusDisc);
        statusVisual.Children.Add(heroStatusRing);
        statusVisual.Children.Add(heroStatusGlyph);
        AutomationProperties.SetAccessibilityView(statusVisual, AccessibilityView.Raw);

        dashboardState.FontSize = 19.3;
        dashboardState.LineHeight = 24;
        dashboardState.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
        dashboardState.TextWrapping = TextWrapping.NoWrap;
        dashboardState.MaxLines = 1;
        dashboardState.Foreground = textPrimary;
        dashboardState.Text = "Готово к подключению";
        dashboardState.HorizontalAlignment = HorizontalAlignment.Left;
        var titleView = new Viewbox
        {
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Child = dashboardState
        };

        connectionExplanation.Foreground = textSecondary;
        connectionExplanation.FontSize = 10.8;
        connectionExplanation.LineHeight = 14;
        connectionExplanation.TextWrapping = TextWrapping.Wrap;
        connectionExplanation.MaxLines = 2;
        connectionExplanation.TextTrimming = TextTrimming.CharacterEllipsis;
        connectionExplanation.Text = "Ваш интернет защищён";

        var titleStack = new StackPanel { Spacing = 3, Margin = new Thickness(0, 4, 0, 0), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        titleStack.Children.Add(titleView);
        titleStack.Children.Add(connectionExplanation);
        var titleGrid = new Grid { ColumnSpacing = 16 };
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        titleGrid.Children.Add(statusVisual);
        Grid.SetColumn(titleStack, 1);
        titleGrid.Children.Add(titleStack);

        // ---- Profile chip (opens profile settings) ----
        dashboardProfile.Foreground = textPrimary;
        dashboardProfile.FontSize = 10.8;
        dashboardProfile.FontWeight = Microsoft.UI.Text.FontWeights.Medium;
        dashboardProfile.TextTrimming = TextTrimming.CharacterEllipsis;
        dashboardProfile.TextWrapping = TextWrapping.NoWrap;
        dashboardProfile.MaxWidth = 138;
        dashboardProfile.VerticalAlignment = VerticalAlignment.Center;
        dashboardProfile.HorizontalAlignment = HorizontalAlignment.Left;
        dashboardProfile.Margin = new Thickness(9, 0, 0, 0);

        dashboardChipFlag = new Image
        {
            Width = 21, Height = 16, Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
            Visibility = Visibility.Collapsed
        };
        AutomationProperties.SetAccessibilityView(dashboardChipFlag, AccessibilityView.Raw);
        dashboardChipFallback = GlyphIcon("\uE774", 13.5, "QwdttSecondaryAccentBrush");
        dashboardChipFallback.HorizontalAlignment = HorizontalAlignment.Left;
        var flagHost = new Grid { Width = 21, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        flagHost.Children.Add(new Border { Width = 21, Height = 16, CornerRadius = new CornerRadius(3.5), Child = dashboardChipFlag });
        flagHost.Children.Add(dashboardChipFallback);

        var chipChevron = GlyphIcon("\uE76C", 8.5, "QwdttTextSecondaryBrush");
        chipChevron.Margin = new Thickness(8, 0, 0, 0);

        var chipContent = new Grid { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch };
        chipContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // flag
        chipContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // name
        chipContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        chipContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // chevron
        chipContent.Children.Add(flagHost);
        Grid.SetColumn(dashboardProfile, 1);
        chipContent.Children.Add(dashboardProfile);
        Grid.SetColumn(chipChevron, 3);
        chipContent.Children.Add(chipChevron);

        var profileChip = new Button
        {
            Content = chipContent,
            Background = ThemeBrush("QwdttChipBrush"),
            BorderBrush = ThemeBrush("QwdttChipStrokeBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(2, 2, 12, 2),
            MinHeight = 0, MinWidth = 194, Height = 28,
            HorizontalAlignment = HorizontalAlignment.Left,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(-2.2, 17.8, 0, 0),
            UseSystemFocusVisuals = false
        };
        profileChip.Click += (_, _) => NavigateTo("Параметры профиля");
        profileChip.GotFocus += (_, _) => profileChip.BorderBrush = ThemeBrush(profileChip.FocusState == FocusState.Keyboard ? "QwdttSecondaryAccentBrush" : "QwdttChipStrokeBrush");
        profileChip.LostFocus += (_, _) => profileChip.BorderBrush = ThemeBrush("QwdttChipStrokeBrush");
        Help(profileChip, "Открыть параметры выбранного профиля: сервер, режим подключения и дополнительные параметры.");

        // ---- IP address (single line like the reference) ----
        dashboardIp.Foreground = textPrimary;
        dashboardIp.VerticalAlignment = VerticalAlignment.Center;
        var ipRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 0, 0) };
        ipRow.Children.Add(new TextBlock { Text = "IP:", FontSize = 12.5, Foreground = textPrimary, VerticalAlignment = VerticalAlignment.Center });
        ipRow.Children.Add(dashboardIp);

        // ---- Session clock + timer ----
        dashboardClock.Foreground = textPrimary;
        dashboardClock.FontSize = 14.2;
        dashboardClock.LineHeight = 17;
        dashboardClock.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        dashboardClock.TextWrapping = TextWrapping.NoWrap;
        dashboardClock.VerticalAlignment = VerticalAlignment.Center;
        var clockBadge = new Border
        {
            Width = 20, Height = 20, CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 137, 106, 230)),
            VerticalAlignment = VerticalAlignment.Center
        };
        var clockGlyph = new FontIcon
        {
            Glyph = "\uE823", FontSize = 11, Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 13, 10, 30)),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            IsTextScaleFactorEnabled = false
        };
        clockBadge.Child = clockGlyph;
        var clockRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6.5, 0, 0) };
        clockRow.Children.Add(clockBadge);
        clockRow.Children.Add(dashboardClock);

        // ---- Gradient action button with soft glow ----
        connectButton = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Width = 188, Height = 39, MinHeight = 0, FontSize = 13.5, CornerRadius = new CornerRadius(11),
            Padding = new Thickness(0, 0, 0, 0),
            Style = (Style)Application.Current.Resources["AccentButtonStyle"]
        };
        var buttonRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        buttonRow.Children.Add(connectButtonGlyph);
        buttonRow.Children.Add(connectButtonText);
        connectButton.Content = buttonRow;
        connectButton.Click += async (_, _) => await ToggleConnectionAsync();
        var buttonHost = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        buttonHost.Children.Add(new Border
        {
            Background = ThemeBrush("QwdttButtonGradientBrush"), CornerRadius = new CornerRadius(16),
            Opacity = 0.16, Margin = new Thickness(-8, -6, -8, -6), IsHitTestVisible = false
        });
        buttonHost.Children.Add(new Border
        {
            Background = ThemeBrush("QwdttButtonGradientBrush"), CornerRadius = new CornerRadius(13),
            Opacity = 0.22, Margin = new Thickness(-2, -2, -2, -2), IsHitTestVisible = false
        });
        buttonHost.Children.Add(connectButton);

        connectionDetails = Button("Открыть журнал", () => { NavigateTo("Логи"); return Task.CompletedTask; });
        connectionDetails.HorizontalAlignment = HorizontalAlignment.Left;
        connectionDetails.Visibility = Visibility.Collapsed;
        captchaButton = Button("Открыть CAPTCHA", OpenCaptchaAsync);
        captchaButton.HorizontalAlignment = HorizontalAlignment.Left;
        captchaButton.Visibility = Visibility.Collapsed;
        dashboardBadge.Visibility = Visibility.Collapsed;

        dashboardHint.Foreground = ThemeBrush("QwdttWarningBrush");
        dashboardHint.FontSize = 11;
        var actions = new StackPanel { Spacing = 6, Margin = new Thickness(0, 13, 0, 0) };
        actions.Children.Add(buttonHost);
        actions.Children.Add(connectionDetails);
        actions.Children.Add(captchaButton);
        actions.Children.Add(dashboardHint);

        var left = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 21, 0, 0) };
        left.Children.Add(titleGrid);
        left.Children.Add(profileChip);
        left.Children.Add(ipRow);
        left.Children.Add(clockRow);
        left.Children.Add(actions);

        // ---- Stylised world map with floating real-time metrics ----
        var right = BuildMapComposition();

        var layout = new Grid { Height = 250, Margin = new Thickness(0, 0, -16, 0) };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        layout.Children.Add(left);
        Grid.SetColumn(right, 1);
        layout.Children.Add(right);
        return layout;
    }

    private static PathGeometry BuildMapLandGeometry()
    {
        var geometry = new PathGeometry { FillRule = FillRule.EvenOdd };
        foreach (var ring in MapLandRings)
        {
            if (ring.Length < 6) continue;
            var figure = new PathFigure { StartPoint = new Point(ring[0], ring[1]), IsClosed = true, IsFilled = true };
            for (int i = 2; i + 1 < ring.Length; i += 2)
                figure.Segments.Add(new LineSegment { Point = new Point(ring[i], ring[i + 1]) });
            geometry.Figures.Add(figure);
        }
        return geometry;
    }

    private FrameworkElement BuildMapComposition()
    {
        const double width = 292, height = 250;
        var host = new Grid
        {
            Width = width, Height = height,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Clip = new RectangleGeometry { Rect = new Rect(0, 0, width, height) }
        };
        var canvas = new Canvas { Width = width, Height = height };
        host.Children.Add(canvas);

        // Мягкое фиолетовое свечение атмосферы за картой (без карточки).
        var atmosphere = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5, RadiusY = 0.5
        };
        atmosphere.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(64, 124, 66, 255), Offset = 0 });
        atmosphere.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(26, 124, 66, 255), Offset = 0.55 });
        atmosphere.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(0, 124, 66, 255), Offset = 1 });
        var glow = new Ellipse { Width = 230, Height = 210, Fill = atmosphere };
        Canvas.SetLeft(glow, 92); Canvas.SetTop(glow, -14);
        canvas.Children.Add(glow);

        // Реальные контуры суши Natural Earth 1:110m (проекция подобрана под референс).
        var landPath = new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = BuildMapLandGeometry(),
            Fill = ThemeBrush("QwdttMapLandGradientBrush"),
            Stroke = Argb(48, 160, 130, 255),
            StrokeThickness = 0.5,
            StrokeLineJoin = PenLineJoin.Round,
            IsHitTestVisible = false
        };
        canvas.Children.Add(landPath);

        // Dotted link curving into the glowing node.
        // NOTE: WinUI does not allow sharing one Geometry instance between two Shapes.
        static PathGeometry ArcGeometry()
        {
            var figure = new PathFigure { StartPoint = new Point(135, 60), IsClosed = false, IsFilled = false };
            figure.Segments.Add(new BezierSegment { Point1 = new Point(152, 48), Point2 = new Point(178, 40), Point3 = new Point(229.5, 52.7) });
            return new PathGeometry { Figures = { figure } };
        }
        canvas.Children.Add(new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = ArcGeometry(), Stroke = Argb(55, 130, 80, 250), StrokeThickness = 4.0,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false
        });
        var arcGradient = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        arcGradient.GradientStops.Add(new GradientStop { Color = ArgbColor(140, 140, 96, 240), Offset = 0 });
        arcGradient.GradientStops.Add(new GradientStop { Color = ArgbColor(235, 158, 108, 248), Offset = 0.55 });
        arcGradient.GradientStops.Add(new GradientStop { Color = ArgbColor(255, 178, 124, 252), Offset = 1 });
        canvas.Children.Add(new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = ArcGeometry(), Stroke = arcGradient, StrokeThickness = 1.45,
            StrokeDashArray = new DoubleCollection { 1.35, 2.9 }, StrokeDashCap = PenLineCap.Round, IsHitTestVisible = false
        });

        // Primary glowing node (~Mongolia / Russia region in the reference projection).
        const double nodeX = 229.5, nodeY = 52.7;
        var nodeHaloBrush = new RadialGradientBrush { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5), RadiusX = 0.5, RadiusY = 0.5 };
        nodeHaloBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(160, 34, 15, 134), Offset = 0 });
        nodeHaloBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(160, 34, 15, 134), Offset = 0.50 });
        nodeHaloBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(115, 30, 14, 118), Offset = 0.60 });
        nodeHaloBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(55, 22, 12, 86), Offset = 0.72 });
        nodeHaloBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(0, 16, 10, 50), Offset = 0.88 });
        nodeHaloBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(0, 16, 10, 50), Offset = 1 });
        var pulse = new Ellipse { Width = 46, Height = 46, Fill = nodeHaloBrush };
        Canvas.SetLeft(pulse, nodeX - 23); Canvas.SetTop(pulse, nodeY - 23);
        canvas.Children.Add(pulse);
        var pulseMidBrush = new RadialGradientBrush { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5), RadiusX = 0.5, RadiusY = 0.5 };
        pulseMidBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(255, 62, 15, 190), Offset = 0 });
        pulseMidBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(255, 58, 14, 188), Offset = 0.40 });
        pulseMidBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(255, 58, 14, 188), Offset = 0.58 });
        pulseMidBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(255, 72, 26, 198), Offset = 0.65 });
        pulseMidBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(255, 102, 58, 216), Offset = 0.72 });
        pulseMidBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(238, 90, 46, 204), Offset = 0.79 });
        pulseMidBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(195, 54, 22, 156), Offset = 0.85 });
        pulseMidBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(0, 28, 12, 90), Offset = 1 });
        var pulseMid = new Ellipse { Width = 26, Height = 26, Fill = pulseMidBrush };
        Canvas.SetLeft(pulseMid, nodeX - 13); Canvas.SetTop(pulseMid, nodeY - 13);
        canvas.Children.Add(pulseMid);
        var core = new Ellipse
        {
            Width = 7.0, Height = 7.0,
            Fill = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 242, 232, 255))
        };
        Canvas.SetLeft(core, nodeX - 3.5); Canvas.SetTop(core, nodeY - 3.5);
        canvas.Children.Add(core);
        if (appearance.Animations)
        {
            var animation = new DoubleAnimation
            {
                From = 0.78, To = 1, Duration = new Duration(TimeSpan.FromSeconds(1.8)),
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            Storyboard.SetTarget(animation, pulse);
            Storyboard.SetTargetProperty(animation, "Opacity");
            var storyboard = new Storyboard();
            storyboard.Children.Add(animation);
            pulse.Loaded += (_, _) => storyboard.Begin();
        }

        // Floating glass metrics card overlapping the bottom-right of the map.
        pingValue.FontSize = 11.5;
        pingValue.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        pingValue.Foreground = ThemeBrush("QwdttTextPrimaryBrush");
        pingValue.TextWrapping = TextWrapping.NoWrap;
        pingValue.TextTrimming = TextTrimming.CharacterEllipsis;
        pingValue.LineHeight = 14;
        statDownload.FontSize = 11.5;
        statDownload.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        statDownload.Foreground = ThemeBrush("QwdttTextPrimaryBrush");
        statDownload.TextWrapping = TextWrapping.NoWrap;
        statDownload.TextTrimming = TextTrimming.CharacterEllipsis;
        statDownload.LineHeight = 14;
        statUpload.FontSize = 11.5;
        statUpload.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        statUpload.Foreground = ThemeBrush("QwdttTextPrimaryBrush");
        statUpload.TextWrapping = TextWrapping.NoWrap;
        statUpload.TextTrimming = TextTrimming.CharacterEllipsis;
        statUpload.LineHeight = 14;

        var bars = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var barHeight in new[] { 5.0, 8.5, 11.5, 15.0 })
            bars.Children.Add(new Border { Width = 2.8, Height = barHeight, CornerRadius = new CornerRadius(1.4), Background = ThemeBrush("QwdttSuccessBrush"), VerticalAlignment = VerticalAlignment.Bottom });
        var barsHost = new Grid { Width = 22, Height = 16 };
        barsHost.Children.Add(bars);
        var downloadIcon = new Grid { Width = 22, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        downloadIcon.Children.Add(GlyphIcon("\uE896", 14.5, "QwdttSuccessBrush"));
        var uploadIcon = new Grid { Width = 22, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        uploadIcon.Children.Add(GlyphIcon("\uE898", 14.5, "QwdttPrimaryAccentBrush"));
        var metricStack = new StackPanel { Spacing = 10 };
        metricStack.Children.Add(MapMetricRow(barsHost, "Ping", pingValue));
        metricStack.Children.Add(MapMetricRow(downloadIcon, "Download", statDownload));
        metricStack.Children.Add(MapMetricRow(uploadIcon, "Upload", statUpload));

        // Мягкое фиолетовое свечение в правом нижнем углу стеклянной карточки.
        var glassGlowBrush = new RadialGradientBrush { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5), RadiusX = 0.5, RadiusY = 0.5 };
        glassGlowBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(245, 32, 8, 100), Offset = 0 });
        glassGlowBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(235, 32, 8, 100), Offset = 0.22 });
        glassGlowBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(165, 30, 8, 98), Offset = 0.32 });
        glassGlowBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(145, 28, 8, 96), Offset = 0.45 });
        glassGlowBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(120, 26, 8, 96), Offset = 0.62 });
        glassGlowBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(38, 22, 8, 88), Offset = 0.82 });
        glassGlowBrush.GradientStops.Add(new GradientStop { Color = ArgbColor(0, 20, 8, 80), Offset = 1 });
        var glassGlow = new Ellipse
        {
            Width = 150, Height = 130, Fill = glassGlowBrush, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, -86, -83)
        };
        var glassContent = new Grid();
        glassContent.Children.Add(glassGlow);
        glassContent.Children.Add(metricStack);

        var glass = new Border
        {
            Background = ThemeBrush("QwdttGlassGradientBrush"),
            BorderBrush = Argb(120, 60, 50, 112),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(15, 11, 10, 11),
            Width = 180, Height = 126,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Child = glassContent
        };
        host.Children.Add(glass);
        AutomationProperties.SetName(host, "Карта сети и текущие показатели Ping, Download, Upload");
        return host;
    }

    private FrameworkElement MapMetricRow(FrameworkElement icon, string label, TextBlock value)
    {
        value.HorizontalAlignment = HorizontalAlignment.Left;
        value.VerticalAlignment = VerticalAlignment.Center;
        var row = new Grid { ColumnSpacing = 15 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var iconHost = new Grid { Width = 22, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        iconHost.Children.Add(icon);
        row.Children.Add(iconHost);
        var text = new StackPanel { Spacing = 0, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = label, FontSize = 10, LineHeight = 13, Foreground = ThemeBrush("QwdttGlassLabelBrush"), TextWrapping = TextWrapping.NoWrap });
        text.Children.Add(value);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        return row;
    }

    private Border BuildDashboardGraph()
    {
        var textSecondary = ThemeBrush("QwdttTextSecondaryBrush");
        downloadSpark.Stroke = ThemeBrush("QwdttDownloadAccentBrush");
        uploadSpark.Stroke = ThemeBrush("QwdttSecondaryAccentBrush");
        downloadGraph.Stroke = ThemeBrush("QwdttPrimaryAccentBrush");
        uploadGraph.Stroke = ThemeBrush("QwdttSecondaryAccentBrush");
        pingGraph.Stroke = ThemeBrush("QwdttWarningBrush");

        graphIntervals.FontSize = 10;
        graphIntervals.Foreground = textSecondary;
        graphIntervals.Visibility = Visibility.Collapsed;

        graphTrafficTab = GraphTab("Трафик", "traffic");
        graphSpeedTab = GraphTab("Скорость", "speed");
        graphPingTab = GraphTab("Пинг", "ping");
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 1, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
        tabs.Children.Add(graphTrafficTab);
        tabs.Children.Add(graphSpeedTab);
        tabs.Children.Add(graphPingTab);

        var interval = graphIntervalPicker = new ComboBox
        {
            ItemsSource = new[] { "1 с", "2 с", "5 с" },
            SelectedIndex = appearance.StatsSeconds switch { 1 => 0, 5 => 2, _ => 1 },
            Width = 55, MinWidth = 0, Height = 22, FontSize = 10.2, CornerRadius = new CornerRadius(8),
            Padding = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Stretch,
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 14, 12, 28)),
            BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 22, 19, 42)),
            Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 230, 224, 250)),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var intervalTransparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        foreach (var key in new[]
        {
            "ComboBoxDropDownGlyphForeground", "ComboBoxDropDownGlyphForegroundDisabled",
            "ComboBoxDropDownGlyphForegroundFocused", "ComboBoxDropDownGlyphForegroundFocusedPressed",
            "ComboBoxEditableDropDownGlyphForeground"
        }) interval.Resources[key] = intervalTransparent;
        Help(interval, "Интервал обновления графиков и счётчиков.");
        interval.SelectionChanged += (_, _) =>
        {
            int seconds = interval.SelectedIndex switch { 0 => 1, 2 => 5, _ => 2 };
            if (seconds == appearance.StatsSeconds) return;
            appearance = appearance with { StatsSeconds = seconds };
            appearance.Save();
            ApplyUiPreferences();
        };
        var intervalHost = new Grid
        {
            Width = 55, Height = 22, VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 3, 2, 0)
        };
        intervalHost.Children.Add(interval);
        intervalHost.Children.Add(new FontIcon
        {
            Glyph = "\uE70D", FontSize = 9.5, IsTextScaleFactorEnabled = false,
            Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xC8, 0xC3, 0xDC)),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 7, 0), IsHitTestVisible = false
        });
        var header = new Grid { ColumnSpacing = 10, Height = 33 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(tabs);
        Grid.SetColumn(intervalHost, 1);
        header.Children.Add(intervalHost);

        var plot = new Grid { Height = 63.8, Margin = new Thickness(0, 6, 0, 0) };
        plot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        plot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        foreach (var graph in new[] { downloadGraph, uploadGraph, downloadSpark, uploadSpark, pingGraph })
        {
            graph.Height = 63.8;
            graph.HorizontalAlignment = HorizontalAlignment.Stretch;
            graph.VerticalAlignment = VerticalAlignment.Stretch;
            plot.Children.Add(graph);
        }

        var bodyGrid = new Grid();
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bodyGrid.Children.Add(plot);
        graphLegend.Width = 77;
        graphLegend.Margin = new Thickness(8, 3, 2, 0);
        Grid.SetColumn(graphLegend, 1);
        bodyGrid.Children.Add(graphLegend);
        plot.Children.Add(graphEmptyHint);

        var panel = new StackPanel { Spacing = 0 };
        panel.Children.Add(header);
        panel.Children.Add(bodyGrid);
        panel.Children.Add(graphIntervals);
        AutomationProperties.SetName(panel, "График сетевого мониторинга");

        var card = new Border
        {
            Background = ThemeBrush("QwdttCardBrush"),
            BorderBrush = ThemeBrush("QwdttCardStrokeBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(13, 5, 5, 5),
            Margin = new Thickness(-18, 2, -18, 0),
            Child = panel
        };
        SelectDashboardGraph(dashboardGraphMode);
        return card;
    }

    private Button GraphTab(string label, string mode)
    {
        var pill = new Border
        {
            Height = 28, CornerRadius = new CornerRadius(8), VerticalAlignment = VerticalAlignment.Top,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent)
        };
        var text = new TextBlock
        {
            Text = label, FontSize = 9.4, Margin = new Thickness(13, 0, 10, 0),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.NoWrap
        };
        var underline = new Border
        {
            Height = 2, CornerRadius = new CornerRadius(1), VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(13, 1, 10, 0), Background = ThemeBrush("QwdttPrimaryAccentBrush"),
            Visibility = Visibility.Collapsed
        };
        Grid.SetRow(underline, 1);
        var content = new Grid
        {
            Height = 32,
            RowDefinitions =
            {
                new RowDefinition { Height = new GridLength(28) },
                new RowDefinition { Height = new GridLength(4) }
            }
        };
        content.Children.Add(pill);
        content.Children.Add(text);
        content.Children.Add(underline);
        var button = new Button
        {
            Content = content, Style = (Style)Application.Current.Resources["FlatTabButtonStyle"],
            Tag = mode, VerticalAlignment = VerticalAlignment.Top
        };
        Help(button, label);
        button.Click += (_, _) => SelectDashboardGraph(mode);
        return button;
    }

    private void SelectDashboardGraph(string mode)
    {
        dashboardGraphMode = mode;
        StyleGraphTab(graphTrafficTab, mode == "traffic");
        StyleGraphTab(graphSpeedTab, mode == "speed");
        StyleGraphTab(graphPingTab, mode == "ping");

        downloadGraph.Opacity = mode == "traffic" ? 1 : 0;
        uploadGraph.Opacity = mode == "traffic" ? 1 : 0;
        downloadSpark.Opacity = mode == "speed" ? 1 : 0;
        uploadSpark.Opacity = mode == "speed" ? 1 : 0;
        pingGraph.Opacity = mode == "ping" ? 1 : 0;

        foreach (var item in graphLegend.Children.OfType<StackPanel>())
            if (item.Children.Count > 1) item.Children.RemoveAt(1);
        graphLegend.Children.Clear();
        if (mode == "ping")
        {
            graphLegend.Children.Add(LegendItem("QwdttWarningBrush", graphPingValue));
        }
        else
        {
            string downloadBrush = mode == "speed" ? "QwdttDownloadAccentBrush" : "QwdttPrimaryAccentBrush";
            graphLegend.Children.Add(LegendItem(downloadBrush, graphDownloadValue));
            graphLegend.Children.Add(LegendItem("QwdttLegendUploadBrush", graphUploadValue));
        }
        if (graphEmptyHint != null)
            graphEmptyHint.Text = mode == "ping" ? "Пинг появится после подключения" :
                mode == "speed" ? "Скорость появится после подключения" : "Данные появятся после подключения";
        RefreshGraphCurrentValue();
    }

    private static void StyleGraphTab(Button? button, bool active)
    {
        if (button == null) return;
        if (button.Content is not Grid grid || grid.Children.Count < 3) return;
        if (grid.Children[0] is Border pill)
            pill.Background = active ? ThemeBrush("QwdttGraphTabPillBrush") : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        if (grid.Children[1] is TextBlock text)
        {
            text.Foreground = active ? ThemeBrush("QwdttTextPrimaryBrush") : new SolidColorBrush(Windows.UI.Color.FromArgb(255, 180, 174, 208));
            text.FontSize = active ? 10.2 : 9.4;
            text.FontWeight = active ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal;
        }
        if (grid.Children[2] is Border underline)
            underline.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshGraphCurrentValue()
    {
        if (graphPingValue == null || pingValue == null) return;
        string pingText = pingValue.Text;
        if (graphPingValue.Text != pingText) graphPingValue.Text = pingText;
    }

    private FrameworkElement LegendItem(string brushKey, TextBlock value)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = ThemeBrush(brushKey), VerticalAlignment = VerticalAlignment.Center });
        value.FontSize = 9;
        value.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        value.Foreground = ThemeBrush("QwdttTextPrimaryBrush");
        value.TextTrimming = TextTrimming.CharacterEllipsis;
        value.TextWrapping = TextWrapping.NoWrap;
        value.MaxWidth = 62;
        value.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(value);
        return row;
    }

    private void RefreshHeroStatus(bool ready, bool working, bool serviceAvailable, bool error)
    {
        string ringKey, discKey, glyphKey, glyph;
        if (!serviceAvailable) { ringKey = "QwdttErrorBrush"; discKey = "QwdttErrorSoftBrush"; glyphKey = "QwdttErrorBrush"; glyph = "\uE783"; }
        else if (error) { ringKey = "QwdttErrorBrush"; discKey = "QwdttErrorSoftBrush"; glyphKey = "QwdttErrorBrush"; glyph = "\uE783"; }
        else if (working) { ringKey = "QwdttSecondaryAccentBrush"; discKey = "QwdttAccentSoftBrush"; glyphKey = "QwdttSecondaryAccentBrush"; glyph = "\uE895"; }
        else if (ready) { ringKey = "QwdttSuccessBrush"; discKey = "QwdttSuccessSoftBrush"; glyphKey = "QwdttSuccessBrush"; glyph = "\uE73E"; }
        else { ringKey = "QwdttSecondaryAccentBrush"; discKey = "QwdttAccentSoftBrush"; glyphKey = "QwdttSecondaryAccentBrush"; glyph = "\uE72E"; }
        heroStatusRing.Stroke = ThemeBrush(ringKey);
        heroStatusDisc.Fill = ThemeBrush(discKey);
        heroStatusHalo.Fill = ThemeBrush(discKey);
        heroStatusGlyph.Foreground = ThemeBrush(glyphKey);
        if (heroStatusGlyph.Glyph != glyph) heroStatusGlyph.Glyph = glyph;
    }

    private void RefreshDashboardChipFlag(Profile profile)
    {
        if (dashboardChipFlag == null || dashboardChipFallback == null) return;
        if (renderedChipFlagName == profile.Name) return;
        renderedChipFlagName = profile.Name;
        dashboardChipFlag.Source = null;
        dashboardChipFlag.Visibility = Visibility.Collapsed;
        dashboardChipFallback.Visibility = Visibility.Visible;
        if (ProfileNamePresentation.Parse(profile.Name).CountryCode is { } code)
        {
            string path = IOPath.Combine(AppContext.BaseDirectory, "Assets", "Flags", code + ".svg");
            if (System.IO.File.Exists(path))
            {
                dashboardChipFlag.Source = new SvgImageSource(new Uri(path));
                dashboardChipFlag.Visibility = Visibility.Visible;
                dashboardChipFallback.Visibility = Visibility.Collapsed;
            }
        }
    }

    private void UpdateDashboardClock()
    {
        if (dashboardClock is null) return;
        bool active = uiServiceAvailable && snapshot is { State: "vpn_ready" or "proxy_ready" };
        long started = snapshot?.Traffic?.StartedAt ?? snapshot?.StartedAt ?? 0;
        string value = "—", hint = "Нет активного подключения";
        if (active && started > 0)
        {
            var elapsed = DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeMilliseconds(started);
            if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
            value = $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
            hint = snapshot?.State == "proxy_ready" ? "Локальный прокси" : "Защищённый VPN-туннель";
        }
        else if (ConnectionPresentation.CanStopRuntime(snapshot)) { value = "—"; hint = "Сессия приостановлена"; }
        if (dashboardClock.Text != value) dashboardClock.Text = value;
        if (statTime.Text != value) statTime.Text = value;
        if (statTimeHint.Text != hint) statTimeHint.Text = hint;
        if (dashboardClockHint.Text != hint) dashboardClockHint.Text = hint;
    }

    private void UpdateDashboardAddress()
    {
        bool ready = uiServiceAvailable && snapshot?.State is "vpn_ready" or "proxy_ready";
        string value = "—", hint = "Нет активного подключения";
        if (ready && snapshot is { } current)
        {
            if (current.State == "proxy_ready")
            {
                value = $"127.0.0.1:{current.ProxyPort}";
                hint = "Локальный адрес прокси";
            }
            else
            {
                int index = checked((int)current.VpnInterfaceIndex);
                long now = Environment.TickCount64;
                if (index != renderedVpnInterface || now - renderedVpnAddressAt > 3000)
                {
                    renderedVpnInterface = index;
                    renderedVpnAddressAt = now;
                    renderedVpnAddress = ReadInterfaceAddress(index);
                }
                value = renderedVpnAddress.Length > 0 ? renderedVpnAddress : "—";
                hint = renderedVpnAddress.Length > 0 ? "Адрес интерфейса VPN" : "Адрес ещё не назначен";
            }
        }
        else
        {
            renderedVpnInterface = -1;
            renderedVpnAddress = "";
            renderedVpnAddressAt = 0;
        }
        if (dashboardIp.Text != value) dashboardIp.Text = value;
        if (dashboardIpHint.Text != hint) dashboardIpHint.Text = hint;
    }

    private static string ReadInterfaceAddress(int index)
    {
        if (index <= 0) return "";
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (!nic.Supports(NetworkInterfaceComponent.IPv4)) continue;
                var properties = nic.GetIPProperties();
                if (properties.GetIPv4Properties()?.Index != index) continue;
                var address = properties.UnicastAddresses.FirstOrDefault(item =>
                    item.Address.AddressFamily == AddressFamily.InterNetwork &&
                    !System.Net.IPAddress.IsLoopback(item.Address));
                if (address != null) return address.Address.ToString();
            }
        }
        catch { }
        return "";
    }

    private void UpdateDashboardTraffic(bool fresh, SessionTrafficSnapshot? traffic, bool ready)
    {
        bool newSession = traffic == null || traffic.SessionId != renderedTrafficSession;
        if (newSession)
        {
            renderedTrafficSession = traffic?.SessionId ?? Guid.Empty;
            renderedTrafficSampleAt = -1;
            downloadSpark.Reset(); uploadSpark.Reset(); downloadGraph.Reset(); uploadGraph.Reset();
        }
        if (!ready || traffic == null)
        {
            graphEmptyHint.Visibility = Visibility.Visible;
            graphEmptyHint.Text = dashboardGraphMode == "ping" ? "Пинг появится после подключения" :
                dashboardGraphMode == "speed" ? "Скорость появится после подключения" : "Данные появятся после подключения";
            statDownload.Text = "—"; statUpload.Text = "—";
            statDownloadHint.Text = "Нет активного подключения";
            statUploadHint.Text = "Нет активного подключения";
            graphDownloadValue.Text = "—"; graphUploadValue.Text = "—";
            graphIntervals.Text = "Ожидание подключения";
            RefreshGraphCurrentValue();
            return;
        }
        if (fresh && traffic.SampledAt != renderedTrafficSampleAt)
        {
            renderedTrafficSampleAt = traffic.SampledAt;
            double down = (double)(traffic.DownloadBitsPerSecond ?? 0);
            double up = (double)(traffic.UploadBitsPerSecond ?? 0);
            downloadSpark.Add(down, 44); uploadSpark.Add(up, 44);
            downloadGraph.Add(down, 120); uploadGraph.Add(up, 120);
        }
        graphEmptyHint.Visibility = Visibility.Collapsed;
        statDownload.Text = fresh && traffic.DownloadBitsPerSecond is { } downRate ? DataRate.Format(downRate) : "—";
        statUpload.Text = fresh && traffic.UploadBitsPerSecond is { } upRate ? DataRate.Format(upRate) : "—";
        statDownloadHint.Text = "За сессию · " + DataSize.Format(traffic.Downloaded);
        statUploadHint.Text = "За сессию · " + DataSize.Format(traffic.Uploaded);
        graphDownloadValue.Text = statDownload.Text;
        graphUploadValue.Text = statUpload.Text;
        graphIntervals.Text = $"Интервал {appearance.StatsSeconds} с · только реальные данные";
        RefreshGraphCurrentValue();
    }
}
