using System.Xml.Linq;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Documents;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

public sealed class XlsxHandlerApplyTablesAndLinksTests : XlsxApplyTestBase
{
    [Fact]
    public async Task ApplyAsync_ExternalLink_LosesItsCachedValuesButKeepsTheLinkAsync()
    {
        var builder = new XlsxTestFileBuilder { ExternalLinkCachedText = "Cached Secret Value" };
        builder.AddSheet("Data").AddRow(1, builder.Shared("A1", "x"), XlsxTestFileBuilder.Formula("B1", "[1]Other!$A$1", "Cached Secret Value"));
        var source = Save(builder);
        Assert.Contains("Cached Secret Value", AllText(source.FilePath!), StringComparison.Ordinal);
        Assert.Empty(ValidationErrors(source.FilePath!));

        var (output, report) = await ApplyAsync(source, []);

        Dictionary<string, string> parts = PackageText(output.FilePath!);
        Assert.DoesNotContain("Cached Secret Value", string.Concat(parts.Values), StringComparison.Ordinal);
        string linkName = Assert.Single(parts.Keys, name => name.StartsWith("xl/externalReferences/externalReference", StringComparison.Ordinal) && !name.Contains("_rels", StringComparison.Ordinal));
        XDocument link = XDocument.Parse(parts[linkName]);
        Assert.Single(link.Descendants(Main + "externalBook"));
        Assert.Equal("Other", (string?)link.Descendants(Main + "sheetName").Single().Attribute("val"));
        Assert.Equal("LinkedName", (string?)link.Descendants(Main + "definedName").Single().Attribute("name"));
        XElement sheetData = link.Descendants(Main + "sheetData").Single();
        Assert.Equal("0", (string?)sheetData.Attribute("sheetId"));
        Assert.Empty(sheetData.Elements());
        Assert.Contains("Linked.xlsx", parts["xl/externalReferences/_rels/" + Path.GetFileName(linkName) + ".rels"], StringComparison.Ordinal);
        Assert.Contains("externalReference", parts["xl/workbook.xml"], StringComparison.Ordinal);
        Assert.True(report.HasExternalLinks);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_WorkbookWithoutExternalLinks_ReportsNoneAsync()
    {
        var builder = new XlsxTestFileBuilder();
        builder.AddSheet("Data").AddRow(1, builder.Shared("A1", "x"));

        var (_, report) = await ApplyAsync(Save(builder), []);

        Assert.False(report.HasExternalLinks);
    }

    [Fact]
    public async Task ApplyAsync_TwoHeadersRenamedToTheSameName_GetsAUniqueNameInCellAndColumnAsync()
    {
        var source = Save(PeopleWorkbook());
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(
            source,
            [Replace(CellSegment(segments, "People", "B1"), "Phone", "Contact"), Replace(CellSegment(segments, "People", "C1"), "Email", "Contact")]);

        Assert.Equal(["Name", "Contact", "Contact2", "Combined"], ColumnNames(output));
        var after = await ExtractAsync(output);
        Assert.Equal(["Name", "Contact", "Contact2", "Combined"], HeaderTexts(after));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_RenamedColumn_RewritesStructuredReferencesEverywhereAsync()
    {
        var source = Save(PeopleWorkbook());
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(
            source,
            [Replace(CellSegment(segments, "People", "B1"), "Phone", "Contact"), Replace(CellSegment(segments, "People", "C1"), "Email", "Contact")]);

        XDocument people = SheetXml(output.FilePath!, "People");
        Assert.Equal("People[[#This Row],[Contact]]&People[[#This Row],[Contact2]]", CellElement(people, "D2").Element(Main + "f")!.Value);
        Assert.Equal("[@Contact]&\"!\"", CellElement(people, "D3").Element(Main + "f")!.Value);
        XDocument report = SheetXml(output.FilePath!, "Report");
        Assert.Equal("COUNTA(People[Contact])", CellElement(report, "A1").Element(Main + "f")!.Value);
        Assert.Equal("SUM(People[[Contact]:[Contact2]])", CellElement(report, "A2").Element(Main + "f")!.Value);
        Assert.Equal("People[[#Headers],[Contact]]", CellElement(report, "A3").Element(Main + "f")!.Value);

        // A string literal is data, not a reference; a column that was not renamed keeps its name.
        Assert.Equal("\"People[Phone]\"&LEN(People[Contact])&People[Name]", CellElement(report, "A4").Element(Main + "f")!.Value);

        Dictionary<string, string> parts = PackageText(output.FilePath!);
        XDocument table = XDocument.Parse(parts[Assert.Single(parts.Keys, name => name.StartsWith("xl/tables/table", StringComparison.Ordinal) && !name.Contains("_rels", StringComparison.Ordinal))]);
        Assert.Equal("People[[#This Row],[Contact]]&People[[#This Row],[Contact2]]", table.Descendants(Main + "calculatedColumnFormula").Single().Value);
        Assert.Equal("People[Contact]", XDocument.Parse(parts["xl/workbook.xml"]).Descendants(Main + "definedName").Single().Value);
        Assert.Equal("People[Contact]", report.Descendants(Main + "formula1").Single().Value);
    }

    [Theory]
    [InlineData("Name", "Name2")]
    [InlineData("NAME", "NAME2")]
    public async Task ApplyAsync_HeaderRenamedToAnUneditedName_GetsASuffixAndTheUneditedColumnKeepsItsNameAsync(string newName, string expected)
    {
        var source = Save(PeopleWorkbook());
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, [Replace(CellSegment(segments, "People", "B1"), "Phone", newName)]);

        Assert.Equal(["Name", expected, "Email", "Combined"], ColumnNames(output));
        var after = await ExtractAsync(output);
        Assert.Equal("Name", CellSegment(after, "People", "A1").Text);
        Assert.Equal(expected, CellSegment(after, "People", "B1").Text);
        Assert.Equal($"COUNTA(People[{expected}])", CellElement(SheetXml(output.FilePath!, "Report"), "A1").Element(Main + "f")!.Value);
    }

    [Fact]
    public async Task ApplyAsync_ThreeHeadersWithTheSameName_AreNumberedInColumnOrderAsync()
    {
        var source = Save(PeopleWorkbook());
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(
            source,
            [.. new[] { ("B1", "Phone"), ("C1", "Email"), ("D1", "Combined") }.Select(header => Replace(CellSegment(segments, "People", header.Item1), header.Item2, "X"))]);

        Assert.Equal(["Name", "X", "X2", "X3"], ColumnNames(output));
    }

    [Fact]
    public async Task ApplyAsync_HeaderLabelWithBrackets_IsEscapedInReferencesAsync()
    {
        var source = Save(PeopleWorkbook());
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, [Replace(CellSegment(segments, "People", "B1"), "Phone", "[PHONE]")]);

        Assert.Equal(["Name", "[PHONE]", "Email", "Combined"], ColumnNames(output));
        XDocument report = SheetXml(output.FilePath!, "Report");
        Assert.Equal("COUNTA(People[['[PHONE']]])", CellElement(report, "A1").Element(Main + "f")!.Value);
        Assert.Equal("People[[#Headers],['[PHONE']]]", CellElement(report, "A3").Element(Main + "f")!.Value);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_HeaderEditedToNothing_IsNamedLikeExcelDoesAsync()
    {
        var source = Save(PeopleWorkbook());
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, [Replace(CellSegment(segments, "People", "B1"), "Phone", string.Empty)]);

        Assert.Equal(["Name", "Column2", "Email", "Combined"], ColumnNames(output));
        Assert.Equal("Column2", CellSegment(await ExtractAsync(output), "People", "B1").Text);
    }

