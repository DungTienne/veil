using Veil.Core.Model;

namespace Veil.Core.Restoration;

// One code of a file that has a pseudonym of the key, kept between the analysis and the restore so that the file is not read twice.
// WholeSegment: the code is all the text of its segment (a cell that holds only the code).
internal readonly record struct FoundCode(Location Location, int Start, int Length, string Pseudonym, bool Fuzzy, bool WholeSegment);
