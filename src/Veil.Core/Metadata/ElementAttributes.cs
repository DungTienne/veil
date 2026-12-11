using DocumentFormat.OpenXml;

namespace Veil.Core.Metadata;

/// <summary>Reads and removes attributes of elements by name, whatever the type of the element (also for elements the SDK has no class for).</summary>
internal static class ElementAttributes
{
    /// <summary>Gets the value of an attribute, or null when the element does not have it.</summary>
    /// <param name="element">The element.</param>
    /// <param name="localName">The local name of the attribute.</param>
    /// <param name="namespaceUri">Its namespace; empty for an attribute without a prefix.</param>
    public static string? Get(OpenXmlElement element, string localName, string namespaceUri = "")
    {
        foreach (OpenXmlAttribute attribute in element.GetAttributes())
        {
            if (attribute.LocalName == localName && (attribute.NamespaceUri ?? string.Empty) == namespaceUri)
            {
                return attribute.Value;
            }
        }

        return null;
    }

    /// <summary>Sets the value of an attribute without a prefix.</summary>
    /// <param name="element">The element.</param>
    /// <param name="localName">The local name of the attribute.</param>
    /// <param name="value">The new value.</param>
    public static void Set(OpenXmlElement element, string localName, string value) =>
        element.SetAttribute(new OpenXmlAttribute(localName, string.Empty, value));

    /// <summary>Removes an attribute.</summary>
    /// <param name="element">The element.</param>
    /// <param name="localName">The local name of the attribute.</param>
    /// <param name="namespaceUri">Its namespace; empty for an attribute without a prefix.</param>
    /// <returns>True when the element had the attribute.</returns>
    public static bool Remove(OpenXmlElement element, string localName, string namespaceUri = "")
    {
        if (Get(element, localName, namespaceUri) is null)
        {
            return false;
        }

        element.RemoveAttribute(localName, namespaceUri);
        return true;
    }
}
