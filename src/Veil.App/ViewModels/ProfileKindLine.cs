namespace Veil.App.ViewModels;

/// <summary>One line of the profile card: a kind of data and what happens to it, for example "SĐT - Mã giả".</summary>
/// <param name="Kind">The kind chip; its text is the localized kind name (the view picks the icon and colors from it).</param>
/// <param name="MethodText">What happens to the values, starting with a capital letter.</param>
public sealed record ProfileKindLine(KindChip Kind, string MethodText);
