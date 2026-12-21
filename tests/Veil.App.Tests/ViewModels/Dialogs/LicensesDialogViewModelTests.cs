using Veil.App.Services;
using Veil.App.Tests.ViewModels.Settings;
using Veil.App.ViewModels.Dialogs;
using Xunit;

namespace Veil.App.Tests.ViewModels.Dialogs;

public sealed class LicensesDialogViewModelTests
{
    [Fact]
    public void New_ListsTheLibraries_AndSelectsTheFirst()
    {
        var dialog = new LicensesDialogViewModel(new FakeLicenseTextLoader());

        Assert.NotEmpty(dialog.Entries);
        Assert.Same(dialog.Entries[0], dialog.SelectedEntry);
        Assert.Equal("Giấy phép mã nguồn mở", dialog.Title);
        Assert.False(dialog.IsClosed);
    }

    [Fact]
    public void Entries_EveryOneHasAllTheFields()
    {
        var dialog = new LicensesDialogViewModel(new FakeLicenseTextLoader());

        foreach (LicenseEntry entry in dialog.Entries)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Name), entry.Name);
            Assert.False(string.IsNullOrWhiteSpace(entry.LicenseName), entry.Name);
            Assert.False(string.IsNullOrWhiteSpace(entry.Copyright), entry.Name);
            Assert.False(string.IsNullOrWhiteSpace(entry.FullText), entry.Name);
            Assert.Contains(entry.LicenseName, entry.Subtitle, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Entries_CoverTheLibrariesOfTheProject()
    {
        var dialog = new LicensesDialogViewModel(new FakeLicenseTextLoader());

        string[] names = [.. dialog.Entries.Select(entry => entry.Name)];

        foreach (string expected in new[] { "Avalonia", "CommunityToolkit.Mvvm", "DocumentFormat.OpenXml", "ExcelDataReader", "Microsoft.Extensions.Hosting", "Serilog.Extensions.Hosting", "Serilog.Sinks.File", "System.Security.Cryptography.ProtectedData", "Be Vietnam Pro", "Fluent UI System Icons" })
        {
            Assert.Contains(expected, names);
        }

        Assert.Equal("12.2.1", dialog.Entries.Single(entry => entry.Name == "Avalonia").Version);
        Assert.Equal("Apache-2.0", dialog.Entries.Single(entry => entry.Name == "Serilog.Sinks.File").LicenseName);
        Assert.Equal("OFL-1.1", dialog.Entries.Single(entry => entry.Name == "Be Vietnam Pro").LicenseName);
    }

    [Fact]
    public void Entries_UseTheTextOfTheirLicense_ReadOncePerFile()
    {
        var loader = new FakeLicenseTextLoader();

        var dialog = new LicensesDialogViewModel(loader);

        Assert.Equal("Text of Licenses/MIT.txt", dialog.Entries.Single(entry => entry.Name == "Avalonia").FullText);
        Assert.Equal("Text of Licenses/Apache-2.0.txt", dialog.Entries.Single(entry => entry.Name == "Serilog.Extensions.Hosting").FullText);
        Assert.Equal("Text of Fonts/OFL.txt", dialog.Entries.Single(entry => entry.Name == "Be Vietnam Pro").FullText);
        Assert.Equal(loader.Requested.Count, loader.Requested.Distinct().Count());
    }

    [Fact]
    public void Entries_ATextThatCannotBeRead_GetsANoteInstead()
    {
        var loader = new FakeLicenseTextLoader();
        loader.Failing.Add("Licenses/Apache-2.0.txt");

        var dialog = new LicensesDialogViewModel(loader);

        LicenseEntry serilog = dialog.Entries.Single(entry => entry.Name == "Serilog.Sinks.File");
        Assert.Contains("Không đọc được", serilog.FullText);
        Assert.Equal("Text of Licenses/MIT.txt", dialog.Entries[0].FullText);
    }

    [Fact]
    public void Entries_TheLogosHaveACreditNote()
    {
        var dialog = new LicensesDialogViewModel(new FakeLicenseTextLoader());

        LicenseEntry logos = dialog.Entries.Single(entry => entry.Name.Contains("Word", StringComparison.Ordinal));

        Assert.Contains("svgl.app", logos.FullText, StringComparison.Ordinal);
        Assert.Contains("Microsoft", logos.Copyright, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CloseCommand_ClosesWithTrueAsync()
    {
        var dialog = new LicensesDialogViewModel(new FakeLicenseTextLoader());

        dialog.CloseCommand.Execute(null);

        Assert.True(dialog.IsClosed);
        Assert.True(await dialog.Completion);
    }

    [Fact]
    public async Task AcceptCommand_AndCancel_CloseTheDialogAsync()
    {
        var accepted = new LicensesDialogViewModel(new FakeLicenseTextLoader());
        var cancelled = new LicensesDialogViewModel(new FakeLicenseTextLoader());

        await accepted.AcceptCommand.ExecuteAsync(null);
        cancelled.Cancel();

        Assert.True(await accepted.Completion);
        Assert.False(await cancelled.Completion);
    }

    [Fact]
    public void Dialog_WithoutAnAssetLoader_DegradesToANoteInsteadOfCrashing()
    {
        // The real loader needs the running Avalonia platform, which unit tests do not start.
        var dialog = new LicensesDialogViewModel(new AvaloniaLicenseTextLoader());

        Assert.All(dialog.Entries, entry => Assert.False(string.IsNullOrWhiteSpace(entry.FullText)));
    }

    [Theory]
    [InlineData("Licenses/MIT.txt", "Permission is hereby granted")]
    [InlineData("Licenses/Apache-2.0.txt", "Version 2.0, January 2004")]
    [InlineData("Licenses/Apache-2.0.txt", "END OF TERMS AND CONDITIONS")]
    [InlineData("Fonts/OFL.txt", "SIL OPEN FONT LICENSE Version 1.1")]
    public void AssetFile_IsTheRealLicenseText(string assetPath, string expected)
    {
        string? directory = AppContext.BaseDirectory;
        string? file = null;
        while (directory is not null && file is null)
        {
            string candidate = Path.Combine(directory, "src", "Veil.App", "Assets", assetPath);
            file = File.Exists(candidate) ? candidate : null;
            directory = Path.GetDirectoryName(directory);
        }

        Assert.NotNull(file);
        Assert.Contains(expected, File.ReadAllText(file), StringComparison.OrdinalIgnoreCase);
    }
}
