using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Fwdtt.Core;
using Fwdtt.Protocol;

namespace Fwdtt.App;

internal sealed partial class MainWindow
{
    private Button? headerStatus;
    private Border? headerEditBadge;
    private readonly TextBlock headerStatusText = new()
    {
        FontSize = 11.5, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        TextWrapping = TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center
    };
    private readonly Ellipse headerStatusDot = new() { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center };
    private string? headerStatusHelp;
    private string? headerProfileHelp;
    private Border? headerProfilePill;
    private StackPanel? headerUserPanel;
    private TextBlock? headerUserLabel;
    private ColumnDefinition? topBarBrandColumn;

    private FrameworkElement BuildTopBarBrand()
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10,
            Padding = new Thickness(23, 0, 0, 0), Margin = new Thickness(0, 7, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        row.Children.Add(BrandShield(22, 27));
        row.Children.Add(new TextBlock
        {
            Text = "FWDTT", FontSize = 14.6, FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            CharacterSpacing = 20, Foreground = ThemeBrush("QwdttTextPrimaryBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });
        AutomationProperties.SetAccessibilityView(row, AccessibilityView.Raw);
        return row;
    }

    private FrameworkElement BuildTopBar()
    {
        var shell = new Border { Background = ThemeBrush("QwdttTopBarBrush") };
        var host = new Grid { Height = 58 };
        titleBarDragRegion = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        AutomationProperties.SetAccessibilityView(titleBarDragRegion, AccessibilityView.Raw);
        host.Children.Add(titleBarDragRegion);

        var layout = new Grid();
        topBarBrandColumn = new ColumnDefinition { Width = new GridLength(SidebarWidth) };
        layout.ColumnDefinitions.Add(topBarBrandColumn);
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        layout.Children.Add(BuildTopBarBrand());

        var panel = new Grid
        {
            ColumnSpacing = 3, Padding = new Thickness(0, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // pane toggle (narrow fallback)
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // profile
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // service status
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // unsaved edits
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // user
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // caption buttons

        var paneToggle = paneToggleButton = new Button
        {
            Content = OutlineIcon("Меню", 15), Width = 32, Height = 32, Padding = new Thickness(0),
            Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0)
        };
        AutomationProperties.SetName(paneToggle, "Открыть или закрыть меню");
        Help(paneToggle, "Открыть или закрыть меню разделов приложения.");
        paneToggle.Click += (_, _) => navigation.IsPaneOpen = !navigation.IsPaneOpen;
        panel.Children.Add(paneToggle);

        // Profile selector: dark rounded field with the native profile picker.
        headerProfilePill = new Border
        {
            Background = ThemeBrush("QwdttTopFieldBrush"),
            BorderBrush = ThemeBrush("QwdttTopFieldStrokeBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Height = 28, Width = 126, Margin = new Thickness(0, 3.4, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        slots.Header = null;
        slots.MinWidth = 0;
        var transparentGlyph = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        foreach (var key in new[]
        {
            "ComboBoxDropDownGlyphForeground", "ComboBoxDropDownGlyphForegroundDisabled",
            "ComboBoxDropDownGlyphForegroundFocused", "ComboBoxDropDownGlyphForegroundFocusedPressed",
            "ComboBoxEditableDropDownGlyphForeground"
        }) slots.Resources[key] = transparentGlyph;
        slots.MaxWidth = 122;
        slots.Height = 26;
        slots.FontSize = 10.2;
        slots.FontWeight = Microsoft.UI.Text.FontWeights.Medium;
        slots.Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 253, 255));
        slots.Background = transparentGlyph;
        slots.BorderThickness = new Thickness(0);
        slots.CornerRadius = new CornerRadius(8);
        slots.Padding = new Thickness(8, 2, 22, 2);
        slots.VerticalAlignment = VerticalAlignment.Center;
        slots.HorizontalAlignment = HorizontalAlignment.Stretch;
        Help(slots, "Выбор профиля подключения.");
        var headerPillContent = new Grid();
        headerPillContent.Children.Add(slots);
        headerPillContent.Children.Add(new FontIcon
        {
            Glyph = "\uE70D", FontSize = 12.5, IsTextScaleFactorEnabled = false,
            Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xC8, 0xC3, 0xDC)),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 9.5, 0), IsHitTestVisible = false
        });
        headerProfilePill.Child = headerPillContent;
        Grid.SetColumn(headerProfilePill, 1);
        panel.Children.Add(headerProfilePill);

        var statusDotHost = new Grid { Width = 9.5, Height = 9.5, VerticalAlignment = VerticalAlignment.Center };
        statusDotHost.Children.Add(headerStatusDot);
        statusDotHost.Children.Add(new Ellipse
        {
            Width = 4, Height = 4, Fill = ThemeBrush("QwdttTopBarBrush"),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        });
        var statusState = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        headerStatusText.FontSize = 9.5;
        headerStatusText.FontWeight = Microsoft.UI.Text.FontWeights.Medium;
        headerStatusDot.Width = 9.5; headerStatusDot.Height = 9.5;
        headerStatusDot.Fill = ThemeBrush("QwdttSuccessBrush");
        statusState.Children.Add(statusDotHost);
        statusState.Children.Add(headerStatusText);
        headerStatus = new Button
        {
            Content = statusState, Padding = new Thickness(2, 4, 2, 4), MinHeight = 0, CornerRadius = new CornerRadius(8),
            Margin = new Thickness(19, 4, 0, 0),
            BorderThickness = new Thickness(0), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetLiveSetting(headerStatus, AutomationLiveSetting.Polite);
        headerStatus.Click += async (_, _) =>
        {
            NavigateTo("Подключение");
            await RevealTargetAsync(vpnSharingStatus?.Visibility == Visibility.Visible ? vpnSharingStatus :
                proxySharingCard?.Visibility == Visibility.Visible ? proxySharingCard :
                connectionHero?.Visibility == Visibility.Visible ? connectionHero : gettingStarted);
        };
        Grid.SetColumn(headerStatus, 2);
        panel.Children.Add(headerStatus);

        headerEditBadge = new Border
        {
            Background = ThemeBrush("QwdttWarningSoftBrush"), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 4, 8, 4), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center
        };
        var edits = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        edits.Children.Add(OutlineIcon("Переименовать", 11));
        editState.FontSize = 11;
        editState.VerticalAlignment = VerticalAlignment.Center;
        edits.Children.Add(editState);
        headerEditBadge.Child = edits;
        Help(headerEditBadge, "Параметры профиля изменены. Сохранить: Ctrl+S.");
        Grid.SetColumn(headerEditBadge, 4);
        panel.Children.Add(headerEditBadge);

        // Account block: violet avatar + local Windows user name, no pill chrome.
        var userBlock = new Border
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0), Padding = new Thickness(0),
            Margin = new Thickness(0, 2, 11, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        headerUserPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5.5, VerticalAlignment = VerticalAlignment.Center };
        var userAvatar = new Border
        {
            Width = 20, Height = 20, CornerRadius = new CornerRadius(10),
            Background = ThemeBrush("QwdttAccentGradientBrush"),
            Child = new FontIcon
            {
                Glyph = "\uE77B", FontSize = 9.5, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                IsTextScaleFactorEnabled = false
            }
        };
        AutomationProperties.SetAccessibilityView(userAvatar, AccessibilityView.Raw);
        headerUserPanel.Children.Add(userAvatar);
        headerUserLabel = new TextBlock
        {
            Text = "Пользователь", FontSize = 9.5, FontWeight = Microsoft.UI.Text.FontWeights.Medium,
            Foreground = ThemeBrush("QwdttTextPrimaryBrush"), VerticalAlignment = VerticalAlignment.Center
        };
        headerUserPanel.Children.Add(headerUserLabel);
        userBlock.Child = headerUserPanel;
        Help(userBlock, "Локальный пользователь Windows: " + Environment.UserName);
        Grid.SetColumn(userBlock, 5);
        panel.Children.Add(userBlock);

        // Собственные кнопки управления окном на правом краю верхней панели
        // (нативные скрыты через TitleBarHeightOption.Collapsed).
        var captions = BuildCaptionButtons();
        Grid.SetColumn(captions, 6);
        panel.Children.Add(captions);

        Grid.SetColumn(panel, 1);
        layout.Children.Add(panel);

        host.SizeChanged += (_, e) =>
        {
            if (headerUserLabel != null) headerUserLabel.Visibility = e.NewSize.Width < 640 ? Visibility.Collapsed : Visibility.Visible;
            if (headerUserPanel != null) headerUserPanel.Visibility = e.NewSize.Width < 560 ? Visibility.Collapsed : Visibility.Visible;
            if (headerEditBadge != null && dirty) headerEditBadge.Visibility = e.NewSize.Width < 700 ? Visibility.Collapsed : Visibility.Visible;
        };
        shell.Child = host;
        host.Children.Add(layout);
        RefreshConnectionHeader();
        return shell;
    }

