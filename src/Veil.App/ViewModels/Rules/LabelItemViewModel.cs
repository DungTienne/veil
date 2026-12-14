using CommunityToolkit.Mvvm.ComponentModel;

namespace Veil.App.ViewModels.Rules;

/// <summary>One label of a rule that takes the value after a label (an editable box in the rule form).</summary>
public sealed partial class LabelItemViewModel : ViewModelBase
{
    // Assigned after the first text is set, so the initial text does not count as an edit.
    private readonly Action? _changed;

    internal LabelItemViewModel(string text, Action changed)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(changed);

        Text = text;
        _changed = changed;
    }

    /// <summary>Gets or sets the label text, for example "Họ tên:".</summary>
    [ObservableProperty]
    public partial string Text { get; set; }

    partial void OnTextChanged(string value) => _changed?.Invoke();
}
