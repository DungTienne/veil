# Plan 03: Detector có sẵn (SĐT, Email, CCCD, CMND) + allowlist

> Trạng thái: Đã xong (2026-12-11)
> Backlog: #3 · Chức năng: F02, F07 · Mockup: `mockups/rules.html` (mô tả 4 loại có sẵn, danh sách ngoại lệ)
> Chế độ chạy: Tuần tự

## Context
#2 đã có model (`TextSegment`, `Finding`, `BuiltInRule`, `AllowlistEntry`) và `IDetector` (`src/Veil.Core/Detection/IDetector.cs`), nhưng chưa có detector nào. Phần này làm lõi nhận diện F02: 4 detector có sẵn, có mức tin cậy và từ khóa ngữ cảnh. Kèm so khớp allowlist chuẩn hóa (F07, đã chốt ở #2). Pipeline ghép detector và lọc allowlist trên cả tài liệu để #6 làm.

## 1. Mục tiêu
- `PhoneDetector`, `EmailDetector`, `CitizenIdDetector`, `LegacyIdDetector` cài `IDetector`, regex `[GeneratedRegex]`, theo đúng chính sách ở mục 2.
- `Allowlist` so khớp chuẩn hóa; `BuiltInDetectors.Create(rules)` tạo detector cho các `BuiltInRule` đang bật.
- Bộ test `[Theory]` có ca đúng và ca dễ nhầm. Độ phủ `Veil.Core.Detection` ≥ 80%.

## 2. Quyết định nghiệp vụ (người dùng trả lời 2026-12-11)
| # | Câu hỏi | Người dùng chọn |
|---|---|---|
| 1 | Mức tin cậy | **Theo độ chặt định dạng**: Email luôn Cao. Di động đúng đầu số: Cao. Máy bàn 02x: Trung bình, có từ khóa thì Cao. CCCD đúng cấu trúc: Cao, sai cấu trúc thì bỏ qua. CMND 9 số: Trung bình, có từ khóa thì Cao |
| 2 | Tổng đài 1900/1800 | **Phát hiện**, loại SĐT, mức Trung bình (có từ khóa SĐT thì Cao, giống máy bàn) |
| 3 | 9 chữ số (SĐT mất số 0) | **Chỉ khi cả đoạn/ô là đúng 9 số** và đầu số di động hợp lệ: có từ khóa CMND → CMND; có từ khóa SĐT → SĐT Cao; không có từ khóa → SĐT Trung bình. Chuỗi 9 số nằm giữa câu chỉ xét là CMND |
| 4 | Từ khóa ngữ cảnh | **Đồng ý**: SĐT: sđt, sdt, đt, điện thoại, di động, dđ, mobile, phone, tel, hotline, zalo, liên hệ · CCCD: cccd, căn cước, số định danh, định danh cá nhân · CMND: cmnd, chứng minh, cmt, số cm. So không phân biệt hoa/thường, không phân biệt dấu, khớp nguyên từ. Tìm trong 30 ký tự đứng trước giá trị và trong `TextSegment.Context` (tiêu đề cột) |

**Đề xuất của mình, chốt khi duyệt plan:**
- CMND 12 số mẫu cũ có cùng cấu trúc với CCCD, nên luôn báo loại **CCCD** (mặc định cả hai đều che toàn bộ). Cách này tránh trường hợp tắt CMND mà số 12 chữ số lại bị bỏ sót.
- CCCD/CMND chỉ bắt dãy số **liền** (không có dấu cách/chấm ở giữa), để giảm nhầm với số tiền.

