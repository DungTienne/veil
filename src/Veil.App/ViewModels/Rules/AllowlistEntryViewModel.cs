using CommunityToolkit.Mvvm.Input;
using Veil.Core.Model;

namespace Veil.App.ViewModels.Rules;

/// <summary>A value of the allowlist with its optional note, shown as a chip with a remove button.</summary>
public sealed partial class AllowlistEntryViewModel : ViewModelBase
{
    private readonly IRuleRowOwner _owner;

    internal AllowlistEntryViewModel(AllowlistEntry entry, IRuleRowOwner owner)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(owner);

        Entry = entry;
        _owner = owner;
    }

    /// <summary>Gets the value that is never replaced.</summary>
    public string Value => Entry.Value;

    /// <summary>Gets the note of the user, or null.</summary>
    public string? Note => Entry.Note;

    /// <summary>Gets a value indicating whether there is a note.</summary>
    public bool HasNote => !string.IsNullOrWhiteSpace(Entry.Note);

    internal AllowlistEntry Entry { get; }

    [RelayCommand]
    private Task RemoveAsync() => _owner.RemoveAllowlistEntryAsync(this);
}
