<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/logo-dark.svg">
  <img src="docs/assets/logo-light.svg" alt="Veil logo" width="112" height="112">
</picture>

# Veil

**Redact personal data in Word and Excel files before you share them. Fully offline.**

[![Platform: Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-B5560F)](#installation)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Avalonia 12](https://img.shields.io/badge/Avalonia-12-12161B)](https://avaloniaui.net/)
[![License: MIT](https://img.shields.io/badge/license-MIT-0F7B0F)](LICENSE)

[Tiếng Việt](README.md) · **English**

[Download](https://github.com/DungTienne/veil/releases) · [Quick start](#quick-start) · [Changelog (Vietnamese)](CHANGELOG.md) · [Report a bug](https://github.com/DungTienne/veil/issues)

<img src="docs/assets/demo.gif" alt="Demo: pick an Excel file, review the values Veil found, export a clean copy, then compare the file before and after" width="860">

</div>

## About

Before you send a file to a partner or paste it into an AI tool, you need to take out the phone numbers, emails, ID numbers and bank accounts. Doing that with Find/Replace is slow, easy to get wrong, and often breaks the formatting.

Veil scans the whole file, lets you review every result, and exports a **new, clean copy with the formatting intact**. Its built-in detection is designed for Vietnamese data.

- **Your original file is never modified.** Changes are only written to a new file.
- **Fully offline.** No network connections, no file uploads, no telemetry.
- **No sensitive values are stored.** Logs contain only file names and counts. Detected values stay in memory for the session.

## Table of contents

- [Features](#features)
- [Installation](#installation)
- [Quick start](#quick-start)
- [What Veil detects](#what-veil-detects)
- [Redaction methods](#redaction-methods)
- [Known limitations](#known-limitations)
- [Configuration](#configuration)
- [Development](#development)
- [Roadmap](#roadmap)
- [Contributing](#contributing)
- [License](#license)

## Features

- **Word and Excel**: `.docx`, `.xlsx` and `.xls`. Drop in files or whole folders and scan several files in parallel.
- **16 built-in data types**. Every result shows why it was detected, its confidence and its context.
- **Custom rules** of 5 kinds: keywords, patterns (including regex), by column, by row condition, and after a label.
- **Review before export**: a phone number that appears 500 times is a single row. Filter, deselect single occurrences, or change the method for one value.
- **Consistent pseudonyms**: the same value always gets the same code across the whole batch, so records can still be matched.
- **Hidden data removal**: author, company, comments, revision history and preview thumbnails, plus optional removal of custom properties and hidden sheets.
- **Post-export check**: Veil rescans the new file and reports anything that is left.
- **`.xlsx` report** that summarizes what was redacted, without the original values.
- **Paste text**: clean a piece of text and copy it into an AI tool, no file needed.
- **Restore after the AI edits**: take the file or answer an AI returns and put the original values back in place of the pseudonyms, keeping every change the AI made. The codes are kept in a password-protected `.veilkey` file.
- **Rule profiles and an allowlist**, stored as JSON that you can import, export and share.

<table>
  <tr>
    <td width="50%"><img src="docs/assets/review.png" alt="Review screen with the list of values and the details of one phone number"></td>
    <td width="50%"><img src="docs/assets/paste-text.png" alt="Paste text screen with the original and the cleaned text"></td>
  </tr>
  <tr>
    <td align="center">Review results</td>
    <td align="center">Paste text</td>
  </tr>
</table>

<sub>Screenshots use fake data only.</sub>

## Installation

You need 64-bit Windows 10 or 11. **No admin rights and no .NET installation required.**

1. Download `Veil-<version>-win-x64.exe` from the [Releases](https://github.com/DungTienne/veil/releases) page.
2. Run it. Veil is portable, so there is no setup step.

> [!NOTE]
> The file is not code-signed yet, so Windows SmartScreen may warn you the first time. Choose **More info** → **Run anyway**.

Each release includes a `.sha256` file so you can verify the download:

```powershell
Get-FileHash .\Veil-<version>-win-x64.exe -Algorithm SHA256
```

## Quick start

The interface is in Vietnamese, so the labels are shown here with a translation.

1. Open Veil and drop files or a folder onto **Làm sạch file** (Clean files). Scanning starts right away.
2. Click **Duyệt kết quả** (Review results) and deselect any values you want to keep.
3. Click **Tiếp tục: Xuất file** (Continue: Export) and export. By default, clean copies go to a `Veil_cleaned` subfolder next to the original.

Only have a piece of text? Open **Dán văn bản** (Paste text), paste it in and copy the result.

## What Veil detects

| Group | Types | Default method |
|---|---|---|
| Contact | Vietnamese phone numbers, emails | Pseudonym |
| Identity documents | Citizen ID (CCCD), legacy ID (CMND), passport, driver's license, tax code, social insurance, health insurance | Full mask |
| Financial | Bank account numbers, payment card numbers | Pseudonym |
| Other | Dates of birth, license plates | Full mask |
| | IP addresses, MAC addresses | Pseudonym |
| | API keys, tokens, private keys, passwords | Label |

Bank accounts, social insurance numbers, driver's licenses and dates of birth are only reported when a keyword appears nearby or in the column header. This avoids confusing them with ordinary numbers.

## Redaction methods

Choose one for each data type:

| Method | `0912345678` becomes |
|---|---|
| Remove | (empty) |
| Full mask | `**********` |
| Partial mask | `091****678` |
| Label | `[SĐT]` |
| Consistent pseudonym | `[SĐT_001]` |
| Fake data in the same format | `0387654321` |

`SĐT` is Vietnamese for "phone number".

## Known limitations

> [!IMPORTANT]
> No automatic tool catches everything. Review the results and check the clean copy before you send it.

- **Names and postal addresses are not detected automatically.** Use a custom rule (by column, keyword or label) for these.
- Text inside images is not read.
- `.xls` files are exported as `.xlsx`. Values and layout are kept, but some visual formatting is lost.
- The interface is only available in Vietnamese for now.
- Restore only works for pseudonyms. Codes inside chart or pivot caches change only when you refresh the data in Office. Saving the key password is Windows-only for now.

## Configuration

| Item | Location |
|---|---|
| Settings | `%APPDATA%\Veil\settings.json` |
| Rule profiles | `%APPDATA%\Veil\profiles\*.json` |
| Logs | `%LOCALAPPDATA%\Veil\logs\` |

Set the `VEIL_DATA_DIR` environment variable to an absolute path to move all of these to another folder, which is handy for testing.

## Development

You need .NET SDK 10.0.400 or later (see [`global.json`](global.json)). Run these from the repository root in PowerShell:

```powershell
git clone https://github.com/DungTienne/veil.git
cd veil
dotnet build Veil.slnx               # warnings are treated as errors
dotnet run --project src/Veil.App    # run the app
.\publish.ps1                        # create publish\Veil.exe (single file, self-contained)
```

Tests run on Microsoft Testing Platform. Filter to the part you are working on:

```powershell
dotnet test --project tests/Veil.Core.Tests --filter-namespace "Veil.Core.Tests.Detection"
dotnet test --project tests/Veil.App.Tests --filter-namespace "Veil.App.Tests.ViewModels.Review"
```

<details>
<summary>Performance tests</summary>

These generate fake files with about 1 million cells and only run when the environment variable is set:

```powershell
$env:VEIL_PERF = '1'
dotnet test --project tests/Veil.Core.Tests -c Release --filter-namespace "Veil.Core.Tests.Performance"
```

Latest measurement on a 16-core machine: an Excel file with 30 sheets × 30,000 rows scans in 4.3 seconds, with a peak of 453 MB of RAM.

</details>

<details>
<summary>Publishing a release</summary>

Set `<Version>` in `src/Veil.App/Veil.App.csproj`, add a section for the version to `CHANGELOG.md`, then push a `vX.Y.Z` tag. The [release workflow](.github/workflows/release.yml) builds, runs all tests, packages the app and creates a draft release with the exe.

</details>

### Architecture

```
src/Veil.Core/   UI-independent core: file I/O, detection, redaction, pipeline
src/Veil.App/    Avalonia application (MVVM)
tests/           Veil.Core.Tests, Veil.App.Tests (fake data only)
docs/            requirements, architecture, conventions, design, decisions
mockups/         HTML mockups of the interface
```

There are three main extension points: `IDocumentHandler` (file formats), `IDetector` (data types) and `IRedactionStrategy` (redaction methods).

Documentation (in Vietnamese): [requirements](docs/requirements.md) · [architecture](docs/architecture.md) · [code conventions](docs/conventions.md) · [UI design](docs/ui-design.md) · [decisions (ADR)](docs/decisions.md) · [progress](docs/progress.md)

## Roadmap

- [ ] Detect Vietnamese names and addresses (offline)
- [ ] Compare two files, and compare a file before and after cleaning
- [ ] More formats: csv, txt, pptx, pdf
- [ ] Command-line mode
- [x] Restore original values from pseudonyms, using a password-protected mapping file
- [ ] macOS

## Contributing

Report bugs and suggest features in [Issues](https://github.com/DungTienne/veil/issues). If you would like to send a pull request, please open an issue to discuss it first and read the [code conventions](docs/conventions.md).

> [!WARNING]
> Do not attach real files or personal data to an issue. Reproduce the problem with fake data instead.

## License

[MIT](LICENSE) © 2026 Lê Dũng Tiến.

Veil uses [Avalonia](https://avaloniaui.net/), [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet), [Open XML SDK](https://github.com/dotnet/Open-XML-SDK), [ExcelDataReader](https://github.com/ExcelDataReader/ExcelDataReader), [Serilog](https://serilog.net/), the [Be Vietnam Pro](https://github.com/bettergui/BeVietnamPro) font and [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons). These components keep their own licenses, listed in the app under **Cài đặt → Giấy phép mã nguồn mở** (Settings → Open-source licenses).
