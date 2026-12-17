using System.Text;
using CommunityToolkit.Mvvm.Input;
using Veil.App.Resources;
using Veil.Core.Model;

namespace Veil.App.ViewModels.Review;

// The summary tiles, the filters (tile, file, sheet, confidence, search) and the selection of rows.
public sealed partial class ReviewViewModel
{
    // While above 0 a change of a filter does not rebuild the table (several are changed together).
    private int _suspendFiltering;
    private string _appliedSearch = string.Empty;
    private CancellationTokenSource? _searchCancellation;
    private Task _latestSearch = Task.CompletedTask;

    partial void OnSelectedFileChanged(ReviewFileItemViewModel value)
    {
        _suspendFiltering++;
        try
        {
            if (!value.IsAll && value.Sheets.Count > 0)
            {
                SheetChoice every = new(null, Strings.Review_Sheets_All_Text);
                SheetChoices = [every, .. value.Sheets.Select(sheet => new SheetChoice(sheet, sheet))];
                HasSheetFilter = true;
                SelectedSheetChoice = every;
            }
            else
            {
                SheetChoices = [];
                HasSheetFilter = false;
                SelectedSheetChoice = null;
            }
        }
        finally
        {
            _suspendFiltering--;
        }

        ApplyFilters();
    }

    partial void OnSelectedSheetChoiceChanged(SheetChoice? value) => ApplyFilters();

    partial void OnSelectedConfidenceChanged(ConfidenceChoice value) => ApplyFilters();

    partial void OnSearchTextChanged(string value)
    {
        _searchCancellation?.Cancel();
        if (_debounce <= TimeSpan.Zero)
        {
            _appliedSearch = value.Trim();
            _latestSearch = Task.CompletedTask;
            ApplyFilters();
            return;
        }

        var cancellation = new CancellationTokenSource();
        _searchCancellation = cancellation;
        _latestSearch = ApplySearchLaterAsync(cancellation.Token);
    }

    partial void OnSelectedGroupChanged(ValueGroupViewModel? value) => value?.EnsureOccurrencesLoaded();

