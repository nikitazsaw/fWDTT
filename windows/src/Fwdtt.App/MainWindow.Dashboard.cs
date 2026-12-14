using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Fwdtt.Core;
using Fwdtt.Protocol;

namespace Fwdtt.App;

internal sealed partial class MainWindow
{
    private readonly TextBlock statDownload = TrafficNumber(), statUpload = TrafficNumber(), statTime = TrafficNumber();
    private readonly TextBlock statDownloadHint = Paragraph(""), statUploadHint = Paragraph(""), statTimeHint = Paragraph("");
    private readonly TextBlock graphDownloadValue = new() { FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly TextBlock graphUploadValue = new() { FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly TextBlock graphIntervals = Paragraph("");
    private readonly Sparkline downloadSpark = new(), uploadSpark = new(), downloadGraph = new(), uploadGraph = new();
    private readonly DispatcherTimer dashboardClockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private Guid renderedTrafficSession;
    private long renderedTrafficSampleAt = -1;

    private void InitializeDashboardClock()
    {
        dashboardClockTimer.Tick += (_, _) => UpdateDashboardClock();
        dashboardClockTimer.Start();
        Closed += (_, _) => dashboardClockTimer.Stop();
    }

    private Border BuildDashboardHero()
    {
        var glassBrush = (Brush)Application.Current.Resources["QwdttGlassBackgroundBrush"];
        var glassStroke = (Brush)Application.Current.Resources["QwdttGlassStrokeBrush"];
        var primaryAccent = (Brush)Application.Current.Resources["QwdttPrimaryAccentBrush"];
        var successBrush = (Brush)Application.Current.Resources["QwdttSuccessBrush"];
        var textPrimary = (Brush)Application.Current.Resources["QwdttTextPrimaryBrush"];
        var textSecondary = (Brush)Application.Current.Resources["QwdttTextSecondaryBrush"];
        var outlineVariant = (Brush)Application.Current.Resources["QwdttOutlineVariantBrush"];

        var hero = new Border
        {
            Background = glassBrush,
            BorderBrush = glassStroke,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(24),
            Padding = new Thickness(24),
            MinHeight = 220
        };

        var gradientOverlay = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0, 0),
                EndPoint = new Windows.Foundation.Point(1, 1),
                GradientStops = new GradientStopCollection
                {
                    new GradientStop { Color = ((SolidColorBrush)primaryAccent).Color, Offset = 0 },
                    new GradientStop { Color = Windows.UI.Color.FromArgb(0, ((SolidColorBrush)primaryAccent).Color.R, ((SolidColorBrush)primaryAccent).Color.G, ((SolidColorBrush)primaryAccent).Color.B), Offset = 0.6 }
                }
            },
            Opacity = 0.08,
            IsHitTestVisible = false,
            CornerRadius = new CornerRadius(23),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };

        dashboardDot.Fill = textSecondary;
        dashboardDot.Margin = new Thickness(0, 1, 0, 0);
        dashboardBadge.Child = dashboardBadgeText;
        var statusRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        statusRow.Children.Add(dashboardDot);
        statusRow.Children.Add(dashboardState);
        statusRow.Children.Add(dashboardBadge);

        dashboardProfile.Foreground = textPrimary;
        dashboardServer.Foreground = textSecondary;
        connectionExplanation.Foreground = textSecondary;

        var sessionRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        sessionRow.Children.Add(OutlineIcon("Сессия", 14));
        var sessionLabel = new TextBlock { Text = "ВРЕМЯ ПОДКЛЮЧЕНИЯ", FontSize = 10, CharacterSpacing = 80, VerticalAlignment = VerticalAlignment.Center, Foreground = textSecondary };
        sessionRow.Children.Add(sessionLabel);
        sessionRow.Children.Add(dashboardClock);
        dashboardClock.Foreground = primaryAccent;

        var left = new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(statusRow);
        left.Children.Add(dashboardProfile);
        left.Children.Add(dashboardServer);
        left.Children.Add(connectionExplanation);
        left.Children.Add(sessionRow);
        left.Children.Add(dashboardHint);

        connectButton = new Button
        {
            Content = "Подключить",
            MinWidth = 220,
            MinHeight = 52,
            FontSize = 16,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(24, 12, 24, 12)
        };
        connectButton.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        connectButton.Click += async (_, _) => await ToggleConnectionAsync();
        var manage = Button("Профили", () => { NavigateTo("Параметры профиля"); return Task.CompletedTask; });
        manage.HorizontalAlignment = HorizontalAlignment.Stretch;
        connectionDetails = Button("Открыть журнал", () => { NavigateTo("Логи"); return Task.CompletedTask; });
        connectionDetails.HorizontalAlignment = HorizontalAlignment.Stretch;
        connectionDetails.Visibility = Visibility.Collapsed;
        captchaButton = Button("Открыть CAPTCHA", OpenCaptchaAsync);
        captchaButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        captchaButton.Visibility = Visibility.Collapsed;

