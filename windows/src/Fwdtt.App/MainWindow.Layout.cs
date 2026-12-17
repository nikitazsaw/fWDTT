using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Path = System.IO.Path;
using Fwdtt.Protocol;
using Fwdtt.Core;
using Windows.UI.ViewManagement;

namespace Fwdtt.App;

internal sealed partial class MainWindow
{
    private readonly NavigationView navigation = new();
    private InfoBar? notification;
    private readonly Dictionary<string, StackPanel> pages = [];
    private readonly Dictionary<string, NavigationViewItem> destinations = [];
    private NavigationViewItem? connectionsNavigation, serverNavigation;
    private Border? sidebarCard;
    private Grid? versionFooterHost;
    private double shellWidth;
    private bool NarrowShell => shellWidth > 0 && shellWidth < 860;
    private double SidebarWidth => appearance.CompactMenu
        ? (NarrowShell ? 140 : 152)
        : (NarrowShell ? 152 : 172);
    private (bool Managed, bool Owner, bool HasServer)? navigationPresentation;
    private readonly TextBlock pageTitle = new() { FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock pageDescription = Paragraph("");
    private readonly TextBlock editState = Paragraph("");
    private readonly ProgressBar operationProgress = new() { IsIndeterminate = false, Visibility = Visibility.Collapsed, Height = 3 };
    private readonly TextBlock operationCaption = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 4, 16, 4), Visibility = Visibility.Collapsed };
    private readonly TextBlock dashboardState = new() { FontSize = 34, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock dashboardProfile = Paragraph("");
    private readonly TextBlock dashboardServer = Paragraph("");
    private readonly TextBlock dashboardMode = Paragraph("");
    private readonly TextBlock dashboardRoute = Paragraph("");
    private readonly TextBlock dashboardNetwork = Paragraph("");
    private readonly TextBlock dashboardHint = Paragraph("");
    private readonly TextBlock dashboardClock = new() { FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly TextBlock dashboardBadgeText = new() { FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, CharacterSpacing = 40 };
    private readonly Border dashboardBadge = new() { CornerRadius = new CornerRadius(2), Padding = new Thickness(8, 3, 8, 3), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly Ellipse dashboardDot = new() { Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center };
    private Button? connectButton, paneToggleButton;
    private UiPreferences appearance = UiPreferences.Default;
    private string currentSection = "Подключение";
    private bool navigating;
    private bool navigationPaneUpdateQueued;
    private bool connectionRequestInFlight;
    private CancellationTokenSource? connectionCancellation;
    private readonly ConnectionNoticeState connectionNotices = new();
    private bool renderingConnectionNotice;

    private void BuildShell()
    {
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Fwdtt.ico"));
        appearance = UiPreferences.Load();
        var root = new Grid { Background = ThemeBrush("QwdttAppBackgroundBrush") };
        ElementTheme selectedTheme = appearance.Theme switch { 1 => ElementTheme.Light, 2 => ElementTheme.Dark, _ => ElementTheme.Default };
        root.RequestedTheme = selectedTheme;
        QwdttTheme.Apply(selectedTheme == ElementTheme.Default
            ? (Microsoft.UI.Xaml.Application.Current.RequestedTheme == ApplicationTheme.Dark ? ElementTheme.Dark : ElementTheme.Light)
            : selectedTheme, appearance.Palette);
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var saveKeys = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = Windows.System.VirtualKey.S, Modifiers = Windows.System.VirtualKeyModifiers.Control };
        saveKeys.Invoked += async (_, e) =>
        {
            e.Handled = true;
            if (activeDialog != null) return;
            await RunAsync(() => { SaveProfile(); return Task.CompletedTask; }, "Сохранить профиль");
        };
        root.KeyboardAccelerators.Add(saveKeys);
        root.KeyboardAcceleratorPlacementMode = Microsoft.UI.Xaml.Input.KeyboardAcceleratorPlacementMode.Hidden;

        root.Children.Add(BuildTopBar());

        var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        navigation.Background = transparent;
        navigation.PaneDisplayMode = NavigationViewPaneDisplayMode.Auto;
        navigation.IsPaneOpen = true;
        navigation.Resources["NavigationViewExpandedPaneBackground"] = transparent;
        navigation.Resources["NavigationViewDefaultPaneBackground"] = transparent;
        navigation.Resources["NavigationViewContentBackground"] = transparent;
        navigation.Resources["NavigationViewSelectionIndicatorForeground"] = transparent;
        navigation.Resources["NavigationViewItemBackgroundSelected"] = ThemeBrush("QwdttNavSelectedGradientBrush");
        navigation.Resources["NavigationViewItemBackgroundSelectedPointerOver"] = ThemeBrush("QwdttNavSelectedGradientBrush");
        navigation.Resources["NavigationViewItemOnLeftMinHeight"] = 33.3d;
        navigation.Resources["NavigationViewItemOnLeftIconBoxHeight"] = 16.5d;
        navigation.Resources["NavigationViewItemButtonMargin"] = new Thickness(4, 1.45, 4, 1.45);
        // The reference sidebar never shows expand chevrons: move the 40px
        // chevron column out of the item bounds.
        navigation.Resources["NavigationViewItemExpandChevronMargin"] = new Thickness(0, 0, -64, 0);
        // The default toggle overlays Content in minimal mode. Keep it in the top bar.
        navigation.IsPaneToggleButtonVisible = false;
        navigation.IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed;
        navigation.FontSize = 10.5;
        navigation.DisplayModeChanged += (_, _) => QueueNavigationPaneUpdate();
        navigation.RegisterPropertyChangedCallback(NavigationView.IsPaneOpenProperty, (_, _) => QueueNavigationPaneUpdate());
        navigation.SizeChanged += (_, e) =>
        { if (e.NewSize.Width != e.PreviousSize.Width) QueueNavigationPaneUpdate(); };
        navigation.PaneClosed += (_, _) => QueueNavigationPaneUpdate();
        navigation.PaneClosing += (_, e) =>
        {
            // A light-dismiss requested by the old overlay can arrive after
            // maximizing. The wide layout has no closed/compact pane.
            if (NavigationPaneIsExpanded()) e.Cancel = true;
        };
        // At every supported window size the sidebar stays visible. Only an
        // unusually narrow display falls back to the overlay drawer.
        navigation.ExpandedModeThresholdWidth = 600; navigation.CompactModeThresholdWidth = 600;
        navigation.IsSettingsVisible = false;
        navigation.OpenPaneLength = SidebarWidth;
        navigation.PaneHeader = new Border { Height = 15.2 };
        InitializeWindowPlacement();

        // Eight destinations from the reference. Technical screens stay
        // reachable inside these branches without changing their stable keys.
        navigation.MenuItems.Add(Destination("Подключение", "Соединение"));
        if (navigation.MenuItems[0] is NavigationViewItem firstDestination)
            firstDestination.Margin = new Thickness(9, 0, 12, 5.9);
        connectionsNavigation = Group("Профили", "Параметры профиля", "Импорт и экспорт", "Доступ и хеши");
        serverNavigation = Group("Сервер", "Мой сервер", "Клиенты сервера", "SSH-доступ", "Резервные копии", "Установка сервера", "Диагностика сервера");
        connectionsNavigation.MenuItems.Add(serverNavigation);
        navigation.MenuItems.Add(connectionsNavigation);
        var analyticsDestination = Destination("Статистика трафика", "Аналитика");
        analyticsDestination.Icon = AnalyticsNavIcon();
        navigation.MenuItems.Add(analyticsDestination);
        navigation.MenuItems.Add(Destination("Качество соединения", "Качество"));
        navigation.MenuItems.Add(Group("История", "История подключений", "История пинга", "История скорости"));
        navigation.MenuItems.Add(Destination("Логи", "Логи"));
        navigation.MenuItems.Add(Destination("Диагностика", "Диагностика"));
        navigation.MenuItems.Add(Group("Настройки", "Настройки", "Правила VPN", "Доверенные сети", "Приложение и устройство"));
        foreach (var item in navigation.MenuItems.OfType<NavigationViewItem>()) item.IsExpanded = false;
        ApplyUiPreferences();
        navigation.ItemInvoked += (_, e) =>
        {
            if (e.InvokedItemContainer is NavigationViewItem { MenuItems.Count: > 0 } group)
                InvokeNavigationGroup(group);
        };

        var workspace = new Grid();
        workspace.RowDefinitions.Add(new() { Height = GridLength.Auto });
        workspace.RowDefinitions.Add(new() { Height = GridLength.Auto });
        workspace.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        workspace.RowDefinitions.Add(new() { Height = GridLength.Auto });
        workspace.Children.Add(BuildConnectionHeader());
        // Use the native message area, which measures wrapped text and reserves
        // its bottom padding even when an action button occupies another row.
        var message = notification = new InfoBar { IsOpen = notice.Text.Length > 0, IsClosable = true, Message = notice.Text, Margin = new Thickness(12, 4, 10, 0) };
        notice.RegisterPropertyChangedCallback(TextBlock.TextProperty, (_, _) =>
        {
            message.ActionButton = null;
            message.Message = notice.Text;
            if (!renderingConnectionNotice) connectionNotices.Release();
            message.IsOpen = notice.Text.Length > 0;
        });
        message.CloseButtonClick += (_, _) => notice.Text = "";
        BuildProfileStatusNotice();
        BuildApplicationUpdateNotice();
        var messages = new StackPanel(); messages.Children.Add(message); messages.Children.Add(managedProfileNotice); messages.Children.Add(applicationUpdateNotice);
        // A closed InfoBar is not always fully collapsed by its template; the
        // message area must not reserve vertical space above the dashboard.
        void SyncMessages() => messages.Visibility = message.IsOpen || managedProfileNotice.IsOpen || applicationUpdateNotice.IsOpen
            ? Visibility.Visible : Visibility.Collapsed;
        message.RegisterPropertyChangedCallback(InfoBar.IsOpenProperty, (_, _) => SyncMessages());
        managedProfileNotice.RegisterPropertyChangedCallback(InfoBar.IsOpenProperty, (_, _) => SyncMessages());
        applicationUpdateNotice.RegisterPropertyChangedCallback(InfoBar.IsOpenProperty, (_, _) => SyncMessages());
        SyncMessages();
        Grid.SetRow(messages, 1);
        workspace.Children.Add(messages);
        // A finite viewport owns the width. Expanders cannot change it during measure.
        var contentHost = new Grid(); contentHost.Children.Add(body);
        contentHost.SizeChanged += (_, e) => body.Width = Math.Min(1060, e.NewSize.Width);
        contentScroll.Content = contentHost; contentScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        contentScroll.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        contentScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        contentScroll.Background = transparent;
        Grid.SetRow(contentScroll, 2); workspace.Children.Add(contentScroll);
        var editBar = new Grid { Padding = new Thickness(14, 10, 12, 12), ColumnSpacing = 12 };
        editBar.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        editBar.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); editBar.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var editHelp = Paragraph("Изменения применяются при следующем подключении."); editHelp.VerticalAlignment = VerticalAlignment.Center; editHelp.FontSize = 12;
        editBar.Children.Add(editHelp);
        var discard = Button("Отменить правки", ReloadProfilesAsync); Grid.SetColumn(discard, 1); editBar.Children.Add(discard);
        var save = Primary("Сохранить профиль", () => { SaveProfile(); return Task.CompletedTask; }); Grid.SetColumn(save, 2); editBar.Children.Add(save);
        Help(save, "Сохранить текущие параметры профиля. Сочетание клавиш: Ctrl+S.");
        editBar.Visibility = Visibility.Collapsed;
        editState.RegisterPropertyChangedCallback(TextBlock.TextProperty, (_, _) => editBar.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed);
        Grid.SetRow(editBar, 3); workspace.Children.Add(editBar);
        navigation.Content = workspace;

        // Floating sidebar card stays behind the transparent NavigationView pane.
        sidebarCard = new Border
        {
            Width = Math.Max(120, SidebarWidth - 12),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(6, 5, 0, 13),
            CornerRadius = new CornerRadius(16),
            Background = ThemeBrush("QwdttSidebarCardBrush"),
            BorderBrush = ThemeBrush("QwdttSidebarCardStrokeBrush"),
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false
        };
        var contentArea = new Grid();
        contentArea.Children.Add(sidebarCard);
        contentArea.Children.Add(navigation);
        // Version card floats above the bottom of the sidebar card instead of
        // reserving pane-footer space that would push the last item upward.
        versionFooterHost = new Grid
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = Math.Max(120, SidebarWidth - 12),
            Margin = new Thickness(6, 0, 0, 2),
            IsHitTestVisible = true
        };
        versionFooterHost.Children.Add(BuildVersionFooter());
        contentArea.Children.Add(versionFooterHost);
        Grid.SetRow(contentArea, 1);
        root.Children.Add(contentArea);
        Content = root;
        root.SizeChanged += (_, e) =>
        {
            double width = e.NewSize.Width;
            if (Math.Abs(width - shellWidth) < 1) return;
            shellWidth = width;
            ApplySidebarMetrics();
        };
        if (titleBarDragRegion != null) ConfigureTitleBar(titleBarDragRegion);
        navigation.SelectionChanged += (_, e) =>
        {
            UpdateNavigationWeights(e.SelectedItem as NavigationViewItem);
            if (navigating || e.SelectedItem is not NavigationViewItem { Tag: string section } item) return;
            if (item.MenuItems.Count > 0)
                DispatcherQueue.TryEnqueue(() => { if (ReferenceEquals(navigation.SelectedItem, item) && item.IsExpanded) NavigateTo(section); });
            else ShowSection(section);
        };
        navigation.Loaded += (_, _) =>
        {
            NavigateTo(currentSection); QueueNavigationPaneUpdate();
            if (titleBarDragRegion != null) ConfigureTitleBar(titleBarDragRegion);
        };
        var changes = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        changes.Tick += (_, _) => RefreshUiState(); changes.Start(); Closed += (_, _) => changes.Stop();
    }

    private bool NavigationPaneIsExpanded() => navigation.IsLoaded &&
        navigation.DisplayMode == NavigationViewDisplayMode.Expanded &&
        // ActualWidth can still describe the previous layout while the pane
        // is closing. The current client size also permits shrinking normally.
        AppWindow.ClientSize.Width >= navigation.ExpandedModeThresholdWidth * (navigation.XamlRoot?.RasterizationScale ?? 1);

    private void QueueNavigationPaneUpdate()
    {
        if (navigationPaneUpdateQueued || closing) return;
        // DisplayModeChanged runs inside WinUI's adaptive layout. Let its
        // pending pane/overlay changes finish before opening the wide pane.
        navigationPaneUpdateQueued = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            navigationPaneUpdateQueued = false;
            if (closing || !navigation.IsLoaded) return;
            bool expanded = NavigationPaneIsExpanded();
            if (expanded && !navigation.IsPaneOpen) navigation.IsPaneOpen = true;
            // Keep a recovery toggle visible until the pane is actually open.
            paneToggleButton!.Visibility = expanded && navigation.IsPaneOpen ? Visibility.Collapsed : Visibility.Visible;
        });
    }

    private NavigationViewItem Destination(string section, string? label = null)
    {
        label ??= section;
        var item = new NavigationViewItem { Content = label, Tag = section };
        if (OutlineIcon(label) is { } icon)
        {
            icon.FontSize = 17.5;
            icon.Margin = new Thickness(-4, 0, 0, 0);
            item.Icon = icon;
        }
        Help(item, PageDescription(section));
        destinations.Add(section, item); return item;
    }
    private void RefreshTransferNavigation(Profile profile)
    {
        // Keep the navigation key and item container stable when the profile changes.
        const string destination = "Импорт и экспорт";
        string label = "Импорт";
        string description = profile.Managed
            ? "Добавьте подключение или откройте ссылку обновления от сервиса. Также можно импортировать файл .wdtt или QR-код."
            : PageDescription(destination);
        if (destinations.TryGetValue(destination, out var item) && !Equals(item.Content, label))
        {
            item.Content = label;
            AutomationProperties.SetName(item, label);
        }
        if (destinations.TryGetValue(destination, out item)) Help(item, description);
        if (currentSection == destination)
        {
            if (pageTitle.Text != label) pageTitle.Text = label;
            if (pageDescription.Text != description) pageDescription.Text = description;
        }
    }
    private NavigationViewItem Group(string label, params string[] children)
    {
        var parent = new NavigationViewItem { Content = label, Tag = children[0], IsExpanded = false };
        if (OutlineIcon(label) is { } icon)
        {
            icon.FontSize = 17.5;
            icon.Margin = new Thickness(-4, 0, 0, 0);
            parent.Icon = icon;
        }
        WireNavigationGroup(parent);
        Help(parent, PageDescription(children[0]));
        foreach (var child in children)
        {
            var item = Destination(child, NestedLabel(child));
            // Nested rows are indented by WinUI already; dropping the icon
            // keeps their labels fully readable inside the compact sidebar.
            item.Icon = null;
            parent.MenuItems.Add(item);
        }
        return parent;
    }

    private static string NestedLabel(string section) => section switch
    {
        "Параметры профиля" => "Параметры",
        "Импорт и экспорт" => "Импорт",
        "Доступ и хеши" => "Доступ",
        "Мой сервер" => "Обзор",
        "Клиенты сервера" => "Клиенты",
        "SSH-доступ" => "SSH",
        "Резервные копии" => "Копии",
        "Установка сервера" => "Установка",
        "Диагностика сервера" => "Проверка",
        "История подключений" => "Сессии",
        "История пинга" => "Пинг",
        "История скорости" => "Скорость",
        "Настройки" => "Основные",
        "Правила VPN" => "Правила",
        "Доверенные сети" => "Wi-Fi сети",
        "Приложение и устройство" => "Приложение",
        _ => section
    };
    private void NavigateTo(string section)
    {
        section = section switch
        {
            "Действия сервиса" => "Доступ и хеши",
            "Трафик" => "Статистика трафика",
            "CONNECTION" => "Подключение",
            "ПРОФИЛИ" => "Параметры профиля",
            "ИСТОРИЯ" => "История подключений",
            "КАЧЕСТВО" => "Качество соединения",
            "ЛОГИ" => "Логи",
            "НАСТРОЙКИ" => "Настройки",
            _ => section
        };
        section = VisibleSection(section);
        // File/protocol activation can arrive before NavigationView has generated
        // its item containers. Preserve the destination until Loaded.
        if (!navigation.IsLoaded) { ShowSection(section); return; }
        navigating = true;
        try
        {
            destinations.TryGetValue(section, out var destination);
            if (destination != null)
                foreach (var parent in navigation.MenuItems.OfType<NavigationViewItem>())
                    ExpandNavigationAncestors(parent, destination);
            navigation.SelectedItem = destination; ShowSection(section);
            if (navigation.DisplayMode != NavigationViewDisplayMode.Expanded) navigation.IsPaneOpen = false;
        }
        finally { navigating = false; }
    }
    private static bool ExpandNavigationAncestors(NavigationViewItem parent, NavigationViewItem destination)
    {
        if (ReferenceEquals(parent, destination)) return true;
        foreach (var child in parent.MenuItems.OfType<NavigationViewItem>())
            if (ExpandNavigationAncestors(child, destination)) { parent.IsExpanded = true; return true; }
        return false;
    }
    private void ShowSection(string section)
    {
        long scrollRequest = ++navigationScrollRequest;
        CloseHelpTips();
        section = section switch { "Туннель" => "Подключение", "Сервер" => "Клиенты сервера", "Маршрутизация" => "Правила VPN", "Журнал" => "Логи", "Состояние подключения" => "Диагностика", "Настройки / Информация" => "Настройки", "Действия сервиса" => "Доступ и хеши", _ => section };
        section = VisibleSection(section);
        currentSection = section;
        RefreshFooterSelection();
        body.Children.Clear();
        // Each page owns its controls permanently; navigation only moves the page.
        // Editors stay intact, including unsaved fields, validation and selection.
        if (!pages.TryGetValue(section, out var page))
        {
            BuildPage(section);
            page = new StackPanel { Spacing = 12 };
            var children = body.Children.ToArray(); body.Children.Clear();
            foreach (var child in children) page.Children.Add(child);
            pages.Add(section, page);
        }
        pageTitle.Text = PageTitle(section); pageDescription.Text = PageDescription(section);
        // The Premium Dark shell keeps the workspace clean: each destination
        // opens straight into its hero/dashboard cards without a legacy
        // oversized page heading above them.
        body.Children.Add(page);
        AnimatePage(page);
        if (section is "Подключение" or "Доступ и хеши") RequestProfileStatus();
        ApplyContextHelp(page);
        RefreshUiState();
        DispatcherQueue.TryEnqueue(() =>
        {
            if (scrollRequest != navigationScrollRequest || closing) return;
            contentScroll.Focus(FocusState.Programmatic); contentScroll.ChangeView(null, 0, null, true);
        });
    }
    private static string PageTitle(string section) => section switch
    {
        "Подключение" => "CONNECTION",
        "Статистика трафика" => "ТРАФИК",
        "Логи" => "ЛОГИ",
        _ => section
    };
    private static string PageDescription(string section) => section switch
    {
        "Подключение" => "Состояние защищённого соединения, реальная скорость и задержка.",
        "Параметры профиля" => "Адрес сервера, режим подключения и дополнительные параметры выбранного профиля.",
        "Импорт и экспорт" => "Откройте ссылку, файл .wdtt или QR-код. Подключения и резервные копии обрабатываются по своему назначению.",
        "Доступ и хеши" => "Состояние готового профиля, ВК-хеши и восстановление доступа.",
        "Приложение и устройство" => "Сведения для разбора ошибок приложения на этом компьютере.",
        "Диагностика" => "Реальные проверки VPN, DNS, сети и контрольного узла. Отчёт можно скопировать.",
        "Диагностика сервера" => "Проверка собственного сервера через сохранённый SSH-доступ. Настройки сервера не меняются.",
        "Правила VPN" => "Выберите, какие адреса и приложения должны проходить через системный VPN.",
        "Доверенные сети" => "Приостанавливайте системный VPN в выбранных Wi-Fi сетях.",
        "Мой сервер" => "Добавьте свой Linux-сервер, затем настройте подключение или управляйте клиентами.",
        "Клиенты сервера" => "Управление клиентами вашего Linux-сервера. Действия относятся к выбранному клиенту.",
        "Резервные копии" => "Создание, расписание, выгрузка и восстановление копий вашего сервера.",
        "Установка сервера" => "Проверка совместимости, установка и восстановление незавершённой операции.",
        "Логи" => "Полный журнал событий с фильтрами, экспортом и сохранением между запусками.",
        "История пинга" => "История задержек VPN-соединения с графиками и статистикой по задержке.",
        "История скорости" => "История скорости загрузки и отдачи с графиками в реальном времени.",
        "Статистика трафика" => "Накопленная статистика трафика по сессиям, дням, неделям и месяцам.",
        "Качество соединения" => "Оценка качества VPN-соединения на основе реальных измерений задержки и стабильности.",
        "История подключений" => "История сессий подключения с продолжительностью, объёмом трафика и причинами отключения.",
        "Настройки" => "Оформление, поведение интерфейса, журналирование, обновления и сведения о версии.",
        _ => "Сведения и действия для выбранного профиля."
    };

    private void BuildPage(string section)
    {
        switch (section)
        {
            case "Подключение": BuildDashboard(); break;
            case "Параметры профиля": BuildProfileEditor(); break;
            case "Импорт и экспорт": BuildTransferPage(); break;
            case "Доступ и хеши": AddManagedControls(); break;
            case "Правила VPN": ShowRoutingSection(); break;
            case "Доверенные сети": AddTrustedWifiControls(); break;
            case "Мой сервер": BuildServerOverview(); break;
            case "Клиенты сервера": ShowServerSection(); break;
            case "SSH-доступ":
                AddCard("Доступ к серверу", "Адрес, учётные данные и проверенный ключ хоста хранятся отдельно для каждого обычного профиля.",
                    ActionRow("Настроить подключение", "SSH-пароль или закрытый ключ и главный пароль FWDTT.", "Настроить", ConfigureServerAsync),
                    ActionRow("Удалить сохранённый доступ", "Удаление только на этом компьютере после подтверждения.", "Удалить доступ", ForgetServerAsync)); break;
            case "Резервные копии": BuildBackupsPage(); break;
            case "Установка сервера":
                AddCard("Установка и обновление", "Перед изменениями приложение покажет план. При обновлении сохраняются настройки и клиенты.",
                    ActionRow("Проверить сервер", "Совместимость системы и состояние установленного FWDTT.", "Проверить", InspectDeploymentAsync),
                    ActionRow("Установить или обновить", "Выполнить проверенный план с возможностью отката.", "Открыть план", DeployServerAsync));
                AddCard("Восстановление", "Используйте после разрыва связи или незавершённого обновления.",
                    ActionRow("Незавершённая операция", "Проверить журнал и выбрать безопасное продолжение.", "Восстановить", RecoverDeploymentAsync)); break;
            case "Диагностика":
                BuildDiagnosticsPage(); break;
            case "Приложение и устройство": BuildSupportDiagnosticsPage(); break;
            case "Диагностика сервера": BuildServerDiagnosticsPage(); break;
            case "Логи": BuildLogsPage(); break;
            case "История пинга": BuildPingHistoryPage(); break;
            case "История скорости": BuildSpeedHistoryPage(); break;
            case "Статистика трафика": BuildTrafficStatsPage(); break;
            case "Качество соединения": BuildConnectionQualityPage(); break;
            case "История подключений": BuildConnectionHistoryPage(); break;
            case "Настройки": BuildSettingsPage(); break;
        }
    }

    private static Border Card(string title, string description, params UIElement[] children)
        => Card(title, description, false, children);
    private static Border Card(string title, string description, bool highlighted, params UIElement[] children)
    {
        string background = highlighted ? "QwdttPrimaryContainerBrush" : "QwdttCardBrush";
        string stroke = highlighted ? "QwdttOutlineBrush" : "QwdttCardStrokeBrush";
        var card = new Border
        {
            Background = (Brush)Application.Current.Resources[background],
            BorderBrush = (Brush)Application.Current.Resources[stroke],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(20, 18, 20, 20)
        };
        var content = new StackPanel { Spacing = 14 };
        if (title.Length > 0)
        {
            var heading = new Grid { ColumnSpacing = 12 };
            heading.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            heading.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
            heading.Children.Add(IconTile(title));
            var titleText = new TextBlock { Text = title, FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(titleText, 1); heading.Children.Add(titleText);
            content.Children.Add(heading);
        }
        if (description.Length > 0)
        {
            var help = Paragraph(description);
            help.FontSize = 13;
            help.Foreground = (Brush)Application.Current.Resources["QwdttTextSecondaryBrush"];
            content.Children.Add(help);
        }
        foreach (var child in children) content.Children.Add(child); card.Child = content; return card;
    }
    private void AddCard(string title, string description, params UIElement[] children) => body.Children.Add(Card(title, description, children));
    private static Grid TwoColumns(FrameworkElement left, FrameworkElement right)
        => left is Button && right is Button ? ActionButtons(left, right) : Columns(left, right, 720);
    private static Grid ActionButtons(FrameworkElement left, FrameworkElement right)
    {
        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 10 };
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto }); grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        left.HorizontalAlignment = right.HorizontalAlignment = HorizontalAlignment.Left;
        grid.Children.Add(left); grid.Children.Add(right);
        void Arrange()
        {
            bool paired = left.Visibility == Visibility.Visible && right.Visibility == Visibility.Visible;
            bool compact = paired && grid.ActualWidth < 560;
            Grid.SetColumn(right, paired && !compact ? 1 : 0); Grid.SetRow(right, compact ? 1 : 0);
            grid.ColumnSpacing = paired && !compact ? 12 : 0; grid.RowSpacing = compact ? 10 : 0;
        }
        grid.SizeChanged += (_, _) => Arrange();
        left.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) => Arrange());
        right.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) => Arrange());
        Arrange();
        return grid;
    }
    private static Grid FormColumns(FrameworkElement left, FrameworkElement right)
        => Columns(left, right, 440);
    private static Grid Columns(FrameworkElement left, FrameworkElement right, double minimumWidth)
    {
        var grid = new Grid { ColumnSpacing = 16, RowSpacing = 12 };
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto }); grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        grid.Children.Add(left); grid.Children.Add(right); Grid.SetColumn(right, 1);
        grid.SizeChanged += (_, e) => { bool compact = e.NewSize.Width < minimumWidth; Grid.SetColumn(right, compact ? 0 : 1); Grid.SetRow(right, compact ? 1 : 0); Grid.SetColumnSpan(left, compact ? 2 : 1); Grid.SetColumnSpan(right, compact ? 2 : 1); };
        return grid;
    }
    private Grid ActionRow(string title, string description, string label, Func<Task> action)
    {
        var copy = new StackPanel { Spacing = 4 }; copy.Children.Add(new TextBlock { Text = title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        var help = Paragraph(description); help.Opacity = .7; copy.Children.Add(help);
        var button = Button(label, action); button.VerticalAlignment = VerticalAlignment.Center; button.HorizontalAlignment = HorizontalAlignment.Right;
        AutomationProperties.SetName(button, title + ": " + label);
        AutomationProperties.SetHelpText(button, description);
        Help(button, description);
        return TwoColumns(copy, button);
    }
    private Button Primary(string label, Func<Task> action, string? description = null)
    {
        var button = Button(label, action, description); button.Style = (Style)Application.Current.Resources["AccentButtonStyle"]; return button;
    }
    private MenuFlyoutItem MenuAction(string label, Func<Task> action)
    {
        var item = new MenuFlyoutItem { Text = label, Icon = OutlineIcon(label) };
        Help(item, HelpText(label));
        item.Click += async (_, _) => await RunAsync(action, label); return item;
    }
    private DropDownButton More(string label, params (string Label, Func<Task> Action)[] actions)
    {
        var menu = new MenuFlyout();
        foreach (var action in actions)
        {
            if (menu.Items.Count > 0 && action.Label.StartsWith("Удалить", StringComparison.Ordinal)) menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(MenuAction(action.Label, action.Action));
        }
        var button = new DropDownButton { Content = label, Flyout = menu };
        Help(button, HelpText(label)); return button;
    }
    private static Expander Details(string title, params UIElement[] children)
    {
        var panel = new StackPanel { Spacing = 12, Margin = new Thickness(0, 8, 0, 0) }; foreach (var child in children) panel.Children.Add(child);
        var expander = new Expander { Header = title, Content = panel, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        expander.Expanding += (_, _) => BringExpandedSectionIntoView(expander);
        Help(expander, HelpText(title.Split(" · ", 2)[0])); return expander;
    }
    private bool HasSharingProgress => uiServiceAvailable && ConnectionPresentation.PreparingSharing(snapshot);

    private void ApplyUiPreferences()
    {
        ApplySidebarMetrics();
        navigation.Resources["NavigationViewItemBackgroundSelected"] = ThemeBrush("QwdttNavSelectedGradientBrush");
        navigation.Resources["NavigationViewItemBackgroundSelectedPointerOver"] = ThemeBrush("QwdttNavSelectedGradientBrush");
        navigation.Resources["NavigationViewItemOnLeftMinHeight"] = appearance.CompactMenu ? 29.5d : 33.3d;
        navigation.Resources["NavigationViewItemOnLeftIconBoxHeight"] = appearance.CompactMenu ? 14.5d : 16.5d;
        var interval = TimeSpan.FromSeconds(appearance.StatsSeconds);
        if (timer.Interval != interval) timer.Interval = interval;
    }

    private void ApplySidebarMetrics()
    {
        double width = SidebarWidth;
        if (Math.Abs(navigation.OpenPaneLength - width) > 0.5)
            navigation.OpenPaneLength = width;
        if (topBarBrandColumn != null) topBarBrandColumn.Width = new GridLength(width);
        if (sidebarCard != null) sidebarCard.Width = Math.Max(120, width - 12);
        if (versionFooterHost != null) versionFooterHost.Width = Math.Max(120, width - 12);
        navigation.Resources["NavigationViewItemOnLeftMinHeight"] = appearance.CompactMenu ? 29.5d : 33.3d;
        navigation.Resources["NavigationViewItemOnLeftIconBoxHeight"] = appearance.CompactMenu ? 14.5d : 16.5d;
    }

    private static PathIcon AnalyticsNavIcon()
    {
        var geometry = new PathGeometry();
        void AddRect(double x, double y, double w, double h)
        {
            var figure = new PathFigure { StartPoint = new Windows.Foundation.Point(x, y), IsClosed = true, IsFilled = true };
            figure.Segments.Add(new LineSegment { Point = new Windows.Foundation.Point(x + w, y) });
            figure.Segments.Add(new LineSegment { Point = new Windows.Foundation.Point(x + w, y + h) });
            figure.Segments.Add(new LineSegment { Point = new Windows.Foundation.Point(x, y + h) });
            geometry.Figures.Add(figure);
        }
        AddRect(1.6, 9.8, 2.9, 7.4);
        AddRect(6.2, 4.6, 2.9, 12.6);
        AddRect(10.8, 7.2, 2.9, 10.0);
        AddRect(0.6, 18.4, 14.8, 1.8);
        return new PathIcon { Data = geometry, Foreground = ThemeBrush("NavigationViewItemIconForeground"), Margin = new Thickness(-4, 0, 0, 0) };
    }

    private void UpdateNavigationWeights(NavigationViewItem? selected)
    {
        foreach (var item in navigation.MenuItems.OfType<NavigationViewItem>())
            SetNavigationWeight(item, ReferenceEquals(item, selected));
    }

    private void SetNavigationWeight(NavigationViewItem item, bool selected)
    {
        item.FontWeight = selected ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
        // Explicit foreground: NavigationViewItem templates do not apply
        // NavigationViewItemIconForeground to the icon glyph on their own.
        var iconBrush = ThemeBrush(selected ? "NavigationViewItemIconForegroundSelected" : "NavigationViewItemIconForeground");
        switch (item.Icon)
        {
            case FontIcon fontIcon: fontIcon.Foreground = iconBrush; break;
            case PathIcon pathIcon: pathIcon.Foreground = iconBrush; break;
        }
        foreach (var child in item.MenuItems.OfType<NavigationViewItem>())
            child.FontWeight = Microsoft.UI.Text.FontWeights.Normal;
    }

    private bool? systemAnimations;
    private void AnimatePage(FrameworkElement page)
    {
        if (!appearance.Animations) { page.Opacity = 1; return; }
        try { systemAnimations ??= new UISettings().AnimationsEnabled; }
        catch { systemAnimations = true; }
        if (systemAnimations == false) { page.Opacity = 1; return; }
        page.Opacity = 0;
        var animation = new DoubleAnimation
        {
            From = 0, To = 1, Duration = new Duration(TimeSpan.FromMilliseconds(190)),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(animation, page);
        Storyboard.SetTargetProperty(animation, "Opacity");
        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        storyboard.Begin();
    }

    internal static Brush ThemeBrush(string key) => (Brush)Application.Current.Resources[key];

    private string SharingProgressCaption => stoppingConnection ? "Останавливаем раздачу VPN…" :
        VpnSharingPolicy.Progress(snapshot?.Sharing);

    private void ShowOperationProgress(bool show)
    {
        bool namedOperation = busy && !connectionRequestInFlight && currentOperation.Length > 0;
        bool sharingOperation = HasSharingProgress && !exitPending && deploymentProgress == null && !namedOperation;

        string caption = deploymentProgress is { } deployment ? deployment.Message : exitPending ? "Останавливаем подключение…" :
            sharingOperation ? SharingProgressCaption :
            stoppingConnection ? "Останавливаем подключение…" :
            namedOperation ? currentOperation.TrimEnd('…', '.') + "…" :
            connectionRequestInFlight ? "Подключаемся…" :
            ConnectionPresentation.InProgress(snapshot?.State) ? ConnectionPresentation.Summary(snapshot) : "";
        operationCaption.Text = caption;
        operationCaption.Visibility = show && caption.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        bool indeterminate = show && deploymentProgress == null;
        if (operationProgress.IsIndeterminate != indeterminate) operationProgress.IsIndeterminate = indeterminate;
        if (show && deploymentProgress is { } stage) { operationProgress.Minimum = 0; operationProgress.Maximum = 100; operationProgress.Value = stage.Percent; }
        var visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (operationProgress.Visibility != visibility) operationProgress.Visibility = visibility;
    }
    private void SetBusyVisual(bool value)
    {
        ShowOperationProgress(!WaitingForUserInput && (value || stoppingConnection || ConnectionPresentation.InProgress(snapshot?.State) || HasSharingProgress));
        contentScroll.IsEnabled = !value;
    }
    private void BuildPingHistoryPage()
    {
        var service = new PingMonitoringService();
        var lastPing = service.GetLatestSuccessful();
        var qualityInfo = ConnectionQualityService.Evaluate(lastPing, 0, snapshot is { } && ConnectionPresentation.CanStopRuntime(snapshot), 0);
        var qualityLabel = new TextBlock
        {
            Text = ConnectionQualityService.QualityLabel(qualityInfo),
            FontSize = 14,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        };
        var qualityValue = new TextBlock
        {
            Text = lastPing.HasValue ? $"{lastPing.Value:0} мс" : "—",
            FontSize = 24,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        };
        if (lastPing.HasValue)
        {
            qualityValue.Foreground = (Brush)Application.Current.Resources[ConnectionQualityService.QualityBrushKey(qualityInfo)];
        }
        var card = new Border
        {
            Background = (Brush)Application.Current.Resources["QwdttPrimarySurfaceBrush"],
            BorderBrush = (Brush)Application.Current.Resources["QwdttOutlineVariantBrush"],
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(20),
            Child = new StackPanel { Spacing = 16, Children = { qualityLabel, qualityValue } }
        };
        AddCard("История Ping", "Последние измерения задержки VPN-соединения к контрольному узлу.", card);
    }
    private void BuildSpeedHistoryPage()
    {
        var samples = networkStats.GetSamples(60);
        var card = new Border
        {
            Background = (Brush)Application.Current.Resources["QwdttPrimarySurfaceBrush"],
            BorderBrush = (Brush)Application.Current.Resources["QwdttOutlineVariantBrush"],
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(20),
            Child = new StackPanel { Spacing = 16, Children = {
                new TextBlock { Text = "Download (пиковая)", FontSize = 14, Foreground = (Brush)Application.Current.Resources["QwdttTextSecondaryBrush"] },
                new TextBlock { Text = samples.Length > 0 ? DataRate.Format((decimal)samples.Max(x => x.DownloadBitsPerSecond)) : "—", FontSize = 24, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
                new TextBlock { Text = "Upload (пиковая)", FontSize = 14, Foreground = (Brush)Application.Current.Resources["QwdttTextSecondaryBrush"] },
                new TextBlock { Text = samples.Length > 0 ? DataRate.Format((decimal)samples.Max(x => x.UploadBitsPerSecond)) : "—", FontSize = 24, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }
            } }
        };
        AddCard("История скорости", "Последние измерения скорости Download/Upload.", card);
    }
    private void BuildTrafficStatsPage()
    {
        var (totalDownloaded, totalUploaded, sessionCount) = trafficStats.GetTotals(30);
        var card = new Border
        {
            Background = (Brush)Application.Current.Resources["QwdttPrimarySurfaceBrush"],
            BorderBrush = (Brush)Application.Current.Resources["QwdttOutlineVariantBrush"],
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(20),
            Child = new StackPanel { Spacing = 16, Children = {
                new TextBlock { Text = "Загружено за 30 дней", FontSize = 14, Foreground = (Brush)Application.Current.Resources["QwdttTextSecondaryBrush"] },
                new TextBlock { Text = DataSize.Format(totalDownloaded), FontSize = 24, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
                new TextBlock { Text = "Отправлено за 30 дней", FontSize = 14, Foreground = (Brush)Application.Current.Resources["QwdttTextSecondaryBrush"] },
                new TextBlock { Text = DataSize.Format(totalUploaded), FontSize = 24, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
                new TextBlock { Text = $"Сессий: {sessionCount}", FontSize = 14, Foreground = (Brush)Application.Current.Resources["QwdttTextSecondaryBrush"] }
            } }
        };
        AddCard("Статистика трафика", "Накопленная статистика за последние 30 дней.", card);
    }
    private void BuildConnectionQualityPage()
    {
        var qualityInfo = snapshot is { } && ConnectionPresentation.CanStopRuntime(snapshot)
            ? ConnectionQualityService.Evaluate(
                pingMonitor.GetLatestSuccessful(),
                0,
                ConnectionPresentation.CanStopRuntime(snapshot),
                0)
            : ConnectionQualityService.QualityLevel.NoConnection;
        var qualityLabel = ConnectionQualityService.QualityLabel(qualityInfo);
        var qualityBrush = (Brush)Application.Current.Resources[ConnectionQualityService.QualityBrushKey(qualityInfo)];
        var card = new Border
        {
            Background = (Brush)Application.Current.Resources["QwdttPrimarySurfaceBrush"],
            BorderBrush = (Brush)Application.Current.Resources["QwdttOutlineVariantBrush"],
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(20),
            Child = new StackPanel { Spacing = 16, Children = {
                new TextBlock { Text = "Качество соединения", FontSize = 14, Foreground = (Brush)Application.Current.Resources["QwdttTextPrimaryBrush"] },
                new TextBlock { Text = qualityLabel, FontSize = 24, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = qualityBrush }
            } }
        };
        AddCard("Качество соединения", "Оценка VPN-соединения на основе измерений.", card);
    }
    private void BuildConnectionHistoryPage()
    {
        var sessions = connectionHistory.GetSessions(30);
        var card = new Border
        {
            Background = (Brush)Application.Current.Resources["QwdttPrimarySurfaceBrush"],
            BorderBrush = (Brush)Application.Current.Resources["QwdttOutlineVariantBrush"],
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(20),
            Child = new StackPanel { Spacing = 12, Children = {
                new TextBlock { Text = "История подключений (30 дней)", FontSize = 14, Foreground = (Brush)Application.Current.Resources["QwdttTextPrimaryBrush"] }
            } }
        };
        if (sessions.Length > 0)
        {
            card.Child = new StackPanel { Spacing = 8, Children = {
                new TextBlock { Text = $"Всего сессий: {sessions.Length}", FontSize = 14, Foreground = (Brush)Application.Current.Resources["QwdttTextSecondaryBrush"] }
            } };
        }
        AddCard("История подключений", "Сессии VPN подключений за последние 30 дней.", card);
    }
}
