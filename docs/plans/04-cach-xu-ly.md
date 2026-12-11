# Plan 04: 6 cách xử lý + PseudonymMap

> Trạng thái: Đã xong (2026-12-11)
> Backlog: #4 · Chức năng: F04 · Mockup: `mockups/rules.html` (`[SĐT_001]`, `[EMAIL_001]`, che `************`)
> Chế độ chạy: Tuần tự

## Context
#2 đã định nghĩa `IRedactionStrategy.Replace(Finding, PseudonymMap)` (`src/Veil.Core/Redaction/IRedactionStrategy.cs`), `RedactionMethod`, `RedactionOptions(Method, Label?)` và một `PseudonymMap` còn rỗng. #3 đã có detector, kèm chuẩn hóa số trong `Allowlist` (`src/Veil.Core/Detection/Allowlist.cs`). Phần này cài 6 cách xử lý của F04 và mã giả nhất quán dùng chung cho cả lô. Đây là phần cuối của lõi trước pipeline #6 và mốc dùng thử #8.

## 1. Mục tiêu
- 6 strategy (Remove, MaskAll, MaskPartial, Label, Pseudonym, Fake) và factory `RedactionStrategies.Create(RedactionOptions)`.
- `PseudonymMap`: cùng giá trị (đã chuẩn hóa) → cùng mã giả / cùng dữ liệu giả trong một lô; đánh số theo thứ tự gọi (xác định).
- Không đổi chữ ký interface/model của #2. Độ phủ code mới ≥ 80%.

## 2. Quyết định nghiệp vụ (người dùng trả lời 2026-12-11)
| # | Câu hỏi | Người dùng chọn |
|---|---|---|
| 1 | Che một phần | **Theo loại**: SĐT giữ 3 số đầu + 3 số cuối (`091****678`); Email giữ ký tự đầu + cả tên miền (`n***@gmail.com`); CCCD/CMND giữ 3 số cuối (`*********789`); quy tắc riêng giữ ký tự đầu + cuối |
| 2 | Dấu ngăn khi che | **Giữ dấu**: chỉ che chữ và số (`0912 345 678` → `**** *** ***`) |
| 3 | Đánh số mã giả | **3 chữ số tăng dần**, quá 999 thành `_1000`. Quy tắc riêng cũng đánh số (`[KHACH_HANG_001]`, thay dạng `_A` trong mockup). Cùng giá trị viết khác kiểu → cùng mã (`0912 345 678` ≡ `+84912345678`; email/từ khóa không phân biệt hoa/thường) |
| 4 | Dữ liệu giả | **Ngẫu nhiên mỗi lần chạy**, nhất quán trong một lô, không tính ngược được; email giả dùng `example.com` |

