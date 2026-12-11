# Plan 06: PlainText handler + pipeline quét/áp dụng trên chuỗi

> Trạng thái: Đã xong (2026-12-11)
> Backlog: #6 · Chức năng: F18 (lõi) · Mockup: `mockups/paste-text.html`
> Chế độ chạy: Tuần tự

## Context
#3 và #5 đã có detector (có sẵn và quy tắc riêng), #4 đã có 6 cách xử lý và `PseudonymMap`. Chưa có chỗ nào ghép chúng lại: lấy segment, chạy detector, lọc ngoại lệ, bỏ trùng/chồng lấn, sinh `TextEdit` rồi ghi kết quả. Phần này làm lõi đó trên văn bản thường (`DocumentSource.FromText`). Nó là nền cho màn Dán văn bản #8 (mốc dùng thử sớm) và được dùng lại cho xlsx/docx (#9, #11) và lô (#14). Chưa có file tạm/đổi tên, báo cáo hay song song nhiều file (#14).

## 1. Mục tiêu
- `PlainTextHandler : IDocumentHandler` (đọc theo dòng, ghi lại giữ nguyên xuống dòng).
- Pipeline dùng chung: `Scanner` (detector + allowlist + chồng lấn), `EditBuilder` (finding → `TextEdit` theo cách xử lý của quy tắc), `TextCleaner` (mặt tiền cho F18).
- Không đổi chữ ký interface/model đã có. Độ phủ code mới ≥ 80%.

## 2. Quyết định nghiệp vụ (người dùng trả lời 2026-12-11)
| # | Câu hỏi | Người dùng chọn |
|---|---|---|
| 1 | Kết quả trùng/chồng lấn | **Đoạn dài hơn thắng**: đoạn nằm trọn trong đoạn khác bị bỏ. Hai đoạn chồng một phần thì gộp thành một, lấy loại + quy tắc (cách xử lý) của đoạn dài hơn, nên không sót ký tự nào. Trùng khít: ưu tiên tin cậy Cao, rồi quy tắc đứng trước trong bộ quy tắc |
| 2 | Phạm vi mã giả ở Dán văn bản | **Suốt phiên**: cùng giá trị → cùng `[SĐT_001]` qua nhiều lần dán, tới khi đóng app hoặc bấm "Bắt đầu lại". Bảng ánh xạ chỉ nằm trong bộ nhớ |
| 3 | Tin cậy Trung bình ở Dán văn bản | **Che luôn** (không có bước duyệt) |

**Đề xuất của mình, chốt khi duyệt plan:**
- Văn bản dán chia **mỗi dòng một segment** (`TextLocation(DocumentId, lineIndex)`). Dòng trống không tạo segment. Khi ghi lại, giữ nguyên kiểu xuống dòng gốc (`\r\n`/`\n`/`\r`).
- Giá trị do chính Veil sinh trong phiên (mã giả, dữ liệu giả) không bị bắt lại khi người dùng dán lại văn bản đã làm sạch (`PseudonymMap.IsGenerated`). Cùng cơ chế này sẽ dùng cho F20.
- Kết quả nằm trong danh sách ngoại lệ không bị che nhưng vẫn trả về riêng, để màn #8 ghi "1900 6868 nằm trong danh sách ngoại lệ" như mockup.
- Quy tắc không hợp lệ và quy tắc regex bị quá giờ được trả về dạng cảnh báo (chỉ Id quy tắc, không có nội dung).

## 3. Thiết kế
**`Documents/PlainText/PlainTextHandler`** (public sealed, `Type = PlainText`):
- `ExtractAsync`: chỉ nhận `source.Text` (khác thì `ArgumentException`), trả segment theo dòng, kiểm `ct`.
- `ApplyAsync`: áp edit vào từng dòng, ghi UTF-8 không BOM ra `output`.
- Logic tách dòng/áp edit nằm ở `PlainTextDocument` (internal static) để `TextCleaner` dùng lại không cần qua Stream:
  - `Lines(string)` → (index, start, length).
  - `Apply(string text, IReadOnlyList<TextEdit> edits, List<OutputSpan>? spans)` → chuỗi mới + vị trí từng phần thay trong chuỗi mới (để tô màu).
