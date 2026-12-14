using Veil.Core.Model;
using Veil.Core.Pipeline;

namespace Veil.App.ViewModels.Review;

/// <summary>
/// The scan results of a batch grouped by value: the plain data the review screen is built on. It is built in one pass
/// over the findings with dictionaries (a large batch holds hundreds of thousands of findings), so it belongs on a
/// worker thread, and it never changes afterwards.
/// </summary>
internal sealed class ReviewSession
{
    private const int MaxOtherSpellings = 3;

    // Below this many distinct entries a linear search beats a hash set.
    private const int LinearSearchLimit = 16;

    private readonly Dictionary<string, int> _placeIds;

    private ReviewSession(
        IReadOnlyList<FileScanResult> files,
        IReadOnlyList<ValueGroup> groups,
        int findingCount,
        List<string> placeNames,
        Dictionary<string, int> placeIds)
    {
        Files = files;
        Groups = groups;
        FindingCount = findingCount;
        PlaceNames = placeNames;
        _placeIds = placeIds;
    }

    /// <summary>Gets the files of the review in export order.</summary>
    public IReadOnlyList<FileScanResult> Files { get; }

    /// <summary>Gets the groups, the most frequent first, then in the order the values were first seen.</summary>
    public IReadOnlyList<ValueGroup> Groups { get; }

    /// <summary>Gets the number of findings of all files.</summary>
    public int FindingCount { get; }

    /// <summary>Gets every distinct place name; the index of a name is its place id.</summary>
    public IReadOnlyList<string> PlaceNames { get; }

    /// <summary>Packs a file and a place into the key used by <see cref="ValueGroup.FilePlaceKeys"/>.</summary>
    /// <param name="fileIndex">Position of the file.</param>
    /// <param name="placeId">Id of the place name.</param>
    public static long FilePlaceKey(int fileIndex, int placeId) => ((long)fileIndex << 32) | (uint)placeId;

    /// <summary>Gets the id of a place name.</summary>
    /// <param name="name">The sheet or part name.</param>
    /// <returns>The id, or -1 when no finding was found in such a place.</returns>
    public int PlaceId(string name) => _placeIds.TryGetValue(name, out int id) ? id : -1;

    /// <summary>Groups the findings of the files by value.</summary>
    /// <param name="files">The scanned files in export order.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The session.</returns>
    public static ReviewSession Build(IReadOnlyList<FileScanResult> files, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);

        var builders = new Dictionary<ValueGroupKey, GroupBuilder>();
        var order = new List<GroupBuilder>();
        var placeNames = new List<string>();
        var placeIds = new Dictionary<string, int>(StringComparer.Ordinal);
        int findingCount = 0;

        // Consecutive findings mostly sit in the same sheet, which is the same string instance.
        string? lastPlaceName = null;
        int lastPlaceId = -1;

        for (int fileIndex = 0; fileIndex < files.Count; fileIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<Finding> findings = files[fileIndex].Findings;
            for (int i = 0; i < findings.Count; i++)
            {
                Finding finding = findings[i];
                findingCount++;

                ValueGroupKey key = ValueGroupKey.For(finding);
                if (!builders.TryGetValue(key, out GroupBuilder? builder))
                {
                    builder = new GroupBuilder(key, order.Count);
                    builders[key] = builder;
                    order.Add(builder);
                }

                string placeName = finding.Location is XlsxLocation xlsx ? xlsx.SheetName : LocationFormatter.Place(finding.Location);
                int placeId;
                if (ReferenceEquals(placeName, lastPlaceName))
                {
                    placeId = lastPlaceId;
                }
                else
                {
                    if (!placeIds.TryGetValue(placeName, out placeId))
                    {
                        placeId = placeNames.Count;
                        placeNames.Add(placeName);
                        placeIds[placeName] = placeId;
                    }

                    lastPlaceName = placeName;
                    lastPlaceId = placeId;
                }

                builder.Add(fileIndex, finding, placeId);
            }
        }

        order.Sort(static (left, right) =>
        {
            int byCount = right.Count.CompareTo(left.Count);
            return byCount != 0 ? byCount : left.Sequence.CompareTo(right.Sequence);
        });

        var groups = new ValueGroup[order.Count];
        for (int i = 0; i < groups.Length; i++)
        {
            groups[i] = order[i].ToGroup(placeNames);
        }