    private FrameworkElement BuildConnectionHeader()
    {
        var outer = new StackPanel();
        operationCaption.FontSize = 11;
        operationCaption.Foreground = ThemeBrush("QwdttTextSecondaryBrush");
        operationCaption.Margin = new Thickness(18, 4, 18, 2);
        outer.Children.Add(operationCaption);
        outer.Children.Add(operationProgress);
        return outer;
    }

    private void RefreshConnectionHeader()
    {
        if (headerStatus == null) return;
        string label;
        string colorKey;
        string help;
        if (!uiServiceAvailable)
        {
            label = LocalServiceAccess.Title(serviceAccessCode);
            colorKey = "QwdttErrorBrush";
            help = LocalServiceAccess.Message(serviceAccessCode);
        }
        else if (connectionRequestInFlight)
        {
            label = "Подключение…";
            colorKey = "QwdttSecondaryAccentBrush";
            help = "Идёт подключение выбранного профиля. Открыть подробности.";
        }
        else if (stoppingConnection || exitPending)
        {
            label = "Отключение…";
            colorKey = "QwdttSecondaryAccentBrush";
            help = "Останавливаем текущее подключение.";
        }
        else
        {
            label = "Служба активна";
            colorKey = "QwdttSuccessBrush";
            bool ownSlot = snapshot?.Slot is { } slot && slot >= 0 && slot < profiles.Profiles.Count && ConnectionPresentation.CanStopRuntime(snapshot);
            help = ownSlot
                ? $"Служба активна. Подключение «{profiles.Profiles[snapshot!.Slot!.Value].DisplayName}». Открыть подробности."
                : "Служба FWDTT активна. Открыть состояние и параметры подключения.";
        }
        if (headerStatusText.Text != label)
        {
            headerStatusText.Text = label;
            AutomationProperties.SetName(headerStatus, label + ". Открыть подключение");
        }
        headerStatusDot.Fill = ThemeBrush(colorKey);
        if (headerStatusHelp != help) { headerStatusHelp = help; Help(headerStatus, help); }
        string profileHelp = $"Профиль «{profiles.Profiles[profiles.SelectedSlot].DisplayName}». При активном соединении выбор заполненного профиля переключает подключение.";
        if (headerProfileHelp != profileHelp) { headerProfileHelp = profileHelp; Help(slots, profileHelp); }
        if (headerEditBadge != null) headerEditBadge.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
    }
}
