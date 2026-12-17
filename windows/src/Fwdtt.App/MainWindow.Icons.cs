using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace Fwdtt.App;

internal sealed partial class MainWindow
{
    // Windows 11 supplies the monoline Fluent font; Windows 10 uses its matching legacy glyphs.
    private static FontIcon OutlineIcon(string label, double size = 19)
    {
        var icon = new FontIcon { Glyph = IconGlyph(label), FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size, IsTextScaleFactorEnabled = false };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        return icon;
    }

    private static string IconGlyph(string label) => label switch
    {
        "Меню" => "\uE700",
        "Соединение" or "Подключение" or "CONNECTION" or "Данные подключения" => "\uE80F",
        "Профили" or "Подключения" or "ПРОФИЛИ" or "Мой профиль" or "Параметры профиля" or "Сохранённые настройки подключений" or "Управление профилем" => "\uE77B",
        "Аналитика" => "\uE9D2",
        "Качество" or "Качество соединения" or "КАЧЕСТВО" => "\uE81D",
        "История" or "ИСТОРИЯ" or "История подключений" or "История пинга" or "История скорости" or "История устройств и трафик" => "\uE81C",
        "Импорт и экспорт" or "Добавить подключение" or "С чего начать" or "Ссылка или файл подключения" or "Передать подключение" => "\uE8B5",
        "Доступ и хеши" => "\uE734",
        "Правила сети" or "Сеть" or "Маршрутизация" or "Правила VPN" or "Правила выбранного профиля" => "\uE8AB",
        "Доверенные сети" => "\uE701",
        "Мой сервер" or "Свой сервер" or "Сервер" or "Настройки сервера" => "\uE968",
        "Клиенты сервера" => "\uE716",
        "SSH-доступ" => "\uE756",
        "Резервные копии" or "Копии на сервере" => "\uE8B7",
        "Установка сервера" or "Установка и обновление" or "Обновления" => "\uE896",
        "Диагностика" or "Мониторинг" or "Состояние подключения" or "Состояние и диагностика" or "Проверки и отчёты" or "Диагностика сервера" => "\uEBE8",
        "Логи" or "ЛОГИ" or "Журнал" or "Журнал подключения" or "Журнал событий" => "\uE8A1",
        "Система" or "Параметры" or "НАСТРОЙКИ" => "\uE713",
        "Доступ" or "Активировать" => "\uE73E",
        "Деактивировать" => "\uE711",
        "Отвязать устройство" => "\uE8EA",
        "Перенос" => "\uE8B5",
        "Переименовать" => "\uE70F",
        "Изменить срок" => "\uE787",
        "Изменить пароль" or "Изменить VK-хеши" => "\uE8D7",
        "Изменить порты" => "\uE968",
        "Квота и скорость" or "Скорость и трафик" or "Замер скорости" or "Сетевой мониторинг" or "Статистика трафика" or "ТРАФИК" => "\uE9D9",
        "Сведения о клиенте" => "\uE946",
        _ when label.StartsWith("Экспортировать") || label.StartsWith("Импортировать") => "\uE8B5",
        "Настройки" or "Оформление" or "Внешний вид" => "\uE713",
        "О приложении" => "\uE946",
        "Дополнительное действие" => "\uEB51",
        "Режим работы" or "Режим выбранного профиля" or "Локальный прокси" or "Подключение к прокси" => "\uE774",
        _ when label.Contains("Удалить") || label.Contains("Очистить") => "\uE74D",
        _ when label.Contains("Копировать") => "\uE8C8",
        _ when label.Contains("Скачать") || label.Contains("Сохранить") => "\uE74E",
        _ when label.Contains("Обновить") || label.Contains("Восстанов") => "\uE72C",
        _ when label.Contains("Провер") => "\uE73E",
        _ => "\uE8A7",
    };

    private static Border IconTile(string label)
    {
        var tile = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(12), Background = (Brush)Application.Current.Resources["QwdttAccentSoftBrush"] };
        var icon = new FontIcon { Glyph = IconGlyph(label), FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 17, IsTextScaleFactorEnabled = false, Foreground = (Brush)Application.Current.Resources["QwdttSecondaryAccentBrush"] };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        tile.Child = icon;
        return tile;
    }
}
