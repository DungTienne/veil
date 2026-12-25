# Plan 14: Pipeline lô - quét song song, xuất, kiểm chứng, báo cáo, profile + settings

> Trạng thái: Đã xong (2026-12-11)
> Backlog: #14 · Chức năng: F06, F08, F09, F10 (gọi cleaner), F20 · ADR-007, ADR-008 · Mockup: `clean-files.html` (đang quét), `export.html`, `settings.html`
> Chế độ chạy: Tuần tự, 1 sub-agent Sonnet, 4 đợt. Sau khi duyệt: lưu plan này thành `docs/plans/14-pipeline-lo.md`.

## Context
Đã có đủ handler (docx/xlsx/xls), detector, strategy, `Scanner`/`EditBuilder`, `MetadataCleaner`, nhưng chưa có gì ghép chúng thành luồng file thật: quét nhiều file song song có tiến độ/tạm dừng/hủy, xuất ra file mới an toàn (file tạm → đổi tên), xóa metadata, kiểm chứng lại (F20), báo cáo không chứa giá trị gốc, và lưu profile/settings. #14 làm phần Core này (+ đăng ký DI) để các màn #15-#19 chỉ việc gọi. Đồng thời trả các nợ #2, #5, #9-#13.

## 1. Quyết định (người dùng chọn 2026-12-11)
| # | Câu hỏi | Chọn |
|---|---|---|
| 1 | Nơi lưu mặc định | **Thư mục con `Veil_cleaned` cạnh file gốc**; chọn được "cùng thư mục file gốc" hoặc thư mục tùy chọn. Sửa requirements F06 cho khớp |
| 2 | File đích đã tồn tại / trùng tên trong lô | **Tự thêm số** `bao_cao_cleaned (2).xlsx`, không bao giờ ghi đè, không hỏi |
| 3 | F20 gặp giá trị người dùng đã bỏ qua | **Tách riêng**: "0 phát hiện còn sót · 2 giá trị bạn đã bỏ qua"; chỉ phần sót thật là cảnh báo |
| 4 | Định dạng báo cáo | **Excel .xlsx** |
| 5 | Chi tiết báo cáo | **Luôn kèm sheet "Vị trí"** (file, vị trí, loại, quy tắc, cách xử lý; không giá trị gốc/mới) |
| 6 | Hủy khi đang xuất | **Giữ file đã xong**, file đang ghi dở xóa file tạm, file còn lại "Đã hủy" |
| 7 | File gốc bị sửa sau khi quét | **Báo lỗi "hãy quét lại"** (so thời điểm sửa + kích thước), file khác vẫn xuất |
| 8 | Bộ quy tắc "Mặc định" | **Sửa được + khôi phục**; xóa hết thì tự tạo lại "Mặc định" |

**Đề xuất của mình, chốt khi duyệt:**
- Hậu tố tên file mặc định `_cleaned`, chỉnh trong settings; rỗng hoặc có ký tự không hợp lệ → dùng mặc định. `.xls` → `<ten>_cleaned.xlsx`.
- Song song: N file = `settings.MaxParallelFiles` (null = min(CPU-1, 4), tối thiểu 1). Trong 1 xlsx quét các sheet song song, giới hạn chung toàn lô `max(1, CPU-1)` luồng quét sheet. docx/xls quét 1 luồng/file.
- **Tạm dừng** (mockup có): cổng tạm dừng kiểm tra giữa các segment; Hủy vẫn có hiệu lực khi đang dừng.
- Mã giả: gán **một lần cho cả lô trên một luồng**, theo thứ tự file trong lô → thứ tự segment (sheet → vị trí); xong mới ghi các file song song (N file).
- Kiểm chứng chạy trên file tạm **trước khi đổi tên**; còn sót vẫn lưu file (mockup: "File vẫn đã được lưu"). Phát hiện còn sót giữ trong bộ nhớ để #17 mở duyệt lại.
- Báo cáo + settings + profile không chứa giá trị gốc. Đường dẫn/tên file/tên sheet được phép (như log).

## 2. Thiết kế

