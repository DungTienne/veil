# Kiến trúc & tech stack

> Trạng thái: **Đã chốt (2026-12-11)**
> Mọi thay đổi ở đây phải có ADR tương ứng trong `decisions.md`.

## 1. Tech stack
| Thành phần | Lựa chọn | Phiên bản | ADR |
|---|---|---|---|
| Ngôn ngữ / runtime | C# 14 / .NET 10 (LTS) | SDK 10.0.4xx (máy dev: 10.0.403) | ADR-001 |
| Giao diện | Avalonia UI + `Avalonia.Themes.Fluent` (giao diện kiểu Windows 11) | 12.2.1 | ADR-001 |
| MVVM | CommunityToolkit.Mvvm | 8.4.2 | ADR-001 |
| Bảng dữ liệu lớn | `Avalonia.Controls.DataGrid` (cùng phiên bản Avalonia) - kiểm tra lại lúc khởi tạo | 12.2.x | ADR-001 |
| Đọc/ghi docx, xlsx | DocumentFormat.OpenXml (Open XML SDK, MIT) | 3.5.1 | ADR-002 |
| Đọc xls | ExcelDataReader (MIT) | 3.9.0 | ADR-004 |
| Nhận diện | `System.Text.RegularExpressions` với `[GeneratedRegex]` (source generator) | có sẵn .NET 10 | ADR-003 |
| Lưu cấu hình / profile | File JSON (`System.Text.Json`), không database | có sẵn | ADR-006 |
| Test | xunit.v3 trên Microsoft Testing Platform (`global.json` → `test.runner`) + coverlet.MTP (độ phủ) | 4.0.4 / 10.1.1 | - |
| Đóng gói | `dotnet publish` self-contained, single-file, `win-x64`, portable (không installer), ReadyToRun + nén; `publish.ps1` + profile `win-x64.pubxml` | - | ADR-005, ADR-015 |
| Quản lý package | Central Package Management (`Directory.Packages.props`) | - | - |

> Phiên bản ghi "x" = dùng bản patch mới nhất của dòng đó tại lúc khởi tạo project, rồi ghi số chính xác vào đây.

### Thư viện phụ đã dùng
| Thư viện | Mục đích | Thêm ở phần việc |
|---|---|---|
| Be Vietnam Pro (font, SIL OFL 1.1) | Font giao diện, nhúng làm `AvaloniaResource` (ADR-009) | Khởi tạo App |
| Fluent UI System Icons (MIT) | Icon giao diện (path geometry) (ADR-009) | Khởi tạo App |
| Microsoft.Extensions.Hosting 10.0.16 (giữ dòng 10, không dùng 11.x) | Generic Host: DI, logging, cấu hình cho App (theo skill desktop-mvvm). Người dùng đồng ý 2026-12-11 | Khởi tạo project |
| Serilog.Extensions.Hosting 10.0.0 + Serilog.Sinks.File 8.0.0 | Ghi log ra file theo ngày, giữ 7 file, cấu hình bằng code (ADR-012) | #7 App shell |
| Microsoft.Extensions.Logging.Abstractions 10.0.16 | `ILogger<T>` trong Core (BatchRunner, ApplyService, stores), cùng dòng với Hosting | #14 Pipeline lô |
| System.Security.Cryptography.ProtectedData 10.0.16 (Microsoft, MIT) | Lưu mật khẩu khôi phục bằng Windows DPAPI, chỉ dùng trong App sau interface `ISecretStore` (ADR-019) | #24 Khôi phục |

### Skills cho stack
Cài **trong dự án** (`.claude/skills/`) ngày 2026-12-11. Tài liệu dự án luôn được ưu tiên hơn hướng dẫn của skill. Cài lại: chạy lệnh trong cột "Lệnh cài" tại thư mục gốc repo.
| Phần | Skill | Nguồn | Lệnh cài | Phạm vi cài | Ngày |
|---|---|---|---|---|---|
| UI (Avalonia, MVVM) | `desktop-mvvm` | codewithmukesh/dotnet-agent-kit | `npx skills add codewithmukesh/dotnet-agent-kit@desktop-mvvm -a claude-code -y` | project | 2026-12-11 |
| Core (hiệu năng .NET) | `analyzing-dotnet-performance` | dotnet/skills (Microsoft) | `npx skills add dotnet/skills@analyzing-dotnet-performance -a claude-code -y` | project | 2026-12-11 |
| Test (xUnit) | `csharp-xunit` | github/awesome-copilot | `npx skills add github/awesome-copilot@csharp-xunit -a claude-code -y` | project | 2026-12-11 |
| Test giao diện desktop | `agent-desktop`, `agent-desktop-windows` | vercel-labs/agent-desktop | `npx skills add vercel-labs/agent-desktop@agent-desktop -a claude-code -y` (+ `@agent-desktop-windows`) và CLI `npm install -g agent-desktop` (v1.4.1) | skill: project; CLI: global | 2026-12-11 |
| Test trình duyệt | không dùng agent-browser (app không phải web) | | | | 2026-12-11 |

Đã cân nhắc và loại: `github/awesome-copilot@dotnet-best-practices` (ép MSTest, Semantic Kernel), các skill "Zafiro" (kéo framework khác), skill OpenXML (< 30 lượt cài).
Lưu ý: agent-desktop đọc cây UI Automation → control Avalonia cần `AutomationProperties.Name` rõ ràng để test được (ghi vào conventions).

## 2. Tổng quan kiến trúc

Ứng dụng desktop 1 tiến trình, tách 2 tầng (ADR-003):

