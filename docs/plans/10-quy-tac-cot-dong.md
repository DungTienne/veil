# Plan 10: Quy tắc theo cột & điều kiện dòng (xlsx) - F03 (c, d)

> Trạng thái: Đã xong (2026-12-11)

## Context
`ColumnRule(HeaderContains)` và `RowConditionRule(ColumnHeader, Value)` đã có trong model (#2) nhưng chưa có detector: `CustomRuleDetectors.Create` bỏ qua 2 kiểu này. #9 đã đoán dòng tiêu đề (`HeaderRowTracker`) và gắn `Context` = tiêu đề cột cho segment ô/công thức. Phần việc này làm cho 2 kiểu quy tắc chạy thật trên xlsx, qua `Scanner` hiện có, không đổi kiến trúc (vẫn là `IDetector`).

## Quyết định nghiệp vụ (người dùng chọn 2026-12-11)
| # | Câu hỏi | Chốt |
|---|---|---|
| 1 | "Xóa dòng" | **Giữ dòng, xử lý mọi ô** có chữ/số trong dòng bằng cách xử lý của quy tắc ("Xóa hẳn" → dòng trống). Không gỡ dòng. |
| 2 | Khớp tiêu đề cột (cả 2 kiểu) | **Chứa, nguyên từ**, không phân biệt hoa/thường, vẫn phân biệt dấu, khớp cả chữ tổ hợp; nhiều cột khớp → áp cho tất cả |
| 3 | So giá trị điều kiện | **Bằng** sau khi bỏ khoảng trắng đầu/cuối + gộp khoảng trắng, không phân biệt hoa/thường, phân biệt dấu. Ô công thức ở cột điều kiện không xét |
| 4 | Phạm vi | **Giá trị ô + hằng chuỗi trong công thức** của ô dưới dòng tiêu đề; note/comment không tính. Sheet không đoán được tiêu đề → quy tắc không áp; báo cáo #14 ghi "không tìm thấy dòng tiêu đề" |

Áp dụng chung: dòng tiêu đề lấy theo cách đoán của #9; dòng tiêu đề và các dòng phía trên không bị xử lý. Kết quả: `FindingKind.Custom`, tin cậy Cao, `RuleId` của quy tắc, phủ cả nội dung ô (bỏ khoảng trắng đầu/cuối). Chồng lấn với detector khác: đoạn dài thắng (ô cả → cách xử lý của quy tắc cột/dòng). Ngoại lệ (allowlist) vẫn áp như mọi kết quả.

## Thiết kế
### Đợt 1 - Dữ liệu dòng trong segment (Core model + Xlsx reader)
- `Model/RowCell.cs` (mới): `sealed record RowCell(string Header, string Text)`.
- `Model/TextSegment.cs`: thêm tham số tùy chọn cuối `IReadOnlyList<RowCell>? Row = null` - các ô giá trị (part `Cell`, không phải công thức) **cùng dòng** có tiêu đề cột; dùng chung một instance cho mọi segment của dòng. Không ảnh hưởng caller cũ.
- `Documents/Xlsx/WorksheetReader.cs`: với dòng dưới tiêu đề, giữ segment `Cell`/`Formula` của cả dòng trong `_pending` tới hết dòng (`Row` end), dựng danh sách `RowCell` từ ô `Cell` có context, rồi phát segment kèm `Row` (tạo segment lúc cuối dòng, không dùng `with` từng cái nếu tránh được). Dòng trên/bằng tiêu đề giữ cách phát như cũ. Chỉ giữ một dòng trong bộ nhớ.
- Cập nhật `architecture.md` bảng model (`TextSegment.Row`, `RowCell`).

### Đợt 2 - Detector + validator + nối vào Scanner
- `Detection/HeaderMatcher.cs` (internal): khớp tiêu đề "chứa, nguyên từ" dùng lại `LiteralSetRegex(…, ignoreCase: true, wholeWord: true)` trên `ComposedText.From(header).Text`; cache kết quả theo chuỗi tiêu đề (`ConcurrentDictionary`, vì Scanner chạy đa luồng).
- `Detection/ColumnDetector.cs` (public, `IDetector`): segment có `XlsxLocation` part `Cell`/`Formula` và `Context` khớp `HeaderContains` → 1 finding phủ nội dung đã trim (dùng `CustomFinding.Create` nếu hợp, như `KeywordDetector`).
- `Detection/RowConditionDetector.cs` (public): segment `Cell`/`Formula` có `Row` chứa ít nhất một `RowCell` có tiêu đề khớp `ColumnHeader` và `Text` bằng `Value` (chuẩn hóa: compose, trim, gộp khoảng trắng, `OrdinalIgnoreCase`) → 1 finding phủ nội dung đã trim. Chuẩn hóa `Value` một lần lúc tạo.
- `CustomRuleError`: thêm `NoColumnHeader` (tiêu đề trống ở cả 2 kiểu), `NoConditionValue` (giá trị điều kiện trống). `CustomRuleValidator` kiểm tra 2 kiểu mới.
- `CustomRuleDetectors.Create`: nhận thêm `ColumnRule`, `RowConditionRule` (giữ thứ tự quy tắc). `Scanner` không cần sửa.
- Cập nhật `requirements.md` F03 (chi tiết theo cột/điều kiện dòng = bảng quyết định trên), `architecture.md` §3 (detector mới).

### Đợt 3 - Test (skill `csharp-xunit`, theo pattern test hiện có)
- `Detection/ColumnDetectorTests`, `RowConditionDetectorTests`, `HeaderMatcher` (qua detector): nguyên từ ("Tên" vs "Tênh"), hoa/thường, dấu, chữ tổ hợp, nhiều cột khớp, không có context / location không phải xlsx / part khác (Note, HeaderFooter) → không có kết quả, ô số, trim.
- `CustomRuleValidatorTests`, `CustomRuleDetectorsTests`: lỗi mới, rule tắt, thứ tự.
- `Documents/Xlsx/XlsxHandlerExtractTests`: `Row` được gắn đúng (ô bên trái và bên phải ô điều kiện, ô công thức không vào `Row`, dòng tiêu đề/trên tiêu đề không có `Row`, sheet không tiêu đề).
- Test đầu-cuối mới (vd. `Documents/Xlsx/XlsxColumnRulesTests`): tạo xlsx bằng `XlsxTestFileBuilder` → Extract → `Scanner` → `EditBuilder` → `ApplyAsync` → đọc lại: cột "Địa chỉ" bị xử lý, dòng "Nội bộ" thành trống với "Xóa hẳn", dòng khác giữ nguyên, file gốc không đổi.

## Triển khai
Một sub-agent Sonnet, tuần tự đợt 1 → 2 → 3; dùng skill `analyzing-dotnet-performance` cho reader/detector. Sau khi duyệt: lưu plan thành `docs/plans/10-quy-tac-cot-dong.md`.

## Kiểm tra (chỉ phần liên quan, không chạy toàn bộ test)
- `dotnet build Veil.slnx` 0 warning; `dotnet format Veil.slnx --verify-no-changes`.
- `dotnet test --project tests/Veil.Core.Tests --filter-class` cho: ColumnDetectorTests, RowConditionDetectorTests, CustomRuleValidatorTests, CustomRuleDetectorsTests, ScannerTests, XlsxHandlerExtractTests, XlsxColumnRulesTests (+ `--filter-namespace Veil.Core.Tests.Documents.Xlsx` vì đổi reader).
- Độ phủ Detection mới ≥ 80% (`--coverlet-include "[Veil.Core]Veil.Core.Detection.*"`).
- Log/`ToString` không lộ giá trị (Finding đã che sẵn; `RowCell` override `PrintMembers` che `Text`).

## Sau khi xong
Commit `feat(core): add column and row condition rules`; cập nhật progress (#10 xong, nhật ký phiên, nợ: báo "không tìm thấy dòng tiêu đề" ở #14 - suy ra từ sheet có ô nhưng không segment nào có `Context`; form #18 hiện chuỗi cho 2 mã lỗi mới), requirements F03, architecture.

## 6. Kết quả & điểm lệch
- **Lệch 1:** `TextSegment` có `Equals`/`GetHashCode` tự viết so `Row` theo từng ô (record mặc định so tham chiếu list, làm hỏng test `ExtractSheetAsync_EachSheet_TogetherEqualsExtractAsync`).
- **Lệch 2:** `LiteralSetRegex.IsMatch` mới; `CustomFinding.IsSheetValue`/`CreateWholeText` dùng chung cho 2 detector.
- `HeaderMatcher` cache kết quả theo chuỗi tiêu đề (tối đa 4096); `RowConditionDetector` nhớ kết quả của dòng gần nhất (các segment cùng dòng dùng chung list).
- Ranh giới từ theo `LiteralSetRegex` (chữ, số, dấu tổ hợp): `_` không phải chữ nên "Tên" khớp "tên_".
- `TextSegment.ToString` vẫn in `Text` như trước (chưa che); `RowCell` đã che `Text`.
- **Kiểm tra:** build 0 warning, format sạch; 234 test Documents.Xlsx + 165 test (ColumnDetector, RowConditionDetector, CustomRuleValidator, CustomRuleDetectors, Scanner, TextSegment) pass; độ phủ các lớp Detection mới 100%.
