namespace Veil.App.ViewModels.Review;

/// <summary>The kind of message the notice bar of the review shows.</summary>
public enum ReviewNoticeKind
{
    /// <summary>No message.</summary>
    None,

    /// <summary>Values were added to the allowlist; the message offers to undo it.</summary>
    AllowlistAdded,

    /// <summary>Something went wrong (the allowlist could not be saved).</summary>
    Error,
}