```mermaid
flowchart LR
  subgraph App["Veil.App (Avalonia, MVVM)"]
    V[Views XAML] --> VM[ViewModels]
  end
  subgraph Core["Veil.Core (không phụ thuộc UI)"]
    P[Pipeline: Scan / Apply / Batch]
    H[IDocumentHandler<br/>Docx · Xlsx · Xls · PlainText]
    D[IDetector<br/>16 loại có sẵn: Phone · Email · CitizenId · ... · Secret<br/>Keyword · Pattern · Column · RowCondition · Label]
    R[IRedactionStrategy<br/>Remove · MaskAll · MaskPartial · Label · Pseudonym · Fake]
    M[MetadataCleaner]
    RS[Restoration<br/>RecoveryKey · TokenMatcher · RestoreService]
    S[ProfileStore JSON]
  end
  VM --> P
  P --> H
  P --> D
  P --> R
  P --> M
  VM --> RS
  RS --> H
  VM --> S
  H -->|đọc chỉ-đọc| SRC[(File gốc)]
  H -->|ghi| OUT[(File mới _cleaned)]
```

**Mô hình trung gian chung:** mọi handler chuyển file về chuỗi `TextSegment` (đoạn chữ + `Location`). Detector chỉ làm việc trên `TextSegment`, không biết định dạng file. Phase 2 (so sánh) dùng lại đúng `Extract()` này.

```
IDocumentHandler                                   // ADR-011
  Type                                             → DocumentType (Docx/Xlsx/Xls/PlainText)
  ExtractAsync(DocumentSource source, ct)          → IAsyncEnumerable<TextSegment>   // streaming
  ApplyAsync(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, ct)
                                                   // ghi vào stream do ApplyService mở (file tạm); source chỉ mở để đọc
IDetector
  Detect(TextSegment)                              → IEnumerable<Finding>
IRedactionStrategy
  Method                                           → RedactionMethod
  Replace(Finding, PseudonymMap)                   → string
```
`DocumentSource` = file (`FromFile`, loại suy từ đuôi) hoặc chuỗi trong bộ nhớ (`FromText`, cho F18).

