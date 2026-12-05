using Avalonia.Controls;
using Avalonia.Platform.Storage;
using PS5NorModifier.App.Views;

namespace PS5NorModifier.App.Services;

public interface IDialogService
{
    Task<string?> OpenFileAsync(string title, string? startFolder = null);
    Task<string?> SaveFileAsync(string title, string suggestedName);
    Task<string?> PickFolderAsync(string title);
    Task ShowAsync(string title, string message);
    Task<bool> ConfirmAsync(string title, string message);
    Task CopyToClipboardAsync(string text);
    void OpenFolder(string path);
    void OpenUrl(string url);
}

public sealed class DialogService(Window owner) : IDialogService
{
    private static readonly FilePickerFileType BinFiles = new("PS5 NOR dumps (*.bin)") { Patterns = ["*.bin", "*.BIN"] };

    public async Task<string?> OpenFileAsync(string title, string? startFolder = null)
    {
        var options = new FilePickerOpenOptions { Title = title, FileTypeFilter = [BinFiles, FilePickerFileTypes.All] };
        if (startFolder is not null)
            options.SuggestedStartLocation = await owner.StorageProvider.TryGetFolderFromPathAsync(startFolder);
        var files = await owner.StorageProvider.OpenFilePickerAsync(options);
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> SaveFileAsync(string title, string suggestedName)
    {
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = "bin",
            FileTypeChoices = [BinFiles],
            ShowOverwritePrompt = true,
        });
        return file?.TryGetLocalPath();
    }

    public async Task<string?> PickFolderAsync(string title)
    {
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public Task ShowAsync(string title, string message) => MessageDialog.Show(owner, title, message, confirm: false);

    public Task<bool> ConfirmAsync(string title, string message) => MessageDialog.Show(owner, title, message, confirm: true);

    public async Task CopyToClipboardAsync(string text)
    {
        if (owner.Clipboard is { } cb) await cb.SetTextAsync(text);
    }

    public void OpenFolder(string path) => Launch(path);

    public void OpenUrl(string url) => Launch(url);

    private static void Launch(string target)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true });
            else if (OperatingSystem.IsMacOS())
                System.Diagnostics.Process.Start("open", target);
            else
                System.Diagnostics.Process.Start("xdg-open", target);
        }
        catch (Exception) { /* nothing useful to do if the desktop can't open it */ }
    }
}