### Đợt 1 - Settings + ProfileStore (`src/Veil.Core/Profiles/`)
- `AppSettings` (record): `SchemaVersion`, `Theme` (`ThemePreference` System/Light/Dark), `MaxParallelFiles` (int?), `OutputFolder` (`OutputFolderMode` SubfolderBesideSource/BesideSource/Custom) + `CustomOutputFolder`, `FileNameSuffix` = `_cleaned`, `VerifyAfterExport` = true, `Metadata` = `MetadataOptions.Default`, `HideValuesInReview` = false, `LastProfileName`. `Default`, `EffectiveParallelFiles(cpuCount)`, chuẩn hóa hậu tố.
- `SettingsStore(path)`: `LoadAsync` (thiếu/hỏng/phiên bản lạ → mặc định + log Warning, không ném), `SaveAsync` (ghi file tạm cùng thư mục → `File.Move(overwrite)`).
- `ProfileStore(folder, defaultProfileName)`: `ListAsync` (tên + file hỏng kèm mã lỗi), `LoadAsync(name)`, `SaveAsync(profile, previousName?)` (đổi tên = xóa file cũ), `DeleteAsync` (xóa bộ cuối → tạo lại Mặc định), `ImportAsync(path)` (trùng tên → "Tên (2)"; `SchemaVersion` lớn hơn → `ProfileErrorCode.NewerVersion`; hỏng → `Corrupted`), `ExportAsync(name, path)`, `RestoreDefaultAsync()`, `EnsureDefaultAsync()`. Tên file = tên đã làm sạch ký tự cấm + `.json`; tên so không phân biệt hoa/thường.
- JSON: dùng `ProfileJsonContext` + `JavaScriptEncoder.UnsafeRelaxedJsonEscaping` để tiếng Việt đọc được (nợ #2). Thêm `SettingsJsonContext`.
- Đường dẫn thật (`%APPDATA%\Veil\settings.json`, `%APPDATA%\Veil\profiles\`) do App truyền vào; test dùng thư mục tạm.

### Đợt 2 - BatchRunner (quét) (`src/Veil.Core/Pipeline/`)
- `BatchRunner(IEnumerable<IDocumentHandler>, ILogger, TimeProvider?)` → `ScanAsync(IReadOnlyList<string> paths, Profile, BatchOptions, IProgress<ScanProgress>?, PauseGate?, ct)` → `ScanJob`.
- `ScanJob`: `Profile`, `Files` (theo thứ tự đầu vào), `InvalidRules`, `TimedOutRuleIds`, thời gian.
- `FileScanResult`: `Source` (`DocumentSource`), `Stamp` (`FileStamp`: LastWriteTimeUtc + Length lúc quét), `Status` (Scanned/Failed/Cancelled), `Error` (`FileErrorCode?`), `Findings` (thứ tự xác định: sheet → segment → vị trí), `AllowedCount`, `Sheets` (tên, chỉ xlsx/xls), `SheetsWithoutHeader` (chỉ khi profile có quy tắc cột/dòng: sheet có segment ô nhưng không segment nào có `Context`; nợ #10), `XlsLost` (`XlsHandler.InspectAsync`), `CountsByKind`. `ToString`/printing không in giá trị.
- Xlsx: thêm `XlsxHandler.GetSheetNames(source)` (cạnh `GetSheetCount`), quét từng sheet bằng `ExtractSheetAsync` song song, gom kết quả theo chỉ số sheet. Docx/xls: `ExtractAsync` tuần tự.
- `ScanProgress` (record): FileIndex, `FileScanState` (Queued/Scanning/Scanned/Failed/Cancelled), SheetsDone/SheetsTotal, CurrentSheetName, FindingsSoFar, `Result?` khi file xong (để #15 cho duyệt file đã xong trong khi quét tiếp).
- `PauseGate`: `Pause()`, `Resume()`, `IsPaused`, `WaitAsync(ct)`.
- Lỗi dự kiến (`DocumentReadException`, đuôi không hỗ trợ, file không tồn tại) → `Failed` + mã lỗi; exception bất ngờ → log Error (không message nội dung), `Failed`, các file khác chạy tiếp. Hủy → file chưa xong `Cancelled`.
- Log Information: bắt đầu/kết thúc file, số sheet, số phát hiện, thời gian. Không log giá trị.

### Đợt 3 - ApplyService (xuất + F10 + F20) (`src/Veil.Core/Pipeline/`)
- `ExportRequest`: `ScanJob` + mỗi file `FileExportItem(FileScanResult, IReadOnlyList<Finding> Approved)` (phần còn lại của `Findings` = đã bỏ qua) + `ExportOptions` (OutputFolderMode, CustomFolder, Suffix, Metadata, Verify, MaxParallelFiles).
- `ApplyService.ExportAsync(request, IProgress<ExportProgress>?, ct)` → `ExportResult` (danh sách `FileExportResult` + thời gian + số giá trị khác nhau).
  1. Một luồng: `EditBuilder.Build` cho mọi finding đã duyệt theo thứ tự file → vị trí, dùng **một** `PseudonymMap` cho cả lô; đếm số lần thay theo loại và số giá trị khác nhau (theo `ValueKey`, chỉ giữ số đếm).
  2. Song song N file, mỗi file: kiểm `FileStamp` (khác → `SourceChanged`); `OutputPathResolver` tính đích (thư mục theo mode, `<ten><hậu tố><ext>`, `.xls` → `.xlsx`, thêm ` (2)`, ` (3)`… nếu tồn tại hoặc đã cấp trong lô; **từ chối nếu trùng đường dẫn nguồn**); tạo thư mục; mở file tạm ẩn `~veil-<guid><ext>` cùng thư mục đích; `ApplyWithReportAsync` theo loại (giữ `DocxApplyReport`/`XlsxApplyReport`/`XlsApplyReport`); `MetadataCleaner.CleanAsync` trên chính stream đó (`.xls` truyền `Xlsx`); đóng stream.
  3. F20 (nếu bật): `Scanner` cùng profile quét file tạm (`isGenerated = map.IsGenerated`); phát hiện có (loại, `ValueKey`) thuộc tập đã bỏ qua của file → `SkippedFound`, còn lại → `Remaining` (giữ `Finding` trong bộ nhớ, location đổi về DocumentId của file đích).
  4. `File.Move(temp, final, overwrite:false)`; nếu vừa bị chiếm tên thì đánh số tiếp. Bất kỳ lỗi/hủy nào ở bước 2-4 → xóa file tạm (nợ #9, #11).
- `FileExportResult`: Source, OutputPath?, Status (Exported/Failed/Cancelled/Skipped-không có gì để thay vẫn xuất), Error (`FileErrorCode` + thêm `SourceChanged`, `OutputSameAsSource`), Replacements theo loại, Skipped count, `Verification` (NotRun/Clean/Remaining + `Remaining`, `SkippedFound`), `MetadataReport`, ghi chú handler, kích thước file.
- Hủy giữa chừng: file đã đổi tên xong giữ nguyên; còn lại `Cancelled`.

### Đợt 4 - Báo cáo + nối App
- `src/Veil.Core/Model/`: `JobReport` (thời gian bắt đầu/kéo dài, profile name, tổng theo loại, số giá trị khác nhau, số lần thay, metadata tổng, file lỗi) + `FileReport` + `ReportLocation` (DocumentId/file đích, Location, Kind, RuleId, Method). Không trường nào chứa `Value`/replacement.
- `ReportBuilder.Build(ScanJob, ExportResult)` → `JobReport` (gồm cảnh báo: quy tắc không hợp lệ, regex quá giờ, sheet không có dòng tiêu đề, `XlsLostContent`, docx tracked changes đã chấp nhận/OLE đã gỡ, xlsx pivot/biểu đồ, giá trị chưa duyệt).
- `ReportWriter.WriteAsync(JobReport, string path, IReportText text, ct)`: xlsx bằng `OpenXmlWriter` (streaming, chịu được hàng chục nghìn dòng), 3 sheet Tóm tắt / Từng file / Vị trí; ghi file tạm → đổi tên. `IReportText` (interface Core) cung cấp tiêu đề cột, tên loại, tên cách xử lý, chuỗi vị trí (`Sheet3!B120`, "Header trang lẻ · bên trái", "Đoạn 15 · Bảng 2 dòng 3 cột 1"…) → App cài bằng `Strings.resx` (`ReportText`), giữ Core không có chuỗi tiếng Việt.
- App `Program.cs`: đăng ký singleton `SettingsStore`, `ProfileStore` (đường dẫn %APPDATA%\Veil), 4 handler `IDocumentHandler`, `BatchRunner`, `ApplyService`, `MetadataCleaner`, `ReportWriter`, `IReportText`. Chưa đổi màn nào (UI ở #15-#19).

## 3. File chính
- Mới: `src/Veil.Core/Profiles/{AppSettings,SettingsStore,SettingsJsonContext,ProfileStore,ProfileErrorCode,ProfileJson}.cs`; `src/Veil.Core/Pipeline/{BatchRunner,ScanJob,FileScanResult,FileStamp,ScanProgress,PauseGate,ApplyService,ExportRequest,ExportOptions,FileExportResult,ExportResult,Verification,OutputPathResolver,ReportBuilder,ReportWriter,IReportText}.cs`; `src/Veil.Core/Model/{JobReport,FileReport,ReportLocation}.cs`; `src/Veil.App/Services/ReportText.cs`.
- Sửa: `Documents/Xlsx/XlsxHandler.cs` (GetSheetNames), `Documents/FileErrorCode.cs` (SourceChanged, OutputSameAsSource), `src/Veil.App/Program.cs`, `Resources/Strings.resx`.
- Dùng lại: `Scanner`, `EditBuilder`, `PseudonymMap.IsGenerated`, `ValueKey.For`, `RedactionStrategies`, `MetadataCleaner`, `XlsHandler.InspectAsync`, `*.ApplyWithReportAsync`, `DefaultProfile.Create`, `ProfileJsonContext`.

## 4. Kiểm tra
Mỗi đợt: `dotnet build Veil.slnx` 0 warning · `dotnet format Veil.slnx --verify-no-changes` · test **chỉ** namespace mới/đổi (không chạy toàn bộ):
- Đợt 1: `--filter-namespace "Veil.Core.Tests.Profiles"` (+ coverlet ≥ 80% cho `Veil.Core.Profiles.*`): round-trip có tiếng Việt không escape, file hỏng, import trùng tên, phiên bản mới hơn, xóa bộ cuối tạo lại Mặc định, ghi nguyên tử.
- Đợt 2-3: `--filter-class` các class test mới trong `Veil.Core.Tests.Pipeline` + `XlsxHandlerTests` (GetSheetNames): nhiều file docx/xlsx/xls mẫu (`tests/TestFiles`, dữ liệu giả), song song cho kết quả xác định (chạy 2 lần cùng seed → cùng mã giả, cùng thứ tự), file mật khẩu/hỏng không chặn lô, hủy/tạm dừng, **hash file gốc không đổi**, từ chối đích = nguồn, đánh số tên trùng, `.xls` → `.xlsx`, file tạm bị xóa khi lỗi/hủy, `SourceChanged`, F20: 0 còn sót sau xuất đủ, giá trị bỏ qua vào `SkippedFound`, metadata đã chạy (core props trống).
- Đợt 4: `ReportBuilderTests`, `ReportWriterTests`: mở file báo cáo bằng OpenXml, không chứa chuỗi giá trị gốc nào của đầu vào (quét toàn bộ part), đủ 3 sheet, 20.000 dòng vị trí. App: build + chạy `dotnet run --project src/Veil.App` khởi động bình thường (DI resolve được).
- Cuối: commit theo đợt hoặc 1 commit `feat(core): add batch pipeline, export, verification and report`.

## 5. Cập nhật tài liệu khi xong
requirements (F06 nơi lưu + trùng tên + báo cáo xlsx, F08 profile, F09 tạm dừng, F20 tách bỏ qua), architecture (§3 Profiles/Pipeline, §4 Job/Report/AppSettings, §6 luồng, §7 settings), decisions (sửa ADR-006 đường dẫn `%APPDATA%\Veil`), ui-design (ghi chú nơi lưu mặc định), progress (#14 xong, nợ chuyển #15-#19), plan 14 mục 6 điểm lệch.

## 6. Kết quả & điểm lệch so với plan
Commit: `34e31d3` (đợt 1), `ec09625` (đợt 2), `b5407a0` (đợt 3), đợt 4 + tài liệu. Test: Profiles 123, BatchRunner/PauseGate/XlsxHandlerExtract 97, ApplyService/OutputPathResolver 51, ReportBuilder/ReportWriter 30, App ReportText/ServiceRegistration 196 - tất cả pass; độ phủ lớp mới 87-100%.
- Thêm package `Microsoft.Extensions.Logging.Abstractions` 10.0.16 vào Core (chưa có logging trong Core).
- `AppSettings` là record vị trí có tham số mặc định (source-gen JSON bỏ qua giá trị khởi tạo của `init`). JSON options sao từ context + `UnsafeRelaxedJsonEscaping`.
- `ProfileStore` là `IDisposable` (SemaphoreSlim tuần tự hóa thao tác); mọi thao tác ghi trả `ProfileOperationResult`; `SaveAsync(profile, previousName: null)` = tạo mới (trùng → `NameTaken`).
- `FileScanResult` có thêm `Path` (luôn có), `Source` null khi đuôi không hỗ trợ. `FileErrorCode` thêm `NotFound`, `SourceChanged`, `OutputSameAsSource`.
- Tiến độ theo sheet chỉ cho xlsx; docx/xls chỉ báo bắt đầu/xong (`SheetsTotal` = 0). Danh sách sheet của .xls lấy từ segment (chỉ sheet có chữ).
- Hủy (quét và xuất) không ném exception: trả kết quả, file chưa xong = `Cancelled`.
- Lỗi bất ngờ: log Error kèm exception (sink Serilog dùng `SafeExceptionEnricher`, không ghi message), mã `Corrupted`. Lỗi IO ở thư mục đích → `OutputNotWritable`.
- Đường dẫn đích được cấp trước, theo thứ tự file, trên một luồng (đánh số trùng tên xác định); trùng tên phát sinh lúc đổi tên → thử số tiếp (tối đa 5 lần).
- Finding đã duyệt so theo (Location, Start, Length); finding không thuộc file → `ArgumentException` trước khi ghi. `Stamp` null → `SourceChanged`. File 0 finding được duyệt vẫn xuất (để xóa metadata).
- `DistinctValuesByKind`/`TotalReplacements` chỉ tính file xuất thành công. `Random` truyền vào `ApplyService` dùng chung nên với seed cố định chỉ chạy 1 lần xuất mỗi lúc.
- Báo cáo: `JobReport` thêm `CancelledCount`; `FailedCount` gồm cả file quét lỗi. Quy tắc lỗi/quá giờ và sheet Vị trí ghi **mã quy tắc**, không ghi tên quy tắc (tên có thể chứa từ khóa nhạy cảm). `IReportText.FormatWarning` thay cho nhiều hàm nhỏ. Header/footer docx: số section suy ra từ `PartIndex` (part không được tham chiếu có số section ước lượng).
- App: `AddVeilCore(dataFolder, defaultProfileName)` (internal) đăng ký dịch vụ Core; 140 khóa `Report_*` trong Strings.resx. Khởi động app không resolve dịch vụ Core (chưa màn nào dùng) - DI được kiểm bằng `ServiceRegistrationTests`.
- `AtomicFile` thêm `WriteAsync(path, Func<Stream,...>)`, stream tạm mở ReadWrite.
- Còn để sau: #15-#17 dùng `BatchRunner`/`ApplyService`/`ReportWriter`; #18 dùng `ProfileStore`; #19 dùng `SettingsStore`.
