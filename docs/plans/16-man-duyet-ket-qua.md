# Plan 16: Màn Duyệt kết quả (gom theo giá trị, lọc, chi tiết, bulk, co giãn)

> Backlog: #16 · Chức năng: F05, F07 · Mockup: `mockups/review.html`
> Trạng thái: Đã xong (2026-12-14)
> Chế độ chạy: Tuần tự (3 đợt, sub-agent Sonnet, commit từng đợt)

## Context
#15 đã có màn Làm sạch file chạy thật; kết quả quét nằm ở `CleanFilesViewModel.ScannedResults` + `ScanProfile`, nút "Duyệt" đang luôn tắt (`CanReview => false`). #14 đã có `ApplyService.ExportAsync(ExportRequest)` nhận danh sách finding được duyệt cho từng file. Phần này làm bước 3 của luồng: người dùng xem các giá trị bị phát hiện (gom theo giá trị), bỏ chọn / bỏ qua / thêm vào ngoại lệ, đổi cách xử lý riêng cho một giá trị, xem ngữ cảnh + lý do + kết quả sau xử lý, rồi (ở #17) xuất. Đầu ra cho #17: `ReviewViewModel.BuildExportRequest(options)`.

## 1. Quyết định (người dùng trả lời 2026-12-14)
| # | Câu hỏi | Người dùng chọn |
|---|---|---|
| 1 | Độ tin cậy (Core chỉ có Cao/Trung bình) | **Giữ 2 mức, chọn sẵn cả 2.** Ô tóm tắt "Cần xem lại" đổi thành "Tin cậy trung bình" (bấm để lọc) |
| 2 | Đổi cách xử lý riêng 1 giá trị | **Có, sửa Core**: bảng ghi đè theo giá trị trong yêu cầu xuất |
| 3 | Ngữ cảnh + lý do | **Lưu lúc quét**: đoạn ngữ cảnh ngắn (~40 ký tự mỗi bên) + lý do phát hiện gắn vào finding, chỉ trong RAM |
| 4 | Duyệt khi vẫn đang quét | **Báo + bấm để nạp**: InfoBar "Có thêm N file đã quét xong · Thêm vào" |
| 5 | Mức bỏ chọn | **Theo giá trị + từng vị trí**: checkbox dòng áp cho cả giá trị; khung chi tiết có checkbox từng vị trí; dòng hiện "Một phần" |
| 6 | "Luôn bỏ qua" | **Lưu ngay** vào danh sách ngoại lệ của bộ quy tắc đang dùng; giá trị chuyển "Ngoại lệ"; InfoBar có **Hoàn tác** |
| 7 | Ngoại lệ có sẵn (Core chỉ đếm) | **Một dòng tổng**: "N lần xuất hiện nằm trong danh sách ngoại lệ, được giữ nguyên" |
| 8 | Thanh "Đã duyệt" ở khung File | **Bỏ**, thay bằng "N giá trị · M sẽ xử lý · K sheet" |