        var right = new StackPanel { Spacing = 12, MinWidth = 200, VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(connectButton);
        right.Children.Add(manage);
        right.Children.Add(connectionDetails);
        right.Children.Add(captchaButton);

        var layout = new Grid { ColumnSpacing = 32 };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        layout.Children.Add(left);
        layout.Children.Add(right); Grid.SetColumn(right, 1);

        var contentGrid = new Grid();
        contentGrid.Children.Add(gradientOverlay);
        contentGrid.Children.Add(layout);
        hero.Child = contentGrid;
        return hero;
    }

    private FrameworkElement BuildDashboardStats()
    {
        statDownload.Foreground = (Brush)Application.Current.Resources["QwdttTextPrimaryBrush"];
        statUpload.Foreground = (Brush)Application.Current.Resources["QwdttTextPrimaryBrush"];
        statTime.Foreground = (Brush)Application.Current.Resources["QwdttTextPrimaryBrush"];
        downloadSpark.Stroke = (Brush)Application.Current.Resources["QwdttDownloadAccentBrush"];
        uploadSpark.Stroke = (Brush)Application.Current.Resources["QwdttUploadAccentBrush"];
        downloadGraph.Stroke = (Brush)Application.Current.Resources["QwdttDownloadAccentBrush"];
        uploadGraph.Stroke = (Brush)Application.Current.Resources["QwdttUploadAccentBrush"];

        var cards = new FrameworkElement[]
        {
            StatCard("DOWNLOAD", "↓ Приём", statDownload, statDownloadHint, downloadSpark, "QwdttDownloadAccentBrush"),
            StatCard("UPLOAD", "↑ Отправка", statUpload, statUploadHint, uploadSpark, "QwdttUploadAccentBrush"),
            PingStatCard(),
            StatCard("CONNECTION TIME", "Сессия", statTime, statTimeHint, null, "QwdttPrimaryAccentBrush")
        };
        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 12 };
        for (int i = 0; i < 4; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (i < 2) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        foreach (var card in cards) grid.Children.Add(card);
        void Arrange(double width)
        {
            bool compact = width < 800;
            for (int i = 0; i < cards.Length; i++)
            {
                Grid.SetColumn(cards[i], compact ? i % 2 : i);
                Grid.SetRow(cards[i], compact ? i / 2 : 0);
                Grid.SetColumnSpan(cards[i], 1);
            }
            Grid.SetRow(cards[2], compact ? 1 : 0);
            Grid.SetRow(cards[3], compact ? 1 : 0);
        }
        Arrange(1060);
        grid.SizeChanged += (_, e) => Arrange(e.NewSize.Width);
        return grid;
    }