## 3. Thiết kế (`src/Veil.Core/Detection/`)
- **`TextNormalizer`** (internal static): `Fold(ReadOnlySpan<char>)` → chữ thường, bỏ dấu (`NormalizationForm.FormD` + bỏ `NonSpacingMark`, `đ` → `d`). Dùng cho từ khóa.
- **`ContextKeywords`** (internal): 3 bộ `Phone`, `CitizenId`, `LegacyId` (gồm từ khóa đã được Fold sẵn). `bool IsNear(TextSegment segment, int matchStart)` xét cửa sổ 30 ký tự trước match + `segment.Context`, khớp nguyên từ (ký tự kề không phải chữ/số). Chỉ chạy khi đã có match, không chạy cho mọi đoạn.
- **`VietnamPhone`** (internal static): danh sách đầu số di động hợp lệ (032-039, 052/055/056/058/059, 070/076-079, 081-089, 09x); `IsBareMobile(TextSegment)` (cả đoạn sau Trim là đúng 9 số + đầu số hợp lệ). Dùng chung cho PhoneDetector và LegacyIdDetector, để 1 ô 9 số không bị báo 2 lần.
- **`PhoneDetector`**: regex cho các dạng sau, (?<!\d)…(?!\d), dấu cách/chấm/gạch giữa các chữ số, `(+84)`/`+84`/`84`/`0`:
  - di động 10 số theo đầu số hợp lệ → Cao
  - máy bàn `02` + 8-9 số → Trung bình, có từ khóa SĐT thì Cao
  - tổng đài `1900`/`1800` + 4 hoặc 6 số → như máy bàn
  - 9 số trần theo quyết định 3
- **`EmailDetector`**: regex email đơn giản hóa (local@domain.tld, tld ≥ 2 chữ). Bắt được cả trong `mailto:`. Luôn Cao.
- **`CitizenIdDetector`**: dãy đúng 12 số liền, kiểm tra cấu trúc:
  - mã tỉnh nằm trong danh sách 63 mã chính thức (001, 002, 004 … 096)
  - số thứ 4 trong khoảng 0-3 (sinh 1900-2099)
  - nếu số thứ 4 là 2/3 thì 2 số năm sinh ≤ năm hiện tại (lấy qua `TimeProvider` để test cố định được)

  Đúng cấu trúc → Cao; sai thì bỏ qua. Có comment giải thích quy tắc.
- **`LegacyIdDetector`**: dãy đúng 9 số liền. Bỏ qua khi `IsBareMobile` và không có từ khóa CMND. Trung bình, có từ khóa CMND/CCCD thì Cao.
- Mỗi detector: constructor nhận `BuiltInRule` (gán `Finding.RuleId`, `Kind`). Nếu đoạn không có chữ số (hoặc không có `@` với email) thì trả về ngay, không chạy regex. Dùng `Regex.EnumerateMatches` (không cấp phát); không có kết quả thì trả `[]`. Review bằng skill `analyzing-dotnet-performance`.
- **`BuiltInDetectors.Create(IEnumerable<Rule> rules, TimeProvider? timeProvider = null)`** → `IReadOnlyList<IDetector>` cho các `BuiltInRule` đang bật.
- **`Allowlist`** (public sealed): tạo từ `IEnumerable<AllowlistEntry>`. Mỗi mục được đưa vào:
  - tập số: nếu mục chỉ gồm chữ số và `+ . - ( )` khoảng trắng. Chuẩn hóa: chỉ giữ chữ số; `84` đầu số dài 11 → `0`; 9 số đầu di động → thêm `0`
  - tập chữ: Trim, so không phân biệt hoa/thường

  `bool IsAllowed(Finding)`: SĐT/CCCD/CMND tra tập số, Email/Custom tra tập chữ.
- `Finding.Value` là chuỗi đúng như trong văn bản (giữ dấu cách/chấm), để sau này handler thay đúng vị trí.

## 4. Task
### Đợt 1 (phiên chính, ngay sau khi duyệt)
- [x] **T1**: lưu plan vào `docs/plans/03-detector-co-san.md`. Ghi quyết định 1-4 và 2 đề xuất vào `docs/requirements.md` F02/F07.

### Đợt 2 (1 sub-agent Sonnet, tuần tự)
- [x] **T2 - Hạ tầng**: `TextNormalizer`, `ContextKeywords`, `VietnamPhone`, `Allowlist`, `BuiltInDetectors`.
- [x] **T3 - 4 detector** theo mục 3.
- [x] **T4 - Test** (skill `csharp-xunit`), thư mục `tests/Veil.Core.Tests/Detection/`, chỉ dùng dữ liệu giả:
  - Mỗi detector: `[Theory]` ca **đúng** và ca **dễ nhầm**.
    - Ca đúng: `0912.345.678`, `+84 912 345 678`, `(024) 3999 8888`, `1900 6868`, ô `912345678`, email trong `mailto:`, CCCD hợp lệ.
    - Ca dễ nhầm: mã đơn `DH20231215001`, số tiền `1.250.000.000`, ngày `12/05/2023`, 12 số sai mã tỉnh, đầu số không tồn tại `0112345678`, 11 số liền.
  - Kiểm tra cả vị trí (`Start`/`Length`), mức tin cậy có và không có từ khóa (kể cả từ khóa không dấu và từ khóa trong `Context`), và chuyện ô 9 số không bị báo 2 lần.
  - `AllowlistTests`: `1900 6868` ≡ `19006868` ≡ `1900.6868`; `+84 912…` ≡ `0912…`; email khác hoa/thường.
  - `BuiltInDetectorsTests`: tắt rule thì không tạo detector.