## 3. Cấu trúc thư mục
```
veil/                              # repo GitHub DungTienne/veil (thư mục local: clean-private-data)
├── Veil.slnx
├── Directory.Build.props          # cấu hình chung: net10.0, Nullable, TreatWarningsAsErrors...
├── Directory.Packages.props       # phiên bản package tập trung
├── publish.ps1                    # đóng gói portable → publish\Veil.exe (ADR-015; publish/ nằm trong .gitignore)
├── README.md, README.en.md        # giới thiệu repo (tiếng Việt, tiếng Anh; sửa một bản thì sửa cả bản kia)
├── LICENSE                        # giấy phép MIT
├── docs/assets/                   # logo, ảnh chụp và GIF dùng trong README (chỉ dữ liệu giả)
├── CHANGELOG.md                   # thay đổi theo phiên bản (Keep a Changelog, tiếng Việt; ADR-016)
├── .github/workflows/release.yml  # tag v* → kiểm tra + toàn bộ test + publish → Release nháp (ADR-016)
├── src/
│   ├── Veil.Core/
│   │   ├── Model/                 # TextSegment, Location, Finding, Rule, Profile, Job, Report; FindingKind (16 loại có sẵn + Custom), FindingCategory (Contact/Identity/Finance/Other/Custom), FindingKinds (`CategoryOf`, `BuiltInOrder` dùng chung cho hiển thị và bộ mặc định, `IsNumeric`; ADR-017)
│   │   ├── Documents/             # IDocumentHandler + Docx/, Xlsx/, Xls/, PlainText/. Xlsx/CellContent (đọc chữ của ô, dùng chung cho reader và writer): `CellTextKind.Date` = ô số định dạng ngày đọc thành `dd/MM/yyyy` (có `date1904`); chỉ phát đoạn khi tiêu đề cột khớp từ khóa ngày sinh/năm sinh (`DateOfBirthDetector.IsBirthDateHeader`), mọi nơi khác coi như `None`; ô bị sửa thành ô chữ, ô không sửa giữ ô số
│   │   ├── Detection/             # IDetector, Phone/Email/CitizenId/LegacyIdDetector + (plan 22) PaymentCard/BankAccount/TaxCode/Passport/SocialInsurance/HealthInsurance/DriverLicense/DateOfBirth/LicensePlate/IpAddress/MacAddress/SecretDetector, `BuiltInDetectors.Create(rules, timeProvider?)` (mỗi quy tắc có sẵn bật → một detector), Allowlist (so khớp theo `ValueKey` từng loại), ContextKeywords (mỗi loại một tập từ khóa; khớp trong 30 ký tự trước hoặc tiêu đề cột, lọc nhanh bằng `SearchValues`), hàm kiểm tra dùng chung: Luhn, TaxCodeChecksum, PaymentCardNumber (đầu số + độ dài + Luhn; BankAccountDetector dùng để bỏ số thẻ hợp lệ), VietnamDate (ngày/tháng/năm số và chữ), TextNormalizer (`Fold` bỏ dấu, `TryFold` bằng bảng tra không cấp phát); quy tắc riêng: Keyword/Pattern/LabelDetector, Column/RowConditionDetector (xlsx, HeaderMatcher), CustomRuleDetectors, CustomRuleValidator, ComposedText (khớp văn bản tổ hợp)
│   │   ├── Redaction/             # IRedactionStrategy + strategies, PseudonymMap; Masking (che một phần theo loại), DefaultLabels (nhãn mặc định 16 loại), FakeValueGenerator (dữ liệu giả theo loại: Luhn, số kiểm tra MST, dải IP tài liệu...), SecretPrefixes (tiền tố khóa API, giữ lại khi che/giả)
│   │   ├── Metadata/              # F10: MetadataCleaner (sau apply, trên stream file xuất), MetadataOptions, MetadataReport, PackagePropertiesCleaner, Docx/XlsxMetadataCleaner, AuthorAliases, StreamingPartRewriter (lọc part lớn bằng OpenXmlReader/Writer)
│   │   ├── Pipeline/              # Scanner (detector + chồng lấn qua `OverlapResolver` + ngoại lệ; trùng khít thì đoạn có từ khóa/tiêu đề cột thắng trước tin cậy và thứ tự quy tắc, ADR-017), EditBuilder, TextCleaner (F18); BatchRunner (quét lô song song, PauseGate, tham số `skip` bỏ file đang chờ, ScanJob/FileScanResult/FileStamp), InputFileCollector (mở rộng thư mục đệ quy, bỏ `~$`/ẩn/`Veil_cleaned`, bỏ trùng, đếm file không hỗ trợ → CollectedInputFiles), ApplyService (xuất + metadata + F20, OutputPathResolver, ExportRequest/ExportResult, ghi đè cách xử lý theo `ValueGroupKey`), ReplacementPlanner (dùng chung cho xuất và xem trước), ReviewPreview (kết quả xem trước từng nhóm giá trị, số mã giả khớp lúc xuất), ValueGroupKey (khóa gom Kind + RuleId + giá trị chuẩn hóa), FindingContextBuilder, ReportBuilder + ReportWriter (báo cáo xlsx, chuỗi qua IReportText)
│   │   ├── Restoration/           # (plan 24, ADR-019) RecoveryKey (mã → cách viết đầu tiên + kiểu ô gốc), RecoveryKeyCipher (AES-GCM + PBKDF2-SHA256), RecoveryKeyStore (`keys/*.veilkey`: liệt kê, lưu nguyên tử, nhập, xuất, xóa), TokenMatcher (khớp đúng / khớp mềm / mã lạ, chỉ nhãn có trong khóa), TextRestorer (văn bản, F19), RestoreService (file qua handler sẵn có, chỉ sửa node chữ)
│   │   └── Profiles/              # ProfileStore, SettingsStore + AppSettings (JSON, ghi nguyên tử qua AtomicFile, tiếng Việt không escape); ProfileErrorCode (+ WriteFailed, plan 18); DefaultProfile (`Create` + `CreateBuiltInRule(kind)`: id `builtin.<kebab>`, cách xử lý mặc định theo nhóm), BuiltInRuleUpgrade (`AddMissing(profile)` → (profile, số loại đã thêm); `ProfileStore` gọi khi nạp, ghi lại nguyên tử, lỗi ghi chỉ log, và khi nhập file; kết quả mang `AddedBuiltInKinds`; plan 22)
│   └── Veil.App/      # Avalonia: Views/ (+Converters/, Behaviors/, Controls/), ViewModels/, ViewModels/Review/ (màn Duyệt: ReviewViewModel + ReviewViewModelFactory, ReviewSession, ValueGroup/Occurrence/ReviewFileItem/ReviewTile VM (ô lọc `ReviewTileKind`: Tất cả, SĐT, Email, Giấy tờ, Tài chính, Khác, Quy tắc riêng, Tin cậy TB), LocationFormatter, EvidenceFormatter), ViewModels/KindChip + ProfileSummaryFormatter (chip và tóm tắt theo nhóm; plan 22), ViewModels/Export/ (màn Xuất: ExportViewModel + ExportViewModelFactory, ExportFileRowViewModel, RemainingFindingViewModel, OutputFolderChoice), ViewModels/Rules/ (màn Quy tắc: RulesViewModel, BuiltInRuleGroup (4 mục theo nhóm, plan 22)/BuiltInRuleRow/CustomRuleRow/AllowlistEntry VM, RuleEditorViewModel - form modal), ViewModels/Settings/ (màn Cài đặt: SettingsViewModel, ThemeChoice; plan 19), ViewModels/Dialogs/ (DialogContentViewModel<TResult>, PromptDialogViewModel, LicensesDialogViewModel + LicenseEntry), Views/Dialogs/ (RuleEditorView, PromptDialogView, LicensesDialogView), Services/ (ISettingsService (cài đặt dùng chung cả app, mọi đọc/ghi settings của App đi qua đây; `Current`, `UpdateAsync` trả false khi ghi lỗi và giữ giá trị cũ, sự kiện Changed(Old, New) trên UI thread; plan 19), AppPaths (thư mục dữ liệu/log, `VEIL_DATA_DIR`, ADR-014), ILicenseTextLoader, IActiveProfileService (bộ quy tắc đang dùng chung cả app, mọi ghi profile của App đi qua đây; sự kiện CurrentChanged Selected/Edited + nguồn Editor/Review, NamesChanged; `PendingUpgrade` (`ProfileUpgradeNotice(ProfileName, AddedKinds)`) + `PendingUpgradeChanged` + `DismissUpgrade()`: bộ vừa được nâng cấp khi nạp/chọn được báo một lần, nhập file báo qua `ProfileOperationResult.AddedBuiltInKinds`; plan 22), IThemeService (áp `ThemePreference` lúc khởi động và khi settings đổi), IClipboardService (thử lại khi clipboard bận), INavigationService, IFilePickerService (chọn file/thư mục, lưu file), IShellService (mở file, mở thư mục, chọn sẵn file trong Explorer), IDialogService (ConfirmAsync + ShowAsync nội dung tùy ý qua DataTemplate) → DialogHostViewModel + Views/Controls/DialogHost (modal phủ MainWindow, một hộp mỗi lúc), SafeExceptionEnricher), Resources/ (Strings.resx, Tokens/Typography/Icons/NavRail/Components.axaml), Assets/Fonts/, Assets/Licenses/ (MIT, Apache-2.0), Assets/veil.ico (icon exe + cửa sổ), Properties/PublishProfiles/win-x64.pubxml (ADR-015)
├── tests/
│   ├── Veil.Core.Tests/           # + Performance/ (test hiệu năng, chỉ chạy khi VEIL_PERF=1; sinh file giả lớn, gồm bộ ghi BIFF8 tối thiểu)
│   ├── Veil.App.Tests/            # test ViewModel (ADR-013); + Performance/ (màn Duyệt 100k phát hiện)
│   └── TestFiles/                 # file docx/xlsx/xls mẫu với dữ liệu GIẢ
├── docs/
└── mockups/
```
Sau MVP: `src/Veil.Cli/` (F17), `Core/Compare/` (Phase 2), `Documents/Pptx|Pdf` (F15), `Detection/Ner/` (F12).

## 4. Data model (trong bộ nhớ, không có database)
| Đối tượng | Trường chính |
|---|---|
| `Location` | abstract record: `DocumentId` + dữ liệu có cấu trúc theo loại file (`TextLocation`: SegmentIndex; `XlsxLocation` (cả file .xls): SheetIndex, SheetName, `XlsxPart` (Cell/Formula/Note/ThreadedComment/HeaderFooter/Drawing/Chart/DataValidation/Hyperlink/AltText/SmartArt), CellReference, Index - quy ước Index ở XML doc (HeaderFooter: `3 × slot + vùng`, vùng 0 trái/1 giữa/2 phải); `DocxLocation`: `DocxPart` (Body/Header/Footer/Footnote/Endnote/Comment/Glossary/Chart/SmartArt/CustomXml), PartIndex, Paragraph, `DocxContent` (Paragraph/DeletedText/FieldCode/HyperlinkTarget/HyperlinkTooltip/AltDescription/AltTitle), Index, `DocxTableCell?` (Table, Row, Column), InTextBox - quy ước ở XML doc). **Không** chứa chuỗi hiển thị - App tự tạo (`Sheet3!B120`, `Trang/đoạn 15`) (ADR-011) |
| `TextSegment` | Location, Text, Context? (ngữ cảnh lân cận cho detector dùng từ khóa, vd. tiêu đề cột), Row? (xlsx: các ô giá trị cùng dòng có tiêu đề, kiểu `RowCell(Header, Text)`, dùng chung cho mọi segment của dòng; so sánh bằng theo từng ô) |
| `Finding` | record bất biến: Location, Start, Length, Kind (`FindingKind`: Phone/Email/CitizenId/LegacyId, BankAccount/PaymentCard/TaxCode/Passport/SocialInsurance/HealthInsurance/DriverLicense/DateOfBirth/LicensePlate/IpAddress/MacAddress/Secret, Custom; lưu JSON dạng chuỗi nên file cũ không vỡ; `FindingKinds.CategoryOf(kind)` cho nhóm), Value, Confidence (Medium/High), RuleId?; thuộc tính `Evidence` (cờ Format/ContextKeyword/ColumnHeader/CustomRule, detector gán) và `Context` (`FindingContext`: ≤ 40 ký tự trước/sau + cờ bị cắt, `Scanner` gán, chỉ trong RAM). `ToString()` che Value và không in Context. Trạng thái duyệt nằm ở tầng duyệt, Id do pipeline gán (ADR-011) |
| `OriginalCell` | (plan 24) Kind (`OriginalCellKind` Number/Date) + RawValue (giá trị thô trong XML, ngày là số serial). `TextSegment.Cell` do `WorksheetReader` gán cho ô số/ngày; `Finding.Cell` do `Scanner` gán khi kết quả phủ cả đoạn; `ToString` không in RawValue |
| `TextEdit` | Location, Start, Length, Replacement - một thay thế đã duyệt gửi cho `ApplyAsync`. (plan 24) `RestoredCell` (`OriginalCell?`, tùy chọn): `WorksheetWriter` ghi lại ô số `<v>RawValue</v>` giữ thuộc tính `s` khi đó là edit duy nhất phủ cả ô; giá trị không phải số hữu hạn hoặc ô tiêu đề bảng → ghi chữ. `ToString` không in Replacement |
| `Rule` | abstract record đa hình (JSON `"type"`): Id, Name, Enabled, Redaction (`RedactionOptions`: Method + Label?). Con: `BuiltInRule`(Kind), `KeywordRule`(Values, CaseSensitive=false, WholeWord=true), `PatternRule`(Pattern, IsRegex), `ColumnRule`(HeaderContains), `RowConditionRule`(ColumnHeader, Value), `LabelRule`(Labels, End, WordCount) |
| `Profile` | SchemaVersion, Name, Rules, Allowlist (`AllowlistEntry`: Value, Note?). Mặc định: `DefaultProfile.Create(name)` (16 `BuiltInRule` theo `FindingKinds.BuiltInOrder`, cách xử lý theo nhóm). Bộ cũ thiếu loại nào thì `BuiltInRuleUpgrade.AddMissing` thêm quy tắc đó (bật, cách xử lý mặc định) khi nạp/nhập; `SchemaVersion` không đổi. Lưu JSON (`ProfileJsonContext`, source-gen) tại `%APPDATA%\Veil\profiles\` qua `ProfileStore` (khớp theo Name trong file, không phân biệt hoa/thường; lỗi dự kiến trả `ProfileErrorCode`) |
| `MetadataOptions` | Enabled (công tắc tổng), Authors, CompanyManager, Comments, CustomProperties, UnhideSheets; `Default` = bật tổng + 3 mục đầu (F10). Lưu trong `AppSettings.Metadata` |
| `MetadataReport` | số mục đã xóa theo `MetadataCategory` (Authors, CompanyManager, Comments, CustomProperties, HiddenSheets, Thumbnail, RevisionLog, DocumentInfo, Paths, DatesAndHistory) + Total; không chứa giá trị |
| `PseudonymMap` | (nhãn, giá trị chuẩn hóa `ValueKey`) → mã giả (`[SĐT_001]`) và (loại, giá trị) → dữ liệu giả; dùng chung cho cả lô, gán trên một luồng theo thứ tự file → vị trí (không an toàn đa luồng); `IsGenerated` cho F20; chỉ tồn tại trong bộ nhớ (MVP). Strategy tạo qua `RedactionStrategies.Create(RedactionOptions)`. Từ plan 24 nhớ thêm cách viết gặp đầu tiên và kiểu ô gốc (số/ngày) của mỗi mã để tạo `RecoveryKey` khi xuất có bật khôi phục |
| `RecoveryKey` | (plan 24) Id, CreatedAt, tên file nguồn, các mục (mã giả → giá trị gốc dạng chữ + kiểu ô gốc số/ngày nếu có). Lưu `<id>.veilkey`: header 71 byte (magic, phiên bản, id, ngày tạo, số mã, PBKDF2-SHA256 600.000 vòng, salt, nonce) làm associated data + ciphertext JSON (`RecoveryEntry`: Original + `OriginalCell?`) + tag; `RecoveryKeyStore` trả `RecoveryKeyErrorCode` (Corrupted/NewerVersion/WrongPassword/InvalidPassword/NotFound/AlreadyExists/DestinationExists/IoError), nhập/xuất không ghi đè; in ra không lộ giá trị (ADR-019). `ExportOptions.EnableRecovery` → `ExportResult.RecoveryKey` (chỉ mã của file xuất thành công); `ReviewPreview.Compute(..., forcePseudonyms)` cho xem trước giống lúc xuất |
| `AppSettings` | Theme, MaxParallelFiles (null = min(CPU-1, 4)), OutputFolder (`Veil_cleaned` cạnh gốc / cạnh gốc / tùy chọn) + CustomOutputFolder, FileNameSuffix `_cleaned`, VerifyAfterExport, Metadata, HideValuesInReview, LastProfileName, RecentFiles (`RecentFile`: đường dẫn file gốc + thời điểm, tối đa 10, mới nhất trước; plan 17). `SettingsStore.UpdateAsync` đọc-sửa-ghi tuần tự |
| `ScanJob` / `FileScanResult` | kết quả quét lô: Profile, từng file (Path, Source?, `FileStamp`, trạng thái, mã lỗi, Findings theo thứ tự xác định, sheet, sheet không có dòng tiêu đề, `XlsLostContent`), quy tắc lỗi, regex quá giờ. In ra không lộ giá trị |
| `ExportRequest` / `ExportResult` | đầu vào xuất (file + finding đã duyệt + `ExportOptions` + `Overrides` theo `ValueGroupKey`, tùy chọn) / kết quả từng file (`FileExportResult`: đường dẫn đích, số thay, số bỏ qua, `Verification` (Clean/Remaining + SkippedFound), `MetadataReport`, báo cáo handler) |
| `JobReport` / `FileReport` / `ReportLocation` / `ReportWarning` | báo cáo (F06): đếm theo loại × file, giá trị khác nhau, cảnh báo, vị trí từng chỗ thay; **không chứa giá trị gốc hay giá trị mới** |

## 5. API
Không có API mạng (app offline). Ranh giới giữa App và Core là các interface ở mục 2.

## 6. Luồng chính
**Quét → duyệt → xuất (F01-F10):**
1. Người dùng kéo thả hoặc chọn file/thư mục (F01, F09) và profile (F08). `CleanFilesViewModel` gom file bằng `InputFileCollector` (luồng nền) rồi **quét ngay**; quét theo "lượt" nối tiếp (file thêm trong lúc quét vào lượt sau); tiến độ về luồng UI qua `SynchronizationContext.Post`; giữ `FileScanResult` từng file + profile đã dùng cho bước duyệt (#16).
2. `BatchRunner` tạo hàng đợi file; chạy song song tối đa N file (N = min(CPU-1, 4), chỉnh được) (ADR-007).
3. Mỗi file: handler mở **chỉ đọc** (`FileAccess.Read`, `FileShare.Read`); xlsx: quét các sheet song song, mỗi luồng tự mở package chỉ đọc; đọc worksheet bằng `OpenXmlReader` (streaming).
4. `TextSegment` → các detector → `Finding`; lọc whitelist (F07); gom nhóm theo `ValueGroupKey` trên cả lô để hiển thị (F05): `ReviewViewModel` (App, `ViewModels/Review/`) giữ quyết định theo giá trị + từng vị trí, ghi đè cách xử lý, "Luôn bỏ qua" lưu ngay vào allowlist qua `IActiveProfileService.UpdateAsync` (nguồn Review, không làm màn Làm sạch báo "cần quét lại"), xem trước bằng `ReviewPreview`; `BuildExportRequest(ExportOptions, invalidRules, timedOutRuleIds)` cho bước Xuất (giữ cảnh báo quy tắc cho báo cáo).
5. Người dùng duyệt. Kết quả gửi về Core dạng danh sách edit đã duyệt.
6. `ApplyService`: gán mã giả theo **thứ tự xác định** (thứ tự file → vị trí) để kết quả lặp lại được; handler ghi file mới vào file tạm cùng thư mục đích, xong mới đổi tên thành `<ten>_cleaned.<ext>` (ghi tuần tự trong 1 file). Sau khi handler ghi xong, `MetadataCleaner.CleanAsync(stream, type, options)` xóa metadata (F10) trên chính file tạm (ảnh xem trước + nhật ký sửa Excel luôn xóa).
   - Với xlsx/xls, khi bật metadata, `XlsxWriter` áp `XlsxSheetCleanup` ngay lúc ghi từng worksheet: bỏ liên kết máy in, bỏ ẩn dòng/cột. Sau đó `CleanAsync(..., shownByWriter, ct)` bỏ qua ghi lại các worksheet đó, trừ sheet có note bị xóa và chart sheet (ADR-018).
7. F20: nếu bật, quét lại file tạm bằng cùng profile (bỏ giá trị Veil sinh qua `PseudonymMap.IsGenerated`); giá trị người dùng đã bỏ qua đếm riêng. File xlsx được quét lại song song theo sheet qua `XlsxHandler.CreateSheetReader` → `XlsxSheetReader`: bảng chuỗi dùng chung chỉ nạp một lần, mỗi sheet tự mở package chỉ đọc. Số sheet chạy cùng lúc do `ExportOptions.MaxParallelSheets` quyết định (mặc định như lúc quét), dùng chung cho mọi file đang xuất. Kết quả được nối theo thứ tự sheet, nên giống hệt bản quét tuần tự (plan 23). Rồi `File.Move` sang tên thật (trùng → thêm số).
8. `ReportBuilder` → `JobReport`; `ReportWriter` ghi xlsx (3 sheet) khi người dùng bấm Lưu báo cáo; chuỗi do App cấp qua `IReportText` (`ReportText`, Strings.resx). Màn Xuất (`ExportViewModel`, plan 17): tùy chọn lưu ngay vào settings (`UpdateAsync`), chạy `ExportAsync` trên luồng nền với tiến độ từng file, Hủy giữ file đã xong; xong thì giữ `JobReport` trong RAM, ghi "Gần đây" cho file đã xuất, mở file/thư mục qua `IShellService`. App đăng ký mọi dịch vụ Core bằng `AddVeilCore` (`Services/ServiceCollectionExtensions.cs`).

**Quy tắc (F02-F04, F07, F08, plan 18):** `RulesViewModel` sửa bộ đang dùng qua `IActiveProfileService` (lưu ngay mỗi thay đổi; hàm sửa chạy trên bản đang lưu nên không ghi đè thay đổi nơi khác; lỗi → trả giá trị cũ). Form quy tắc `RuleEditorViewModel` (modal qua `IDialogService.ShowAsync`) kiểm tra bằng `CustomRuleValidator`, nhãn tự sinh `RuleLabel.FromName`, id `RuleIds.NewCustomId`, ô "Thử với văn bản" gọi `RulePreview.Find` (Core, chỉ quy tắc đó, vị trí trong văn bản gốc, chỉ trong RAM). Bộ bị sửa: màn Làm sạch giữ kết quả cũ + `IsProfileStale` ("Quét lại"); màn Dán văn bản `TextCleaner.UpdateProfile` rồi làm sạch lại.

**Nâng cấp bộ quy tắc cũ (plan 22, ADR-017):** `ProfileStore.LoadAsync` chạy `BuiltInRuleUpgrade.AddMissing` trên bộ vừa đọc; thiếu loại nào thì thêm quy tắc bật sẵn, ghi lại nguyên tử một lần (lỗi ghi → log, bộ vẫn dùng được) và trả `ProfileLoadResult.AddedBuiltInKinds`. `ActiveProfileService` ghi `PendingUpgrade` khi khởi động/chọn bộ có loại mới; `CleanFilesViewModel` hiện InfoBar một lần (nút "Mở Quy tắc" điều hướng và gọi `DismissUpgrade`, nút đóng chỉ gọi `DismissUpgrade`). Nhập file cũng được nâng cấp; `ProfileOperationResult.AddedBuiltInKinds` cho màn Quy tắc hiện thông báo.

**Cài đặt (plan 19):** `Program` đọc settings đồng bộ trước khi tạo `App` rồi nạp sẵn vào `SettingsService`; `App` áp theme trước khi mở `MainWindow` (không nháy). `SettingsViewModel` lưu ngay mỗi thay đổi qua `ISettingsService.UpdateAsync` (hậu tố sau 0,4 giây ngừng gõ, hậu tố không hợp lệ không lưu), lỗi → hiện lại giá trị đã lưu + InfoBar; nghe `Changed` để cập nhật khi màn Xuất/Khôi phục đổi settings. Màn Làm sạch đọc số luồng ở đầu mỗi lượt quét; màn Duyệt lấy `HideValuesInReview` làm trạng thái đầu (nút con mắt chỉ đổi tạm). Khôi phục mặc định giữ `LastProfileName` và `RecentFiles`.

**Dán văn bản (F18):** `TextCleaner` (một instance mỗi phiên, giữ `PseudonymMap` tới khi "Bắt đầu lại") tách văn bản theo dòng (`PlainTextDocument`, dùng chung với `PlainTextHandler`) → `Scanner` → `EditBuilder` → văn bản sạch + vị trí các chỗ thay để tô màu → copy ra clipboard. Không có bước duyệt.

**Khôi phục (F16, F19, plan 24, ADR-019):**
1. Xuất có bật "Cho phép khôi phục" (`AppSettings.ExportRecoveryEnabled`, mặc định tắt): `ApplyService` ép mã giả cho mọi quy tắc, xuất như thường, rồi trả `RecoveryKey` từ `PseudonymMap`; `ExportViewModel` (partial `.Recovery`) lấy mật khẩu từ `ISecretStore` và lưu qua `RecoveryKeyStore.SaveAsync` trên luồng nền trước khi hiện kết quả. Chưa có mật khẩu thì nút Xuất bị khóa; hộp `RecoveryPasswordDialogViewModel` (nhập 2 lần, tối thiểu 8 ký tự, lưu ngay trong hộp). `ISecretStore` (App): `HasPassword`, `TryGetPasswordAsync`, `SavePasswordAsync`, `ForgetAsync`, sự kiện `Changed`; `DpapiSecretStore` (`CurrentUser` + entropy cố định, file `recovery-password.bin` trong thư mục dữ liệu), `UnavailableSecretStore` ngoài Windows. Đổi mật khẩu không mã hóa lại khóa cũ. Cài đặt: "Quên mật khẩu đã lưu" + mở thư mục khóa.
2. Màn Khôi phục (`ViewModels/Restore/`: `RestoreViewModel` + partial Keys/Files/Review/Done/Text, `Mode` File|Văn bản, `Stage` Input → Analyzing → Review → Restoring → Done; `FuzzyReasonFormatter` suy lý do mã lệch: thiếu ngoặc, thừa khoảng trắng, thiếu dấu, hoa/thường, dấu nối, số 0): mở mọi khóa bằng mật khẩu đã lưu (lần lượt, PBKDF2 600.000 vòng), khóa sai mật khẩu hiện ô nhập tại chỗ ("Nhớ mật khẩu" mặc định tích; mở được thì thử luôn cho các khóa khóa khác), Nhập/Xuất/Xóa khóa qua `IFilePickerService.PickOpen/SaveRecoveryKeyFileAsync`; thêm file → `InventoryAsync` + `SuggestKeys` chọn sẵn khóa khớp nhất (trừ khi người dùng đã chọn); bấm Khôi phục → đọc file AI trả về bằng `IDocumentHandler.ExtractAsync`, `TokenMatcher` tìm mã → mã đúng thành `TextEdit` ngay, mã lệch chờ người dùng duyệt → `ApplyAsync` ghi file tạm rồi đổi tên `<ten>_restored.<ext>` cạnh file AI (không ghi đè, không chạy `MetadataCleaner`). Ô xlsx chỉ chứa đúng một mã có kiểu gốc số/ngày được ghi lại thành ô số.
3. Gợi ý khóa khớp nhất: đếm số mã tìm thấy trong file có trong mỗi khóa đã mở được.
4. Dán văn bản: `PasteRestoreViewModel` (`ViewModels/PasteText/`, `PasteTextViewModel.RestoreArea`, khôi phục ngay khi gõ/dán, chụp lại bảng mã sau mỗi lần làm sạch; `RestoredTextPresenter` + `IFuzzyReviewHost` + `Resources/FuzzyItemTemplate.axaml` dùng chung với tab Văn bản của màn Khôi phục; công tắc `AppSettings.PasteRestoreEnabled` mặc định bật → `TextCleaner.ForcePseudonyms`). `TextRestorer` dùng `PseudonymMap` của `TextCleaner` đang mở (`TextCleaner.CreatePseudonymLookup()` → bản chụp `PseudonymMap.SnapshotRecoveryEntries()`), không cần file khóa.
5. Tìm mã (plan 24 đợt 3): `PseudonymLookup` (từ `RecoveryKey` hoặc `PseudonymMap`) → `TokenMatcher` (bất biến, an toàn đa luồng; `EnumerateMatches(span)` không cấp phát) trả `TokenMatch` loại Exact / Fuzzy / Unknown. Nhãn là chữ tự do: mã được tách thành `[` + nhãn + `_` + số + `]` (nhãn là phần trước `_` cuối), so nhãn ở dạng chuẩn (gập dấu như `TextNormalizer`, mọi dãy `_ - khoảng trắng` → `_`), số so theo giá trị. Neo theo dãy chữ số, tra nhãn bằng trie đảo ngược, nhãn dài nhất thắng; không khớp lẫn trong từ/số dài hơn, không khớp khi mơ hồ (hai mã cùng nhãn chuẩn + cùng số). Mã lạ chỉ báo khi viết đúng dạng `[NHÃN_n]` với nhãn có trong khóa. `TextRestorer.Restore(text, FuzzyAcceptance)` → `TextRestoreResult` (văn bản, `RestoredSpan`, `PendingFuzzyMatch` có `FindingContext`, `UnknownCode`, `FoundPseudonyms` để tính mã bị mất); mã lệch được định danh bằng vị trí trong văn bản vào. Hiệu năng: 1 triệu node, 60.000 mã, 0,3-0,6 giây (`RestorePerformanceTests`, ngưỡng 1 giây). Khôi phục cả file (đọc + ghi, lúc máy chậm ~3 lần): xlsx 30 × 30.000 ~11,1 giây, RAM ~480 MB (ngưỡng `PerfLimits.XlsxRestore` 20 giây); docx 150k đoạn 1,4 giây (ngưỡng 3 giây).
6. `RestoreService` (plan 24 đợt 4, singleton trong `AddVeilCore`): `InventoryAsync` (gom mã dạng đúng của từng file, không cần khóa) + `SuggestKeys` (đếm mã trùng với từng khóa đã mở) → `AnalyzeAsync(paths, lookup, BatchOptions)` (handler sẵn có, song song theo file và sheet; `RestoreFileAnalysis`: số mã đúng, `PendingRestoreItem` có `FuzzyItemId(FileIndex, Location, InputStart)`, mã lạ, lỗi file; `LostPseudonyms` + `LostIsComplete`) → `RestoreAsync(analysis, RestoreChoices All/None/Only, …)` (không đọc lại file, kiểm `FileStamp` → `SourceChanged`; ghi `~veil-*` tạm rồi đổi tên `<ten>_restored.<ext>` cạnh file AI qua `OutputPathResolver` BesideSource, .xls → .xlsx, không ghi đè, không chạy `MetadataCleaner`; trạng thái Restored/NothingToRestore/Skipped/Failed/Cancelled). Bước file tạm/đổi tên dùng chung với `ApplyService` qua `OutputFiles`. Log chỉ có tên file, số đếm, mã lỗi.
7. Dán văn bản: `TextCleaner.ForcePseudonyms` (đổi được giữa phiên, giữ số thứ tự) ép mã giả cho mọi kết quả, nhãn giống `EnableRecovery`.
8. Chế độ ghi khôi phục `RestoreWriteMode` (internal, `Documents/`; null = xuất): `RestoreService` truyền vào overload internal `ApplyWithReportAsync` của Docx/Xlsx/XlsHandler (`IDocumentHandler` không đổi). Docx: giữ Track changes (thay mã cả trong `w:delText`), không xóa OLE, không dọn chart, giữ quan hệ không dùng, áp cùng thay đổi cho bản `mc:Fallback`. Xlsx/xls: giữ kết quả tính sẵn của công thức (chỉ bỏ kết quả của ô có literal vừa khôi phục hoặc kết quả chữ chứa mã, đếm ở `XlsxApplyStats.DroppedFormulaResults`), không chạy `PivotCleaner`/`ExternalLinkCleaner`, giữ calc chain, chỉ đặt `fullCalcOnLoad` khi có kết quả bị bỏ hoặc có ô được ghi lại thành số/ngày. **Hạn chế đã biết:** giá trị trong bộ nhớ đệm biểu đồ (`strCache`/`numCache`), pivot cache và liên kết ngoài không được quét nên mã trong đó giữ nguyên tới khi người dùng làm mới dữ liệu. Đã chứng minh file xuất không đổi (so 86 part với commit trước).

**Lưu ý kỹ thuật đã biết:**
- docx: một chuỗi có thể bị tách nhiều run → ghép text đoạn kèm bảng ánh xạ offset→run; khi thay, đặt giá trị mới vào run đầu và cắt phần ở các run sau, giữ định dạng run đầu.
- xlsx: shared string dùng chung nhiều ô → nếu chỉ một số ô được duyệt, tạo chuỗi mới thay vì sửa chuỗi dùng chung. Ô kiểu số (SĐT mất số 0) → đổi thành ô chuỗi khi thay. Ô ngày chỉ quét khi tiêu đề cột là ngày sinh (đọc `dd/MM/yyyy`, xử lý như ô số khi thay); .xls đi qua `XlsToXlsxConverter` giữ định dạng ngày nên có sẵn tính năng này. Hằng chuỗi trong công thức: quét và thay trong literal.
- xls: `XlsHandler` đọc bằng ExcelDataReader → `XlsToXlsxConverter` dựng một workbook **xlsx trong bộ nhớ** (không file tạm; kết quả xác định) → dùng lại đường đọc/ghi của `XlsxHandler` (`XlsxWorkbook.Open(Stream, documentId)`, `XlsxHandler.ReadWorkbookAsync`, `XlsxWriter.Apply(Stream, …)`); vị trí là `XlsxLocation` với DocumentId = đường dẫn .xls. Giữ giá trị, sheet (ẩn/rất ẩn), dòng/cột ẩn, độ rộng, chiều cao, ô gộp, căn lề, định dạng số, header/footer; **mất định dạng trình bày** (ADR-004). `BiffContentScanner` đếm phần bị mất (`XlsLostContent`) qua `XlsHandler.InspectAsync`/`ApplyWithReportAsync`. Ký tự điều khiển ghi dạng `_xHHHH_`. **Không** có API quét song song theo sheet cho .xls (≤ 65.536 dòng, quét cả file một luồng; #14 song song theo file).

## 7. Môi trường & cấu hình
| Mục | Vị trí | Ghi chú |
|---|---|---|
| Cài đặt app | `%APPDATA%\Veil\settings.json` (hoặc `%VEIL_DATA_DIR%\settings.json`) | `AppSettings`: theme, số luồng, thư mục xuất, hậu tố, kiểm chứng, metadata, ẩn giá trị khi duyệt, bộ quy tắc gần nhất, danh sách "Gần đây" (chỉ đường dẫn file gốc + thời điểm, không có nội dung). File hỏng/phiên bản lạ → mặc định |
| Profile | `%APPDATA%\Veil\profiles\*.json` (hoặc `%VEIL_DATA_DIR%\profiles\`) | chia sẻ được |
| Khóa khôi phục | `%APPDATA%\Veil\keys\*.veilkey` (hoặc `%VEIL_DATA_DIR%\keys\`) | chỉ khi bật "Cho phép khôi phục"; mã hóa bằng mật khẩu; mật khẩu lưu bằng DPAPI riêng của tài khoản Windows (ADR-019) |
| Log | `%LOCALAPPDATA%\Veil\logs\` (hoặc `%VEIL_DATA_DIR%\logs\`) | chỉ log sự kiện/lỗi, **không log giá trị nhạy cảm** |

Biến môi trường duy nhất: `VEIL_DATA_DIR` (đường dẫn tuyệt đối; dùng cho smoke test, ADR-014). Không có hoặc tương đối → vị trí mặc định ở trên.

## 8. Bảo mật
- **File gốc không bao giờ bị ghi** (nguyên tắc sản phẩm): handler chỉ mở source chế độ đọc; `ApplyService` từ chối khi đường dẫn đích trùng nguồn; có unit test cho điều này.
- Offline: không gọi mạng, không telemetry.
- Giá trị nhạy cảm chỉ nằm trong bộ nhớ trong phiên; không ghi ra log, cache, báo cáo. File tạm khi ghi bị xóa nếu lỗi/hủy. Ngoại lệ duy nhất: file khóa khôi phục, chỉ khi người dùng bật, mã hóa AES-GCM bằng khóa dẫn xuất PBKDF2-SHA256 từ mật khẩu; mật khẩu lưu bằng DPAPI, không bao giờ ghi dạng thường (ADR-019).
- Đóng gói chưa ký số (MVP) → Windows SmartScreen có thể cảnh báo lần đầu; chạy từ thư mục người dùng (không cần admin).

## 9. Phụ lục: khả năng mở rộng sau MVP (đã trình 2026-12-11)
| Tính năng | Khả năng | Cách làm |
|---|---|---|
| F11 thêm loại dữ liệu | Dễ - **đã làm (#22, 2026-12-17)** | Detector mới + checksum (Luhn, số kiểm tra MST) |
| F12 tên/địa chỉ (NER) | Làm được, công lớn | ONNX Runtime + model NER tiếng Việt; dự phòng: tiến trình Python sidecar |
| F15 pptx/csv/txt | Dễ | Handler mới (pptx dùng Open XML SDK) |
| F15 PDF | Trung bình | Đọc text dễ; xóa thật (true redaction) khó, có thể cần thư viện thương mại |
| F15 OCR | Trung bình | Tesseract hoặc PaddleOCR (ONNX), đa nền tảng |
| F16/F19 khôi phục | Dễ | AES-GCM có sẵn .NET, file mapping mã hóa |
| F17 CLI | Rất dễ | Project Cli gọi Core |
| Phase 2 so sánh docx | Tốt | DiffPlex + AvaloniaEdit |
| Phase 2 so sánh xlsx | Tốt | Tự viết ghép dòng theo vị trí / cột khóa; DataGrid ảo hóa |
| macOS | Có | Avalonia/Open XML SDK đa nền tảng; cần ký số Apple khi phát hành |
| Thương mại (cập nhật, cài không admin) | Có | Velopack (MIT) |
| Đa ngôn ngữ | Có | `.resx` - mọi chuỗi UI để trong resource ngay từ MVP |