    private Border StatCard(string title, string subtitle, TextBlock value, TextBlock hint, Sparkline? graph, string accentBrushKey)
    {
        var accentBrush = (Brush)Application.Current.Resources[accentBrushKey];
        var cardBrush = (Brush)Application.Current.Resources["QwdttPrimarySurfaceBrush"];
        var outlineBrush = (Brush)Application.Current.Resources["QwdttOutlineVariantBrush"];
        var textPrimary = (Brush)Application.Current.Resources["QwdttTextPrimaryBrush"];
        var textSecondary = (Brush)Application.Current.Resources["QwdttTextSecondaryBrush"];

        var panel = new StackPanel { Spacing = 6 };
        var headerRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        headerRow.Children.Add(new TextBlock
        {
            Text = title, FontSize = 10, CharacterSpacing = 110,
            Foreground = textSecondary, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        headerRow.Children.Add(new TextBlock
        {
            Text = subtitle, FontSize = 10, CharacterSpacing = 50,
            Foreground = textSecondary, Opacity = 0.7
        });
        panel.Children.Add(headerRow);
        
        value.FontSize = 28;
        value.Foreground = textPrimary;
        value.TextWrapping = TextWrapping.NoWrap;
        value.TextTrimming = TextTrimming.CharacterEllipsis;
        panel.Children.Add(value);
        
        hint.FontSize = 11;
        hint.Foreground = textSecondary;
        hint.MaxLines = 1;
        hint.TextTrimming = TextTrimming.CharacterEllipsis;
        panel.Children.Add(hint);
        
        if (graph != null)
        {
            graph.Height = 36;
            graph.Margin = new Thickness(0, 6, 0, 0);
            graph.Stroke = accentBrush;
            panel.Children.Add(graph);
        }
        return new Border
        {
            Background = cardBrush,
            BorderBrush = outlineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(16, 14, 16, 14),
            Child = panel
        };
    }

    private Border PingStatCard()
    {
        var cardBrush = (Brush)Application.Current.Resources["QwdttPrimarySurfaceBrush"];
        var outlineBrush = (Brush)Application.Current.Resources["QwdttOutlineVariantBrush"];
        var textPrimary = (Brush)Application.Current.Resources["QwdttTextPrimaryBrush"];
        var textSecondary = (Brush)Application.Current.Resources["QwdttTextSecondaryBrush"];

        var panel = new StackPanel { Spacing = 6 };
        var headerRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        headerRow.Children.Add(new TextBlock
        {
            Text = "PING", FontSize = 10, CharacterSpacing = 110,
            Foreground = textSecondary, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        headerRow.Children.Add(new TextBlock
        {
            Text = "Задержка", FontSize = 10, CharacterSpacing = 50,
            Foreground = textSecondary, Opacity = 0.7
        });
        panel.Children.Add(headerRow);
        
        pingValue.FontSize = 32;
        pingValue.Foreground = textPrimary;
        pingValue.TextWrapping = TextWrapping.NoWrap;
        panel.Children.Add(pingValue);
        
        pingQuality.FontSize = 11;
        pingQuality.Foreground = textSecondary;
        panel.Children.Add(pingQuality);
        
        pingHint.FontSize = 10;
        pingHint.MaxLines = 1;
        pingHint.TextTrimming = TextTrimming.CharacterEllipsis;
        pingHint.Foreground = textSecondary;
        panel.Children.Add(pingHint);
        
        pingGraph.Height = 36;
        pingGraph.Margin = new Thickness(0, 6, 0, 0);
        pingGraph.Stroke = (Brush)Application.Current.Resources["QwdttWarningBrush"];
        panel.Children.Add(pingGraph);
        
        return new Border
        {
            Background = cardBrush,
            BorderBrush = outlineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(16, 14, 16, 14),
            Child = panel
        };
    }

    private Border BuildDashboardGraph()
    {
        var cardBrush = (Brush)Application.Current.Resources["QwdttPrimarySurfaceBrush"];
        var outlineBrush = (Brush)Application.Current.Resources["QwdttOutlineVariantBrush"];
        var textPrimary = (Brush)Application.Current.Resources["QwdttTextPrimaryBrush"];
        var textSecondary = (Brush)Application.Current.Resources["QwdttTextSecondaryBrush"];
        var downloadAccent = (Brush)Application.Current.Resources["QwdttDownloadAccentBrush"];
        var uploadAccent = (Brush)Application.Current.Resources["QwdttUploadAccentBrush"];

        var legend = new Grid { ColumnSpacing = 12 };
        legend.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        legend.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var names = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(Legend("Приём", "QwdttDownloadAccentBrush"));
        names.Children.Add(Legend("Отправка", "QwdttUploadAccentBrush"));
        legend.Children.Add(names);
        graphIntervals.FontSize = 11;
        graphIntervals.Foreground = textSecondary;
        graphIntervals.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(graphIntervals, 1);
        legend.Children.Add(graphIntervals);

        var values = new Grid { ColumnSpacing = 12, Margin = new Thickness(0, 8, 0, 0) };
        values.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        values.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var down = new StackPanel { Spacing = 2 };
        down.Children.Add(new TextBlock { Text = "ТЕКУЩИЙ ПРИЁМ", FontSize = 9, CharacterSpacing = 100, Foreground = textSecondary });
        down.Children.Add(graphDownloadValue);
        var up = new StackPanel { Spacing = 2 };
        up.Children.Add(new TextBlock { Text = "ТЕКУЩАЯ ОТПРАВКА", FontSize = 9, CharacterSpacing = 100, Foreground = textSecondary });
        up.Children.Add(graphUploadValue);
        values.Children.Add(down); Grid.SetColumn(up, 1); values.Children.Add(up);

        var plot = new Grid { Height = 140, Margin = new Thickness(0, 10, 0, 0) };
        plot.Children.Add(downloadGraph);
        plot.Children.Add(uploadGraph);
        var panel = new StackPanel { Spacing = 0 };
        panel.Children.Add(legend);
        panel.Children.Add(values);
        panel.Children.Add(plot);
        return Card("Сетевой мониторинг", "Реальные счётчики активного подключения. Графики обновляются без перезагрузки страницы и не используют тестовый трафик.", panel);
    }

    private FrameworkElement Legend(string label, string brushKey)
    {
        var brush = (Brush)Application.Current.Resources[brushKey];
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = brush, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    private static Brush Palette(string key) => (Brush)Application.Current.Resources[key];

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
            statDownload.Text = "—"; statUpload.Text = "—";
            statDownloadHint.Text = "Нет активного подключения";
            statUploadHint.Text = "Нет активного подключения";
            graphDownloadValue.Text = "—"; graphUploadValue.Text = "—";
            graphIntervals.Text = "Ожидание подключения";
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
        statDownload.Text = fresh && traffic.DownloadBitsPerSecond is { } downRate ? DataRate.Format(downRate) : "—";
        statUpload.Text = fresh && traffic.UploadBitsPerSecond is { } upRate ? DataRate.Format(upRate) : "—";
        statDownloadHint.Text = "За сессию · " + DataSize.Format(traffic.Downloaded);
        statUploadHint.Text = "За сессию · " + DataSize.Format(traffic.Uploaded);
        graphDownloadValue.Text = statDownload.Text;
        graphUploadValue.Text = statUpload.Text;
        graphIntervals.Text = $"Интервал {appearance.StatsSeconds} с · без тестового трафика";
    }
}