        return new ReviewSession(files, groups, findingCount, placeNames, placeIds);
    }

    // Collects the findings of one value while the session is built.
    private sealed class GroupBuilder(ValueGroupKey key, int sequence)
    {
        private OccurrenceRef[] _items = new OccurrenceRef[1];
        private readonly List<int> _fileIndexes = [];
        private readonly Distinct<long> _filePlaces = new();
        private readonly Distinct<int> _places = new();

        // The spellings: the first one is kept inline, which is all that most values ever have.
        private string? _firstSpelling;
        private int _firstSpellingCount;
        private Dictionary<string, int>? _otherCounts;
        private List<string>? _otherOrder;

        private bool _anyHigh;
        private FindingEvidence _evidence;

        public int Sequence { get; } = sequence;

        public int Count { get; private set; }

        public void Add(int fileIndex, Finding finding, int placeId)
        {
            if (Count == _items.Length)
            {
                Array.Resize(ref _items, Count * 2);
            }

            _items[Count++] = new OccurrenceRef(fileIndex, finding);
            if (_fileIndexes.Count == 0 || _fileIndexes[^1] != fileIndex)
            {
                _fileIndexes.Add(fileIndex);
            }

            _filePlaces.Add(FilePlaceKey(fileIndex, placeId));
            _places.Add(placeId);
            _anyHigh |= finding.Confidence == Confidence.High;
            _evidence |= finding.Evidence;
            AddSpelling(finding.Value);
        }

        public ValueGroup ToGroup(List<string> placeNames)
        {
            if (Count != _items.Length)
            {
                Array.Resize(ref _items, Count);
            }

            (string display, List<string> others) = ChooseSpellings();
            var places = new string[_places.Items.Count];
            for (int i = 0; i < places.Length; i++)
            {
                places[i] = placeNames[_places.Items[i]];
            }

            return new ValueGroup
            {
                Key = key,
                DisplayValue = display,
                OtherSpellings = others,
                Occurrences = _items,
                Confidence = _anyHigh ? Confidence.High : Confidence.Medium,
                Evidence = _evidence,
                Places = places,
                FileIndexes = [.. _fileIndexes],
                FilePlaceKeys = [.. _filePlaces.Items],
            };
        }

        private void AddSpelling(string value)
        {
            if (_firstSpelling is null)
            {
                _firstSpelling = value;
                _firstSpellingCount = 1;
            }
            else if (string.Equals(_firstSpelling, value, StringComparison.Ordinal))
            {
                _firstSpellingCount++;
            }
            else
            {
                _otherCounts ??= new Dictionary<string, int>(StringComparer.Ordinal);
                _otherOrder ??= [];
                if (_otherCounts.TryGetValue(value, out int seen))
                {
                    _otherCounts[value] = seen + 1;
                }
                else
                {
                    _otherCounts[value] = 1;
                    _otherOrder.Add(value);
                }
            }
        }

        // The spelling seen most often is shown; of equally frequent ones the first seen. The others are listed by frequency.
        private (string Display, List<string> Others) ChooseSpellings()
        {
            string display = _firstSpelling ?? string.Empty;
            if (_otherCounts is null || _otherOrder is null)
            {
                return (display, []);
            }

            int best = _firstSpellingCount;
            foreach (string other in _otherOrder)
            {
                if (_otherCounts[other] > best)
                {
                    best = _otherCounts[other];
                    display = other;
                }
            }

            var candidates = new List<(string Text, int Count, int Order)>();
            if (!string.Equals(display, _firstSpelling, StringComparison.Ordinal))
            {
                candidates.Add((_firstSpelling!, _firstSpellingCount, 0));
            }

            for (int i = 0; i < _otherOrder.Count; i++)
            {
                string text = _otherOrder[i];
                if (!string.Equals(text, display, StringComparison.Ordinal))
                {
                    candidates.Add((text, _otherCounts[text], i + 1));
                }
            }

            candidates.Sort(static (left, right) =>
            {
                int byCount = right.Count.CompareTo(left.Count);
                return byCount != 0 ? byCount : left.Order.CompareTo(right.Order);
            });

            var others = new List<string>(Math.Min(candidates.Count, MaxOtherSpellings));
            for (int i = 0; i < candidates.Count && i < MaxOtherSpellings; i++)
            {
                others.Add(candidates[i].Text);
            }

            return (display, others);
        }
    }

    // A list that holds each entry once, in the order it was first added. Small ones are searched linearly.
    private sealed class Distinct<T>
        where T : IEquatable<T>
    {
        private HashSet<T>? _set;

        public List<T> Items { get; } = [];

        public void Add(T item)
        {
            if (_set is not null)
            {
                if (_set.Add(item))
                {
                    Items.Add(item);
                }

                return;
            }

            // Repeats of the latest entry are by far the most common case.
            if (Items.Count > 0 && Items[^1].Equals(item))
            {
                return;
            }

            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i].Equals(item))
                {
                    return;
                }
            }

            Items.Add(item);
            if (Items.Count > LinearSearchLimit)
            {
                _set = [.. Items];
            }
        }
    }
}

