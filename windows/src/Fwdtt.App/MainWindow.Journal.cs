using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Fwdtt.Core;
using Fwdtt.Platform;
using Fwdtt.Protocol;

namespace Fwdtt.App;

public sealed class LogRow
{
    public AppLogEvent Record { get; init; } = new();
    public string Message { get; init; } = "";
    public string TimeText { get; init; } = "";
    public string LevelText { get; init; } = "";
    public string CategoryText { get; init; } = "";
    public string ProfileText { get; init; } = "";
    public string StatusText { get; init; } = "";
    public Brush LevelBrush { get; init; } = new SolidColorBrush();
    public Brush LevelForeground { get; init; } = new SolidColorBrush();
    internal string AsText() =>
        $"{TimeText}  [{LevelText}]  {CategoryText}  {ProfileText}  {Message}" +
        (Record.Code.Length > 0 ? $"  (код: {Record.Code})" : "");
}

internal sealed partial class MainWindow
{
    private readonly ListView logList = new()
    {
        SelectionMode = ListViewSelectionMode.Extended, IsItemClickEnabled = true,
        MinHeight = 260, Height = 430, HorizontalContentAlignment = HorizontalAlignment.Stretch
    };
    private readonly ComboBox logLevelFilter = new() { Header = "Уровень", MinWidth = 140 };
    private readonly ComboBox logCategoryFilter = new() { Header = "Категория", MinWidth = 190 };
    private readonly ComboBox logProfileFilter = new() { Header = "Профиль", MinWidth = 170 };
    private readonly ComboBox logPeriodFilter = new() { Header = "Период", MinWidth = 150 };
    private readonly TextBox logSearch = new() { Header = "Поиск по тексту", PlaceholderText = "Текст, код или профиль", MinWidth = 240 };
    private readonly ToggleSwitch logAutoScroll = new() { Header = "Автопрокрутка", IsOn = true, OnContent = "Вкл", OffContent = "Пауза" };
    private readonly TextBlock logSummary = Paragraph("");
    private readonly TextBlock logDetail = Selectable("");
    private readonly TextBlock logPersistenceHint = Paragraph("");
    private Button? logCopySelected;
    private bool logRefreshQueued;
    private bool logFiltersReady;

    private void BuildLogsPage()
    {
        if (!logFiltersReady)
        {
            logFiltersReady = true;
            logLevelFilter.ItemsSource = new[] { "Все уровни", "INFO", "SUCCESS", "WARNING", "ERROR", "DEBUG" };
            logLevelFilter.SelectedIndex = 0;
            logCategoryFilter.ItemsSource = new[] { "Все категории" }.Concat(LogCategories.All).ToArray();
            logCategoryFilter.SelectedIndex = 0;
            logPeriodFilter.ItemsSource = new[] { "Всё время", "Последний час", "24 часа", "7 дней" };
            logPeriodFilter.SelectedIndex = 0;
            RefreshLogProfileFilter();
            foreach (var filter in new[] { logLevelFilter, logCategoryFilter, logProfileFilter, logPeriodFilter })
                filter.SelectionChanged += (_, _) => RequestLogsRefresh();
            logSearch.TextChanged += (_, _) => RequestLogsRefresh();
            logAutoScroll.Toggled += (_, _) => { if (logAutoScroll.IsOn) RequestLogsRefresh(); };
            logList.SelectionChanged += (_, _) => UpdateLogDetail();
            logList.ItemClick += (_, e) => { if (e.ClickedItem is LogRow row) ShowLogDetail(row); };
            logList.ItemTemplate = BuildLogTemplate();
            Help(logList, "Выберите одно или несколько событий. Двойной выбор и кнопка «Копировать запись» открывают подробности.");
            Help(logAutoScroll, "Прокручивать список к новым событиям. Отключите, чтобы читать историю без смещения.");
        }
        RefreshLogProfileFilter();

        var firstRow = new StackPanel { Spacing = 12 };
        firstRow.Children.Add(Columns(logLevelFilter, logCategoryFilter, 520));
        firstRow.Children.Add(Columns(logProfileFilter, logPeriodFilter, 520));
        var reset = Button("Сбросить фильтры", () => { ResetLogFilters(); return Task.CompletedTask; });
        var searchRow = new Grid { ColumnSpacing = 12 };
        searchRow.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        searchRow.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        searchRow.Children.Add(logSearch); Grid.SetColumn(reset, 1); reset.VerticalAlignment = VerticalAlignment.Bottom; searchRow.Children.Add(reset);
        firstRow.Children.Add(searchRow);
        firstRow.Children.Add(logAutoScroll);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(Button("Обновить", () => { RefreshLogs(); return Task.CompletedTask; }));
        logCopySelected = Button("Копировать выбранные", CopySelectedLogsAsync);
        actions.Children.Add(logCopySelected);
        actions.Children.Add(Button("Экспорт TXT", () => ExportLogsAsync(false)));
        actions.Children.Add(Button("Экспорт JSON", () => ExportLogsAsync(true)));
        actions.Children.Add(Button("Очистить", ClearLogsAsync));
        firstRow.Children.Add(actions);
        firstRow.Children.Add(logSummary);

        AddCard("Фильтры журнала", "Уровни, категории, профили и период применяются к сохранённым событиям. Секреты в журнал не записываются.", firstRow);

        var listPanel = new StackPanel { Spacing = 10 };
        listPanel.Children.Add(logList);
        logPersistenceHint.FontSize = 11;
        logPersistenceHint.Foreground = (Brush)Application.Current.Resources["QwdttTextSecondaryBrush"];
        listPanel.Children.Add(logPersistenceHint);
        AddCard("События", "Все записи хранятся между перезапусками. Файл ротируется, поэтому размер журнала ограничен.", listPanel);
        AddCard("Подробности", "Выберите событие в списке, чтобы увидеть полный текст, категорию и код операции.",
            logDetail, Button("Копировать запись", CopyCurrentLogAsync));
        RefreshLogs();
    }

