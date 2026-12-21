using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Metadata;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

/// <summary>The rules of a sheet that is cleaned while it is written; the same rules drive the streaming filter of the metadata step.</summary>
public sealed class XlsxSheetCleanupTests
{
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private static readonly XlsxSheetCleanup _all = new(RemovePrinterLinks: true, Unhide: true);

    private static OpenXmlAttribute Plain(string name, string value) => new(name, string.Empty, value);

    [Fact]
    public void MapAttribute_PrinterLinkOfPageSetup_IsDroppedOnlyWhenAsked()
    {
        var link = new OpenXmlAttribute("id", RelationshipsNamespace, "rId1");

        Assert.Equal(AttributeAction.Drop, _all.MapAttribute("pageSetup", link, out _, out bool shown));
        Assert.False(shown);
        Assert.Equal(AttributeAction.Keep, new XlsxSheetCleanup(RemovePrinterLinks: false, Unhide: true).MapAttribute("pageSetup", link, out _, out _));
        Assert.Equal(AttributeAction.Keep, _all.MapAttribute("hyperlink", link, out _, out _));
        Assert.Equal(AttributeAction.Keep, _all.MapAttribute("pageSetup", Plain("paperSize", "9"), out _, out _));
    }

    [Theory]
    [InlineData("row", "hidden", "1", true)]
    [InlineData("row", "hidden", "true", true)]
    [InlineData("col", "hidden", "1", true)]
    [InlineData("row", "hidden", "0", false)]
    [InlineData("row", "hidden", "false", false)]
    public void MapAttribute_HiddenMark_IsDroppedAndCountedOnlyWhenItHidesSomething(string element, string name, string value, bool counted)
    {
        AttributeAction action = _all.MapAttribute(element, Plain(name, value), out _, out bool shown);

        Assert.Equal(AttributeAction.Drop, action);
        Assert.Equal(counted, shown);
    }

    [Fact]
    public void MapAttribute_CollapsedMark_IsDroppedWithoutBeingCounted()
    {
        Assert.Equal(AttributeAction.Drop, _all.MapAttribute("row", Plain("collapsed", "1"), out _, out bool shown));
        Assert.False(shown);
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("-1", true)]
    [InlineData("0.0", true)]
    [InlineData("8.5", false)]
    [InlineData("abc", false)]
    public void MapAttribute_ColumnWidthOfZeroOrLess_GetsTheDefaultWidth(string width, bool replaced)
    {
        AttributeAction action = _all.MapAttribute("col", Plain("width", width), out OpenXmlAttribute replacement, out _);

        Assert.Equal(replaced ? AttributeAction.Replace : AttributeAction.Keep, action);
        if (replaced)
        {
            Assert.Equal("9.140625", replacement.Value);
            Assert.Equal("width", replacement.LocalName);
        }
    }

    [Fact]
    public void MapAttribute_WidthOfARow_OrAttributeInANamespace_IsKept()
    {
        Assert.Equal(AttributeAction.Keep, _all.MapAttribute("row", Plain("width", "0"), out _, out _));
        Assert.Equal(AttributeAction.Keep, _all.MapAttribute("row", new OpenXmlAttribute("hidden", "urn:other", "1"), out _, out _));
        Assert.Equal(AttributeAction.Keep, _all.MapAttribute("c", Plain("hidden", "1"), out _, out _));
    }

    [Fact]
    public void MapAttribute_UnhideOff_KeepsEverythingButThePrinterLink()
    {
        var rules = new XlsxSheetCleanup(RemovePrinterLinks: true, Unhide: false);

        Assert.Equal(AttributeAction.Keep, rules.MapAttribute("row", Plain("hidden", "1"), out _, out bool shown));
        Assert.False(shown);
        Assert.Equal(AttributeAction.Keep, rules.MapAttribute("col", Plain("width", "0"), out _, out _));
        Assert.Equal(AttributeAction.Drop, rules.MapAttribute("pageSetup", new OpenXmlAttribute("id", RelationshipsNamespace, "rId1"), out _, out _));
    }

    [Fact]
    public void MapAttributes_NothingChanges_ReturnsNull()
    {
        int shown = 0;

        List<OpenXmlAttribute>? mapped = _all.MapAttributes("row", [Plain("r", "1"), Plain("spans", "1:3")], ref shown);

        Assert.Null(mapped);
        Assert.Equal(0, shown);
    }

    [Fact]
    public void MapAttributes_HiddenAndCollapsedInTheMiddle_KeepsTheOthersInOrderAndCounts()
    {
        int shown = 5;

        List<OpenXmlAttribute>? mapped = _all.MapAttributes("row", [Plain("r", "7"), Plain("hidden", "1"), Plain("s", "2"), Plain("collapsed", "1"), Plain("ht", "20")], ref shown);

        Assert.NotNull(mapped);
        Assert.Equal(["r", "s", "ht"], mapped.Select(attribute => attribute.LocalName).ToArray());
        Assert.Equal(6, shown);
    }

    [Fact]
    public void CleanLoaded_Columns_ShowsTheHiddenOnesAndFixesTheWidth()
    {
        var columns = new Columns(
            new Column { Min = 1, Max = 1, Width = 0, CustomWidth = true, Hidden = true, Collapsed = true },
            new Column { Min = 2, Max = 2, Width = 10, CustomWidth = true, OutlineLevel = 1 },
            new Column { Min = 3, Max = 3, Width = 0, CustomWidth = true });

        int shown = _all.CleanLoaded(columns);

        Assert.Equal(1, shown);
        Column[] cleaned = [.. columns.Elements<Column>()];
        Assert.Null(cleaned[0].Hidden);
        Assert.Null(cleaned[0].Collapsed);
        Assert.Equal(9.140625, cleaned[0].Width!.Value);
        Assert.Equal(1u, cleaned[0].Min!.Value);
        Assert.True(cleaned[0].CustomWidth!.Value);
        Assert.Equal(10, cleaned[1].Width!.Value);
        Assert.Equal(1u, cleaned[1].OutlineLevel!.Value);
        Assert.Equal(9.140625, cleaned[2].Width!.Value);
    }

    [Fact]
    public void CleanLoaded_PageSetupAndCustomViews_DropThePrinterLink()
    {
        var pageSetup = new PageSetup { PaperSize = 9, Id = "rId4" };
        var views = new CustomSheetViews(new CustomSheetView(new PageSetup { PaperSize = 9, Id = "rId4" }) { Guid = "{11111111-2222-3333-4444-555555555555}" });

        Assert.Equal(0, _all.CleanLoaded(pageSetup));
        Assert.Equal(0, _all.CleanLoaded(views));

        Assert.Null(pageSetup.Id);
        Assert.Equal(9u, pageSetup.PaperSize!.Value);
        Assert.Null(views.Descendants<PageSetup>().Single().Id);
    }

    [Fact]
    public void CleanLoaded_AnyOtherElement_IsLeftAlone()
    {
        var merge = new MergeCells(new MergeCell { Reference = "A1:B2" });
        var view = new SheetViews(new SheetView { WorkbookViewId = 0 });

        Assert.Equal(0, _all.CleanLoaded(merge));
        Assert.Equal(0, _all.CleanLoaded(view));

        Assert.Equal("A1:B2", merge.Elements<MergeCell>().Single().Reference!.Value);
    }
}