    [Fact]
    public async Task ApplyAsync_EditsOutsideTheHeader_LeaveTheTableAndItsFormulasAsync()
    {
        var source = Save(PeopleWorkbook());
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, [Replace(CellSegment(segments, "People", "B2"), "0912345678", "[P]")]);

        Assert.Equal(["Name", "Phone", "Email", "Combined"], ColumnNames(output));
        Assert.Equal("COUNTA(People[Phone])", CellElement(SheetXml(output.FilePath!, "Report"), "A1").Element(Main + "f")!.Value);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public void FullSampleWithFieldGroups_IsValid()
    {
        var builder = XlsxTestFileBuilder.CreateFullSample();
        builder.PivotFieldGroups = true;

        List<string> errors = ValidationErrors(builder.Save(PathOf("groups.xlsx")));

        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    [Fact]
    public async Task ApplyAsync_PivotFieldGroups_AreEmptiedLikeTheSharedItemsAsync()
    {
        var builder = XlsxTestFileBuilder.CreateFullSample();
        builder.PivotFieldGroups = true;
        var source = Save(builder);
        Assert.Contains("Group Secret One", AllText(source.FilePath!), StringComparison.Ordinal);

        var (output, report) = await ApplyAsync(source, []);

        Dictionary<string, string> parts = PackageText(output.FilePath!);
        string cacheName = Assert.Single(parts.Keys, name => name.Contains("pivotCacheDefinition", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal));
        XDocument cache = XDocument.Parse(parts[cacheName]);
        Assert.DoesNotContain("Group Secret", AllText(output.FilePath!), StringComparison.Ordinal);
        Assert.DoesNotContain("123456", parts[cacheName], StringComparison.Ordinal);
        // The schema wants at least one item, so each list keeps a single empty placeholder.
        Assert.All(cache.Descendants(Main + "groupItems"), items => Assert.Equal([""], items.Elements(Main + "s").Select(item => (string?)item.Attribute("v"))));
        Assert.All(cache.Descendants(Main + "discretePr"), discrete => Assert.Equal(["0"], discrete.Elements(Main + "x").Select(item => (string?)item.Attribute("v"))));
        XElement range = cache.Descendants(Main + "rangePr").Single();
        Assert.Null(range.Attribute("startNum"));
        Assert.Null(range.Attribute("endNum"));
        Assert.Equal("10", (string?)range.Attribute("groupInterval"));
        Assert.Empty(report.RemovedPivotTables);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_PivotWithFieldGroupsFailsValidation_IsRemovedAndLeavesNoGroupValuesAsync()
    {
        var builder = XlsxTestFileBuilder.CreateFullSample();
        builder.PivotFieldGroups = true;
        var source = Save(builder);
        var handler = new XlsxHandler(new XlsxWriter(_ => part => part is not PivotTableCacheDefinitionPart));

        var (output, report) = await ApplyAsync(source, [], handler);

        Assert.Equal(["Pivot"], report.RemovedPivotTables);
        Assert.DoesNotContain("Group Secret", AllText(output.FilePath!), StringComparison.Ordinal);
        Assert.DoesNotContain(EntryNames(output.FilePath!), name => name.Contains("pivotCache", StringComparison.OrdinalIgnoreCase));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Theory]
    [InlineData("T[Old]", "T[New]")]
    [InlineData("SUM(T[Old])+T[Other]", "SUM(T[New])+T[Other]")]
    [InlineData("T[[#This Row],[Old]]", "T[[#This Row],[New]]")]
    [InlineData("T[[#Headers],[Old]]", "T[[#Headers],[New]]")]
    [InlineData("T[[Old]:[Other]]", "T[[New]:[Other]]")]
    [InlineData("T[#All]", "T[#All]")]
    [InlineData("T[@Old]", "T[@New]")]
    [InlineData("[@Old]*2", "[@New]*2")]
    [InlineData("[@[Old]]", "[@[New]]")]
    [InlineData("T[[old]]", "T[[New]]")]
    [InlineData("Sheet1!T[Old]", "Sheet1!T[New]")]
    [InlineData("'My Sheet'!T[Old]", "'My Sheet'!T[New]")]
    [InlineData("\"T[Old]\"&T[Old]", "\"T[Old]\"&T[New]")]
    [InlineData("U[Old]", "U[Old]")]
    [InlineData("[1]Other!A1", "[1]Other!A1")]
    [InlineData("T[Old", "T[Old")]
    [InlineData("1+2", "1+2")]
    public void Rewrite_RenamedColumn_ChangesOnlyThatColumnOfThatTable(string formula, string expected)
    {
        var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Old"] = "New" };

        string result = StructuredReferences.Rewrite(formula, "T", table => string.Equals(table, "T", StringComparison.OrdinalIgnoreCase) ? renames : null);

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("Total $", "T[[Total $]]")]
    [InlineData("A'B", "T[[A''B]]")]
    [InlineData("#1", "T[['#1]]")]
    [InlineData("Plain_1", "T[Plain_1]")]
    public void Rewrite_NewNameWithSpecialCharacters_IsEscapedAndBracketed(string newName, string expected)
    {
        var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Old"] = newName };

        Assert.Equal(expected, StructuredReferences.Rewrite("T[Old]", null, _ => renames));
    }

    [Fact]
    public void Rewrite_WithoutAnyBracket_ReturnsTheSameText()
    {
        Assert.Equal("A1+B2", StructuredReferences.Rewrite("A1+B2", null, _ => throw new InvalidOperationException()));
    }

    // A table "People" (A1:D3) with phone and email columns and a calculated column; a second sheet whose formulas name its columns.
    private static XlsxTestFileBuilder PeopleWorkbook()
    {
        var builder = new XlsxTestFileBuilder
        {
            IncludeCalcChain = false,
            DefinedNamesXml = "<definedName name=\"Phones\">People[Phone]</definedName>",
        };
        var people = builder.AddSheet("People");
        const string Calculated = "People[[#This Row],[Phone]]&People[[#This Row],[Email]]";
        people.AddRow(1, builder.Shared("A1", "Name"), builder.Shared("B1", "Phone"), builder.Shared("C1", "Email"), builder.Shared("D1", "Combined"));
        people.AddRow(2, builder.Shared("A2", "Ann"), builder.Shared("B2", "0912345678"), builder.Shared("C2", "ann@example.com"), XlsxTestFileBuilder.Formula("D2", Calculated, "x"));
        people.AddRow(3, builder.Shared("A3", "Bob"), builder.Shared("B3", "0987654321"), builder.Shared("C3", "bob@example.com"), XlsxTestFileBuilder.Formula("D3", "[@Phone]&\"!\"", "x"));
        people.Tables.Add(new XlsxTestFileBuilder.TableSpec("People", "A1:D3", ["Name", "Phone", "Email", "Combined"], new Dictionary<string, string> { ["Combined"] = Calculated }));
        var report = builder.AddSheet("Report");
        report.AddRow(1, XlsxTestFileBuilder.Formula("A1", "COUNTA(People[Phone])", "2", cachedIsText: false));
        report.AddRow(2, XlsxTestFileBuilder.Formula("A2", "SUM(People[[Phone]:[Email]])", "2", cachedIsText: false));
        report.AddRow(3, XlsxTestFileBuilder.Formula("A3", "People[[#Headers],[Phone]]", "Phone"));
        report.AddRow(4, XlsxTestFileBuilder.Formula("A4", "\"People[Phone]\"&LEN(People[Phone])&People[Name]", "x"));
        report.DataValidations.Add("<dataValidation type=\"list\" sqref=\"B1\"><formula1>People[Phone]</formula1></dataValidation>");
        return builder;
    }

    private static List<string> HeaderTexts(List<TextSegment> segments)
    {
        List<string> texts = [];
        foreach (string cell in (ReadOnlySpan<string>)["A1", "B1", "C1", "D1"])
        {
            texts.Add(CellSegment(segments, "People", cell).Text);
        }

        return texts;
    }

    private static List<string?> ColumnNames(DocumentSource output)
    {
        Dictionary<string, string> parts = PackageText(output.FilePath!);
        string name = Assert.Single(parts.Keys, entry => entry.StartsWith("xl/tables/table", StringComparison.Ordinal) && !entry.Contains("_rels", StringComparison.Ordinal));
        return [.. XDocument.Parse(parts[name]).Descendants(Main + "tableColumn").Select(column => (string?)column.Attribute("name"))];
    }
}
