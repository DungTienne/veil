using DocumentFormat.OpenXml;

namespace Veil.Core.Metadata;

/// <summary>What a filter does with one attribute.</summary>
internal enum AttributeAction
{
    /// <summary>Write the attribute as it is.</summary>
    Keep,

    /// <summary>Do not write the attribute.</summary>
    Drop,

    /// <summary>Write the replacement instead.</summary>
    Replace,
}

/// <summary>
/// The rules of one streaming rewrite (see <see cref="StreamingPartRewriter"/>): which elements and attributes go away and
/// which small elements are loaded whole to be cleaned as a tree. The rules are given the name of an element, never its
/// content, so a filter cannot leak a value.
/// </summary>
internal abstract class StreamFilter
{
    /// <summary>True when the filter changed anything; an unchanged part is not written back.</summary>
    public bool Changed { get; private set; }

    /// <summary>True for an element that is dropped together with everything inside it.</summary>
    /// <param name="localName">The local name of the element.</param>
    /// <param name="namespaceUri">The namespace of the element.</param>
    /// <param name="attributes">The attributes of the element, for a filter that decides by one of them (a relationship id).</param>
    public virtual bool DropsElement(string localName, string namespaceUri, IReadOnlyList<OpenXmlAttribute> attributes) => false;

    /// <summary>True for an element that is loaded whole (so it must be small: a paragraph, a row) and given to <see cref="CleanUnit"/>.</summary>
    /// <param name="type">The type of the element.</param>
    public virtual bool IsUnit(Type type) => false;

    /// <summary>Cleans a loaded unit in place.</summary>
    /// <param name="unit">The unit.</param>
    /// <returns>True when the unit must be written; false to drop it.</returns>
    public virtual bool CleanUnit(OpenXmlElement unit) => true;

    /// <summary>Decides what happens to an attribute.</summary>
    /// <param name="elementName">The local name of the element that holds the attribute.</param>
    /// <param name="attribute">The attribute.</param>
    /// <param name="replacement">The attribute to write when the result is <see cref="AttributeAction.Replace"/>.</param>
    public virtual AttributeAction MapAttribute(string elementName, OpenXmlAttribute attribute, out OpenXmlAttribute replacement)
    {
        replacement = attribute;
        return AttributeAction.Keep;
    }

    /// <summary>Records that the output differs from the input.</summary>
    internal void MarkChanged() => Changed = true;
}
