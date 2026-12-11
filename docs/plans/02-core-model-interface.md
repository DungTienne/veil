# Plan 02: Core model & interface

> Trạng thái: Đã xong (2026-12-11)
> Backlog: #2 · Chức năng: - (nền tảng cho F02-F08, F18) · Mockup: `mockups/rules.html` (tham số quy tắc, mặc định)
> Chế độ chạy: Tuần tự

## Context
Phần việc #1 đã dựng xong solution nhưng `Veil.Core` chưa có type nào. Từ #3 trở đi (detector, cách xử lý, quy tắc riêng, PlainText, handler xlsx/docx) đều cần chung một bộ model và 3 interface mở rộng `IDocumentHandler` / `IDetector` / `IRedactionStrategy`. Phần này chỉ định nghĩa các hợp đồng đó, kèm lưu/đọc profile JSON (round-trip) và bộ quy tắc mặc định. Chưa có logic nhận diện, xử lý hay đọc file.

## 1. Mục tiêu
- `Veil.Core` có model (`TextSegment`, `Location`, `Finding`, `TextEdit`, `Rule` + 6 kiểu con, `Profile`, `AllowlistEntry`, enum) và 3 interface, có XML doc.
- Profile serialize/deserialize JSON được (source-gen, đa hình), có bộ mặc định theo mockup.
- Test thật thay `AssemblySmokeTests`. Độ phủ code mới ≥ 80%.

## 2. Quyết định nghiệp vụ (người dùng trả lời 2026-12-11)
| # | Câu hỏi | Người dùng chọn |
|---|---|---|
| 1 | Allowlist so khớp | **Chuẩn hóa**: SĐT/CCCD/CMND chỉ so phần chữ số (`+84` ≡ `0`, bỏ cách/chấm/gạch); email và từ khóa không phân biệt hoa/thường. Phần cài đặt so khớp làm ở #3 |
| 2 | Mặc định quy tắc Từ khóa | **Không phân biệt hoa/thường + khớp nguyên từ**, mỗi quy tắc chỉnh riêng được; vẫn phân biệt dấu tiếng Việt |
| 3 | Bộ quy tắc mặc định | **Theo mockup**: bật cả 4 loại; SĐT, Email → mã giả `[SĐT_001]`/`[EMAIL_001]`; CCCD, CMND → che toàn bộ |
| 4 | Chỉnh bản phác kiến trúc | **Đồng ý cả 4** → ADR-011 (xem mục 3) |