    [RelayCommand]
    private void SelectTile(ReviewTileViewModel? tile)
    {
        if (tile is null)
        {
            return;
        }

        // A second click on the active tile goes back to "all".
        ReviewTileKind kind = tile.IsActive && tile.Kind != ReviewTileKind.All ? ReviewTileKind.All : tile.Kind;
        SetActiveTile(kind);
        ApplyFilters();
    }

    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    private async Task ApplySearchLaterAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(_debounce, _timeProvider, cancellationToken);
            _appliedSearch = SearchText.Trim();
            ApplyFilters();
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer search.
        }
    }

    private void SetActiveTile(ReviewTileKind kind)
    {
        ActiveTileKind = kind;
        foreach (ReviewTileViewModel tile in Tiles)
        {
            tile.IsActive = tile.Kind == kind;
        }
    }

    private List<ReviewTileViewModel> BuildTiles()
    {
        int phone = 0;
        int email = 0;
        int id = 0;
        int finance = 0;
        int other = 0;
        int custom = 0;
        int medium = 0;
        foreach (ValueGroupViewModel group in _allGroups)
        {
            switch (group.KindChip.Kind)
            {
                case FindingKind.Phone:
                    phone++;
                    break;
                case FindingKind.Email:
                    email++;
                    break;
                default:
                    switch (group.KindChip.Category)
                    {
                        case FindingCategory.Identity:
                            id++;
                            break;
                        case FindingCategory.Finance:
                            finance++;
                            break;
                        case FindingCategory.Other:
                            other++;
                            break;
                        default:
                            custom++;
                            break;
                    }

                    break;
            }

            if (!group.IsHighConfidence)
            {
                medium++;
            }
        }

        List<ReviewTileViewModel> tiles =
        [
            new(ReviewTileKind.All, Strings.Review_Tile_All_Text, "document_search", _allGroups.Length),
            new(ReviewTileKind.Phone, Strings.Review_Tile_Phone_Text, "phone", phone),
            new(ReviewTileKind.Email, Strings.Review_Tile_Email_Text, "mail", email),
            new(ReviewTileKind.Id, Strings.Review_Tile_Id_Text, KindChip.IconOf(FindingCategory.Identity), id),
            new(ReviewTileKind.Finance, Strings.Review_Tile_Finance_Text, KindChip.IconOf(FindingCategory.Finance), finance),
            new(ReviewTileKind.Other, Strings.Review_Tile_Other_Text, KindChip.IconOf(FindingCategory.Other), other),
            new(ReviewTileKind.Custom, Strings.Review_Tile_Custom_Text, "tag", custom),
            new(ReviewTileKind.MediumConfidence, Strings.Review_Tile_Medium_Text, "warning", medium),
        ];
        foreach (ReviewTileViewModel tile in tiles)
        {
            tile.IsActive = tile.Kind == ActiveTileKind;
        }

        return tiles;
    }

    // Builds the list of rows again from all values. One pass over the values with no allocation per row.
    private void ApplyFilters()
    {
        if (_suspendFiltering > 0)
        {
            return;
        }

        ReviewTileKind tile = ActiveTileKind;
        ReviewConfidenceFilter confidence = SelectedConfidence.Filter;
        int fileIndex = SelectedFile.IsAll ? -1 : SelectedFile.FileIndex;
        string? sheet = fileIndex >= 0 ? SelectedSheetChoice?.Name : null;
        long sheetKey = sheet is null ? 0 : ReviewSession.FilePlaceKey(fileIndex, _session.PlaceId(sheet));
        bool sheetUnknown = sheet is not null && _session.PlaceId(sheet) < 0;
        string query = _appliedSearch;
        string? queryDigits = query.Length > 0 ? DigitsOf(query) : null;

        // The key of a phone number has the country code 84 written as 0; the keys of the other numbers are their digits as they are.
        string? phoneDigits = queryDigits is null ? null : ToPhoneKey(queryDigits);

        var rows = new List<ValueGroupViewModel>();
        foreach (ValueGroupViewModel group in _allGroups)
        {
            if (!MatchesTile(group, tile) || !MatchesConfidence(group, confidence))
            {
                continue;
            }

            if (fileIndex >= 0 && Array.IndexOf(group.Data.FileIndexes, fileIndex) < 0)
            {
                continue;
            }

            if (sheet is not null && (sheetUnknown || Array.IndexOf(group.Data.FilePlaceKeys, sheetKey) < 0))
            {
                continue;
            }

            if (query.Length > 0 && !MatchesSearch(group, query, queryDigits, phoneDigits))
            {
                continue;
            }

            rows.Add(group);
        }

        FilteredGroups = rows;
        FilteredCountText = FileSizeFormatter.FormatCount(rows.Count);
        KeepSelectionInTable(rows);
        UpdateAllFilteredChecked();
    }

    private static bool MatchesTile(ValueGroupViewModel group, ReviewTileKind tile) => tile switch
    {
        ReviewTileKind.All => true,
        ReviewTileKind.Phone => group.KindChip.Kind == FindingKind.Phone,
        ReviewTileKind.Email => group.KindChip.Kind == FindingKind.Email,
        ReviewTileKind.Id => group.KindChip.IsId,
        ReviewTileKind.Finance => group.KindChip.IsFinance,
        ReviewTileKind.Other => group.KindChip.IsOther,
        ReviewTileKind.Custom => group.KindChip.Kind == FindingKind.Custom,
        _ => !group.IsHighConfidence,
    };

    private static bool MatchesConfidence(ValueGroupViewModel group, ReviewConfidenceFilter filter) => filter switch
    {
        ReviewConfidenceFilter.High => group.IsHighConfidence,
        ReviewConfidenceFilter.Medium => !group.IsHighConfidence,
        _ => true,
    };

    // The query is found in any spelling, without regard to case. For numbers it is also compared by digits, so that
    // "0912345678" finds "0912 345 678" and "+84 912 345 678".
    private static bool MatchesSearch(ValueGroupViewModel group, string query, string? queryDigits, string? phoneDigits)
    {
        if (group.RawValue.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (string spelling in group.Data.OtherSpellings)
        {
            if (spelling.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        // The key of a number is its digits (a phone number with 84 turned into 0), so a query of digits finds it in any spelling.
        return queryDigits is not null
            && FindingKinds.IsNumeric(group.KindChip.Kind)
            && group.Key.Key.Contains(group.KindChip.Kind == FindingKind.Phone ? phoneDigits! : queryDigits, StringComparison.Ordinal);
    }

    // The digits of a query that looks like a number (only digits and the usual separators), in the form of the value key:
    // the country code 84 becomes 0.
    private static string? DigitsOf(string query)
    {
        var digits = new StringBuilder(query.Length);
        foreach (char ch in query)
        {
            if (char.IsAsciiDigit(ch))
            {
                digits.Append(ch);
            }
            else if (!char.IsWhiteSpace(ch) && ch is not ('+' or '.' or '-' or '(' or ')'))
            {
                return null;
            }
        }

        if (digits.Length == 0)
        {
            return null;
        }

        return digits.ToString();
    }

    private static string ToPhoneKey(string digits) =>
        digits.Length is 11 or 12 && digits.StartsWith("84", StringComparison.Ordinal) ? "0" + digits[2..] : digits;

    // Rows that left the table are no longer selected, so the bulk bar never acts on rows the user cannot see.
    private void KeepSelectionInTable(List<ValueGroupViewModel> rows)
    {
        if (SelectedGroups.Count == 0 && SelectedGroup is null)
        {
            return;
        }

        var visible = new HashSet<ValueGroupViewModel>(rows);
        for (int i = SelectedGroups.Count - 1; i >= 0; i--)
        {
            if (!visible.Contains(SelectedGroups[i]))
            {
                SelectedGroups.RemoveAt(i);
            }
        }

        if (SelectedGroup is { } selected && !visible.Contains(selected))
        {
            SelectedGroup = null;
        }
    }

    private void OnSelectedGroupsChanged()
    {
        HasSelectedGroups = SelectedGroups.Count > 0;
        HasBulkSelection = SelectedGroups.Count > 1;
        BulkCountText = string.Format(System.Globalization.CultureInfo.CurrentCulture, _bulkCountFormat, SelectedGroups.Count);
    }
}
