# Plan 23: Tăng tốc xuất xlsx

## Context
Đề xuất cải tiến từ smoke test #20 (progress, mục "Đề xuất cải tiến"). Với workbook 30 sheet × 30.000 dòng (~1 triệu ô), xuất kèm kiểm chứng F20 mất 9,5–15,5 giây. Chưa có NFR riêng cho bước xuất. Có ba điểm chạy một luồng:
- `XlsxWriter.Rewrite` ghi từng sheet một;
- `ApplyService.VerifyAsync` quét lại cả file trên một luồng, trong khi `BatchRunner` quét song song theo sheet;
- `ApplyService.BuildPlans` chạy một luồng (đây là chủ ý, để thứ tự `PseudonymMap` là file → vị trí).

Ràng buộc:
- gói OpenXml/ZIP của file xuất không ghi song song được;
- `SharedStringEdits` và `TablePlans` dùng chung giữa các sheet;
- thứ tự `PseudonymMap` phải giữ nguyên;
- file gốc không đổi; log không chứa giá trị gốc.

Người dùng duyệt plan ngày 2026-12-21. Đề xuất "Gần đây" thêm nhiều file không làm trong phiên này.

## 1. Quyết định (người dùng trả lời 2026-12-21, sau số đo đợt 1)
1. **Phạm vi:** làm hai việc, kiểm chứng song song theo sheet (đợt 2) và gộp bước metadata của sheet vào lượt ghi (đợt 3, có ADR-018). Không làm ghi sheet song song.
2. **NFR:** thêm NFR chính thức cho bước xuất vào `requirements.md`, ngưỡng lấy theo số đạt được sau khi tối ưu, biên 1,5× như các test hiệu năng.
3. **Số luồng:** dùng cùng cách tính số sheet song song như lúc quét (`BatchOptions.DefaultMaxParallelSheets`), không thêm cài đặt mới.

## 2. Thiết kế
### Đợt 1: đo
- Tách thời gian trên kịch bản `Export_Workbook_30SheetsBy30000Rows_WithVerificationAsync` theo các pha `ExportProgress`: lập plan (trước Writing), ghi + metadata (Writing → Verifying), kiểm chứng (Verifying → Done). In các số này ra output test.
- Để biết chi tiết bên trong bước ghi (chép gói, ghi sheet, shared strings, pivot, metadata), đo tạm bằng Stopwatch và không commit phần đo tạm này.

### Đợt 2: kiểm chứng song song theo sheet
- `ExportOptions` thêm `MaxParallelSheets`, mặc định `BatchOptions.DefaultMaxParallelSheets`. Đây là giới hạn chung cho mọi file đang xuất: một `SemaphoreSlim` trong `ExportContext`, giống `BatchRunner`.
- `VerifyAsync`: khi handler kiểm chứng là `XlsxHandler`, lấy `GetSheetCount` rồi quét từng sheet bằng `ExtractSheetAsync`, song song trong giới hạn trên. Kết quả mỗi sheet giữ riêng, rồi nối theo thứ tự sheet, để `remaining` và `skippedFound` giống hệt bản tuần tự. Các loại file khác giữ nguyên đường cũ.
- Phải kiểm tra rằng `ExtractSheetAsync` trên mọi sheet phủ đủ những gì `ExtractAsync` đọc. Làm theo cách `BatchRunner` đang quét xlsx; phần nằm ngoài sheet nào thì quét riêng nếu có.
- Test: kiểm chứng song song cho kết quả giống tuần tự (cùng danh sách còn sót theo thứ tự, cùng số giá trị giữ lại) trên workbook nhiều sheet có giá trị sót ở nhiều sheet; hủy giữa chừng; `MaxParallelSheets` < 1 → lỗi.

### Đợt 3: gộp bước metadata của sheet vào lượt ghi (ADR-018)
- Hiện tại `XlsxMetadataCleaner` ghi lại mọi sheet một lần nữa bằng `StreamingPartRewriter` + `XlsxSheetFilter`, chỉ để làm ba việc: bỏ `r:id` của `pageSetup`, bỏ ẩn dòng/cột, và gỡ `legacyDrawing` của note đã xóa.
- Mới: `XlsxWriter`/`WorksheetWriter` nhận thêm tùy chọn dọn sheet `XlsxSheetCleanup(RemovePrinterLinks, Unhide)` và làm hai việc đầu ngay trong lượt ghi (dòng: thuộc tính `row`; `cols`/`pageSetup`: phần tử cấp 1 đã được nạp). Quy tắc dùng chung một chỗ với `XlsxSheetFilter`, không chép hai nơi. Số dòng/cột đã bỏ ẩn được báo trong `XlsxApplyReport`.
- `XlsxHandler`/`XlsHandler` có thêm overload `ApplyWithReportAsync(..., cleanup, ct)`. `IDocumentHandler` không đổi. `ApplyService` tạo cleanup từ `MetadataOptions` (chỉ khi `Enabled`, với `Unhide = UnhideSheets`).
- `MetadataCleaner.CleanAsync` nhận thêm thông tin các worksheet đã được dọn (kèm số đã bỏ ẩn, cộng vào `HiddenSheets`). Khi đó `XlsxMetadataCleaner` bỏ qua ghi lại worksheet, trừ sheet có `legacyDrawing` cần gỡ vì note đã bị xóa (trường hợp hiếm, vẫn dùng đường cũ). Chart sheet vẫn đi đường cũ. Gọi không kèm thông tin này thì hành vi giữ như cũ.
- Test: kết quả (nội dung part, `MetadataReport`) giống hệt đường cũ với các tổ hợp: bật/tắt tổng, bật/tắt bỏ ẩn, có/không printer settings, dòng/cột ẩn, cột rộng 0, nhóm thu gọn, note bị xóa có `legacyDrawing`, chart sheet, cả .xls. Không còn `r:id` trỏ tới printer settings, validator không thêm lỗi.

