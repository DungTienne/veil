# Plan 05: Quy tắc riêng mức văn bản (Từ khóa, Mẫu, Regex, Sau nhãn)

> Trạng thái: Đã xong (2026-12-11)
> Backlog: #5 · Chức năng: F03 (a, b, e) · Mockup: `mockups/rules.html` (thẻ Từ khóa / Mẫu / Sau nhãn)
> Chế độ chạy: Tuần tự

## Context
#2 đã có model `KeywordRule`, `PatternRule`, `LabelRule` + `LabelValueEnd` (`src/Veil.Core/Model/`). #3 có detector có sẵn và `BuiltInDetectors.Create`. #4 có cách xử lý (quy tắc riêng dùng `FindingKind.Custom`, nhãn `DỮ_LIỆU`). Phần này viết detector cho 3 kiểu quy tắc riêng mức văn bản và hàm kiểm tra quy tắc hợp lệ cho form #18. Pipeline #6 sẽ ghép các detector này với detector có sẵn. Chưa làm quy tắc theo cột/điều kiện dòng (#10).

## 1. Mục tiêu
- `KeywordDetector`, `PatternDetector` (mẫu đơn giản + regex), `LabelDetector`: trả `Finding` với `Kind = Custom`, `Confidence = High`, `RuleId = rule.Id`.
- Factory `CustomRuleDetectors.Create(rules)` và hàm kiểm tra `CustomRuleValidator.Validate(rule)`.
- Không đổi chữ ký model/interface đã có. Độ phủ code mới ≥ 80%.

## 2. Quyết định nghiệp vụ (người dùng trả lời 2026-12-11)
| # | Câu hỏi | Người dùng chọn |
|---|---|---|
| 1 | Ký hiệu mẫu | `#` = 1 chữ số, `A` = 1 chữ cái (gồm cả chữ có dấu tiếng Việt), `*` = 1 chữ hoặc số. Ký tự khác là chữ cố định, so không phân biệt hoa/thường. Mẫu chỉ khớp nguyên cụm (`KH-####` không khớp trong `KH-12345`) |
| 2 | Regex lỗi / chạy lâu | Sai cú pháp thì form không cho lưu và báo lỗi. Mỗi lần so khớp giới hạn **200 ms/đoạn**. Quá giờ thì bỏ qua đoạn đó, đếm lại để báo cáo ghi "quy tắc X không quét hết". Không log nội dung |
| 3 | Sau nhãn | Nhãn không phân biệt hoa/thường, vẫn phân biệt dấu. Dấu `:` (hoặc `-`, `–`, `=`) sau nhãn có hay không đều được. Chỉ xử lý giá trị, giữ nhãn. Bỏ khoảng trắng đầu/cuối của giá trị. "Hết dòng" = tới chỗ xuống dòng hoặc hết ô/đoạn |
| 4 | Mức tin cậy | Kết quả từ quy tắc riêng luôn **Cao** |