## 3. Thay đổi kiến trúc (ADR-011)
1. Tên async: `ExtractAsync` / `ApplyAsync`. Nguồn là `DocumentSource` (file **hoặc** chuỗi trong bộ nhớ) để F18 đi chung pipeline. Đầu ra của `ApplyAsync` là `Stream` do `ApplyService` mở (file tạm → đổi tên). Nhờ vậy handler không bao giờ cầm đường dẫn để ghi, và F18 ghi được ra `MemoryStream`.
2. `Finding` bất biến, bỏ `Approved` (trạng thái duyệt ở tầng duyệt, #16). Bỏ luôn `Id`: pipeline (#6/#14) sẽ gán nếu cần.
3. `Location` chỉ chứa dữ liệu có cấu trúc. Chuỗi hiển thị tiếng Việt do App tạo.
4. `Rule` đa hình (record con theo kiểu), lưu JSON bằng System.Text.Json source-gen, profile có `SchemaVersion`.

## 4. Thiết kế (namespace theo thư mục, `sealed`/`record` theo conventions)
**`Model/`**
- `FindingKind` { Phone, Email, CitizenId, LegacyId, Custom } · `Confidence` { Medium, High }.
- `Location`: abstract record, có `string DocumentId`. Trong #2 chỉ thêm `TextLocation(DocumentId, int SegmentIndex)`. Các kiểu Docx/Xlsx sẽ thêm ở #9/#11 khi biết rõ cấu trúc.
- `TextSegment(Location Location, string Text, string? Context = null)`: `Context` là ngữ cảnh lân cận cho detector dùng từ khóa (vd. tiêu đề cột, đoạn trước).
- `Finding(Location, int Start, int Length, FindingKind Kind, string Value, Confidence Confidence, string? RuleId = null)`: override `ToString()` / `PrintMembers` để **không in `Value`** (chỉ in `***` và độ dài).
- `TextEdit(Location Location, int Start, int Length, string Replacement)`: một thay thế đã duyệt, gửi cho `ApplyAsync`. Không cần che `Replacement` (đã là giá trị sạch).
- `RedactionMethod` { Remove, MaskAll, MaskPartial, Label, Pseudonym, Fake } · `Redaction(RedactionMethod Method, string? Label = null)`: `Label` là tiền tố nhãn/mã giả (`SĐT`, `KHACH_HANG`).
- `Rule`: abstract record (`string Id`, `string Name`, `bool Enabled`, `Redaction Redaction`), `[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]` + `[JsonDerivedType]`:
  - `BuiltInRule(FindingKind Kind)`: tên hiển thị do App lấy từ resource theo `Kind`.
  - `KeywordRule(IReadOnlyList<string> Values, bool CaseSensitive = false, bool WholeWord = true)`
  - `PatternRule(string Pattern, bool IsRegex)`: `#` = số, `A` = chữ (diễn giải ở #5).
  - `ColumnRule(string HeaderContains)`
  - `RowConditionRule(string ColumnHeader, string Value)`: hành động "xóa dòng" chốt ở #10.
  - `LabelRule(IReadOnlyList<string> Labels, LabelValueEnd End, int WordCount = 3)` · `LabelValueEnd` { EndOfLine, Punctuation, WordCount }.
- `AllowlistEntry(string Value, string? Note = null)`.
- `Profile(string Name, IReadOnlyList<Rule> Rules, IReadOnlyList<AllowlistEntry> Allowlist)` + `int SchemaVersion = 1` (hằng `CurrentSchemaVersion`). Tùy chọn xuất/metadata để #13/#14 thêm.

**`Profiles/`**
- `DefaultProfile.Create(string name)`: tên do App truyền vào (chuỗi UI). Trả về 4 `BuiltInRule` bật sẵn: Phone → Pseudonym `SĐT`, Email → Pseudonym `EMAIL`, CitizenId → MaskAll, LegacyId → MaskAll; allowlist rỗng. Id cố định (`builtin.phone`...).
- `ProfileJsonContext : JsonSerializerContext` (`[JsonSerializable(typeof(Profile))]`, camelCase, enum dạng chuỗi qua `UseStringEnumConverter`, `WriteIndented`). `ProfileStore` (đọc/ghi file) để #14.

**`Documents/`**
- `DocumentType` { Docx, Xlsx, Xls, PlainText } (không đặt tên `DocumentFormat`, vì trùng namespace Open XML SDK).
- `DocumentSource`: sealed class, `FromFile(string path)` (suy ra loại từ đuôi file, không phân biệt hoa/thường; đuôi không hỗ trợ → `ArgumentException`), `FromText(string text)`, `TryGetType(string path, out DocumentType)`; thuộc tính `Type`, `FilePath?`, `Text?`, `DocumentId`.
- `IDocumentHandler`: `DocumentType Type { get; }` · `IAsyncEnumerable<TextSegment> ExtractAsync(DocumentSource source, CancellationToken ct)` · `Task ApplyAsync(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, CancellationToken ct)`. XML doc ghi rõ: source chỉ được mở `FileAccess.Read, FileShare.Read`.

**`Detection/`**: `IDetector`: `IEnumerable<Finding> Detect(TextSegment segment)`, giữ đúng bản phác.

**`Redaction/`**: `IRedactionStrategy`: `RedactionMethod Method { get; }` · `string Replace(Finding finding, PseudonymMap pseudonyms)`. `PseudonymMap`: sealed class rỗng có XML doc, #4 sẽ điền logic.

## 5. Task
### Đợt 1: tài liệu (phiên chính, ngay sau khi duyệt)
- [x] **T1**: lưu plan vào `docs/plans/02-core-model-interface.md`; ghi ADR-011 vào `docs/decisions.md`; cập nhật `docs/architecture.md` §2 (chữ ký interface) và §4 (data model); ghi quyết định 1-3 vào `docs/requirements.md` (F03, F07, F02 mặc định).

### Đợt 2: code (1 sub-agent Sonnet, tuần tự)
- [x] **T2: Model + interface**: các file ở mục 4 (`Model/`, `Documents/`, `Detection/IDetector.cs`, `Redaction/`). Một type public mỗi file, XML doc `///`. Xong khi build 0 warning.
- [x] **T3: Profile JSON + mặc định**: `Profiles/DefaultProfile.cs`, `Profiles/ProfileJsonContext.cs`. Nếu source-gen + đa hình + record có constructor gặp lỗi thì dừng lại và báo, không tự đổi thiết kế.
- [x] **T4: Test** (skill `csharp-xunit`), xóa `AssemblySmokeTests.cs`:
  - `Model/FindingTests`: `ToString()` không chứa `Value`.
  - `Documents/DocumentSourceTests`: `[Theory]` đuôi `.docx/.XLSX/.xls` → đúng loại; `.pdf` → `ArgumentException`; `FromText` → PlainText.
  - `Profiles/DefaultProfileTests`: 4 quy tắc bật, đúng cách xử lý và nhãn theo mục 2.
  - `Profiles/ProfileJsonTests`: round-trip profile chứa đủ 6 kiểu Rule và allowlist → bằng nhau về nội dung. JSON có `"type"` và enum dạng chuỗi. Giữ đúng tiếng Việt (`SĐT`).
  - `Model/KeywordRuleTests`: giá trị mặc định CaseSensitive = false, WholeWord = true.

Quy tắc cho sub-agent: chỉ tạo/sửa file trong `src/Veil.Core/` và `tests/Veil.Core.Tests/`; không thêm package; không chạy toàn bộ test (chỉ lọc theo namespace ở mục 6); không commit.

## 6. Kiểm tra cuối (phiên chính)
- `dotnet build Veil.slnx` (0 warning) → `dotnet format Veil.slnx --verify-no-changes`.
- Test chỉ phần mới: `dotnet test --project tests/Veil.Core.Tests --filter-namespace "Veil.Core.Tests.Model" "Veil.Core.Tests.Documents" "Veil.Core.Tests.Profiles"` kèm `--coverlet --coverlet-output-format cobertura --coverlet-include "[Veil.Core]*" --coverlet-threshold 80`. Lúc này Core chỉ có code mới nên phạm vi đo là toàn bộ Core. Interface không có dòng thực thi nên không bị tính.
- Đọc lại diff, kiểm tra: không có chuỗi UI tiếng Việt trong Core (ngoài nhãn dữ liệu `SĐT`), `Finding` không lộ giá trị.
- Không có UI thay đổi → không smoke test giao diện.
- Commit: `feat(core): add core model, extension interfaces and profile json` (không attribution).
- Tài liệu khi xong: `progress.md` (#2 xong, nhật ký phiên, bước tiếp #3), plan 02 → Đã xong + mục "Thay đổi so với lúc duyệt" nếu có.

## 7. Thay đổi so với lúc duyệt
- Record `Redaction` đổi tên thành **`RedactionOptions`**: tên cũ trùng namespace `Veil.Core.Redaction`, nên mọi code ngoài `Veil.Core.Model` phải viết `Model.Redaction`. Thuộc tính trên `Rule` vẫn tên `Redaction`, JSON không đổi.
- Record con của `Rule` lặp lại 4 tham số gốc (`Id, Name, Enabled, Redaction`) rồi mới tới tham số riêng, vd. `BuiltInRule(Id, Name, Enabled, Redaction, Kind)`, do C# bắt buộc với record positional kế thừa.
- `DocumentSource.DocumentId`: file → đường dẫn đầy đủ (`Path.GetFullPath`); văn bản dán → hằng `"text"`.
- JSON từ `ProfileJsonContext` escape ký tự tiếng Việt (`SĐT` → `S\u0110T`), round-trip vẫn đúng. Nếu muốn file profile dễ đọc, `ProfileStore` (#14) dùng `JsonSerializerOptions` có `TypeInfoResolver = ProfileJsonContext.Default` và `Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping`.
- Kết quả: 34 test (Model, Documents, Profiles) pass, độ phủ dòng Core 100%, build 0 warning, format sạch.
