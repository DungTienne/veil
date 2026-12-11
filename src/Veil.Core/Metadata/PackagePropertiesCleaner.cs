using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.ExtendedProperties;
using DocumentFormat.OpenXml.Packaging;

namespace Veil.Core.Metadata;

/// <summary>
/// Cleans what every Office package keeps outside its content, the same way for a document and a workbook: the core
/// properties (docProps/core.xml), the extended properties (docProps/app.xml), the custom properties, the preview picture
/// and the printer settings.
/// </summary>
internal static class PackagePropertiesCleaner
{
    private const string PrinterSettingsSuffix = "/printerSettings";

    /// <summary>Cleans the package.</summary>
    /// <param name="package">A package opened for writing.</param>
    /// <param name="options">What to remove.</param>
    /// <param name="tally">Collects the counts.</param>
    public static void Clean(OpenXmlPackage package, MetadataOptions options, MetadataTally tally)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(tally);

        // The preview picture shows the first page as it was before the redaction, so it goes even when the switch is off.
        RemoveThumbnails(package, tally);
        if (!options.Enabled)
        {
            return;
        }

        CleanCoreProperties(package, options, tally);
        CleanExtendedProperties(package, options, tally);
        if (options.CustomProperties)
        {
            foreach (CustomFilePropertiesPart custom in package.GetPartsOfType<CustomFilePropertiesPart>().ToList())
            {
                package.DeletePart(custom);
                tally.Add(MetadataCategory.CustomProperties);
            }
        }
    }

    private static void RemoveThumbnails(OpenXmlPackage package, MetadataTally tally)
    {
        foreach (ThumbnailPart thumbnail in package.GetPartsOfType<ThumbnailPart>().ToList())
        {
            package.DeletePart(thumbnail);
            tally.Add(MetadataCategory.Thumbnail);
        }
    }

    private static void CleanCoreProperties(OpenXmlPackage package, MetadataOptions options, MetadataTally tally)
    {
        // The SDK marks the core properties API experimental (it may change); it is the only way it offers to edit docProps/core.xml.
#pragma warning disable OOXML0001
        var properties = package.PackageProperties;
#pragma warning restore OOXML0001
        if (options.Authors)
        {
            tally.Add(MetadataCategory.Authors, Take(properties.Creator) + Take(properties.LastModifiedBy));
            properties.Creator = null;
            properties.LastModifiedBy = null;
        }

        int info = Take(properties.Title) + Take(properties.Subject) + Take(properties.Keywords) + Take(properties.Description)
            + Take(properties.Category) + Take(properties.ContentStatus) + Take(properties.Identifier);
        properties.Title = null;
        properties.Subject = null;
        properties.Keywords = null;
        properties.Description = null;
        properties.Category = null;
        properties.ContentStatus = null;
        properties.Identifier = null;
        tally.Add(MetadataCategory.DocumentInfo, info);

        int history = Take(properties.Created) + Take(properties.Modified) + Take(properties.LastPrinted) + Take(properties.Revision);
        properties.Created = null;
        properties.Modified = null;
        properties.LastPrinted = null;
        properties.Revision = null;
        tally.Add(MetadataCategory.DatesAndHistory, history);
    }

    private static void CleanExtendedProperties(OpenXmlPackage package, MetadataOptions options, MetadataTally tally)
    {
        foreach (ExtendedFilePropertiesPart part in package.GetPartsOfType<ExtendedFilePropertiesPart>())
        {
            if (part.Properties is not { } properties)
            {
                continue;
            }

            if (options.CompanyManager)
            {
                tally.Add(MetadataCategory.CompanyManager, RemoveChild<Company>(properties) + RemoveChild<Manager>(properties));
            }

            tally.Add(MetadataCategory.Paths, RemoveChild<Template>(properties) + RemoveChild<HyperlinkBase>(properties));
            tally.Add(MetadataCategory.DatesAndHistory, RemoveChild<TotalTime>(properties));
            properties.Save();
        }
    }

    /// <summary>
    /// Removes the printer settings parts (a binary blob with the name of the printer and often the user). They hang off a
    /// part, not off the package, so every part is looked at; a part that others share is removed from each of them and
    /// counted once. Not done by <see cref="Clean"/>: the elements that point at these parts (the <c>w:printerSettings</c>
    /// of a section, the <c>pageSetup</c> of a sheet) must go in the same step, so the format cleaner calls this.
    /// </summary>
    /// <param name="package">A package opened for writing.</param>
    /// <param name="tally">Collects the counts.</param>
    public static void RemovePrinterSettings(OpenXmlPackage package, MetadataTally tally)
    {
        var containers = new List<OpenXmlPartContainer> { package };
        containers.AddRange(package.GetAllParts());

        // Collected first: deleting a part destroys it, and another container may still point at it.
        var found = new List<(OpenXmlPartContainer Container, string Id, Uri Uri)>();
        foreach (OpenXmlPartContainer container in containers)
        {
            foreach (IdPartPair pair in container.Parts)
            {
                if (pair.OpenXmlPart.RelationshipType.EndsWith(PrinterSettingsSuffix, StringComparison.Ordinal))
                {
                    found.Add((container, pair.RelationshipId, pair.OpenXmlPart.Uri));
                }
            }
        }

        var removed = new HashSet<Uri>();
        foreach ((OpenXmlPartContainer container, string id, Uri uri) in found)
        {
            container.DeletePart(id);
            if (removed.Add(uri))
            {
                tally.Add(MetadataCategory.Paths);
            }
        }
    }

    private static int RemoveChild<T>(OpenXmlElement parent)
        where T : OpenXmlElement
    {
        T? child = parent.GetFirstChild<T>();
        child?.Remove();
        return child is null ? 0 : 1;
    }

    private static int Take(string? value) => string.IsNullOrEmpty(value) ? 0 : 1;

    private static int Take(DateTime? value) => value.HasValue ? 1 : 0;
}