**Đề xuất của mình, chốt khi duyệt plan:**
- **Gõ kiểu tổ hợp (Unikey/VNI "Unicode tổ hợp")**: chữ có dấu trong file có thể lưu thành chữ gốc + dấu rời. Từ khóa/nhãn/mẫu vẫn khớp được: đoạn văn chưa ở dạng NFC thì so trên bản đã ghép dấu, rồi trả vị trí về văn bản gốc. `Finding.Value` là chữ gốc trong file.
- **Từ khóa**: bỏ khoảng trắng đầu/cuối, bỏ dòng trống, bỏ trùng. Khoảng trắng giữa từ khóa khớp với một hay nhiều khoảng trắng bất kỳ (kể cả dấu cách không ngắt). Từ khóa chồng nhau thì lấy từ dài hơn ("Công ty ABC Việt Nam" thắng "Công ty ABC").
- **Mẫu**: khoảng trắng trong mẫu khớp một hay nhiều khoảng trắng. Chỉ kiểm nguyên cụm ở đầu/cuối mẫu khi đầu/cuối đó là `#`, `A`, `*` hoặc chữ/số cố định.
- **Regex**: phân biệt hoa/thường như người dùng viết (muốn không phân biệt thì thêm `(?i)`). Lấy cả đoạn khớp. Bỏ qua kết quả rỗng.
- **Sau nhãn**:
  - Nhãn phải bắt đầu một từ: "Tên:" không khớp trong "Họ tên:".
  - Nếu sau nhãn hết dòng thì không lấy dòng kế tiếp.
  - "Dấu phẩy / chấm" dừng ở `,` `;` `!` `?`, ở `.` theo sau là khoảng trắng hoặc hết đoạn (nên `0912.345.678` không bị cắt), và ở chỗ xuống dòng.
  - "N từ": N cụm cách nhau bằng khoảng trắng, không qua dòng mới.
  - Hạn chế đã biết: "Hết dòng" lấy luôn cả phần sau trên cùng dòng ("An, SĐT: 0912…"). Nhãn ở một ô, giá trị ở ô bên cạnh là việc của quy tắc theo cột (#10).
- **Kiểm tra hợp lệ** (form #18 hiện lỗi; Core chỉ trả mã lỗi, chuỗi tiếng Việt nằm ở App): danh sách từ khóa/nhãn rỗng, mẫu rỗng, regex sai cú pháp, `WordCount` < 1. Profile nạp từ JSON mà có quy tắc không hợp lệ: factory bỏ qua quy tắc đó và trả về danh sách lỗi để pipeline báo.

## 3. Thiết kế (đều trong `src/Veil.Core/Detection/`, phẳng như hiện tại)
Regex của quy tắc riêng tạo lúc chạy (không dùng `[GeneratedRegex]` được). Mỗi quy tắc chỉ tạo **một lần** trong constructor (`RegexOptions.Compiled | CultureInvariant`), và chỉ regex của người dùng có `matchTimeout`. Regex tự sinh (từ khóa/mẫu/nhãn) chỉ ghép các literal đã escape với lớp ký tự, nên không backtrack nặng. Ranh giới từ dùng `(?<![\p{L}\p{N}])` / `(?![\p{L}\p{N}])`, giống cách khớp nguyên từ của `ContextKeywords`.

- `ComposedText` (internal): `static ComposedText From(string text)`. Nếu `text.IsNormalized(NFC)` thì dùng luôn, map đồng nhất. Nếu không thì ghép theo từng text element (`StringInfo`) và giữ mảng offset composed → gốc. Có `Text` và `MapSpan(start, length) → (start, length)` trên văn bản gốc.
- `KeywordDetector(KeywordRule)` (public sealed): ghép từ khóa (NFC, escape, khoảng trắng → `\s+`, sắp dài trước) thành một alternation. `IgnoreCase` khi `!CaseSensitive`, ranh giới khi `WholeWord`. Không còn từ khóa nào thì không trả kết quả.
- `PatternMask` (internal static): `string ToRegex(string mask)` chuyển mẫu sang regex: `#` → `[0-9]`, `A` → `\p{L}`, `*` → `[\p{L}\p{N}]`, khoảng trắng → `\s+`, còn lại escape, ranh giới theo đề xuất. Dùng với `IgnoreCase`.
- `PatternDetector(PatternRule, TimeSpan? matchTimeout = null)` (public sealed): mẫu đơn giản hoặc regex. Bắt `RegexMatchTimeoutException`: bỏ đoạn đó, `Interlocked.Increment` vào `TimedOutSegments` (public, đọc được từ #6/#14 cho báo cáo).
- `LabelDetector(LabelRule)` (public sealed): một regex tìm nhãn (alternation như từ khóa, bỏ `:` cuối nhãn nhập vào, `IgnoreCase`, ranh giới đầu) + `[ \t ]*(?:[:\-–=][ \t ]*)?`. Phần giá trị quét tay theo `End` (span, không cấp phát), cắt khoảng trắng, rỗng thì bỏ.
- `CustomRuleError` (public enum): `None, NoValues, EmptyPattern, InvalidRegex, InvalidWordCount, NoLabels`.
- `CustomRuleValidator.Validate(Rule) → CustomRuleError` (public static). Regex thử tạo bằng `new Regex(...)` và bắt `ArgumentException`.
- `CustomRuleDetectors.Create(IEnumerable<Rule> rules, TimeSpan? regexTimeout = null)` → `CustomRuleDetectorSet(IReadOnlyList<IDetector> Detectors, IReadOnlyList<(string RuleId, CustomRuleError Error)> Invalid)`. Chỉ lấy quy tắc `Enabled` kiểu Keyword/Pattern/Label. Thứ tự giữ theo rules.
- Thread-safety: detector không giữ trạng thái ngoài bộ đếm Interlocked, nên quét song song theo sheet an toàn (ADR-007).
- Cập nhật `docs/architecture.md` dòng `Detection/` (thêm các class mới).

## 4. Task
### Đợt 1 (phiên chính, ngay sau khi duyệt)
- [x] **T1**: lưu plan vào `docs/plans/05-quy-tac-rieng-van-ban.md`. Ghi quyết định 1-4 và các đề xuất vào `docs/requirements.md` F03.

### Đợt 2 (1 sub-agent Sonnet, tuần tự)
- [x] **T2**: `ComposedText` + test (NFC sẵn, tổ hợp, map vị trí, surrogate).
- [x] **T3**: `KeywordDetector` + test (hoa/thường, nguyên từ "An"/"Anh", dấu "An"/"Ân", khoảng trắng nhiều/nbsp, chồng nhau lấy dài, tổ hợp, danh sách nghìn từ khóa, từ khóa có ký tự regex `C++`/`(VN)`).
- [x] **T4**: `PatternMask` + `PatternDetector` + test (`KH-####`, `AA-###`, `*`, nguyên cụm, chữ có dấu với `A`, regex thường, `(?i)`, match rỗng, timeout với regex bệnh lý + `TimedOutSegments`).
- [x] **T5**: `LabelDetector` + test (có/không `:`, `-`/`=`, hoa/thường, "Họ tên" ≠ "Tên", 3 kiểu kết thúc, `0912.345.678` không bị cắt, nhãn cuối dòng, nhiều nhãn, giá trị rỗng, `\n` trong ô Excel).
- [x] **T6**: `CustomRuleError`, `CustomRuleValidator`, `CustomRuleDetectors` + test (bỏ quy tắc tắt/không hợp lệ, trả lỗi, thứ tự).
- Test đặt ở `tests/Veil.Core.Tests/Detection/`, theo pattern `DetectionTestData.cs` hiện có; dùng skill `csharp-xunit`. Code quét theo skill `analyzing-dotnet-performance`.

### Đợt 3 (phiên chính)
- [x] **T7**: review code + hiệu năng, chạy kiểm tra (mục 5), cập nhật `docs/architecture.md`, `docs/progress.md`, plan 05 (trạng thái, điểm lệch), commit `feat(core): add keyword, pattern and label rule detectors`.

## 5. Kiểm tra
- `dotnet build Veil.slnx` 0 warning; `dotnet format Veil.slnx --verify-no-changes`.
- Chỉ chạy test liên quan: `dotnet test --project tests/Veil.Core.Tests --filter-namespace "Veil.Core.Tests.Detection" --coverlet --coverlet-output-format cobertura --coverlet-include "[Veil.Core]Veil.Core.Detection.*" --coverlet-threshold 80`.
- Không chạy toàn bộ test; không có giao diện nên không smoke test UI.

## 6. Thay đổi so với lúc duyệt
- **Nhãn khớp nguyên từ ở cả hai đầu, ở bất kỳ đâu** (người dùng chọn 2026-12-11): nhãn "Tên" có khớp trong "Họ tên: An" (vì "tên" là một từ riêng), nhưng không khớp "Tênh:". Ví dụ "Tên:" ≠ "Họ tên:" ở mục 2 bị bỏ.
- **Regex quá giờ giữ các kết quả đã tìm** (người dùng chọn 2026-12-11), vẫn tăng `TimedOutSegments`.
- Thêm 2 helper internal: `LiteralSetRegex` (dùng chung cho từ khóa và nhãn: làm sạch, NFC, gom theo kiểu ranh giới, tối đa 4 regex) và `CustomFinding` (tạo `Finding`, map vị trí về văn bản gốc). `TextNormalizer.ReplaceLoneSurrogates` chuyển thành internal.
- Ranh giới từ tính cả dấu rời (`[\p{L}\p{N}\p{M}]`). Chỉ kiểm ranh giới ở đầu/cuối là chữ/số, nên `C++`, `(VN)` khớp cả trong "C++11", "Công ty(VN)".
- Từ khóa chồng nhau: cùng điểm bắt đầu thì lấy dài hơn, còn lại lấy cái bắt đầu trước. Một quy tắc nhãn không cho ra kết quả chồng nhau (nhãn nằm trong giá trị trước thì thuộc giá trị đó).
- Constructor detector ném `ArgumentException` khi quy tắc sai (thông điệp không chứa pattern); `CustomRuleDetectors.Create` kiểm tra trước nên không gặp. `PatternDetector.DefaultMatchTimeout` là `static readonly` (200 ms).
- Xuống dòng gồm `\n`, `\r`, `\v`, U+0085, U+2028, U+2029. Trong mẫu, `a` thường là chữ cố định, chỉ `A` hoa là ký hiệu.
- Hạn chế đã biết: dấu `-` sau nhãn được coi là dấu ngăn ("Tên-lửa" với nhãn "Tên" cho giá trị "lửa"). Với văn bản tổ hợp, kết quả chạm một phần text element sẽ mở rộng ra cả element.
- Kết quả: 490 test Detection pass, độ phủ dòng `Veil.Core.Detection` 98.9% (ComposedText 91%, PatternMask 92%).
