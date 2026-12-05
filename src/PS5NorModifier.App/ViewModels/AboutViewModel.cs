using CommunityToolkit.Mvvm.Input;
using PS5NorModifier.App.Services;

namespace PS5NorModifier.App.ViewModels;

public sealed partial class AboutViewModel(IDialogService dialogs) : ViewModelBase
{
    [RelayCommand]
    private void Open(string url) => dialogs.OpenUrl(url);
}
