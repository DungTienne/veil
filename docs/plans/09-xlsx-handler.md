# Plan 09: Xlsx handler (đọc streaming + ghi file mới)

> Trạng thái: Đã xong (2026-12-11)
> Backlog: #9 · Chức năng: F01 (xlsx) · Mockup: - (Core)
> Chế độ chạy: Tuần tự (2 sub-agent nối tiếp)

## Context
Pipeline (#6) đã chạy trên văn bản thường. Phần này viết `XlsxHandler : IDocumentHandler`, để Veil đọc được mọi chỗ có chữ trong file `.xlsx` và ghi ra file mới đã thay, đúng nguyên tắc file gốc không bao giờ bị sửa. Quy mô mục tiêu: tới 30 sheet, ~1 triệu ô/file (F09), nên phải đọc theo kiểu streaming. Phần việc sau dùng lại handler này:
- quy tắc theo cột (#10);
- xls → xlsx (#12);
- metadata (#13);
- lô, song song theo sheet, kiểm chứng F20 (#14).

## 1. Mục tiêu
- `ExtractAsync` trả `TextSegment` cho:
  - ô chuỗi (shared/inline/rich text), ô số;
  - hằng chuỗi trong công thức;
  - ghi chú (note) và comment dạng luồng;
  - header/footer;
  - chữ trong hình vẽ/text box và tiêu đề biểu đồ;
  - danh sách chọn (data validation).
  - Quét mọi sheet, kể cả sheet/dòng/cột ẩn.
- `ApplyAsync` ghi bản sao có các edit đã duyệt, giữ nguyên định dạng. Bản sao không còn bản dữ liệu cũ nào lưu sẵn:
  - kết quả công thức;
  - pivot cache;
  - chart cache;
  - shared string bị bỏ.
- File gốc không đổi (test so SHA-256). File xuất hợp lệ theo `OpenXmlValidator`.

## 2. Quyết định nghiệp vụ (người dùng trả lời 2026-12-11)
| # | Câu hỏi | Người dùng chọn |
|---|---|---|
| 1 | Kết quả lưu sẵn của công thức | **Xóa kết quả lưu sẵn của mọi công thức**, đánh dấu tính lại khi mở (`fullCalcOnLoad`), xóa `calcChain` |
| 2 | Pivot table / biểu đồ | **Xóa bản sao dữ liệu, để Excel làm mới khi mở**; báo cáo ghi rõ file có pivot/biểu đồ |
| 3 | Dòng tiêu đề cột | **Tự đoán trong 10 dòng đầu**: dòng đầu tiên có ≥ 2 ô chữ và không có ô số. Không thấy thì không có tiêu đề |
| 4 | Nơi quét thêm | **Text box / hình vẽ có chữ** và **danh sách chọn (data validation)**. **Không** quét tên sheet và tên vùng |
| 5 | Hyperlink (hỏi sau đợt 2) | **Quét đích liên kết (mailto:/tel:/web) và chữ gợi ý (tooltip)**, thay như chữ thường; giá trị bị thay thì đích liên kết đổi theo |
| 6 | Dữ liệu nhúng (hỏi sau đợt 2) | **Gỡ file Excel nhúng của biểu đồ**; **quét alt text** của ảnh/hình và **chữ trong SmartArt** |
| 7 | Liên kết ngoài (hỏi sau đợt 3) | **Xóa bản giá trị lưu sẵn của file Excel khác, giữ liên kết** |
| 8 | Tiêu đề Bảng Excel bị thay trùng tên (hỏi sau đợt 3) | **Thêm số cho tên trùng** (2, 3…; ô tiêu đề đổi theo) và **sửa tham chiếu cấu trúc** `Table1[Cột]` trong công thức |
| 9 | Nhóm trong pivot (hỏi sau đợt 3) | **Làm rỗng luôn**; nếu không hợp lệ thì gỡ bảng pivot |

**Đề xuất của mình, chốt khi duyệt plan:**
- **Ô số** (vd. SĐT mất số 0 `912345678`): quét theo chuỗi số lưu trong file. Khi bị thay thì đổi thành ô chữ (inline string), giữ style. Ô ngày, logic, lỗi thì bỏ qua.
- **Shared string dùng chung:** mỗi ô là một segment riêng, nên duyệt được theo từng ô.
  - Ô bị thay nhận chuỗi mới.
  - Chuỗi cũ không còn ô nào trỏ tới thì bị ghi đè thành rỗng (giữ nguyên chỉ số), nên giá trị gốc không còn nằm trong file.
- **Rich text** (nhiều đoạn định dạng trong một ô): ghép thành một chuỗi để quét. Khi thay, đặt giá trị mới vào đoạn đầu và cắt phần ở các đoạn sau, giữ định dạng đoạn đầu (giống cách docx sẽ làm).
- **Công thức:** mỗi hằng chuỗi trong công thức là một segment. Thay xong thì escape `"` đúng cú pháp.
- **Pivot:**
  - Xóa `pivotCacheRecords`, làm rỗng `sharedItems`, đặt `refreshOnLoad`.
  - Nếu cách này làm file không qua được `OpenXmlValidator` thì xóa hẳn bảng pivot đó, và báo cáo ghi cảnh báo "đã gỡ bảng pivot".
- **Biểu đồ:** xóa `strCache`/`numCache` (giữ công thức tham chiếu). Tiêu đề/nhãn chữ trong biểu đồ được quét như chữ trong hình vẽ.
- **Header/footer:** quét cả chuỗi (gồm mã `&L`, `&P`…). Detector không bắt các mã này.
- **Context cho detector:** ô dưới dòng tiêu đề có `Context` = chữ tiêu đề cột. Segment khác không có context.
- **File có mật khẩu (mã hóa) / hỏng / không phải xlsx:** ném `DocumentReadException(FileErrorCode)`. #14 bắt lỗi này và chuyển thành kết quả có mã lỗi (conventions §4). `FileErrorCode` theo đúng ví dụ trong conventions.
- **Không xử lý ở phần này:** metadata/tác giả, kể cả danh sách người comment (#13); `.xlsm`.

## 3. Thiết kế
**Model** (`src/Veil.Core/Model/`):
- `XlsxLocation(DocumentId, int SheetIndex, string SheetName, XlsxPart Part, string? CellReference, int Index = 0)` : `Location`.
  - `Index` = thứ tự hằng chuỗi trong công thức / mục header-footer / hình / data validation.
  - Không có chuỗi hiển thị (ADR-011).
- `XlsxPart` enum: `Cell, Formula, Note, ThreadedComment, HeaderFooter, Drawing, Chart, DataValidation`.

**Documents** (`src/Veil.Core/Documents/`):
- `FileErrorCode` (enum, như conventions §4) + `DocumentReadException`.

**`Documents/Xlsx/`:**
- `XlsxHandler` (public sealed):
  - `ExtractAsync` mở file chỉ đọc (`FileAccess.Read, FileShare.Read`) và chạy lần lượt các sheet.
  - Public `int GetSheetCount(DocumentSource)` + `IAsyncEnumerable<TextSegment> ExtractSheetAsync(DocumentSource, int sheetIndex, ct)`, để #14 quét song song theo sheet (ADR-007; mỗi lời gọi tự mở package).
- `SharedStringReader`: nạp bảng shared string thành mảng (text + có rich text hay không).
- `WorksheetReader`: dùng `OpenXmlReader` cho ô; đoán dòng tiêu đề; tách hằng chuỗi công thức (`FormulaLiterals`).
- `PartTextReader`: note, threaded comment, header/footer, drawing/chart text, data validation.
- `XlsxWriter` (cho `ApplyAsync`):
  - Chép byte nguồn vào `output`, mở `output` ở chế độ sửa; nguồn mở chỉ đọc riêng.
  - Mỗi worksheet ghi lại theo kiểu streaming `OpenXmlReader` → `OpenXmlWriter` vào part đích: áp edit, xóa `<v>` của ô công thức, đổi ô số bị thay thành inline string.
  - Sau đó: bảng shared string (thêm/đè rỗng), part phụ (comment, drawing, chart, pivot), `calcPr fullCalcOnLoad`, xóa `calcChain`.
  - Trả `XlsxApplyReport` (có pivot/biểu đồ không, đã gỡ pivot nào) để #14 đưa vào báo cáo.
- Edit nằm ngoài segment hoặc chồng nhau thì `ArgumentException`.
- Đăng ký trong `DocumentSource.TryGetType` (đã có `.xlsx`).

**Test** (`tests/Veil.Core.Tests/Documents/Xlsx/`):
- File mẫu sinh bằng code (`XlsxTestFileBuilder`, dữ liệu giả) trong thư mục tạm của test. Không commit file nhị phân.
- Extract:
  - Mỗi loại part có ít nhất 1 test: shared/inline/rich/số, công thức, note, threaded, header/footer, drawing, chart, data validation.
  - Sheet/dòng/cột ẩn.
  - Đoán tiêu đề: có dòng tên báo cáo ở trên; không có tiêu đề.
  - File mã hóa/hỏng → `FileErrorCode`.
  - Hủy bằng `ct`.
- Apply:
  - Round-trip: chỉ chuỗi đã duyệt đổi, phần còn lại giữ nguyên (style, độ rộng cột, sheet ẩn).
  - Shared string dùng chung, khi chỉ 1 trong 2 ô bị thay; chuỗi cũ không còn trong file.
  - Ô số → chữ, giữ style.
  - Rich text.
  - Hằng chuỗi công thức có `"`.
  - Không còn `<v>` của công thức, có `fullCalcOnLoad`, không còn `calcChain`.
  - Pivot cache rỗng + `refreshOnLoad`; chart không còn cache.
- Hash SHA-256 file nguồn trước/sau `Apply` không đổi.
- `OpenXmlValidator` không báo lỗi.
- Đọc lại file xuất bằng `ExtractAsync` + `Scanner` profile mặc định thì không còn phát hiện nào (giống F20).

## 4. Task
### Đợt 1 (phiên chính, ngay sau khi duyệt)
- [x] **T1**: lưu plan vào `docs/plans/09-xlsx-handler.md`; ghi quyết định 1-4 + đề xuất vào `docs/requirements.md` F01.

### Đợt 2 (sub-agent Sonnet A, đọc)
- [x] **T2**: `XlsxLocation`, `XlsxPart`, `FileErrorCode`, `DocumentReadException`.
- [x] **T3**: `XlsxTestFileBuilder` (sinh đủ mọi loại part) + `XlsxHandler.ExtractAsync`/`ExtractSheetAsync`/`GetSheetCount` + các reader + test extract.

### Đợt 3 (sub-agent Sonnet B, ghi; chạy sau khi đợt 2 xong và phiên chính kiểm tra)
- [x] **T4**: `XlsxWriter` + `ApplyAsync` + `XlsxApplyReport` + test apply/hash/validator/quét lại.

### Đợt 4 (phiên chính)
- [x] **T5**: review (cả hiệu năng theo skill `analyzing-dotnet-performance`), kiểm tra (mục 5), cập nhật architecture §4 (Location xlsx), progress, plan 09, commit `feat(core): add xlsx handler`.

## 5. Kiểm tra
- `dotnet build Veil.slnx` 0 warning; `dotnet format Veil.slnx --verify-no-changes`.
- Chỉ chạy test liên quan:
  - `--filter-namespace "Veil.Core.Tests.Documents.Xlsx"`, độ phủ `[Veil.Core]Veil.Core.Documents.Xlsx.*` ≥ 80%.
  - `--filter-class "Veil.Core.Tests.Documents.DocumentSourceTests"`.
  - Không chạy toàn bộ test. Không chạy test App vì App không đổi.

## 6. Thay đổi so với lúc duyệt
- **Đọc thêm** (quyết định 5-6):
  - `XlsxPart.Hyperlink`: đích `mailto:`/`tel:`/`http(s)`, tooltip, display nếu khác chữ trong ô. `Index = 3 × thứ tự + loại`.
  - `XlsxPart.AltText`: `descr`/`title` của `xdr:cNvPr`. `Index = 2 × thứ tự + loại`.
  - `XlsxPart.SmartArt`: đoạn chữ trong diagram data.
  - Quy ước `Index` của mọi part ghi trong XML doc của `XlsxLocation`.
- **File OLE:** có stream `EncryptionInfo` → `PasswordProtected`; file OLE khác (vd. `.xls` đổi đuôi) → `UnsupportedFormat`. Đọc thư mục OLE bằng tay (`CompoundFile`).
- **Ghi:**
  - Mỗi worksheet ghi lại theo kiểu streaming. Phần không liên quan được chép nguyên (mergeCells, cols, extLst, `mc:Ignorable`).
  - Bảng shared string cũng ghi streaming. Chuỗi không còn ô nào dùng bị ghi đè thành rỗng.
  - `t="str"` sửa tại chỗ.
  - Bản sao chữ trong `mc:Fallback` và drawing lưu sẵn của SmartArt cũng được thay.
  - Hyperlink bị thay mà không còn là URI hợp lệ (vd. `mailto:[EMAIL]`) thì thành URI tương đối, nên liên kết chết nhưng file vẫn hợp lệ.
- **Pivot:** với `OpenXmlValidator` thật, pivot được **làm rỗng và giữ lại**, không bị gỡ. Chi tiết:
  - Xóa records, làm rỗng `sharedItems`, đặt `refreshOnLoad` và `saveData="0"`.
  - `items` của pivot table về mặc định.
  - `fieldGroup`: bỏ min/max của `rangePr`. `groupItems`/`discretePr` giữ một phần tử trống, vì validator không chấp nhận danh sách rỗng.
  - Đường dự phòng "gỡ bảng pivot" có test bằng cách tiêm lỗi kiểm tra.
  - Bộ lọc người dùng đặt trong pivot bị mất (Excel dựng lại khi mở).
- **Bảng Excel:**
  - Tên cột trùng thì thêm số; tiêu đề sửa thành rỗng thì thành `Column<n>` như Excel.
  - Cột đã duyệt trùng với cột không sửa thì cột đã duyệt nhận hậu tố.
  - Tham chiếu cấu trúc được sửa trong công thức ô (mọi sheet), `calculatedColumnFormula`, tên vùng và data validation. **Chưa** sửa trong định dạng có điều kiện.
- **Liên kết ngoài:** xóa ô lưu sẵn trong `ExternalSheetData`, giữ liên kết.
- **API mới:** `XlsxHandler.ApplyWithReportAsync` → `XlsxApplyReport(HasPivotTables, HasCharts, HasExternalLinks, RemovedPivotTables, RemovedChartWorkbooks)`. `ApplyAsync` của `IDocumentHandler` giữ nguyên. `GetSheetCount`/`ExtractSheetAsync` cho quét song song (#14).
- **Edit sai** được phát hiện lúc gặp segment tương ứng. Khi đó `output` dở dang và người gọi phải bỏ (ApplyService #14 ghi ra file tạm nên tự bỏ được).
- **Hiệu năng** (chạy thử 100k dòng, 500k ô, 66k edit): 1,8 giây, đỉnh working set ~305 MB, phần lớn do `ZipArchive` ở chế độ sửa giữ part chưa nén. Đo kỹ ở #20.
- **Hạn chế đã biết** (chưa xử lý):
  - chữ trong khung ghi chú VML cũ;
  - tên vùng;
  - nội dung mở rộng `x14` (vd. data validation mở rộng);
  - custom XML parts;
  - alt text của hình trong biểu đồ (`cdr:cNvPr`);
  - tham chiếu cấu trúc trong định dạng có điều kiện.
- **Kết quả kiểm tra:**
  - Test: 225 test Xlsx (độ phủ 94.7%) + 17 test Documents pass.
  - File gốc không đổi (so SHA-256); file xuất không thêm lỗi theo `OpenXmlValidator`.
  - Quét lại file xuất bằng profile mặc định: 0 phát hiện, và không còn giá trị giả nào trong mọi part XML.