**Đề xuất của mình, chốt khi duyệt plan:**
- **Gom** theo khóa `(Kind, RuleId, khóa chuẩn hóa ValueKey)` trên **cả lô** (cùng khóa với mã giả nhất quán). Giá trị hiển thị = cách viết xuất hiện nhiều nhất; chi tiết ghi "gom cả dạng …" (tối đa 3 dạng khác).
- **Sắp xếp** mặc định: số lần giảm dần, rồi thứ tự xuất hiện đầu tiên. Không có sắp theo cột (sau MVP).
- **Lọc**: ô tóm tắt (loại/tin cậy), file (khung trái hoặc ComboBox khi hẹp), sheet (chỉ khi lọc 1 file Excel), độ tin cậy, tìm giá trị (chứa, không phân biệt hoa/thường, so cả dạng chuẩn hóa: gõ `0912345678` thấy `0912 345 678`). Lọc file chỉ thu hẹp dòng; quyết định vẫn áp cho mọi file.
- **"Kết quả sau khi xử lý"** tính bằng Core (`ReviewPreview`) theo đúng thứ tự xuất: mã giả đánh số lại khi bỏ chọn (debounce 0,3 s). Dữ liệu giả hiện ví dụ + tooltip "đổi mỗi lần xuất". Dòng bỏ qua hiện "Giữ nguyên"; ngoại lệ hiện "Ngoại lệ".
- **Lý do** (`FindingEvidence` cờ): Đúng định dạng (theo loại, vd. "di động Việt Nam") · Có từ khóa ngữ cảnh gần giá trị · Nằm trong cột có tiêu đề khớp · Theo quy tắc "<tên>". Chi tiết gộp lý do của mọi vị trí.
- **Vị trí** (App `LocationFormatter`, chuỗi trong resx): Excel `Sheet!D15`, ghi chú/comment/công thức `Sheet!D15 · ghi chú`, header/footer `Sheet · Header trang lẻ · giữa`, hình vẽ/biểu đồ/DV/hyperlink/alt text/SmartArt theo tên phần. Word: `Thân văn bản · đoạn 12`, `Bảng 2 · dòng 3, cột 1`, `Header/Footer mục 1`, `Chú thích cuối trang`, `Comment 3`, `Hộp văn bản`, chữ đã xóa ghi "(chữ bị xóa, sẽ bị gỡ)". Cột "Xuất hiện ở" = 2 sheet/phần đầu + "+N".
- **Chi tiết vị trí**: trang 50 dòng, nút "Xem thêm vị trí"; ngữ cảnh tô giá trị (`HighlightedText` có sẵn).
- **Bulk**: chọn nhiều dòng (Ctrl/Shift) → BulkBar: Xử lý / Bỏ qua / Luôn bỏ qua. Checkbox tiêu đề = chọn/bỏ mọi dòng đang lọc. "Chấp nhận tin cậy cao" = chọn mọi giá trị Cao (không đụng ngoại lệ).
- **Nút con mắt**: ẩn giá trị và ngữ cảnh bằng `•` ở bảng + chi tiết (mặc định hiện).
- **Ghi đè cách xử lý**: ComboBox 6 cách; nhãn/mã giả dùng nhãn của quy tắc. Ghi đè nằm trong phiên duyệt, không ghi vào bộ quy tắc. Đổi bộ quy tắc / quét lại cả danh sách → phiên duyệt bắt đầu lại; bỏ file → bỏ giá trị của file đó, giữ quyết định khác.
- **Khung File**: "Tất cả file" + từng file (logo, "N giá trị · M sẽ xử lý · K sheet"). Chọn file .xls → InfoBar caution "Sẽ xuất ra .xlsx và mất: …" từ `XlsLostContent`; `SheetsWithoutHeader` → ghi chú caution.
- **Điều hướng**: Duyệt là bước con trong trang Làm sạch file (rail vẫn chọn "Làm sạch file"). "Quay lại" giữ quyết định. Nút "Duyệt kết quả" / "Duyệt file đã xong" bật khi có ≥ 1 file quét xong.
- **"Tiếp tục: Xuất file"** hiện nhưng tắt, tooltip "Màn Xuất sẽ có trong bản sau" (#17 nối).
- **Footer**: "N giá trị sẽ được xử lý · M bỏ qua · K tin cậy trung bình".
- **Co giãn** (ui-design §3): ≥ 1520 px 3 khung; hẹp hơn: khung File thành ComboBox trên toolbar, ẩn cột "Xuất hiện ở", chi tiết 320 px.
- **Bảng**: `ListBox` + `VirtualizingStackPanel`, dòng là Grid cột cố định (không thêm package `Avalonia.Controls.DataGrid`, dễ theo mockup).
- Log: chỉ số lượng (số giá trị, số file, số ngoại lệ thêm), không giá trị.

## 2. Thiết kế
### Đợt 1 - Core (test: `Veil.Core.Tests`, namespace liên quan)
- `Model/FindingEvidence` ([Flags]: Format, ContextKeyword, ColumnHeader, CustomRule) + `Model/FindingContext(string Before, string After)`; thêm vào `Finding` dạng thuộc tính `init` không vị trí (`Evidence`, `Context`), không in trong `PrintMembers`, không tham gia khớp của `ApplyService` (đang theo `FindingKey`).
- Detector đặt `Evidence`: Phone/CitizenId/LegacyId (Format; ContextKeyword hoặc ColumnHeader khi `ContextKeywords.IsNear` khớp - tách kết quả trả về để biết khớp ở chữ hay tiêu đề), Email (Format), quy tắc riêng (CustomRule; Column/RowCondition thêm ColumnHeader). Chồng lấn gộp (`OverlapResolver`) giữ evidence của đoạn thắng.
- `Scanner.Scan` gắn `Context` (≤ 40 ký tự mỗi bên, cắt ở ranh giới từ nếu được, bỏ xuống dòng) cho finding cần xử lý.
- `Pipeline/ValueGroupKey` (public record struct `Kind, RuleId, Key`, `For(Finding)`) dùng `ValueKey`.
- `ExportRequest` thêm `Overrides: IReadOnlyDictionary<ValueGroupKey, RedactionOptions>?` (mặc định null); `EditBuilder.Build(finding, map, RedactionOptions? override)`; `ApplyService` tra ghi đè theo nhóm.
- `Pipeline/ReviewPreview`: nhận các file + finding được duyệt (thứ tự xuất) + ghi đè, trả replacement mẫu cho từng nhóm bằng `EditBuilder` + `PseudonymMap` mới - dùng chung logic với `ApplyService` để số mã giả khớp lúc xuất.
- Test: evidence từng detector, context (đầu/cuối đoạn, giá trị dài, xuống dòng), group key (biến thể SĐT gom chung, khác RuleId tách), override trong `ApplyService` (đầu-cuối 1 xlsx), `ReviewPreview` khớp số mã giả của `ApplyService`. `Finding.ToString` không chứa context.

### Đợt 2 - ViewModel (test: `Veil.App.Tests`, namespace `ViewModels.Review`)
- `ReviewSession` (xây ở nền bằng `Task.Run`): nhóm → `ValueGroupViewModel` (kind chip, giá trị hiển thị, số lần, nơi xuất hiện, tin cậy cao nhất, trạng thái Xử lý/Bỏ qua/Một phần/Ngoại lệ, ghi đè, kết quả xem trước), `OccurrenceViewModel` (vị trí, ngữ cảnh, checkbox), `ReviewFileItemViewModel`.
- `ReviewViewModel`: tiles, lọc (danh sách đã lọc tính lại khi đổi bộ lọc, tìm có debounce), chọn nhiều + bulk, "Chấp nhận tin cậy cao", con mắt, chi tiết dòng đang chọn (phân trang vị trí), ghi đè, "Bỏ qua lần này", "Luôn bỏ qua" (`ProfileStore.SaveAsync` thêm `AllowlistEntry`, Hoàn tác gỡ ra; lỗi lưu → InfoBar lỗi, trạng thái không đổi), nạp file mới (`AddFiles`), footer, `BuildExportRequest(ExportOptions)` (finding được chọn từng file + ghi đè), `IsExportAvailable => false`.
- `LocationFormatter` (Excel/Word/Text → chuỗi), `EvidenceFormatter`.
- `CleanFilesViewModel`: `CanReview` = có file quét xong; `ReviewCommand` tạo/hiện `ActiveReview`; theo dõi file quét xong sau khi mở → `ActiveReview.PendingFileCount`; đổi bộ quy tắc/quét lại cả danh sách → bỏ phiên duyệt; bỏ file → báo phiên duyệt; cập nhật `_profile` sau "Luôn bỏ qua" (không hỏi quét lại).
- Test: gom/sắp, lọc (tile, file, sheet, tin cậy, tìm chuẩn hóa), trạng thái Một phần, bulk, chấp nhận cao, luôn bỏ qua + hoàn tác + lỗi lưu, ghi đè vào `BuildExportRequest`, nạp file mới giữ quyết định, bỏ file, formatter vị trí (mọi `XlsxPart`/`DocxPart`), con mắt, CleanFiles bật nút Duyệt.

### Đợt 3 - View
- `Views/ReviewView.axaml` theo mockup: đầu trang + stepper (bước 3), hàng tiles, workbench 3 khung (khung file, toolbar + BulkBar + bảng ảo hóa, khung chi tiết), footer. Co giãn theo bề rộng (behavior/converter theo `Bounds.Width`). Style: SummaryTile, ConfidenceBars, BulkBar, dòng bảng chọn/bỏ qua (nền nhạt, không vạch một cạnh), occurrence card, mark tô giá trị.
- `CleanFilesView`: `ContentControl`/`IsVisible` chuyển giữa màn Làm sạch và `ReviewView`.
- Chuỗi UI trong `Strings.resx` (~70 khóa).

## 3. File chính
- Core: `Model/Finding.cs`, `Model/FindingEvidence.cs`, `Model/FindingContext.cs`, `Detection/*Detector.cs`, `Detection/ContextKeywords.cs`, `Pipeline/Scanner.cs`, `Pipeline/OverlapResolver.cs`, `Pipeline/ValueGroupKey.cs`, `Pipeline/EditBuilder.cs`, `Pipeline/ExportRequest.cs`, `Pipeline/ApplyService.cs`, `Pipeline/ReviewPreview.cs`.
- App: `ViewModels/Review/*` (`ReviewViewModel`, `ReviewSession`, `ValueGroupViewModel`, `OccurrenceViewModel`, `ReviewFileItemViewModel`, `LocationFormatter`, `EvidenceFormatter`), `ViewModels/CleanFilesViewModel.cs`, `Views/ReviewView.axaml`, `Views/CleanFilesView.axaml`, `Resources/Components.axaml`, `Resources/Strings.resx`, `Services/ServiceCollectionExtensions.cs`.
- Dùng lại: `KindChip`, `HighlightedText`, `IDialogService`, `ProfileStore`, `FileSizeFormatter`, logo Word/Excel trong `Icons.axaml`, style Stepper/status/bảng của #15.

## 4. Kiểm tra
- Mỗi đợt: `dotnet build Veil.slnx` 0 warning, `dotnet format Veil.slnx --verify-no-changes`, **chỉ test liên quan**:
  - Đợt 1: `--filter-namespace` Detection, Pipeline (Scanner, EditBuilder, ApplyService, ReviewPreview, ValueGroupKey), Model; độ phủ phần mới ≥ 80%.
  - Đợt 2: `dotnet test --project tests/Veil.App.Tests --filter-namespace "Veil.App.Tests.ViewModels.Review"` + class CleanFilesViewModel.
- Đợt 3: smoke test headless bằng `agent-desktop` (chỉ màn Duyệt): quét file mẫu `tests/TestFiles` → bấm Duyệt → bảng có dòng, lọc tile, chọn dòng thấy chi tiết + ngữ cảnh, bỏ chọn 1 vị trí → "Một phần", ghi đè đổi kết quả xem trước, "Luôn bỏ qua" + Hoàn tác (dùng bộ quy tắc thử, khôi phục sau), Quay lại giữ quyết định, co giãn cửa sổ 1200 px / 1600 px.
- Hash file gốc không đổi; log không chứa giá trị/ngữ cảnh.

## 5. Tài liệu cập nhật khi xong
- `docs/progress.md` (#16 xong, nhật ký, nợ), `docs/requirements.md` F05/F07 (quyết định trên), `docs/architecture.md` (Finding evidence/context, ValueGroupKey, ReviewPreview, ghi đè xuất, ViewModels/Review), `docs/ui-design.md` §6 (lệch: không mức Thấp, bỏ thanh Đã duyệt, ngoại lệ cũ chỉ dòng tổng, nút Xuất tắt), plan 16 mục 6.

## 6. Điểm lệch khi làm & kết quả
**Commit:** `da1cce6` plan · `b5fa929` Core · `fd7ecca` ViewModel · `13ec7fd` View.

**Điểm lệch:**
- Core: thêm `FindingKey` (tách khỏi `ApplyService`), `ReplacementPlanner` (dùng chung cho xuất và xem trước), `FindingContextBuilder`. `FindingContext` có thêm `CutBefore/CutAfter` (dấu "…" do App thêm). `Finding` giữ record equality mặc định (Evidence/Context tham gia); xuất vẫn khớp theo `FindingKey`. Ngữ cảnh gắn cho cả finding bị ngoại lệ.
- Cắt ngữ cảnh: chỉ lùi về ranh giới từ khi còn chữ; 40 ký tự tính cả dấu cách cạnh giá trị.
- ViewModel: checkbox dòng là `IsChecked` (`bool?`, Một phần = null) để khỏi lẫn `ListBoxItem.IsSelected`. `ReviewSession` chỉ gom nhóm, `ReviewViewModel` tra quy tắc. `ReviewViewModelFactory` đăng ký trong `AddVeilCore`. BulkBar hiện khi chọn ≥ 2 dòng. "Xử lý" lại một giá trị ngoại lệ không gỡ khỏi danh sách (chỉ Hoàn tác hoặc màn Quy tắc #18). Số "tin cậy trung bình" ở footer = giá trị Trung bình đang được xử lý; ô tóm tắt đếm tất cả. Bảng bị khóa khi đang nạp lại.
- `BuildExportRequest(ExportOptions)` tự dựng `ScanJob` từ profile hiện tại (kèm ngoại lệ mới) và file của phiên duyệt (`InvalidRules`/`TimedOutRuleIds` rỗng); `Overrides` null nếu không ghi đè.
- View: lệch so với mockup ghi ở `ui-design.md` §6. Behavior `ListBoxSelection` đồng bộ chọn nhiều; converter `IgnoreNullConverter`, `IsEmptyConverter`. Bỏ khóa `CleanFiles_Review_Unavailable_Tooltip`.

**Kiểm tra:**
- Build 0 warning, format sạch.
- Test liên quan pass:
  - Core (Detection, Pipeline, Model, Redaction): 1091 test.
  - App: Review 158 test, CleanFiles 124 test, ServiceRegistration 6 test.
  - Độ phủ phần Core mới 100% dòng.
  - Lô 200k phát hiện / 50k giá trị chạy khoảng 3 giây.
- Smoke test agent-desktop headless (4 file mẫu, 208 phát hiện):
  - mở Duyệt, lọc ô, chi tiết + ngữ cảnh, bỏ 1 vị trí → Một phần, Bỏ qua lần này;
  - Quay lại giữ quyết định;
  - Luôn bỏ qua + Hoàn tác (file profile về đúng byte);
  - tìm chuẩn hóa, con mắt, thêm file khi đang duyệt, InfoBar .xls;
  - danh sách rỗng, co giãn 1200/1456/1700 px;
  - log không chứa giá trị.

**Chưa kiểm tra trên app thật** (headless không mở được ComboBox, không click kèm Ctrl/Shift):
- đổi "Cách xử lý" bằng ComboBox;
- chọn nhiều dòng → BulkBar;
- ComboBox file (chế độ hẹp) và sheet;
- theme sáng.

**Nợ:**
- Dòng "Theo quy tắc  SĐT : Mã giả…" ở khung chi tiết dư khoảng trắng.
- Accessibility value của ComboBox hiện `ToString()` của item.
- Thanh cuộn overlay đè cột kết quả khi rất hẹp.