### Số đo đợt 1 (2026-12-21, Release, 3 lần chạy, 16 luồng)
- Tổng thời gian: 9,42–9,58 giây (129.000 chỗ thay, file ra 6,8 MB, đỉnh working set ~0,6 GB).
- Lập plan: 0,16–0,18 giây.
- Ghi: 4,1–4,2 giây, gồm
  - chép gói: 0,05 giây;
  - ghi 30 sheet tuần tự: 2,8–3,0 giây;
  - bảng và shared strings: 0,45–0,56 giây;
  - pivot và liên kết ngoài: ~0 giây;
  - đóng và lưu gói: 0,55 giây.
- Metadata: 2,7–2,8 giây. `XlsxMetadataCleaner` ghi lại mọi sheet thêm một lần nữa qua `StreamingPartRewriter` (thiết lập máy in, bỏ ẩn dòng/cột).
- Kiểm chứng: 2,3–2,4 giây.
- Kết luận: thời gian chia khá đều cho ba chỗ là ghi sheet, metadata và kiểm chứng. Cả ba đều chạy một luồng.

### Kết quả đợt 2 (2026-12-21)
- Làm đúng thiết kế (mỗi sheet gọi `ExtractSheetAsync` riêng) thì chậm hơn bản cũ: 7,0–7,2 giây so với 5,95 giây. Lý do là mỗi lần gọi lại nạp bảng chuỗi dùng chung (~1 triệu chuỗi).
- **Lệch plan (người dùng đồng ý 2026-12-21):** thêm lớp public `XlsxSheetReader`, tạo bằng `XlsxHandler.CreateSheetReader`. Lớp này nạp bảng chuỗi một lần rồi dùng chung cho mọi sheet; bảng chỉ được đọc nên đọc từ nhiều luồng an toàn. `XlsxWorkbook.UseSharedStrings` (internal). `BatchRunner` cũng nạp lại bảng ở mỗi sheet, nhưng phần này để nguyên, ngoài phạm vi.
- `ExtractSheetAsync` trên mọi sheet phủ đủ những gì `ExtractAsync` đọc, vì cả hai cùng gọi `ReadSheet` theo thứ tự sheet.
- Sheet nào lỗi thì hủy các sheet còn lại và ném lại lỗi gốc, giống `BatchRunner`.
- Số đo: lúc đo, máy chậm gấp ~3 lần lúc đo đợt 1, nên chỉ so trong cùng phiên. Kiểm chứng từ 5,95 xuống 3,3–3,5 giây (~-44%).
- Test: thêm 6 test trong `ApplyServiceTests` và 3 test trong `XlsxHandlerExtractTests`; 105/105 pass.

### Kết quả đợt 3 (2026-12-21)
- Đã làm theo thiết kế; ghi ở ADR-018.
- `XlsxSheetCleanup` (internal) chứa quy tắc. Nó dọn cả `pageSetup` trong `customSheetViews`, giống đường cũ.
- Overload mới của handler là internal. `XlsxApplyReport`/`XlsApplyReport` có thêm `ShownRowsAndColumns`, mặc định 0.
- `MetadataCleaner` có overload `CleanAsync(package, type, options, shownByWriter, ct)`. Overload cũ giữ nguyên hành vi.
- Part worksheet không có trong danh sách sheet vẫn đi đường cũ, vì writer không ghi part đó.
- Test:
  - thêm `XlsxSheetCleanupTests` (17 test quy tắc);
  - thêm `XlsxSheetCleanupEquivalenceTests`: so mọi part dạng XML chuẩn hóa và so `MetadataReport` với đường cũ. Các trường hợp: bật/tắt tổng, bỏ ẩn, comment; nguồn có note + `legacyDrawing`, printer settings, sheet/dòng/cột ẩn, cột rộng 0, nhóm thu gọn, chart sheet, part mồ côi, nguồn .xls; validator không thêm lỗi; file gốc không đổi;
  - thêm 3 test đầu-cuối trong `ApplyServiceTests`.
  - Kết quả: namespace Metadata 85/85, Documents.Xlsx + Documents.Xls 547/547, `ApplyServiceTests` + `ReportBuilderTests` 65/65.
- Số đo xen kẽ cũ/mới trong cùng trạng thái máy (lúc máy chậm): ghi + metadata ~14,3 → ~9,2 giây; kiểm chứng không đổi.
- Hạn chế: xem ADR-018 (phần tử lạ ở cấp 1).

## 3. Kiểm tra
- Nội dung part của file xuất giống bản tuần tự.
- Quét lại cho 0 phát hiện, file gốc không đổi.
- Chỉ chạy test liên quan: namespace Xlsx/Pipeline của `Veil.Core.Tests`, và test hiệu năng với `VEIL_PERF=1`.

## 4. Kết quả
- **Xuất + kiểm chứng 1 triệu ô:** 12,0–12,7 giây, đo lúc máy chậm gấp ~3 lần (quét mất 12–13 giây thay vì ~4). Trong cùng trạng thái máy, code cũ mất khoảng 19–20 giây. Lúc máy bình thường ước còn ~5–6 giây, so với 9,5 giây trước đây (chưa đo lại được).
- **NFR mới (`requirements.md`):** < 20 giây, RAM < 2 GB. `PerfLimits.XlsxExport` hạ từ 24 xuống 20 giây.
- **Lệch plan:** thêm `XlsxSheetReader` ở đợt 2 (người dùng đồng ý); `XlsxSheetCleanup` để internal.
- **Commit:** `d61f5ee` (đo), `5891449` (kiểm chứng song song), và commit của đợt 3.