    private void RefreshLogProfileFilter()
    {
        int selected = logProfileFilter.SelectedIndex;
        var items = new List<string> { "Все профили", "Общие события" };
        for (int slot = 0; slot < profiles.Profiles.Count; slot++) items.Add($"{slot + 1} · {profiles.Profiles[slot].DisplayName}");
        logProfileFilter.ItemsSource = items;
        logProfileFilter.SelectedIndex = Math.Clamp(selected, 0, items.Count - 1);
    }

    private void ResetLogFilters()
    {
        logLevelFilter.SelectedIndex = 0;
        logCategoryFilter.SelectedIndex = 0;
        logProfileFilter.SelectedIndex = 0;
        logPeriodFilter.SelectedIndex = 0;
        logSearch.Text = "";
        RefreshLogs();
    }

    private void RequestLogsRefresh()
    {
        if (logRefreshQueued || closing) return;
        logRefreshQueued = true;
        DispatcherQueue.TryEnqueue(() => { logRefreshQueued = false; if (!closing) RefreshLogs(); });
    }

    private void RefreshLogs()
    {
        CaptureJournal();
        if (currentSection != "Логи") return;
        string level = logLevelFilter.SelectedIndex switch { 1 => "info", 2 => "success", 3 => "warning", 4 => "error", 5 => "debug", _ => "" };
        string category = logCategoryFilter.SelectedIndex > 0 ? LogCategories.All[logCategoryFilter.SelectedIndex - 1] : "";
        int? profile = logProfileFilter.SelectedIndex switch { 0 => null, 1 => -1, int index when index >= 2 => index - 2, _ => null };
        long cutoff = logPeriodFilter.SelectedIndex switch
        {
            1 => DateTimeOffset.UtcNow.AddHours(-1).ToUnixTimeMilliseconds(),
            2 => DateTimeOffset.UtcNow.AddHours(-24).ToUnixTimeMilliseconds(),
            3 => DateTimeOffset.UtcNow.AddDays(-7).ToUnixTimeMilliseconds(),
            _ => 0
        };
        string query = logSearch.Text.Trim();
        var rows = AppLogStore.Instance.Snapshot()
            .Where(x => level.Length == 0 || string.Equals(x.Level, level, StringComparison.OrdinalIgnoreCase))
            .Where(x => category.Length == 0 || x.Category == category)
            .Where(x => profile == null || x.Slot == (profile == -1 ? null : profile))
            .Where(x => x.Timestamp >= cutoff)
            .Where(x => query.Length == 0 || x.Message.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                x.Code.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                ProfileLabel(x.Slot).Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.Timestamp)
            .Select(CreateLogRow)
            .ToList();
        logList.ItemsSource = rows;
        logSummary.Text = rows.Count == 0 ? "Нет событий для выбранных фильтров." :
            $"Событий: {rows.Count} · ошибок: {rows.Count(x => x.Record.Level == "error")} · предупреждений: {rows.Count(x => x.Record.Level == "warning")}";
        logPersistenceHint.Text = $"Файл: {AppLogStore.Instance.CurrentFile} · хранение до {appearance.LogRetentionDays} дней · ротация включена";
        if (logAutoScroll.IsOn && rows.Count > 0)
            DispatcherQueue.TryEnqueue(() => { if (currentSection == "Логи") logList.ScrollIntoView(rows[^1]); });
        UpdateLogDetail();
    }