**Đề xuất của mình, chốt khi duyệt plan:**
- Nhãn mặc định khi `RedactionOptions.Label` trống: Phone `SĐT`, Email `EMAIL`, CitizenId `CCCD`, LegacyId `CMND`, Custom `DỮ_LIỆU`.
- Ký tự che là `*`.
- Với giá trị ngắn, che một phần sẽ giữ ít ký tự hơn để luôn che ít nhất một nửa. Nếu chỉ có ≤ 2 ký tự chữ/số thì che hết.
- Dữ liệu giả với quy tắc riêng: giữ hình dạng. Chữ thay bằng chữ ASCII ngẫu nhiên cùng hoa/thường, số thay bằng số, dấu giữ nguyên (`KH-1234` → `QX-8071`).
- Dữ liệu giả không bao giờ trùng giá trị gốc hoặc trùng dữ liệu giả khác. `PseudonymMap` ghi lại mọi giá trị đã sinh, để F20 (#14) bỏ qua khi quét kiểm chứng.

## 3. Thiết kế
**`Detection/ValueKey`** (internal static, mới): `string For(FindingKind kind, string value)`. Phone/CitizenId/LegacyId dùng chuẩn hóa số hiện có (chuyển từ `Allowlist.NormalizeNumber` sang đây). Email/Custom: `Trim()` + `ToLowerInvariant()`. `Allowlist` đổi sang dùng `ValueKey`, hành vi giữ nguyên (test Detection hiện có phải vẫn pass).

**`Redaction/`**
- `PseudonymMap` (public sealed, **không an toàn đa luồng**, XML doc ghi rõ: gán sau khi quét, trên một luồng, theo thứ tự file → vị trí, ADR-007):
  - `PseudonymMap(Random? random = null)`: test truyền `Random` có seed; mặc định dùng `new Random()` mỗi lô.
  - `string GetPseudonym(string label, Finding finding)` → `[LABEL_001]` (`D3`). Khóa `(label, ValueKey)`, bộ đếm riêng theo label.
  - `string GetFake(Finding finding)`: lần đầu gặp giá trị thì sinh qua `FakeValueGenerator`, sau đó trả lại đúng giá trị đó; thử lại nếu trùng gốc hoặc trùng giá trị đã sinh.
  - `bool IsGenerated(string text)`: giá trị do Veil sinh (mã giả hoặc dữ liệu giả), cho F20.
- `DefaultLabels.For(FindingKind)` (internal).
- `Masking` (internal static): che chữ/số bằng `*`, giữ ký tự khác. Có tham số giữ N ký tự chữ/số đầu và M ký tự cuối. Email: tách tại `@` cuối cùng, che phần trước (giữ 1 ký tự đầu), giữ tên miền khi che một phần. Một lần cấp phát (`string.Create`).
- Strategy (internal sealed, mỗi class một file):
  - `RemoveStrategy` → `""`
  - `MaskAllStrategy`
  - `MaskPartialStrategy` (theo `finding.Kind`, quyết định 1)
  - `LabelStrategy(label)` → `[LABEL]`
  - `PseudonymStrategy(label)`
  - `FakeStrategy`
- `RedactionStrategies.Create(RedactionOptions options)` (public static) → `IRedactionStrategy`, lấy nhãn từ `options.Label` hoặc `DefaultLabels` khi cần (Label và Pseudonym cần `Kind` → strategy nhận nhãn tùy chọn, nếu null thì lấy theo `finding.Kind` lúc `Replace`).
- `FakeValueGenerator` (internal), giữ nguyên bố cục ký tự của giá trị gốc (dấu, `+84`, ngoặc), chỉ thay chữ số:
  - Phone: di động → đầu số di động hợp lệ ngẫu nhiên (`VietnamPhone`) + số ngẫu nhiên; máy bàn giữ `02x`; tổng đài giữ `1900`/`1800`; ô 9 số → 9 số đầu di động hợp lệ.
  - Email: phần trước `@` giữ hình dạng, tên miền `example.com`.
  - CitizenId: 12 số đúng cấu trúc (mã tỉnh hợp lệ ngẫu nhiên, số thứ 4 là 0/1, phần còn lại ngẫu nhiên). Tái dùng bảng mã tỉnh của `CitizenIdDetector`: tách ra `internal static class VietnamProvinces` nếu cần.
  - LegacyId: 9 số ngẫu nhiên.
  - Custom: giữ hình dạng (đề xuất ở trên).

## 4. Task
### Đợt 1 (phiên chính, ngay sau khi duyệt)
- [x] **T1**: lưu plan vào `docs/plans/04-cach-xu-ly.md`. Ghi quyết định 1-4 và các đề xuất vào `docs/requirements.md` F04. Ghi chú `[KHACH_HANG_A]` → `[KHACH_HANG_001]` vào `docs/ui-design.md` (mục ghi chú khi code) để #18 làm theo.

### Đợt 2 (1 sub-agent Sonnet, tuần tự)
- [x] **T2**: `ValueKey` + sửa `Allowlist` dùng nó (tách `VietnamProvinces` nếu cần).
- [x] **T3**: `PseudonymMap`, `DefaultLabels`, `Masking`, 6 strategy, `RedactionStrategies`, `FakeValueGenerator`.
- [x] **T4: Test** (skill `csharp-xunit`), `tests/Veil.Core.Tests/Redaction/`, dữ liệu giả:
  - Mỗi strategy: `[Theory]` với SĐT có dấu cách/chấm, `+84`, email, CCCD, CMND, custom. Các ví dụ phải ra đúng như ở mục 2: `091****678`, `n***@gmail.com`, `*********789`, `**** *** ***`, `[SĐT]`, `[SĐT_001]`.
  - PseudonymMap:
    - `0912 345 678` và `+84912345678` cho cùng mã; email khác hoa/thường cho cùng mã.
    - Bộ đếm tách theo label; mã thứ 1000 là `_1000`.
    - Cùng thứ tự gọi → cùng kết quả (lặp lại được).
  - Fake:
    - Cùng giá trị → cùng giá trị giả; giá trị giả ≠ gốc; giữ nguyên bố cục.
    - Kết quả qua lại detector của #3: SĐT giả vẫn được `PhoneDetector` nhận là SĐT, CCCD giả đúng cấu trúc. Như vậy "trông thật" là đúng nghĩa.
    - `IsGenerated` trả true cho giá trị giả và mã giả.
  - Ca biên: giá trị rỗng, rất ngắn (≤ 2 ký tự), email không có `@`.

Quy tắc cho sub-agent:
- Chỉ sửa trong `src/Veil.Core/Redaction/`, `src/Veil.Core/Detection/` (chỉ `ValueKey`, `Allowlist`, tách bảng mã tỉnh), `tests/Veil.Core.Tests/Redaction/`, `tests/Veil.Core.Tests/Detection/` (chỉ khi cần cho phần tách).
- Không đổi model hay chữ ký interface; không thêm package; không dùng `sed -i` (làm hỏng CRLF); không commit.

## 5. Kiểm tra cuối (phiên chính)
- `dotnet build Veil.slnx` (0 warning) → `dotnet format Veil.slnx --verify-no-changes`.
- Test chỉ phần liên quan (Redaction mới, Detection vì `Allowlist` và bảng mã tỉnh thay đổi): `dotnet test --project tests/Veil.Core.Tests --filter-namespace "Veil.Core.Tests.Redaction" "Veil.Core.Tests.Detection" --coverlet --coverlet-output-format cobertura --coverlet-include "[Veil.Core]Veil.Core.Redaction.*" --coverlet-threshold 80`.
- Đọc lại diff: không log giá trị; `PseudonymMap` không lộ giá trị qua `ToString`; không có LINQ trong đường nóng `Replace`.
- Không có UI → không smoke test.
- Commit `feat(core): add redaction strategies and consistent pseudonym map`.
- Tài liệu khi xong:
  - `progress.md`: #4 xong, nhật ký phiên, bước tiếp theo #5
  - `architecture.md` §4: dòng `PseudonymMap`
  - plan 04 → Đã xong, kèm các điểm lệch

## 6. Thay đổi so với lúc duyệt
- Quy tắc "luôn che ít nhất một nửa" chỉ áp dụng khi giá trị có **dưới 10** ký tự chữ/số. Nếu áp mọi lúc thì mâu thuẫn với ví dụ đã chốt `091****678` (chỉ che 4/10). Khi phải giảm, giảm phía đang giữ nhiều hơn, bằng nhau thì giảm phía cuối. Ví dụ:
  - `1900 6868` → `19** **68`
  - `912345678` → `91*****78`
  - `abc` → `a**`
  - email `ab@x.com` → `**@x.com`
- `+84912345678` che một phần thành `+849*****678` (3 ký số đầu tính cả `84`).
- Hai cách viết tương đương (`0912 345 678`, `+84912345678`) dùng chung một giá trị giả, lấy bố cục của lần gặp đầu.
- `GetFake` thử tối đa 64 lần cho khác gốc và không trùng. Giá trị không có chữ/số thì giữ nguyên và không bị đánh dấu là "do Veil sinh".
- Tách `ValueKey` (chuẩn hóa dùng chung cho allowlist và mã giả) và `VietnamProvinces` (bảng mã tỉnh dùng chung cho detector và dữ liệu giả) ra `Detection/`. Hành vi `Allowlist` và `CitizenIdDetector` giữ nguyên.
- CCCD giả luôn có số thứ 4 là 0/1 (sinh 19xx), để không bao giờ rơi vào năm tương lai.
- Kết quả: 457 test (Redaction + Detection) pass, độ phủ dòng `Veil.Core.Redaction` 100%. Dữ liệu giả được kiểm chứng: SĐT, CCCD, email giả vẫn được detector #3 nhận ra.