Quy tắc cho sub-agent:
- Chỉ sửa trong `src/Veil.Core/Detection/` và `tests/Veil.Core.Tests/Detection/`.
- Không thêm package.
- Không đổi model/interface của #2: nếu thấy cần đổi thì dừng và báo.
- Chỉ chạy test namespace Detection; không commit.

## 5. Kiểm tra cuối (phiên chính)
- `dotnet build Veil.slnx` (0 warning) → `dotnet format Veil.slnx --verify-no-changes`. Sửa file bằng công cụ giữ CRLF; lần trước `sed` của Git Bash làm hỏng line ending.
- Test chỉ phần liên quan: `dotnet test --project tests/Veil.Core.Tests --filter-namespace "Veil.Core.Tests.Detection" --coverlet --coverlet-output-format cobertura --coverlet-include "[Veil.Core]Veil.Core.Detection.*" --coverlet-threshold 80`.
- Đọc lại diff:
  - danh sách mã tỉnh và đầu số đúng
  - không log giá trị
  - không có LINQ/cấp phát trong vòng lặp nóng
- Không có UI → không smoke test.
- Commit `feat(core): add built-in phone, email and id detectors with allowlist`.
- Tài liệu khi xong:
  - `progress.md`: #3 xong, nhật ký phiên, bước tiếp theo #4
  - `architecture.md` §3: liệt kê thành phần Detection nếu cần
  - plan 03 → Đã xong, kèm các điểm lệch so với lúc duyệt

## 6. Thay đổi so với lúc duyệt
- Mã vùng máy bàn viết **liền** (`02x`, có dấu ngoặc cũng được), để ngày như `02-05-2023 12` không bị nhận nhầm. Không bắt dạng `02 4 3999 8888`.
- Cho phép số `0` thừa sau `+84` (`+84 0912…`) để che trọn số.
- `PhoneDetector` quét 3 mẫu riêng (di động, máy bàn, tổng đài) rồi bỏ kết quả chồng lấn.
- Ô đúng 9 số có từ khóa CMND thì chỉ `LegacyIdDetector` báo. Từ khóa CCCD không đổi ô đó thành CMND.
- Allowlist: số bắt đầu bằng `84` dài 11-12 chữ số được đổi thành `0…` (để khớp cả máy bàn `+84 24…`). Mọi mục đều được đưa vào cả tập chữ.
- `TextNormalizer` chịu được ký tự surrogate lẻ, nên file hỏng không làm dừng quét. Regex dùng `[0-9]` (không dùng `\d` Unicode), không dùng `\s` để số không bị nối qua dòng mới.
- Đã thử thêm quy tắc "dấu ngăn cách phải đồng nhất" vì ngỡ ngày + giờ (`09.12.2023 10:30`) bị bắt nhầm. Kiểm tra lại thì ngày giờ chưa bao giờ khớp, vì 2 số đầu sau số `0` phải liền nhau. Đã bỏ quy tắc này vì nó làm sót số viết lẫn dấu. Các ca ngày giờ được giữ làm test chống hồi quy.
- **Đã biết, chấp nhận** (người dùng sẽ duyệt ở F05):
  - Số 10 chữ số bắt đầu bằng đầu số di động (vd. mã đơn `09…`) bị báo SĐT mức Cao.
  - `1900 1234` trong câu bị báo là tổng đài, mức Trung bình.
  - 9 số liền cạnh dấu thập phân (`0.123456789`) bị báo CMND mức Trung bình.
- Kết quả: 284 test Detection pass, độ phủ dòng `Veil.Core.Detection` 98.7%.
