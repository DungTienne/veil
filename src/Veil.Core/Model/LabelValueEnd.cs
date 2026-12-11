namespace Veil.Core.Model;

/// <summary>Where the value that follows a label ends.</summary>
public enum LabelValueEnd
{
    /// <summary>At the end of the line.</summary>
    EndOfLine,

    /// <summary>At the next punctuation mark.</summary>
    Punctuation,

    /// <summary>After a fixed number of words.</summary>
    WordCount,
}