    private static string ProfileLabel(int? slot) => slot is int value and >= 0 ? $"Профиль {value + 1}" : "Общие";
    private string ProfileLabelFor(int? slot) => slot is int value && value < profiles.Profiles.Count ? profiles.Profiles[value].DisplayName : "Общие";

    private LogRow CreateLogRow(AppLogEvent entry)
    {
        string brushKey = entry.Level switch
        {
            "success" => "QwdttSuccessSoftBrush",
            "warning" => "QwdttWarningSoftBrush",
            "error" => "QwdttErrorSoftBrush",
            _ => "QwdttAppSurfaceVariantBrush"
        };
        string foregroundKey = entry.Level switch
        {
            "success" => "QwdttSuccessBrush",
            "warning" => "QwdttWarningBrush",
            "error" => "QwdttErrorBrush",
            _ => "QwdttTextSecondaryBrush"
        };
        return new LogRow
        {
            Record = entry,
            Message = entry.Message,
            TimeText = DateTimeOffset.FromUnixTimeMilliseconds(entry.Timestamp).ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture),
            LevelText = LogCategories.Label(entry.Level),
            CategoryText = entry.Category,
            ProfileText = ProfileLabelFor(entry.Slot),
            StatusText = LogCategories.Status(entry.Level),
            LevelBrush = (Brush)Application.Current.Resources[brushKey],
            LevelForeground = (Brush)Application.Current.Resources[foregroundKey]
        };
    }

    private static DataTemplate BuildLogTemplate() => (DataTemplate)XamlReader.Load("""
        <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
          <Grid Padding="8,7" ColumnSpacing="10">
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width="Auto"/>
              <ColumnDefinition Width="*"/>
            </Grid.ColumnDefinitions>
            <Border Background="{Binding LevelBrush}" CornerRadius="2" Padding="7,3" VerticalAlignment="Top" MinWidth="66">
              <TextBlock Text="{Binding LevelText}" FontSize="10" FontWeight="SemiBold" HorizontalAlignment="Center" Foreground="{Binding LevelForeground}"/>
            </Border>
            <StackPanel Grid.Column="1" Spacing="3">
              <TextBlock Text="{Binding Message}" TextWrapping="Wrap" IsTextSelectionEnabled="True"/>
              <StackPanel Orientation="Horizontal" Spacing="10">
                <TextBlock Text="{Binding TimeText}" FontSize="11" Opacity="0.6"/>
                <TextBlock Text="{Binding CategoryText}" FontSize="11" Foreground="{ThemeResource QwdttPrimaryBrush}"/>
                <TextBlock Text="{Binding ProfileText}" FontSize="11" Opacity="0.6"/>
                <TextBlock Text="{Binding StatusText}" FontSize="11" Opacity="0.6"/>
              </StackPanel>
            </StackPanel>
          </Grid>
        </DataTemplate>
        """);

    private LogRow? CurrentLog => logList.SelectedItem as LogRow;

    private void UpdateLogDetail()
    {
        if (logCopySelected != null) logCopySelected.IsEnabled = logList.SelectedItems.Count > 0;
        if (CurrentLog is { } row) ShowLogDetail(row);
        else if (logList.SelectedItems.Count > 1) logDetail.Text = $"Выбрано событий: {logList.SelectedItems.Count}. Используйте «Копировать выбранные».";
        else logDetail.Text = "Событие не выбрано.";
    }

    private void ShowLogDetail(LogRow row)
    {
        var e = row.Record;
        logDetail.Text = $"Время: {row.TimeText}\nУровень: {row.LevelText} · {row.StatusText}\nКатегория: {row.CategoryText}\nПрофиль: {row.ProfileText}" +
            (e.Code.Length > 0 ? $"\nКод: {e.Code}" : "") + $"\n\n{e.Message}";
    }

    private async Task CopySelectedLogsAsync()
    {
        var rows = logList.SelectedItems.OfType<LogRow>().ToArray();
        if (rows.Length == 0) { ShowSuccess("Сначала выберите события в журнале."); return; }
        CopyText(string.Join(Environment.NewLine, rows.Select(x => x.AsText())));
        ShowSuccess(rows.Length == 1 ? "Событие скопировано." : $"Скопировано событий: {rows.Length}.");
        await Task.CompletedTask;
    }

    private async Task CopyCurrentLogAsync()
    {
        if (CurrentLog is not { } row) { ShowSuccess("Сначала выберите событие в журнале."); return; }
        CopyText(row.AsText());
        ShowSuccess("Событие скопировано.");
        await Task.CompletedTask;
    }

    private static void CopyText(string value)
    {
        var package = new DataPackage();
        package.SetText(value);
        Clipboard.SetContent(package);
    }

    private async Task ExportLogsAsync(bool json)
    {
        var rows = (logList.ItemsSource as IEnumerable<LogRow> ?? []).Select(x => x.Record).ToArray();
        if (rows.Length == 0) { ShowSuccess("Нет событий для экспорта."); return; }
        string text = json
            ? JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping })
            : "FWDTT · журнал событий\n" + string.Join(Environment.NewLine, rows.Select((x, i) =>
                $"{i + 1}. {DateTimeOffset.FromUnixTimeMilliseconds(x.Timestamp).ToLocalTime():dd.MM.yyyy HH:mm:ss} [{LogCategories.Label(x.Level)}] [{x.Category}] [{ProfileLabel(x.Slot)}] {x.Message}" +
                (x.Code.Length > 0 ? $" (код: {x.Code})" : "")));
        var picker = SavePicker("Logs", "FWDTT-logs-" + DateTimeOffset.Now.ToString("yyyyMMdd-HHmm"));
        picker.FileTypeChoices.Add(json ? "JSON" : "Текстовый журнал", new List<string> { json ? ".json" : ".txt" });
        var file = await WithFilePickerAsync(async () => await picker.PickSaveFileAsync());
        if (file == null) return;
        await LocalDocuments.WriteAsync(file.Path, text, overwrite: true);
        ShowSuccess(json ? "Журнал экспортирован в JSON." : "Журнал экспортирован в TXT.");
    }

    private async Task ClearLogsAsync()
    {
        if (!await ConfirmAsync("Очистить логи?", "Все сохранённые события будут удалены с этого компьютера. Действие нельзя отменить.", "Очистить")) return;
        AppLogStore.Instance.Clear();
        RefreshLogs();
        ShowSuccess("Журнал очищен.");
    }

    private void CaptureJournal()
    {
        if (snapshot != null)
        {
            journalHistory.Observe(snapshot.InstanceId, snapshot.Logs);
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            foreach (var item in snapshot.Logs)
            {
                long timestamp = item.Timestamp > 0 ? item.Timestamp : now;
                AppLogStore.Instance.Append(timestamp, item.Level, LogCategories.For(item.Code, item.Message), item.Slot, item.Message, item.Code,
                    source: $"svc|{snapshot.InstanceId}|{item.Sequence}|{timestamp}|{item.Level}|{item.Slot}");
            }
        }
        string source = FailureLog.Read();
        if (source == lastFailureSource) return;
        lastFailureSource = source;
        var saved = SavedFailureHistory.Read(source);
        technicalFailures = saved.Technical;
        journalHistory.Observe(savedJournalInstance, saved.Operations.Select(x => journalActionDetails.GetValueOrDefault(x.Sequence, x)));
        foreach (var item in saved.Operations)
        {
            long timestamp = item.Timestamp > 0 ? item.Timestamp : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            AppLogStore.Instance.Append(timestamp, item.Level, LogCategories.For(item.Code, item.Message), item.Slot, item.Message, item.Code,
                source: $"saved|{item.Sequence}|{timestamp}|{item.Level}|{item.Slot}");
        }
    }

    private string JournalExport(bool includeFailures = true, int? connectionSlot = null)
    {
        CaptureJournal();
        var entries = AppLogStore.Instance.Snapshot();
        if (connectionSlot is int slot) entries = entries.Where(x => x.Slot == null || x.Slot == slot).ToArray();
        string events = string.Join(Environment.NewLine, entries.Select(x =>
            $"{DateTimeOffset.FromUnixTimeMilliseconds(x.Timestamp).ToLocalTime():dd.MM.yyyy HH:mm:ss} [{LogCategories.Label(x.Level)}] [{x.Category}] [{ProfileLabel(x.Slot)}] " +
            (x.Code.Length > 0 ? $"[{x.Code}] " : "") + x.Message));
        string failures = includeFailures && connectionSlot == null ? SupportDiagnostics.SafeFailureLog(FailureLog.Read()) : "";
        return "Журнал FWDTT для Windows " + ApplicationVersion + Environment.NewLine +
            "Сохранено: " + DateTimeOffset.Now.ToString("dd.MM.yyyy HH:mm:ss zzz") + Environment.NewLine + Environment.NewLine + events +
            (failures.Length > 0 ? Environment.NewLine + Environment.NewLine + "Технические записи диагностики:" + Environment.NewLine + failures : "");
    }

    private async Task ObserveActionAsync(Func<Task> action)
    {
        int slot = profiles.SelectedSlot; string section = currentSection, caption = currentOperation;
        var profile = profiles.Profiles[slot];
        try { await action(); }
        catch (Exception error)
        {
            string level = error switch {
                OperationCanceledException => "info", ProfileEditException or FormatException or RemoteRequestException or LocalServiceAccessException => "warning",
                Fwdtt.Admin.AdminException e when e.Code == "cancelled" => "info",
                Fwdtt.Admin.AdminException e when e.RequiresAccessReview => "warning", _ => "error"
            };
            string message = error switch {
                OperationCanceledException => "Действие отменено.", ProfileEditException or Fwdtt.Admin.AdminException or RemoteRequestException or LocalServiceAccessException => error.Message,
                FormatException => "Файл, ссылка или пароль файла не подходят. Проверьте данные.",
                _ => LocalOperationFailure.Message(error)
            };
            message = ManagedProfiles.Redaction(profile).Clean(message);
            if (profile.Server is { } server) message = new Redactor([server.Password, server.MainPassword, server.PrivateKey, server.Passphrase]).Clean(message);
            string code = error switch {
                OperationCanceledException => "cancelled",
                LocalServiceAccessException e => e.Code,
                Fwdtt.Admin.AdminException e => FailureDiagnostics.KnownCode(e.Code) ? e.Code : "server_action",
                ProfileConflictException => "profile_conflict",
                ProfileEditException e when FailureDiagnostics.KnownCode(e.Code) => e.Code,
                ProfileEditException => "profile_validation",
                RemoteRequestException => "service_request", FormatException => "invalid_document", _ => LocalOperationFailure.Code(error)
            };
            if (error is ProfileEditException profileError && profileError.Code.Length > 0)
            {
                string field = ProfileEdits.FieldName(profileError.Code);
                string recommendation = ProfileEdits.FailureReason(profileError.Code) ?? "Исправьте значение отмеченного поля и повторите действие.";
                message = message + "\nПроблемное поле: " + field + "\nЭтап операции: " + section + " · " + caption + "\nРекомендация: " + recommendation;
            }
            RecordActionFailure(error, JournalOperation.Capture(caption, section, slot, level), code, message);
            throw;
        }
    }

    private void RecordActionFailure(Exception error, JournalOperation operation, string code, string message)
    {
        long sequence = Fwdtt.Platform.FailureLog.Record(error, FailureArea.Operation, code, operation);
        var entry = new LogEntry(sequence, operation.Level, operation.Describe(message), 1, operation.Slot,
            new DateTimeOffset(sequence, TimeSpan.Zero).ToUnixTimeMilliseconds()) { Code = code };
        journalActionDetails[sequence] = entry;
        foreach (long old in journalActionDetails.Keys.OrderDescending().Skip(400).ToArray()) journalActionDetails.Remove(old);
        journalHistory.Observe(savedJournalInstance, [entry]);
        AppLogStore.Instance.Append(entry.Timestamp, operation.Level, LogCategories.For(code, entry.Message), operation.Slot, entry.Message, code,
            source: $"action|{entry.Timestamp}|{operation.Level}|{operation.Slot}|{code}");
    }

    private void RecordJournalSuccess(string message, bool general = false)
    {
        var now = DateTimeOffset.UtcNow;
        int? slot = general ? null : profiles.SelectedSlot;
        string category = LogCategories.For("", message);
        journalHistory.AddAction(slot, "success", message);
        AppLogStore.Instance.Append(now.ToUnixTimeMilliseconds(), "success", category, slot, message,
            source: $"success|{now.Ticks}|{slot}|{category}");
        if (currentSection == "Логи") RequestLogsRefresh();
    }

    private readonly JournalHistory journalHistory = new();
    private static readonly Guid savedJournalInstance = new("c19d3509-cd67-4528-a533-7d3bca41a8e0");
    private readonly Dictionary<long, LogEntry> journalActionDetails = [];
    private string lastFailureSource = "";
    private string technicalFailures = "";
}