- Edit chồng nhau hoặc vượt ngoài dòng thì `ArgumentException`.

**`Pipeline/`** (mới, theo `docs/architecture.md` §3):
- `Scanner` (public sealed, thread-safe, tạo 1 lần cho một profile): `Scanner(Profile profile, TimeProvider? = null, TimeSpan? regexTimeout = null)`.
  - Dựng detector bằng `BuiltInDetectors.Create` + `CustomRuleDetectors.Create`, và `Allowlist` từ `profile.Allowlist`.
  - `SegmentScan Scan(TextSegment segment, Func<string, bool>? isGenerated = null)` → `SegmentScan(IReadOnlyList<Finding> Findings, IReadOnlyList<Finding> Allowed)`. Findings đã bỏ chồng lấn, sắp theo `Start`.
  - `IReadOnlyList<InvalidRule> InvalidRules`; `IReadOnlyList<string> TimedOutRuleIds` (đọc `PatternDetector.TimedOutSegments` > 0).
- `OverlapResolver` (internal static): `List<Finding> Resolve(List<Finding> findings, IReadOnlyDictionary<string,int> ruleOrder)` theo quyết định 1. Gộp: `Start = min`, `End = max`, `Value = segment.Text[Start..End]`, các trường còn lại lấy của đoạn dài hơn.
- `EditBuilder` (public sealed): `EditBuilder(Profile profile)` map `RuleId → IRedactionStrategy` qua `RedactionStrategies.Create(rule.Redaction)`.
  - `TextEdit Build(Finding finding, PseudonymMap map)`.
  - Người gọi phải gọi theo thứ tự segment → vị trí (ghi trong XML doc, ADR-007).
  - `RuleId` không có trong profile thì `InvalidOperationException`.
- `TextCleaner` (public sealed, **không thread-safe**, một instance cho màn Dán văn bản):
  - `TextCleaner(Profile profile, Random? random = null)` giữ `Scanner`, `EditBuilder`, `PseudonymMap` của phiên.
  - `TextCleanResult Clean(string text, CancellationToken ct = default)`: đồng bộ, vì văn bản dán nhỏ; UI #8 tự gọi qua `Task.Run`.
  - `Reset()`: tạo `PseudonymMap` mới ("Bắt đầu lại").
  - `UpdateProfile(Profile)`: dựng lại scanner/edit builder, giữ map.
- `TextCleanResult` (public sealed record):
  - `CleanedText`.
  - `IReadOnlyList<CleanedSpan> Replacements`: vị trí trong `CleanedText` + `FindingKind` + `RuleId` + `Confidence`, **không chứa giá trị gốc**.
  - `IReadOnlyDictionary<FindingKind,int> CountsByKind`, `int AllowedCount`, `IReadOnlyList<Finding> Allowed` (để hiện giá trị ngoại lệ, đây là giá trị người dùng tự đưa vào allowlist).
  - `IReadOnlyList<InvalidRule> InvalidRules`, `IReadOnlyList<string> TimedOutRuleIds`.
- Không log ở phần này (không có giá trị nào cần log).
- Cập nhật `docs/architecture.md` §3 (dòng `Pipeline/`, `Documents/PlainText/`) và §6 luồng F18.

## 4. Task
### Đợt 1 (phiên chính, ngay sau khi duyệt)
- [x] **T1**: lưu plan vào `docs/plans/06-plaintext-pipeline.md`; ghi quyết định 1-3 + đề xuất vào `docs/requirements.md` (F18, và quy tắc chồng lấn ở F02/F03).

