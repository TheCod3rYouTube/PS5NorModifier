using CommunityToolkit.Mvvm.ComponentModel;

namespace PS5NorModifier.App.ViewModels;

/// <summary>One editable value with its original, a change marker and live validation.</summary>
public sealed partial class TextFieldViewModel : ViewModelBase
{
    private readonly Func<string, string?> _validate;

    public string Label { get; }
    public string Placeholder { get; }
    public int MaxLength { get; }
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowHelp))] private string _help;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChanged), nameof(Error), nameof(HasError), nameof(LengthText), nameof(ShowHelp))]
    private string _value = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChanged), nameof(OriginalText))]
    private string? _original;

    /// <summary>When true an empty box is an error rather than "keep the current value".</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Error), nameof(HasError), nameof(ShowHelp))] private bool _required;
    public string RequiredMessage { get; init; } = "Required.";

    public event Action? Changed;

    public TextFieldViewModel(string label, string placeholder, int maxLength, Func<string, string?> validate, string help = "")
    {
        Label = label;
        Placeholder = placeholder;
        MaxLength = maxLength;
        _validate = validate;
        _help = help;
    }

    public bool IsChanged => Original is not null && !string.Equals(Value.Trim(), Original, StringComparison.Ordinal);
    public string OriginalText => string.IsNullOrEmpty(Original) ? "Was: (empty)" : $"Was: {Original}";
    public string? Error => Value.Trim().Length == 0 ? (Required ? RequiredMessage : null) : _validate(Value.Trim());
    public bool HasError => Error is not null;
    public bool ShowHelp => Help.Length > 0 && !HasError && !IsChanged;
    public string LengthText => MaxLength > 0 ? $"{Value.Trim().Length}/{MaxLength}" : "";

    partial void OnValueChanged(string value) => Changed?.Invoke();

    public void Reset(string? original)
    {
        Original = original;
        Value = original ?? "";
    }

    public void Revert() => Value = Original ?? "";

    /// <summary>Re-runs validation when something outside the value (such as the console family) changed.</summary>
    public void Revalidate()
    {
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(ShowHelp));
    }
}
