using Microsoft.Windows.Storage.Pickers;
using Fwdtt.Admin;
using Fwdtt.Core;

namespace Fwdtt.App;

internal sealed partial class MainWindow
{
    private async Task ShowClientHistoryAsync()
    {
        var target = ServerTarget();
        var selected = SelectedServerClient();
        var result = await ServerCallAsync(target, AdminOperation.Client("details", selected.Password));
        await ClientDialog("История устройств и трафик", ClientHistoryInformation(result.Client!, target)).ShowAsync();
    }

    private async Task ExportClientStateAsync()
    {
        var target = ServerTarget();
        var selected = SelectedServerClient();
        if (!await ConfirmAsync("Экспортировать статистику и историю?", "Файл JSON содержит пароль клиента и сведения об устройствах. Он не зашифрован.", "Выбрать файл")) return;
        var picker = SavePicker("ClientHistory", "FWDTT-client-state");
        picker.FileTypeChoices.Add("Состояние клиента FWDTT", new List<string> { ".json" });
        var file = await WithFilePickerAsync(async () => await picker.PickSaveFileAsync());
        if (file == null) return;
        var result = await ServerCallAsync(target, AdminOperation.Client("export-client-state", selected.Password));
        await LocalDocuments.WriteAsync(file.Path, result.ClientState!.Json, overwrite: true);
        ShowSuccess("Статистика и история клиента сохранены.");
    }

    private async Task ImportClientStateAsync()
    {
        var target = ServerTarget();
        var selected = SelectedServerClient();
        var picker = OpenPicker("ClientHistory");
        picker.FileTypeFilter.Add(".json");
        var file = await WithFilePickerAsync(async () => await picker.PickSingleFileAsync());
        if (file == null) return;
        var state = AdminClientState.Parse(await LocalDocuments.ReadAsync(file.Path));
        if (state.Password != selected.Password)
            throw new ProfileEditException("Выбранный клиент имеет другой пароль. Сначала импортируйте соответствующую запись .wdtt.");
        var operation = AdminOperation.ImportClientState(state);
        operation.ValidateRequestSize(target.MainPassword);
        if (!await ConfirmAsync("Перенести статистику и историю?", $"Сервер: {target.Host}:{target.Port}\nПринято: {DataSize.Format(state.DownBytes)}; отправлено: {DataSize.Format(state.UpBytes)}; событий: {state.HistoryCount}.", "Импортировать")) return;
        await AfterServerMutationAsync(await ServerCallAsync(target, operation), target);
    }
}
