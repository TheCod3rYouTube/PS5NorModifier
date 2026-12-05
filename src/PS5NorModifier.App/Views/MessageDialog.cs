using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace PS5NorModifier.App.Views;

/// <summary>A minimal message / confirmation box (Avalonia has none built in).</summary>
public sealed class MessageDialog : Window
{
    private MessageDialog(string title, string message, bool confirm)
    {
        Title = title;
        Width = 480;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var ok = new Button { Content = confirm ? "Yes" : "OK", IsDefault = true, MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Classes.Add("accent");
        ok.Click += (_, _) => Close(true);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        if (confirm)
        {
            var no = new Button { Content = "No", IsCancel = true, MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
            no.Click += (_, _) => Close(false);
            buttons.Children.Add(no);
        }
        buttons.Children.Add(ok);

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                new SelectableTextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxHeight = 500 },
                buttons,
            },
        };
    }

    public static async Task<bool> Show(Window owner, string title, string message, bool confirm) =>
        await new MessageDialog(title, message, confirm).ShowDialog<bool?>(owner) == true;
}
