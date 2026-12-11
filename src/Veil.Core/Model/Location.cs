namespace Veil.Core.Model;

/// <summary>
/// Structured position of a piece of text inside a document. Holds data only; display text is built by the UI layer.
/// </summary>
/// <param name="DocumentId">Identifies the document the text belongs to (see <c>DocumentSource.DocumentId</c>).</param>
public abstract record Location(string DocumentId);