### Đợt 2 (1 sub-agent Sonnet, tuần tự)
- [x] **T2**: `PlainTextDocument` + `PlainTextHandler` + test: tách dòng `\r\n`/`\n`/`\r`, dòng trống, văn bản rỗng, áp edit nhiều dòng giữ xuống dòng, edit chồng nhau/vượt dòng, `ApplyAsync` ra UTF-8 không BOM, source là file thì lỗi, hủy bằng `ct`.
- [x] **T3**: `OverlapResolver` + test: nằm trọn, chồng một phần (gộp, lấy loại của đoạn dài), chuỗi 3 đoạn nối nhau, trùng khít (Cao > Trung bình > thứ tự quy tắc), không chồng giữ nguyên.
- [x] **T4**: `Scanner` + test: profile mặc định trên câu mẫu của mockup paste-text, ngoại lệ `1900 6868` vào `Allowed`, `isGenerated` bỏ qua, quy tắc tắt, quy tắc không hợp lệ, regex quá giờ, Nhãn bắt cả SĐT+email thì còn 1 kết quả.
- [x] **T5**: `EditBuilder` + `TextCleaner` + test:
  - Văn bản mẫu mockup cho ra đúng `[SĐT_001]`, `[EMAIL_001]`, `************`, `[SĐT_002]`; `1900 6868` giữ nguyên.
  - Mã giả nhất quán qua 2 lần `Clean`; `Reset` đánh số lại.
  - Dán lại kết quả không bị che lần 2.
  - Vị trí `Replacements` đúng trong `CleanedText`.
  - `ToString` của result không lộ giá trị.
  - Dữ liệu giả dùng `Random` có seed.
- Test ở `tests/Veil.Core.Tests/Documents/` và `tests/Veil.Core.Tests/Pipeline/`; dùng skill `csharp-xunit`, code quét theo `analyzing-dotnet-performance`.

### Đợt 3 (phiên chính)
- [x] **T6**: review, kiểm tra (mục 5), cập nhật architecture/progress/plan 06, commit `feat(core): add plain text handler and scan/apply pipeline`.

## 5. Kiểm tra
- `dotnet build Veil.slnx` 0 warning; `dotnet format Veil.slnx --verify-no-changes`.
- Chỉ chạy test liên quan: `--filter-namespace "Veil.Core.Tests.Pipeline"` và `"Veil.Core.Tests.Documents"`, độ phủ `--coverlet-include "[Veil.Core]Veil.Core.Pipeline.*"` và `"[Veil.Core]Veil.Core.Documents.*"` ≥ 80%. Không chạy toàn bộ test. Detection/Redaction không đổi nên không chạy lại.

## 6. Thay đổi so với lúc duyệt
- **Chồng lấn được xử lý trước khi lọc ngoại lệ.** Nếu số trong danh sách ngoại lệ nằm trong một kết quả dài hơn (vd. giá trị "Sau nhãn"), nó bị che cùng kết quả đó và không vào `Allowed`. Ngược lại, một kết quả ngắn nằm trong giá trị ngoại lệ thì bị bỏ, giá trị ngoại lệ giữ nguyên.
- `OverlapResolver.Resolve(segmentText, findings, ruleOrder)` nhận thêm văn bản segment để cắt `Value` khi gộp (internal).
- `TextCleaner` chỉ báo các regex quá giờ **trong lần gọi đó**. Để làm vậy, `Scanner` có thêm 2 hàm internal: `SnapshotTimeouts` và `TimedOutRuleIdsSince`. `PatternDetector` có thêm `RuleId` (public) để `Scanner` ghép detector với quy tắc.
- `TextCleaner.Clean` quét hết rồi mới gán mã giả, nên nếu bị hủy thì bảng ánh xạ của phiên không đổi. `TextCleanResult.ToString` chỉ in số lượng, không in `CleanedText`.
- Thêm `SegmentScan.Empty`. `Finding.Start` trong `Allowed` tính theo dòng. Id quy tắc trùng trong profile thì quy tắc đầu tiên thắng.
- `ExtractAsync` kiểm tra source ngay khi gọi (nguồn là file thì báo lỗi luôn, không đợi lần đọc đầu).
- Kết quả: 79 test Pipeline + 65 test Documents pass, độ phủ dòng 100% ở cả hai namespace.
