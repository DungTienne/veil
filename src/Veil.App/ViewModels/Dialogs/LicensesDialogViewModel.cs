using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Veil.App.Resources;
using Veil.App.Services;

namespace Veil.App.ViewModels.Dialogs;

/// <summary>
/// The "open source licenses" dialog: the libraries and resources the application uses, each with its license and the full text,
/// read from files embedded in the application (nothing is fetched). The dialog has no result; it only closes.
/// </summary>
public sealed partial class LicensesDialogViewModel : DialogContentViewModel<bool>
{
    private const string MitText = "Licenses/MIT.txt";
    private const string ApacheText = "Licenses/Apache-2.0.txt";
    private const string FontText = "Fonts/OFL.txt";

    // Copyright lines as written in each project's LICENSE file (checked 2026-12-14); the Serilog LICENSE files leave
    // the line blank, so the holder named in the Serilog READMEs is used.
    private const string DotNetFoundationCopyright = "Copyright (c) .NET Foundation and Contributors";
    private const string SerilogCopyright = "Copyright (c) Serilog Contributors";

    private readonly ILicenseTextLoader _loader;
    private readonly Dictionary<string, string> _texts = new(StringComparer.Ordinal);

    /// <summary>Initializes the dialog and reads the texts.</summary>
    /// <param name="loader">Reads the embedded texts.</param>
    public LicensesDialogViewModel(ILicenseTextLoader loader)
    {
        ArgumentNullException.ThrowIfNull(loader);

        _loader = loader;
        Entries =
        [
            // Versions are those of Directory.Packages.props.
            new LicenseEntry("Avalonia", "12.2.1", "MIT", "Copyright (c) AvaloniaUI OÜ", "https://avaloniaui.net", Text(MitText)),
            new LicenseEntry("CommunityToolkit.Mvvm", "8.4.2", "MIT", DotNetFoundationCopyright, "https://github.com/CommunityToolkit/dotnet", Text(MitText)),
            new LicenseEntry("DocumentFormat.OpenXml", "3.5.1", "MIT", DotNetFoundationCopyright, "https://github.com/dotnet/Open-XML-SDK", Text(MitText)),
            new LicenseEntry("ExcelDataReader", "3.9.0", "MIT", "Copyright (c) 2014-2026 ExcelDataReader contributors", "https://github.com/ExcelDataReader/ExcelDataReader", Text(MitText)),
            new LicenseEntry("Microsoft.Extensions.Hosting", "10.0.16", "MIT", DotNetFoundationCopyright, "https://github.com/dotnet/runtime", Text(MitText)),
            new LicenseEntry("Serilog.Extensions.Hosting", "10.0.0", "Apache-2.0", SerilogCopyright, "https://serilog.net", Text(ApacheText)),
            new LicenseEntry("Serilog.Sinks.File", "8.0.0", "Apache-2.0", SerilogCopyright, "https://serilog.net", Text(ApacheText)),
            new LicenseEntry("System.Security.Cryptography.ProtectedData", "10.0.16", "MIT", DotNetFoundationCopyright, "https://github.com/dotnet/runtime", Text(MitText)),
            new LicenseEntry("Be Vietnam Pro", null, "OFL-1.1", "Copyright 2021 The Be Vietnam Pro Project Authors", "https://github.com/bettergui/BeVietnamPro", Text(FontText)),
            new LicenseEntry("Fluent UI System Icons", null, "MIT", "Copyright (c) 2020 Microsoft Corporation", "https://github.com/microsoft/fluentui-system-icons", Text(MitText)),
            new LicenseEntry(Strings.Licenses_Logos_Name, null, Strings.Licenses_Logos_License, Strings.Licenses_Logos_Copyright, "https://svgl.app", Strings.Licenses_Logos_Text),
        ];
        SelectedEntry = Entries[0];
        CloseCommand = new RelayCommand(() => Close(true));
    }

    /// <inheritdoc />
    public override string Title => Strings.Licenses_Title;

    /// <inheritdoc />
    // Wide enough for the 80-column license texts next to the 240 px list, so they rarely need horizontal scrolling.
    public override double MaxWidth => 1040;

    /// <summary>Gets the libraries and resources, in the order of the list.</summary>
    public IReadOnlyList<LicenseEntry> Entries { get; }

    /// <summary>Gets or sets the entry whose full text is shown; the first one at the start.</summary>
    [ObservableProperty]
    public partial LicenseEntry SelectedEntry { get; set; }

    /// <summary>Gets the command of the close button; the dialog ends with <c>true</c>.</summary>
    public IRelayCommand CloseCommand { get; }

    /// <inheritdoc />
    protected override Task AcceptAsync()
    {
        Close(true);
        return Task.CompletedTask;
    }

    // Texts are shared by many entries, so each file is read once. A file that cannot be read gives a note instead of a crash.
    private string Text(string assetPath)
    {
        if (_texts.TryGetValue(assetPath, out string? text))
        {
            return text;
        }

        try
        {
            text = _loader.Load(assetPath);
        }
        catch (Exception exception) when (exception is IOException or FileNotFoundException or UnauthorizedAccessException or ArgumentException or KeyNotFoundException or InvalidOperationException)
        {
            text = string.Empty;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            text = Strings.Licenses_TextMissing_Text;
        }

        _texts[assetPath] = text;
        return text;
    }
}
