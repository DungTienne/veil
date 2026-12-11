# Plan 12: Xls handler (đọc .xls bằng ExcelDataReader → ghi .xlsx)

> Trạng thái: Đã xong (2026-12-11)
> Backlog: #12 · Chức năng: F01 (xls) · ADR-004 · Mockup: - (Core)
> Chế độ chạy: Tuần tự (2 sub-agent Sonnet nối tiếp: đợt 1 → đợt 2)

## Context
Veil đã đọc/ghi xlsx (#9, #10) và docx (#11). F01 còn thiếu `.xls` (Excel 97-2003, nhị phân BIFF). ADR-004 chốt: đọc bằng ExcelDataReader (MIT), xuất ra `.xlsx`. Vấn đề: ExcelDataReader chỉ đọc giá trị và một ít bố cục; công thức, comment, hình vẽ, hyperlink, data validation không đọc được → không quét được nhưng cũng **không còn trong file xuất** (không rò rỉ), cần báo rõ cho người dùng phần bị mất. Cách làm: chuyển .xls thành một workbook .xlsx **trong bộ nhớ** rồi dùng lại toàn bộ đường đọc/ghi của `XlsxHandler` (đoán dòng tiêu đề, quy tắc cột/dòng, ô số mất số 0, header/footer, áp edit).

## 1. Mục tiêu
- `XlsHandler : IDocumentHandler` (`Type = Xls`): `ExtractAsync` trả segment với `XlsxLocation` (DocumentId = đường dẫn .xls); `ApplyAsync`/`ApplyWithReportAsync` ghi ra stream một file **.xlsx** đã thay.
- Báo cụ thể phần bị mất (`XlsLostContent`), lấy được cả lúc quét (để #15/#16 hiện trước khi xuất) lẫn trong báo cáo xuất.
- File gốc không đổi (SHA-256); file xuất không lỗi `OpenXmlValidator`; quét lại file xuất bằng profile mặc định → 0 phát hiện; trong gói xuất không còn giá trị gốc nào.

## 2. Quyết định nghiệp vụ (người dùng trả lời 2026-12-11)
| # | Câu hỏi | Người dùng chọn |
|---|---|---|
| 1 | Giữ gì khi dựng .xlsx | **Mọi thứ ExcelDataReader đọc được**: giá trị, tên sheet, định dạng số/ngày, sheet ẩn/rất ẩn, dòng/cột ẩn, độ rộng cột, chiều cao dòng, ô gộp, căn lề (ngang/dọc/thụt lề), header/footer, sheet đang mở. Mất: font/màu/viền |
| 2 | Báo phần bị mất | **Cụ thể từng loại**: tự quét nhanh bản ghi BIFF để đếm công thức, comment, hình vẽ/ảnh/text box/biểu đồ, hyperlink, data validation, tên vùng, macro, chart sheet |
| 3 | Header/footer | **Giữ và quét như xlsx** |
| 4 | Công thức & ô lỗi | **Ghi kết quả thành giá trị**; ô lỗi giữ đúng mã lỗi (`#N/A`, `#DIV/0!`…). Kết quả chữ của công thức vẫn được quét |

**Đề xuất của mình, chốt khi duyệt plan:**
- **Không có API quét song song theo sheet cho .xls** (`GetSheetCount`/`ExtractSheetAsync`): mỗi lần gọi phải chuyển đổi lại cả file. .xls tối đa 65.536 dòng × 256 cột nên quét cả file một luồng là đủ; #14 song song theo file. Ghi chú vào architecture (lệch nhẹ ADR-007, chỉ với .xls).
- **Chuyển đổi trong bộ nhớ** (`MemoryStream`), không ghi file tạm (giữ nguyên tắc không cache giá trị nhạy cảm ra đĩa). `ApplyAsync` chuyển đổi lại (kết quả xác định: cùng input → cùng vị trí) rồi gọi đường ghi của xlsx.
- **Metadata** (tác giả, công ty… trong SummaryInformation) không được chép sang file xuất → tự sạch. #13 chỉ cần ghi chú điều này cho .xls.
- **Ô chữ trống** bỏ qua; ô kiểu số giữ kiểu số (để `XlsxHandler` tự nhận SĐT 9 số); ngày/giờ ghi lại thành số OADate + định dạng gốc; true/false → ô boolean.
- **Ký tự điều khiển** trong chuỗi .xls (không hợp lệ trong XML) → mã hóa `_xHHHH_` theo chuẩn OOXML; chuỗi đã có dạng `_xHHHH_` thì thoát `_x005F_`. Kiểm tra `SharedStringReader` giải mã đúng (nếu chưa thì sửa).
- **Lỗi file**: mở `FileAccess.Read, FileShare.Read`; đang mở nơi khác → `Locked`; mật khẩu (`InvalidPasswordException`, hoặc compound file có `EncryptionInfo` = xlsx mã hóa đổi đuôi) → `PasswordProtected`; bắt đầu bằng `PK` (xlsx đổi đuôi) hoặc compound file không có stream `Workbook`/`Book` (vd .doc đổi đuôi) → `UnsupportedFormat`; `HeaderException`/`CompoundDocumentException`/`ExcelReaderException`/lỗi đọc khác → `Corrupted`. File chỉ chống ghi (mật khẩu mặc định VelvetSweatshop) ExcelDataReader đọc được → xử lý bình thường.
- **Quét phần bị mất là "cố gắng hết sức"**: đọc hỏng (BIFF lạ, file BIFF2-4 không có compound) → `XlsLostContent.IsKnown = false`, UI hiện câu chung "có thể mất công thức, comment, hình vẽ".
- **Đuôi file xuất** `<ten>_cleaned.xlsx`: do `ApplyService` (#14) đặt; ghi chú vào nợ của #14.

## 3. Thiết kế
**Package:** thêm `<PackageReference Include="ExcelDataReader" />` vào `src/Veil.Core/Veil.Core.csproj` (phiên bản 3.9.0 đã chốt trong `Directory.Packages.props`). Đăng ký `CodePagesEncodingProvider.Instance` một lần (static ctor) cho file BIFF5 / codepage 1258.

**`src/Veil.Core/Documents/Xls/`:**
- `XlsHandler` (public sealed): `Type`, `ExtractAsync`, `ApplyAsync`, `ApplyWithReportAsync` → `XlsApplyReport(XlsLostContent Lost)`, `InspectAsync(source, ct)` → `XlsLostContent`. Kiểm tra `source.Type == Xls && FilePath != null` (sai → `ArgumentException`). Đọc/ghi đồng bộ trong `Task.Run` như `XlsxHandler`.
- `XlsLostContent` (public record): `bool IsKnown, int Formulas, int Comments, int DrawingObjects, int Hyperlinks, int DataValidations, int DefinedNames, int ChartSheets, bool HasMacros`; `bool HasAny`.
- `XlsToXlsxConverter` (internal): `ExcelReaderFactory.CreateBinaryReader(stream, { LeaveOpen = true })` → `SpreadsheetDocument.Create(MemoryStream)`, worksheet ghi bằng `OpenXmlWriter` (streaming). Mỗi sheet (`NextResult`): tên, `VisibleState` → `state`, `IsActiveSheet` → `activeTab`, `HeaderFooter` (+ `differentFirst`/`differentOddEven`), `MergeCells`, `GetColumnWidth` (0 → `hidden`), `RowHeight` (0 → dòng ẩn, khác mặc định → `customHeight`). Mỗi ô: `GetCellError` → `t="e"`; string → shared string (bỏ trùng); double/int → số; bool → `t="b"`; DateTime → OADate. Style: bộ (numFmt, căn ngang, căn dọc, thụt lề) bỏ trùng thành `cellXfs`; numFmt có sẵn (`GetNumberFormatIndex` < 164 mà chuỗi khớp) dùng index, còn lại thêm `numFmts` từ 164. Tham chiếu ô dùng `Xlsx/CellReferences`. Không ghi docProps.
- `BiffContentScanner` (internal): đọc stream `Workbook` (BIFF8) hoặc `Book` (BIFF5), duyệt bản ghi (type u16, len u16, bỏ qua CONTINUE). Đếm: FORMULA 0x0006, NOTE 0x001C, OBJ 0x005D trừ `ot` = 0x19 (comment), HLINK 0x01B8, DV 0x01BE, NAME 0x0018 không phải tên dựng sẵn, BOUNDSHEET 0x0085 loại chart; `HasMacros` = có stream `_VBA_PROJECT_CUR`.

**Thay đổi code cũ (internal, không đổi API public):**
- `Xlsx/CompoundFile`: thêm `TryReadStream(stream, name, out byte[])` (FAT chain + mini stream < 4096 byte, giới hạn kích thước chống file độc).
- `Xlsx/XlsxWorkbook`: thêm `Open(Stream content, string documentId)` (dùng chung phần mở package/bắt lỗi với `Open(DocumentSource)`).
- `Xlsx/XlsxHandler`: tách phần đọc thành `internal static IAsyncEnumerable<TextSegment> ReadWorkbookAsync(XlsxWorkbook, CancellationToken)` để `XlsHandler` gọi.
- `Xlsx/XlsxWriter`: thêm `Apply(Stream sourceContent, string documentId, Stream output, edits, ct)`; bản cũ gọi bản mới (`CopySource` nhận stream).

**Test** (`tests/Veil.Core.Tests/Documents/Xls/`), skill `csharp-xunit`:
- File mẫu thật sinh bằng Excel (COM, ẩn cửa sổ) từ dữ liệu **giả**: script `tests/TestFiles/xls/make-xls-fixtures.ps1` + các file .xls nhỏ commit vào `tests/TestFiles/xls/`:
  - `basic.xls`: 2 sheet thường + 1 ẩn + 1 rất ẩn; tiêu đề "Họ tên | SĐT | Email | CCCD"; SĐT dạng chữ và dạng số 9 chữ số; ngày, true/false, `#N/A`, công thức trả chữ chứa email, công thức số; dòng/cột ẩn, ô gộp, độ rộng cột, căn lề, định dạng số tự đặt; header/footer có SĐT; tiếng Việt.
  - `lost-parts.xls`: comment chứa SĐT, ảnh, text box, hyperlink mailto, data validation, tên vùng, biểu đồ.
  - `encrypted.xls` (mật khẩu mở), `excel95.xls` (lưu dạng Excel 5.0/95), `empty.xls`.
  - Copy sang output dir qua `Veil.Core.Tests.csproj` (`None Include ... CopyToOutputDirectory`). File xlsx đổi đuôi, file rác, file cắt cụt sinh trong code.
- Test: chuyển đổi (giá trị/kiểu/style/ẩn/gộp/độ rộng/header-footer, chạy 2 lần cho kết quả giống nhau); Extract (vị trí `XlsxLocation`, SĐT ô số được nhận, quy tắc cột áp theo tiêu đề); Apply (file gốc không đổi, validator sạch, quét lại 0 phát hiện, không còn giá trị gốc trong các part, không còn comment/ảnh); `BiffContentScanner` đếm đúng trên `lost-parts.xls`/`basic.xls`, `IsKnown=false` với rác; lỗi (`PasswordProtected`, `UnsupportedFormat`, `Corrupted`, `Locked`, `ArgumentException`, hủy); `CompoundFile.TryReadStream`.

## 4. Đợt triển khai (tuần tự, sub-agent Sonnet)
- **Đợt 1 – nền + file mẫu:** script Excel COM + sinh 5 file mẫu; `CompoundFile.TryReadStream`; `BiffContentScanner` + `XlsLostContent`; refactor `XlsxWorkbook.Open(Stream…)`, `XlsxHandler.ReadWorkbookAsync`, `XlsxWriter.Apply(Stream…)`. Test: Xls (scanner, compound) + toàn bộ namespace `Veil.Core.Tests.Documents.Xlsx` (vì refactor).
- **Đợt 2 – chuyển đổi + handler:** package reference, `XlsToXlsxConverter`, `XlsHandler`, `XlsApplyReport`, test chuyển đổi/extract/apply/lỗi.

## 5. Kiểm tra
- `dotnet build Veil.slnx` 0 warning; `dotnet format Veil.slnx --verify-no-changes`.
- `dotnet test --project tests/Veil.Core.Tests --filter-namespace "Veil.Core.Tests.Documents.Xls"` + `--filter-namespace "Veil.Core.Tests.Documents.Xlsx"`; độ phủ `--coverlet-include "[Veil.Core]Veil.Core.Documents.Xls.*" --coverlet-threshold 80`.
- Mở thử 1 file xuất bằng Excel thật (COM, ẩn) để chắc không bị đòi sửa file.
- Không chạy toàn bộ test.

## 6. Kết quả & điểm lệch so với plan
- **Kết quả:** 189 test Xls (độ phủ 91,8%) + 248 test Xlsx + 126 test Docx pass; build 0 warning, format sạch. Excel thật (COM, ẩn) mở mọi file xuất không đòi sửa, dữ liệu/bố cục khớp.
- **Thêm ngoài plan:** `CompoundFile.HasEntry` (macro `_VBA_PROJECT_CUR` là storage), `CompoundFile.HasAnyStream` (phân biệt file Word đổi đuôi → `UnsupportedFormat` với .xls cắt cụt → `Corrupted`); file mẫu `autofilter.xls`, `special.xls`; script có tham số `-Only` (chạy `pwsh -Command "& ./make-xls-fixtures.ps1 -Only a,b"`).
- **BiffContentScanner:** gặp FILEPASS (mã hóa) → `Unknown`; macro sheet/VB module cũng bật `HasMacros`; FORMULA đếm cả 0x0206/0x0406; mũi tên autofilter (OBJ combo box, drop style 2, không có công thức) **không** tính là hình vẽ.
- **Converter:** sheet đang mở luôn là sheet hiện (nếu sheet đang mở bị ẩn → sheet hiện đầu tiên; mọi sheet ẩn → hiện sheet đầu). Định dạng số có sẵn chỉ giữ id cho nhóm không phụ thuộc locale (1-4, 9-22, 37-40, 45-49), còn lại ghi thành chuỗi tự đặt. Giờ-không-ngày trừ 1 ngày (ExcelDataReader trả 1899-12-31); `[h]:mm:ss` (TimeSpan) ghi `TotalDays`. Ký tự điều khiển → `_xHHHH_`, `_xHHHH_` có sẵn → `_x005F_xHHHH_`; `SharedStringReader` không đổi (đọc/ghi cùng trên chuỗi thô → offset nhất quán; chữ quét hiện `_x0001_`).
- **Hạn chế đã biết:** mất wrap text (ExcelDataReader không đọc); cột ẩn chỉ thấy tới cột cuối có dữ liệu; chart sheet bị bỏ (file chỉ có chart sheet → một "Sheet1" trống); chưa đo file 65.536 × 256 (#20). `InspectAsync` không kiểm tra mật khẩu/định dạng trước, file không đọc được → `IsKnown=false` (chỉ ném `Locked`).
- **Lỗi có sẵn từ #9 phát hiện khi test (chưa sửa):** header/footer xlsx được quét ở dạng thô gồm mã định dạng → `&Lcskh@example.com` cho ra email `Lcskh@example.com`, thay thế sẽ ăn mất chữ `L` của mã `&L`. Ghi vào "Đề xuất cải tiến".

## 7. Tài liệu cập nhật khi xong
- `docs/requirements.md` F01: chi tiết .xls (giữ gì, mất gì, báo cáo).
- `docs/architecture.md` §4 (Xls/, `XlsLostContent`), §6 (chuyển đổi trong bộ nhớ, không song song theo sheet), mục lưu ý xls.
- `docs/decisions.md` ADR-004: bổ sung dòng "Hệ quả" (giữ thêm bố cục, báo phần mất cụ thể) – không đổi quyết định.
- `docs/progress.md`: #12 xong, nợ cho #13 (metadata .xls tự sạch), #14 (đuôi `.xlsx`, đưa `XlsLostContent` vào báo cáo), #15/#16 (hiện "sẽ xuất ra .xlsx" + phần mất), nhật ký phiên.
