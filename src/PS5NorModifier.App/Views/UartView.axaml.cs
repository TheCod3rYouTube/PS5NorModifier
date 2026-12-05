using Avalonia.Controls;
using Avalonia.Input;
using PS5NorModifier.App.ViewModels;

namespace PS5NorModifier.App.Views;

public partial class UartView : UserControl
{
    public UartView()
    {
        InitializeComponent();
        // Keep the raw traffic log scrolled to the newest line.
        Terminal.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty) Terminal.CaretIndex = Terminal.Text?.Length ?? 0;
        };
    }

    private void OnCommandKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is UartViewModel vm && vm.SendCommand.CanExecute(null))
        {
            vm.SendCommand.Execute(null);
            e.Handled = true;
        }
    }
}
